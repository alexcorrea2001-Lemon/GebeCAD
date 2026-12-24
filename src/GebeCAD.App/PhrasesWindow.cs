using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Frases hechas (0.54: «Annotation Library»): los textos que más se escriben en las piezas, para ponerlos sin volver a escribirlos.</summary>
internal sealed class PhrasesWindow : Window
{
    /// <summary>Para empezar, si todavía no hay ninguna guardada.</summary>
    public static readonly string[] Usual = ["{pieza} · {talla}", "{corte}", "COSTURA", "DOBLEZ", "CORTAR AL HILO", "NO CORTAR"];

    public const int Max = 100;

    private readonly StackPanel rows = new();
    private readonly List<TextBox> boxes = [];
    private readonly TextBlock message = DialogParts.Message();
    private TextBox? last;

    public PhrasesWindow(IReadOnlyList<string> current)
    {
        DialogParts.Setup(this, "Frases hechas", 520);
        Foreground = DialogParts.Res("TextBrush");
        var marks = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), Children = { DialogParts.Btn("+  Añadir frase", () => AddRow("").Focus()) } };
        foreach (var (mark, tip) in new[] { ("{pieza}", "El nombre de la pieza"), ("{talla}", "La talla"), ("{corte}", "Cuántas se cortan y de qué tela, si está en el modelo") })
            marks.Children.Add(DialogParts.Btn(mark, () => Insert(mark), tip + ". Se pone en la frase en la que estés escribiendo."));
        var cancel = DialogParts.Btn("Cancelar", () => DialogResult = false);
        cancel.IsCancel = true;
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 16),
            Children =
            {
                DialogParts.Heading("Frases hechas"),
                DialogParts.Caption("Salen en la lista de «Anotación» y de «Texto por una línea». Son tuyas: valen para todos los patrones de este ordenador."),
                new Border { Height = 8 },
                DialogParts.Card(new StackPanel { Children = { new ScrollViewer { Content = rows, MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, marks } }), message,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, DialogParts.PrimaryBtn("Aceptar", Accept) } },
            },
        };
        foreach (var phrase in current) AddRow(phrase);
        if (boxes.Count == 0) AddRow("");
    }

    public string[] Phrases { get; private set; } = [];

    internal TextBox AddRow(string text)
    {
        var box = DialogParts.Box(text);
        box.MaxLength = PieceEntity.MaxTextLength;
        box.GotKeyboardFocus += (_, _) => last = box;
        boxes.Add(box);
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var remove = DialogParts.Btn("✕", () =>
        {
            boxes.Remove(box);
            rows.Children.Remove(row);
        }, "Quita esta frase");
        remove.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(remove, Dock.Right);
        row.Children.Add(remove);
        row.Children.Add(box);
        rows.Children.Add(row);
        return box;
    }

    private void Insert(string mark)
    {
        var box = last is not null && boxes.Contains(last) ? last : boxes.Count > 0 ? boxes[^1] : AddRow("");
        box.SelectedText = mark;
        box.CaretIndex = box.SelectionStart + mark.Length;
        box.Focus();
    }

    private void Accept()
    {
        var read = boxes.Select(b => b.Text.Trim()).Where(t => t.Length > 0).Distinct().ToArray();
        if (read.Length > Max)
        {
            DialogParts.Note(message, $"Caben {Max} frases.", error: true);
            return;
        }
        Phrases = read;
        DialogResult = true;
    }
}

using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Verification;

namespace GebeCAD.App;

/// <summary>0.48: ver solo unas piezas, separarlas, agruparlas, volver a ver líneas ocultas y comparar una pieza con cómo estaba.</summary>
public partial class MainWindow
{
    private readonly Chrome.ViewBadge viewBadge = new();

    /// <summary>Las piezas elegidas; si no hay, y solo hay una en la mesa, esa.</summary>
    private IReadOnlyList<int> ChosenOrOnly() => ChosenPieces() is { Count: > 0 } chosen ? chosen
        : editor.Document.PiecesInUse.Select(p => p.Id).ToArray() is [var only] ? [only] : [];

    private const string HowToChoose = "Primero elige las piezas con «Seleccionar»: haz clic dentro de una, o arrastra un rectángulo alrededor de varias.";

    private string Names(IReadOnlyList<int> ids) => string.Join(", ", ids.Select(i => $"«{editor.Document.FindPiece(i)?.Name}»"));

    private void ZoomToPiece()
    {
        if (ChosenOrOnly() is not { Count: > 0 } ids) ShowMessage(HowToChoose);
        else Surface.FitTo(ids);
    }

    private void ZoomReal()
    {
        Surface.ZoomReal();
        ShowResult("Tamaño real, según lo que Windows dice que mide la pantalla. Compruébalo con una regla encima de la rejilla antes de fiarte.");
    }

    private void SeparatePieces()
    {
        tools[currentTool].Cancel();
        var chosen = ChosenPieces();
        try
        {
            if (editor.TryExecute(PiecePlacing.Separate(editor.Document, chosen.Count > 1 ? chosen : null)) is { } error)
            {
                ShowMessage(error);
                return;
            }
        }
        catch (ArgumentException e)
        {
            ShowMessage(e.Message);
            return;
        }
        Surface.FitToDocument();
        ShowResult("Piezas separadas, sin girarlas. Ctrl+Z las deja como estaban.");
    }

    /// <summary>Trabajar solo en las elegidas: las demás, en claro o sin verse.</summary>
    private void FocusOnChosen(bool hideOthers)
    {
        // Pulsando el otro botón se cambia de una forma a la otra sin volver a elegir.
        var ids = ChosenPieces() is { Count: > 0 } chosen ? chosen : editor.Document.FocusPieces;
        if (ids.Count == 0)
        {
            ShowMessage(HowToChoose);
            return;
        }
        tools[currentTool].Cancel();
        editor.Document.FocusOn(ids, hideOthers);
        if (hideOthers) Surface.FitToDocument();
    }

    private void SeeAllPieces()
    {
        if (editor.Document.FocusPieces.Count == 0) ShowMessage("Ya se ven todas las piezas.");
        else editor.Document.FocusOn([], false);
    }

    private void ShowHiddenLines()
    {
        if (editor.Document.HiddenLines.Count == 0) ShowMessage("No hay ninguna línea oculta.");
        else editor.Document.ShowHiddenLines();
    }

    /// <summary>El rótulo que dice que falta algo a la vista, y cómo volver a verlo.</summary>
    private void RefreshViewBadge()
    {
        var doc = editor.Document;
        var parts = new List<(string Text, string Button, Action Click)>();
        if (!markerMode && doc.FocusPieces is { Count: > 0 } focus)
            parts.Add((doc.OthersHidden ? $"Solo se {(focus.Count == 1 ? "ve" : "ven")} {Short(focus)}" : $"Trabajando solo en {Short(focus)}", "Ver todas", SeeAllPieces));
        if (!markerMode && doc.HiddenLines is { Count: > 0 } hidden)
            parts.Add((hidden.Count == 1 ? "1 línea oculta" : $"{hidden.Count} líneas ocultas", "Mostrar", ShowHiddenLines));
        viewBadge.Show(parts);

        string Short(IReadOnlyList<int> ids) => ids.Count <= 2 ? string.Join(" y ", ids.Select(i => $"«{doc.FindPiece(i)!.Name}»")) : $"{ids.Count} piezas";
    }

    // ---------- Grupos ----------

    private void GroupChosen()
    {
        var ids = ChosenPieces();
        if (ids.Count < 2)
        {
            ShowMessage("Elige al menos dos piezas: con «Seleccionar», arrastra un rectángulo alrededor de ellas.");
            return;
        }
        if (AskGroupName(ids) is not { } name) return;
        MakeGroup(ids, name);
    }

    internal void MakeGroup(IReadOnlyList<int> ids, string name)
    {
        try
        {
            if (editor.TryExecute(PieceGroups.Make(editor.Document, name, ids)) is { } error) ShowMessage(error);
            else ShowResult($"Grupo «{editor.Document.GroupOf(ids[0])!.Name}»: {Names(ids)}. Se mueven, giran y voltean juntas.");
        }
        catch (ArgumentException e)
        {
            ShowMessage(e.Message);
        }
    }

    private string? AskGroupName(IReadOnlyList<int> ids)
    {
        var window = new Window { Owner = this };
        DialogParts.Setup(window, "Agrupar piezas", 400);
        var box = DialogParts.Box("");
        string? name = null;
        var cancel = DialogParts.Btn("Cancelar", window.Close);
        cancel.IsCancel = true;
        window.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                DialogParts.Field("Nombre del grupo (vacío = Grupo 1, Grupo 2…)", box), DialogParts.Hint($"Van juntas: {Names(ids)}."), new Border { Height = 12 },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, DialogParts.PrimaryBtn("Agrupar", () => { name = box.Text; window.Close(); }) } },
            },
        };
        window.Loaded += (_, _) => box.Focus();
        window.ShowDialog();
        return name;
    }

    private void UngroupChosen()
    {
        var names = ChosenPieces().Select(id => editor.Document.GroupOf(id)?.Name).OfType<string>().Distinct().ToArray();
        if (names.Length == 0) ShowMessage(editor.Document.Groups.Count == 0 ? "No hay ningún grupo." : "Elige una pieza del grupo que quieres deshacer.");
        foreach (var name in names) Ungroup(name);
    }

    private void Ungroup(string name)
    {
        Run(PieceGroups.Remove(editor.Document, name));
        ShowResult($"Grupo «{name}» deshecho: sus piezas van otra vez cada una por su lado.");
    }

    /// <summary>Elige todas las piezas de un grupo, con sus líneas y puntos.</summary>
    private void ChooseGroup(string name)
    {
        var doc = editor.Document;
        if (doc.Groups.FirstOrDefault(g => g.Name == name) is not { } group) return;
        Execute("select");
        int[] lines = [.. group.Pieces.Select(id => doc.FindPiece(id)!).SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))).Distinct()];
        editor.SelectMany([.. lines.SelectMany(id => doc.FindLine(id)!.PointIds).Distinct()], lines, add: false);
    }

    private void RefreshGroupsCard()
    {
        var doc = editor.Document;
        var groups = doc.Groups;
        GroupsBox.Visibility = groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        GroupsPanel.Children.Clear();
        if (groups.Count == 0) return;
        GroupsPanel.Children.Add(new TextBlock { Text = $"Grupos ({groups.Count})", Style = (Style)FindResource("CardTitle") });
        foreach (var group in groups)
        {
            var name = group.Name;
            Button Small(string text, string tip, Action click)
            {
                var b = new Button { Content = text, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip };
                b.Click += (_, _) => click();
                return b;
            }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { Small("Elegir", "Elegir las piezas del grupo", () => ChooseGroup(name)), Small("Deshacer", "Deshacer el grupo (las piezas no se borran)", () => Ungroup(name)) } };
            DockPanel.SetDock(buttons, Dock.Right);
            var words = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = string.Join(", ", group.Pieces.Select(id => doc.FindPiece(id)!.Name)), Foreground = DialogParts.Res("MutedTextBrush"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
                },
            };
            GroupsPanel.Children.Add(new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { buttons, words } });
        }
    }

    // ---------- Comparar con antes ----------

    private void SnapshotChosen()
    {
        var ids = ChosenPieces() is { Count: > 0 } chosen ? chosen : [.. editor.Document.PiecesInUse.Select(p => p.Id)];
        if (ids.Count == 0)
        {
            ShowMessage("Todavía no hay piezas.");
            return;
        }
        if (editor.TryExecute(PieceCompare.Take(editor.Document, ids, DateTime.Now.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture))) is { } error) ShowMessage(error);
        else ShowResult($"Guardado cómo {(ids.Count == 1 ? "está" : "están")} {(ids.Count <= 4 ? Names(ids) : $"las {ids.Count} piezas")}. Cuando cambies algo, «Comparar con antes» te enseña la diferencia.");
    }

    private void ComparePieces()
    {
        if (NewCompareWindow() is not { } window) ShowMessage("Primero guarda cómo está la pieza con «Guardar cómo está»; después de cambiarla, se compara aquí.");
        else window.ShowDialog();
    }

    internal CompareWindow? NewCompareWindow()
    {
        var doc = editor.Document;
        int[] saved = [.. doc.PiecesOnTable.Select(p => p.Id).Where(id => doc.SnapshotOf(id) is not null)];
        if (saved.Length == 0) return null;
        var first = ChosenPieces().FirstOrDefault(saved.Contains, saved.FirstOrDefault(id => PieceCompare.Compare(doc, id).Changed, saved[0]));
        return new CompareWindow(() => editor.Document, saved, first, c => editor.TryExecute(c)) { Owner = this };
    }
}

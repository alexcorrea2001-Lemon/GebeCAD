using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Barra rápida (a la izquierda): los comandos que el usuario quiere a mano. Se cambia con el clic derecho
/// (quitar, subir, bajar) y desde la cinta («Añadir a la barra rápida»).
/// </summary>
internal sealed class QuickBarView(WrapPanel host, Func<string, bool> isChecked, Action<string> execute, Action customize)
{
    private readonly List<(string Id, Button Button, TextBlock Label)> items = [];
    private string[] ids = [];
    private bool collapsed;

    /// <summary>La lista cambió por el usuario (para guardarla).</summary>
    public event Action<string[]>? Changed;

    public IReadOnlyList<string> Ids => ids;

    public void SetCommands(IReadOnlyList<string> commandIds)
    {
        ids = QuickBar.Normalize(commandIds);
        host.Children.Clear();
        items.Clear();
        foreach (var id in ids)
        {
            var command = CommandCatalog.Find(id)!;
            var label = new TextBlock { Text = string.Join("\n", CommandCatalog.QuickBarLines(id)), Style = (Style)Application.Current.FindResource("ToolLabel") };
            var button = new Button
            {
                Style = (Style)Application.Current.FindResource("RailButton"),
                Content = new StackPanel { Children = { Ribbon.Icon(command, 22), label } },
                ToolTip = Ribbon.CommandTip(command),
            };
            button.Click += (_, _) => execute(id);
            button.ContextMenu = Menu(id);
            host.Children.Add(button);
            items.Add((id, button, label));
        }
        Collapsed = collapsed;
        Refresh();
    }

    public bool Collapsed
    {
        get => collapsed;
        set
        {
            collapsed = value;
            foreach (var (_, button, label) in items)
            {
                button.Width = value ? 48 : 66;
                // Con el rótulo en dos renglones el botón crece un poco (el texto no se corta con «…»).
                button.Height = value ? 42 : double.NaN;
                button.MinHeight = value ? 0 : 50;
                label.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            }
        }
    }

    public void Refresh()
    {
        foreach (var (id, button, _) in items) button.Tag = isChecked(id) ? "on" : null;
    }

    public void Add(string id) => Change(QuickBar.Add(ids, id));

    /// <summary>Pone la barra entera (desde «Personalizar…») y avisa para guardarla.</summary>
    public void Replace(IReadOnlyList<string> next) => Change(QuickBar.Normalize(next));

    private ContextMenu Menu(string id)
    {
        var menu = new ContextMenu();
        void Item(string text, Func<string[]> change)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => Change(change());
            menu.Items.Add(item);
        }
        Item("Quitar de la barra rápida", () => QuickBar.Remove(ids, id));
        Item("Subir", () => QuickBar.Move(ids, id, -1));
        Item("Bajar", () => QuickBar.Move(ids, id, 1));
        menu.Items.Add(new Separator());
        var more = new MenuItem { Header = "Personalizar barra…" };
        more.Click += (_, _) => customize();
        menu.Items.Add(more);
        return menu;
    }

    private void Change(string[] next)
    {
        if (next.SequenceEqual(ids)) return;
        SetCommands(next);
        Changed?.Invoke(ids);
    }
}

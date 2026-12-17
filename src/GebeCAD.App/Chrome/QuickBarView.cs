using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Barra rápida (a la izquierda): los comandos que el usuario quiere a mano. Se cambia con el clic derecho
/// (quitar, subir, bajar) y desde la cinta («Añadir a la barra rápida»).
/// </summary>
internal sealed class QuickBarView(Panel host, Func<string, bool> isChecked, Action<string> execute, Action customize,
    Func<string, bool> isSectionFolded, Action<string, bool> setSectionFolded)
{
    private readonly List<(string Id, Button Button, TextBlock Label)> items = [];
    private readonly List<FrameworkElement> headers = [];
    private string[] ids = [];
    private bool collapsed;

    /// <summary>La lista cambió por el usuario (para guardarla).</summary>
    public event Action<string[]>? Changed;

    public IReadOnlyList<string> Ids => ids;

    /// <summary>
    /// Pone los comandos repartidos en sus secciones (BÁSICO, GEOMETRÍA, PATRONAJE), cada una con su cabecera
    /// plegable (rediseño 0.25).
    /// </summary>
    public void SetCommands(IReadOnlyList<string> commandIds)
    {
        ids = QuickBar.Normalize(commandIds);
        host.Children.Clear();
        items.Clear();
        headers.Clear();
        foreach (var (section, sectionIds) in QuickBar.Grouped(ids))
        {
            var folded = isSectionFolded(section);
            var wrap = new WrapPanel { Visibility = folded ? Visibility.Collapsed : Visibility.Visible };
            var chevron = new TextBlock { Style = (Style)Application.Current.FindResource("GlyphOnly"), FontSize = 9, Text = folded ? "\uE76C" : "\uE70D" };
            DockPanel.SetDock(chevron, Dock.Right);
            var header = new System.Windows.Controls.Primitives.ToggleButton
            {
                Style = (Style)Application.Current.FindResource("RailSectionHeader"),
                Content = new DockPanel { LastChildFill = true, Children = { chevron, new TextBlock { Text = section.ToUpperInvariant(), Style = (Style)Application.Current.FindResource("RailSection") } } },
                ToolTip = "Plegar o desplegar esta sección",
                IsChecked = !folded,
            };
            var name = section;
            header.Click += (_, _) =>
            {
                var fold = wrap.Visibility == Visibility.Visible;
                wrap.Visibility = fold ? Visibility.Collapsed : Visibility.Visible;
                chevron.Text = fold ? "\uE76C" : "\uE70D";
                setSectionFolded(name, fold);
            };
            headers.Add(header);
            host.Children.Add(header);
            host.Children.Add(wrap);
            foreach (var id in sectionIds)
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
                wrap.Children.Add(button);
                items.Add((id, button, label));
            }
        }
        Collapsed = collapsed;
        Refresh();
    }

    /// <summary>Secciones visibles ahora (para la prueba de humo).</summary>
    public IReadOnlyList<string> SectionTitles => headers.Select(h => ((TextBlock)((DockPanel)((ContentControl)h).Content).Children[1]).Text).ToArray();

    public bool Collapsed
    {
        get => collapsed;
        set
        {
            collapsed = value;
            // Encogida: las cabeceras solo con la flecha (el nombre no cabe).
            foreach (var h in headers) ((DockPanel)((ContentControl)h).Content).Children[1].Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            foreach (var (_, button, label) in items)
            {
                button.Width = value ? 48 : 58;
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

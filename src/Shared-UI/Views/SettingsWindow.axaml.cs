using Avalonia.Interactivity;
using Avalonia.Controls;

namespace SilentTyper.App.Views;

public sealed partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsWindows()) WindowDecorations = WindowDecorations.BorderOnly;
    }

    public void SetPages(Control[] pages, int index, Action<int> selected)
    {
        void ShowPage()
        {
            if (Sections.SelectedItem is not ListBoxItem item) return;
            PageTitle.Text = item.Tag as string;
            Page.Content = pages[Sections.SelectedIndex];
            Page.Offset = default;
            selected(Sections.SelectedIndex);
        }
        Sections.SelectedIndex = index;
        ShowPage();
        Sections.SelectionChanged += (_, args) =>
        {
            if (args.Source == Sections) ShowPage();
        };
        Closed += (_, _) => Page.Content = null;
    }

    private void Finish(object? sender, RoutedEventArgs e) => Close();

    public void SelectSection(int index) => Sections.SelectedIndex = index;
}

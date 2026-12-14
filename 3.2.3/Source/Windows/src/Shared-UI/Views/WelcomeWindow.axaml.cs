using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SilentTyper.App.Views;

public sealed partial class WelcomeWindow : Window
{
    public WelcomeWindow() => InitializeComponent();
    private void Finish(object? sender, RoutedEventArgs e) => Close();
}

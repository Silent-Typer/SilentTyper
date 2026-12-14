using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SilentTyper.App.Views;

public sealed partial class ConfirmCloseWindow : Window
{
    public ConfirmCloseWindow() => InitializeComponent();
    private void CancelClick(object? sender, RoutedEventArgs eventArgs) => Close(false);
    private void ConfirmClick(object? sender, RoutedEventArgs eventArgs) => Close(true);
}

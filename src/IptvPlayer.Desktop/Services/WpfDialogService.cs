using System.Windows;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Desktop.Services;

public sealed class WpfDialogService : IDialogService
{
    public ExitChoice AskExit(string message)
    {
        var dialog = new ExitDialog(message);
        if (Application.Current?.MainWindow is { IsLoaded: true } owner && owner != dialog) dialog.Owner = owner;
        dialog.ShowDialog();
        return dialog.Choice;
    }

    public string? AskText(string title, string message, string initial)
    {
        var dialog = new TextPromptDialog(title, message, initial);
        if (Application.Current?.MainWindow is { IsLoaded: true } owner && owner != dialog) dialog.Owner = owner;
        dialog.ShowDialog();
        return dialog.Answer;
    }

    public IReadOnlyList<string>? PickChannels(string title, string message, IReadOnlyList<ChannelChoice> options, IReadOnlyList<string> selected)
    {
        var dialog = new ChannelPickDialog(title, message, options, selected);
        if (Application.Current?.MainWindow is { IsLoaded: true } owner && owner != dialog) dialog.Owner = owner;
        dialog.ShowDialog();
        return dialog.Answer;
    }

    public string? PickOne(string title, IReadOnlyList<ChannelChoice> options)
    {
        string? chosen = null;
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(24, 16, 24, 24) };
        var dialog = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, MaxHeight = 600,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Content = new System.Windows.Controls.ScrollViewer { Content = panel, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto }
        };
        dialog.SetResourceReference(FrameworkElement.StyleProperty, "AppWindow");
        dialog.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "PanelBrush");
        dialog.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextBrush");

        foreach (var option in options)
        {
            var text = new System.Windows.Controls.StackPanel();
            text.Children.Add(new System.Windows.Controls.TextBlock { Text = option.Name, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new System.Windows.Controls.TextBlock { Text = option.Detail, FontSize = 12, Opacity = 0.7 });
            var button = new System.Windows.Controls.Button
            {
                Content = text, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 0, 8),
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            button.Click += (_, _) => { chosen = option.Id; dialog.Close(); };
            panel.Children.Add(button);
        }

        var cancel = new System.Windows.Controls.Button { Content = "Annuleren", IsCancel = true, Padding = new Thickness(20, 8, 20, 8), HorizontalAlignment = HorizontalAlignment.Right };
        cancel.Click += (_, _) => dialog.Close();
        panel.Children.Add(cancel);
        if (Application.Current?.MainWindow is { IsLoaded: true } owner) dialog.Owner = owner;
        dialog.ShowDialog();
        return chosen;
    }

    public void ShowInfo(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void ShowError(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public bool Confirm(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Desktop;

/// <summary>
/// Bediening boven het beeld als het venster klein en altijd bovenop staat (beeld-in-beeld): slepen met de muis,
/// dubbelklik = terug; bij aanwijzen verschijnt de balk met dempen, volume en terug.
/// </summary>
public static class MiniOverlay
{
    public static FrameworkElement Create(ChannelsViewModel vm, Window window, Action back)
    {
        var root = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), DataContext = vm };
        // Geen rand om het venster: de buitenste pixels van het beeld zelf zijn de greep om te vergroten.
        root.PreviewMouseMove += (_, e) => root.Cursor = CursorFor(EdgeAt(root, e.GetPosition(root)));
        root.PreviewMouseLeftButtonDown += (_, e) =>
        {
            var edge = EdgeAt(root, e.GetPosition(root));
            if (edge == 0) return;
            e.Handled = true;
            ReleaseCapture();
            SendMessage(new WindowInteropHelper(window).Handle, 0x00A1, edge, IntPtr.Zero); // WM_NCLBUTTONDOWN
        };
        root.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { back(); return; }
            try { window.DragMove(); } catch (InvalidOperationException) { }
        };

        var mute = new System.Windows.Controls.Primitives.ToggleButton { ToolTip = "Dempen", Width = 32, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
        var slash = Icon("M4,4 L20,20");
        mute.Content = new Grid { Children = { Icon("M3,9 L7,9 L12,5 L12,19 L7,15 L3,15 Z M15.5,8.5 C17,10 17,14 15.5,15.5"), slash } };
        slash.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(ChannelsViewModel.IsMuted)) { Converter = new BooleanToVisibilityConverter() });
        mute.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(ChannelsViewModel.IsMuted)));
        var volume = new Slider { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Volume" };
        volume.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty, new System.Windows.Data.Binding(nameof(ChannelsViewModel.Volume)));
        var restore = new Button { Content = Icon("M14,3 L21,3 L21,10 M21,3 L13,11 M10,21 L3,21 L3,14 M3,21 L11,13"), ToolTip = "Terug naar de app", Width = 32, Height = 28, Margin = new Thickness(8, 0, 0, 0) };
        restore.Click += (_, _) => back();

        var bar = new DockPanel { LastChildFill = true, Margin = new Thickness(8, 6, 8, 6) };
        DockPanel.SetDock(mute, Dock.Left);
        DockPanel.SetDock(restore, Dock.Right);
        bar.Children.Add(mute);
        bar.Children.Add(restore);
        bar.Children.Add(volume);

        var panel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)),
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            Child = bar
        };
        root.Children.Add(panel);
        root.MouseEnter += (_, _) => panel.Visibility = Visibility.Visible;
        root.MouseLeave += (_, _) => panel.Visibility = Visibility.Collapsed;
        return root;
    }

    private const double Grip = 8;

    /// <summary>Windows-code van de rand onder de muis (10 links .. 17 rechtsonder), of 0 midden in het beeld.</summary>
    private static int EdgeAt(FrameworkElement root, Point p)
    {
        bool left = p.X < Grip, right = p.X > root.ActualWidth - Grip, top = p.Y < Grip, bottom = p.Y > root.ActualHeight - Grip;
        if (top) return left ? 13 : right ? 14 : 12;
        if (bottom) return left ? 16 : right ? 17 : 15;
        return left ? 10 : right ? 11 : 0;
    }

    private static System.Windows.Input.Cursor? CursorFor(int edge) => edge switch
    {
        10 or 11 => System.Windows.Input.Cursors.SizeWE,
        12 or 15 => System.Windows.Input.Cursors.SizeNS,
        13 or 17 => System.Windows.Input.Cursors.SizeNWSE,
        14 or 16 => System.Windows.Input.Cursors.SizeNESW,
        _ => null
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Lijnpictogram (24x24 raster) in de stijl van de rest van de app.</summary>
    private static Viewbox Icon(string data) => new()
    {
        Width = 16,
        Height = 16,
        Child = new Canvas
        {
            Width = 24,
            Height = 24,
            Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Stroke = Brushes.White, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round } }
        }
    };
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IptvPlayer.Desktop.Services;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Desktop.Views;

public partial class HomeView : UserControl
{
    private DispatcherTimer? _hoverTimer;
    private LiveHoverStream? _hoverStream;
    private Image? _hoverImage;

    public HomeView()
    {
        InitializeComponent();
        // Verlaat je het beginscherm (bijvoorbeeld doordat je een kanaal opent), dan moet de meekijk-verbinding direct dicht.
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopHover(); };
        Unloaded += (_, _) => StopHover();
        DataContextChanged += (_, _) => UpdateLiveLimit();
        SizeChanged += (_, _) => FitPage();
    }

    private const double CardSlotWidth = 282; // kaart van 250, plus 20 rand van de knop en 12 ruimte
    private const int LiveRows = 2;

    private const double MinPageScale = 0.65; // kleiner wordt onleesbaar; dan liever scrollen

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => FitPage();

    /// <summary>
    /// Verkleint het hele beginscherm tot het zonder verticaal scrollen in het venster past. Kleiner geschaald passen er
    /// ook meer kaarten naast elkaar; de rijen zenders en planken volgen dat vanzelf.
    /// </summary>
    private void FitPage()
    {
        if (PageScroll.ActualHeight <= 0 || PageContent.ActualHeight <= 0) return;
        var margin = PageContent.Margin.Top + PageContent.Margin.Bottom; // de marge schaalt niet mee
        var scale = Math.Clamp((PageScroll.ActualHeight - margin) / PageContent.ActualHeight, MinPageScale, 1);
        if (PageContent.LayoutTransform is ScaleTransform current && Math.Abs(current.ScaleY - scale) < 0.005) return;
        PageContent.LayoutTransform = new ScaleTransform(scale, scale);
    }

    /// <summary>Altijd twee rijen zenders; een breder venster toont er meer naast elkaar.</summary>
    private void LiveGrid_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateLiveLimit();

    private void UpdateLiveLimit()
    {
        if (DataContext is not HomeViewModel home || !IsVisible || LiveGrid.ActualWidth <= 0) return;
        home.LiveLimit = LiveRows * Math.Max(1, (int)(LiveGrid.ActualWidth / CardSlotWidth));
    }

    /// <summary>Wijs je een kanaalkaart aan, dan kijkt de kaart na even wachten live mee (zonder geluid).</summary>
    private void LiveCard_MouseEnter(object sender, MouseEventArgs e)
    {
        StopHover();
        if (sender is not Button { DataContext: HomeCard { LiveUrl: not null } card } button) return;
        if (DataContext is not HomeViewModel home || !home.CanLivePreview(card)) return;
        if (FindFrame(button) is not { } image) return;

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer?.Stop();
            if (!home.CanLivePreview(card) || (Application.Current as App)?.Player?.LibVlc is not { } libVlc) return;
            try
            {
                var stream = new LiveHoverStream(libVlc, card.LiveUrl!);
                _hoverStream = stream;
                _hoverImage = image;
                image.Source = stream.Image;
                stream.FirstFrame += () => { if (ReferenceEquals(_hoverStream, stream)) image.Visibility = Visibility.Visible; };
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                StopHover();
            }
        };
        _hoverTimer.Start();
    }

    private void LiveCard_MouseLeave(object sender, MouseEventArgs e) => StopHover();

    private void StopHover()
    {
        _hoverTimer?.Stop();
        _hoverTimer = null;
        if (_hoverImage is not null)
        {
            _hoverImage.Visibility = Visibility.Collapsed;
            _hoverImage.Source = null;
            _hoverImage = null;
        }

        _hoverStream?.Dispose();
        _hoverStream = null;
    }

    private static Image? FindFrame(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Image { Name: "LiveFrame" } image) return image;
            if (FindFrame(child) is { } found) return found;
        }

        return null;
    }

    /// <summary>Opent het menu van een kaart (markeren als bekeken, verwijderen uit Verder kijken).</summary>
    private void CardMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || FindResource("CardMenu") is not ContextMenu menu) return;
        e.Handled = true; // niet ook de kaart zelf openen
        menu.DataContext = button.Tag ?? button.DataContext; // een menu erft de gegevens niet vanzelf
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Laat de pijlen van een plank alleen zien als er die kant op nog iets is.</summary>
    private void Shelf_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer shelf) return;
        Show("Back", shelf.HorizontalOffset > 1);
        Show("Forward", shelf.HorizontalOffset < shelf.ScrollableWidth - 1);

        void Show(string name, bool visible)
        {
            if (shelf.Template.FindName(name, shelf) is Button arrow) arrow.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ShelfBack_Click(object sender, RoutedEventArgs e) => Page(sender, -1);

    private void ShelfForward_Click(object sender, RoutedEventArgs e) => Page(sender, 1);

    /// <summary>Bladert één schermbreedte aan hele kaarten verder.</summary>
    private static void Page(object sender, int direction)
    {
        if (sender is not Button { TemplatedParent: ScrollViewer { Content: ItemsControl { Items.Count: > 0 } items } shelf }) return;
        var card = shelf.ExtentWidth / items.Items.Count;
        var step = Math.Max(1, Math.Floor(shelf.ViewportWidth / card)) * card;
        shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset + direction * step);
    }

    /// <summary>
    /// Een plank scrolt opzij, maar het muiswiel hoort de pagina omhoog en omlaag te scrollen
    /// (met Shift scrolt de plank zelf).
    /// </summary>
    private void Shelf_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer shelf) return;
        e.Handled = true;

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset - e.Delta);
            return;
        }
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset - e.Delta);
    }
}

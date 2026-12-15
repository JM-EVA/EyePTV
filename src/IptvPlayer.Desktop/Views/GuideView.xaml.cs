using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Desktop.Views;

public partial class GuideView : UserControl
{
    public GuideView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is GuideViewModel old) old.PropertyChanged -= OnViewModelChanged;
            if (e.NewValue is GuideViewModel vm) vm.PropertyChanged += OnViewModelChanged;
        };
        Loaded += (_, _) =>
        {
            ScrollToNow();
            // Een Popup staat boven alle vensters: dicht zodra de app niet meer voorop staat.
            if (Window.GetWindow(this) is { } window) { window.Deactivated -= OnDeactivated; window.Deactivated += OnDeactivated; }
        };
        IsVisibleChanged += (_, _) => CloseCard();
        _cardTimer.Tick += (_, _) =>
        {
            _cardTimer.Stop();
            if (_hovered is { IsMouseOver: true }) ShowCard(_hovered); else CloseCard();
        };
    }

    // Eén klokje voor openen (even stilstaan) en sluiten (tijd om van het blok naar het kaartje te gaan).
    private readonly DispatcherTimer _cardTimer = new();
    private Button? _hovered;

    private void OnDeactivated(object? sender, EventArgs e) => CloseCard();

    private void Wait(int milliseconds)
    {
        _cardTimer.Stop();
        _cardTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _cardTimer.Start();
    }

    private void Block_MouseEnter(object sender, MouseEventArgs e)
    {
        _hovered = (Button)sender;
        Wait(350);
    }

    private void Block_MouseLeave(object sender, MouseEventArgs e)
    {
        _hovered = null;
        Wait(250);
    }

    private void Card_MouseEnter(object sender, MouseEventArgs e) => _cardTimer.Stop();

    private void Block_Click(object sender, RoutedEventArgs e) => ShowCard((Button)sender);

    private Button? _opener;

    // Toetsenbord: Enter/spatie opent het kaartje en zet de focus erin; Esc sluit en geeft de focus terug.
    private void Block_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        e.Handled = true;
        ShowCard((Button)sender);
        Card.Child.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private void Card_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseCard();
        _opener?.Focus();
    }

    private void ShowCard(Button block)
    {
        _opener = block;
        if (block.DataContext is not GuideBlock guideBlock) return;
        _cardTimer.Stop();
        guideBlock.SelectCommand.Execute(null);
        Card.IsOpen = false;
        Card.PlacementTarget = block;
        Card.HorizontalOffset = Math.Max(0, Mouse.GetPosition(block).X - 40);
        Card.IsOpen = true;
    }

    private void CloseCard()
    {
        _cardTimer.Stop();
        _hovered = null;
        Card.IsOpen = false;
    }

    private TranslateTransform Shift => (TranslateTransform)Resources["GridShift"];

    // Het rooster is breder dan het scherm: de schuifbalk bepaalt hoever kop, rijen en "nu"-lijn zijn opgeschoven.
    private void UpdateRange()
    {
        if (DataContext is not GuideViewModel vm) return;
        var viewport = TimeArea.ActualWidth;
        HScroll.ViewportSize = viewport;
        HScroll.Maximum = Math.Max(0, vm.GridWidth - viewport);
        HScroll.LargeChange = Math.Max(100, viewport * 0.8);
    }

    private void SetOffset(double value)
    {
        HScroll.Value = Math.Clamp(value, 0, HScroll.Maximum);
        Shift.X = -HScroll.Value;
        CloseCard();
        (DataContext as GuideViewModel)?.ScrollTo(HScroll.Value);
    }

    private void ScrollToNow()
    {
        if (DataContext is not GuideViewModel vm) return;
        UpdateRange();
        SetOffset(vm.NowX - 150); // net voor "nu" beginnen
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GuideViewModel.GridWidth)) Dispatcher.BeginInvoke(ScrollToNow, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void TimeArea_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateRange();
        SetOffset(HScroll.Value);
    }

    private void HScroll_Scroll(object sender, System.Windows.Controls.Primitives.ScrollEventArgs e) => SetOffset(e.NewValue);

    // Shift + muiswiel (of een kantelwiel) schuift het rooster zijwaarts; het gewone wiel scrolt de zenders.
    private void GridList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        CloseCard();
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        SetOffset(HScroll.Value - e.Delta);
        e.Handled = true;
    }

    private void Now_Click(object sender, RoutedEventArgs e) => ScrollToNow();

    private void Back_Click(object sender, RoutedEventArgs e) => SetOffset(HScroll.Value - HScroll.LargeChange);

    private void Forward_Click(object sender, RoutedEventArgs e) => SetOffset(HScroll.Value + HScroll.LargeChange);

    // Ochtend / middag / avond / nacht: naar dat uur vandaag (lokale tijd).
    private void Part_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not GuideViewModel vm || sender is not Button { Tag: string hour }) return;
        var target = DateTime.Today.AddHours(int.Parse(hour));
        SetOffset(vm.XFor(target.ToUniversalTime()));
    }
}

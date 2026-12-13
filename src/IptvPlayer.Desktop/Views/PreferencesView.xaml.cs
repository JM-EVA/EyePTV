using System.Windows;
using System.Windows.Controls;
using IptvPlayer.Engine.ViewModels;

namespace IptvPlayer.Desktop.Views;

public partial class PreferencesView : UserControl
{
    public PreferencesView() => InitializeComponent();

    private SettingsViewModel? Vm => DataContext as SettingsViewModel;

}

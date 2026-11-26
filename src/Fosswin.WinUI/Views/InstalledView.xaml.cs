using System.Linq;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Fosswin.WinUI.ViewModels;

namespace Fosswin.WinUI.Views;

public sealed partial class InstalledView : Page
{
    private StoreViewModel Vm => ((MainWindow)App.Window).Vm;

    public InstalledView()
    {
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        await Vm.RefreshInstalledAsync();
        var mine = Vm.Packages.Where(p => p.Installed).ToList();
        Grid.ItemsSource = mine;
        Empty.Visibility = mine.Count == 0
            ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    private void OnSelected(object sender, SelectionChangedEventArgs args)
    {
        if (((GridView)sender).SelectedItem is PackageItem p)
        {
            ((MainWindow)App.Window).OpenDetail(p.Id);
            ((GridView)sender).SelectedIndex = -1;
        }
    }
}

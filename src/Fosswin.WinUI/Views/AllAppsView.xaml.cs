using System.Linq;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Fosswin.WinUI.ViewModels;

namespace Fosswin.WinUI.Views;

public sealed partial class AllAppsView : Page
{
    private StoreViewModel Vm => ((MainWindow)App.Window).Vm;

    public AllAppsView()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var param = e.Parameter as string;
        var items = param switch
        {
            null => Vm.Filter(),
            _ when param.StartsWith("search:") => Vm.Filter(query: param.Substring(7)),
            _ => Vm.Filter(category: param),
        };
        var list = items.ToList();
        Title.Text = param != null && param.StartsWith("search:")
            ? $"Results for “{param.Substring(7)}”"
            : param ?? "All apps";
        Grid.ItemsSource = list;
        Empty.Visibility = list.Count == 0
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

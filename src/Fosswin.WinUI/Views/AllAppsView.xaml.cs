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
        var items = e.Parameter switch
        {
            null => Vm.Filter(),
            string s when s.StartsWith("search:") => Vm.Filter(query: s.Substring(7)),
            string s => Vm.Filter(category: s),
            _ => Vm.Filter(),
        };
        var list = items.ToList();
        Title.Text = e.Parameter is string s && s.StartsWith("search:")
            ? $"Results for “{s.Substring(7)}”"
            : e.Parameter is string cat ? cat : "All apps";
        Grid.ItemsSource = list;
        Empty.Visibility = list.Count == 0
            ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    private void OnSelected(GridView sender, SelectionChangedEventArgs args)
    {
        if (sender.SelectedItem is PackageItem p)
        {
            ((MainWindow)App.Window).OpenDetail(p.Id);
            sender.SelectedIndex = -1;
        }
    }
}

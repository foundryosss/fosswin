using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Fosswin.WinUI.ViewModels;
using Fosswin.WinUI.Views;

namespace Fosswin.WinUI;

public sealed partial class MainWindow : Window
{
    public StoreViewModel Vm { get; } = new StoreViewModel();

    public MainWindow()
    {
        InitializeComponent();
        ContentFrame.Navigate(typeof(HomeView));
        Loaded += async (_, _) => await Vm.LoadAsync();
    }

    private async void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag)
            return;
        switch (tag)
        {
            case "home":
                ContentFrame.Navigate(typeof(HomeView));
                break;
            case "all":
                ContentFrame.Navigate(typeof(AllAppsView));
                break;
            case "installed":
                ContentFrame.Navigate(typeof(InstalledView));
                break;
            default:
                if (tag != "cats")
                    ContentFrame.Navigate(typeof(AllAppsView), tag);
                break;
        }
    }

    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var q = args.QueryText;
        if (!string.IsNullOrWhiteSpace(q))
            ContentFrame.Navigate(typeof(AllAppsView), "search:" + q);
    }

    public void OpenDetail(string id) => ContentFrame.Navigate(typeof(DetailView), id);

    public void RefreshCategories()
    {
        foreach (var c in Vm.Categories)
        {
            var nvi = new NavigationViewItem { Content = c, Tag = c };
            Nav.MenuItems.Add(nvi);
        }
    }
}

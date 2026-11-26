using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Fosswin.WinUI.ViewModels;

namespace Fosswin.WinUI.Views;

public sealed partial class HomeView : Page
{
    private StoreViewModel Vm => ((MainWindow)App.Window).Vm;

    public HomeView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await Vm.LoadAsync();
        HeroName.Text = Vm.Hero.Name;
        HeroSummary.Text = Vm.Hero.Summary;
        HeroButton.Content = Vm.Hero.Installed ? "Open" : "Get";
        HeroButton.Tag = Vm.Hero.Id;
        if (!string.IsNullOrEmpty(Vm.Hero.OgUrl))
            HeroImage.Source = new BitmapImage(new System.Uri(Vm.Hero.OgUrl));
    }

    private void OnHeroGet(object sender, RoutedEventArgs e)
    {
        if (HeroButton.Tag is string id)
            ((MainWindow)App.Window).OpenDetail(id);
    }

    private void OnCardSelected(object sender, SelectionChangedEventArgs args)
    {
        if (((GridView)sender).SelectedItem is PackageItem p)
        {
            ((MainWindow)App.Window).OpenDetail(p.Id);
            ((GridView)sender).SelectedIndex = -1;
        }
    }
}

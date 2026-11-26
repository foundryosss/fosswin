using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Fosswin.WinUI.ViewModels;

namespace Fosswin.WinUI.Views;

public sealed partial class DetailView : Page
{
    private StoreViewModel Vm => ((MainWindow)App.Window).Vm;
    private PackageItem? _item;

    public DetailView()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _item = Vm.Packages.FirstOrDefault(p => p.Id == (string)e.Parameter);
        if (_item == null) return;
        Name.Text = _item.Name;
        Meta.Text = $"{_item.Repo}  ·  {_item.License}  ·  {_item.Category}  ·  {(_item.Tag.Length > 0 ? "version " + _item.Tag : "latest release")}";
        About.Text = _item.Summary;
        Details.Text = $"Publisher: {_item.Repo}\nInstall type: {_item.InstallType}\nVerification: SHA-256 {_item.Checksum}\nHomepage: see GitHub repo";
        Chips.ItemsSource = _item.ReplacesText.Split(", ").Select(r => r.Trim()).Where(r => r.Length > 0 && r != "—").ToList();
        if (!string.IsNullOrEmpty(_item.IconUrl))
        {
            Icon.Source = new BitmapImage(new Uri(_item.IconUrl));
            IconTile.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(ParseColor(_item.BrandColor));
        }
        if (!string.IsNullOrEmpty(_item.OgUrl))
        {
            Shot1.Source = new BitmapImage(new Uri(_item.OgUrl));
            Shot2.Source = new BitmapImage(new Uri(_item.OgUrl + "&v=2"));
        }
        RefreshButton();
    }

    private void RefreshButton()
    {
        ActionButton.Content = _item!.Installed ? $"✓ Installed ({_item.InstalledTag}) — Uninstall" : "Get — free";
        ActionButton.Tag = _item.Installed ? "uninstall" : "install";
    }

    private async void OnAction(object sender, RoutedEventArgs e)
    {
        if (_item == null) return;
        ActionButton.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        JobLog.Visibility = Visibility.Visible;
        JobLog.Text = "";
        try
        {
            var log = await Vm.InstallAsync(_item.Id, uninstall: ActionButton.Tag as string == "uninstall");
            JobLog.Text = string.Join("\n", log);
            await Vm.RefreshInstalledAsync();
            _item = Vm.Packages.First(p => p.Id == _item.Id);
            RefreshButton();
        }
        catch (Exception ex)
        {
            JobLog.Text += "\nerror: " + ex.Message;
        }
        finally
        {
            Progress.Visibility = Visibility.Collapsed;
            ActionButton.IsEnabled = true;
        }
    }

    private void OnBack(object sender, RoutedEventArgs e) =>
        ((MainWindow)App.Window).ContentFrame.Navigate(typeof(HomeView));

    private static Microsoft.UI.Color ParseColor(string hex)
    {
        hex = (hex ?? "#0078D4").TrimStart('#');
        if (hex.Length == 6) hex = "FF" + hex;
        return Microsoft.UI.Color.FromArgb(
            Convert.ToByte(hex.Substring(0, 2), 16), Convert.ToByte(hex.Substring(2, 2), 16),
            Convert.ToByte(hex.Substring(4, 2), 16), Convert.ToByte(hex.Substring(6, 2), 16));
    }
}

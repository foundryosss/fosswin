using Microsoft.UI.Xaml;
using Fosswin.Core;

namespace Fosswin.WinUI;

public partial class App : Application
{
    public static Options CliOptions { get; } = new Options { Yes = true, QuietProgress = true };

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Window = new MainWindow();
        Window.Activate();
    }

    public new static MainWindow Window { get; private set; } = null!;
}

using Microsoft.UI.Xaml;
using Sked.Core;

namespace Sked;

public partial class App : Application
{
    public static AppState State { get; } = new(new Api(Api.ServerUrl()), Storage.Default());
    public static MainWindow? Window { get; private set; }

    public App()
    {
        InitializeComponent();
        // Keep a trace of crashes next to the cache; there is no console.
        UnhandledException += (_, e) =>
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sked");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "crash.log"), $"{DateTimeOffset.Now:O} {e.Exception}\n");
            }
            catch (IOException) { }
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Window = new MainWindow();
        Window.Activate();
    }
}

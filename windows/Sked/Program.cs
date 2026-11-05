using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Sked;

/// <summary>Single instance: a second launch focuses the existing window.</summary>
public static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (RedirectedToRunningInstance()) return 0;
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        return 0;
    }

    private static bool RedirectedToRunningInstance()
    {
        var main = AppInstance.FindOrRegisterForKey("ru.sked.app");
        if (main.IsCurrent)
        {
            main.Activated += (_, _) => App.Window?.DispatcherQueue.TryEnqueue(() => App.Window.BringToFront());
            return false;
        }
        // RedirectActivationToAsync must not block the STA thread it runs on.
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        Task.Run(() => main.RedirectActivationToAsync(activation).AsTask()).Wait();
        return true;
    }
}

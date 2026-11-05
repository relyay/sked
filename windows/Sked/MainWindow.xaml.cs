using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Sked.Core;
using Sked.Pages;
using Windows.Graphics;
using static Sked.Core.Strings;

namespace Sked;

/// <summary>
/// Fluent shell: Mica, a custom title bar with the back button, and a
/// NavigationView over Home, Schedule and Profile; onboarding replaces it
/// until there is a profile.
/// </summary>
public sealed partial class MainWindow : Window
{
    private static AppState State => App.State;

    private readonly Navigator _tabs = new();
    private readonly Navigator _onboarding = new();
    private bool? _hadProfile;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        AppWindow.SetIcon(Path.Combine(assets, "Sked.ico"));
        TitleIcon.ImageSource = new BitmapImage(new Uri(Path.Combine(assets, "Sked.png")));

        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(960 * scale), (int)(760 * scale)));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(360 * scale);
            presenter.PreferredMinimumHeight = (int)(480 * scale);
        }

        HomeItem.Content = T("tab.home");
        ScheduleItem.Content = T("tab.schedule");
        ProfileItem.Content = T("tab.profile");
        StaleRetry.Content = T("action.retry");

        TabHost.Content = _tabs.View;
        OnboardingHost.Content = _onboarding.View;
        _tabs.Changed += UpdateBackButton;
        _onboarding.Changed += UpdateBackButton;

        State.Changed += OnStateChanged;
        OnStateChanged();

        // Refresh on launch and every 5 minutes; the server polls the PDFs every
        // 2 minutes and 304s keep this cheap.
        _ = State.RefreshAsync();
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMinutes(5);
        timer.Tick += (_, _) => _ = State.RefreshAsync();
        timer.Start();
    }

    private Navigator Active => OnboardingHost.Visibility == Visibility.Visible ? _onboarding : _tabs;

    private void OnStateChanged()
    {
        // Switch between onboarding and the tabs only when the profile appears or
        // disappears, so onboarding input isn't rebuilt on unrelated changes.
        var has = State.Profile is not null;
        if (_hadProfile != has)
        {
            _hadProfile = has;
            Nav.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            OnboardingHost.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            if (has)
            {
                _onboarding.Reset(new Grid());
                if (ReferenceEquals(Nav.SelectedItem, HomeItem)) _tabs.Reset(new HomePage());
                else Nav.SelectedItem = HomeItem;
            }
            else
            {
                _onboarding.Reset(new OnboardingPage(_onboarding));
            }
            UpdateBackButton();
        }
        UpdateStaleBar();
    }

    private void UpdateStaleBar()
    {
        if (State.Stale is ApiError error)
        {
            StaleBar.Title = State.FetchedAt is DateTimeOffset at ? Tf("stale.title", Format.DateTime(at)) : "";
            StaleBar.Message = Format.ErrorTitle(error);
            StaleBar.IsOpen = true;
        }
        else
        {
            StaleBar.IsOpen = false;
        }
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        UIElement page = (args.SelectedItem as NavigationViewItem)?.Tag switch
        {
            "schedule" => new SchedulePage(),
            "profile" => new ProfilePage(_tabs),
            _ => new HomePage(),
        };
        _tabs.Reset(page);
    }

    private void OnNavDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args) =>
        AppTitleBar.IsPaneToggleButtonVisible = args.DisplayMode == NavigationViewDisplayMode.Minimal && Nav.Visibility == Visibility.Visible;

    private void OnPaneToggleRequested(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    private void OnBackRequested(TitleBar sender, object args) => Active.Pop();

    private void UpdateBackButton()
    {
        AppTitleBar.IsBackButtonEnabled = Active.CanGoBack;
        AppTitleBar.IsPaneToggleButtonVisible = Nav.DisplayMode == NavigationViewDisplayMode.Minimal && Nav.Visibility == Visibility.Visible;
    }

    private void OnStaleRetry(object sender, RoutedEventArgs e) => _ = State.RefreshAsync();

    /// <summary>A second launch of the app lands here.</summary>
    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;

namespace Sked;

/// <summary>
/// A state-driven stack of screens inside one host (a tab, or onboarding):
/// sub-screens such as Edit profile and the group picker are pushed on top and
/// popped with the title-bar back button. No Frame, so pages are plain classes.
/// </summary>
internal sealed class Navigator
{
    private readonly ContentControl _host = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly Stack<UIElement> _stack = new();

    public UIElement View => _host;
    public bool CanGoBack => _stack.Count > 1;
    public event Action? Changed;

    public void Reset(UIElement root)
    {
        _stack.Clear();
        Push(root);
    }

    public void Push(UIElement page)
    {
        _stack.Push(page);
        Show();
    }

    public bool Pop()
    {
        if (!CanGoBack) return false;
        _stack.Pop();
        Show();
        return true;
    }

    /// <summary>Back to the bottom-most screen.</summary>
    public void PopToRoot()
    {
        while (_stack.Count > 1) _stack.Pop();
        Show();
    }

    private void Show()
    {
        _host.Content = _stack.Peek();
        Changed?.Invoke();
    }
}

/// <summary>
/// A screen that rebuilds itself whenever <see cref="AppState"/> changes (and on
/// an optional timer), subscribed only while it is on screen.
/// </summary>
internal abstract class StatePage : UserControl
{
    protected static AppState State => App.State;
    private readonly TimeSpan? _tick;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _timer;
    private bool _attached;

    protected StatePage(TimeSpan? tick = null)
    {
        _tick = tick;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        Loaded += (_, _) =>
        {
            if (_attached) return;
            _attached = true;
            State.Changed += Render;
            if (_tick is TimeSpan interval)
            {
                _timer = DispatcherQueue.CreateTimer();
                _timer.Interval = interval;
                _timer.Tick += (_, _) => Render();
                _timer.Start();
            }
            Render();
        };
        Unloaded += (_, _) =>
        {
            // WinUI may raise a late Unloaded after the element was re-added.
            if (!_attached || IsLoaded) return;
            _attached = false;
            State.Changed -= Render;
            _timer?.Stop();
            _timer = null;
        };
    }

    protected abstract void Render();
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;

namespace Sked;

/// <summary>
/// A screen that rebuilds itself whenever <see cref="AppState"/> changes (and on
/// an optional timer), subscribed only while it is on screen.
/// </summary>
internal abstract partial class StatePage : UserControl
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

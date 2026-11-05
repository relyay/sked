using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>Schedule: a day with date chips, or the whole week.</summary>
internal sealed partial class SchedulePage : StatePage
{
    private enum Mode { Day, Week }

    private Mode _mode = Mode.Day;
    private string? _selected;
    private readonly SelectorBar _modes = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ContentControl _body = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _content;

    public SchedulePage() : base(TimeSpan.FromMinutes(1))
    {
        (_scroll, _content) = Ui.ScrollPage();
        var day = new SelectorBarItem { Text = T("schedule.day"), IsSelected = true };
        var week = new SelectorBarItem { Text = T("schedule.week") };
        _modes.Items.Add(day);
        _modes.Items.Add(week);
        _modes.SelectionChanged += (_, _) =>
        {
            var mode = _modes.SelectedItem == week ? Mode.Week : Mode.Day;
            if (mode == _mode) return;
            _mode = mode;
            _scroll.ChangeView(null, 0, null, disableAnimation: true);
            Render();
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(_modes);
        Grid.SetRow(_body, 1);
        root.Children.Add(_body);
        Content = root;
    }

    protected override void Render()
    {
        switch (State.Schedule)
        {
            case ScheduleState.Idle or ScheduleState.Loading:
                _body.Content = Ui.Loading();
                return;
            case ScheduleState.Failed(var error):
                _body.Content = Ui.Message(Format.ErrorTitle(error), Format.ErrorRecovery(error));
                return;
        }
        if (State.Query() is not ScheduleQuery query) return;
        var now = DateTimeOffset.UtcNow;
        var days = query.UpcomingDays(now);
        if (days.Count == 0)
        {
            _body.Content = Ui.Message(T("schedule.noDays"), T("schedule.noDaysHint"));
            return;
        }
        Ui.RebuildKeepingScroll(_scroll, _content, content =>
        {
            if (_mode == Mode.Day) DayView(content, query, days, now);
            else WeekView(content, query, days, now);
        });
        _body.Content = _scroll;
    }

    private void DayView(Panel content, ScheduleQuery query, List<Day> days, DateTimeOffset now)
    {
        var day = days.FirstOrDefault(d => d.Date == _selected) ?? days[0];

        // Date chips: today onwards, as far as the PDF goes.
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Padding = new Thickness(0, 0, 0, 12) };
        foreach (var chipDay in days)
        {
            var label = Ui.VStack(0, Centered(Format.ChipWeekday(chipDay), "CaptionTextBlockStyle"), Centered(Format.DayNumber(chipDay), "SubtitleTextBlockStyle"));
            var chip = new ToggleButton { Content = label, IsChecked = chipDay.Date == day.Date, MinWidth = 56, Padding = new Thickness(8, 6, 8, 6) };
            var description = string.Join(", ", new[] { Format.LongDay(chipDay), Format.RelativeDay(chipDay, now) }.OfType<string>());
            ToolTipService.SetToolTip(chip, description);
            AutomationProperties.SetName(chip, description);
            var date = chipDay.Date;
            chip.Click += (_, _) =>
            {
                _selected = date;
                // Rebuild after the toggle finishes processing.
                DispatcherQueue.TryEnqueue(Render);
            };
            chips.Children.Add(chip);
        }
        content.Children.Add(new ScrollViewer
        {
            Content = chips,
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        // "Пятница, 23 октября · сегодня · корпус 2".
        var title = string.Join(" · ", new[] { Format.LongDay(day), Format.RelativeDay(day, now), Format.Buildings(query.Buildings(day)) }.OfType<string>());
        content.Children.Add(Ui.Text(title, "SubtitleTextBlockStyle"));

        if (day.Date == Moscow.DayString(now) && query.NextLessonToday(now) is ScheduledLesson next)
        {
            var text = string.Join(" · ", T("schedule.next"), Format.PairNumber(next.Lesson), Format.Countdown(now, next.Start));
            content.Children.Add(Ui.Card(Ui.Text(text, "AccentStrongTextStyle")));
        }

        if (Ui.DayNotes(query.StartsAt(day), query.Lunches(day)) is StackPanel notes) content.Children.Add(notes);

        var lessons = query.Lessons(day);
        if (lessons.Count == 0)
        {
            var empty = Ui.Text(T("schedule.empty"), "SubtitleTextBlockStyle");
            empty.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Margin = new Thickness(0, 48, 0, 0);
            content.Children.Add(empty);
        }
        else
        {
            var list = new StackPanel { Spacing = 4 };
            foreach (var lesson in lessons) list.Children.Add(Ui.LessonRow(lesson));
            content.Children.Add(list);
        }
    }

    private static void WeekView(Panel content, ScheduleQuery query, List<Day> days, DateTimeOffset now)
    {
        foreach (var day in days)
        {
            // "Пт, 23.10 · сегодня · корпус 2".
            var header = string.Join(" · ", new[] { Format.ShortDay(day), Format.RelativeDay(day, now), Format.Buildings(query.Buildings(day)) }.OfType<string>());
            var card = Ui.VStack(8, Ui.Text(header, "BodyStrongTextBlockStyle"));
            if (Ui.DayNotes(query.StartsAt(day), query.Lunches(day)) is StackPanel notes) card.Children.Add(notes);
            var lessons = query.Lessons(day);
            if (lessons.Count == 0) card.Children.Add(Ui.Text(T("schedule.empty"), "SecondaryTextStyle"));
            foreach (var lesson in lessons) card.Children.Add(CompactRow(lesson));
            content.Children.Add(Ui.Card(card));
        }
    }

    /// <summary>Numbered circle, then subject, time range and place.</summary>
    private static Grid CompactRow(Lesson lesson)
    {
        var text = Ui.VStack(0, Ui.Text(lesson.Subject, "BodyStrongTextBlockStyle"), Ui.Text(Format.TimeRange(lesson), "SecondaryCaptionStyle"));
        text.VerticalAlignment = VerticalAlignment.Center;
        var place = Format.Place(lesson);
        if (place.Length > 0) text.Children.Add(Ui.Text(place, "SecondaryCaptionStyle"));
        var row = Ui.BadgeRow(Ui.PairBadge(lesson, compact: true), text, spacing: 12);
        row.Margin = new Thickness(0, 4, 0, 4);
        return row;
    }

    private static TextBlock Centered(string text, string style)
    {
        var t = Ui.Text(text, style);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.TextAlignment = TextAlignment.Center;
        return t;
    }
}

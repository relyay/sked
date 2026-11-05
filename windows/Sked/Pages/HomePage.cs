using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Sked.Core;
using static Sked.Core.Strings;

namespace Sked.Pages;

/// <summary>Home: greeting and the current / next class.</summary>
internal sealed class HomePage : StatePage
{
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _content;

    // Re-render every 30 s for the countdown.
    public HomePage() : base(TimeSpan.FromSeconds(30)) => (_scroll, _content) = Ui.ScrollPage();

    protected override void Render()
    {
        switch (State.Schedule)
        {
            case ScheduleState.Idle or ScheduleState.Loading:
                Content = Ui.Loading();
                break;
            case ScheduleState.Failed(var error):
                Content = Ui.Message(Format.ErrorTitle(error), Format.ErrorRecovery(error), () => _ = State.RefreshAsync());
                break;
            case ScheduleState.Loaded:
                _content.Children.Clear();
                _content.Children.Add(Ui.PageTitle(Format.Greeting(State.Profile?.FullName ?? "")));
                if (State.Query() is ScheduleQuery query)
                {
                    var now = DateTimeOffset.UtcNow;
                    _content.Children.Add(CurrentCard(query.Current(now), now));
                }
                Content = _scroll;
                break;
        }
    }

    private static Border CurrentCard(CurrentLessonState state, DateTimeOffset now)
    {
        var card = state switch
        {
            CurrentLessonState.Ongoing(var s) => LessonCard(s, T("home.ongoing"), ongoing: true),
            CurrentLessonState.Upcoming(var s) => LessonCard(s, Format.Countdown(now, s.Start), ongoing: false),
            CurrentLessonState.FinishedForToday => Ui.Card(Ui.Text(T("home.finished"), "SubtitleTextBlockStyle")),
            _ => Ui.Card(Ui.Text(T("home.noLessonsToday"), "SubtitleTextBlockStyle")),
        };
        card.Padding = new Thickness(20);
        AutomationProperties.SetAutomationId(card, "home.currentLesson");
        return card;
    }

    private static Border LessonCard(ScheduledLesson s, string status, bool ongoing)
    {
        var lesson = s.Lesson;
        var body = Ui.VStack(6,
            Ui.Text(T("home.nextLesson").ToUpperInvariant(), "SecondaryCaptionStyle"),
            Ui.Text(Format.Headline(lesson, lesson.BuildingOr(s.Day.Building)), "SubtitleTextBlockStyle"));
        if (lesson.Teacher is string teacher) body.Children.Add(Ui.Text(teacher, "SecondaryTextStyle"));
        if (lesson.Subgroup is int sub) body.Children.Add(Ui.Text(Format.SubgroupName(SubgroupExtensions.SubgroupOf(sub)), "SecondaryTextStyle"));
        var statusText = Ui.Text(status, ongoing ? "SuccessStrongTextStyle" : "AccentStrongTextStyle");
        statusText.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(statusText);
        var card = Ui.Card(body);
        // Screen readers read the card as a whole.
        AutomationProperties.SetName(card, string.Join(", ", body.Children.OfType<TextBlock>().Select(t => t.Text)));
        return card;
    }
}

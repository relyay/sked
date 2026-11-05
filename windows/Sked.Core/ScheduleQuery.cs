using System.Globalization;
using System.Text.RegularExpressions;

namespace Sked.Core;

/// <summary>
/// The college works on Moscow time; "today" is computed in Europe/Moscow so a
/// computer in another zone does not shift the schedule.
/// </summary>
public static partial class Moscow
{
    public static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        // IANA id (ICU), then the Windows id; Moscow has been UTC+3 without DST
        // since 2014, so a fixed offset is the last resort.
        foreach (var id in new[] { "Europe/Moscow", "Russian Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("MSK", TimeSpan.FromHours(3), "Moscow", "MSK");
    }

    public static DateOnly Date(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);

    /// <summary>"YYYY-MM-DD" of <paramref name="now"/> in Moscow.</summary>
    public static string DayString(DateTimeOffset now) => DateString(Date(now));

    public static string DateString(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly? ParseDate(string day) =>
        DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>A Moscow wall-clock time ("HH:mm") on a given day.</summary>
    public static DateTimeOffset? Time(string day, string time)
    {
        if (ParseDate(day) is not DateOnly date) return null;
        var parts = time.Split(':');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var h)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
            || h > 23 || m > 59)
            return null;
        var local = date.ToDateTime(new TimeOnly(h, m));
        return new DateTimeOffset(local, Zone.GetUtcOffset(local));
    }

    [GeneratedRegex(@"(\.\d{7})\d+")]
    private static partial Regex ExtraFraction();

    /// <summary>RFC 3339 from Go (up to 9 fractional digits; .NET parses at most 7).</summary>
    public static DateTimeOffset? ParseTimestamp(string text) =>
        DateTimeOffset.TryParse(ExtraFraction().Replace(text, "$1"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t
            : null;
}

/// <summary>A lesson placed on the timeline.</summary>
public sealed record ScheduledLesson(Lesson Lesson, Day Day, DateTimeOffset Start, DateTimeOffset End);

/// <summary>What the "next class" card shows.</summary>
public abstract record CurrentLessonState
{
    public sealed record Ongoing(ScheduledLesson Lesson) : CurrentLessonState;
    public sealed record Upcoming(ScheduledLesson Lesson) : CurrentLessonState;
    /// <summary>Today had lessons and all of them are over.</summary>
    public sealed record FinishedForToday : CurrentLessonState;
    /// <summary>No lessons today at all (weekend or empty day).</summary>
    public sealed record NoLessonsToday : CurrentLessonState;
}

/// <summary>
/// Answers schedule questions for one group and subgroup. Mirrors SkedCore
/// (iOS), ru.sked.app.core (Android) and desktop/src/core (Linux).
/// </summary>
public sealed class ScheduleQuery
{
    /// <summary>A lesson without an end time lasts a standard pair.</summary>
    private static readonly TimeSpan DefaultLength = TimeSpan.FromMinutes(90);

    public IReadOnlyList<Day> Days { get; }
    public string Group { get; }
    public Subgroup Subgroup { get; }

    public ScheduleQuery(IEnumerable<Day> days, string group, Subgroup subgroup)
    {
        Days = days.OrderBy(d => d.Date, StringComparer.Ordinal).ToList();
        Group = group;
        Subgroup = subgroup;
    }

    public GroupDay? GroupDay(Day day) => day.Groups.FirstOrDefault(g => g.Group == Group);

    /// <summary>Whole-group lessons plus the user's subgroup; everything with no subgroup chosen.</summary>
    public List<Lesson> Lessons(Day day) =>
        (GroupDay(day)?.Lessons ?? [])
            .Where(IsVisible)
            .OrderBy(l => l.Pair)
            .ThenBy(l => l.Subgroup ?? 0)
            .ToList();

    public bool IsVisible(Lesson lesson) =>
        Subgroup == Subgroup.Unspecified || lesson.Subgroup is null || lesson.Subgroup == Subgroup.Number();

    private bool IsVisible(Note note) =>
        Subgroup == Subgroup.Unspecified || note.Subgroup is null || note.Subgroup == Subgroup.Number();

    /// <summary>Buildings the user goes to on a day, from the lessons themselves.</summary>
    public List<int> Buildings(Day day)
    {
        var list = Lessons(day).Select(l => l.BuildingOr(day.Building)).Distinct().Order().ToList();
        return list.Count == 0 ? [day.Building] : list;
    }

    /// <summary>
    /// "Classes start at …" («Занятия начинаются с …») for the user's subgroup,
    /// only when it says something the lessons don't: hidden when the first
    /// in-person class already starts at that time (the server aligns derived
    /// Saturday times with it) or when there is no in-person class that day.
    /// </summary>
    public string? StartsAt(Day day)
    {
        var time = GroupDay(day)?.Notes.FirstOrDefault(n => n.Kind == NoteKind.StartsAt && IsVisible(n))?.Time;
        if (time is null) return null;
        var firstInPerson = Lessons(day)
            .Where(l => !l.IsRemote && l.Start.Length > 0)
            .Select(l => l.Start)
            .Order(StringComparer.Ordinal)
            .FirstOrDefault();
        return firstInPerson is not null && firstInPerson != time ? time : null;
    }

    /// <summary>
    /// Lunch breaks for the user's subgroup, without duplicates (the PDF often
    /// repeats the same lunch in both subgroup columns), earliest first.
    /// </summary>
    public List<Note> Lunches(Day day) =>
        (GroupDay(day)?.Notes ?? [])
            .Where(n => n.Kind == NoteKind.Lunch && n.Time is not null && IsVisible(n))
            .DistinctBy(n => (n.Time, n.EndTime))
            .OrderBy(n => n.Time, StringComparer.Ordinal)
            .ToList();

    public Day? Day(DateTimeOffset now)
    {
        var key = Moscow.DayString(now);
        return Days.FirstOrDefault(d => d.Date == key);
    }

    /// <summary>Days from today on, as far as the PDF goes.</summary>
    public List<Day> UpcomingDays(DateTimeOffset now)
    {
        var today = Moscow.DayString(now);
        return Days.Where(d => string.CompareOrdinal(d.Date, today) >= 0).ToList();
    }

    public ScheduledLesson? Scheduled(Lesson lesson, Day day)
    {
        if (Moscow.Time(day.Date, lesson.Start) is not DateTimeOffset start) return null;
        var end = lesson.End is string e && Moscow.Time(day.Date, e) is DateTimeOffset t ? t : start + DefaultLength;
        return new ScheduledLesson(lesson, day, start, end);
    }

    private List<ScheduledLesson> Timeline(Day day) =>
        Lessons(day).Select(l => Scheduled(l, day)).OfType<ScheduledLesson>().OrderBy(s => s.Start).ToList();

    public CurrentLessonState Current(DateTimeOffset now)
    {
        if (Day(now) is not Day today) return new CurrentLessonState.NoLessonsToday();
        var timeline = Timeline(today);
        if (timeline.Count == 0) return new CurrentLessonState.NoLessonsToday();
        if (timeline.FirstOrDefault(s => s.Start <= now && now < s.End) is ScheduledLesson ongoing)
            return new CurrentLessonState.Ongoing(ongoing);
        if (timeline.FirstOrDefault(s => s.Start > now) is ScheduledLesson next)
            return new CurrentLessonState.Upcoming(next);
        return new CurrentLessonState.FinishedForToday();
    }

    /// <summary>The next upcoming lesson after <paramref name="now"/>, today only.</summary>
    public ScheduledLesson? NextLessonToday(DateTimeOffset now) =>
        Day(now) is Day today ? Timeline(today).FirstOrDefault(s => s.Start > now) : null;
}

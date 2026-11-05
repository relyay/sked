using System.Globalization;
using static Sked.Core.Strings;

namespace Sked.Core;

/// <summary>User-facing formatting of schedule data, in the UI language.</summary>
public static class Format
{
    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>"08:30 – 10:00".</summary>
    public static string TimeRange(Lesson lesson) =>
        lesson.End is string end ? $"{lesson.Start} – {end}" : lesson.Start;

    /// <summary>"каб. 15/2 · Петров С.И." or "дистант · Петров С.И.".</summary>
    public static string Place(Lesson lesson)
    {
        var parts = new List<string>();
        if (lesson.IsRemote) parts.Add(T("lesson.remote"));
        else if (lesson.Room is string room) parts.Add(Tf("lesson.room", room));
        if (lesson.Teacher is string teacher) parts.Add(teacher);
        return string.Join(" · ", parts);
    }

    public static string PairNumber(Lesson lesson) => Tf("lesson.pairNumber", lesson.PairLabel);

    /// <summary>"начнётся через 2 ч 13 мин"; rounds up so it never says "0 мин".</summary>
    public static string Countdown(DateTimeOffset now, DateTimeOffset target)
    {
        var seconds = target.ToUnixTimeSeconds() - now.ToUnixTimeSeconds();
        var minutes = Math.Max((seconds + 59) / 60, 1);
        var text = minutes >= 24 * 60 ? Tf("duration.dh", N(minutes / 1440), N(minutes % 1440 / 60))
            : minutes >= 60 ? Tf("duration.hm", N(minutes / 60), N(minutes % 60))
            : Tf("duration.m", N(minutes));
        return Tf("countdown.in", text);
    }

    public static string Building(int number) => Tf("building.short", N(number));

    /// <summary>"корпус 1" or "корпуса 1, 2" when a day spans both.</summary>
    public static string Buildings(IReadOnlyList<int> numbers) =>
        numbers.Count > 1
            ? Tf("building.many", string.Join(", ", numbers.Select(N)))
            : Building(numbers.Count > 0 ? numbers[0] : 0);

    /// <summary>"Обед 10:55–11:20", or "Обед с 10:55" when the PDF gives no end.</summary>
    public static string Lunch(Note note) => (note.Time, note.EndTime) switch
    {
        (string time, string end) => Tf("lunch.range", time, end),
        (string time, null) => Tf("lunch.from", time),
        _ => note.Text,
    };

    public static string SubgroupName(Subgroup subgroup) =>
        subgroup == Subgroup.Unspecified ? T("subgroup.unspecified") : Tf("subgroup.badge", N(subgroup.Number()));

    private static readonly string[] RuWeekdays = ["понедельник", "вторник", "среда", "четверг", "пятница", "суббота", "воскресенье"];
    private static readonly string[] RuWeekdaysShort = ["пн", "вт", "ср", "чт", "пт", "сб", "вс"];
    private static readonly string[] EnWeekdays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
    private static readonly string[] EnWeekdaysShort = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    // Genitive, as in "23 октября".
    private static readonly string[] RuMonths =
        ["января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря"];
    private static readonly string[] RuMonthsShort =
        ["янв.", "февр.", "мар.", "апр.", "мая", "июн.", "июл.", "авг.", "сент.", "окт.", "нояб.", "дек."];
    private static readonly string[] EnMonths =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] EnMonthsShort = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>Monday = 0.</summary>
    private static int WeekdayIndex(DayOfWeek w) => ((int)w + 6) % 7;

    private static string Capitalized(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>"Пятница, 23 октября" / "Friday, October 23".</summary>
    public static string LongDay(Day day)
    {
        if (Moscow.ParseDate(day.Date) is not DateOnly d) return day.Date;
        var (w, m) = (WeekdayIndex(d.DayOfWeek), d.Month - 1);
        return Strings.Lang == Lang.Ru
            ? $"{Capitalized(RuWeekdays[w])}, {d.Day} {RuMonths[m]}"
            : $"{EnWeekdays[w]}, {EnMonths[m]} {d.Day}";
    }

    /// <summary>"Пт, 23.10".</summary>
    public static string ShortDay(Day day) =>
        Moscow.ParseDate(day.Date) is DateOnly d ? $"{ChipWeekday(day)}, {d.Day:00}.{d.Month:00}" : day.Date;

    /// <summary>"Пт" / "Fri".</summary>
    public static string ChipWeekday(Day day)
    {
        if (Moscow.ParseDate(day.Date) is not DateOnly d) return "";
        var w = WeekdayIndex(d.DayOfWeek);
        return Strings.Lang == Lang.Ru ? Capitalized(RuWeekdaysShort[w]) : EnWeekdaysShort[w];
    }

    public static string DayNumber(Day day) => Moscow.ParseDate(day.Date) is DateOnly d ? N(d.Day) : "";

    /// <summary>"сегодня" / "завтра" relative to now, or null.</summary>
    public static string? RelativeDay(Day day, DateTimeOffset now)
    {
        var today = Moscow.Date(now);
        if (day.Date == Moscow.DateString(today)) return T("day.today");
        if (day.Date == Moscow.DateString(today.AddDays(1))) return T("day.tomorrow");
        return null;
    }

    /// <summary>"23 окт., 12:29" in the computer's time zone.</summary>
    public static string DateTime(DateTimeOffset ts)
    {
        var z = TimeZoneInfo.ConvertTime(ts, TimeZoneInfo.Local);
        var m = z.Month - 1;
        return Strings.Lang == Lang.Ru
            ? $"{z.Day} {RuMonthsShort[m]}, {z.Hour:00}:{z.Minute:00}"
            : $"{EnMonthsShort[m]} {z.Day}, {z.Hour:00}:{z.Minute:00}";
    }

    public static string ErrorTitle(ApiError error) => error switch
    {
        ApiError.CannotConnect c => Tf("error.cannotConnect", c.Host),
        ApiError.TimedOut => T("error.timedOut"),
        ApiError.Offline => T("error.offline"),
        ApiError.NotLoadedYet => T("error.notLoadedYet"),
        ApiError.Server { Message: string m } s => Tf("error.serverMessage", N(s.Status), m),
        ApiError.Server s => Tf("error.server", N(s.Status)),
        _ => T("error.badResponse"),
    };

    public static string ErrorRecovery(ApiError error) => error switch
    {
        ApiError.CannotConnect => T("error.recovery.checkServer"),
        ApiError.Offline => T("error.recovery.offline"),
        _ => T("error.recovery.retryLater"),
    };

    /// <summary>"Привет, Имя" from "Фамилия Имя Отчество".</summary>
    public static string Greeting(string fullName)
    {
        var words = fullName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length switch
        {
            0 => T("tab.home"),
            1 => Tf("home.greeting", words[0]),
            _ => Tf("home.greeting", words[1]),
        };
    }

    /// <summary>"Фамилия Имя Отчество" → "Имя Фамилия", so the avatar shows "ИФ".</summary>
    public static string AvatarName(string fullName)
    {
        var words = fullName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 2 ? $"{words[1]} {words[0]}" : fullName;
    }

    /// <summary>"2 пара · ОБиЗР · 14:30 · корпус 2, каб. 15/2".</summary>
    public static string Headline(Lesson lesson, int building)
    {
        var place = lesson.IsRemote ? T("lesson.remote")
            : lesson.Room is string room ? Tf("home.buildingRoom", N(building), room)
            : Building(building);
        return string.Join(" · ", PairNumber(lesson), lesson.Subject, lesson.Start, place);
    }
}

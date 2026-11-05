// Mirrors ios/Tests/SkedCoreTests, android/app/src/test and linux/src/core/tests.rs
// so all clients follow the same rules.

using Sked.Core;

namespace Sked.Core.Tests;

[TestClass]
public sealed class ScheduleQueryTests
{
    private static DateTimeOffset MoscowAt(string day, string time) => Moscow.Time(day, time)!.Value;

    private static Lesson L(int pair, string start, string end, string subject) =>
        new() { Pair = pair, Start = start, End = end, Subject = subject };

    private static Day Friday() => new()
    {
        Date = "2026-10-23",
        Building = 1,
        Groups =
        [
            new GroupDay
            {
                Group = "ИСП-225а",
                Lessons =
                [
                    L(1, "08:30", "10:00", "ОСиС") with { Room = "17/1", Subgroup = 1 },
                    L(2, "10:10", "11:40", "Ино. в проф.деят.") with { Room = "119/1", Subgroup = 2 },
                    L(3, "12:10", "13:40", "ПОПД") with { Room = "24/1" },
                    L(4, "13:50", "15:20", "ОСиС") with { Room = "17/1", Subgroup = 2 },
                ],
            },
        ],
    };

    private static Day Saturday() => new()
    {
        Date = "2026-10-24",
        Building = 1,
        Groups =
        [
            new GroupDay
            {
                Group = "ИСП-225а",
                Lessons =
                [
                    L(3, "12:10", "13:10", "ПОПД") with { Room = "24/1", Subgroup = 2 },
                    L(5, "15:40", "17:10", "ОСиС") with { IsRemote = true, Subgroup = 2, TimeSource = "bells" },
                ],
                Notes = [new Note { Kind = NoteKind.StartsAt, Text = "Занятия начинаются с 11:10", Time = "11:10", Subgroup = 2 }],
            },
        ],
    };

    private static Day Monday() => new()
    {
        Date = "2026-10-26",
        Building = 1,
        Groups =
        [
            new GroupDay
            {
                Group = "ИСП-225а",
                Lessons = [L(2, "10:10", "11:40", "ПОПД") with { Room = "24/1" }, L(3, "12:10", "13:40", "ПОПД") with { Room = "24/1" }],
            },
        ],
    };

    private static ScheduleQuery Query(Subgroup subgroup) => new([Monday(), Saturday(), Friday()], "ИСП-225а", subgroup);

    [TestMethod]
    public void OngoingLesson()
    {
        var state = Query(Subgroup.First).Current(MoscowAt("2026-10-23", "09:00"));
        Assert.AreEqual(1, ((CurrentLessonState.Ongoing)state).Lesson.Lesson.Pair);
    }

    [TestMethod]
    public void SkipsOtherSubgroup()
    {
        // Subgroup 1 has nothing in pair 2, so after pair 1 the next is pair 3.
        var state = Query(Subgroup.First).Current(MoscowAt("2026-10-23", "10:05"));
        Assert.AreEqual(3, ((CurrentLessonState.Upcoming)state).Lesson.Lesson.Pair);
    }

    [TestMethod]
    public void BreakBetweenPairsIsUpcoming()
    {
        var next = ((CurrentLessonState.Upcoming)Query(Subgroup.Second).Current(MoscowAt("2026-10-23", "10:00"))).Lesson;
        Assert.AreEqual(2, next.Lesson.Pair);
        Assert.AreEqual(MoscowAt("2026-10-23", "10:10"), next.Start);
    }

    [TestMethod]
    public void FinishedForToday() =>
        Assert.AreEqual(new CurrentLessonState.FinishedForToday(), Query(Subgroup.First).Current(MoscowAt("2026-10-23", "13:40")));

    [TestMethod]
    public void NoLessonsOnSunday() =>
        Assert.AreEqual(new CurrentLessonState.NoLessonsToday(), Query(Subgroup.First).Current(MoscowAt("2026-10-25", "09:00")));

    [TestMethod]
    public void UnknownGroupHasNoLessons()
    {
        var q = new ScheduleQuery([Friday()], "НЕТ-000", Subgroup.Unspecified);
        Assert.AreEqual(new CurrentLessonState.NoLessonsToday(), q.Current(MoscowAt("2026-10-23", "09:00")));
    }

    [TestMethod]
    public void OtherSubgroupIsHidden() =>
        CollectionAssert.AreEqual(new[] { 1, 3 }, Query(Subgroup.First).Lessons(Friday()).Select(l => l.Pair).ToArray());

    [TestMethod]
    public void UnspecifiedSubgroupSeesEverything() =>
        Assert.HasCount(4, Query(Subgroup.Unspecified).Lessons(Friday()));

    [TestMethod]
    public void TodayUsesMoscowNotLocalZone()
    {
        // 23:30 in Moscow on Friday is already Saturday in Vladivostok.
        var lateFriday = MoscowAt("2026-10-23", "23:30");
        var vladivostok = TimeZoneInfo.FindSystemTimeZoneById("Asia/Vladivostok");
        Assert.AreEqual(24, TimeZoneInfo.ConvertTime(lateFriday, vladivostok).Day);
        Assert.AreEqual("2026-10-23", Query(Subgroup.First).Day(lateFriday)?.Date);
    }

    [TestMethod]
    public void StartsAtFollowsSubgroup()
    {
        // Subgroup 2's first in-person class is at 12:10, later than the note.
        Assert.AreEqual("11:10", Query(Subgroup.Second).StartsAt(Saturday()));
        Assert.IsNull(Query(Subgroup.First).StartsAt(Saturday()));
    }

    [TestMethod]
    public void StartsAtHiddenWhenRedundant()
    {
        var note = new Note { Kind = NoteKind.StartsAt, Text = "Занятия начинаются с 11:50", Time = "11:50" };
        var day = new Day
        {
            Date = "2026-10-24",
            Building = 2,
            Groups =
            [
                new GroupDay
                {
                    Group = "ИСП-225ис",
                    Lessons =
                    [
                        L(1, "09:00", "10:00", "ПОПД") with { IsRemote = true },
                        L(3, "11:50", "12:50", "Физ. культура") with { Room = "СЗ/2", TimeSource = "startsAt" },
                    ],
                    Notes = [note],
                },
            ],
        };
        var remoteOnly = new Day
        {
            Date = "2026-10-31",
            Building = 2,
            Groups = [new GroupDay { Group = "ИСП-225ис", Lessons = [L(1, "09:00", "10:00", "ПОПД") with { IsRemote = true }], Notes = [note] }],
        };
        var q = new ScheduleQuery([day, remoteOnly], "ИСП-225ис", Subgroup.Unspecified);
        Assert.IsNull(q.StartsAt(day));
        Assert.IsNull(q.StartsAt(remoteOnly));
    }

    private static Note Lunch(string time, string end, int pair, int subgroup) =>
        new() { Kind = NoteKind.Lunch, Text = $"Обед {time}-{end}", Time = time, EndTime = end, Pair = pair, Subgroup = subgroup };

    private static Day LunchDay() => new()
    {
        Date = "2026-10-23",
        Building = 1,
        Groups =
        [
            new GroupDay
            {
                Group = "ДО-324",
                Notes =
                [
                    Lunch("10:55", "11:20", 3, 1),
                    Lunch("10:55", "11:20", 5, 2),
                    Lunch("11:40", "12:10", 4, 2),
                    new Note { Kind = NoteKind.StartsAt, Text = "Занятия начинаются с 11:10", Time = "11:10" },
                ],
            },
        ],
    };

    [TestMethod]
    public void LunchesFilterBySubgroup()
    {
        var q = new ScheduleQuery([LunchDay()], "ДО-324", Subgroup.First);
        CollectionAssert.AreEqual(new[] { "10:55" }, q.Lunches(LunchDay()).Select(n => n.Time).ToArray());
    }

    [TestMethod]
    public void LunchesDeduplicateAcrossSubgroups()
    {
        var q = new ScheduleQuery([LunchDay()], "ДО-324", Subgroup.Unspecified);
        CollectionAssert.AreEqual(new[] { "10:55", "11:40" }, q.Lunches(LunchDay()).Select(n => n.Time).ToArray());
    }

    [TestMethod]
    public void ZeroBuildingFallsBackToDay()
    {
        Assert.AreEqual(2, (L(1, "08:30", "10:00", "X") with { Building = 0 }).BuildingOr(2));
        Assert.AreEqual(1, (L(1, "08:30", "10:00", "X") with { Building = 1 }).BuildingOr(2));
    }

    [TestMethod]
    public void BuildingComesFromLessons()
    {
        var day = new Day
        {
            Date = "2026-10-24",
            Building = 1,
            Groups =
            [
                new GroupDay
                {
                    Group = "ИСП-225ис",
                    Lessons =
                    [
                        L(1, "09:00", "10:00", "ПОПД") with { Building = 2, IsRemote = true },
                        L(3, "11:50", "12:50", "Физ. культура") with { Building = 2, Room = "СЗ/2" },
                    ],
                },
            ],
        };
        CollectionAssert.AreEqual(new[] { 2 }, new ScheduleQuery([day], "ИСП-225ис", Subgroup.Unspecified).Buildings(day).ToArray());
    }

    [TestMethod]
    public void DecodesServerPayload()
    {
        const string json = """
            {"group":"ЭСС-225","parsedAt":"2026-10-23T12:10:49.316279998+03:00",
             "sourceModified":"2026-10-23T08:52:17Z",
             "days":[{"date":"2026-10-24","weekday":"суббота","building":1,"groups":[{"group":"ЭСС-225",
               "lessons":[{"pair":1,"building":2,"pairTo":6,"start":"08:30","end":"18:50","subject":"Экзамен","isRemote":false,"timeSource":"bells"}],
               "notes":[{"kind":"somethingNew","text":"?"}]}]}]}
            """;
        var r = Json.Parse<ScheduleResponse>(json)!;
        var group = r.Days[0].Groups[0];
        Assert.AreEqual("1–6", group.Lessons[0].PairLabel);
        Assert.AreEqual(NoteKind.Other, group.Notes[0].Kind);
        Assert.AreEqual(2, group.Lessons[0].Building);
        Assert.AreEqual(1_792_746_649_316, Moscow.ParseTimestamp(r.ParsedAt)!.Value.ToUnixTimeMilliseconds());
    }

    [TestMethod]
    public void MissingFieldsKeepDefaults()
    {
        // The server omits empty "notes" (Go omitempty) and optional lesson fields.
        const string json = """
            {"parsedAt":"2026-10-23T12:10:49Z","days":[{"date":"2026-10-23","groups":[{"group":"СИС-126","lessons":[{"pair":1,"subject":"X"}]}]}]}
            """;
        var r = Json.Parse<ScheduleResponse>(json)!;
        var group = r.Days[0].Groups[0];
        Assert.IsNotNull(group.Notes);
        Assert.HasCount(0, group.Notes);
        Assert.AreEqual("", group.Lessons[0].Start);
        var q = new ScheduleQuery(r.Days, "СИС-126", Subgroup.Unspecified);
        Assert.IsNull(q.StartsAt(r.Days[0]));
        Assert.HasCount(0, q.Lunches(r.Days[0]));
    }

    private static readonly List<GroupInfo> Groups = [new GroupInfo { Name = "ИСП-225а", Course = 2, Buildings = [1, 2] }];

    [TestMethod]
    public void RequiresName()
    {
        var draft = new ProfileDraft { FullName = "   ", Group = "ИСП-225а" };
        Assert.AreEqual(DraftProblem.EmptyName, draft.Validate(Groups).Problem);
    }

    [TestMethod]
    public void GroupMustComeFromServerList()
    {
        Assert.AreEqual(DraftProblem.UnknownGroup, new ProfileDraft { FullName = "Иванов Иван", Group = "ИСП-999" }.Validate(Groups).Problem);
        var (profile, problem) = new ProfileDraft { FullName = "Иванов Иван", Group = "ИСП-225а", Subgroup = Subgroup.Second }.Validate(Groups);
        Assert.IsNull(problem);
        Assert.AreEqual(new Profile { FullName = "Иванов Иван", Group = "ИСП-225а", Course = 2, Subgroup = Subgroup.Second }, profile);
    }
}

[TestClass]
public sealed class StringsTests
{
    [TestMethod]
    public void PicksLanguageFromUiCulture()
    {
        Assert.AreEqual(Lang.Ru, Strings.LangFor("ru-RU"));
        Assert.AreEqual(Lang.Ru, Strings.LangFor("ru"));
        Assert.AreEqual(Lang.En, Strings.LangFor("en-US"));
        Assert.AreEqual(Lang.En, Strings.LangFor("de-DE"));
        // Invariant culture: untranslated, i.e. English.
        Assert.AreEqual(Lang.En, Strings.LangFor(""));
    }

    [TestMethod]
    public void ProfileRoundTripsThroughJson()
    {
        var profile = new Profile { FullName = "Иванов Иван", Group = "ИСП-225а", Course = 2, Subgroup = Subgroup.Second };
        Assert.AreEqual(profile, Json.Parse<Profile>(Json.Write(profile)));
    }
}

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Sked.Core;

/// <summary>A pair (or a run of pairs merged into one cell) as served by <c>GET /schedule</c>.</summary>
public sealed record Lesson
{
    public int Pair { get; set; }
    /// <summary>Building of this pair; a group may change buildings between days.</summary>
    public int? Building { get; set; }
    /// <summary>Last pair of a cell that spans several pairs, e.g. an exam.</summary>
    public int? PairTo { get; set; }
    /// <summary>"HH:mm", Europe/Moscow.</summary>
    public string Start { get; set; } = "";
    public string? End { get; set; }
    public string Subject { get; set; } = "";
    public string? Teacher { get; set; }
    public string? Room { get; set; }
    public bool IsRemote { get; set; }
    /// <summary><c>null</c> means the whole group.</summary>
    public int? Subgroup { get; set; }
    public string? Note { get; set; }
    /// <summary>Set when the PDF had no time for this pair and the server derived it.</summary>
    public string? TimeSource { get; set; }

    /// <summary>"2" or "1–6" for merged cells.</summary>
    [JsonIgnore]
    public string PairLabel => PairTo is int to && to != Pair
        ? $"{Pair}–{to}"
        : Pair.ToString(CultureInfo.InvariantCulture);

    /// <summary>The lesson's building, or <paramref name="fallback"/> when the server sent none (or 0).</summary>
    public int BuildingOr(int fallback) => Building is int b && b > 0 ? b : fallback;
}

[JsonConverter(typeof(NoteKindConverter))]
public enum NoteKind { Other, StartsAt, Lunch }

/// <summary>Unknown kinds from a newer server degrade to <see cref="NoteKind.Other"/>.</summary>
internal sealed class NoteKindConverter : JsonConverter<NoteKind>
{
    public override NoteKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String
            ? reader.GetString() switch
            {
                "startsAt" => NoteKind.StartsAt,
                "lunch" => NoteKind.Lunch,
                _ => NoteKind.Other,
            }
            : NoteKind.Other;

    public override void Write(Utf8JsonWriter writer, NoteKind value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value switch
        {
            NoteKind.StartsAt => "startsAt",
            NoteKind.Lunch => "lunch",
            _ => "other",
        });
}

public sealed record Note
{
    public NoteKind Kind { get; set; }
    public string Text { get; set; } = "";
    public string? Time { get; set; }
    public string? EndTime { get; set; }
    public int? Pair { get; set; }
    public int? Subgroup { get; set; }
}

public sealed record GroupDay
{
    public string Group { get; set; } = "";
    public List<Lesson> Lessons { get; set; } = [];
    public List<Note> Notes { get; set; } = [];
}

public sealed record Day
{
    /// <summary>"YYYY-MM-DD".</summary>
    public string Date { get; set; } = "";
    public string? Weekday { get; set; }
    public int Building { get; set; }
    public List<GroupDay> Groups { get; set; } = [];
}

public sealed record ScheduleResponse
{
    public string? Group { get; set; }
    /// <summary>RFC 3339 as sent by the server (Go, nanosecond precision); see <see cref="Moscow.ParseTimestamp"/>.</summary>
    public string ParsedAt { get; set; } = "";
    public List<Day> Days { get; set; } = [];
}

public sealed record GroupInfo
{
    public string Name { get; set; } = "";
    public int Course { get; set; }
    /// <summary>Buildings the group has classes in.</summary>
    public List<int> Buildings { get; set; } = [];
}

public sealed record GroupsResponse
{
    public List<GroupInfo> Groups { get; set; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter<Subgroup>))]
public enum Subgroup { Unspecified = 0, First = 1, Second = 2 }

public static class SubgroupExtensions
{
    public static int Number(this Subgroup subgroup) => (int)subgroup;

    public static Subgroup SubgroupOf(int number) => number switch
    {
        1 => Subgroup.First,
        2 => Subgroup.Second,
        _ => Subgroup.Unspecified,
    };
}

/// <summary>
/// The student's profile. Stored only on this computer. There is no building:
/// groups move between buildings from day to day, so it comes with each pair.
/// </summary>
public sealed record Profile
{
    public string FullName { get; set; } = "";
    public string Group { get; set; } = "";
    /// <summary>Derived from the group number, e.g. "ИСП-324а" → 3.</summary>
    public int Course { get; set; }
    public Subgroup Subgroup { get; set; }
}

public enum DraftProblem { EmptyName, NoGroup, UnknownGroup }

/// <summary>Onboarding input before it becomes a <see cref="Profile"/>.</summary>
public sealed record ProfileDraft
{
    public string FullName { get; set; } = "";
    public string? Group { get; set; }
    public Subgroup Subgroup { get; set; }

    /// <summary>Validates against the group list the server returned.</summary>
    public (Profile? Profile, DraftProblem? Problem) Validate(IReadOnlyList<GroupInfo> groups)
    {
        var name = FullName.Trim();
        if (name.Length == 0) return (null, DraftProblem.EmptyName);
        if (Group is not string group) return (null, DraftProblem.NoGroup);
        var info = groups.FirstOrDefault(g => g.Name == group);
        if (info is null) return (null, DraftProblem.UnknownGroup);
        return (new Profile { FullName = name, Group = group, Course = info.Course, Subgroup = Subgroup }, null);
    }
}

/// <summary>
/// Source-generated (de)serializers: the Windows app is trimmed, which breaks
/// reflection-based System.Text.Json. camelCase like the server; enums carry
/// their own converters (<see cref="NoteKindConverter"/>, names for Subgroup).
/// Model properties are <c>set</c>, not <c>init</c>: for init-only properties
/// the generator assigns null to fields missing from the JSON (the server omits
/// empty <c>notes</c>), overwriting the <c>[]</c> defaults.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ScheduleResponse))]
[JsonSerializable(typeof(GroupsResponse))]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(CachedSchedule))]
internal sealed partial class SkedJson : JsonSerializerContext;

public static class Json
{
    private static readonly SkedJson Indented = new(new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });

    private static JsonTypeInfo<T> Info<T>(JsonSerializerContext context) =>
        (JsonTypeInfo<T>?)context.GetTypeInfo(typeof(T)) ?? throw new NotSupportedException($"{typeof(T)} is not in SkedJson");

    public static T? Parse<T>(string json)
    {
        try { return JsonSerializer.Deserialize(json, Info<T>(SkedJson.Default)); }
        catch (JsonException) { return default; }
    }

    public static string Write<T>(T value, bool indented = false) =>
        JsonSerializer.Serialize(value, Info<T>(indented ? Indented : SkedJson.Default));
}

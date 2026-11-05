namespace Sked.Core;

/// <summary>Last successful <c>/schedule</c> response of a group, for offline use.</summary>
public sealed record CachedSchedule
{
    /// <summary>Unix milliseconds of the download.</summary>
    public long FetchedAt { get; init; }
    public string? ETag { get; init; }
    public string Body { get; init; } = "";

    public ScheduleResponse? Response() => Json.Parse<ScheduleResponse>(Body);
}

/// <summary>
/// Profile in <c>%APPDATA%\Sked\profile.json</c>, offline cache in
/// <c>%LOCALAPPDATA%\Sked\cache</c>.
/// </summary>
public sealed class Storage(string configDir, string cacheDir)
{
    public static Storage Default() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sked"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sked", "cache"));

    private string ProfileFile => Path.Combine(configDir, "profile.json");

    /// <summary>Writes through a temporary file so a crash never leaves a torn file.</summary>
    private static void WriteAtomic(string path, string contents)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, contents);
            File.Move(tmp, path, overwrite: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string? Read(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>The profile, stored only on this computer.</summary>
    public Profile? LoadProfile() => Read(ProfileFile) is string json ? Json.Parse<Profile>(json) : null;

    public void SaveProfile(Profile profile) => WriteAtomic(ProfileFile, Json.Write(profile, indented: true));

    public void ClearProfile()
    {
        try
        {
            File.Delete(ProfileFile);
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string CacheFile(string group)
    {
        // Group names are Cyrillic with hyphens; keep only safe characters.
        var name = new string(group.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        return Path.Combine(cacheDir, name + ".json");
    }

    public CachedSchedule? LoadCache(string group) =>
        Read(CacheFile(group)) is string json ? Json.Parse<CachedSchedule>(json) : null;

    public void SaveCache(string group, CachedSchedule cached) => WriteAtomic(CacheFile(group), Json.Write(cached));
}

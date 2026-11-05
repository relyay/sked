namespace Sked.Core;

public abstract record ScheduleState
{
    public sealed record Idle : ScheduleState;
    public sealed record Loading : ScheduleState;
    public sealed record Loaded(ScheduleResponse Response) : ScheduleState;
    /// <summary>Network failed and there is no cached snapshot.</summary>
    public sealed record Failed(ApiError Error) : ScheduleState;
}

/// <summary>
/// App-wide state: the local profile and the schedule. Pages subscribe to
/// <see cref="Changed"/> and rebuild themselves. Used from the UI thread only;
/// awaits resume there through the UI synchronization context.
/// </summary>
public sealed class AppState
{
    public Api Api { get; }
    private readonly Storage _storage;
    private string? _etag;

    public Profile? Profile { get; private set; }
    public ScheduleState Schedule { get; private set; } = new ScheduleState.Idle();
    /// <summary>When the shown schedule was downloaded.</summary>
    public DateTimeOffset? FetchedAt { get; private set; }
    /// <summary>Set when the shown schedule came from the offline cache.</summary>
    public ApiError? Stale { get; private set; }
    public bool IsRefreshing { get; private set; }

    public event Action? Changed;

    public AppState(Api api, Storage storage)
    {
        Api = api;
        _storage = storage;
        Profile = storage.LoadProfile();
        if (Profile is not null) LoadCached(Profile.Group);
    }

    public ScheduleResponse? Response => (Schedule as ScheduleState.Loaded)?.Response;

    public ScheduleQuery? Query() =>
        Profile is Profile p && Response is ScheduleResponse r ? new ScheduleQuery(r.Days, p.Group, p.Subgroup) : null;

    public void NotifyChanged() => Changed?.Invoke();

    private void LoadCached(string group)
    {
        if (_storage.LoadCache(group) is not CachedSchedule cached || cached.Response() is not ScheduleResponse response) return;
        Schedule = new ScheduleState.Loaded(response);
        _etag = cached.ETag;
        FetchedAt = DateTimeOffset.FromUnixTimeMilliseconds(cached.FetchedAt);
    }

    private void ClearSchedule()
    {
        Schedule = new ScheduleState.Idle();
        _etag = null;
        FetchedAt = null;
        Stale = null;
    }

    public void Save(Profile profile)
    {
        var groupChanged = Profile?.Group != profile.Group;
        _storage.SaveProfile(profile);
        Profile = profile;
        if (groupChanged)
        {
            ClearSchedule();
            LoadCached(profile.Group);
            _ = RefreshAsync();
        }
        NotifyChanged();
    }

    public void Reset()
    {
        _storage.ClearProfile();
        Profile = null;
        ClearSchedule();
        NotifyChanged();
    }

    /// <summary>Downloads the schedule; on failure keeps showing the cached snapshot.</summary>
    public async Task RefreshAsync()
    {
        if (Profile is not Profile profile || IsRefreshing) return;
        IsRefreshing = true;
        if (Response is null) Schedule = new ScheduleState.Loading();
        NotifyChanged();

        Fetched? fetched = null;
        ApiError? error = null;
        try
        {
            fetched = await Api.ScheduleAsync(profile.Group, Response is null ? null : _etag);
        }
        catch (ApiException e)
        {
            error = e.Error;
        }
        catch (Exception)
        {
            error = new ApiError.BadResponse();
        }
        IsRefreshing = false;

        // The profile may have changed while the request was in flight.
        if (Profile?.Group != profile.Group)
        {
            NotifyChanged();
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (error is not null)
        {
            if (Response is not null) Stale = error;
            else Schedule = new ScheduleState.Failed(error);
        }
        else if (fetched is not null)
        {
            _storage.SaveCache(profile.Group, new CachedSchedule { FetchedAt = now.ToUnixTimeMilliseconds(), ETag = fetched.ETag, Body = fetched.Body });
            Schedule = new ScheduleState.Loaded(fetched.Response);
            _etag = fetched.ETag;
            FetchedAt = now;
            Stale = null;
        }
        else
        {
            // 304: the cached copy is current.
            if (_storage.LoadCache(profile.Group) is CachedSchedule cached)
                _storage.SaveCache(profile.Group, cached with { FetchedAt = now.ToUnixTimeMilliseconds() });
            FetchedAt = now;
            Stale = null;
        }
        NotifyChanged();
    }

    /// <summary>The group list, or the error to show.</summary>
    public async Task<(List<GroupInfo>? Groups, ApiError? Error)> LoadGroupsAsync()
    {
        try { return (await Api.GroupsAsync(), null); }
        catch (ApiException e) { return (null, e.Error); }
        catch (Exception) { return (null, new ApiError.BadResponse()); }
    }
}

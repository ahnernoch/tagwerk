namespace Tagwerk.Core;

/// <summary>iCloud-Konto (Apple-ID + app-spezifisches Passwort).</summary>
public sealed record Account(string Id, string Kind, string User, string Pass)
{
    public string Label => User;
}

/// <summary>Ein Kalender eines Kontos (CalDAV-Sammlung).</summary>
public sealed record CalendarInfo(string Url, string Name, string Color, string AccountId, string AccountLabel, string Kind, bool ReadOnly)
{
    public string? CTag { get; init; }
}

/// <summary>Ein einzelnes Vorkommen eines Termins, Zeiten in lokaler Zeit.</summary>
public sealed record CalEvent
{
    public required string Id { get; init; }
    public required string Url { get; init; }
    public string Etag { get; init; } = "";
    public required string CalendarUrl { get; init; }
    public required string Title { get; init; }
    public required DateTime Start { get; init; }
    /// <summary>Ende exklusiv (ganztägig: Mitternacht nach dem letzten Tag).</summary>
    public required DateTime End { get; init; }
    public bool AllDay { get; init; }
    public bool Recurring { get; init; }
    public DateTime OccurrenceStart { get; init; }
    public string? Location { get; init; }
    public string? Link { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<int> Alarms { get; init; } = [];
    public int TravelMin { get; init; }
}

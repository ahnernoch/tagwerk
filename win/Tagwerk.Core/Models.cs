namespace Tagwerk.Core;

/// <summary>Konto: iCloud (User = Apple-ID, Pass = app-spezifisches Passwort) oder Google (User = E-Mail, Pass = Refresh-Token).</summary>
public sealed record Account(string Id, string Kind, string User, string Pass)
{
    public string Label => User;
    public bool IsGoogle => Kind == "google";
}

/// <summary>Eigener Google-„Schlüssel“ (OAuth-Client vom Typ Desktop-App).</summary>
public sealed record GoogleApp(string ClientId, string ClientSecret);

/// <summary>Teilnehmer eines Termins. Status: accepted, declined, tentative, needs-action, delegated.</summary>
public sealed record Attendee(string Email, string? Name = null, string Status = "needs-action");

/// <summary>Kontakt mit E-Mail-Adresse (Vorschläge beim Einladen).</summary>
public sealed record Contact(string Name, string Email);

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
    public Repeat Repeat { get; init; }
    /// <summary>Letzter Tag der Serie (lokal), falls begrenzt.</summary>
    public DateOnly? RepeatUntil { get; init; }
    public int AttendeeCount => Attendees.Count;
    public IReadOnlyList<Attendee> Attendees { get; init; } = [];
    /// <summary>E-Mail des Organisators (null = keiner, also eigener Termin).</summary>
    public string? Organizer { get; init; }

    /// <summary>Die bearbeitbaren Felder dieses Termins.</summary>
    public EventFields ToFields() => new()
    {
        Title = Title, Location = Location, Link = Link, Notes = Notes, AllDay = AllDay,
        Start = Start, End = End, Repeat = Repeat, RepeatUntil = RepeatUntil, Alarms = Alarms, TravelMin = TravelMin,
        Attendees = Attendees,
    };
}

public enum Repeat { None, Daily, Weekdays, Weekly, Biweekly, Monthly, Yearly, Custom }

/// <summary>Bearbeitbare Felder eines Termins (aus dem Termin-Panel). Zeiten lokal, Ende exklusiv.</summary>
public sealed record EventFields
{
    public string Title { get; init; } = "";
    public string? Location { get; init; }
    public string? Link { get; init; }
    public string? Notes { get; init; }
    public bool AllDay { get; init; }
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public Repeat Repeat { get; init; }
    public DateOnly? RepeatUntil { get; init; }
    /// <summary>Minuten vor Beginn (negativ = danach, ganztägig z. B. -540 = 9:00 am Tag).</summary>
    public IReadOnlyList<int> Alarms { get; init; } = [];
    public int TravelMin { get; init; }
    /// <summary>Eingeladene (null = unverändert lassen). Der Organisator selbst gehört nicht dazu.</summary>
    public IReadOnlyList<Attendee>? Attendees { get; init; }
}

/// <summary>Abonnierter Kalender (webcal/ics, nur lesen).</summary>
public sealed record Subscription(string Id, string Url, string Name, string Color);

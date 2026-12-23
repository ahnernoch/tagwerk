namespace Tagwerk.Core;

/// <summary>Speicher für Konten (Windows: DPAPI-verschlüsselte Datei).</summary>
public interface IAccountStore
{
    List<Account> Load();
    void Save(List<Account> accounts);
}

/// <summary>Lädt Kalender und Termine aller Konten (Phase 1: nur lesen).</summary>
public sealed class SyncService(IAccountStore store, HttpClient? http = null, Uri? server = null)
{
    readonly HttpClient http = http ?? CalDavClient.CreateHttp();
    readonly Dictionary<string, CalDavClient> clients = new();
    List<Account> accounts = store.Load();

    public IReadOnlyList<Account> Accounts => accounts;
    public Dictionary<string, string> Errors { get; } = new();
    public List<CalendarInfo> Calendars { get; private set; } = [];

    CalDavClient Client(Account a)
    {
        if (!clients.TryGetValue(a.Id, out var c))
            clients[a.Id] = c = new CalDavClient(http, a.User, a.Pass, server);
        return c;
    }

    /// <summary>iCloud-Konto prüfen und speichern. Wirft bei falschen Zugangsdaten.</summary>
    public async Task AddICloudAsync(string user, string pass, CancellationToken ct = default)
    {
        user = user.Trim();
        pass = new string(pass.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (user.Length == 0 || pass.Length == 0) throw new DavException("Apple-ID und Passwort eingeben");
        var acc = new Account(Guid.NewGuid().ToString("N")[..8], "icloud", user, pass);
        await Client(acc).CalendarsAsync(ct); // wirft bei falscher Anmeldung
        accounts = [.. accounts.Where(a => !(a.Kind == "icloud" && a.User.Equals(user, StringComparison.OrdinalIgnoreCase))), acc];
        store.Save(accounts);
    }

    public void RemoveAccount(string id)
    {
        accounts = accounts.Where(a => a.Id != id).ToList();
        clients.Remove(id);
        Errors.Remove(id);
        Calendars = Calendars.Where(c => c.AccountId != id).ToList();
        store.Save(accounts);
    }

    public async Task<List<CalendarInfo>> LoadCalendarsAsync(CancellationToken ct = default)
    {
        var tasks = accounts.Select(async a =>
        {
            try
            {
                var list = await Client(a).CalendarsAsync(ct);
                Errors.Remove(a.Id);
                return list.Select(c => new CalendarInfo(c.Url, c.Name, c.Color ?? "#a259d9", a.Id, a.Label, a.Kind, false) { CTag = c.CTag }).ToList();
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Errors[a.Id] = e.Message;
                // alten Stand dieses Kontos behalten
                return Calendars.Where(c => c.AccountId == a.Id).ToList();
            }
        });
        Calendars = (await Task.WhenAll(tasks)).SelectMany(x => x).ToList();
        return Calendars;
    }

    /// <summary>Termine aller Kalender im Zeitraum.</summary>
    public async Task<List<CalEvent>> LoadEventsAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var byAcc = accounts.ToDictionary(a => a.Id);
        var tasks = Calendars.Where(c => byAcc.ContainsKey(c.AccountId)).Select(async cal =>
        {
            var a = byAcc[cal.AccountId];
            try
            {
                var objs = await Client(a).EventsAsync(cal.Url, from, to, ct);
                return objs.SelectMany(o => Ics.Expand(o.Data, o.Url, o.Etag, cal.Url, from, to)).ToList();
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Errors[a.Id] = e.Message;
                throw;
            }
        });
        return (await Task.WhenAll(tasks)).SelectMany(x => x).ToList();
    }
}

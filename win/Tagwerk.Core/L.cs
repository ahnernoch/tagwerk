using System.Globalization;
using System.Text.RegularExpressions;

namespace Tagwerk.Core;

/// <summary>
/// Sprache der Oberfläche: Texte sind deutsch geschrieben, <see cref="T(string)"/> liefert im Englischen die Übersetzung
/// aus <see cref="En"/> (fehlt sie, bleibt es deutsch). Wird einmal beim Start festgelegt.
/// </summary>
public static partial class L
{
    public static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    public static readonly CultureInfo EnGb = CultureInfo.GetCultureInfo("en-GB");

    public static bool English { get; private set; }
    public static CultureInfo Culture { get; private set; } = De;

    /// <summary>pref: auto (wie Windows), de, en.</summary>
    public static void Init(string? pref, CultureInfo? system = null)
    {
        system ??= CultureInfo.InstalledUICulture;
        English = pref == "en" || (pref != "de" && system.TwoLetterISOLanguageName != "de");
        Culture = English ? EnGb : De;
    }

    public static string T(string de) => English && En.TryGetValue(de, out var e) ? e : de;

    public static string T(string de, params object?[] args) => string.Format(Culture, T(de), args);

    /// <summary>Datumsformat: im Englischen ohne Punkt nach dem Tag („d. MMMM“ → „d MMMM“).</summary>
    public static string F(string format) => English ? DotRx().Replace(format, "d") : format;

    [GeneratedRegex(@"(?<![a-zA-Z])d\.")]
    private static partial Regex DotRx();

    /// <summary>Fehlermeldung übersetzen (auch solche mit Zahlen oder angehängtem Text).</summary>
    public static string Err(string msg)
    {
        if (!English) return msg;
        if (En.TryGetValue(msg, out var e)) return e;
        foreach (var (rx, en) in ErrPatterns)
        {
            var m = rx.Match(msg);
            if (m.Success) return string.Format(en, m.Groups.Values.Skip(1).Select(g => (object)Err(g.Value)).ToArray());
        }
        return msg;
    }

    static readonly (Regex, string)[] ErrPatterns =
    [
        (new(@"^Server antwortet mit (\d+)$", RegexOptions.Singleline), "Server responded with {0}"),
        (new(@"^Abo nicht erreichbar \((\d+)\)$", RegexOptions.Singleline), "Subscription not reachable ({0})"),
        (new(@"^Google antwortet mit (\d+)$", RegexOptions.Singleline), "Google responded with {0}"),
        (new(@"^Google liefert den Hauptkalender nicht$", RegexOptions.Singleline), "Google does not return the main calendar"),
        (new(@"^Google-Hauptkalender: (.*)$", RegexOptions.Singleline), "Google main calendar: {0}"),
        (new(@"^Google: (.*)$", RegexOptions.Singleline), "Google: {0}"),
        (new(@"^Google-Anmeldung fehlgeschlagen: (.*)$", RegexOptions.Singleline), "Google sign-in failed: {0}"),
        (new(@"^Google-Kalender nicht erreichbar: (.*) \(CalDAV-API im Google-Projekt aktiviert\?\)$", RegexOptions.Singleline), "Google Calendar not reachable: {0} (is the CalDAV API enabled in the Google project?)"),
        (new(@"^Verbindung fehlgeschlagen: (.*)$", RegexOptions.Singleline), "Connection failed: {0}"),
        (new(@"^Abo nicht erreichbar: (.*)$", RegexOptions.Singleline), "Subscription not reachable: {0}"),
        (new(@"^Nicht gespeichert: (.*)$", RegexOptions.Singleline), "Not saved: {0}"),
        (new(@"^Nicht verschoben: (.*)$", RegexOptions.Singleline), "Not moved: {0}"),
        (new(@"^Nicht gelöscht: (.*)$", RegexOptions.Singleline), "Not deleted: {0}"),
    ];
}

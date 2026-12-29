# Tagwerk nativ (C# / WPF) – Plan

Ziel: Tagwerk ohne Electron/Browser. Ziel-RAM ~20–40 MB, Download wenige MB.
Erledigt mit 2.0.0. Die Electron-Version ist aus dem Repo entfernt (2026-12-29), nachzulesen im Tag `v1.6.8`; Verweise auf `src/…` unten meinen diesen Stand.

## Entscheidungen
- **C# / WPF, .NET 10** (LTS). Gebaut wird auf dem Homeserver (`~/.dotnet/dotnet build -p:EnableWindowsTargeting=true`) und in GitHub Actions (windows-latest) für das Release.
- **Framework-abhängig, Single-File-exe** (~2–5 MB). Braucht die „.NET 10 Desktop Runtime“; fehlt sie, bietet Windows den Download an. (Alternative später: zusätzlich self-contained-Download, ~70 MB.)
- **Ical.Net** (NuGet) für iCal-Parsen, Serien (RRULE) und Zeitzonen. CalDAV/CardDAV per eigenem kleinem HttpClient (PROPFIND/REPORT/PUT/DELETE) statt tsdav.
- Zugangsdaten mit **DPAPI** (`ProtectedData`, CurrentUser) in `%APPDATA%\Tagwerk-nativ\konten.bin`. Die Electron-`konten.bin` ist nicht übernehmbar (anderes Schlüsselverfahren) → iCloud/Google einmal neu anmelden.
- Übernahme aus Electron (`%APPDATA%\Tagwerk\prefs.json`, `oberflaeche.json`): Abos, Widget-Position, Erinnerung, Theme, Sprache, Kalenderfarben/-namen, ausgeblendete Kalender.
- Testen der Oberfläche nur auf dem Windows-PC des Nutzers (Screenshots). Logik (iCal, Serien, Spuren) mit xUnit-Tests, laufen auch auf Linux.

## Funktionsumfang der Electron-Version (Vorlage)
- Konten: iCloud (Apple-ID + app-spezifisches Passwort, CalDAV caldav.icloud.com), Google (OAuth Loopback + PKCE, CalDAV apidata.googleusercontent.com), Abos (webcal/ics, nur lesen, 15-min-Cache).
- Geburtstage aus iCloud-Kontakten (CardDAV), Kontakt-Vorschläge beim Einladen.
- Termine: anzeigen, anlegen, bearbeiten (Serie: ganze Serie relativ verschieben), löschen, verschieben per Ziehen; Ganztägig, Wiederholung (Vorlagen + bis-Datum), Hinweise (Liste wie iPhone), Teilnehmer/Einladungen, Fahrzeit, Ort, Link, Notizen. Konflikt bei ETag → Meldung.
- Ansichten: Monat (Spuren, „+n weitere“, Ziehen mit Vorschau), Woche/Tag (Zeitraster, Ziehen/Größe ändern), Seitenleiste mit Kalenderliste (ein-/ausblenden, Farbe, Name), Suche.
- Einstellungen: Konten, Abos, Kalender, Theme (System/Hell/Dunkel), Sprache (auto/de/en), KW-Nummern, Arbeitszeit, Standardkalender, Standard-Hinweis, Autostart (+ nur Widget), Widget an/oben.
- Tray-Symbol mit Menü, Fenster schließen = im Hintergrund weiter, Einzelinstanz.
- Desktop-Widget: rahmenlos, transparent, Größe/Position gemerkt, nächste Termine.
- Windows-Benachrichtigungen für Hinweise (max. 5 min verspätet), Klick öffnet den Tag; Hinweis bei abgelaufener Google-Anmeldung.
- Design nach morgen.so (siehe src/index.css für Farben/Abstände).

## Phasen (je eine eigene Chat-Sitzung)
1. **Gerüst + Sync (nur lesen):** Projekt, CI-Build, Konten-Speicher (DPAPI), iCloud-Anmeldung, Kalender + Termine laden (inkl. Serien), Monatsansicht nur anzeigen. → erste Test-exe.
2. **Bearbeiten:** Termin-Panel (anlegen/ändern/löschen), Ziehen in der Monatsansicht, Abos, Geburtstage.
3. **Woche/Tag-Ansicht**, Suche, Seitenleiste mit Farben/Namen.
4. **Hintergrund:** Tray, Autostart, Benachrichtigungen, Widget.
5. **Google**, Einladungen/Kontakte, Englisch, Einstellungen komplett, Übernahme der Electron-Einstellungen.
6. **Feinschliff + Release** als Tagwerk 2.0 (Changelog, README, RAM messen).

## Stand
- [x] .NET-10-SDK auf dem Homeserver (`~/.dotnet`), WPF baut unter Linux.
- [x] Phase 1 (2026-12-23): Gerüst `win/` (Tagwerk.Core = Logik ohne Windows, Tagwerk = WPF, Tagwerk.Tests = xUnit, 18 Tests),
  CalDAV-Client (PROPFIND/REPORT, Weiterleitungen manuell, damit die Anmeldung beim iCloud-Hostwechsel bleibt),
  iCal → Termine mit Ical.Net 5 (Serien, Ausnahmen, Zeitzonen, ganztägig), Spuren-Logik aus lanes.ts portiert,
  DPAPI-Konten `%APPDATA%\Tagwerk-nativ\konten.bin`, `oberflaeche.json` (Fenster, ausgeblendete Kalender),
  Monatsansicht (nur anzeigen, Tooltips, „+n weitere“, Mausrad blättert, Pfeiltasten/T/F5), Seitenleiste (Kalender ein/aus, Konten),
  Hell/Dunkel nach Windows (live), Abgleich alle 5 min + Nachbarmonate vorladen.
  CI: `.github/workflows/nativ.yml` → Vorabversion `nativ-test` (Tagwerk.exe ~1 MB, framework-abhängig).
  - [x] Auf dem PC getestet (2026-12-23): Anmeldung, Termine, Serien, mehrtägige Streifen, Dunkel – sieht richtig aus
- [x] Phase 2 (2026-12-23, noch nicht auf dem PC getestet): Termin-Spalte rechts (Fenster wird 380 px breiter; anlegen, ändern, löschen,
  ganztägig, Wiederholung + Ende, Wegzeit, 2 Hinweise wie iPhone, Kalender wechseln, URL, Notizen; Serie = ganze Serie relativ verschieben, BYDAY zieht mit),
  `IcsWriter`: schreibt zeilenweise nur Geändertes ins vorhandene .ics (Teilnehmer, Apple-Felder, Ausnahmen bleiben), eigene VTIMEZONE,
  PUT mit If-Match/If-None-Match (412 → Meldung), Ziehen in der Monatsansicht mit Vorschau (eigene Spur), Doppelklick = neuer Termin,
  Rechtsklick-Menüs (Öffnen/Duplizieren/Löschen, Neuer/Ganztägiger Termin), „+ Termin“ / Strg+N, Meldung unten bei Fehlern,
  Abos (`abos.json`, 15-min-Cache, Rechtsklick in der Seitenleiste = entfernen), Geburtstage aus iCloud-Kontakten (CardDAV, 6 h Cache). 28 Tests.
  Offen/Feinschliff: Kalender-Popup des Datumsfelds ist noch hell (Dunkelmodus), Teilnehmer nur Anzeige der Anzahl (Phase 5).
  - [ ] Auf dem PC testen
- [x] Phase 3 (2026-12-23, noch nicht auf dem PC getestet): Ansichten Tag / 3 Tage / Woche / Monat (Umschalter oben, Tasten D/3/W/M, gemerkt),
  `WeekView`: Zeitraster 48 px/h, Ganztägig-Zeile mit Spuren, Überlappungen nebeneinander (`DayLayout`), Jetzt-Linie, Arbeitszeit 8–18 grau,
  Aufziehen/Klick = neuer Termin, Ziehen verschiebt, unterer Rand ändert die Länge (15-min-Raster, Vorschau, Esc bricht ab), Rechtsklick-Menüs,
  Klick auf Tagesname/Tageszahl im Monat = Tagesansicht. Cache bleibt pro Monatsraster (Woche über Monatsgrenze lädt beide).
  Suche oben (Strg+F): Titel/Ort/Notizen, Akzente egal, lädt einmal ±1 Jahr nach, kommende Treffer zuerst, Klick/Enter springt hin und öffnet.
  Seitenleiste: Mini-Monat, Rechtsklick auf Kalender = Nur diesen / Alle anzeigen / Umbenennen (direkt in der Zeile) / Farbe (11 Farben) / Original,
  Doppelklick = nur diesen; eigene Namen/Farben in `oberflaeche.json` (nur in Tagwerk). 33 Tests.
  - [x] Auf dem PC getestet (2026-12-23): Phase 2 Punkte 1–10, Suche, Hell/Dunkel ok.
    Korrigiert: 2. Erinnerung kam von iCloud (Standard-Hinweis) → jetzt VALARM ACTION:NONE wie das iPhone (prüfen!),
    🎁 als farbige Grafik (WPF kann keine Farb-Emojis), Fenster wird in einem Schritt breiter (Flackern), Sync-Anzeige nur Punkt + Text.
    Mini-Monat: Klick in der Monatsansicht auf einen Tag im selben Monat ändert sichtbar nichts (so gewollt, wie Electron).
- [x] Phase 4 (2026-12-23, noch nicht auf dem PC getestet): läuft im Hintergrund weiter – Fenster schließen = ausblenden,
  Beenden nur über das Infobereich-Menü; eine Instanz (zweiter Start holt das Fenster nach vorn), `--hidden` = nur Widget.
  `App` hält Sync/Einstellungen gemeinsam, Hauptfenster wird erst beim ersten Öffnen erstellt (spart RAM beim Autostart).
  `Background`: Termine heute…+8 Tage alle 3 min (und nach Standby/Änderungen), prüft alle 15 s die Hinweise (`Reminders` in Core:
  eigene Hinweise, sonst Standard-Hinweis außer ganztägig, max. 5 min verspätet). 
  `TrayIcon`: eigenes Shell_NotifyIcon ohne WinForms, Menü (Kalender öffnen, Widget an/Vordergrund, Standard-Hinweis Aus/5…60 min,
  Mit Windows starten, Beim Start nur das Widget, Beenden); Benachrichtigungen als Balloon → Windows zeigt sie als normale Meldung, Klick öffnet den Termin.
  Autostart: `HKCU\…\Run\Tagwerk-nativ` (Electron-Eintrag bleibt). `WidgetWindow`: rahmenlos, runde Ecken, Kopf zum Verschieben,
  Rand für Größe, Lage gemerkt, nicht in Taskleiste/Alt+Tab, nächste Termine (`Agenda`, Heute/Morgen/Wochentag, „in 25 min“, laufende hervorgehoben),
  Mausrad springt von Termin zu Termin, Klick öffnet den Termin. Menüs: Häkchen und Untermenüs. 39 Tests.
  Offen: Google-Hinweis „neu anmelden“ (Phase 5). Electron-Version gleichzeitig laufen lassen = doppelte Hinweise.
  - [ ] Auf dem PC testen
- [x] Phase 5 (2026-12-23, noch nicht auf dem PC getestet):
  **Google**: eigener Schlüssel (client_secret_….json wählen oder von Hand, DPAPI `google.bin`), Anmeldung im Browser
  (Loopback per TcpListener + PKCE, `GoogleAuth` in Core), Zugangs-Token je Stunde aus dem Refresh-Token, CalDAV wie iCloud;
  abgelaufene Anmeldung → Konto zeigt „Neu anmelden“, Infobereich-Meldung höchstens alle 20 h (Klick öffnet die Einstellungen).
  Gleiches Konto neu anmelden behält die Id.
  **Einladungen**: Teilnehmer + Organisator werden gelesen; Termin-Panel „Eingeladene“ mit Status (zugesagt/abgesagt/vielleicht/offen),
  ✕ zum Ausladen, Eingabe mit Vorschlägen (zuletzt eingeladen + iCloud-Kontakte, Pfeiltasten/Enter), mehrere Adressen auf einmal.
  Schreiben nur, wenn ich Organisator bin oder keiner da ist (ORGANIZER = eigene calendar-user-address-set-Adresse, ich als CHAIR,
  Gäste NEEDS-ACTION/RSVP; vorhandene Gäste behalten ihren Status). Fremde Einladungen: nur Anzeige „Organisiert von …“.
  **Englisch**: `L.T("deutscher Text")` + Wörterbuch `L.En.cs`, in XAML `{local:Tr '…'}`, Datumsformate über `L.F`, Fehler über `L.Err`;
  Sprache Automatisch/Deutsch/English, gilt nach Neustart (Tagwerk startet sich auf Wunsch selbst neu).
  **Einstellungen** (⚙ oben, Strg+, oder Infobereich): Konten (iCloud/Google/Abos hinzufügen, entfernen, neu anmelden, Google-Schlüssel ändern),
  Allgemein (Sprache, Design System/Hell/Dunkel, Standardkalender, Standard-Erinnerung für neue Termine, KW in der Monatsansicht,
  hervorgehobene Tageszeit, Autostart, nur Widget, Widget an/Vordergrund, Standard-Hinweis). Farben/Namen weiter per Rechtsklick in der Seitenleiste.
  **Übernahme aus 1.x** (einmal beim Start, sonst Knopf in Einstellungen → Konten): prefs.json (Abos mit gleicher Id, Widget, Hinweise,
  Design, Sprache, ausgeblendete Kalender) und oberflaeche.json (eigene Farben/Namen, Arbeitszeit, KW, Standard-Erinnerung/-kalender, gemerkte Gäste).
  Bei schon benutzter Tagwerk-nativ nur Ergänzungen (Farben/Namen/Abos/Gäste), nichts überschrieben. 46 Tests.
  Offen: Google-Konto konnte hier nicht echt getestet werden (nur Hilfsfunktionen), Kalender-Popup im Dunkelmodus noch hell.
  - [ ] Auf dem PC testen (zusammen mit Phase 4):
    1. Hintergrund: ✕ schließt nur, Infobereich-Menü, zweiter Start holt Fenster, Autostart + „nur Widget“, Neustart → nur Widget
    2. Widget: verschieben/Größe gemerkt, Mausrad, Klick öffnet Termin, „im Vordergrund“
    3. Hinweis: Termin in 3 min mit Erinnerung „Zum Ereigniszeitpunkt“/5 min → Windows-Meldung, Klick öffnet ihn
    4. Einstellungen ⚙: alle Schalter, Design Hell/Dunkel fest, KW in Monatsansicht, Tageszeit 7–19, Standard-Erinnerung bei neuem Termin
    5. Übernahme: Farben/Namen/Abos aus 1.6 da? (sonst Einstellungen → Konten → Übernehmen)
    6. Google: Schlüssel-JSON wählen → Mit Google anmelden → Kalender erscheinen, Termin anlegen/ändern/löschen
    7. Einladen: Termin mit 1 Gast (eigene Zweitadresse) → Mail kommt an, Status nach Zusage; Vorschläge aus Kontakten
    8. Sprache English → Neustart → alles englisch (Menüs, Panel, Widget, Datumsformate)

  - Rückmeldung 2026-12-24: Widget-/Hinweis-Klick springt nur zum Tag (öffnet nicht mehr das Bearbeiten), Konten nur noch in den Einstellungen,
    Seitenleiste ohne zweites „Tagwerk“, Einstellungen optisch wie 1.x (linke Leiste linksbündig, Kontosymbole, rote „Entfernen“-Links,
    runde Knöpfe) plus Seite „Kalender“ wie 1.x (anzeigen, umbenennen, 11 Farben, ↺). Knopf „Tagwerk 1.x übernehmen“ entfernt (Übernahme läuft nur automatisch beim ersten Start).
  - RAM (2026-12-24, gemessen 68 MB mit Fenster): Hauptfenster wird beim Schließen wirklich geschlossen (statt versteckt) und beim Öffnen neu erstellt,
    danach GC + Arbeitsspeicher an Windows zurück (auch 20 s nach Start mit --hidden); ConcurrentGarbageCollection und TieredPGO aus.
    Standard-Hinweis auch „1 Tag vorher“.
  - Fenstergröße nach Neustart (2026-12-29): Lage/Größe werden laufend (0,6 s nach Änderung) und beim Herunterfahren gespeichert, nicht mehr nur beim Schließen;
    Größe bleibt auch, wenn der gemerkte Bildschirm fehlt.
    - [x] Auf dem PC getestet (2026-12-29)
- [x] Release 2.0.0 (2026-12-29): Changelog, README, Release-Workflow baut die native Version.
  Offen aus Phase 6: Google mit echtem Konto testen, Kalender-Popup im Dunkelmodus, RAM nachmessen.

## Microsoft Store (ab 2026-12-24)
- CI baut zusätzlich `Tagwerk.msix` (Job `store`, liegt bei nativ-test): `-p:Store=true` → TFM net10.0-windows10.0.19041.0, self-contained (~68 MB),
  Konstante STORE: Autostart über StartupTask `TagwerkStartup` (Registry-Run wirkt in MSIX nicht), Start beim Anmelden = „nur Widget“, falls eingestellt.
  Manifest `win/store/AppxManifest.xml`, Symbole `win/store/Assets`, Version 2.0.<Lauf>.0. Unsigniert – signiert wird vom Store.
- [ ] Partner Center: Konto (Einzelperson), App-Namen „Tagwerk“ reservieren, Werte aus „Produktidentität“ in `win/store/store.json` eintragen
      (Package/Identity/Name, Publisher „CN=…“, PublisherDisplayName) → neu bauen → msix hochladen, Eintrag (Beschreibung, Screenshots,
      Datenschutz https://ahnernoch.github.io/tagwerk/datenschutz.html, Altersfreigabe), runFullTrust begründen („Desktop-App: Tray, Widget, Hinweise“).

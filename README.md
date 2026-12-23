# Tagwerk

**A small, local calendar app for Windows with two-way sync for iCloud and Google calendars.**
No account, no cloud of its own, no tracking – Tagwerk talks directly to iCloud and Google via CalDAV.
The app is in German.

![Wochenansicht](docs/bilder/woche.png)

**[⬇ Download für Windows](https://github.com/ahnernoch/tagwerk/releases/latest)** – `Tagwerk-…-portable.exe`, keine Installation nötig.

---

Tagwerk ist ein kleines Windows-Programm, um iCloud- und Google-Kalender anzusehen und zu bearbeiten – schlicht,
schnell und lokal. Inspiriert von morgen.so und Notion Kalender, aber ein eigenständiges Projekt.

## Funktionen
- **iCloud und Google in beide Richtungen** (mehrere Konten gleichzeitig): ansehen, anlegen, verschieben, Länge ändern,
  bearbeiten, löschen. Ein Jahr vor und zurück wird vorgeladen – Blättern ist sofort da.
- Ansichten **Tag / 3 Tage / Woche / Monat**, Mini-Monat, optional **Kalenderwoche**, Design **hell / dunkel / wie Windows**
- Mehrtägige Termine (z. B. Urlaub) als **durchgehender Streifen**
- Termin öffnet sich als **Spalte rechts** – das Fenster wird dafür breiter, der Kalender bleibt gleich groß.
  Felder wie am iPhone: Titel, Standort, ganztägig, Beginn/Ende, Wegzeit, Wiederholen, Kalender, Eingeladene,
  zwei Erinnerungen, URL, Notizen
- **Eingeladene** mit Vorschlägen aus den iCloud-Kontakten und früher eingeladenen Adressen
- **Geburtstage** aus den iCloud-Kontakten („🎁 Name“, Alter in den Notizen)
- **Abos** per Link (webcal/https .ics), z. B. Feiertage oder Abfallkalender
- **Erinnerungen** als Windows-Benachrichtigung
- **Desktop-Widget** „Nächste Termine“ (verschiebbar, optional immer im Vordergrund)
- **Mit Windows starten**, auf Wunsch minimiert (nur Widget)
- Kalender lokal **umbenennen** und **einfärben** (am iPhone bleibt alles, wie es ist)
- Rechtsklick ins Raster: neuer Termin; auf einen Termin: Öffnen / Duplizieren / Löschen
- Tastatur: `T` heute, `N` neuer Termin, `←/→` blättern, `D/3/W/M` Ansicht, `R` abgleichen

| Termin bearbeiten | Monat (dunkel) | Widget |
|---|---|---|
| ![Termin](docs/bilder/termin.png) | ![Monat dunkel](docs/bilder/monat-dunkel.png) | ![Widget](docs/bilder/widget.png) |

## Installation
1. Unter [Releases](https://github.com/ahnernoch/tagwerk/releases/latest) die `Tagwerk-…-portable.exe` herunterladen und starten.
   Windows SmartScreen warnt beim ersten Mal („Unbekannter Herausgeber“, das Programm ist nicht signiert)
   → **Weitere Informationen → Trotzdem ausführen**.
2. **iCloud**: Apple-ID und ein **app-spezifisches Passwort** eingeben
   (account.apple.com → Anmelden und Sicherheit → App-spezifische Passwörter). Dein normales Apple-Passwort wird nie verwendet.
   Zugangsdaten werden mit der Windows-Verschlüsselung (DPAPI) nur auf deinem PC gespeichert.
3. **Google**: siehe unten.

## Google einrichten (einmalig, ca. 5 Minuten, kostenlos)
Google lässt Kalender-Zugriff nur über einen eigenen „OAuth-Client“ zu. Große Apps bringen einen von Google geprüften mit –
für Tagwerk legst du ihn einmal selbst in deinem Google-Konto an. Die Schritte stehen mit direkten Links auch in Tagwerk
unter ⚙ → Konten → ＋ Google.

1. [Projekt anlegen](https://console.cloud.google.com/projectcreate) (Name z. B. „Tagwerk“).
2. [CalDAV API aktivieren](https://console.cloud.google.com/apis/library/caldav.googleapis.com).
3. [Branding](https://console.cloud.google.com/auth/branding): App-Name „Tagwerk“, Nutzersupport-E-Mail, und
   - Startseite: `https://ahnernoch.github.io/tagwerk/`
   - Datenschutzerklärung: `https://ahnernoch.github.io/tagwerk/datenschutz.html`
   - Autorisierte Domain: `ahnernoch.github.io`
   - ganz unten Kontaktdaten des Entwicklers → **Speichern**
4. [Zielgruppe](https://console.cloud.google.com/auth/audience) → **App veröffentlichen** → Bestätigen.
   (Ohne Veröffentlichung, im „Testmodus“, meldet Google alle 7 Tage ab.) Eine Prüfung durch Google ist für den Eigengebrauch nicht nötig.
5. [Client erstellen](https://console.cloud.google.com/auth/clients/create): Typ **Desktop-App** → **JSON herunterladen**.
6. In Tagwerk: ⚙ → Konten → **＋ Google** → JSON-Datei auswählen → **Mit Google anmelden**.
   Google zeigt „Google hat diese App nicht überprüft“ → **Erweitert → Weiter zu Tagwerk** (es ist deine eigene App) → Zugriff erlauben.

## Datenschutz
Tagwerk hat keinen eigenen Server. Termine, Kontakte und Zugangsdaten bleiben auf deinem PC und gehen nur an iCloud bzw. Google.
Details: [Datenschutzerklärung](https://ahnernoch.github.io/tagwerk/datenschutz.html).

## Grenzen
- Serien: Ändern/Löschen gilt für die ganze Serie; Serien lassen sich nicht ziehen.
- Erinnerungen kommen nur, solange Tagwerk läuft (es läuft nach dem Schließen im Infobereich weiter).
- Abos und Geburtstage sind nur lesbar. Anhänge werden nicht unterstützt.
- Nur Windows (x64). Das Programm ist nicht signiert.

## Entwickeln
Voraussetzung: Node.js 22.

```
npm install
npm run desktop                  # bauen und als Electron-App starten
npm run dist:win                 # release/Tagwerk-…-portable.exe bauen (geht auch unter Linux)
```

Tests:
```
node server/ical.test.ts         # iCal: Wiederholungen, Zeitzonen, alle Felder
node server/birthdays.test.ts    # Geburtstage aus vCards
node server/e2e.test.ts          # gegen einen Test-CalDAV/CardDAV-Server: anmelden, verschieben, anlegen, löschen, Geburtstage
```

Ein neues Release entsteht automatisch, wenn ein Tag `v*` gepusht wird (GitHub Actions baut die Windows-Datei).

Aufbau: React + TypeScript (Vite) für die Oberfläche, eine kleine Express-Brücke für CalDAV/CardDAV (tsdav, ical.js),
Electron für Fenster, Widget, Benachrichtigungen und Infobereich.

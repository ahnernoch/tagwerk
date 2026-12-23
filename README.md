# Tagwerk – Kalender für iCloud & Google (Windows)

Kleines Windows-Programm, um iCloud- und Google-Kalender anzusehen und zu bearbeiten.
Design inspiriert von morgen.so (per REA von der öffentlichen Seite erfasst), eigener Name und eigenes Aussehen.

## Funktionen
- Tag / 3 Tage / Woche / Monat, Mini-Monat, Design hell / dunkel / wie Windows
- **iCloud und Google** in beide Richtungen (CalDAV, mehrere Konten gleichzeitig): ansehen, anlegen, ziehen (verschieben,
  Länge ändern, in der Monatsansicht auf andere Tage), bearbeiten, löschen. Ein Jahr vor und zurück wird vorgeladen, Blättern ist
  sofort; Abgleich alle 60 s und beim Zurückkehren ins Fenster.
- Mehrtägige Termine (z. B. Urlaub) als durchgehender Streifen in Monat und Woche
- Termin öffnet sich als **Spalte rechts** (wie Notion Kalender) – das Fenster wird dafür breiter, der Kalender bleibt gleich groß;
  Hinzufügen/Abbrechen unten. Erinnerung als Einheit + Anzahl (z. B. „Stunden vorher“ 2). Eingeladene: Vorschläge aus
  iCloud-Kontakten und früher eingeladenen Adressen. Felder wie am iPhone: Titel, Standort, ganztägig, Beginn/Ende, Wegzeit, Wiederholen (+ Ende), Kalender,
  Eingeladene, Erinnerung + 2. Erinnerung, URL, Notizen. Serien: Änderungen gelten für die ganze Serie.
- **Geburtstage** aus den iCloud-Kontakten („🎁 Name“, Alter in den Notizen, nur lesen) – wie am iPhone
- **Abos** per Link (webcal/https .ics), nur lesen – z. B. Feiertage oder Googles „Geheime Adresse im iCal-Format“
- Alle Einstellungen hinter dem ⚙-Symbol: Konten & Abos, Kalender (sichtbar, **umbenennen**, **eigene Farbe** – nur lokal,
  iPhone bleibt unverändert), Design, Standardkalender, Standard-Erinnerung, **Kalenderwoche**, hervorgehobene Arbeitszeit,
  **Mit Windows starten** + **minimiert starten (nur Widget)**, Widget, Erinnerungen
- Monatsansicht: Mausrad blättert Monate; Ziehen verschiebt nur das Datum, die Uhrzeit bleibt
- **Rechtsklick** ins Raster: neuer Termin zur Uhrzeit oder ganztägig; auf einen Termin: Öffnen / Duplizieren / Löschen
- **Erinnerungen** als Windows-Benachrichtigung: nach den Erinnerungen des Termins (wie iPhone); Termine ohne eigene Erinnerung
  mit der Standard-Erinnerung (⚙ → Allgemein)
- **Desktop-Widget** „Nächste Termine“ (verschiebbar, Größe änderbar, optional immer im Vordergrund; Mausrad springt termin­weise)
- Eigenes App-Symbol (Kalender, auch in Taskleiste und Infobereich)
- Läuft im Hintergrund weiter, wenn das Fenster geschlossen wird; optional „Mit Windows starten“
- Tastatur: T heute, N neuer Termin, ←/→ blättern, D/3/W/M Ansicht, R abgleichen

## Installation (Windows)
`release/Tagwerk-1.6.2-portable.exe` starten – keine Installation nötig.
Windows SmartScreen warnt evtl. („Unbekannter Herausgeber“) → „Weitere Informationen“ → „Trotzdem ausführen“.

Beim ersten Start links Apple-ID + **app-spezifisches Passwort** eingeben
(account.apple.com → Anmelden und Sicherheit → App-spezifische Passwörter).
Es wird mit Windows-Verschlüsselung (DPAPI) nur auf diesem PC gespeichert.

## Google einrichten (einmalig, ca. 5 Minuten, kostenlos)
Google erlaubt Kalender-Zugriff nur über einen „OAuth-Client“. Große Apps (Notion, Outlook …) bringen einen eigenen, von Google
geprüften mit – das kostet Geld und eine Prüfung, deshalb legt man ihn für Tagwerk einmal selbst an. Die Schritte stehen mit
direkten Links auch in Tagwerk unter ⚙ → Konten → ＋ Google; am Ende reicht es, die heruntergeladene JSON-Datei auszuwählen.
1. https://console.cloud.google.com → oben „Projekt auswählen“ → **Neues Projekt** (z. B. „Tagwerk“).
2. **APIs & Dienste → Bibliothek** → „**CalDAV API**“ suchen → **Aktivieren**.
3. **Google Auth Platform → Branding**: App-Name „Tagwerk“, Nutzersupport-E-Mail und ganz unten **Kontaktdaten des Entwicklers**
   ausfüllen → **Speichern**. Dann **Zielgruppe → Testnutzer → Add users** → eigene Gmail-Adresse eintragen.
   („App veröffentlichen“ verlangt eine eigene Website mit Datenschutzerklärung – für den Eigengebrauch unnötig. Im Testmodus
   meldet Google alle 7 Tage ab; Tagwerk zeigt dann eine Benachrichtigung und links „Mit Google neu anmelden“.)
4. **Clients → Client erstellen** → Anwendungstyp **„Desktop-App“** → Name egal → erstellen.
   **JSON herunterladen** (oder Client-ID und Clientschlüssel kopieren).
5. In Tagwerk: ⚙ → Konten → **＋ Google** → JSON-Datei auswählen → **Mit Google anmelden**. Im Browser erscheint
   „Google hat diese App nicht überprüft“ → **Erweitert → Weiter zu Tagwerk** (es ist deine eigene App) → Kalender-Zugriff erlauben.

## Tests
```
node server/ical.test.ts        # iCal: Wiederholungen, Zeitzonen, alle Felder
node server/birthdays.test.ts   # Geburtstage aus vCards
node server/e2e.test.ts         # Brücke gegen Test-CalDAV/CardDAV-Server: anmelden, verschieben, anlegen, löschen, Geburtstage
```

## Entwickeln / bauen
```
npm install
npm run dist:win        # baut release/*.exe und *.zip (auch unter Linux)
```
Optionaler Server-Modus (Browser, Zugangsdaten aus .env): `npm run build && npm start`

## Grenzen
- Serien: Ändern/Löschen gilt immer für die ganze Serie (einzelne Vorkommen am iPhone ändern); Serien nicht per Ziehen.
- Erinnerungen kommen nur, solange Tagwerk läuft (Taskleisten-Symbol).
- Abos sind nur lesbar. Anhänge werden nicht unterstützt.
- Nicht signiert (SmartScreen-Hinweis beim ersten Start).
- Symbole neu erzeugen: `PW=<pfad>/playwright node scripts/icons.cjs`

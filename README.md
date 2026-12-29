# Tagwerk – iCloud & Google Calendar for Windows

**A free, open-source desktop calendar app for Windows 10/11 with two-way sync for iCloud (Apple Calendar) and Google Calendar.**
Use your iPhone calendar on your Windows PC – including the **iCloud birthday calendar** – without Outlook or the iCloud for Windows app.
No account, no cloud of its own, no tracking – Tagwerk talks directly to iCloud and Google via CalDAV.

![Week view](docs/bilder/woche.png)

**[⬇ Download for Windows](https://github.com/ahnernoch/tagwerk/releases/latest)** – `Tagwerk.exe` (1.4 MB), no installation needed.
Requires the free [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0); if it is missing, Windows offers the download.

> Interface in English and German – follows your Windows language, or choose it under ⚙ → General.

Inspired by morgen.so and Notion Calendar, but an independent project.

## Features
- **iCloud and Google, two-way** (several accounts at once): view, create, drag to move or resize, edit, delete.
  One year back and forward is preloaded, so paging is instant.
- **Day / 3 days / week / month** views, mini month, optional **week numbers**, **light / dark / follow Windows** theme
- Multi-day events (e.g. vacations) shown as **one continuous bar**
- Events open in a **side panel on the right** – the window grows for it, the calendar keeps its size.
  Fields like on the iPhone: title, location, all-day, start/end, travel time, repeat, calendar, invitees,
  two reminders, URL, notes
- **Invitees** with suggestions from your iCloud contacts and previously invited addresses
- **iCloud birthday calendar** from your contacts, like on the iPhone („🎁 Name“, age in the notes)
- **Subscriptions** by link (webcal/https .ics), e.g. holidays or waste collection calendars
- **Reminders** as Windows notifications
- **Desktop widget** with upcoming events (movable, optionally always on top)
- **Start with Windows**, optionally minimized (widget only)
- **Rename** and **recolor** calendars locally (nothing changes on your iPhone)
- Right-click the grid for a new event; right-click an event to open / duplicate / delete
- **Search** one year back and ahead
- Keyboard: `T` today, `Ctrl+N` new event, `Ctrl+F` search, `←/→` page, `D/3/W/M` view, `F5` sync, `Ctrl+,` settings

| Edit event | Month (dark) | Widget |
|---|---|---|
| ![Edit event](docs/bilder/termin.png) | ![Month dark](docs/bilder/monat-dunkel.png) | ![Widget](docs/bilder/widget.png) |

## Installation
1. Download `Tagwerk.exe` from [Releases](https://github.com/ahnernoch/tagwerk/releases/latest) and run it.
   Windows SmartScreen warns on first start („Unknown publisher“ – the program is not signed)
   → **More info → Run anyway**.
2. **iCloud**: enter your Apple ID and an **app-specific password**
   (account.apple.com → Sign-In and Security → App-Specific Passwords). Your normal Apple password is never used.
   Credentials are stored only on your PC, encrypted with Windows data protection (DPAPI).
3. **Google**: see below.

## Setting up Google (once, about 5 minutes, free)
Google only allows calendar access through an „OAuth client“. Big apps ship one that Google has reviewed; for Tagwerk,
**everyone creates their own** in their own Google account. Nobody shares a Google project, and your data stays between
you and Google. The steps, with direct links, are also in Tagwerk under ⚙ → Accounts → ＋ Google.

1. [Create a project](https://console.cloud.google.com/projectcreate) (e.g. „Tagwerk“).
2. [Enable the CalDAV API](https://console.cloud.google.com/apis/library/caldav.googleapis.com).
3. [Branding](https://console.cloud.google.com/auth/branding): app name „Tagwerk“, user support email, and
   - Application home page: `https://ahnernoch.github.io/tagwerk/`
   - Privacy policy: `https://ahnernoch.github.io/tagwerk/datenschutz.html`
   - Authorized domain: `ahnernoch.github.io`
   - developer contact at the bottom → **Save**

   (These are this project's public pages – anyone may use them for their own Tagwerk client.)
4. [Audience](https://console.cloud.google.com/auth/audience) → **Publish app** → Confirm.
   Without publishing („Testing“ mode) Google signs you out every 7 days. A Google review is not needed for personal use.
5. [Create client](https://console.cloud.google.com/auth/clients/create): type **Desktop app** → **Download JSON**.
6. In Tagwerk: ⚙ → Accounts → **＋ Google** → choose the JSON file → **Sign in with Google**.
   Google shows „Google hasn't verified this app“ → **Advanced → Go to Tagwerk** (it is your own app) → allow access.

## Privacy
Tagwerk has no server. Events, contacts and credentials stay on your PC and are only exchanged with iCloud or Google.
Details: [Privacy policy](https://ahnernoch.github.io/tagwerk/datenschutz.html).

## Limitations
- Recurring events: changes and deletion always apply to the whole series; series can't be dragged.
- Reminders only fire while Tagwerk is running (it keeps running in the system tray after closing the window).
- Subscriptions and birthdays are read-only. Attachments are not supported.
- Windows (x64) only. The program is not signed.

## Development
Tagwerk is a native app in C# / WPF (.NET 10), in the folder `win/`. Requires the .NET 10 SDK.

```
dotnet test win/Tagwerk.Tests                               # logic tests (also run on Linux)
dotnet publish win/Tagwerk -c Release -r win-x64 -o out     # out/Tagwerk.exe (on Linux add -p:EnableWindowsTargeting=true)
```

Pushing a tag `v*` creates a release automatically; the release notes come from [CHANGELOG.md](CHANGELOG.md).

The old Electron version (1.x) is available under the tag [v1.6.8](https://github.com/ahnernoch/tagwerk/tree/v1.6.8).

## License
[MIT](LICENSE) – free to use, change and share, also commercially.

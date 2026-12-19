# SumatraStreamDeckController

Proof-of-concept Stream Deck plugin that controls [SumatraPDF](https://www.sumatrapdfreader.org) on Windows, e.g.
for reading CBZ/CBR comics. It talks to the running SumatraPDF over DDE (service `SUMATRA`, topic `control`) and
runs SumatraPDF's own named commands, so no keystrokes are sent and the window doesn't need focus.

## Actions

| Action | SumatraPDF command |
|---|---|
| Previous Page | `[CmdGoToPrevPage]` |
| Next Page | `[CmdGoToNextPage]` |
| Previous File | `[CmdOpenPrevFileInFolder]` |
| Next File | `[CmdOpenNextFileInFolder]` |
| Previous Tab | `[CmdPrevTab]` |
| Next Tab | `[CmdNextTab]` |
| First Page / Last Page | `[CmdGoToFirstPage]` / `[CmdGoToLastPage]` |
| Single Page View | `[CmdSinglePageView]` |
| Facing View | `[CmdFacingView]`: two pages side by side, starting with pages 1 and 2 |
| Book View | `[CmdBookView]`: two pages side by side with the cover on its own, so spreads line up |
| Manga Mode | `[CmdToggleMangaMode]`: right-to-left page order in two-page views |
| Reopen Last Closed | `[CmdReopenLastClosedFile]`: only files closed since SumatraPDF started; it reopens them at page 1 |
| Custom Command | Any command, set in the key's settings, e.g. `CmdTogglePresentationMode` (brackets optional; `[CmdA][CmdB]` runs several) |

Previous / Next File open the neighbouring file in the current file's folder, in SumatraPDF's order.

The view keys are greyed out while another layout is active (continuous or not), or while no document is open. Manga Mode can't show its state: SumatraPDF doesn't report it.

**Page Dial** (Stream Deck +): turn for previous / next page, hold it pressed and turn for previous / next file, press
(without turning) or tap the touch strip to toggle fullscreen. Ticks are sent one command at a time; ticks that
arrive meanwhile are added up (turning back cancels them) and capped at 10 pages or 2 files, so a fast spin
doesn't keep SumatraPDF turning pages after the dial stops. The touch strip shows the file name, the page
("5 / 30") and a bar for how far through the file you are.

**Zoom Dial** (Stream Deck +): turn to zoom in / out, press or tap to fit the page to the window. The touch strip
shows the zoom ("150%", "Fit page", "Fit width").

A key or dial shows the alert when SumatraPDF isn't running or doesn't accept the command. A key press made while
SumatraPDF is closed fails at once, without asking the other programs on the desktop.

## How the displays are kept up to date

One shared poll reads SumatraPDF's state twice a second while any key or dial that shows it is on the deck, and
straight after every command, so changes made with the mouse or keyboard show up too.

- **SumatraPDF 3.7+** answers the DDE request `[GetFileState]` with the file, page, page count, zoom and view.
- **Older versions** can't be asked anything over DDE. The plugin then falls back to reading the file name from the
  window title and the page from the toolbar's page box (which stays up to date while the toolbar is hidden, e.g. in
  fullscreen). Zoom and view aren't available that way, so the Zoom Dial shows no value and the view keys all show their normal image.
  The fallback relies on SumatraPDF's window layout (checked with 3.5.2 and 3.6). An older SumatraPDF doesn't answer
  the request at all and drops the DDE conversation when asked, so the plugin asks each SumatraPDF window only once a
  minute after it didn't answer, and reconnects for the next command.

## Requirements

- Windows 10 or later, Stream Deck 7.6 or later
- SumatraPDF 3.5 or later (sending named commands over DDE needs 3.5+); 3.7 or later for zoom and view display.
  Tested with 3.5.2, 3.6 and 3.7.

## Notes

- With several SumatraPDF windows open, DDE connects to one of them (usually the one in front at the time), and the
  plugin stays with that window while its connection holds, even when another window is brought to the front; the
  displays show that same window. On SumatraPDF 3.7+ the connection normally holds all the time. Before 3.7 the
  once-a-minute `[GetFileState]` attempt drops it, so the next command reconnects to whichever SumatraPDF window is in
  front then: the plugin may switch to the front window up to once a minute. The same happens on 3.7+ after a request
  goes unanswered, or when the connection has gone stale (SumatraPDF closed or restarted).
- Connecting over DDE asks every top-level window on the desktop, so a program that has stopped responding can hold
  it up. The plugin connects only when it has to: it keeps the connection, and doesn't try while no SumatraPDF window
  is open, or while every SumatraPDF window is one Windows already reports as hung. That last check only skips a
  connect that can't succeed; it doesn't prevent stalls (Windows reports a window as hung only after about 5 seconds,
  and one responding SumatraPDF window is enough to try). A key gives up after 5 seconds, showing the alert, and a
  command that hasn't been sent by then isn't sent at all, also when a slow connection attempt finishes later. A
  command that was already sent can't be called back, though, so the key may show the alert although the command
  runs: one sent just before the 5 seconds ran out (e.g. queued behind a slow one) can still be accepted up to
  2 seconds later, and one SumatraPDF doesn't acknowledge within 2 seconds (it's busy, e.g. loading a large file)
  runs whenever SumatraPDF catches up. While a connection attempt is stuck, keys
  show the alert and the displays fall back to reading SumatraPDF's window.
- More actions are one line each: any `Cmd...` name SumatraPDF knows (see its Commands / keyboard shortcuts docs)
  can be sent the same way.
- Commands that open a dialog (e.g. `CmdFavoriteAdd`) make SumatraPDF hold back its answer until the dialog is
  closed, so the key shows the alert after 2 seconds even though the dialog opened.

## Building

Requires the .NET 10 SDK (the version in `global.json` or a later 10.0 one) and [Node.js](https://nodejs.org). The
build tools - [GitVersion](https://gitversion.net) and the [Elgato CLI](https://docs.elgato.com/streamdeck/cli/intro) -
are pinned in the repository (`.config/dotnet-tools.json` and `package.json`) and installed by `dotnet tool restore`
and `npm ci`.

`build-and-deploy.ps1` builds and tests the plugin, validates and packs it, and reinstalls it into Stream Deck (restarting
Stream Deck).

Released packages are self-contained: the GitHub build includes the .NET runtime, so users don't need to install it.
A local build is not, and runs on the .NET installed with the SDK.

## License

[MIT](LICENSE)

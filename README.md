# SumatraStreamDeckController

A Stream Deck plugin that controls [SumatraPDF](https://www.sumatrapdfreader.org) on Windows: turn pages, switch
files and tabs, change the page layout and zoom, with dials that show the current page and zoom. It is made with
comics and manga in CBZ/CBR files in mind, and works the same for PDF, EPUB and everything else SumatraPDF opens.

The plugin talks to the running SumatraPDF over DDE and runs SumatraPDF's own named commands. No keystrokes are sent,
so SumatraPDF doesn't need to be the window in front.

## Installation

1. Download `com.jkommer.sumatra.streamDeckPlugin` from the
   [latest release](https://github.com/jkommer/SumatraStreamDeckController/releases/latest).
2. Double-click it; Stream Deck asks to install the plugin.
3. Drag actions from the **SumatraPDF** category in Stream Deck's action list onto your keys and dials.

The package includes everything it needs; you don't need to install .NET.

### Requirements

- Windows 10 or later, Stream Deck 7.6 or later.
- SumatraPDF 3.5 or later. The zoom display and the greyed-out page-layout keys need 3.7 or later (see
  [Older SumatraPDF versions](#older-sumatrapdf-versions)). Tested with 3.5.2, 3.6 and 3.7.
- The dials need a Stream Deck + (or another device with dials).

## Keys

| Action | What it does |
|---|---|
| Previous Page / Next Page | Turn one page back or forward |
| First Page / Last Page | Jump to the first or last page |
| Previous File / Next File | Open the previous or next file in the current file's folder, in SumatraPDF's order |
| Previous Tab / Next Tab | Switch to the previous or next tab |
| Single Page View | Show one page at a time |
| Facing View | Show two pages side by side, starting with pages 1 and 2 |
| Book View | Show two pages side by side with the cover on its own, so two-page spreads line up |
| Manga Mode | Turn right-to-left page order in two-page views on or off |
| Reopen Last Closed | Reopen the file closed last |
| Custom Command | Run any SumatraPDF command (see [Custom Command](#custom-command)) |

The three page-layout keys are greyed out while another layout is active, so the one that isn't grey shows the
current layout. Continuous scrolling doesn't change this: Book View stays lit in continuous book view too.

A key shows the alert (a warning triangle) when SumatraPDF isn't running or doesn't accept the command.

## Dials

**Page Dial**

- Turn: previous / next page.
- Hold pressed and turn: previous / next file.
- Press (without turning) or tap the touch strip: toggle fullscreen, or another press action from the settings.
- Touch strip: the file name, the page ("5 / 30") and a bar for how far through the file you are.

**Zoom Dial**

- Turn: zoom out / in.
- Press or tap the touch strip: fit the page to the window, or another press action from the settings.
- Touch strip: the zoom ("150%", "Fit page", "Fit width"; SumatraPDF 3.7 or later).

A fast spin doesn't keep SumatraPDF turning pages long after the dial has stopped: each dial sends one command at a
time, adds up the ticks that arrive meanwhile (turning back cancels them), and stops adding at a limit, which can be
changed in the settings.

## Settings

Select an action on the deck to see its settings below the key.

### Custom Command

Any command SumatraPDF knows, as listed in SumatraPDF's documentation under "Commands", for example
`CmdTogglePresentationMode` or `CmdZoomFitWidthAndContinuous`. The square brackets can be left out. To run several
commands in order, put each in its own brackets: `[CmdBookView][CmdToggleMangaMode]`.

### Page Dial

| Setting | Values | Default |
|---|---|---|
| Press | Toggle fullscreen, Toggle presentation mode, Go to the first page, or Nothing | Toggle fullscreen |
| Pages ahead | Most pages a fast spin can queue up: 1 to 50 | 10 |
| Files ahead | Most files a fast spin can queue up: 1 to 10 | 2 |

### Zoom Dial

| Setting | Values | Default |
|---|---|---|
| Press | Fit page, Fit width, Fit content, or Nothing | Fit page |
| Steps ahead | Most zoom steps a fast spin can queue up: 1 to 20 | 4 |

Empty or invalid numbers use the default.

## FAQ

**A key shows the alert, but the command still happened.** SumatraPDF was busy (e.g. loading a large file) and
didn't confirm the command within 2 seconds, so the key gave up and showed the alert, but SumatraPDF ran the command
once it caught up. A command that hasn't been sent within 5 seconds is dropped instead, so key presses made while
SumatraPDF was busy don't all run at once afterwards.

**A Custom Command that opens a dialog always shows the alert.** SumatraPDF only confirms such a command once the
dialog is closed, so the key shows the alert after 2 seconds even though the dialog opened. Commands that need the
mouse or keyboard anyway are better left to them.

**Reopen Last Closed does nothing.** It only knows files closed since SumatraPDF was started, and reopens them at
page 1.

**Why doesn't the Manga Mode key show whether it is on?** SumatraPDF doesn't report it.

**I have several SumatraPDF windows open. Which one is controlled?** The plugin connects to one of them, usually
the one in front at the time, and stays with that window while the connection holds, even when another window is
brought to the front; the dials show that same window. On SumatraPDF 3.7 or later the connection normally holds all
the time. On older versions the plugin may switch to the window in front as often as every 15 seconds (see below). It
also reconnects after SumatraPDF is closed or restarted.

**A key press takes a long time when another program has stopped responding.** Connecting over DDE asks every
window on the desktop, so a program that hangs can hold it up. The plugin connects as rarely as it can: it keeps its
connection, doesn't try while no SumatraPDF window is open (a key press then shows the alert at once), and doesn't
try while every SumatraPDF window is one Windows reports as hung. A key still gives up after 5 seconds and shows the
alert; meanwhile the dials keep showing what they can read from SumatraPDF's window.

## Older SumatraPDF versions

SumatraPDF 3.7 can be asked for its state (file, page, page count, zoom and layout) over DDE, so the dials and keys
show it straight from SumatraPDF. Older versions can't be asked anything. With them, the plugin reads the file name
from SumatraPDF's window title and the page from its toolbar (which stays up to date while the toolbar is hidden,
e.g. in fullscreen). That gives the Page Dial its display, but not the zoom or the layout: the Zoom Dial shows no
value, and the page-layout keys all keep their normal image.

An older SumatraPDF also drops the DDE connection when it is asked for its state. The plugin therefore asks a window
that didn't answer only every 15 seconds, and the next command reconnects, to whichever SumatraPDF window is in front
at that moment.

## How the displays are kept up to date

While any key or dial that shows SumatraPDF's state is on the deck, one shared poll reads the state twice a second,
and straight after every command. Changes made with the mouse or keyboard show up too. A key or dial is only
updated when what it shows has changed; an update that failed is sent again on the next poll.

## Building

Requires the .NET 10 SDK (the version in `global.json` or a later 10.0 one) and [Node.js](https://nodejs.org). The
build tools - [GitVersion](https://gitversion.net) and the [Elgato CLI](https://docs.elgato.com/streamdeck/cli/intro) -
are pinned in the repository (`.config/dotnet-tools.json` and `package.json`) and installed by `dotnet tool restore`
and `npm ci`.

`build-and-deploy.ps1` builds and tests the plugin, validates and packs it, and reinstalls it into Stream Deck
(restarting Stream Deck).

The GitHub build runs the same steps for every push to `main` and every pull request. Pushing a version tag (e.g. `v1.2.0`) also
creates a draft GitHub release with the package. Released packages are self-contained: they include the .NET
runtime, so users don't need to install it. A local build is not, and runs on the .NET installed with the SDK.

Icons are hand-written SVG; [the icon style guide](src/SumatraStreamDeckController/Images/docs/ICON_STYLE_GUIDE.md)
describes how they are drawn. After changing the plugin icon's source (`Images/plugin/sumatra.svg`), run
`Images/tools/Build-PluginIcons.ps1` to render its PNG and ICO files.

## License

[MIT](LICENSE)

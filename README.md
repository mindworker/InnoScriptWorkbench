# Script Workbench

A graphical IDE for [Inno Setup](https://jrsoftware.org/isinfo.php) scripts (`*.iss`), written in C# and WPF.
It offers an editor, form views for every section, compiler integration and a debugger for Inno Setup 7 (64-bit).

![Script Workbench editing an installer script: section list, outline and the [Code] section with Pascal Script highlighting](assets/screenshots/editor.png)

## Download

Get the latest installer from [Releases](https://github.com/mindworker/InnoScriptWorkbench/releases): download `ScriptWorkbench-<version>-Setup.exe` and run it.
The installer comes in English and German and needs no administrator rights.
If something is missing, it tells you what and offers the download page:
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Inno Setup 7](https://jrsoftware.org/isdl.php), needed for compiling and debugging

The installer is not code-signed yet, so Windows SmartScreen may warn you. Choose "More info" → "Run anyway".

## Thank you, Inno Setup

This project would not exist without **Inno Setup**. Jordan Russell started it in 1997, and today he maintains it together with Martijn Laan.
For almost three decades it has been one of the most reliable installers for Windows: free, open source and superbly documented.
Pascal scripting makes nearly anything possible, and version 7 has fully arrived at 64-bit.
Countless applications are distributed with it, including some of our own, and including Script Workbench itself.

Script Workbench drives the Inno Setup compiler (`ISCC.exe` and the compiler DLL) and its debug interface.
Its field descriptions and defaults follow the Inno Setup documentation.
If you use Inno Setup, please consider [supporting it](https://jrsoftware.org/isdonate.php).

## Thank you, Inno Script Studio

Script Workbench is modelled on **Inno Script Studio** by Kymoto Solutions.
For many years it was *the* front end for Inno Setup:
- scripts as clear forms and tables, not just text;
- a debugger with breakpoints;
- a well-designed workflow from the wizard to the finished setup.

Inno Script Studio is no longer developed and does not support Inno Setup 7.
Script Workbench aims to keep that way of working alive: the same ideas, the same workflow, the familiar shortcuts.

It is an **independent reimplementation**. No program code, icons or help texts from Inno Script Studio were used.
This project is not affiliated with Kymoto Solutions or the Inno Setup developers.

## Features

- **Editor** (AvalonEdit):
  - syntax highlighting for Inno sections and Pascal Script, with folding, bookmarks and auto-completion;
  - live syntax checking with squiggles, a structure tree, find and replace.
- **Form views:**
  - setup options as a dialog with categories;
  - grids for Files, Icons, Registry, INI, Run and every other section.
  - Every change goes straight into the script as one undo step, and the script keeps its formatting and encoding.
- **Compiling** with ISCC, including pre-/post-compile steps, jump to error and sign tools.
- **Debugger** via the compiler DLL:
  - breakpoints, step into, step over and run to cursor;
  - evaluating constants;
  - debugging both setup and uninstall.
- **Script wizard**, templates and helper generators (file associations, fonts, internet shortcuts, ODBC/BDE).
  Import of `.reg`, `.ini` and `.isl` files.
- **Interface:** dockable windows, customizable shortcuts and colours.
- **Languages:** English and German, switchable at runtime. More languages are plain JSON files (see below).
- **Command line:** `ScriptWorkbench.exe -compile "file.iss"`, `-wizard`, `-help`.

## Screenshots

The screenshots show `samples/HarborNotes/HarborNotes.iss`, the installer script of a made-up note-taking app.

**Debugger** paused at a breakpoint in `InitializeWizard`, with the setup's log in the debugger output:

![Debugger paused at a breakpoint](assets/screenshots/debugger.png)

**Section grid** for `[Files]`: every entry as a row, with toolbar actions to add files and folders:

![Grid view of the Files section](assets/screenshots/section-files.png)

**Setup options** in categories, with defaults and a help button for each directive:

![Setup options dialog](assets/screenshots/setup-options.png)

**Entry properties** for a single `[Files]` line, with tabs for components, tasks and languages:

![Properties dialog of a Files entry](assets/screenshots/entry-files.png)

**Options**: colours for Inno sections and Pascal Script, with a live preview:

![Options dialog, Inno Styler page](assets/screenshots/options-styler.png)

## Building from source

Requirements: Windows 10/11 x64, .NET 10 SDK, Inno Setup 7.

```
dotnet build ScriptWorkbench.sln -c Release
dotnet test tests/ScriptWorkbench.Tests
```

Build the installer (`installer\Output\ScriptWorkbench-<version>-Setup.exe`):

```
powershell -ExecutionPolicy Bypass -File build-setup.ps1
```

UI self-test. It opens every window and view with the Inno Setup example scripts, in every language:

```
ScriptWorkbench.exe -selftest selftest.txt
```

Regenerate the README screenshots (renders the windows off-screen, so the desktop stays usable):

```
powershell -ExecutionPolicy Bypass -File tools\make-screenshots.ps1
```

## Adding a language

Translations are JSON files. Put them in the `Languages` folder next to the program, or in `%APPDATA%\ScriptWorkbench\Languages`:

```json
{
 "_name": "Français",
 "_File": "_Fichier",
 "New Script": "Nouveau script"
}
```

- Keys are the English UI texts, and `_` marks the access key.
- Missing entries fall back to English, so a partial translation already works.
- [`src/ScriptWorkbench/Languages/de.json`](src/ScriptWorkbench/Languages/de.json) is a complete template.

New languages are welcome as pull requests.

## Libraries

- [AvalonEdit](https://github.com/icsharpcode/AvalonEdit): MIT
- [AvalonDock (Dirkster)](https://github.com/Dirkster99/AvalonDock): MS-PL
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet): MIT
- [xUnit](https://xunit.net/) (tests only): Apache 2.0

## License

[MIT](LICENSE)

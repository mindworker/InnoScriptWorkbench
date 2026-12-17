# Script Workbench

Eine grafische Entwicklungsumgebung für [Inno Setup](https://jrsoftware.org/isinfo.php)-Skripte (`*.iss`), geschrieben in C# und WPF.
Sie bietet Editor, Formularansichten für alle Abschnitte, Compiler-Anbindung und Debugger, für Inno Setup 7 (64 Bit).

*English version below.*

## Danke, Inno Setup

Ohne **Inno Setup** gäbe es dieses Projekt nicht. Jordan Russell hat es 1997 begonnen, heute pflegt er es zusammen mit Martijn Laan.
Seit fast drei Jahrzehnten ist es eines der zuverlässigsten Installationssysteme für Windows: kostenlos, quelloffen, hervorragend dokumentiert.
Das Pascal-Scripting macht fast alles möglich, und mit Version 7 ist es konsequent bei 64 Bit angekommen.
Unzählige Programme werden damit verteilt, auch einige unserer eigenen.

Script Workbench ruft den Compiler von Inno Setup auf (`ISCC.exe` und die Compiler-DLL) und nutzt dessen Debug-Schnittstelle.
Die Feldbeschreibungen und Standardwerte folgen der Inno-Setup-Dokumentation.
Wer Inno Setup nutzt, sollte über eine [Unterstützung des Projekts](https://jrsoftware.org/isdonate.php) nachdenken.

## Danke, Inno Script Studio

Das Vorbild für Script Workbench ist **Inno Script Studio** von Kymoto Solutions.
Viele Jahre war es für viele Entwickler *die* Oberfläche für Inno Setup:
- Skripte nicht nur als Text, sondern als übersichtliche Formulare und Tabellen bearbeiten;
- ein Debugger mit Haltepunkten;
- ein durchdachter Arbeitsablauf vom Assistenten bis zum fertigen Setup.

Inno Script Studio wird nicht mehr weiterentwickelt und unterstützt Inno Setup 7 nicht mehr.
Script Workbench will diese Arbeitsweise erhalten: gleiche Ideen, gleiche Abläufe, gewohnte Tastenkürzel.

Es ist eine **eigenständige Neuentwicklung**. Programmcode, Icons und Hilfetexte von Inno Script Studio wurden nicht übernommen.
Das Projekt steht in keiner Verbindung zu Kymoto Solutions oder zu den Entwicklern von Inno Setup.

## Funktionen

- **Editor** (AvalonEdit): Syntaxhervorhebung für Inno-Abschnitte und Pascal Script, Faltung, Lesezeichen, Autovervollständigung.
  Außerdem Syntaxprüfung mit Unterstreichung, Strukturbaum und Suchen und Ersetzen.
- **Formularansichten:** Setup-Optionen als Dialog mit Kategorien, Tabellen für Dateien, Verknüpfungen, Registry, INI, Ausführen und alle übrigen Abschnitte.
  Jede Änderung geht direkt ins Skript, als ein Rückgängig-Schritt; Formatierung und Kodierung des Skripts bleiben erhalten.
- **Kompilieren** mit ISCC, inklusive Pre-/PostCompile-Schritten, Fehlersprung und Code-Signing-Tools.
- **Debugger** über die Compiler-DLL: Haltepunkte, Einzelschritt, Gesamtschritt, Ausführen bis Cursor, Konstanten auswerten, Setup und Deinstallation.
- **Assistent** für neue Skripte, Vorlagen, Hilfsgeneratoren (Dateizuordnung, Schriften, Internet-Verknüpfung, ODBC/BDE).
  Import von `.reg`, `.ini` und `.isl`.
- **Oberfläche** mit andockbaren Fenstern, frei belegbaren Tastenkürzeln und anpassbaren Farben.
- **Sprachen:** Deutsch und Englisch, im laufenden Betrieb umschaltbar.
  Weitere Sprachen sind einfache JSON-Dateien (siehe unten).
- **Kommandozeile:** `ScriptWorkbench.exe -compile "Datei.iss"`, `-wizard`, `-help`.

## Voraussetzungen

- Windows 10/11 x64
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download)
- [Inno Setup 7](https://jrsoftware.org/isdl.php); wird automatisch gefunden

## Bauen

```
dotnet build ScriptWorkbench.sln -c Release
dotnet test tests/ScriptWorkbench.Tests
```

Selbsttest der Oberfläche (öffnet alle Fenster und Ansichten mit den Beispielskripten von Inno Setup, in allen Sprachen):

```
ScriptWorkbench.exe -selftest selftest.txt
```

## Weitere Sprachen

Übersetzungen liegen als JSON-Datei im Ordner `Languages` neben dem Programm oder in `%APPDATA%\ScriptWorkbench\Languages`:

```json
{
 "_name": "Français",
 "_Datei": "_Fichier",
 "Neues Skript": "Nouveau script"
}
```

Schlüssel ist der deutsche Text, `_` markiert die Zugriffstaste.
Fehlende Einträge bleiben deutsch, eine Teilübersetzung funktioniert also schon.
`src/ScriptWorkbench/Languages/en.json` ist eine vollständige Vorlage.
Neue Sprachen sind als Pull Request willkommen.

## Verwendete Bibliotheken

- [AvalonEdit](https://github.com/icsharpcode/AvalonEdit): MIT
- [AvalonDock (Dirkster)](https://github.com/Dirkster99/AvalonDock): MS-PL
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet): MIT
- [xUnit](https://xunit.net/) (nur Tests): Apache 2.0

---

# Script Workbench (English)

A graphical IDE for [Inno Setup](https://jrsoftware.org/isinfo.php) scripts (`*.iss`), written in C# and WPF.
It offers an editor, form views for every section, compiler integration and a debugger for Inno Setup 7 (64-bit).

## Thank you, Inno Setup

This project would not exist without **Inno Setup**. Jordan Russell started it in 1997, and today he maintains it together with Martijn Laan.
For almost three decades it has been one of the most reliable installers for Windows: free, open source and superbly documented.
Pascal scripting makes nearly anything possible, and version 7 has fully arrived at 64-bit.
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

- Editor with syntax highlighting, folding, bookmarks, auto-completion, live syntax checking, outline, find and replace.
- Form views for setup options and all entry sections. Edits go straight into the script as one undo step, and the script keeps its formatting and encoding.
- Compile with ISCC (pre/post-compile steps, error navigation, sign tools).
- Debugger via the compiler DLL: breakpoints, step into/over, run to cursor, evaluate constants, setup and uninstall.
- Script wizard, templates, helper generators, `.reg`/`.ini`/`.isl` import.
- Dockable windows, customizable shortcuts and colours.
- **German and English UI, switchable at runtime.** More languages are plain JSON files, see "Weitere Sprachen" above: keys are the German texts.

Requirements: Windows 10/11 x64, .NET 10 Desktop Runtime, Inno Setup 7.
Build: `dotnet build ScriptWorkbench.sln -c Release`.

## License

See [LICENSE](LICENSE).

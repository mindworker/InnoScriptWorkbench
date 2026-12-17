using System.Diagnostics;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.Schema;
using ScriptWorkbench.Core.Settings;

namespace ScriptWorkbench.Infrastructure;

/// <summary>Globaler Zustand: Einstellungen und gefundene Inno-Setup-Installation.</summary>
public static class AppState
{
    public static AppSettings Settings { get; set; } = new();
    public static InnoSetupInstallation? Installation { get; private set; }

    public static void DetectInstallation()
    {
        Installation = InnoSetupInstallation.FromDirectory(Settings.CompilerDirectory)
            ?? InnoSetupInstallation.FindAll().OrderByDescending(i => i.MajorVersion).FirstOrDefault();
    }

    public static void SetCompilerDirectory(string? dir)
    {
        Settings.CompilerDirectory = string.IsNullOrWhiteSpace(dir) ? null : dir;
        DetectInstallation();
    }
}

/// <summary>Öffnet die Hilfe von Inno Setup (ISetup.chm) zu einem Thema.</summary>
public static class HelpService
{
    public static void ShowTopic(string? topic)
    {
        var inst = AppState.Installation;
        if (inst == null || !File.Exists(inst.HelpFile))
        {
            Ui.Warn(L("Die Hilfe von Inno Setup wurde nicht gefunden. Bitte das Inno-Setup-Verzeichnis in den Optionen angeben."));
            return;
        }
        var arg = string.IsNullOrEmpty(topic) ? inst.HelpFile : $"{inst.HelpFile}::/{topic}";
        try { Process.Start(new ProcessStartInfo("hh.exe", "\"" + arg + "\"") { UseShellExecute = true }); }
        catch (Exception ex) { Ui.Error(ex.Message); }
    }

    /// <summary>Thema zu einem Wort (Direktive, Abschnitt, Parameter oder Konstante).</summary>
    public static string? TopicFor(string word, string? section)
    {
        var s = InnoSchema.Instance;
        word = word.Trim('[', ']', '{', '}', ' ', ':', '=');
        if (word.Length == 0) return section != null ? s.Section(section)?.Topic : null;
        if (s.Section(word) is { } sec) return sec.Topic;
        if (s.Directive(word) is { } d) return d.Topic;
        if (section != null && s.Section(section) is { } sec2) return sec2.Topic;
        if (s.Constants.Contains(word, StringComparer.OrdinalIgnoreCase)) return "topic_consts.htm";
        return null;
    }
}

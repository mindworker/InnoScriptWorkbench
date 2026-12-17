using System.Diagnostics;
using Microsoft.Win32;

namespace ScriptWorkbench.Core.Compiler;

/// <summary>Eine gefundene Inno-Setup-Installation.</summary>
public sealed record InnoSetupInstallation(string Directory, string Version)
{
    public string IsccPath => Path.Combine(Directory, "ISCC.exe");
    public string CompilerDllPath => Path.Combine(Directory, "ISCmplr.dll");
    public string HelpFile => Path.Combine(Directory, "ISetup.chm");
    public string ExamplesDirectory => Path.Combine(Directory, "Examples");
    public string LanguagesDirectory => Path.Combine(Directory, "Languages");
    public string DefaultMessagesFile => Path.Combine(Directory, "Default.isl");

    /// <summary>Die IDE von Inno Setup (ISIDE.exe ab Version 7, vorher Compil32.exe).</summary>
    public string? IdePath => new[] { "ISIDE.exe", "Compil32.exe" }.Select(f => Path.Combine(Directory, f)).FirstOrDefault(File.Exists);

    public int MajorVersion => int.TryParse(Version.Split('.')[0], out var v) ? v : 0;

    public static InnoSetupInstallation? FromDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        dir = dir.Trim().TrimEnd('\\');
        if (!File.Exists(Path.Combine(dir, "ISCC.exe"))) return null;
        return new InnoSetupInstallation(dir, DetectVersion(dir));
    }

    private static string DetectVersion(string dir)
    {
        foreach (var f in new[] { "ISCC.exe", "ISCmplr.dll", "ISIDE.exe", "Compil32.exe" })
        {
            var p = Path.Combine(dir, f);
            if (!File.Exists(p)) continue;
            var vi = FileVersionInfo.GetVersionInfo(p);
            var v = vi.ProductVersion ?? vi.FileVersion;
            if (!string.IsNullOrWhiteSpace(v) && v != "0.0.0.0") return v.Trim();
        }
        // Inno Setup 7 trägt keine Versionsinfo in die Dateien ein: Deinstallations-Eintrag des Installers lesen
        if (RegistryVersion(dir) is { } rv) return rv;
        // Fallback: Ordnername "Inno Setup 7"
        var name = Path.GetFileName(dir);
        var digits = new string(name.Where(char.IsDigit).ToArray());
        return digits.Length > 0 ? digits : "?";
    }

    private static string? RegistryVersion(string dir)
    {
        string Norm(string p) => p.Trim().TrimEnd('\\', '/').ToUpperInvariant();
        var want = Norm(dir);
        foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
            foreach (var view in new[] { @"Software\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                try
                {
                    using var un = hive.OpenSubKey(view);
                    if (un == null) continue;
                    foreach (var name in un.GetSubKeyNames().Where(n => n.StartsWith("Inno Setup", StringComparison.OrdinalIgnoreCase)))
                    {
                        using var k = un.OpenSubKey(name);
                        if (k?.GetValue("InstallLocation") is string loc && Norm(loc) == want && k.GetValue("DisplayVersion") is string v && v.Length > 0)
                            return v.Replace("(32-bit)", "").Trim();
                    }
                }
                catch { }
            }
        return null;
    }

    /// <summary>Sucht installierte Versionen, neueste zuerst.</summary>
    public static List<InnoSetupInstallation> FindAll()
    {
        var dirs = new List<string>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var bk = RegistryKey.OpenBaseKey(hive, view);
                using var un = bk.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (un == null) continue;
                foreach (var name in un.GetSubKeyNames().Where(n => n.StartsWith("Inno Setup", StringComparison.OrdinalIgnoreCase) && n.EndsWith("_is1")))
                {
                    using var k = un.OpenSubKey(name);
                    if (k?.GetValue("InstallLocation") is string loc) dirs.Add(loc);
                }
            }
            catch { /* Zugriff verweigert o. ä. */ }
        }
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        foreach (var root in new[] { pf, pf86, local })
            foreach (var v in new[] { "7", "6", "5" })
                dirs.Add(Path.Combine(root, "Inno Setup " + v));
        return dirs.Select(FromDirectory).Where(i => i != null).Select(i => i!)
            .GroupBy(i => Path.GetFullPath(i.Directory), StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderByDescending(i => i.MajorVersion).ThenByDescending(i => i.Version).ToList();
    }
}

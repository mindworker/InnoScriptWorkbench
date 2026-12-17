using System.Windows.Controls;

namespace ScriptWorkbench.Infrastructure;

/// <summary>
/// Windows-Versionen für MinVersion/OnlyBelowVersion (Inno Setup 7: nur noch eine Angabe Haupt.Unter[.Build][spN],
/// die frühere Trennung in „Windows“ und „Windows NT“ gibt es nicht mehr).
/// </summary>
public static class WindowsVersions
{
    public static readonly (string Version, string Name)[] Known =
    [
        ("6.1", "Windows 7 / Server 2008 R2"),
        ("6.1sp1", "Windows 7 SP1 / Server 2008 R2 SP1"),
        ("6.2", "Windows 8 / Server 2012"),
        ("6.3", "Windows 8.1 / Server 2012 R2"),
        ("10.0", "Windows 10 / 11 (alle)"),
        ("10.0.10240", "Windows 10 Version 1507"),
        ("10.0.14393", "Windows 10 Version 1607 / Server 2016"),
        ("10.0.17763", "Windows 10 Version 1809 / Server 2019"),
        ("10.0.19041", "Windows 10 Version 2004"),
        ("10.0.19045", "Windows 10 Version 22H2"),
        ("10.0.20348", "Windows Server 2022"),
        ("10.0.22000", "Windows 11 Version 21H2"),
        ("10.0.22621", "Windows 11 Version 22H2"),
        ("10.0.22631", "Windows 11 Version 23H2"),
        ("10.0.26100", "Windows 11 Version 24H2 / Server 2025"),
        ("10.0.26200", "Windows 11 Version 25H2"),
        ("10.0.26300", "Windows 11 Version 26H2 (auch 26H1)"),
    ];

    private static string Display((string Version, string Name) k) => $"{k.Version}   –   {k.Name}";

    /// <summary>Text, der im Feld für einen Wert erscheint (bekannte Versionen mit Namen).</summary>
    public static string Format(string value)
    {
        var k = Known.FirstOrDefault(x => x.Version.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));
        return k.Version != null ? Display(k) : value;
    }

    /// <summary>Wert aus dem Feldtext: nur die Versionsnummer vor dem Namen.</summary>
    public static string Parse(string text)
    {
        var t = text.Trim();
        int i = t.IndexOf("   –", StringComparison.Ordinal);
        return i >= 0 ? t[..i].Trim() : t;
    }

    /// <summary>Editierbares Auswahlfeld mit allen bekannten Versionen; freie Eingabe bleibt möglich.</summary>
    public static ComboBox CreateCombo(string value, string? emptyText = null)
    {
        var cb = new ComboBox { IsEditable = true, ToolTip = L("Windows-Version wählen oder als Haupt.Unter[.Build][spN] eingeben") };
        if (emptyText != null) cb.Items.Add(emptyText);
        foreach (var k in Known) cb.Items.Add(Display(k));
        cb.Text = value.Length == 0 && emptyText != null ? emptyText : Format(value);
        return cb;
    }
}

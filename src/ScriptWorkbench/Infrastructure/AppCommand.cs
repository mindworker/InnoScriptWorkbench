using System.Windows.Input;

namespace ScriptWorkbench.Infrastructure;

/// <summary>Ein Befehl des Programms mit Text, Symbol und (anpassbarem) Tastenkürzel.</summary>
public sealed class AppCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public AppCommand(string id, string text, string? glyph, string? gesture, Action execute, Func<bool>? canExecute = null,
        string? toolTip = null, bool showTextInToolbar = false)
    {
        Id = id; _text = text; Glyph = glyph; DefaultGesture = gesture; Gesture = gesture;
        _execute = execute; _canExecute = canExecute; ToolTip = toolTip; ShowTextInToolbar = showTextInToolbar;
    }

    public string Id { get; }
    private readonly string _text;
    /// <summary>Menütext in der aktuellen Sprache.</summary>
    public string Text => L(_text);
    /// <summary>Deutscher Originaltext (Schlüssel).</summary>
    public string SourceText => _text;
    public string? Glyph { get; }
    public string? DefaultGesture { get; }
    public string? Gesture { get; set; }
    public string? ToolTip { get; }
    public bool ShowTextInToolbar { get; }
    /// <summary>Für Häkchen-Befehle.</summary>
    public Func<bool>? IsChecked { get; init; }

    public string PlainText => Text.Replace("_", "");

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) { if (CanExecute(parameter)) _execute(); }

    public KeyGesture? ParseGesture()
    {
        if (string.IsNullOrWhiteSpace(Gesture)) return null;
        try { return (KeyGesture?)new KeyGestureConverter().ConvertFromInvariantString(Gesture); }
        catch { return null; }
    }

    /// <summary>Anzeigetext des Kürzels auf Deutsch.</summary>
    public string GestureText => DisplayGesture(Gesture);

    public static string DisplayGesture(string? g)
    {
        if (string.IsNullOrEmpty(g)) return "";
        var parts = g.Split('+').Select(p => p.Trim()).Select(p =>
            p.Length == 2 && p[0] == 'D' && char.IsDigit(p[1]) ? p[1..] : p switch
            {
                "Ctrl" => L("Strg"), "Shift" => L("Umschalt"), "Insert" => L("Einfg"), "Delete" => L("Entf"),
                "Return" or "Enter" => L("Eingabe"), "Space" => L("Leertaste"), "Tab" => "Tab", _ => p,
            });
        return string.Join("+", parts);
    }
}

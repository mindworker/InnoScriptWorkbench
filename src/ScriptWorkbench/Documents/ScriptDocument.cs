using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Document;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Editor;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench.Documents;

public interface IScriptView
{
    string Key { get; }
    void Refresh();
}

/// <summary>Ein geöffnetes Skript (ein Tab): Editor und die grafischen Ansichten auf denselben Text.</summary>
public sealed class ScriptDocument : Grid
{
    private static int _untitled;
    private LoadedScript? _loaded;
    private ScriptModel? _model;
    private FileSystemWatcher? _watcher;
    private DateTime _lastWrite;
    private bool _externalPending;
    private readonly ContentControl _viewHost = new();
    private readonly Dictionary<string, IScriptView> _views = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public ScriptEditor Editor { get; } = new();
    public object? CurrentViewObject => CurrentView == "Script" ? Editor : _viewHost.Content;
    public string? FilePath { get; private set; }
    public string UntitledName { get; }
    public string CurrentView { get; private set; } = "Script";
    public bool ReadOnly { get => Editor.IsReadOnly; set => Editor.IsReadOnly = value; }

    public event Action? StateChanged;
    public event Action? ModelChanged;
    public event Action<string>? ViewChanged;

    public ScriptDocument()
    {
        UntitledName = "Unbenannt" + (++_untitled) + ".iss";
        Children.Add(Editor);
        Children.Add(_viewHost);
        _viewHost.Visibility = Visibility.Collapsed;
        Editor.ApplySettings(AppState.Settings);
        Editor.Document.UndoStack.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UndoStack.IsOriginalFile)) StateChanged?.Invoke();
        };
        Editor.Document.TextChanged += (_, _) =>
        {
            _model = null;
            _refreshTimer.Stop(); _refreshTimer.Start();
        };
        _refreshTimer.Tick += (_, _) =>
        {
            _refreshTimer.Stop();
            if (CurrentView != "Script" && _views.TryGetValue(CurrentView, out var v)) v.Refresh();
            ModelChanged?.Invoke();
        };
        IsVisibleChanged += (_, _) => { if (IsVisible && _externalPending) Dispatcher.BeginInvoke(CheckExternalChange); };
    }

    public string DisplayName => FilePath != null ? Path.GetFileName(FilePath) : UntitledName;
    public bool IsDirty => !Editor.Document.UndoStack.IsOriginalFile;
    public string Text => Editor.Document.Text;
    public string? Directory => FilePath != null ? Path.GetDirectoryName(FilePath) : null;
    public System.Text.Encoding? LoadedEncoding => _loaded?.Encoding;

    public ScriptModel Model => _model ??= ScriptModel.Parse(Editor.Document.Text);

    /// <summary>Basisordner für relative Pfade (Skriptordner bzw. SourceDir).</summary>
    public string? SourceDirectory => PathUtil.SourceDirectory(FilePath, Model.GetDirective("Setup", "SourceDir"));

    public static ScriptDocument Open(string path)
    {
        var d = new ScriptDocument();
        d.Load(path);
        return d;
    }

    /// <summary>Arbeitskopie für modale Dialoge: gleicher Text und Pfad, aber ohne Dateiüberwachung.</summary>
    public static ScriptDocument Shadow(ScriptDocument original)
    {
        var d = new ScriptDocument { FilePath = original.FilePath };
        _untitled--;
        d.Editor.Document.Text = original.Text;
        d.Editor.Document.UndoStack.ClearAll();
        return d;
    }

    /// <summary>Ersetzt den Text durch <paramref name="newText"/>, ändert aber nur den abweichenden Mittelteil (ein Undo-Schritt).</summary>
    public void ReplaceTextMinimal(string newText)
    {
        var old = Editor.Document.Text;
        if (old == newText) return;
        if (Editor.IsReadOnly) { Ui.Warn(L("Das Skript ist schreibgeschützt.")); return; }
        int pre = 0, max = Math.Min(old.Length, newText.Length);
        while (pre < max && old[pre] == newText[pre]) pre++;
        int suf = 0;
        while (suf < max - pre && old[old.Length - 1 - suf] == newText[newText.Length - 1 - suf]) suf++;
        Editor.Document.Replace(pre, old.Length - pre - suf, newText.Substring(pre, newText.Length - pre - suf));
        _model = null;
        if (CurrentView != "Script" && _views.TryGetValue(CurrentView, out var v)) v.Refresh();
        ModelChanged?.Invoke();
    }

    /// <summary>Wird gesetzt, damit Setup-Optionen und Sprachoptionen als modales Fenster statt als Ansicht erscheinen.</summary>
    public static Func<ScriptDocument, string, bool>? ModalViewHandler { get; set; }

    public static ScriptDocument New(string text)
    {
        var d = new ScriptDocument();
        d.Editor.Document.Text = text;
        d.Editor.Document.UndoStack.ClearAll();
        if (text.Length > 0)
        {
            // Neue Skripte mit Inhalt gelten als ungespeichert
            d.Editor.Document.UndoStack.DiscardOriginalFileMarker();
        }
        return d;
    }

    private void Load(string path)
    {
        _loaded = ScriptFile.Load(path);
        FilePath = Path.GetFullPath(path);
        Editor.Document.Text = _loaded.Text;
        Editor.Document.UndoStack.ClearAll();
        Editor.Document.UndoStack.MarkAsOriginalFile();
        Editor.Document.FileName = FilePath;
        _lastWrite = File.GetLastWriteTimeUtc(FilePath);
        Watch();
        StateChanged?.Invoke();
    }

    public void Save(string? path = null)
    {
        path ??= FilePath ?? throw new InvalidOperationException("Kein Dateiname");
        var data = ScriptFile.Encode(Editor.Document.Text, AppState.Settings.SaveEncoding,
            path.Equals(FilePath, StringComparison.OrdinalIgnoreCase) ? _loaded : null);
        _watcher?.Dispose(); _watcher = null;
        ScriptFile.Save(path, data, AppState.Settings.BackupOnSave);
        _loaded = ScriptFile.Decode(data);
        FilePath = Path.GetFullPath(path);
        Editor.Document.FileName = FilePath;
        Editor.Document.UndoStack.MarkAsOriginalFile();
        if (!AppState.Settings.UndoAfterSave) Editor.Document.UndoStack.ClearAll();
        _lastWrite = File.GetLastWriteTimeUtc(FilePath);
        Watch();
        StateChanged?.Invoke();
    }

    private void Watch()
    {
        if (FilePath == null) return;
        _watcher?.Dispose();
        try
        {
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(FilePath)!, Path.GetFileName(FilePath))
            { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName, EnableRaisingEvents = true };
            _watcher.Changed += (_, _) => Dispatcher.BeginInvoke(() => { _externalPending = true; if (IsVisible) CheckExternalChange(); });
        }
        catch { _watcher = null; }
    }

    private bool _asking;
    private void CheckExternalChange()
    {
        if (_asking || FilePath == null || !File.Exists(FilePath)) return;
        _externalPending = false;
        DateTime t;
        try { t = File.GetLastWriteTimeUtc(FilePath); } catch { return; }
        if (t == _lastWrite) return;
        _lastWrite = t;
        _asking = true;
        try
        {
            var msg = IsDirty
                ? LF("„{0}“ wurde außerhalb des Programms geändert.\n\nNeu laden und die eigenen Änderungen verwerfen?", DisplayName)
                : LF("„{0}“ wurde außerhalb des Programms geändert.\n\nNeu laden?", DisplayName);
            if (Ui.Ask(msg)) Reload();
        }
        finally { _asking = false; }
    }

    public void Reload()
    {
        if (FilePath == null) return;
        int caret = Editor.CaretOffset;
        var loaded = ScriptFile.Load(FilePath);
        _loaded = loaded;
        Editor.Document.Replace(0, Editor.Document.TextLength, loaded.Text);
        Editor.Document.UndoStack.MarkAsOriginalFile();
        Editor.CaretOffset = Math.Min(caret, Editor.Document.TextLength);
        _lastWrite = File.GetLastWriteTimeUtc(FilePath);
        StateChanged?.Invoke();
    }

    /// <summary>Wendet eine Bearbeitung als eine Undo-Einheit an.</summary>
    public void Apply(ScriptEdit edit)
    {
        if (edit.IsEmpty) return;
        if (Editor.IsReadOnly) { Ui.Warn(L("Das Skript ist schreibgeschützt.")); return; }
        var doc = Editor.Document;
        doc.BeginUpdate();
        try
        {
            foreach (var c in edit.GetOrderedChanges()) doc.Replace(c.Offset, c.Length, c.Text);
        }
        finally { doc.EndUpdate(); }
        _model = null;
        // Ansicht sofort aktualisieren
        if (CurrentView != "Script" && _views.TryGetValue(CurrentView, out var v)) v.Refresh();
        ModelChanged?.Invoke();
    }

    public ScriptEdit BeginEdit() => new(Model);

    // --- Ansichten
    public void ShowView(string key)
    {
        if (ModalViewHandler != null && (key.StartsWith("Setup", StringComparison.OrdinalIgnoreCase) || key.Equals("LangOptions", StringComparison.OrdinalIgnoreCase))
            && ModalViewHandler(this, key)) return;
        if (key.Equals("Script", StringComparison.OrdinalIgnoreCase) || key.Equals("Code", StringComparison.OrdinalIgnoreCase))
        {
            CurrentView = "Script";
            _viewHost.Visibility = Visibility.Collapsed;
            Editor.Visibility = Visibility.Visible;
            if (key.Equals("Code", StringComparison.OrdinalIgnoreCase) && Model.FindSection("Code") is { } sec)
                Editor.GotoLine(sec.HeaderLine + 1, false);
            Dispatcher.BeginInvoke(() => Editor.TextArea.Focus(), DispatcherPriority.Input);
            ViewChanged?.Invoke(CurrentView);
            return;
        }
        string? category = null;
        if (key.StartsWith("Setup:", StringComparison.OrdinalIgnoreCase)) { category = key[6..]; key = "Setup"; }
        if (!_views.TryGetValue(key, out var view))
        {
            view = CreateView(key);
            _views[key] = view;
        }
        CurrentView = key;
        if (category != null && view is SetupOptionsView so) so.SelectCategory(category);
        view.Refresh();
        _viewHost.Content = view;
        Editor.Visibility = Visibility.Collapsed;
        _viewHost.Visibility = Visibility.Visible;
        ViewChanged?.Invoke(CurrentView);
    }

    private IScriptView CreateView(string key)
    {
        if (key.StartsWith("Setup", StringComparison.OrdinalIgnoreCase) || key.Equals("LangOptions", StringComparison.OrdinalIgnoreCase))
            return new SetupOptionsView(this, key);
        return new SectionView(this, key);
    }

    public void InvalidateViews()
    {
        foreach (var v in _views.Values) if (v is SectionView sv) sv.RebuildColumns();
        if (_views.TryGetValue(CurrentView, out var cur)) cur.Refresh();
    }

    /// <summary>Springt im Editor zu einer Zeile (0-basiert).</summary>
    public void ShowLine(int line0, bool select = true)
    {
        ShowView("Script");
        Editor.GotoLine(line0 + 1, select);
    }

    public void Close()
    {
        _watcher?.Dispose();
        _watcher = null;
        _refreshTimer.Stop();
    }
}

using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Dialogs;

/// <summary>Nicht-modaler Suchen/Ersetzen-Dialog für den aktiven Editor.</summary>
public sealed class FindReplaceDialog : Window
{
    private static FindReplaceDialog? _instance;
    private static string _lastSearch = "", _lastReplace = "";
    private static bool _case, _word, _regex;
    private static readonly List<string> History = new();

    private readonly MainWindow _main;
    private readonly ComboBox _find = new() { IsEditable = true };
    private readonly ComboBox _replace = new() { IsEditable = true };
    private readonly CheckBox _cbCase = new() { Content = L("Groß-/Kleinschreibung beachten") };
    private readonly CheckBox _cbWord = new() { Content = L("Nur ganzes Wort") };
    private readonly CheckBox _cbRegex = new() { Content = L("Regulärer Ausdruck") };
    private readonly CheckBox _cbSelection = new() { Content = L("Nur in der Auswahl") };
    private readonly TextBlock _status = new() { Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("MutedTextBrush"), Margin = new Thickness(0, 8, 0, 0) };
    private readonly StackPanel _replaceRow = new();
    private readonly Button _btnReplace, _btnReplaceAll;

    public static void Show(MainWindow main, bool replace)
    {
        _instance ??= new FindReplaceDialog(main);
        _instance.SetMode(replace);
        var ed = main.Active?.Editor;
        if (ed != null && ed.SelectionLength > 0 && !ed.SelectedText.Contains('\n')) _instance._find.Text = ed.SelectedText;
        _instance.Show();
        _instance.Activate();
        _instance._find.Focus();
    }

    public static void FindNext(MainWindow main, bool forward)
    {
        if (_lastSearch.Length == 0) { Show(main, false); return; }
        var ed = main.Active?.Editor;
        if (ed == null) return;
        main.Active!.ShowView("Script");
        if (!DoFind(ed, forward)) Ui.Info(LF("„{0}“ wurde nicht gefunden.", _lastSearch));
    }

    private FindReplaceDialog(MainWindow main)
    {
        _main = main;
        Ui.ApplyDialogStyle(this);
        Owner = main;
        Title = L("Suchen");
        Width = 520; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        _cbCase.IsChecked = _case; _cbWord.IsChecked = _word; _cbRegex.IsChecked = _regex;
        _find.ItemsSource = History; _replace.Text = _lastReplace;
        _find.Text = _lastSearch;

        var grid = new Grid { Margin = new Thickness(16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(new Label { Content = L("_Suchen nach:"), Target = _find, Padding = new Thickness(0, 0, 0, 3) });
        left.Children.Add(_find);
        _replaceRow.Children.Add(new Label { Content = L("_Ersetzen durch:"), Target = _replace, Padding = new Thickness(0, 8, 0, 3) });
        _replaceRow.Children.Add(_replace);
        left.Children.Add(_replaceRow);
        var opts = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        opts.Children.Add(_cbCase); opts.Children.Add(_cbWord); opts.Children.Add(_cbRegex); opts.Children.Add(_cbSelection);
        left.Children.Add(opts);
        left.Children.Add(_status);
        grid.Children.Add(left);

        var right = new StackPanel { Margin = new Thickness(14, 18, 0, 0) };
        Button B(string text, RoutedEventHandler h, bool isDefault = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 0, 6), MinWidth = 120, IsDefault = isDefault };
            b.Click += h;
            right.Children.Add(b);
            return b;
        }
        B(L("_Weitersuchen"), (_, _) => Run(() => DoFindReport(true)), true);
        B(L("_Rückwärts"), (_, _) => Run(() => DoFindReport(false)));
        B(L("_Alle finden"), (_, _) => Run(FindAll));
        _btnReplace = B(L("E_rsetzen"), (_, _) => Run(ReplaceOne));
        _btnReplaceAll = B(L("Alle e_rsetzen"), (_, _) => Run(ReplaceAll));
        var close = B(L("Schließen"), (_, _) => Hide());
        close.IsCancel = true;
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        Content = grid;
        Closing += (_, e) => { e.Cancel = true; Hide(); };
    }

    private void SetMode(bool replace)
    {
        Title = replace ? "Ersetzen" : "Suchen";
        _replaceRow.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
        _btnReplace.Visibility = _btnReplaceAll.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Run(Action a)
    {
        _lastSearch = _find.Text; _lastReplace = _replace.Text;
        _case = _cbCase.IsChecked == true; _word = _cbWord.IsChecked == true; _regex = _cbRegex.IsChecked == true;
        if (_lastSearch.Length == 0) return;
        History.Remove(_lastSearch); History.Insert(0, _lastSearch);
        _find.Items.Refresh();
        _find.Text = _lastSearch;
        if (_main.Active == null) return;
        _main.Active.ShowView("Script");
        try { a(); }
        catch (ArgumentException ex) { _status.Text = L("Ungültiger regulärer Ausdruck: ") + ex.Message; }
    }

    private static Regex BuildRegex()
    {
        var pattern = _regex ? _lastSearch : Regex.Escape(_lastSearch);
        if (_word) pattern = @"\b" + pattern + @"\b";
        var opt = RegexOptions.Multiline | (_case ? RegexOptions.None : RegexOptions.IgnoreCase);
        return new Regex(pattern, opt);
    }

    private static bool DoFind(Editor.ScriptEditor ed, bool forward)
    {
        var rx = BuildRegex();
        var text = ed.Text;
        if (forward)
        {
            int start = ed.SelectionStart + ed.SelectionLength;
            var m = rx.Match(text, Math.Min(start, text.Length));
            if (!m.Success) m = rx.Match(text, 0);
            if (!m.Success) return false;
            ed.SelectRange(m.Index, m.Length);
        }
        else
        {
            int start = ed.SelectionStart;
            Match? last = null, lastAny = null;
            foreach (Match m in rx.Matches(text)) { if (m.Index < start) last = m; lastAny = m; }
            var hit = last ?? lastAny;
            if (hit == null) return false;
            ed.SelectRange(hit.Index, hit.Length);
        }
        return true;
    }

    private void DoFindReport(bool forward)
    {
        var ed = _main.Active!.Editor;
        _status.Text = DoFind(ed, forward) ? LF("Gefunden in Zeile {0}.", ed.TextArea.Caret.Line) : LF("„{0}“ wurde nicht gefunden.", _lastSearch);
    }

    private void FindAll()
    {
        var ed = _main.Active!.Editor;
        var rx = BuildRegex();
        var matches = rx.Matches(ed.Text).Cast<Match>().ToList();
        _status.Text = matches.Count == 0 ? LF("„{0}“ wurde nicht gefunden.", _lastSearch) : LF("{0} Fundstelle(n) in der Compiler-Ausgabe aufgelistet.", matches.Count);
        _main.ShowSearchResults(_lastSearch, matches.Select(m =>
        {
            var line = ed.Document.GetLineByOffset(m.Index);
            return (line.LineNumber, ed.Document.GetText(line).Trim());
        }).ToList());
    }

    private void ReplaceOne()
    {
        var ed = _main.Active!.Editor;
        var rx = BuildRegex();
        if (ed.SelectionLength > 0)
        {
            var m = rx.Match(ed.SelectedText);
            if (m.Success && m.Index == 0 && m.Length == ed.SelectionLength)
            {
                var repl = _regex ? m.Result(_lastReplace) : _lastReplace;
                ed.Document.Replace(ed.SelectionStart, ed.SelectionLength, repl);
            }
        }
        DoFindReport(true);
    }

    private void ReplaceAll()
    {
        var ed = _main.Active!.Editor;
        var rx = BuildRegex();
        bool inSel = _cbSelection.IsChecked == true && ed.SelectionLength > 0;
        int start = inSel ? ed.SelectionStart : 0;
        int len = inSel ? ed.SelectionLength : ed.Document.TextLength;
        var text = ed.Document.GetText(start, len);
        var matches = rx.Matches(text).Cast<Match>().ToList();
        if (matches.Count == 0) { _status.Text = LF("„{0}“ wurde nicht gefunden.", _lastSearch); return; }
        ed.Document.BeginUpdate();
        try
        {
            foreach (var m in Enumerable.Reverse(matches))
                ed.Document.Replace(start + m.Index, m.Length, _regex ? m.Result(_lastReplace) : _lastReplace);
        }
        finally { ed.Document.EndUpdate(); }
        _status.Text = LF("{0} Stelle(n) ersetzt.", matches.Count);
    }
}

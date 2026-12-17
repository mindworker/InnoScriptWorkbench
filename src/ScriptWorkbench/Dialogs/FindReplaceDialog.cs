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
    private readonly CheckBox _cbCase = new() { Content = L("Match case") };
    private readonly CheckBox _cbWord = new() { Content = L("Whole word only") };
    private readonly CheckBox _cbRegex = new() { Content = L("Regular expression") };
    private readonly CheckBox _cbSelection = new() { Content = L("In selection only") };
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
        if (!DoFind(ed, forward)) Ui.Info(LF("“{0}” was not found.", _lastSearch));
    }

    private FindReplaceDialog(MainWindow main)
    {
        _main = main;
        Ui.ApplyDialogStyle(this);
        Owner = main;
        Title = L("Find");
        Width = 520; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        _cbCase.IsChecked = _case; _cbWord.IsChecked = _word; _cbRegex.IsChecked = _regex;
        _find.ItemsSource = History; _replace.Text = _lastReplace;
        _find.Text = _lastSearch;

        var grid = new Grid { Margin = new Thickness(16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(new Label { Content = L("_Find what:"), Target = _find, Padding = new Thickness(0, 0, 0, 3) });
        left.Children.Add(_find);
        _replaceRow.Children.Add(new Label { Content = L("Replace _with:"), Target = _replace, Padding = new Thickness(0, 8, 0, 3) });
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
        B(L("Find _Next"), (_, _) => Run(() => DoFindReport(true)), true);
        B(L("_Backward"), (_, _) => Run(() => DoFindReport(false)));
        B(L("Find _All"), (_, _) => Run(FindAll));
        _btnReplace = B(L("_Replace"), (_, _) => Run(ReplaceOne));
        _btnReplaceAll = B(L("Replace A_ll"), (_, _) => Run(ReplaceAll));
        var close = B(L("Close"), (_, _) => Hide());
        close.IsCancel = true;
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        Content = grid;
        Closing += (_, e) => { e.Cancel = true; Hide(); };
    }

    private void SetMode(bool replace)
    {
        Title = replace ? "Replace" : "Find";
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
        catch (ArgumentException ex) { _status.Text = L("Invalid regular expression: ") + ex.Message; }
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
        _status.Text = DoFind(ed, forward) ? LF("Found on line {0}.", ed.TextArea.Caret.Line) : LF("“{0}” was not found.", _lastSearch);
    }

    private void FindAll()
    {
        var ed = _main.Active!.Editor;
        var rx = BuildRegex();
        var matches = rx.Matches(ed.Text).Cast<Match>().ToList();
        _status.Text = matches.Count == 0 ? LF("“{0}” was not found.", _lastSearch) : LF("{0} match(es) listed in the compiler output.", matches.Count);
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
        if (matches.Count == 0) { _status.Text = LF("“{0}” was not found.", _lastSearch); return; }
        ed.Document.BeginUpdate();
        try
        {
            foreach (var m in Enumerable.Reverse(matches))
                ed.Document.Replace(start + m.Index, m.Length, _regex ? m.Result(_lastReplace) : _lastReplace);
        }
        finally { ed.Document.EndUpdate(); }
        _status.Text = LF("{0} occurrence(s) replaced.", matches.Count);
    }
}

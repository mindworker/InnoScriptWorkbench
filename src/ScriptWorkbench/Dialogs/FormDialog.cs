using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Dialogs;

public sealed class FormField
{
    public required string Label { get; init; }
    public required FrameworkElement Control { get; init; }
    public required Func<string> Get { get; init; }
    public Action<string>? SetValue { get; init; }
    public bool Required { get; init; }
    public string Value { get => Get(); set => SetValue?.Invoke(value); }
    public bool Checked => Control is CheckBox c ? c.IsChecked == true : Value is "1" or "true";
}

/// <summary>Einheitlicher Dialog: Kopfband, Formular aus Feldern, Knopfleiste.</summary>
public class FormDialog : Window
{
    private readonly Grid _grid = new() { Margin = new Thickness(18, 14, 18, 8) };
    private readonly List<FormField> _fields = new();
    private readonly StackPanel _extraButtons = new() { Orientation = Orientation.Horizontal };
    protected readonly Button OkButton, CancelButton;
    public Func<string?>? Validate { get; set; }
    public Func<string?>? HelpTopic { get; set; }

    public FormDialog(string title, string? description = null, double width = 520)
    {
        Ui.ApplyDialogStyle(this);
        title = L(title);
        if (description != null) description = L(description);
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var root = new DockPanel();
        var band = new Border { Style = (Style)FindResource("DialogBand") };
        var bandStack = new StackPanel();
        bandStack.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("DialogBandTitle") });
        if (!string.IsNullOrEmpty(description)) bandStack.Children.Add(new TextBlock { Text = description, Style = (Style)FindResource("DialogBandText") });
        band.Child = bandStack;
        DockPanel.SetDock(band, Dock.Top);
        root.Children.Add(band);

        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var barGrid = new DockPanel();
        OkButton = new Button { Content = L("OK"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        CancelButton = new Button { Content = L("Abbrechen"), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        OkButton.Click += (_, _) => TryAccept();
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(OkButton); right.Children.Add(CancelButton);
        DockPanel.SetDock(right, Dock.Right);
        barGrid.Children.Add(right);
        barGrid.Children.Add(_extraButtons);
        bar.Child = barGrid;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 640 });
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F1 && HelpTopic?.Invoke() is { } t) { HelpService.ShowTopic(t); e.Handled = true; }
        };
    }

    public IReadOnlyList<FormField> Fields => _fields;

    public void AddButtonLeft(string text, Action onClick)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0) };
        b.Click += (_, _) => onClick();
        _extraButtons.Children.Add(b);
    }

    private int NextRow()
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return _grid.RowDefinitions.Count - 1;
    }

    private FormField Place(string label, FrameworkElement control, Func<string> get, Action<string>? set, bool required)
    {
        label = L(label);
        int r = NextRow();
        var lbl = new Label
        {
            Content = label + (required ? " *" : ""), Padding = new Thickness(0, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center,
            Target = control,
        };
        Grid.SetRow(lbl, r);
        control.Margin = new Thickness(0, 3, 0, 3);
        Grid.SetRow(control, r); Grid.SetColumn(control, 1);
        _grid.Children.Add(lbl); _grid.Children.Add(control);
        var f = new FormField { Label = label, Control = control, Get = get, SetValue = set, Required = required };
        _fields.Add(f);
        return f;
    }

    public void AddGroup(string title)
    {
        int r = NextRow();
        var t = new TextBlock { Text = title, Style = (Style)FindResource("GroupTitle") };
        Grid.SetRow(t, r); Grid.SetColumnSpan(t, 2);
        _grid.Children.Add(t);
    }

    public void AddNote(string text)
    {
        int r = NextRow();
        var t = new TextBlock { Text = text, Style = (Style)FindResource("PageHint") };
        Grid.SetRow(t, r); Grid.SetColumnSpan(t, 2);
        _grid.Children.Add(t);
    }

    public void AddFull(FrameworkElement e)
    {
        int r = NextRow();
        Grid.SetRow(e, r); Grid.SetColumnSpan(e, 2);
        e.Margin = new Thickness(0, 4, 0, 4);
        _grid.Children.Add(e);
    }

    public FormField AddText(string label, string? value = "", bool required = false, bool multiline = false, bool password = false)
    {
        if (password)
        {
            var pb = new PasswordBox { Password = value ?? "", MinHeight = 24 };
            return Place(label, pb, () => pb.Password, v => pb.Password = v, required);
        }
        var tb = new TextBox { Text = value ?? "" };
        if (multiline) { tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.Wrap; tb.Height = 90; tb.VerticalContentAlignment = VerticalAlignment.Top; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
        return Place(label, tb, () => tb.Text, v => tb.Text = v, required);
    }

    public FormField AddReadOnly(string label, string value, bool multiline = false)
    {
        var tb = new TextBox { Text = value, IsReadOnly = true, Background = (System.Windows.Media.Brush)FindResource("PaperBrush") };
        if (multiline) { tb.TextWrapping = TextWrapping.Wrap; tb.Height = 70; tb.VerticalContentAlignment = VerticalAlignment.Top; tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
        return Place(label, tb, () => tb.Text, v => tb.Text = v, false);
    }

    public FormField AddPath(string label, string? value, bool folder = false, string filter = "Alle Dateien (*.*)|*.*",
        bool required = false, Func<string?>? baseDir = null, Func<string, string>? transform = null)
    {
        var tb = new TextBox { Text = value ?? "" };
        var btn = new Button { Content = "…", MinWidth = 30, Margin = new Thickness(4, 0, 0, 0), ToolTip = folder ? L("Ordner auswählen") : L("Datei auswählen") };
        btn.Click += (_, _) =>
        {
            var dir = baseDir?.Invoke();
            var picked = folder ? Ui.PickFolder(dir) : Ui.PickFile(filter, dir);
            if (picked != null) tb.Text = transform != null ? transform(picked) : picked;
        };
        var dp = new DockPanel();
        DockPanel.SetDock(btn, Dock.Right);
        dp.Children.Add(btn); dp.Children.Add(tb);
        return Place(label, dp, () => tb.Text, v => tb.Text = v, required);
    }

    public FormField AddCombo(string label, IEnumerable<string> items, string? value, bool editable = true, bool required = false)
    {
        var cb = new ComboBox { IsEditable = editable, ItemsSource = items.ToList(), Text = value ?? "" };
        if (!editable) cb.SelectedItem = value;
        return Place(label, cb, () => editable ? cb.Text : cb.SelectedItem as string ?? "", v => { if (editable) cb.Text = v; else cb.SelectedItem = v; }, required);
    }

    public FormField AddCheck(string label, bool value)
    {
        var c = new CheckBox { Content = L(label), IsChecked = value };
        int r = NextRow();
        Grid.SetRow(c, r); Grid.SetColumn(c, 1);
        _grid.Children.Add(c);
        var f = new FormField { Label = label, Control = c, Get = () => c.IsChecked == true ? "1" : "0", SetValue = v => c.IsChecked = v == "1" };
        _fields.Add(f);
        return f;
    }

    public FormField AddInt(string label, int value, int min = int.MinValue, int max = int.MaxValue, bool required = false)
    {
        var tb = new TextBox { Text = value.ToString(), Width = 90, HorizontalAlignment = HorizontalAlignment.Left };
        tb.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(ch => char.IsDigit(ch) || (ch == '-' && min < 0));
        var f = Place(label, tb, () => tb.Text, v => tb.Text = v, required);
        var old = Validate;
        Validate = () =>
        {
            if (old?.Invoke() is { } m) return m;
            if (tb.Text.Length == 0 && !required) return null;
            if (!int.TryParse(tb.Text, out var n) || n < min || n > max)
                return LF("„{0}“ muss eine Zahl zwischen {1} und {2} sein.", label, min, max);
            return null;
        };
        return f;
    }

    public FormField AddControl(string label, FrameworkElement control, Func<string> get, bool required = false) =>
        Place(label, control, get, null, required);

    protected virtual void TryAccept()
    {
        var missing = _fields.Where(f => f.Required && string.IsNullOrWhiteSpace(f.Value)).Select(f => LF("Bitte einen Wert für „{0}“ eingeben.", f.Label)).ToList();
        if (missing.Count > 0) { Ui.Warn(string.Join("\n", missing), Title); return; }
        if (Validate?.Invoke() is { } msg) { if (msg != "\0") Ui.Warn(msg, Title); return; }
        DialogResult = true;
    }

    /// <summary>Dialog, dessen OK-Knopf eine Aktion ausführt, ohne zu schließen (Validate liefert "\0").</summary>
    public void ShowDialogKeepOpen(string okText = "Auswerten")
    {
        OkButton.Content = okText;
        CancelButton.Content = L("Schließen");
        ShowDialog();
    }

    public new bool ShowDialog()
    {
        Loaded += (_, _) =>
        {
            var first = _fields.Select(f => f.Control).FirstOrDefault(c => c is TextBox or ComboBox or DockPanel);
            if (first is DockPanel dp) first = dp.Children.OfType<TextBox>().FirstOrDefault();
            first?.Focus();
            if (first is TextBox t) t.SelectAll();
        };
        return base.ShowDialog() == true;
    }
}

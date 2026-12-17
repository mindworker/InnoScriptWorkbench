using System.Windows;
using System.Windows.Controls;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Dialogs;

public sealed class CheckItem
{
    public CheckItem(string text, bool isChecked, string? detail = null, object? tag = null) { Text = text; IsChecked = isChecked; Detail = detail; Tag = tag; }
    public string Text { get; }
    public string? Detail { get; }
    public bool IsChecked { get; set; }
    public object? Tag { get; }
    public string Display => Detail == null ? Text : $"{Text}  —  {Detail}";
}

/// <summary>Liste mit Häkchen, „Alle“ und „Keine“.</summary>
public sealed class ChecklistDialog : FormDialog
{
    private readonly ListBox _list;
    private readonly List<CheckItem> _items;

    public ChecklistDialog(string title, string description, IEnumerable<CheckItem> items, int minChecked = 0) : base(title, description, 460)
    {
        _items = items.ToList();
        _list = new ListBox { Height = 300, BorderBrush = (System.Windows.Media.Brush)FindResource("LineBrush") };
        foreach (var it in _items)
        {
            var cb = new CheckBox { Content = it.Display, IsChecked = it.IsChecked, Tag = it, Margin = new Thickness(2) };
            cb.Checked += (_, _) => it.IsChecked = true;
            cb.Unchecked += (_, _) => it.IsChecked = false;
            _list.Items.Add(cb);
        }
        AddFull(_list);
        AddButtonLeft(L("Alle"), () => SetAll(true));
        AddButtonLeft("Keine", () => SetAll(false));
        Validate = () => _items.Count(i => i.IsChecked) < minChecked ? LF("Bitte mindestens {0} Eintrag auswählen.", minChecked) : null;
    }

    private void SetAll(bool v)
    {
        foreach (CheckBox cb in _list.Items) cb.IsChecked = v;
    }

    public IEnumerable<CheckItem> CheckedItems => _items.Where(i => i.IsChecked);
}

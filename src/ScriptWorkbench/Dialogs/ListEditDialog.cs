using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Dialogs;

public sealed class PairRow
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
}

/// <summary>Bearbeitbare Liste aus zwei Spalten (Sign-Tools, Schriften …).</summary>
public sealed class ListEditDialog : FormDialog
{
    private readonly ObservableCollection<PairRow> _rows;
    private readonly DataGrid _grid;
    public IReadOnlyList<PairRow> Rows => _rows.Where(r => r.A.Trim().Length > 0 || r.B.Trim().Length > 0).ToList();

    public ListEditDialog(string title, string description, string headerA, string headerB, List<(string, string)> rows, Func<string, string?>? browseB)
        : base(title, description, 640)
    {
        _rows = new ObservableCollection<PairRow>(rows.Select(r => new PairRow { A = r.Item1, B = r.Item2 }));
        _grid = new DataGrid
        {
            ItemsSource = _rows, Height = 260, CanUserAddRows = false, IsReadOnly = false, SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column,
        };
        _grid.Columns.Add(new DataGridTextColumn { Header = headerA, Binding = new Binding(nameof(PairRow.A)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 180 });
        _grid.Columns.Add(new DataGridTextColumn { Header = headerB, Binding = new Binding(nameof(PairRow.B)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        AddFull(_grid);
        AddButtonLeft(L("Hinzufügen"), () =>
        {
            var r = new PairRow();
            if (browseB != null && browseB("") is { } b) { r.B = b; r.A = Path.GetFileNameWithoutExtension(b); }
            _rows.Add(r);
            _grid.SelectedItem = r;
            _grid.ScrollIntoView(r);
            _grid.CurrentCell = new DataGridCellInfo(r, _grid.Columns[0]);
            _grid.BeginEdit();
        });
        AddButtonLeft(L("Entfernen"), () => { if (_grid.SelectedItem is PairRow r) _rows.Remove(r); });
        Validate = () =>
        {
            _grid.CommitEdit(DataGridEditingUnit.Row, true);
            return null;
        };
    }
}

using System.Data;

namespace CareErp.App.Forms;

/// <summary>EntityDef 1 つ分の一覧画面(検索・新規・編集・削除・CSV)。</summary>
public sealed class EntityListView : UserControl
{
    private static readonly string[] MaskedColumns = ["被保険者番号"];

    private readonly EntityDef _def;
    private readonly DataGridView _grid = Ui.Grid();
    private readonly TextBox _search = new() { Width = 220, PlaceholderText = "絞り込み(全項目から検索)" };
    private readonly Label _count = new() { AutoSize = true, Padding = new Padding(8, 9, 0, 0), ForeColor = Color.DimGray };
    private DataTable? _table;

    public EntityDef Def => _def;
    public DataGridView GridView => _grid;

    public EntityListView(EntityDef def)
    {
        _def = def;
        Dock = DockStyle.Fill;
        BackColor = Color.White;

        var canEdit = AppServices.Can(def.EditRole);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(2, 2, 2, 0) };
        if (def.AllowInsert) bar.Controls.Add(Ui.Button("新規", (_, _) => Add()).Also(b => b.Enabled = canEdit));
        if (def.Fields.Count > 0) bar.Controls.Add(Ui.Button(def.AllowUpdate && canEdit ? "編集" : "参照", (_, _) => Edit()));
        if (def.AllowDelete) bar.Controls.Add(Ui.Button("削除", (_, _) => Delete()).Also(b => b.Enabled = canEdit));
        bar.Controls.Add(Ui.Button("再読込", (_, _) => Reload()));
        bar.Controls.Add(Ui.Button("CSV出力", (_, _) => Ui.ExportAndOpenFolder(this, CurrentView(), def.Title)));
        bar.Controls.Add(_search);
        bar.Controls.Add(_count);
        if (def == Entities.Staff && AppServices.Can(Roles.Admin))
            bar.Controls.Add(Ui.Button("パスワード設定", (_, _) => SetPassword(), 120));
        _search.TextChanged += (_, _) => ApplyFilter();

        if (!canEdit && (def.AllowInsert || def.AllowUpdate))
            _count.Text = $"(閲覧のみ:編集は{def.EditRole}以上)";

        // 先頭列はキーなので隠す(バインドはハンドル作成後に行われるためイベントで処理)
        _grid.DataBindingComplete += (_, _) => { if (_grid.Columns.Count > 0) _grid.Columns[0].Visible = false; };
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Edit(); };
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { Edit(); e.Handled = true; } };

        Controls.Add(_grid);
        Controls.Add(bar);
        Controls.Add(Ui.Description(def.Description));
        Controls.Add(Ui.Title(def.Title));
        Reload();
    }

    public void Reload()
    {
        try
        {
            _table = AppServices.Repo.List(_def);
            if (!AppServices.Can(Roles.Manager))
                foreach (var col in MaskedColumns.Where(_table.Columns.Contains))
                {
                    _table.Columns[col]!.ReadOnly = false;
                    foreach (DataRow r in _table.Rows)
                        if (r[col] is string s) r[col] = Ui.Mask(s);
                }
            _grid.DataSource = _table;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Ui.Error(this, "一覧を読み込めませんでした。\n" + ex.Message);
        }
    }

    private void ApplyFilter()
    {
        if (_table == null) return;
        var q = _search.Text.Trim().Replace("'", "''").Replace("[", "[[]").Replace("*", "[*]").Replace("%", "[%]");
        if (q.Length == 0)
            _table.DefaultView.RowFilter = "";
        else
        {
            var cols = _table.Columns.Cast<DataColumn>().Skip(1)
                .Select(c => $"CONVERT([{c.ColumnName}], 'System.String') LIKE '%{q}%'");
            _table.DefaultView.RowFilter = string.Join(" OR ", cols);
        }
        if (!_count.Text.StartsWith('(')) _count.Text = $"{_table.DefaultView.Count:#,0} 件";
        else _count.Text = $"{_table.DefaultView.Count:#,0} 件 " + _count.Text[_count.Text.IndexOf('(')..];
    }

    private DataTable CurrentView() => _table?.DefaultView.ToTable() ?? new DataTable();

    private object? SelectedKey()
        => _grid.CurrentRow?.DataBoundItem is DataRowView v ? v.Row[0] : null;

    public void Add()
    {
        using var dlg = new EditDialog(_def, AppServices.Repo.NewValues(_def), isNew: true, key: null, readOnly: false);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Reload();
    }

    public void Edit()
    {
        if (_def.Fields.Count == 0) return;
        var key = SelectedKey();
        if (key == null) return;
        try
        {
            var values = AppServices.Repo.Load(_def, key);
            var readOnly = !_def.AllowUpdate || !AppServices.Can(_def.EditRole);
            using var dlg = new EditDialog(_def, values, isNew: false, key: key, readOnly: readOnly);
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        }
        catch (Exception ex)
        {
            Ui.Error(this, ex.Message);
        }
    }

    public EditDialog OpenEditorForShot(bool isNew)
    {
        var key = SelectedKey();
        return isNew || key == null
            ? new EditDialog(_def, AppServices.Repo.NewValues(_def), true, null, false)
            : new EditDialog(_def, AppServices.Repo.Load(_def, key), false, key, false);
    }

    private void Delete()
    {
        var key = SelectedKey();
        if (key == null) return;
        if (!Ui.Confirm(this, "選択したデータを削除します。よろしいですか?\n(記録類は保存義務があるため、通常は削除せず状態・終了日で管理してください)")) return;
        try
        {
            AppServices.Repo.Delete(_def, key);
            Reload();
        }
        catch (Exception ex)
        {
            Ui.Error(this, ex.Message);
        }
    }

    private void SetPassword()
    {
        if (SelectedKey() is not int staffId) return;
        using var dlg = new PasswordDialog(requireCurrent: false);
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        var err = AppServices.Auth.SetPassword(staffId, dlg.NewPassword);
        if (err != null) Ui.Error(this, err); else Ui.Info(this, "パスワードを設定しました。");
    }
}

internal static class ControlExt
{
    public static T Also<T>(this T c, Action<T> a)
    {
        a(c);
        return c;
    }
}

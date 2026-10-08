using System.Data;
using System.Globalization;

namespace CareErp.App.Forms;

/// <summary>EntityDef の項目定義から入力欄を組み立てる汎用の登録・編集ダイアログ。</summary>
public sealed class EditDialog : Form
{
    private readonly EntityDef _def;
    private readonly bool _isNew;
    private readonly object? _key;
    private readonly Dictionary<string, Control> _inputs = [];
    private readonly Dictionary<string, object?> _values;
    private readonly Label _message = new() { Dock = DockStyle.Fill, ForeColor = Color.Firebrick, AutoSize = false };

    public object? SavedKey { get; private set; }

    public EditDialog(EntityDef def, Dictionary<string, object?> values, bool isNew, object? key, bool readOnly)
    {
        _def = def;
        _values = values;
        _isNew = isNew;
        _key = key;

        Text = $"{def.Title} — {(isNew ? "新規登録" : readOnly ? "参照" : "編集")}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        Icon = Ui.AppIcon;
        Width = 900;
        Height = Math.Min(160 + def.Fields.Sum(f => f.Kind == FieldKind.Memo ? 70 : 34), 820);
        BackColor = Color.White;

        var table = new TableLayoutPanel
        {
            ColumnCount = 3, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(12, 10, 12, 10),
            GrowStyle = TableLayoutPanelGrowStyle.AddRows,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 400));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        foreach (var f in def.Fields)
        {
            var label = new Label
            {
                Text = f.Kind == FieldKind.Bool ? "" : f.Label + (f.Required ? " *" : ""),
                AutoSize = false, Width = 225, Height = 28, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = f.Required ? Color.Black : Color.FromArgb(60, 60, 60),
            };
            var input = CreateInput(f);
            input.Enabled = !readOnly && !f.ReadOnly && !(f.KeyOnInsertOnly && !isNew);
            _inputs[f.Column] = input;
            var hint = new Label { Text = f.Hint ?? "", AutoSize = true, ForeColor = Color.Gray, Font = Ui.SmallFont, Padding = new Padding(0, 6, 0, 0), MaximumSize = new Size(220, 0) };
            table.Controls.Add(label);
            table.Controls.Add(input);
            if (f.Kind == FieldKind.Bool)
            {
                input.MaximumSize = new Size(600, 0);
                table.SetColumnSpan(input, 2);
            }
            else
                table.Controls.Add(hint);
        }

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(table);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 64, ColumnCount = 2, Padding = new Padding(10, 4, 10, 8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var cancel = Ui.Button(readOnly ? "閉じる" : "キャンセル", (_, _) => Close());
        cancel.DialogResult = DialogResult.Cancel;
        buttons.Controls.Add(cancel);
        if (!readOnly)
        {
            var ok = Ui.Button("保存", (_, _) => Save());
            buttons.Controls.Add(ok);
            AcceptButton = ok;
        }
        CancelButton = cancel;
        bottom.Controls.Add(_message, 0, 0);
        bottom.Controls.Add(buttons, 1, 0);

        var head = Ui.Description(def.Description);
        head.BackColor = Ui.AccentLight;
        Controls.Add(scroll);
        Controls.Add(bottom);
        Controls.Add(head);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // 候補リストのバインドが終わってから値を入れる
        foreach (var f in _def.Fields)
            SetValue(f, _inputs[f.Column], _values.TryGetValue(f.Column, out var v) ? v : null);
    }

    private static Control CreateInput(FieldDef f)
    {
        switch (f.Kind)
        {
            case FieldKind.Memo:
                return new TextBox { Multiline = true, Width = 390, Height = 62, ScrollBars = ScrollBars.Vertical, MaxLength = f.MaxLength > 0 ? f.MaxLength : 32767 };
            case FieldKind.Bool:
                return new CheckBox { Text = f.Label, AutoSize = true, MaximumSize = new Size(620, 0), Padding = new Padding(0, 4, 0, 0) };
            case FieldKind.Date:
                return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy/MM/dd (ddd)", Width = 180, ShowCheckBox = !f.Required };
            case FieldKind.DateTime:
                return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy/MM/dd HH:mm", Width = 180, ShowCheckBox = !f.Required };
            case FieldKind.Time:
                return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 100, ShowCheckBox = true };
            case FieldKind.Choice:
            {
                var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
                if (!f.Required) cb.Items.Add("");
                cb.Items.AddRange(f.Choices!.Cast<object>().ToArray());
                return cb;
            }
            case FieldKind.Lookup:
            {
                var dt = AppServices.Db.Table(f.LookupSql!);
                dt.Columns[0].ColumnName = "Value";
                dt.Columns[1].ColumnName = "Text";
                if (!f.Required)
                {
                    var row = dt.NewRow();
                    row["Text"] = "(なし)";
                    dt.Rows.InsertAt(row, 0);
                }
                var cb = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList, Width = 390, DisplayMember = "Text", ValueMember = "Value",
                    DropDownWidth = 520, MaxDropDownItems = 20,
                };
                cb.DataSource = dt;
                return cb;
            }
            default:
                return new TextBox
                {
                    Width = f.Kind is FieldKind.Int or FieldKind.Decimal ? 140 : 390,
                    MaxLength = f.MaxLength > 0 ? f.MaxLength : 32767,
                    TextAlign = f.Kind is FieldKind.Int or FieldKind.Decimal ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                };
        }
    }

    private static void SetValue(FieldDef f, Control c, object? v)
    {
        switch (c)
        {
            case CheckBox cb:
                cb.Checked = v is true;
                break;
            case DateTimePicker dp:
                if (v is DateTime d) { dp.Value = d; dp.Checked = true; }
                else if (v is TimeSpan t) { dp.Value = DateTime.Today.Add(t); dp.Checked = true; }
                else { dp.Value = f.Kind == FieldKind.Time ? DateTime.Today.AddHours(9) : DateTime.Today; if (dp.ShowCheckBox) dp.Checked = false; }
                break;
            case ComboBox cb when f.Kind == FieldKind.Lookup:
                if (v != null) cb.SelectedValue = v; else cb.SelectedIndex = cb.Items.Count > 0 && !f.Required ? 0 : -1;
                break;
            case ComboBox cb:
                cb.SelectedItem = v as string ?? (f.Required ? null : "");
                break;
            case TextBox tb:
                tb.Text = v switch
                {
                    null => "",
                    decimal m => m.ToString("0.###", CultureInfo.InvariantCulture),
                    _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
                };
                break;
        }
    }

    private Dictionary<string, object?> Collect(List<string> parseErrors)
    {
        var result = new Dictionary<string, object?>(_values);
        foreach (var f in _def.Fields)
        {
            var c = _inputs[f.Column];
            object? v = null;
            switch (c)
            {
                case CheckBox cb: v = cb.Checked; break;
                case DateTimePicker dp:
                    if (!dp.ShowCheckBox || dp.Checked)
                        v = f.Kind switch
                        {
                            FieldKind.Date => dp.Value.Date,
                            FieldKind.Time => new TimeSpan(dp.Value.Hour, dp.Value.Minute, 0),
                            _ => new DateTime(dp.Value.Year, dp.Value.Month, dp.Value.Day, dp.Value.Hour, dp.Value.Minute, 0),
                        };
                    break;
                case ComboBox cb when f.Kind == FieldKind.Lookup:
                    v = cb.SelectedValue is DBNull ? null : cb.SelectedValue;
                    break;
                case ComboBox cb:
                    v = cb.SelectedItem as string is { Length: > 0 } s ? s : null;
                    break;
                case TextBox tb:
                    var text = tb.Text.Trim();
                    if (text.Length == 0) break;
                    if (f.Kind == FieldKind.Int)
                    {
                        if (int.TryParse(text.Replace(",", ""), out var i)) v = i; else parseErrors.Add($"「{f.Label}」は整数で入力してください。");
                    }
                    else if (f.Kind == FieldKind.Decimal)
                    {
                        if (decimal.TryParse(text.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) v = d;
                        else parseErrors.Add($"「{f.Label}」は数値で入力してください。");
                    }
                    else v = text;
                    break;
            }
            result[f.Column] = v;
        }
        return result;
    }

    private void Save()
    {
        var parseErrors = new List<string>();
        var values = Collect(parseErrors);
        if (parseErrors.Count > 0)
        {
            ShowErrors(parseErrors);
            return;
        }
        try
        {
            if (!_isNew) values["__key"] = _key;
            _def.BeforeSave?.Invoke(values, AppServices.Db);
            var check = AppServices.Repo.Validate(_def, values);
            if (!check.Ok)
            {
                ShowErrors(check.Errors);
                return;
            }
            if (check.Warnings.Count > 0 && !Program.ShotMode &&
                !Ui.Confirm(this, "確認してください:\n\n・" + string.Join("\n・", check.Warnings) + "\n\nこのまま保存しますか?"))
                return;
            SavedKey = AppServices.Repo.Save(_def, values, _isNew, _key);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ValidationException ex)
        {
            ShowErrors(ex.Errors);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 2627 or 2601)
        {
            ShowErrors(["同じコード・番号のデータが既に登録されています。"]);
        }
        catch (Exception ex)
        {
            Ui.Error(this, "保存できませんでした。\n" + ex.Message);
        }
    }

    public void ShowErrors(IReadOnlyList<string> errors)
    {
        _message.Text = string.Join("  ", errors);
        if (!Program.ShotMode) Ui.Error(this, string.Join("\n", errors));
    }

    /// <summary>撮影用:入力値を差し替えて保存を試みる。</summary>
    internal void TrySaveForShot(Action<Dictionary<string, Control>> fill)
    {
        fill(_inputs);
        Save();
    }
}

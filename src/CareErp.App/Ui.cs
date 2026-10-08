using System.Data;
using System.Text;

namespace CareErp.App;

/// <summary>画面共通の見た目と小物。</summary>
public static class Ui
{
    public static readonly Color Accent = Color.FromArgb(46, 125, 106);
    public static readonly Color AccentLight = Color.FromArgb(228, 242, 237);
    public static readonly Color Overdue = Color.FromArgb(253, 226, 226);
    public static readonly Color Action = Color.FromArgb(255, 243, 214);
    public static readonly Color Notice = Color.FromArgb(235, 243, 252);
    public static readonly Font TitleFont = new("Meiryo UI", 14f, FontStyle.Bold);
    public static readonly Font SmallFont = new("Meiryo UI", 8.5f);

    /// <summary>EXE に埋め込んだアプリアイコン(タイトルバー用)。</summary>
    public static readonly Icon AppIcon = LoadIcon();

    private static Icon LoadIcon()
    {
        using var s = typeof(Ui).Assembly.GetManifestResourceStream("CareErp.App.app.ico");
        return s == null ? SystemIcons.Application : new Icon(s);
    }

    public static DataGridView Grid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells,
            RowHeadersVisible = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            EnableHeadersVisualStyles = false,
        };
        g.ColumnHeadersDefaultCellStyle.BackColor = Accent;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        g.ColumnHeadersDefaultCellStyle.Font = new Font("Meiryo UI", 9f, FontStyle.Bold);
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 250, 249);
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(180, 214, 203);
        g.DefaultCellStyle.SelectionForeColor = Color.Black;
        g.DataBindingComplete += (_, _) => FormatColumns(g);
        return g;
    }

    /// <summary>日付列は yyyy/MM/dd、時刻つきは yyyy/MM/dd HH:mm、金額っぽい数値は桁区切り。</summary>
    public static void FormatColumns(DataGridView g)
    {
        foreach (DataGridViewColumn c in g.Columns)
        {
            if (c.ValueType == typeof(DateTime))
                c.DefaultCellStyle.Format = c.HeaderText.Contains("日時") || c.HeaderText is "開始" or "解除予定" or "解除" ? "yyyy/MM/dd HH:mm" : "yyyy/MM/dd";
            else if (c.ValueType == typeof(int) || c.ValueType == typeof(long) || c.ValueType == typeof(decimal))
            {
                c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                if (c.ValueType != typeof(decimal) && c.HeaderText != "ID") c.DefaultCellStyle.Format = "#,0";
            }
            if (c.Width > 420) { c.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; c.Width = 420; }
        }
    }

    public static Label Title(string text) => new()
    {
        Text = text, Font = TitleFont, ForeColor = Accent, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(4, 6, 0, 2),
    };

    /// <summary>説明文。幅に合わせて折り返し、高さを自動調整する。</summary>
    public static Label Description(string text)
    {
        var l = new Label { Text = text, AutoSize = false, Dock = DockStyle.Top, Height = 40, ForeColor = Color.DimGray, Padding = new Padding(6, 4, 6, 4) };
        l.SizeChanged += (_, _) =>
        {
            if (l.Width < 50) return;
            var size = TextRenderer.MeasureText(text, l.Font, new Size(l.Width - l.Padding.Horizontal, 0), TextFormatFlags.WordBreak);
            var h = size.Height + l.Padding.Vertical + 2;
            if (l.Height != h) l.Height = h;
        };
        return l;
    }

    public static Button Button(string text, EventHandler onClick, int width = 96)
    {
        var b = new Button { Text = text, Width = width, Height = 30, Margin = new Padding(3), FlatStyle = FlatStyle.System };
        b.Click += onClick;
        return b;
    }

    public static void Error(IWin32Window? owner, string message)
        => MessageBox.Show(owner, message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void Info(IWin32Window? owner, string message)
        => MessageBox.Show(owner, message, "お知らせ", MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static bool Confirm(IWin32Window? owner, string message)
        => MessageBox.Show(owner, message, "確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    /// <summary>CSV(UTF-8 BOM 付き、Excel でそのまま開ける)で保存し、パスを返す。</summary>
    public static string ExportCsv(DataTable dt, string baseName)
    {
        var dir = AppServices.Settings.ResolveExportFolder();
        var path = Path.Combine(dir, $"{baseName}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", dt.Columns.Cast<DataColumn>().Select(c => Esc(c.ColumnName))));
        foreach (DataRow r in dt.Rows)
            sb.AppendLine(string.Join(",", dt.Columns.Cast<DataColumn>().Select(c => Esc(r[c] switch
            {
                DBNull => "",
                DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy/MM/dd") : d.ToString("yyyy/MM/dd HH:mm"),
                var v => Convert.ToString(v) ?? "",
            }))));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        AppServices.Audit.Write("出力", baseName, null, $"{dt.Rows.Count}行 {path}");
        return path;

        static string Esc(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public static void ExportAndOpenFolder(IWin32Window owner, DataTable dt, string baseName)
    {
        try
        {
            var path = ExportCsv(dt, baseName);
            if (!Program.ShotMode && Confirm(owner, $"出力しました。\n{path}\n\nフォルダを開きますか?"))
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Exception ex)
        {
            Error(owner, "CSV出力に失敗しました。\n" + ex.Message);
        }
    }

    /// <summary>被保険者番号などの個人識別符号を下4桁以外伏せる。</summary>
    public static string Mask(string s) => s.Length <= 4 ? s : new string('*', s.Length - 4) + s[^4..];
}

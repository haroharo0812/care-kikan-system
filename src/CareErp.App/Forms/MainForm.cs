namespace CareErp.App.Forms;

/// <summary>左にメニュー、右に業務画面を出すメイン画面。</summary>
public sealed class MainForm : Form
{
    private readonly TreeView _menu = new()
    {
        Dock = DockStyle.Left, Width = 250, Font = new Font("Meiryo UI", 10f), HideSelection = false, ItemHeight = 26,
        BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(242, 247, 245), FullRowSelect = true, ShowLines = false,
    };
    private readonly Panel _content = new() { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 6), BackColor = Color.White };
    private readonly Dictionary<string, Control> _cache = [];
    private readonly StatusStrip _status = new();

    /// <summary>メニュー:キー → (グループ, 表示名, 画面生成)</summary>
    private readonly List<(string Key, string Group, string Text, Func<Control> Create)> _screens = [];

    public Control? Current { get; private set; }

    public MainForm()
    {
        var u = AppServices.Session.User!;
        Text = $"高齢者ケア事業 基幹システム — {u.Name}({u.Role})";
        Icon = Ui.AppIcon;
        Width = 1440;
        Height = 900;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 700);

        _screens.Add(("dashboard", "", "ダッシュボード", () => new DashboardView()));
        foreach (var d in Entities.All.Where(d => d.Group is "利用者" or "計画・記録"))
            _screens.Add((d.Key, "利用者・サービス", d.Title, () => new EntityListView(d)));
        _screens.Add(("billing", "請求", "月次請求・会計連携", () => new BillingView()));
        foreach (var d in Entities.All.Where(d => d.Group == "リスク管理"))
            _screens.Add((d.Key, "リスク管理・権利擁護", d.Title, () => new EntityListView(d)));
        foreach (var d in Entities.All.Where(d => d.Group == "運営基準"))
            _screens.Add((d.Key, "運営基準(委員会・研修)", d.Title, () => new EntityListView(d)));
        foreach (var d in Entities.All.Where(d => d.Group is "職員"))
            _screens.Add((d.Key, "職員・人員基準", d.Title, () => new EntityListView(d)));
        _screens.Add(("staffing", "職員・人員基準", "人員基準チェック", () => new StaffingView()));
        _screens.Add(("staff", "職員・人員基準", Entities.Staff.Title, () => new EntityListView(Entities.Staff)));
        _screens.Add(("office", "マスタ・管理", Entities.Office.Title, () => new EntityListView(Entities.Office)));
        foreach (var d in Entities.All.Where(d => d.Group == "制度マスタ"))
            _screens.Add((d.Key, "制度マスタ", d.Title, () => new EntityListView(d)));
        _screens.Add(("retention", "マスタ・管理", "記録の保存期限", () => new RetentionView()));
        if (AppServices.Can(Roles.Admin))
            _screens.Add(("audit", "マスタ・管理", Entities.AuditLog.Title, () => new EntityListView(Entities.AuditLog)));
        _screens.Add(("law", "マスタ・管理", "法令・基準の根拠一覧", () => new LawView()));

        foreach (var g in _screens.GroupBy(s => s.Group))
        {
            if (g.Key == "")
            {
                foreach (var s in g) _menu.Nodes.Add(new TreeNode(s.Text) { Tag = s.Key, NodeFont = new Font("Meiryo UI", 10f, FontStyle.Bold) });
                continue;
            }
            var parent = new TreeNode(g.Key) { NodeFont = new Font("Meiryo UI", 9f, FontStyle.Bold), ForeColor = Ui.Accent };
            foreach (var s in g) parent.Nodes.Add(new TreeNode(s.Text) { Tag = s.Key });
            _menu.Nodes.Add(parent);
        }
        _menu.ExpandAll();
        _menu.AfterSelect += (_, e) => { if (e.Node?.Tag is string key) Show(key); };

        var top = new MenuStrip();
        var file = new ToolStripMenuItem("ファイル(&F)");
        file.DropDownItems.Add("パスワード変更", null, (_, _) => ChangePassword());
        file.DropDownItems.Add("ログアウト", null, (_, _) => { DialogResult = DialogResult.Retry; Close(); });
        file.DropDownItems.Add("終了", null, (_, _) => Close());
        top.Items.Add(file);
        var help = new ToolStripMenuItem("ヘルプ(&H)");
        help.DropDownItems.Add("法令・基準の根拠一覧", null, (_, _) => Show("law"));
        help.DropDownItems.Add("CSV出力フォルダを開く", null, (_, _) => System.Diagnostics.Process.Start("explorer.exe", AppServices.Settings.ResolveExportFolder()));
        top.Items.Add(help);

        var db = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(AppServices.Settings.ConnectionString);
        _status.Items.Add(new ToolStripStatusLabel($"ログイン: {u.LoginId}({u.Role})"));
        _status.Items.Add(new ToolStripStatusLabel($"DB: {db.DataSource} / {db.InitialCatalog}") { Spring = true, TextAlign = ContentAlignment.MiddleLeft });
        _status.Items.Add(new ToolStripStatusLabel(DateTime.Today.ToString("yyyy年M月d日(ddd)")));

        Controls.Add(_content);
        Controls.Add(new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Color.Gainsboro });
        Controls.Add(_menu);
        Controls.Add(_status);
        Controls.Add(top);
        MainMenuStrip = top;

        Shown += (_, _) => SelectNode("dashboard");
    }

    public IEnumerable<string> ScreenKeys => _screens.Select(s => s.Key);

    public string ScreenTitle(string key) => _screens.First(s => s.Key == key).Text;

    public void SelectNode(string key)
    {
        foreach (TreeNode n in _menu.Nodes)
        {
            if (n.Tag as string == key) { _menu.SelectedNode = n; return; }
            foreach (TreeNode c in n.Nodes)
                if (c.Tag as string == key) { _menu.SelectedNode = c; return; }
        }
        Show(key);
    }

    public Control Show(string key)
    {
        if (!_cache.TryGetValue(key, out var view))
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                view = _screens.First(s => s.Key == key).Create();
                _cache[key] = view;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }
        else if (view is EntityListView l) l.Reload();
        else if (view is DashboardView d) d.Reload();
        _content.Controls.Clear();
        _content.Controls.Add(view);
        Current = view;
        return view;
    }

    private void ChangePassword()
    {
        using var dlg = new PasswordDialog(requireCurrent: true);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var err = AppServices.Auth.ChangePassword(AppServices.Session.User!.StaffId, dlg.CurrentPassword, dlg.NewPassword);
        if (err != null) Ui.Error(this, err); else Ui.Info(this, "パスワードを変更しました。");
    }
}

using System.Data;
using System.Diagnostics;

namespace CareErp.App.Forms;

/// <summary>ダッシュボード:法令・運営基準上の期限や義務の点検結果。</summary>
public sealed class DashboardView : UserControl
{
    private readonly DataGridView _grid = Ui.Grid();
    private readonly FlowLayoutPanel _tiles = new() { Dock = DockStyle.Top, Height = 92, Padding = new Padding(4) };
    private readonly ComboBox _area = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private DataTable _table = new();

    public DashboardView()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        bar.Controls.Add(Ui.Button("再点検", (_, _) => Reload()));
        bar.Controls.Add(new Label { Text = "分野:", AutoSize = true, Padding = new Padding(8, 9, 0, 0) });
        bar.Controls.Add(_area);
        bar.Controls.Add(Ui.Button("CSV出力", (_, _) => Ui.ExportAndOpenFolder(this, _table.DefaultView.ToTable(), "法令点検結果")));
        _area.SelectedIndexChanged += (_, _) =>
            _table.DefaultView.RowFilter = _area.SelectedIndex <= 0 ? "" : $"分野 = '{_area.SelectedItem!.ToString()!.Replace("'", "''")}'";
        _grid.RowPrePaint += (_, e) =>
        {
            var lvl = _grid.Rows[e.RowIndex].Cells["区分"].Value as string;
            _grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = lvl switch
            {
                "期限超過" => Ui.Overdue,
                "要対応" => Ui.Action,
                _ => Ui.Notice,
            };
        };
        Controls.Add(_grid);
        Controls.Add(bar);
        Controls.Add(_tiles);
        Controls.Add(Ui.Description($"要介護認定・計画・モニタリング・事故報告・身体的拘束・委員会/研修/訓練・指針・指定更新・資格・LIFE・人員基準を毎回点検します。判定の日数・間隔は「制度マスタ」で自治体の条例に合わせて変更できます。"));
        Controls.Add(Ui.Title("ダッシュボード(法令・運営基準の点検)"));
        Reload();
    }

    public void Reload()
    {
        try
        {
            var alerts = AppServices.Compliance.Check(DateTime.Today);
            _table = ComplianceService.ToTable(alerts);
            _grid.DataSource = _table;
            foreach (DataGridViewColumn c in _grid.Columns) c.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            if (_grid.Columns.Contains("内容")) _grid.Columns["内容"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            _area.Items.Clear();
            _area.Items.Add("(すべて)");
            foreach (var a in alerts.Select(a => a.Area).Distinct().OrderBy(x => x)) _area.Items.Add(a);
            _area.SelectedIndex = 0;

            _tiles.Controls.Clear();
            _tiles.Controls.Add(Tile("期限超過", alerts.Count(a => a.Level == AlertLevel.期限超過), Ui.Overdue, Color.Firebrick));
            _tiles.Controls.Add(Tile("要対応", alerts.Count(a => a.Level == AlertLevel.要対応), Ui.Action, Color.DarkGoldenrod));
            _tiles.Controls.Add(Tile("注意", alerts.Count(a => a.Level == AlertLevel.注意), Ui.Notice, Color.SteelBlue));
            var clients = AppServices.Db.ScalarAs<int>("SELECT COUNT(*) FROM dbo.T_Client WHERE Status <> N'終了'");
            _tiles.Controls.Add(Tile("利用者(利用中)", clients, Ui.AccentLight, Ui.Accent));
            var month = DateTime.Today.AddMonths(-1).ToString("yyyyMM");
            _tiles.Controls.Add(Tile($"{month[4..].TrimStart('0')}月分 請求締切", BillingService.ClaimDeadline(month).ToString("M/d"), Ui.AccentLight, Ui.Accent));
        }
        catch (Exception ex)
        {
            Ui.Error(this, "点検に失敗しました。\n" + ex.Message);
        }
    }

    private static Control Tile(string caption, object value, Color back, Color fore)
    {
        var p = new Panel { Width = 170, Height = 78, BackColor = back, Margin = new Padding(6) };
        p.Controls.Add(new Label { Text = Convert.ToString(value), Font = new Font("Meiryo UI", 20f, FontStyle.Bold), ForeColor = fore, AutoSize = true, Location = new Point(10, 22) });
        p.Controls.Add(new Label { Text = caption, ForeColor = Color.DimGray, AutoSize = true, Location = new Point(10, 4) });
        return p;
    }
}

/// <summary>月次請求:実績から介護給付費・利用者負担を計算し、会計連携用 CSV を出す。</summary>
public sealed class BillingView : UserControl
{
    private readonly DateTimePicker _month = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy年MM月", ShowUpDown = true, Width = 120 };
    private readonly DataGridView _grid = Ui.Grid();
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 30, Padding = new Padding(8, 6, 0, 0), BackColor = Ui.AccentLight };

    private string Month => _month.Value.ToString("yyyyMM");

    public BillingView()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _month.Value = DateTime.Today.AddMonths(-1);
        _month.ValueChanged += (_, _) => Reload();
        var canBill = AppServices.Can(Roles.Clerk);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        bar.Controls.Add(new Label { Text = "サービス提供月:", AutoSize = true, Padding = new Padding(4, 9, 0, 0) });
        bar.Controls.Add(_month);
        bar.Controls.Add(Ui.Button("請求計算", (_, _) => Calculate()).Also(b => b.Enabled = canBill));
        bar.Controls.Add(Ui.Button("確定", (_, _) => Status("計算済", "確定")).Also(b => b.Enabled = AppServices.Can(Roles.Manager)));
        bar.Controls.Add(Ui.Button("確定取消", (_, _) => Status("確定", "計算済")).Also(b => b.Enabled = AppServices.Can(Roles.Manager)));
        bar.Controls.Add(Ui.Button("請求済にする", (_, _) => Status("確定", "請求済"), 110).Also(b => b.Enabled = AppServices.Can(Roles.Manager)));
        bar.Controls.Add(Ui.Button("明細CSV", (_, _) => Ui.ExportAndOpenFolder(this, AppServices.Billing.List(Month), $"請求明細_{Month}")));
        bar.Controls.Add(Ui.Button("会計連携CSV", (_, _) => Ui.ExportAndOpenFolder(this, AppServices.Billing.AccountingSummary(Month), $"会計連携_売上_{Month}"), 110));
        _grid.DataBindingComplete += (_, _) => { if (_grid.Columns.Count > 0) _grid.Columns[0].Visible = false; };
        Controls.Add(_grid);
        Controls.Add(_summary);
        Controls.Add(bar);
        Controls.Add(Ui.Description("区分支給限度基準額を超えた単位は月末側の実績から割り当てて10割負担に、介護職員等処遇改善加算は限度額管理の対象外として計算します。費用=単位×地域区分単価(1円未満切捨て)、保険請求=費用×給付率(切捨て)。国保連への伝送は国保連伝送ソフト等で行う前提です。"));
        Controls.Add(Ui.Title("月次請求(介護給付費・利用者負担)"));
        Reload();
    }

    public void Calculate()
    {
        try
        {
            var (clients, rows, skipped) = AppServices.Billing.Calculate(Month);
            Reload();
            if (!Program.ShotMode)
                Ui.Info(this, $"計算しました。利用者 {clients} 名 / 明細 {rows} 行" + (skipped > 0 ? $"\n(確定済みの {skipped} 行は再計算していません)" : ""));
        }
        catch (Exception ex)
        {
            Ui.Error(this, "計算できませんでした。\n" + ex.Message);
        }
    }

    private void Status(string from, string to)
    {
        var n = AppServices.Billing.SetStatus(Month, from, to);
        Reload();
        Ui.Info(this, $"{n} 行を「{to}」にしました。");
    }

    public void Reload()
    {
        var dt = AppServices.Billing.List(Month);
        _grid.DataSource = dt;
        int Sum(string c) => dt.Rows.Cast<DataRow>().Sum(r => Convert.ToInt32(r[c]));
        _summary.Text = dt.Rows.Count == 0
            ? $"未計算です。「請求計算」を押してください。国保連への請求締切:{BillingService.ClaimDeadline(Month):yyyy/MM/dd}"
            : $"明細 {dt.Rows.Count} 行   費用総額 {Sum("費用総額"):#,0}円   国保連請求 {Sum("保険請求額"):#,0}円   利用者請求 {Sum("利用者請求額"):#,0}円" +
              $"(うち限度超過 {Sum("限度超過負担"):#,0}円)   請求締切 {BillingService.ClaimDeadline(Month):yyyy/MM/dd}";
    }
}

/// <summary>人員基準:勤務実績から常勤換算し、基準と照合する。</summary>
public sealed class StaffingView : UserControl
{
    private readonly DateTimePicker _month = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy年MM月", ShowUpDown = true, Width = 120 };
    private readonly DataGridView _grid = Ui.Grid();

    private string Month => _month.Value.ToString("yyyyMM");

    public StaffingView()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _month.Value = DateTime.Today.AddMonths(-1);
        _month.ValueChanged += (_, _) => Reload();
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        bar.Controls.Add(new Label { Text = "対象月:", AutoSize = true, Padding = new Padding(4, 9, 0, 0) });
        bar.Controls.Add(_month);
        bar.Controls.Add(Ui.Button("判定", (_, _) => Reload()));
        bar.Controls.Add(Ui.Button("給与連携CSV", (_, _) => Ui.ExportAndOpenFolder(this, AppServices.Staffing.PayrollExport(Month), $"給与連携_勤務時間_{Month}"), 110));
        _grid.RowPrePaint += (_, e) =>
        {
            if (_grid.Rows[e.RowIndex].Cells["判定"].Value as string == "不足")
                _grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = Ui.Overdue;
        };
        Controls.Add(_grid);
        Controls.Add(bar);
        Controls.Add(Ui.Description("常勤換算 = 勤務延時間 ÷ (常勤の週所定時間 × 暦日数 ÷ 7)、小数点第2位以下切捨て。必要数は「最低人数」と「利用者◯人またはその端数を増すごとに1」の大きい方。通所介護の時間帯配置・夜勤配置などは簡略化しているため、勤務表で別途確認してください。"));
        Controls.Add(Ui.Title("人員基準チェック(常勤換算)"));
        Reload();
    }

    public void Reload()
    {
        try
        {
            _grid.DataSource = StaffingService.ToTable(AppServices.Staffing.Check(Month));
            if (_grid.Columns.Contains("根拠")) _grid.Columns["根拠"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        }
        catch (Exception ex)
        {
            Ui.Error(this, ex.Message);
        }
    }
}

/// <summary>保存期限の到来した記録(指定権者ごとの条例ルールで判定)。</summary>
public sealed class RetentionView : UserControl
{
    private readonly DataGridView _grid = Ui.Grid();

    public RetentionView()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
        bar.Controls.Add(Ui.Button("再読込", (_, _) => Reload()));
        bar.Controls.Add(Ui.Button("CSV出力", (_, _) => Ui.ExportAndOpenFolder(this, (DataTable)_grid.DataSource!, "保存期限到来")));
        Controls.Add(_grid);
        Controls.Add(bar);
        Controls.Add(Ui.Description("契約が終了し、指定権者の基準条例による保存期間を過ぎた記録の一覧(廃棄検討の対象)。保存年数・起算日は「制度マスタ>記録保存ルール」で指定権者ごとに設定します。廃棄は個人情報の適切な方法(溶解・消去証明等)で行ってください。"));
        Controls.Add(Ui.Title("記録の保存期限"));
        Reload();
    }

    public void Reload() => _grid.DataSource = AppServices.Compliance.RetentionExpired(DateTime.Today);
}

/// <summary>このシステムが前提にしている法令・告示・条例と、その扱い。</summary>
public sealed class LawView : UserControl
{
    public static readonly (string Area, string Rule, string Basis, string InSystem, string Url)[] Items =
    [
        ("指定・更新", "指定の有効期間は6年。変更届は10日以内、廃止・休止は1月前まで", "介護保険法 第70条の2・第75条", "事業所マスタで期限管理、6か月前から警告", "https://laws.e-gov.go.jp/law/409AC0000000123"),
        ("要介護認定", "新規・区分変更は原則6月(3〜12月)、更新は原則12月(3〜36月、同じ要介護度なら最長48月)。更新申請は満了60日前から", "介護保険法施行規則 第38条・第39条・第41条", "48月超の入力を拒否、満了60日前から警告、期間外の実績登録を拒否", "https://laws.e-gov.go.jp/law/411M50000100036"),
        ("区分支給限度基準額", "要支援1 5,032〜要介護5 36,217単位/月。超過分は全額自己負担", "平成12年厚生省告示第33号", "請求計算で月末側の実績から超過を割当て", "https://www.city.meguro.tokyo.jp/kaigohoken/kenkoufukushi/koureisha/kubunsikyugendogaku.html"),
        ("地域区分", "1単位単価=10円×級地・人件費割合(70/55/45%)ごとの割合", "平成27年厚生労働省告示第93号", "事業所の級地×サービスの人件費割合で単価を決定", "https://www.mhlw.go.jp/web/t_doc?dataId=82ab4582&dataType=0&pageNo=1"),
        ("介護報酬", "令和6年度改定の単位数(訪問介護・通所介護・特養・居宅介護支援・GH)", "指定居宅サービスに要する費用の額の算定に関する基準 ほか", "サービスコード(単位数表)マスタ(抜粋)", "https://www.mhlw.go.jp/content/12300000/001230633.pdf"),
        ("処遇改善加算", "令和6年6月一本化(Ⅰ〜Ⅳ)。令和8年6月の期中改定でⅠ・Ⅱをイ/ロに分割、訪問看護1.8%・居宅介護支援2.1%を新設。限度額管理の対象外", "令和8年度介護報酬改定(期中改定)", "加算率を適用開始月ごとに保持し、提供月で自動選択", "https://www.mhlw.go.jp/content/12300000/001647819.pdf"),
        ("利用者負担", "1〜3割。負担割合証は8月1日〜翌年7月31日", "介護保険法 第49条の2・第59条の2", "負担割合で給付率を決定、負担割合証の期限切れを警告", "https://www.city.machida.tokyo.jp/iryo/kaigo/hutan/hutanwariaisyo.html"),
        ("請求", "各月分を翌月10日までに国保連へ請求", "介護給付費及び公費負担医療等に関する費用等の請求に関する命令 第3条", "締切日を表示。伝送は国保連伝送ソフト等", "https://laws.e-gov.go.jp/law/412M50000100020"),
        ("重要事項説明", "サービス提供開始前に文書を交付して説明し同意を得る", "指定居宅サービス等基準 第8条", "説明日が契約日より後なら登録不可", "https://laws.e-gov.go.jp/law/411M50000100037"),
        ("計画", "居宅サービス計画は原案を説明し文書で同意を得て交付。個別サービス計画も同様", "指定居宅介護支援等基準 第13条 ほか", "説明・同意・交付日がないと「確定」不可、期間切れ・原案のままを警告", "https://laws.e-gov.go.jp/law/411M50000100038"),
        ("モニタリング", "月1回以上、居宅を訪問して面接し記録。テレビ電話は文書同意+主治医等の合意+2月に1回は訪問", "指定居宅介護支援等基準 第13条第14号", "前月未実施・2か月訪問なしを警告、条件外のテレビ電話を拒否", "https://laws.e-gov.go.jp/law/411M50000100038"),
        ("記録の保存", "国は完結の日から2年。東京都は契約終了日から2年、横浜・大阪・川崎は5年など条例で異なる", "各基準省令・各自治体の基準条例", "指定権者ごとの保存ルールで保存期限到来を判定", "https://www.reiki.metro.tokyo.lg.jp/reiki/reiki_honbun/g101RG00004330.html"),
        ("事故報告", "市町村・家族・居宅介護支援事業者へ連絡し記録。死亡・治療を要する事故は第一報を遅くとも5日以内が目安", "指定居宅サービス等基準 第37条、令和6年11月 介護保険最新情報Vol.1332", "治療あり以上は報告対象に自動設定、第一報未登録を警告", "https://www.wam.go.jp/gyoseiShiryou-files/documents/2024/1202092706494/ksvol.1332.pdf"),
        ("虐待防止", "委員会(定期的)・指針・研修(居宅年1回、施設年2回)・担当者。未実施は所定単位数の1%減算。従事者は虐待を発見したら市町村へ通報義務", "指定居宅サービス等基準 第37条の2、高齢者虐待防止法 第21条", "委員会・研修の期限管理、虐待疑いは通報対象として警告", "https://laws.e-gov.go.jp/law/417AC1000000124"),
        ("身体的拘束等", "三要件(切迫性・非代替性・一時性)。施設等は委員会3月に1回・指針・研修年2回。訪問・通所系も記録義務(令和6年)", "指定介護老人福祉施設基準 第11条、指定居宅サービス等基準 第23条", "三要件を満たさない登録を拒否、解除予定超過・再検討日を警告", "https://laws.e-gov.go.jp/law/411M50000100039"),
        ("感染症対策", "委員会 施設おおむね3月に1回・居宅6月に1回。研修・訓練 施設年2回・居宅年1回", "指定居宅サービス等基準 第31条、介護保険最新情報Vol.934", "運営基準ルールで間隔を管理", "https://www.wam.go.jp/gyoseiShiryou-files/documents/2021/0317103515238/ksvol.934.pdf"),
        ("業務継続計画", "感染症・自然災害のBCP策定、研修・訓練(施設年2回・居宅年1回)。未策定は施設3%・その他1%減算", "指定居宅サービス等基準 第30条の2", "未策定を警告、研修・訓練の期限管理", "https://laws.e-gov.go.jp/law/411M50000100037"),
        ("人員基準", "訪問介護員等2.5以上、サ責は利用者40人ごとに1、介護支援専門員は44人ごとに1、特養の介護・看護職員は3:1 など", "各基準省令", "勤務実績から常勤換算し不足を警告(主要職種の簡略版)", "https://laws.e-gov.go.jp/law/411M50000100037"),
        ("認知症介護基礎研修", "医療・福祉関係の資格のない介護職員に受講を義務付け(令和6年4月から完全義務化)", "指定居宅サービス等基準 第30条第3項 ほか", "無資格・未受講の介護職員を警告", "https://laws.e-gov.go.jp/law/411M50000100037"),
        ("LIFE", "科学的介護推進体制加算等は少なくとも3月に1回データ提出", "令和6年度介護報酬改定", "最終提出から3か月超を警告", "https://www.mhlw.go.jp/content/12300000/001230633.pdf"),
        ("個人情報", "要配慮個人情報の取得は本人同意。被保険者番号は個人識別符号。漏えい時は個人情報保護委員会へ報告", "個人情報保護法、医療・介護関係事業者ガイダンス(令和8年4月改正)", "閲覧・更新・出力の操作ログ(改ざん防止)、被保険者番号を権限で伏字、契約で個人情報同意を記録", "https://www.ppc.go.jp/personalinfo/legal/iryoukaigo_guidance/"),
        ("安全管理", "アクセスログの記録・定期確認、アカウントロック、パスワードのハッシュ保存、二要素認証(令和9年4月〜稼働システム)", "医療情報システムの安全管理に関するガイドライン 第7.0版(令和8年6月)", "ログ追記のみ、5回失敗で15分ロック、PBKDF2。二要素認証は未実装", "https://www.mhlw.go.jp/stf/shingi/0000516275_00006.html"),
    ];

    public LawView()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        var dt = new DataTable();
        foreach (var c in new[] { "分野", "ルール", "根拠", "システムでの扱い", "出典" }) dt.Columns.Add(c);
        foreach (var i in Items) dt.Rows.Add(i.Area, i.Rule, i.Basis, i.InSystem, i.Url);
        var grid = Ui.Grid();
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        grid.DataSource = dt;
        grid.DataBindingComplete += (_, _) =>
        {
            int[] widths = [110, 380, 240, 300, 220];
            for (var i = 0; i < grid.Columns.Count && i < widths.Length; i++) grid.Columns[i].Width = widths[i];
            grid.Columns["出典"]!.DefaultCellStyle.ForeColor = Color.RoyalBlue;
        };
        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            var url = grid.Rows[e.RowIndex].Cells["出典"].Value as string;
            if (url?.StartsWith("https://") == true) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        };
        Controls.Add(grid);
        Controls.Add(Ui.Description("このシステムの判定・計算が前提にしている法令・告示・通知・条例の要点です(2026年10月時点で確認)。行をダブルクリックすると出典を開きます。制度改正時は制度マスタを更新してください。"));
        Controls.Add(Ui.Title("法令・基準の根拠一覧"));
    }
}

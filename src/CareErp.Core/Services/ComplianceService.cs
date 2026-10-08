using System.Data;
using CareErp.Core.Data;

namespace CareErp.Core.Services;

public enum AlertLevel { 期限超過 = 0, 要対応 = 1, 注意 = 2 }

public sealed record Alert(AlertLevel Level, string Area, string Office, string Target, string Message, DateTime? Due);

/// <summary>
/// 法令・運営基準上の期限や義務の点検。ダッシュボードに一覧表示する。
/// 判定に使う日数・月数は M_Setting と M_ComplianceRule に持たせ、自治体の条例差を設定で吸収する。
/// </summary>
public sealed class ComplianceService(Db db)
{
    public int Setting(string key, int fallback)
        => int.TryParse(db.Scalar("SELECT SettingValue FROM dbo.M_Setting WHERE SettingKey = @k", ("k", key)) as string, out var v) ? v : fallback;

    public IReadOnlyList<Alert> Check(DateTime today)
    {
        var list = new List<Alert>();
        CertAndCopay(today, list);
        Plans(today, list);
        Monitoring(today, list);
        Incidents(today, list);
        Restraints(today, list);
        Periodic(today, list);
        Guidelines(list);
        OfficeAndStaff(today, list);
        Life(today, list);
        Staffing(today, list);
        return list.OrderBy(a => a.Level).ThenBy(a => a.Due ?? DateTime.MaxValue).ToList();
    }

    private void CertAndCopay(DateTime today, List<Alert> list)
    {
        var warn = Setting("CertWarnDays", 60);
        foreach (var r in db.List("""
            SELECT Name, CareLevel, CertEnd, CopayCertEnd FROM dbo.T_Client WHERE Status <> N'終了'
            """, x => (Name: x.Str("Name"), Level: x.Str("CareLevel"), End: x.Date("CertEnd")!.Value, Copay: x.Date("CopayCertEnd"))))
        {
            if (r.End < today)
                list.Add(new(AlertLevel.期限超過, "要介護認定", "", r.Name, $"認定有効期間が切れています({r.Level})。期間外のサービスは保険給付の対象外です。", r.End));
            else if (r.End <= today.AddDays(warn))
                list.Add(new(AlertLevel.要対応, "要介護認定", "", r.Name, $"認定の有効期間が{(r.End - today).Days}日後に満了。更新申請(満了60日前から可能)を支援してください。", r.End));
            if (r.Copay is { } c && c < today)
                list.Add(new(AlertLevel.要対応, "負担割合証", "", r.Name, "負担割合証の有効期限切れ。新しい負担割合証で割合を確認してください。", c));
        }
    }

    private void Plans(DateTime today, List<Alert> list)
    {
        var warn = Setting("PlanWarnDays", 30);
        // 利用中の利用者 × 事業所ごとに最新の計画を見る
        foreach (var r in db.List("""
            SELECT c.Name, o.Name AS OfficeName, p.PlanType, p.PeriodEnd, p.Status, p.ConsentOn, p.DeliveredOn
            FROM dbo.T_CarePlan p
            JOIN dbo.T_Client c ON c.ClientId = p.ClientId JOIN dbo.M_Office o ON o.OfficeId = p.OfficeId
            WHERE c.Status <> N'終了' AND p.Status <> N'終了'
              AND p.PlanId = (SELECT MAX(p2.PlanId) FROM dbo.T_CarePlan p2 WHERE p2.ClientId = p.ClientId AND p2.OfficeId = p.OfficeId AND p2.PlanType = p.PlanType)
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName"), Type: x.Str("PlanType"), End: x.Date("PeriodEnd")!.Value,
                Status: x.Str("Status"), Consent: x.Date("ConsentOn"), Delivered: x.Date("DeliveredOn"))))
        {
            if (r.End < today)
                list.Add(new(AlertLevel.期限超過, "計画", r.Office, r.Name, $"{r.Type}の計画期間が終了しています。見直し・再作成が必要です。", r.End));
            else if (r.End <= today.AddDays(warn))
                list.Add(new(AlertLevel.注意, "計画", r.Office, r.Name, $"{r.Type}の計画期間が{(r.End - today).Days}日後に終了します。", r.End));
            if (r.Status == "原案")
                list.Add(new(AlertLevel.要対応, "計画", r.Office, r.Name, $"{r.Type}が原案のままです。説明・同意・交付を行い確定してください。", null));
        }

        // サービス提供しているのに計画がない
        foreach (var r in db.List("""
            SELECT DISTINCT c.Name, o.Name AS OfficeName
            FROM dbo.T_ServiceRecord s JOIN dbo.T_Client c ON c.ClientId = s.ClientId JOIN dbo.M_Office o ON o.OfficeId = s.OfficeId
            WHERE s.ServiceDate >= DATEADD(MONTH, -1, @d)
              AND NOT EXISTS (SELECT 1 FROM dbo.T_CarePlan p WHERE p.ClientId = s.ClientId AND p.OfficeId = s.OfficeId
                              AND p.PeriodStart <= s.ServiceDate AND p.PeriodEnd >= s.ServiceDate)
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName")), ("d", today)))
            list.Add(new(AlertLevel.要対応, "計画", r.Office, r.Name, "計画期間外にサービス提供の実績があります(運営基準減算のおそれ)。", null));
    }

    private void Monitoring(DateTime today, List<Alert> list)
    {
        // 居宅介護支援(43)の利用者:前月に居宅訪問でのモニタリングがあるか
        var prevStart = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
        var prevEnd = prevStart.AddMonths(1);
        foreach (var r in db.List("""
            SELECT DISTINCT c.ClientId, c.Name, o.Name AS OfficeName,
                   (SELECT MAX(m.MonitoredOn) FROM dbo.T_Monitoring m WHERE m.ClientId = c.ClientId AND m.OfficeId = o.OfficeId AND m.MonitoredOn >= @ps AND m.MonitoredOn < @pe) AS AnyLast,
                   (SELECT MAX(m.MonitoredOn) FROM dbo.T_Monitoring m WHERE m.ClientId = c.ClientId AND m.OfficeId = o.OfficeId AND m.Method = N'居宅訪問' AND m.MonitoredOn >= DATEADD(MONTH, -1, @ps) AND m.MonitoredOn < @pe) AS VisitLast
            FROM dbo.T_ServiceRecord s JOIN dbo.T_Client c ON c.ClientId = s.ClientId JOIN dbo.M_Office o ON o.OfficeId = s.OfficeId
            WHERE o.ServiceTypeCode = '43' AND s.ServiceDate >= @ps AND s.ServiceDate < @pe
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName"), Any: x.Date("AnyLast"), Visit: x.Date("VisitLast")),
            ("ps", prevStart), ("pe", prevEnd)))
        {
            if (r.Any == null)
                list.Add(new(AlertLevel.期限超過, "モニタリング", r.Office, r.Name, $"{prevStart:yyyy年M月}のモニタリング記録がありません(月1回以上・運営基準減算の対象)。", prevEnd.AddDays(-1)));
            else if (r.Visit == null)
                list.Add(new(AlertLevel.期限超過, "モニタリング", r.Office, r.Name, "直近2か月に居宅訪問がありません(テレビ電話併用時も2月に1回は訪問)。", prevEnd.AddDays(-1)));
        }
    }

    private void Incidents(DateTime today, List<Alert> list)
    {
        var days = Setting("IncidentFirstReportDays", 5);
        foreach (var r in db.List("""
            SELECT i.Kind, i.Category, i.OccurredAt, i.FirstReportOn, o.Name AS OfficeName, ISNULL(c.Name, N'(利用者なし)') AS ClientName
            FROM dbo.T_Incident i JOIN dbo.M_Office o ON o.OfficeId = i.OfficeId LEFT JOIN dbo.T_Client c ON c.ClientId = i.ClientId
            WHERE i.Status <> N'完了' AND i.MunicipalityRequired = 1 AND i.FirstReportOn IS NULL
            """, x => (Kind: x.Str("Kind"), Cat: x.Str("Category"), At: x.Date("OccurredAt")!.Value, Office: x.Str("OfficeName"), Client: x.Str("ClientName"))))
        {
            if (r.Kind == "虐待疑い")
            {
                list.Add(new(AlertLevel.期限超過, "虐待通報", r.Office, r.Client, $"虐待の疑い({r.Cat})。高齢者虐待防止法に基づき速やかに市町村へ通報してください。", r.At.Date));
                continue;
            }
            var due = r.At.Date.AddDays(days);
            list.Add(new(due < today ? AlertLevel.期限超過 : AlertLevel.要対応, "事故報告", r.Office, r.Client,
                $"{r.Cat}事故の市町村への第一報が未登録です(目安:発生から{days}日以内)。", due));
        }

        foreach (var r in db.List("""
            SELECT i.Category, i.OccurredAt, o.Name AS OfficeName, ISNULL(c.Name, N'(利用者なし)') AS ClientName
            FROM dbo.T_Incident i JOIN dbo.M_Office o ON o.OfficeId = i.OfficeId LEFT JOIN dbo.T_Client c ON c.ClientId = i.ClientId
            WHERE i.Status <> N'完了' AND i.OccurredAt < DATEADD(DAY, -30, @d)
            """, x => (Cat: x.Str("Category"), At: x.Date("OccurredAt")!.Value, Office: x.Str("OfficeName"), Client: x.Str("ClientName")), ("d", today)))
            list.Add(new(AlertLevel.注意, "事故報告", r.Office, r.Client, $"{r.Cat}({r.At:M/d})が30日以上未完了です。原因分析と再発防止策を記録してください。", null));
    }

    private void Restraints(DateTime today, List<Alert> list)
    {
        foreach (var r in db.List("""
            SELECT c.Name, o.Name AS OfficeName, r.Method, r.PlannedEndAt, r.NextReviewOn
            FROM dbo.T_Restraint r JOIN dbo.T_Client c ON c.ClientId = r.ClientId JOIN dbo.M_Office o ON o.OfficeId = r.OfficeId
            WHERE r.EndAt IS NULL
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName"), Method: x.Str("Method"), Planned: x.Date("PlannedEndAt")!.Value, Review: x.Date("NextReviewOn")!.Value)))
        {
            if (r.Planned < DateTime.Now)
                list.Add(new(AlertLevel.期限超過, "身体的拘束", r.Office, r.Name, $"「{r.Method}」が解除予定を過ぎても継続中です。一時性の要件を再確認してください。", r.Planned.Date));
            else if (r.Review <= today)
                list.Add(new(AlertLevel.要対応, "身体的拘束", r.Office, r.Name, $"「{r.Method}」の再検討日です。三要件を満たし続けているか確認してください。", r.Review));
            else
                list.Add(new(AlertLevel.注意, "身体的拘束", r.Office, r.Name, $"「{r.Method}」を実施中(解除予定 {r.Planned:M/d})。", r.Planned.Date));
        }
    }

    /// <summary>委員会・研修・訓練の実施間隔。</summary>
    private void Periodic(DateTime today, List<Alert> list)
    {
        var rules = db.List("SELECT Kind, Subject, Category, IntervalMonths, Penalty FROM dbo.M_ComplianceRule WHERE Kind IN (N'委員会', N'研修', N'訓練')",
            x => (Kind: x.Str("Kind"), Subject: x.Str("Subject"), Cat: x.Str("Category"), Months: x.Int("IntervalMonths"), Penalty: x.Str("Penalty")));
        var offices = OfficeCategories();
        var committees = db.List("SELECT OfficeId, Subject, MAX(HeldOn) AS Last FROM dbo.T_Committee GROUP BY OfficeId, Subject",
            x => (Office: x.Int("OfficeId"), Subject: x.Str("Subject"), Last: x.Date("Last")!.Value));
        var trainings = db.List("SELECT OfficeId, Kind, Subject, MAX(HeldOn) AS Last FROM dbo.T_Training GROUP BY OfficeId, Kind, Subject",
            x => (Office: x.Int("OfficeId"), Kind: x.Str("Kind"), Subject: x.Str("Subject"), Last: x.Date("Last")!.Value));

        foreach (var o in offices)
        {
            foreach (var rule in rules.Where(r => r.Cat == "全て" || r.Cat == o.Category))
            {
                DateTime? last = rule.Kind == "委員会"
                    ? committees.Where(c => c.Office == o.Id && c.Subject == rule.Subject).Select(c => (DateTime?)c.Last).FirstOrDefault()
                    : trainings.Where(t => t.Office == o.Id && t.Kind == rule.Kind && t.Subject == rule.Subject).Select(t => (DateTime?)t.Last).FirstOrDefault();
                var due = (last ?? o.Designated).AddMonths(rule.Months);
                var penalty = string.IsNullOrEmpty(rule.Penalty) ? "" : $"(未実施:{rule.Penalty})";
                if (due < today)
                    list.Add(new(AlertLevel.期限超過, rule.Kind, o.Name, $"{rule.Subject}{rule.Kind}",
                        $"{rule.Months}か月に1回以上が必要です。最終実施:{(last == null ? "なし" : last.Value.ToString("yyyy/MM/dd"))}{penalty}", due));
                else if (due <= today.AddDays(30))
                    list.Add(new(AlertLevel.注意, rule.Kind, o.Name, $"{rule.Subject}{rule.Kind}", $"次回の実施期限が近づいています。", due));
            }
        }
    }

    private void Guidelines(List<Alert> list)
    {
        var required = db.List("SELECT Subject, Category, Penalty FROM dbo.M_ComplianceRule WHERE Kind = N'指針'",
            x => (Subject: x.Str("Subject"), Cat: x.Str("Category"), Penalty: x.Str("Penalty")));
        var have = db.List("SELECT DISTINCT OfficeId, Subject FROM dbo.T_Guideline", x => (x.Int("OfficeId"), x.Str("Subject"))).ToHashSet();
        foreach (var o in OfficeCategories())
            foreach (var g in required.Where(r => r.Cat == "全て" || r.Cat == o.Category))
                if (!have.Contains((o.Id, g.Subject)))
                    list.Add(new(AlertLevel.期限超過, "指針・計画", o.Name, g.Subject,
                        $"{g.Subject}が未整備です。{(string.IsNullOrEmpty(g.Penalty) ? "" : "未整備:" + g.Penalty)}", null));
    }

    private void OfficeAndStaff(DateTime today, List<Alert> list)
    {
        var months = Setting("DesignationWarnMonths", 6);
        foreach (var r in db.List("SELECT Name, DesignationExpiry FROM dbo.M_Office WHERE IsActive = 1",
            x => (Name: x.Str("Name"), Exp: x.Date("DesignationExpiry")!.Value)))
        {
            if (r.Exp < today)
                list.Add(new(AlertLevel.期限超過, "指定更新", r.Name, "事業所指定", "指定の有効期間(6年)が満了しています。", r.Exp));
            else if (r.Exp <= today.AddMonths(months))
                list.Add(new(AlertLevel.要対応, "指定更新", r.Name, "事業所指定", $"指定の有効期間が満了します。指定権者へ更新申請してください。", r.Exp));
        }

        var rates = BillingService.LoadRates(db);
        var month = today.ToString("yyyyMM");
        foreach (var r in db.List("SELECT Name, ServiceTypeCode, TreatmentGrade FROM dbo.M_Office WHERE IsActive = 1",
            x => (Name: x.Str("Name"), Type: x.Str("ServiceTypeCode"), Grade: x.Str("TreatmentGrade"))))
        {
            if (!TreatmentRates.IsCurrent(rates, r.Type, r.Grade, month))
                list.Add(new(AlertLevel.要対応, "処遇改善加算", r.Name, $"届出区分「{r.Grade}」",
                    "当月の加算率表にない区分です(令和8年6月改定でⅠ・Ⅱはイ/ロに分割)。届出内容に合わせて事業所マスタを更新してください。", null));
        }

        foreach (var r in db.List("""
            SELECT s.Name, o.Name AS OfficeName, s.CareManagerExpiry FROM dbo.M_Staff s JOIN dbo.M_Office o ON o.OfficeId = s.OfficeId
            WHERE s.CareManagerExpiry IS NOT NULL AND (s.RetireDate IS NULL OR s.RetireDate >= @d)
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName"), Exp: x.Date("CareManagerExpiry")!.Value), ("d", today)))
        {
            if (r.Exp < today)
                list.Add(new(AlertLevel.期限超過, "資格", r.Office, r.Name, "介護支援専門員証の有効期間が切れています。介護支援専門員の業務は行えません。", r.Exp));
            else if (r.Exp <= today.AddMonths(6))
                list.Add(new(AlertLevel.要対応, "資格", r.Office, r.Name, "介護支援専門員証の有効期間(5年)が近づいています。更新研修の受講を確認してください。", r.Exp));
        }

        foreach (var r in db.List("""
            SELECT s.Name, o.Name AS OfficeName, ISNULL(s.Qualification, N'') AS Q FROM dbo.M_Staff s JOIN dbo.M_Office o ON o.OfficeId = s.OfficeId
            WHERE s.JobRole = N'介護職員' AND s.DementiaBasicTraining = 0 AND (s.RetireDate IS NULL OR s.RetireDate >= @d)
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName"), Q: x.Str("Q")), ("d", today)))
        {
            string[] exempt = ["介護福祉士", "実務者研修", "初任者研修", "看護師", "准看護師", "社会福祉士", "介護支援専門員", "生活援助従事者研修"];
            if (!exempt.Any(r.Q.Contains))
                list.Add(new(AlertLevel.要対応, "資格", r.Office, r.Name, "無資格の介護職員です。認知症介護基礎研修を受講させてください(採用1年以内)。", null));
        }
    }

    private void Life(DateTime today, List<Alert> list)
    {
        var months = Setting("LifeIntervalMonths", 3);
        foreach (var r in db.List("""
            SELECT c.Name, o.Name AS OfficeName, MAX(l.SubmittedOn) AS Last
            FROM dbo.T_LifeSubmission l JOIN dbo.T_Client c ON c.ClientId = l.ClientId JOIN dbo.M_Office o ON o.OfficeId = l.OfficeId
            WHERE c.Status <> N'終了' GROUP BY c.Name, o.Name
            """, x => (Name: x.Str("Name"), Office: x.Str("OfficeName"), Last: x.Date("Last")!.Value)))
        {
            var due = r.Last.AddMonths(months);
            if (due < today)
                list.Add(new(AlertLevel.期限超過, "LIFE", r.Office, r.Name, $"LIFEへのデータ提出が{months}か月以上ありません(加算の算定要件)。", due));
            else if (due <= today.AddDays(14))
                list.Add(new(AlertLevel.注意, "LIFE", r.Office, r.Name, "LIFEへの次回提出期限が近づいています。", due));
        }
    }

    private void Staffing(DateTime today, List<Alert> list)
    {
        var month = today.AddMonths(-1).ToString("yyyyMM");
        foreach (var o in new StaffingService(db).Check(month))
            foreach (var r in o.Results.Where(r => !r.Satisfied))
                list.Add(new(AlertLevel.要対応, "人員基準", o.OfficeName, r.JobRole,
                    $"{month[..4]}年{int.Parse(month[4..])}月の{(r.Method == "員数" ? "従事者数" : "常勤換算")} {r.ActualFte:0.0} < 必要数 {r.RequiredFte:0.0}(人員基準欠如減算のおそれ)。", null));
    }

    /// <summary>
    /// 保存期間を過ぎた(廃棄検討対象の)契約。指定権者ごとの保存ルール(M_RetentionRule)で年数と起算日を決める。
    /// 起算日が「サービス提供日」のルールは、最後の提供日を起算日として扱う(記録ごとの廃棄判断は別途)。
    /// </summary>
    public DataTable RetentionExpired(DateTime today) => db.Table("""
        WITH k AS (
            SELECT c.ClientCode, c.Name, o.Name AS OfficeName, o.Municipality, k.EndDate,
                   (SELECT MAX(r.ServiceDate) FROM dbo.T_ServiceRecord r WHERE r.ClientId = k.ClientId AND r.OfficeId = k.OfficeId) AS LastService,
                   ISNULL(rr.Years, d.Years) AS Years, ISNULL(rr.StartBasis, d.StartBasis) AS StartBasis, ISNULL(rr.Municipality, N'(既定)') AS RuleName
            FROM dbo.T_Contract k
            JOIN dbo.T_Client c ON c.ClientId = k.ClientId JOIN dbo.M_Office o ON o.OfficeId = k.OfficeId
            LEFT JOIN dbo.M_RetentionRule rr ON rr.Municipality = o.Municipality
            CROSS JOIN (SELECT Years, StartBasis FROM dbo.M_RetentionRule WHERE Municipality = N'(既定)') d
            WHERE k.EndDate IS NOT NULL
        )
        SELECT ClientCode AS 利用者コード, Name AS 氏名, OfficeName AS 事業所, Municipality AS 指定権者, RuleName AS 適用ルール,
               EndDate AS 契約終了日, CAST(Years AS NVARCHAR) + N'年(' + StartBasis + N'から)' AS 保存期間,
               DATEADD(YEAR, Years, CASE WHEN StartBasis = N'サービス提供日' THEN ISNULL(LastService, EndDate) ELSE EndDate END) AS 保存期限
        FROM k
        WHERE DATEADD(YEAR, Years, CASE WHEN StartBasis = N'サービス提供日' THEN ISNULL(LastService, EndDate) ELSE EndDate END) < @d
        ORDER BY EndDate
        """, ("d", today));

    private List<(int Id, string Name, string Category, DateTime Designated)> OfficeCategories()
        => db.List("""
            SELECT o.OfficeId, o.Name, t.ComplianceGroup, o.DesignationDate FROM dbo.M_Office o JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = o.ServiceTypeCode
            WHERE o.IsActive = 1
            """, x => (x.Int("OfficeId"), x.Str("Name"), x.Str("ComplianceGroup"), x.Date("DesignationDate")!.Value));

    public static DataTable ToTable(IEnumerable<Alert> alerts)
    {
        var dt = new DataTable();
        dt.Columns.Add("区分");
        dt.Columns.Add("分野");
        dt.Columns.Add("事業所");
        dt.Columns.Add("対象");
        dt.Columns.Add("期限", typeof(DateTime));
        dt.Columns.Add("内容");
        foreach (var a in alerts)
            dt.Rows.Add(a.Level.ToString(), a.Area, a.Office, a.Target, a.Due.HasValue ? a.Due.Value : DBNull.Value, a.Message);
        return dt;
    }
}

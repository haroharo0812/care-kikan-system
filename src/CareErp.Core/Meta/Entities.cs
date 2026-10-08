using CareErp.Core.Data;
using CareErp.Core.Services;

namespace CareErp.Core.Meta;

/// <summary>汎用の一覧・入力画面で扱う業務データの定義一覧。</summary>
public static class Entities
{
    /* ---------- 候補 SQL ---------- */
    public const string OfficeLookup = "SELECT OfficeId, OfficeNo + N' ' + Name FROM dbo.M_Office WHERE IsActive = 1 ORDER BY OfficeNo";
    public const string ClientLookup = "SELECT ClientId, ClientCode + N' ' + Name + N'(' + CareLevel + N')' FROM dbo.T_Client ORDER BY CASE WHEN Status = N'終了' THEN 1 ELSE 0 END, Kana";
    public const string StaffLookup = "SELECT StaffId, StaffCode + N' ' + Name + N'(' + JobRole + N')' FROM dbo.M_Staff WHERE RetireDate IS NULL OR RetireDate >= CAST(GETDATE() AS DATE) ORDER BY StaffCode";
    public const string ServiceTypeLookup = "SELECT ServiceTypeCode, ServiceTypeCode + N' ' + Name FROM dbo.M_ServiceType ORDER BY ServiceTypeCode";
    public const string CareLevelLookup = "SELECT CareLevel, CareLevel FROM dbo.M_CareLevel ORDER BY SortNo";
    public const string ServiceCodeLookup = "SELECT ServiceCodeId, ServiceTypeCode + ItemCode + N' ' + Name + N'(' + CAST(Units AS NVARCHAR) + N'単位/' + UnitBasis + N')' FROM dbo.M_ServiceCode WHERE IsActive = 1 ORDER BY ServiceTypeCode, ItemCode";
    public const string PlanLookup = "SELECT p.PlanId, c.Name + N' ' + p.PlanType + N' ' + CONVERT(NVARCHAR, p.PeriodStart, 111) + N'〜' FROM dbo.T_CarePlan p JOIN dbo.T_Client c ON c.ClientId = p.ClientId ORDER BY p.PlanId DESC";

    public static readonly string[] JobRoles =
        ["管理者", "サービス提供責任者", "介護職員", "看護職員", "生活相談員", "介護支援専門員", "機能訓練指導員", "計画作成担当者", "栄養士", "医師", "事務員"];
    public static readonly string[] CommitteeSubjects = ["虐待防止", "身体拘束適正化", "感染対策", "事故防止", "生産性向上", "ハラスメント"];
    public static readonly string[] TrainingSubjects = ["虐待防止", "身体拘束適正化", "感染症", "BCP", "事故防止", "ハラスメント", "認知症ケア", "その他"];
    public static readonly string[] GuidelineSubjects = ["虐待防止", "身体拘束適正化", "感染対策", "BCP(感染症)", "BCP(自然災害)", "事故防止", "ハラスメント"];

    private static Func<object?> Today => () => DateTime.Today;

    public static readonly EntityDef Office = new()
    {
        Key = "office", Title = "事業所", Group = "マスタ", Table = "M_Office", KeyColumn = "OfficeId", EditRole = Roles.Admin,
        Description = "介護保険事業所。指定の有効期間は6年(更新制)。地域区分・処遇改善加算の区分は請求計算に使う。",
        ListSql = """
            SELECT o.OfficeId AS ID, o.OfficeNo AS 事業所番号, o.Name AS 事業所名, t.Name AS サービス種類, o.Municipality AS 指定権者,
                   CASE o.AreaGrade WHEN 8 THEN N'その他' ELSE CAST(o.AreaGrade AS NVARCHAR) + N'級地' END AS 地域区分,
                   o.TreatmentGrade AS 処遇改善加算,
                   o.Capacity AS 定員, o.DesignationExpiry AS 指定有効期限, o.ManagerName AS 管理者, CASE o.IsActive WHEN 1 THEN N'稼働' ELSE N'休廃止' END AS 状態
            FROM dbo.M_Office o JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = o.ServiceTypeCode ORDER BY o.OfficeNo
            """,
        Fields =
        [
            new("OfficeNo", "事業所番号(10桁)", FieldKind.Text) { Required = true, MaxLength = 10 },
            new("Name", "事業所名", FieldKind.Text) { Required = true, MaxLength = 100 },
            new("ServiceTypeCode", "サービス種類", FieldKind.Lookup) { Required = true, LookupSql = ServiceTypeLookup },
            new("Municipality", "指定権者(都道府県/市町村)", FieldKind.Text) { Required = true, MaxLength = 50 },
            new("AreaGrade", "地域区分(1〜7級地, 8=その他)", FieldKind.Int) { Required = true, Default = () => 8 },
            new("TreatmentGrade", "処遇改善加算の届出区分", FieldKind.Choice) { Required = true, Choices = TreatmentRates.Grades, Default = () => "Ⅰイ", Hint = "R8.6〜はⅠイ/Ⅰロ/Ⅱイ/Ⅱロ/Ⅲ/Ⅳ。訪問看護・居宅介護支援は「一律」" },
            new("Capacity", "定員", FieldKind.Int),
            new("DesignationDate", "指定(更新)年月日", FieldKind.Date) { Required = true, Default = Today },
            new("DesignationExpiry", "指定有効期限", FieldKind.Date) { Hint = "空欄なら指定日から6年で自動計算" },
            new("FullTimeHours", "常勤の週所定労働時間", FieldKind.Decimal) { Required = true, Default = () => 40m },
            new("Address", "所在地", FieldKind.Text) { MaxLength = 200 },
            new("Phone", "電話番号", FieldKind.Text) { MaxLength = 20 },
            new("ManagerName", "管理者名", FieldKind.Text) { MaxLength = 50 },
            new("IsActive", "稼働中", FieldKind.Bool) { Default = () => true },
        ],
        BeforeSave = (v, _) =>
        {
            if (v["DesignationExpiry"] == null && v["DesignationDate"] is DateTime d)
                v["DesignationExpiry"] = Validators.DesignationExpiry(d);
        },
        Validate = (v, _, r) =>
        {
            if (!Validators.IsOfficeNo(v["OfficeNo"] as string)) r.Errors.Add("事業所番号は数字10桁です。");
            if (v["AreaGrade"] is int g && (g < 1 || g > 8)) r.Errors.Add("地域区分は1〜8で入力してください。");
            if (v["DesignationExpiry"] is DateTime e && v["DesignationDate"] is DateTime s && e <= s)
                r.Errors.Add("指定有効期限は指定日より後にしてください。");
        },
    };

    public static readonly EntityDef Staff = new()
    {
        Key = "staff", Title = "職員", Group = "マスタ", Table = "M_Staff", KeyColumn = "StaffId", EditRole = Roles.Manager,
        Description = "勤務形態(常勤専従/常勤兼務/非常勤)は常勤換算に使う。無資格の介護職員は認知症介護基礎研修の受講が義務(令和6年4月から完全義務化)。",
        ListSql = """
            SELECT s.StaffId AS ID, s.StaffCode AS 職員コード, s.Name AS 氏名, o.Name AS 所属事業所, s.JobRole AS 職種,
                   s.EmploymentType AS 勤務形態, s.Qualification AS 資格, CASE s.DementiaBasicTraining WHEN 1 THEN N'済' ELSE N'' END AS 認知症基礎研修,
                   s.CareManagerExpiry AS 介護支援専門員証期限, s.LoginId AS ログインID, s.AppRole AS 権限, s.HireDate AS 入職日, s.RetireDate AS 退職日
            FROM dbo.M_Staff s JOIN dbo.M_Office o ON o.OfficeId = s.OfficeId ORDER BY s.StaffCode
            """,
        Fields =
        [
            new("StaffCode", "職員コード", FieldKind.Text) { Required = true, MaxLength = 10 },
            new("Name", "氏名", FieldKind.Text) { Required = true, MaxLength = 50 },
            new("Kana", "フリガナ", FieldKind.Text) { MaxLength = 50 },
            new("OfficeId", "所属事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("JobRole", "職種", FieldKind.Choice) { Required = true, Choices = JobRoles },
            new("EmploymentType", "勤務形態", FieldKind.Choice) { Required = true, Choices = ["常勤専従", "常勤兼務", "非常勤"] },
            new("Qualification", "資格", FieldKind.Text) { MaxLength = 200, Hint = "介護福祉士, 実務者研修, 初任者研修, 看護師 など" },
            new("DementiaBasicTraining", "認知症介護基礎研修 修了", FieldKind.Bool),
            new("CareManagerNo", "介護支援専門員 登録番号", FieldKind.Text) { MaxLength = 10 },
            new("CareManagerExpiry", "介護支援専門員証 有効期限", FieldKind.Date),
            new("HireDate", "入職日", FieldKind.Date) { Required = true, Default = Today },
            new("RetireDate", "退職日", FieldKind.Date),
            new("LoginId", "ログインID", FieldKind.Text) { MaxLength = 30, Hint = "空欄ならログイン不可" },
            new("AppRole", "システム権限", FieldKind.Choice) { Required = true, Choices = Roles.All, Default = () => Roles.Staff },
        ],
        Validate = (v, _, r) =>
        {
            if (v["JobRole"] as string == "介護支援専門員" && v["CareManagerExpiry"] == null)
                r.Warnings.Add("介護支援専門員証の有効期限(5年)を登録すると期限管理できます。");
            var q = v["Qualification"] as string ?? "";
            if (v["JobRole"] as string == "介護職員" && v["DementiaBasicTraining"] is not true
                && !new[] { "介護福祉士", "実務者研修", "初任者研修", "看護師", "准看護師", "社会福祉士", "介護支援専門員" }.Any(q.Contains))
                r.Warnings.Add("医療・福祉の資格を持たない介護職員は認知症介護基礎研修の受講が必要です。");
            if (v["RetireDate"] is DateTime rd && v["HireDate"] is DateTime hd && rd < hd) r.Errors.Add("退職日が入職日より前です。");
        },
    };

    public static readonly EntityDef Client = new()
    {
        Key = "client", Title = "利用者", Group = "利用者", Table = "T_Client", KeyColumn = "ClientId", Sensitive = true,
        Description = "被保険者証・負担割合証の内容。認定有効期間と負担割合証の期限はダッシュボードで警告する。閲覧も操作ログに残る。",
        ListSql = """
            SELECT ClientId AS ID, ClientCode AS 利用者コード, Name AS 氏名, Kana AS フリガナ, Gender AS 性別, BirthDate AS 生年月日,
                   DATEDIFF(YEAR, BirthDate, GETDATE()) - CASE WHEN DATEADD(YEAR, DATEDIFF(YEAR, BirthDate, GETDATE()), BirthDate) > GETDATE() THEN 1 ELSE 0 END AS 年齢,
                   CareLevel AS 要介護度, CertEnd AS 認定有効期限, CAST(CopayRate AS NVARCHAR) + N'割' AS 負担割合, InsurerNo AS 保険者番号, InsuredNo AS 被保険者番号,
                   CareManagerOffice AS 居宅介護支援事業所, Status AS 状態
            FROM dbo.T_Client ORDER BY CASE WHEN Status = N'終了' THEN 1 ELSE 0 END, Kana
            """,
        Fields =
        [
            new("ClientCode", "利用者コード", FieldKind.Text) { Required = true, MaxLength = 10 },
            new("Name", "氏名", FieldKind.Text) { Required = true, MaxLength = 50 },
            new("Kana", "フリガナ", FieldKind.Text) { MaxLength = 50 },
            new("BirthDate", "生年月日", FieldKind.Date) { Required = true },
            new("Gender", "性別", FieldKind.Choice) { Required = true, Choices = ["男", "女"] },
            new("Address", "住所", FieldKind.Text) { MaxLength = 200 },
            new("Phone", "電話番号", FieldKind.Text) { MaxLength = 20 },
            new("InsurerNo", "保険者番号(6桁)", FieldKind.Text) { Required = true, MaxLength = 6 },
            new("InsuredNo", "被保険者番号(10桁)", FieldKind.Text) { Required = true, MaxLength = 10 },
            new("CareLevel", "要介護状態区分", FieldKind.Lookup) { Required = true, LookupSql = CareLevelLookup },
            new("CertStart", "認定有効期間 開始", FieldKind.Date) { Required = true },
            new("CertEnd", "認定有効期間 終了", FieldKind.Date) { Required = true },
            new("CopayRate", "利用者負担割合(1〜3)", FieldKind.Int) { Required = true, Default = () => 1 },
            new("CopayCertEnd", "負担割合証 有効期限", FieldKind.Date) { Hint = "空欄なら次の7/31" },
            new("CareManagerOffice", "居宅介護支援事業所", FieldKind.Text) { MaxLength = 100 },
            new("CareManagerName", "担当介護支援専門員", FieldKind.Text) { MaxLength = 50 },
            new("EmergencyContact", "緊急連絡先", FieldKind.Text) { MaxLength = 200 },
            new("Status", "状態", FieldKind.Choice) { Required = true, Choices = ["利用中", "入院中", "休止", "終了"], Default = () => "利用中" },
            new("StartDate", "利用開始日", FieldKind.Date) { Required = true, Default = Today },
            new("EndDate", "利用終了日", FieldKind.Date),
            new("Notes", "備考(既往歴・留意事項)", FieldKind.Memo) { MaxLength = 1000 },
        ],
        BeforeSave = (v, _) =>
        {
            if (v["CopayCertEnd"] == null) v["CopayCertEnd"] = Validators.CopayCertEnd(DateTime.Today);
        },
        Validate = (v, _, r) =>
        {
            if (!Validators.IsInsurerNo(v["InsurerNo"] as string)) r.Errors.Add("保険者番号は数字6桁です。");
            if (!Validators.IsInsuredNo(v["InsuredNo"] as string)) r.Errors.Add("被保険者番号は数字10桁です。");
            if (v["CopayRate"] is int c && (c < 1 || c > 3)) r.Errors.Add("利用者負担割合は1〜3割です。");
            if (v["CertStart"] is DateTime s && v["CertEnd"] is DateTime e)
            {
                if (e < s) r.Errors.Add("認定有効期間の終了が開始より前です。");
                // 有効期間の上限は更新認定で48か月(介護保険法施行規則 第41条等)。月末までの期間で判定。
                var months = (e.Year - s.Year) * 12 + e.Month - s.Month + 1;
                if (months > 48) r.Errors.Add("認定有効期間は最長48か月です(更新認定の上限)。");
            }
            if (v["BirthDate"] is DateTime b)
            {
                var cat = Validators.InsuredCategory(b, DateTime.Today);
                if (cat == "対象外") r.Errors.Add("40歳未満は介護保険の被保険者ではありません。");
                if (cat == "第2号") r.Warnings.Add("第2号被保険者(40〜64歳)です。特定疾病による認定であることを確認してください。");
            }
            if (v["Status"] as string == "終了" && v["EndDate"] == null) r.Errors.Add("状態が終了の場合は利用終了日を入力してください。");
        },
    };

    public static readonly EntityDef Contract = new()
    {
        Key = "contract", Title = "契約・重要事項説明", Group = "利用者", Table = "T_Contract", KeyColumn = "ContractId", Sensitive = true,
        Description = "運営基準により、サービス提供開始前に重要事項を記した文書を交付して説明し、利用申込者の同意を得る。",
        ListSql = """
            SELECT k.ContractId AS ID, c.ClientCode AS 利用者コード, c.Name AS 利用者, o.Name AS 事業所, k.ImportantExplainedOn AS 重要事項説明日,
                   k.ContractDate AS 契約日, k.SignedBy AS 署名者, k.Relation AS 続柄, CASE k.PrivacyConsent WHEN 1 THEN N'同意' ELSE N'未' END AS 個人情報同意, k.EndDate AS 契約終了日
            FROM dbo.T_Contract k JOIN dbo.T_Client c ON c.ClientId = k.ClientId JOIN dbo.M_Office o ON o.OfficeId = k.OfficeId ORDER BY k.ContractDate DESC
            """,
        Fields =
        [
            new("ClientId", "利用者", FieldKind.Lookup) { Required = true, LookupSql = ClientLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("ImportantExplainedOn", "重要事項説明日", FieldKind.Date) { Required = true, Default = Today },
            new("ContractDate", "契約日", FieldKind.Date) { Required = true, Default = Today },
            new("SignedBy", "署名者", FieldKind.Text) { Required = true, MaxLength = 50 },
            new("Relation", "続柄(代理人の場合)", FieldKind.Text) { MaxLength = 20 },
            new("PrivacyConsent", "個人情報の使用に同意", FieldKind.Bool),
            new("EndDate", "契約終了日", FieldKind.Date),
            new("EndReason", "終了理由", FieldKind.Text) { MaxLength = 200 },
        ],
        Validate = (v, _, r) =>
        {
            if (v["ContractDate"] is DateTime c && v["ImportantExplainedOn"] is DateTime e && e > c)
                r.Errors.Add("重要事項の説明は契約(サービス提供開始)より前に行う必要があります。");
            if (v["PrivacyConsent"] is not true)
                r.Warnings.Add("サービス担当者会議等で個人情報を用いるには、利用者(家族の情報は家族)の文書による同意が必要です。");
        },
    };

    public static readonly EntityDef CarePlan = new()
    {
        Key = "careplan", Title = "ケアプラン・個別サービス計画", Group = "計画・記録", Table = "T_CarePlan", KeyColumn = "PlanId", Sensitive = true,
        Description = "計画は利用者・家族に説明して文書で同意を得て交付する。確定にするには説明日・同意日・交付日が必要。",
        ListSql = """
            SELECT p.PlanId AS ID, c.Name AS 利用者, o.Name AS 事業所, p.PlanType AS 計画種別, p.CreatedOn AS 作成日,
                   p.PeriodStart AS 期間開始, p.PeriodEnd AS 期間終了, p.ConsentOn AS 同意日, p.DeliveredOn AS 交付日, p.Status AS 状態, s.Name AS 作成者
            FROM dbo.T_CarePlan p JOIN dbo.T_Client c ON c.ClientId = p.ClientId JOIN dbo.M_Office o ON o.OfficeId = p.OfficeId
            LEFT JOIN dbo.M_Staff s ON s.StaffId = p.StaffId ORDER BY p.PeriodEnd DESC
            """,
        Fields =
        [
            new("ClientId", "利用者", FieldKind.Lookup) { Required = true, LookupSql = ClientLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("PlanType", "計画種別", FieldKind.Choice) { Required = true, Choices = ["居宅サービス計画", "施設サービス計画", "訪問介護計画", "通所介護計画", "短期入所生活介護計画", "認知症対応型共同生活介護計画", "介護予防サービス計画"] },
            new("StaffId", "作成者", FieldKind.Lookup) { LookupSql = StaffLookup },
            new("CreatedOn", "作成日", FieldKind.Date) { Required = true, Default = Today },
            new("PeriodStart", "計画期間 開始", FieldKind.Date) { Required = true, Default = Today },
            new("PeriodEnd", "計画期間 終了", FieldKind.Date) { Required = true, Default = () => DateTime.Today.AddMonths(6).AddDays(-1) },
            new("Needs", "生活全般の解決すべき課題(ニーズ)", FieldKind.Memo) { MaxLength = 1000 },
            new("LongTermGoal", "長期目標", FieldKind.Memo) { MaxLength = 500 },
            new("ShortTermGoal", "短期目標", FieldKind.Memo) { MaxLength = 500 },
            new("ServiceContent", "サービス内容", FieldKind.Memo) { MaxLength = 1000 },
            new("MeetingOn", "サービス担当者会議", FieldKind.Date),
            new("ExplainedOn", "利用者・家族への説明日", FieldKind.Date),
            new("ConsentOn", "同意日", FieldKind.Date),
            new("DeliveredOn", "交付日", FieldKind.Date),
            new("Status", "状態", FieldKind.Choice) { Required = true, Choices = ["原案", "確定", "終了"], Default = () => "原案" },
        ],
        Validate = (v, _, r) =>
        {
            if (v["PeriodStart"] is DateTime s && v["PeriodEnd"] is DateTime e && e < s) r.Errors.Add("計画期間の終了が開始より前です。");
            if (v["Status"] as string == "確定")
            {
                if (v["ExplainedOn"] == null || v["ConsentOn"] == null || v["DeliveredOn"] == null)
                    r.Errors.Add("確定にするには説明日・同意日・交付日をすべて入力してください(計画の説明・同意・交付は運営基準上の義務)。");
                if (v["PlanType"] as string == "居宅サービス計画" && v["MeetingOn"] == null)
                    r.Warnings.Add("居宅サービス計画の原案はサービス担当者会議で専門的意見を聴取するのが原則です。");
            }
            if (v["ConsentOn"] is DateTime c && v["ExplainedOn"] is DateTime x && c < x) r.Errors.Add("同意日が説明日より前です。");
        },
    };

    public static readonly EntityDef Monitoring = new()
    {
        Key = "monitoring", Title = "モニタリング", Group = "計画・記録", Table = "T_Monitoring", KeyColumn = "MonitoringId", Sensitive = true,
        Description = "居宅介護支援は少なくとも1月に1回モニタリングし結果を記録する。居宅訪問は原則毎月、一定の要件でテレビ電話を使う場合も2月に1回は居宅訪問(令和6年度改定)。",
        ListSql = """
            SELECT m.MonitoringId AS ID, c.Name AS 利用者, o.Name AS 事業所, m.MonitoredOn AS 実施日, m.Method AS 方法,
                   s.Name AS 担当, CASE m.NeedsReview WHEN 1 THEN N'要' ELSE N'' END AS 計画見直し, LEFT(m.Content, 60) AS 内容
            FROM dbo.T_Monitoring m JOIN dbo.T_Client c ON c.ClientId = m.ClientId JOIN dbo.M_Office o ON o.OfficeId = m.OfficeId
            LEFT JOIN dbo.M_Staff s ON s.StaffId = m.StaffId ORDER BY m.MonitoredOn DESC
            """,
        Fields =
        [
            new("ClientId", "利用者", FieldKind.Lookup) { Required = true, LookupSql = ClientLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("PlanId", "対象計画", FieldKind.Lookup) { LookupSql = PlanLookup },
            new("StaffId", "担当者", FieldKind.Lookup) { LookupSql = StaffLookup },
            new("MonitoredOn", "実施日", FieldKind.Date) { Required = true, Default = Today },
            new("Method", "方法", FieldKind.Choice) { Required = true, Choices = ["居宅訪問", "テレビ電話", "事業所内"], Default = () => "居宅訪問" },
            new("GoalStatus", "目標の達成状況", FieldKind.Memo) { MaxLength = 500 },
            new("Content", "内容", FieldKind.Memo) { MaxLength = 1000 },
            new("NeedsReview", "計画の見直しが必要", FieldKind.Bool),
        ],
        Validate = (v, db, r) =>
        {
            if (v["MonitoredOn"] is DateTime d && d > DateTime.Today) r.Errors.Add("未来日のモニタリングは記録できません。");
            if (v["Method"] as string == "テレビ電話" && v["ClientId"] is int cid && v["MonitoredOn"] is DateTime md)
            {
                var prev = db.Scalar("""
                    SELECT MAX(MonitoredOn) FROM dbo.T_Monitoring
                    WHERE ClientId = @c AND Method = N'居宅訪問' AND MonitoredOn < @d
                    """, ("c", cid), ("d", md));
                var lastVisit = prev as DateTime?;
                var prevMonth = new DateTime(md.Year, md.Month, 1).AddMonths(-1);
                if (lastVisit == null || lastVisit < prevMonth)
                    r.Errors.Add("テレビ電話によるモニタリングは、前月に居宅訪問している場合に限ります(少なくとも2月に1回は居宅訪問)。");
                r.Warnings.Add("テレビ電話の利用には、利用者の同意とサービス担当者会議での主治医等の合意が必要です。");
            }
        },
    };

    public static readonly EntityDef ServiceRecord = new()
    {
        Key = "record", Title = "サービス提供記録", Group = "計画・記録", Table = "T_ServiceRecord", KeyColumn = "RecordId", Sensitive = true,
        Description = "提供日・内容・単位数を記録する(運営基準の「提供した具体的なサービスの内容等の記録」)。月次の請求計算はこの実績から行う。",
        ListSql = """
            SELECT r.RecordId AS ID, r.ServiceDate AS 提供日, CONVERT(NVARCHAR(5), r.StartTime, 108) AS 開始, CONVERT(NVARCHAR(5), r.EndTime, 108) AS 終了,
                   c.Name AS 利用者, o.Name AS 事業所, sc.ServiceTypeCode + sc.ItemCode AS サービスコード, sc.Name AS サービス内容,
                   r.Quantity AS 回数, sc.Units * r.Quantity AS 単位数, s.Name AS 担当, r.Temperature AS 体温,
                   CASE WHEN r.BpHigh IS NULL THEN N'' ELSE CAST(r.BpHigh AS NVARCHAR) + N'/' + CAST(r.BpLow AS NVARCHAR) END AS 血圧, LEFT(r.Content, 50) AS 記録
            FROM dbo.T_ServiceRecord r JOIN dbo.T_Client c ON c.ClientId = r.ClientId JOIN dbo.M_Office o ON o.OfficeId = r.OfficeId
            JOIN dbo.M_ServiceCode sc ON sc.ServiceCodeId = r.ServiceCodeId LEFT JOIN dbo.M_Staff s ON s.StaffId = r.StaffId
            WHERE r.ServiceDate >= DATEADD(MONTH, -3, CAST(GETDATE() AS DATE))
            ORDER BY r.ServiceDate DESC, r.StartTime DESC
            """,
        Fields =
        [
            new("ClientId", "利用者", FieldKind.Lookup) { Required = true, LookupSql = ClientLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("ServiceDate", "提供日", FieldKind.Date) { Required = true, Default = Today },
            new("StartTime", "開始時刻", FieldKind.Time),
            new("EndTime", "終了時刻", FieldKind.Time),
            new("ServiceCodeId", "サービスコード", FieldKind.Lookup) { Required = true, LookupSql = ServiceCodeLookup },
            new("Quantity", "回数/日数", FieldKind.Int) { Required = true, Default = () => 1 },
            new("StaffId", "担当職員", FieldKind.Lookup) { LookupSql = StaffLookup },
            new("Temperature", "体温", FieldKind.Decimal),
            new("BpHigh", "血圧(上)", FieldKind.Int),
            new("BpLow", "血圧(下)", FieldKind.Int),
            new("Content", "提供内容・利用者の心身の状況", FieldKind.Memo) { MaxLength = 1000 },
        ],
        Validate = (v, db, r) => ServiceRecordRules.Check(v, db, r),
    };

    public static readonly EntityDef Incident = new()
    {
        Key = "incident", Title = "事故・ヒヤリハット・虐待疑い", Group = "リスク管理", Table = "T_Incident", KeyColumn = "IncidentId", Sensitive = true,
        Description = "事故が発生した場合は市町村・家族・居宅介護支援事業者等へ連絡し、状況と処置を記録する。死亡事故と医師の診断で治療を要した事故は市町村報告の対象(第一報は遅くとも5日以内が目安)。虐待を受けたと思われる高齢者を発見した場合は市町村へ通報する義務がある(高齢者虐待防止法)。",
        ListSql = """
            SELECT i.IncidentId AS ID, i.OccurredAt AS 発生日時, o.Name AS 事業所, c.Name AS 利用者, i.Kind AS 区分, i.Category AS 種類,
                   i.Severity AS 程度, CASE i.MunicipalityRequired WHEN 1 THEN N'対象' ELSE N'' END AS 市町村報告, i.FirstReportOn AS 第一報,
                   i.FinalReportOn AS 最終報告, i.Status AS 状態, LEFT(i.Description, 50) AS 概要
            FROM dbo.T_Incident i JOIN dbo.M_Office o ON o.OfficeId = i.OfficeId LEFT JOIN dbo.T_Client c ON c.ClientId = i.ClientId
            ORDER BY i.OccurredAt DESC
            """,
        Fields =
        [
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("ClientId", "利用者", FieldKind.Lookup) { LookupSql = ClientLookup },
            new("Kind", "区分", FieldKind.Choice) { Required = true, Choices = ["事故", "ヒヤリハット", "虐待疑い", "感染症"], Default = () => "事故" },
            new("Category", "種類", FieldKind.Choice) { Required = true, Choices = ["転倒", "転落", "誤嚥・窒息", "誤薬・与薬もれ", "異食", "離設・行方不明", "不明な外傷", "褥瘡", "食中毒・感染症", "身体的虐待", "心理的虐待", "介護等放棄", "経済的虐待", "性的虐待", "その他"] },
            new("OccurredAt", "発生日時", FieldKind.DateTime) { Required = true, Default = () => DateTime.Now },
            new("Place", "発生場所", FieldKind.Text) { MaxLength = 100 },
            new("Severity", "程度", FieldKind.Choice) { Required = true, Choices = ["なし", "軽度(処置のみ)", "受診(治療なし)", "受診(治療あり)", "入院", "死亡"], Default = () => "なし", Hint = "死亡・医師の診断で治療が必要な事故は市町村報告の対象" },
            new("Description", "発生状況", FieldKind.Memo) { Required = true, MaxLength = 2000 },
            new("ImmediateAction", "対応・処置", FieldKind.Memo) { MaxLength = 1000 },
            new("FamilyNotifiedAt", "家族への連絡日時", FieldKind.DateTime),
            new("MunicipalityRequired", "市町村報告(通報)対象", FieldKind.Bool),
            new("FirstReportOn", "市町村への第一報", FieldKind.Date),
            new("FinalReportOn", "最終報告", FieldKind.Date),
            new("Cause", "原因分析", FieldKind.Memo) { MaxLength = 1000 },
            new("Prevention", "再発防止策", FieldKind.Memo) { MaxLength = 1000 },
            new("ReportedBy", "報告者", FieldKind.Lookup) { LookupSql = StaffLookup },
            new("Status", "状態", FieldKind.Choice) { Required = true, Choices = ["対応中", "完了"], Default = () => "対応中" },
        ],
        BeforeSave = (v, _) =>
        {
            // 死亡事故・医師の診断で治療を要した事故と、虐待疑い(通報義務)は市町村報告の対象にする
            if (v["Severity"] is "受診(治療あり)" or "入院" or "死亡" || v["Kind"] as string == "虐待疑い")
                v["MunicipalityRequired"] = true;
        },
        Validate = (v, _, r) =>
        {
            if (v["Kind"] as string == "事故" && v["ClientId"] != null && v["FamilyNotifiedAt"] == null)
                r.Warnings.Add("事故発生時は家族へ速やかに連絡し、その日時を記録してください。");
            if (v["Status"] as string == "完了")
            {
                if (v["MunicipalityRequired"] is true && v["FinalReportOn"] == null)
                    r.Errors.Add("市町村報告の対象は、最終報告日を入力してから完了にしてください。");
                if (v["Kind"] as string is "事故" or "ヒヤリハット" && string.IsNullOrWhiteSpace(v["Prevention"] as string))
                    r.Errors.Add("再発防止策を入力してから完了にしてください。");
            }
            if (v["FirstReportOn"] is DateTime f && v["OccurredAt"] is DateTime o && f < o.Date) r.Errors.Add("第一報が発生日より前です。");
        },
    };

    public static readonly EntityDef Complaint = new()
    {
        Key = "complaint", Title = "苦情", Group = "リスク管理", Table = "T_Complaint", KeyColumn = "ComplaintId", Sensitive = true,
        Description = "苦情を受け付けた場合は内容等を記録する。市町村・国保連の調査や指導助言にも協力し、求めがあれば改善内容を報告する。",
        ListSql = """
            SELECT k.ComplaintId AS ID, k.ReceivedOn AS 受付日, o.Name AS 事業所, c.Name AS 利用者, k.Channel AS 申出元,
                   LEFT(k.Content, 60) AS 内容, k.ResolvedOn AS 解決日, s.Name AS 対応者
            FROM dbo.T_Complaint k JOIN dbo.M_Office o ON o.OfficeId = k.OfficeId LEFT JOIN dbo.T_Client c ON c.ClientId = k.ClientId
            LEFT JOIN dbo.M_Staff s ON s.StaffId = k.StaffId ORDER BY k.ReceivedOn DESC
            """,
        Fields =
        [
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("ClientId", "利用者", FieldKind.Lookup) { LookupSql = ClientLookup },
            new("ReceivedOn", "受付日", FieldKind.Date) { Required = true, Default = Today },
            new("Channel", "申出元", FieldKind.Choice) { Required = true, Choices = ["本人", "家族", "市町村", "国保連", "居宅介護支援事業所", "その他"] },
            new("Content", "苦情の内容", FieldKind.Memo) { Required = true, MaxLength = 2000 },
            new("Response", "対応内容", FieldKind.Memo) { MaxLength = 2000 },
            new("ResolvedOn", "解決日", FieldKind.Date),
            new("StaffId", "対応者", FieldKind.Lookup) { LookupSql = StaffLookup },
        ],
        Validate = (v, _, r) =>
        {
            if (v["ResolvedOn"] != null && string.IsNullOrWhiteSpace(v["Response"] as string)) r.Errors.Add("解決日を入れる場合は対応内容を記録してください。");
        },
    };

    public static readonly EntityDef Restraint = new()
    {
        Key = "restraint", Title = "身体的拘束等の記録", Group = "リスク管理", Table = "T_Restraint", KeyColumn = "RestraintId", Sensitive = true,
        Description = "身体的拘束等は原則禁止。「切迫性・非代替性・一時性」の三要件をすべて満たす緊急やむを得ない場合に限り、態様・時間・心身の状況・理由を記録する。令和6年度改定で訪問・通所系にも記録義務。",
        ListSql = """
            SELECT r.RestraintId AS ID, c.Name AS 利用者, o.Name AS 事業所, r.Method AS 態様, r.StartAt AS 開始, r.PlannedEndAt AS 解除予定,
                   r.EndAt AS 解除, r.NextReviewOn AS 次回検討日, r.FamilyExplainedOn AS 家族説明日, LEFT(r.Reason, 40) AS 理由
            FROM dbo.T_Restraint r JOIN dbo.T_Client c ON c.ClientId = r.ClientId JOIN dbo.M_Office o ON o.OfficeId = r.OfficeId
            ORDER BY CASE WHEN r.EndAt IS NULL THEN 0 ELSE 1 END, r.StartAt DESC
            """,
        Fields =
        [
            new("ClientId", "利用者", FieldKind.Lookup) { Required = true, LookupSql = ClientLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("Method", "態様(具体的な方法)", FieldKind.Text) { Required = true, MaxLength = 200 },
            new("StartAt", "開始日時", FieldKind.DateTime) { Required = true, Default = () => DateTime.Now },
            new("PlannedEndAt", "解除予定日時", FieldKind.DateTime) { Required = true, Default = () => DateTime.Now.AddDays(1) },
            new("EndAt", "解除日時", FieldKind.DateTime),
            new("Urgency", "切迫性:本人または他の利用者の生命・身体が危険にさらされる可能性が著しく高い", FieldKind.Bool),
            new("NonAlternative", "非代替性:身体的拘束等以外に代替する介護方法がない", FieldKind.Bool),
            new("Temporary", "一時性:身体的拘束等が一時的なものである", FieldKind.Bool),
            new("Reason", "緊急やむを得ない理由", FieldKind.Memo) { Required = true, MaxLength = 1000 },
            new("MentalPhysical", "その際の心身の状況", FieldKind.Memo) { MaxLength = 1000 },
            new("DecidedBy", "判断した体制(委員会・参加者)", FieldKind.Text) { Required = true, MaxLength = 200 },
            new("FamilyExplainedOn", "本人・家族への説明日", FieldKind.Date),
            new("NextReviewOn", "次回の再検討日", FieldKind.Date) { Required = true, Default = () => DateTime.Today.AddDays(7) },
        ],
        Validate = (v, _, r) =>
        {
            if (v["Urgency"] is not true || v["NonAlternative"] is not true || v["Temporary"] is not true)
                r.Errors.Add("三要件(切迫性・非代替性・一時性)をすべて満たさない身体的拘束等は行えません。");
            if (v["PlannedEndAt"] is DateTime p && v["StartAt"] is DateTime s && p <= s) r.Errors.Add("解除予定は開始より後にしてください。");
            if (v["EndAt"] is DateTime e && v["StartAt"] is DateTime s2 && e < s2) r.Errors.Add("解除日時が開始より前です。");
            if (v["FamilyExplainedOn"] == null) r.Warnings.Add("本人・家族への説明(できる限り詳細に)を行い、説明日を記録してください。");
        },
    };

    public static readonly EntityDef Committee = new()
    {
        Key = "committee", Title = "委員会の開催記録", Group = "運営基準", Table = "T_Committee", KeyColumn = "CommitteeId",
        Description = "虐待防止・身体拘束適正化・感染対策などの委員会。テレビ電話装置等での開催も可。結果は従業者に周知する。開催間隔は「運営基準ルール」で管理。",
        ListSql = """
            SELECT k.CommitteeId AS ID, o.Name AS 事業所, k.Subject AS 委員会, k.HeldOn AS 開催日, CASE k.Online WHEN 1 THEN N'オンライン' ELSE N'対面' END AS 形式,
                   k.Attendees AS 出席者, k.SharedOn AS 周知日, LEFT(k.Minutes, 50) AS 議事
            FROM dbo.T_Committee k JOIN dbo.M_Office o ON o.OfficeId = k.OfficeId ORDER BY k.HeldOn DESC
            """,
        Fields =
        [
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("Subject", "委員会", FieldKind.Choice) { Required = true, Choices = CommitteeSubjects },
            new("HeldOn", "開催日", FieldKind.Date) { Required = true, Default = Today },
            new("Online", "テレビ電話装置等で開催", FieldKind.Bool),
            new("Attendees", "出席者", FieldKind.Text) { MaxLength = 500 },
            new("Minutes", "議事・結論", FieldKind.Memo) { MaxLength = 2000 },
            new("SharedOn", "従業者への周知日", FieldKind.Date),
        ],
        Validate = (v, _, r) =>
        {
            if (v["SharedOn"] == null) r.Warnings.Add("委員会の結果は従業者に周知徹底する必要があります。周知日を記録してください。");
        },
    };

    public static readonly EntityDef Training = new()
    {
        Key = "training", Title = "研修・訓練の実施記録", Group = "運営基準", Table = "T_Training", KeyColumn = "TrainingId",
        Description = "虐待防止・身体拘束適正化・感染症・BCPの研修と、感染症・BCPの訓練(シミュレーション)。必要回数は「運営基準ルール」で管理。",
        ListSql = """
            SELECT t.TrainingId AS ID, o.Name AS 事業所, t.Kind AS 区分, t.Subject AS テーマ, t.HeldOn AS 実施日, t.Title AS 名称, t.Participants AS 参加人数
            FROM dbo.T_Training t JOIN dbo.M_Office o ON o.OfficeId = t.OfficeId ORDER BY t.HeldOn DESC
            """,
        Fields =
        [
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("Kind", "区分", FieldKind.Choice) { Required = true, Choices = ["研修", "訓練"], Default = () => "研修" },
            new("Subject", "テーマ", FieldKind.Choice) { Required = true, Choices = TrainingSubjects },
            new("HeldOn", "実施日", FieldKind.Date) { Required = true, Default = Today },
            new("Title", "名称", FieldKind.Text) { Required = true, MaxLength = 200 },
            new("Participants", "参加人数", FieldKind.Int) { Default = () => 0 },
            new("Content", "内容", FieldKind.Memo) { MaxLength = 2000 },
        ],
        Validate = (v, _, r) =>
        {
            if (v["Kind"] as string == "訓練" && v["Subject"] as string is not ("感染症" or "BCP" or "その他"))
                r.Warnings.Add("訓練(シミュレーション)の義務があるのは感染症とBCP(業務継続)です。");
        },
    };

    public static readonly EntityDef Guideline = new()
    {
        Key = "guideline", Title = "指針・計画の整備", Group = "運営基準", Table = "T_Guideline", KeyColumn = "GuidelineId",
        Description = "虐待防止のための指針、身体拘束適正化の指針、感染対策の指針、業務継続計画(感染症・自然災害)。BCP未策定は業務継続計画未策定減算の対象。",
        ListSql = """
            SELECT g.GuidelineId AS ID, o.Name AS 事業所, g.Subject AS 指針・計画, g.EstablishedOn AS 策定日, g.ReviewedOn AS 最終見直し日, g.Responsible AS 担当者, g.Notes AS 備考
            FROM dbo.T_Guideline g JOIN dbo.M_Office o ON o.OfficeId = g.OfficeId ORDER BY o.OfficeNo, g.Subject
            """,
        Fields =
        [
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("Subject", "指針・計画", FieldKind.Choice) { Required = true, Choices = GuidelineSubjects },
            new("EstablishedOn", "策定日", FieldKind.Date) { Required = true, Default = Today },
            new("ReviewedOn", "最終見直し日", FieldKind.Date),
            new("Responsible", "担当者", FieldKind.Text) { MaxLength = 50 },
            new("Notes", "備考", FieldKind.Text) { MaxLength = 500 },
        ],
    };

    public static readonly EntityDef Shift = new()
    {
        Key = "shift", Title = "勤務実績", Group = "職員", Table = "T_Shift", KeyColumn = "ShiftId",
        Description = "日々の勤務時間。兼務の場合は従事した職種ごとに分けて入力する。常勤換算・人員基準チェックと給与システム連携CSVの元データ。",
        ListSql = """
            SELECT h.ShiftId AS ID, h.WorkDate AS 勤務日, s.StaffCode AS 職員コード, s.Name AS 氏名, o.Name AS 事業所, h.JobRole AS 従事職種, h.Hours AS 時間
            FROM dbo.T_Shift h JOIN dbo.M_Staff s ON s.StaffId = h.StaffId JOIN dbo.M_Office o ON o.OfficeId = h.OfficeId
            WHERE h.WorkDate >= DATEADD(MONTH, -2, CAST(GETDATE() AS DATE))
            ORDER BY h.WorkDate DESC, s.StaffCode
            """,
        Fields =
        [
            new("StaffId", "職員", FieldKind.Lookup) { Required = true, LookupSql = StaffLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("WorkDate", "勤務日", FieldKind.Date) { Required = true, Default = Today },
            new("JobRole", "従事職種", FieldKind.Choice) { Required = true, Choices = JobRoles },
            new("Hours", "勤務時間", FieldKind.Decimal) { Required = true, Default = () => 8m },
        ],
        Validate = (v, _, r) =>
        {
            if (v["Hours"] is decimal h && (h <= 0 || h > 24)) r.Errors.Add("勤務時間は0より大きく24以下で入力してください。");
        },
    };

    public static readonly EntityDef Life = new()
    {
        Key = "life", Title = "LIFEデータ提出", Group = "計画・記録", Table = "T_LifeSubmission", KeyColumn = "SubmissionId",
        Description = "科学的介護推進体制加算などは、利用者ごとのデータを少なくとも3月に1回LIFEへ提出する(令和6年度改定で頻度を統一)。",
        ListSql = """
            SELECT l.SubmissionId AS ID, c.Name AS 利用者, o.Name AS 事業所, l.AddOnName AS 加算, l.AssessedOn AS 評価日, l.SubmittedOn AS 提出日
            FROM dbo.T_LifeSubmission l JOIN dbo.T_Client c ON c.ClientId = l.ClientId JOIN dbo.M_Office o ON o.OfficeId = l.OfficeId ORDER BY l.SubmittedOn DESC
            """,
        Fields =
        [
            new("ClientId", "利用者", FieldKind.Lookup) { Required = true, LookupSql = ClientLookup },
            new("OfficeId", "事業所", FieldKind.Lookup) { Required = true, LookupSql = OfficeLookup },
            new("AddOnName", "加算", FieldKind.Choice) { Required = true, Choices = ["科学的介護推進体制加算", "ADL維持等加算", "個別機能訓練加算(Ⅱ)", "口腔・栄養", "褥瘡マネジメント加算", "排せつ支援加算"], Default = () => "科学的介護推進体制加算" },
            new("AssessedOn", "評価日", FieldKind.Date) { Required = true, Default = Today },
            new("SubmittedOn", "提出日", FieldKind.Date) { Required = true, Default = Today },
        ],
        Validate = (v, _, r) =>
        {
            if (v["SubmittedOn"] is DateTime s && v["AssessedOn"] is DateTime a && s < a) r.Errors.Add("提出日が評価日より前です。");
        },
    };

    /* ---------- 制度マスタ ---------- */

    public static readonly EntityDef ServiceType = new()
    {
        Key = "servicetype", Title = "サービス種類", Group = "制度マスタ", Table = "M_ServiceType", KeyColumn = "ServiceTypeCode",
        KeyIsIdentity = false, EditRole = Roles.Admin, AllowDelete = false,
        Description = "人件費割合は地域区分単価の選択に使う。頻度区分は委員会・研修・訓練の必要回数(施設系/居宅系)の判定に使う。",
        ListSql = """
            SELECT ServiceTypeCode AS ID, ServiceTypeCode AS コード, Name AS サービス種類, Category AS 区分, CAST(LaborRatio AS NVARCHAR) + N'%' AS 人件費割合,
                   CASE LimitApplies WHEN 1 THEN N'対象' ELSE N'対象外' END AS 支給限度額, CASE CopayApplies WHEN 1 THEN N'あり' ELSE N'なし' END AS 利用者負担,
                   ComplianceGroup AS 運営基準の頻度区分
            FROM dbo.M_ServiceType ORDER BY ServiceTypeCode
            """,
        Fields =
        [
            new("ServiceTypeCode", "サービス種類コード", FieldKind.Text) { Required = true, MaxLength = 2, KeyOnInsertOnly = true },
            new("Name", "名称", FieldKind.Text) { Required = true, MaxLength = 50 },
            new("Category", "区分", FieldKind.Choice) { Required = true, Choices = ["居宅", "施設", "居住系", "支援"] },
            new("LaborRatio", "人件費割合(70/55/45)", FieldKind.Int) { Required = true },
            new("LimitApplies", "区分支給限度基準額の対象", FieldKind.Bool),
            new("CopayApplies", "利用者負担あり", FieldKind.Bool),
            new("ComplianceGroup", "運営基準の頻度区分", FieldKind.Choice) { Required = true, Choices = ["施設", "居宅"] },
        ],
        Validate = (v, _, r) =>
        {
            if (v["LaborRatio"] is int l && l is not (70 or 55 or 45)) r.Errors.Add("人件費割合は70・55・45のいずれかです。");
        },
    };

    public static readonly EntityDef TreatmentRate = new()
    {
        Key = "treatmentrate", Title = "処遇改善加算率", Group = "制度マスタ", Table = "M_TreatmentRate", KeyColumn = "TreatmentRateId", EditRole = Roles.Admin,
        Description = "介護職員等処遇改善加算の加算率を適用開始月ごとに保持する(令和6年6月の一本化、令和8年6月の期中改定)。加算は区分支給限度基準額の対象外。",
        ListSql = """
            SELECT r.TreatmentRateId AS ID, t.Name AS サービス種類, r.Grade AS 区分, r.EffectiveFrom AS 適用開始月, r.Rate AS 加算率
            FROM dbo.M_TreatmentRate r JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = r.ServiceTypeCode ORDER BY r.ServiceTypeCode, r.EffectiveFrom DESC, r.Grade
            """,
        Fields =
        [
            new("ServiceTypeCode", "サービス種類", FieldKind.Lookup) { Required = true, LookupSql = ServiceTypeLookup },
            new("Grade", "区分", FieldKind.Choice) { Required = true, Choices = TreatmentRates.Grades.Skip(1).ToArray() },
            new("EffectiveFrom", "適用開始月(yyyyMM)", FieldKind.Text) { Required = true, MaxLength = 6 },
            new("Rate", "加算率(例 0.245)", FieldKind.Decimal) { Required = true },
        ],
        Validate = (v, _, r) =>
        {
            if (v["EffectiveFrom"] is string m && !System.Text.RegularExpressions.Regex.IsMatch(m, @"^20\d{2}(0[1-9]|1[0-2])$")) r.Errors.Add("適用開始月は yyyyMM 形式です。");
            if (v["Rate"] is decimal d && (d < 0 || d >= 1)) r.Errors.Add("加算率は0以上1未満の小数で入力してください(24.5% → 0.245)。");
        },
    };

    public static readonly EntityDef RetentionRule = new()
    {
        Key = "retentionrule", Title = "記録保存ルール(指定権者別)", Group = "制度マスタ", Table = "M_RetentionRule", KeyColumn = "Municipality",
        KeyIsIdentity = false, EditRole = Roles.Admin,
        Description = "記録の保存期間は省令では完結の日から2年だが、指定権者の基準条例で年数・起算日が異なる(例:東京都は契約終了日から2年、横浜市・大阪市・川崎市は5年)。事業所マスタの「指定権者」と同じ名称で登録する。",
        ListSql = "SELECT Municipality AS ID, Municipality AS 指定権者, Years AS 保存年数, StartBasis AS 起算日, Basis AS 根拠 FROM dbo.M_RetentionRule ORDER BY CASE WHEN Municipality LIKE N'(%' THEN 0 ELSE 1 END, Municipality",
        Fields =
        [
            new("Municipality", "指定権者", FieldKind.Text) { Required = true, MaxLength = 50, KeyOnInsertOnly = true },
            new("Years", "保存年数", FieldKind.Int) { Required = true },
            new("StartBasis", "起算日", FieldKind.Choice) { Required = true, Choices = ["完結の日", "契約終了日", "サービス提供日"] },
            new("Basis", "根拠", FieldKind.Text) { Required = true, MaxLength = 400 },
        ],
        Validate = (v, _, r) =>
        {
            if (v["Years"] is int y && y < 2) r.Errors.Add("省令の最低基準(2年)を下回る年数は設定できません。");
        },
    };

    public static readonly EntityDef ServiceCode = new()
    {
        Key = "servicecode", Title = "サービスコード(単位数表)", Group = "制度マスタ", Table = "M_ServiceCode", KeyColumn = "ServiceCodeId", EditRole = Roles.Admin,
        Description = "介護給付費単位数表の主要コード(抜粋)。要介護度ごとに単位が異なるものは要介護度を設定する。報酬改定時は旧コードを無効にして新コードを追加する。",
        ListSql = """
            SELECT sc.ServiceCodeId AS ID, sc.ServiceTypeCode + sc.ItemCode AS サービスコード, t.Name AS サービス種類, sc.Name AS 名称, sc.Units AS 単位数,
                   sc.UnitBasis AS 算定単位, sc.CareLevel AS 要介護度, CASE sc.IsActive WHEN 1 THEN N'有効' ELSE N'無効' END AS 状態
            FROM dbo.M_ServiceCode sc JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = sc.ServiceTypeCode ORDER BY sc.ServiceTypeCode, sc.ItemCode
            """,
        Fields =
        [
            new("ServiceTypeCode", "サービス種類", FieldKind.Lookup) { Required = true, LookupSql = ServiceTypeLookup },
            new("ItemCode", "サービス項目コード(4桁)", FieldKind.Text) { Required = true, MaxLength = 4 },
            new("Name", "名称", FieldKind.Text) { Required = true, MaxLength = 100 },
            new("Units", "単位数", FieldKind.Int) { Required = true },
            new("UnitBasis", "算定単位", FieldKind.Choice) { Required = true, Choices = ["回", "日", "月"] },
            new("CareLevel", "要介護度(限定する場合)", FieldKind.Lookup) { LookupSql = CareLevelLookup },
            new("IsActive", "有効", FieldKind.Bool) { Default = () => true },
        ],
    };

    public static readonly EntityDef CareLevel = new()
    {
        Key = "carelevel", Title = "区分支給限度基準額", Group = "制度マスタ", Table = "M_CareLevel", KeyColumn = "CareLevel",
        KeyIsIdentity = false, EditRole = Roles.Admin, AllowDelete = false,
        Description = "居宅サービスの1月あたりの支給限度(単位)。超えた分は全額利用者負担。",
        ListSql = "SELECT CareLevel AS ID, CareLevel AS 要介護状態区分, LimitUnits AS 支給限度単位数 FROM dbo.M_CareLevel ORDER BY SortNo",
        Fields =
        [
            new("CareLevel", "要介護状態区分", FieldKind.Text) { Required = true, MaxLength = 10, KeyOnInsertOnly = true },
            new("SortNo", "並び順", FieldKind.Int) { Required = true },
            new("LimitUnits", "支給限度単位数", FieldKind.Int) { Required = true },
        ],
    };

    public static readonly EntityDef AreaPrice = new()
    {
        Key = "areaprice", Title = "地域区分単価", Group = "制度マスタ", Table = "M_AreaUnitPrice", KeyColumn = "AreaPriceId",
        EditRole = Roles.Admin, AllowDelete = false, AllowInsert = false,
        Description = "1単位の単価。級地(事業所所在地)と人件費割合(サービス種類)の組合せで決まる。",
        ListSql = """
            SELECT AreaPriceId AS ID, CASE AreaGrade WHEN 8 THEN N'その他' ELSE CAST(AreaGrade AS NVARCHAR) + N'級地' END AS 級地,
                   CAST(LaborRatio AS NVARCHAR) + N'%' AS 人件費割合, UnitPrice AS 単価円
            FROM dbo.M_AreaUnitPrice ORDER BY LaborRatio DESC, AreaGrade
            """,
        Fields =
        [
            new("AreaGrade", "級地", FieldKind.Int) { ReadOnly = true },
            new("LaborRatio", "人件費割合", FieldKind.Int) { ReadOnly = true },
            new("UnitPrice", "単価(円)", FieldKind.Decimal) { Required = true },
        ],
    };

    public static readonly EntityDef StaffingRule = new()
    {
        Key = "staffingrule", Title = "人員基準", Group = "制度マスタ", Table = "M_StaffingRule", KeyColumn = "RuleId", EditRole = Roles.Admin,
        Description = "サービス種類ごとの職種別の最低員数(常勤換算)。主要なものの簡略版。自治体の基準条例で上乗せがある場合はここを修正する。",
        ListSql = """
            SELECT r.RuleId AS ID, t.Name AS サービス種類, r.JobRole AS 職種, r.Method AS 判定方法, r.MinFte AS 最低人数, r.ClientsPerStaff AS 利用者何人に1人, r.Basis AS 根拠
            FROM dbo.M_StaffingRule r JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = r.ServiceTypeCode ORDER BY r.ServiceTypeCode, r.RuleId
            """,
        Fields =
        [
            new("ServiceTypeCode", "サービス種類", FieldKind.Lookup) { Required = true, LookupSql = ServiceTypeLookup },
            new("JobRole", "職種(合算は + で連結)", FieldKind.Text) { Required = true, MaxLength = 30 },
            new("Method", "判定方法", FieldKind.Choice) { Required = true, Choices = ["常勤換算", "員数"], Default = () => "常勤換算", Hint = "員数=当月に従事した実人数(兼務を含む)" },
            new("MinFte", "最低人数", FieldKind.Decimal) { Required = true },
            new("ClientsPerStaff", "利用者◯人に1人", FieldKind.Decimal),
            new("Basis", "根拠", FieldKind.Text) { Required = true, MaxLength = 400 },
        ],
    };

    public static readonly EntityDef ComplianceRule = new()
    {
        Key = "compliancerule", Title = "運営基準ルール", Group = "制度マスタ", Table = "M_ComplianceRule", KeyColumn = "RuleCode",
        KeyIsIdentity = false, EditRole = Roles.Admin,
        Description = "委員会・研修・訓練・指針見直しの実施間隔。ダッシュボードの期限超過チェックに使う。自治体条例で上乗せがあればここを変更する。",
        ListSql = """
            SELECT RuleCode AS ID, Kind AS 種別, Subject AS テーマ, Category AS 対象, IntervalMonths AS 間隔月数, Penalty AS 未実施時, Basis AS 根拠
            FROM dbo.M_ComplianceRule ORDER BY Kind, Subject, Category
            """,
        Fields =
        [
            new("RuleCode", "ルールコード", FieldKind.Text) { Required = true, MaxLength = 30, KeyOnInsertOnly = true },
            new("Kind", "種別", FieldKind.Choice) { Required = true, Choices = ["委員会", "研修", "訓練", "指針"] },
            new("Subject", "テーマ", FieldKind.Text) { Required = true, MaxLength = 50 },
            new("Category", "対象", FieldKind.Choice) { Required = true, Choices = ["施設", "居宅", "全て"] },
            new("IntervalMonths", "間隔(月)", FieldKind.Int) { Required = true },
            new("Penalty", "未実施時の減算等", FieldKind.Text) { MaxLength = 200 },
            new("Basis", "根拠", FieldKind.Text) { Required = true, MaxLength = 400 },
        ],
    };

    public static readonly EntityDef Setting = new()
    {
        Key = "setting", Title = "システム設定", Group = "制度マスタ", Table = "M_Setting", KeyColumn = "SettingKey",
        KeyIsIdentity = false, EditRole = Roles.Admin, AllowDelete = false, AllowInsert = false,
        Description = "警告日数などの運用設定。記録の保存期間は「記録保存ルール(指定権者別)」で管理する。",
        ListSql = "SELECT SettingKey AS ID, SettingKey AS キー, SettingValue AS 値, Description AS 説明 FROM dbo.M_Setting ORDER BY SettingKey",
        Fields =
        [
            new("SettingKey", "キー", FieldKind.Text) { Required = true, KeyOnInsertOnly = true, ReadOnly = true },
            new("SettingValue", "値", FieldKind.Text) { Required = true, MaxLength = 400 },
            new("Description", "説明", FieldKind.Text) { ReadOnly = true },
        ],
    };

    public static readonly EntityDef AuditLog = new()
    {
        Key = "audit", Title = "操作ログ", Group = "管理", Table = "T_AuditLog", KeyColumn = "LogId",
        AllowInsert = false, AllowUpdate = false, AllowDelete = false, EditRole = Roles.Admin,
        Description = "ログイン・利用者情報の閲覧・更新・出力の記録(直近5,000件)。",
        ListSql = """
            SELECT TOP 5000 LogId AS ID, LoggedAt AS 日時, LoginId AS ログインID, Action AS 操作, Target AS 対象, TargetKey AS キー, Detail AS 内容, Machine AS 端末
            FROM dbo.T_AuditLog ORDER BY LogId DESC
            """,
        Fields = [],
    };

    public static readonly IReadOnlyList<EntityDef> All =
    [
        Client, Contract, CarePlan, Monitoring, ServiceRecord, Life,
        Incident, Complaint, Restraint,
        Committee, Training, Guideline,
        Staff, Shift, Office,
        ServiceType, TreatmentRate, ServiceCode, CareLevel, AreaPrice, StaffingRule, ComplianceRule, RetentionRule, Setting, AuditLog,
    ];

    public static EntityDef Get(string key) => All.First(e => e.Key == key);
}

/// <summary>サービス提供記録の整合性チェック(単位数表・認定期間・事業所種別との突合)。</summary>
public static class ServiceRecordRules
{
    public static void Check(IDictionary<string, object?> v, Db db, ValidationResult r)
    {
        if (v["StartTime"] is TimeSpan st && v["EndTime"] is TimeSpan et && et <= st) r.Errors.Add("終了時刻は開始時刻より後にしてください。");
        if (v["Quantity"] is int q && q < 1) r.Errors.Add("回数は1以上です。");
        if (v["ServiceDate"] is DateTime sd && sd > DateTime.Today) r.Errors.Add("未来日の実績は登録できません(予定は計画で管理)。");
        if (v["ClientId"] is not int cid || v["OfficeId"] is not int oid || v["ServiceCodeId"] is not int scid || v["ServiceDate"] is not DateTime date) return;

        var client = db.List("SELECT CareLevel, CertStart, CertEnd, Status FROM dbo.T_Client WHERE ClientId = @id",
            x => (Level: x.Str("CareLevel"), Start: x.Date("CertStart")!.Value, End: x.Date("CertEnd")!.Value, Status: x.Str("Status")), ("id", cid)).First();
        var code = db.List("SELECT ServiceTypeCode, CareLevel, UnitBasis FROM dbo.M_ServiceCode WHERE ServiceCodeId = @id",
            x => (Type: x.Str("ServiceTypeCode"), Level: x.Str("CareLevel"), Basis: x.Str("UnitBasis")), ("id", scid)).First();
        var officeType = db.ScalarAs<string>("SELECT ServiceTypeCode FROM dbo.M_Office WHERE OfficeId = @id", ("id", oid));

        if (code.Type != officeType) r.Errors.Add("サービスコードの種類が事業所のサービス種類と一致しません。");
        if (date < client.Start || date > client.End) r.Errors.Add($"提供日が認定有効期間({client.Start:yyyy/MM/dd}〜{client.End:yyyy/MM/dd})外です。保険給付の対象になりません。");
        if (code.Level.Length > 0 && code.Level != client.Level) r.Errors.Add($"このサービスコードは{code.Level}用です(利用者は{client.Level})。");
        if (client.Status == "終了") r.Errors.Add("利用終了した利用者です。");
        if (code.Basis == "月")
        {
            var dup = db.ScalarAs<int>("""
                SELECT COUNT(*) FROM dbo.T_ServiceRecord WHERE ClientId = @c AND ServiceCodeId = @s
                  AND YEAR(ServiceDate) = @y AND MONTH(ServiceDate) = @m AND RecordId <> @self
                """, ("c", cid), ("s", scid), ("y", date.Year), ("m", date.Month), ("self", v.TryGetValue("__key", out var self) ? self ?? 0 : 0));
            if (dup > 0) r.Errors.Add("月単位のサービスコードは同じ月に1回しか算定できません。");
        }
    }
}

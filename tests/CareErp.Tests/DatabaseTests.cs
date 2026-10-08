using Microsoft.Data.SqlClient;

namespace CareErp.Tests;

/// <summary>テスト専用 DB(CareErpDb_Test)を作り直してサンプルデータを入れる。</summary>
public sealed class DbFixture
{
    public const string ConnectionString =
        @"Server=.\SQLEXPRESS;Database=CareErpDb_Test;Integrated Security=True;TrustServerCertificate=True;Encrypt=False;";

    public DbFixture()
    {
        var b = new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" };
        using (var con = new SqlConnection(b.ConnectionString))
        {
            con.Open();
            using var cmd = new SqlCommand("""
                IF DB_ID('CareErpDb_Test') IS NOT NULL
                BEGIN
                    ALTER DATABASE CareErpDb_Test SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE CareErpDb_Test;
                END
                """, con);
            cmd.ExecuteNonQuery();
        }
        SqlConnection.ClearAllPools();
        DbInitializer.EnsureDatabase(ConnectionString);
        // 2回流しても壊れないこと(冪等性)
        DbInitializer.EnsureDatabase(ConnectionString);
        Db = new Db(ConnectionString);
        Session = new Session { User = new UserInfo(1, "admin", "テスト", Roles.Admin, 1) };
        Audit = new AuditService(Db, Session);
    }

    public Db Db { get; }
    public Session Session { get; }
    public AuditService Audit { get; }
}

[CollectionDefinition("db")]
public sealed class DbCollection : ICollectionFixture<DbFixture>;

[Collection("db")]
public class DatabaseTests(DbFixture f)
{
    private static string PrevMonth => DateTime.Today.AddMonths(-1).ToString("yyyyMM");

    [Fact]
    public void 制度マスタが投入されている()
    {
        Assert.Equal(36217, f.Db.ScalarAs<int>("SELECT LimitUnits FROM dbo.M_CareLevel WHERE CareLevel = N'要介護5'"));
        Assert.Equal(11.40m, f.Db.ScalarAs<decimal>("SELECT UnitPrice FROM dbo.M_AreaUnitPrice WHERE AreaGrade = 1 AND LaborRatio = 70"));
        Assert.Equal(0.287m, f.Db.ScalarAs<decimal>("SELECT Rate FROM dbo.M_TreatmentRate WHERE ServiceTypeCode = '11' AND Grade = N'Ⅰロ' AND EffectiveFrom = '202606'"));
        Assert.Equal(2, f.Db.ScalarAs<int>("SELECT Years FROM dbo.M_RetentionRule WHERE Municipality = N'東京都'"));
        Assert.True(f.Db.ScalarAs<int>("SELECT COUNT(*) FROM dbo.M_ComplianceRule") >= 20);
    }

    [Fact]
    public void 全画面の一覧SQLが実行できる()
    {
        var repo = new EntityRepository(f.Db, f.Audit);
        foreach (var def in Entities.All)
        {
            var dt = repo.List(def);
            Assert.True(dt.Columns.Count > 1, def.Title);
        }
    }

    [Fact]
    public void 全画面の入力項目が実テーブルの列と一致する()
    {
        foreach (var def in Entities.All.Where(d => d.Fields.Count > 0))
            foreach (var fd in def.Fields)
                Assert.True(f.Db.ScalarAs<int>("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND name = @c",
                    ("t", "dbo." + def.Table), ("c", fd.Column)) == 1, $"{def.Table}.{fd.Column}");
    }

    [Fact]
    public void 請求計算_限度超過と処遇改善と確定保護()
    {
        var svc = new BillingService(f.Db, f.Audit);
        var (clients, rows, _) = svc.Calculate(PrevMonth);
        Assert.True(clients > 30);
        Assert.True(rows > clients);
        var dt = svc.List(PrevMonth);
        Assert.Contains(dt.Rows.Cast<System.Data.DataRow>(), r => Convert.ToInt32(r["限度超過単位"]) > 0);
        Assert.Contains(dt.Rows.Cast<System.Data.DataRow>(), r => Convert.ToInt32(r["処遇改善単位"]) > 0);
        // 費用総額 = 保険請求 + 利用者負担
        foreach (System.Data.DataRow r in dt.Rows)
            Assert.Equal(Convert.ToInt32(r["費用総額"]), Convert.ToInt32(r["保険請求額"]) + Convert.ToInt32(r["利用者負担"]));

        // 確定した行は再計算で上書きされない
        var n = svc.SetStatus(PrevMonth, "計算済", "確定");
        Assert.True(n > 0);
        var again = svc.Calculate(PrevMonth);
        Assert.Equal(n, again.Skipped);
        svc.SetStatus(PrevMonth, "確定", "計算済");

        var acc = svc.AccountingSummary(PrevMonth);
        Assert.Equal(5, acc.Rows.Count);
    }

    [Fact]
    public void 人員基準の判定ができる()
    {
        var res = new StaffingService(f.Db).Check(PrevMonth);
        Assert.Equal(5, res.Count);
        var hv = res.Single(o => o.ServiceType == "訪問介護");
        Assert.Contains(hv.Results, r => r.JobRole == "介護職員+サービス提供責任者" && r.ActualFte > 0);
        // 兼務の計画作成担当者は「員数」で数えるので充足する
        var gh = res.Single(o => o.ServiceType == "認知症対応型共同生活介護");
        Assert.True(gh.Results.Single(r => r.JobRole == "計画作成担当者").Satisfied);
        Assert.True(new StaffingService(f.Db).PayrollExport(PrevMonth).Rows.Count > 30);
    }

    [Fact]
    public void ダッシュボードの警告が意図どおり出る()
    {
        var alerts = new ComplianceService(f.Db).Check(DateTime.Today);
        Assert.Contains(alerts, a => a.Area == "要介護認定");
        Assert.Contains(alerts, a => a.Area == "モニタリング");
        Assert.Contains(alerts, a => a.Area == "事故報告" && a.Message.Contains("第一報"));
        Assert.Contains(alerts, a => a.Area == "指針・計画" && a.Target == "BCP(自然災害)");
        Assert.Contains(alerts, a => a.Area == "委員会" && a.Target.StartsWith("虐待防止"));
        Assert.Contains(alerts, a => a.Area == "資格" && a.Message.Contains("認知症介護基礎研修"));
        Assert.Contains(alerts, a => a.Area == "資格" && a.Message.Contains("介護支援専門員証"));
        Assert.Contains(alerts, a => a.Area == "身体的拘束");
        Assert.Contains(alerts, a => a.Area == "指定更新");
        Assert.Contains(alerts, a => a.Area == "LIFE");
        Assert.Contains(alerts, a => a.Area == "計画" && a.Message.Contains("原案"));
    }

    [Fact]
    public void 保存期間経過の契約を指定権者ルールで抽出()
    {
        var dt = new ComplianceService(f.Db).RetentionExpired(DateTime.Today);
        var rows = dt.Rows.Cast<System.Data.DataRow>().Where(r => (string)r["利用者コード"] == "C9001").ToList();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => (string)r["適用ルール"] == "東京都");
        Assert.Contains(rows, r => (string)r["適用ルール"] == "(既定)");
    }

    [Fact]
    public void 利用者の入力チェック()
    {
        var repo = new EntityRepository(f.Db, f.Audit);
        var v = repo.NewValues(Entities.Client);
        v["ClientCode"] = "T0001"; v["Name"] = "試験 花子"; v["BirthDate"] = new DateTime(1945, 1, 1); v["Gender"] = "女";
        v["InsurerNo"] = "12345"; v["InsuredNo"] = "123"; v["CareLevel"] = "要介護1";
        v["CertStart"] = new DateTime(2026, 4, 1); v["CertEnd"] = new DateTime(2031, 3, 31);
        var r = repo.Validate(Entities.Client, v);
        Assert.Contains(r.Errors, e => e.Contains("保険者番号"));
        Assert.Contains(r.Errors, e => e.Contains("被保険者番号"));
        Assert.Contains(r.Errors, e => e.Contains("48か月"));

        v["InsurerNo"] = "131128"; v["InsuredNo"] = "9999999999"; v["CertEnd"] = new DateTime(2027, 3, 31);
        Assert.True(repo.Validate(Entities.Client, v).Ok);
        var id = repo.Save(Entities.Client, v, isNew: true);
        var loaded = repo.Load(Entities.Client, id);
        Assert.Equal("試験 花子", loaded["Name"]);
        Assert.NotNull(loaded["CopayCertEnd"]);    // 自動補完
        loaded["Kana"] = "シケン ハナコ";
        repo.Save(Entities.Client, loaded, isNew: false, key: id);
        Assert.Equal("シケン ハナコ", f.Db.ScalarAs<string>("SELECT Kana FROM dbo.T_Client WHERE ClientId = @i", ("i", id)));
        repo.Delete(Entities.Client, id);
        Assert.True(f.Db.ScalarAs<int>("SELECT COUNT(*) FROM dbo.T_AuditLog WHERE Target = N'利用者' AND TargetKey = @k", ("k", id.ToString())) >= 3);
    }

    [Fact]
    public void 身体的拘束は三要件を満たさないと保存できない()
    {
        var repo = new EntityRepository(f.Db, f.Audit);
        var v = repo.NewValues(Entities.Restraint);
        v["ClientId"] = f.Db.ScalarAs<int>("SELECT TOP 1 ClientId FROM dbo.T_Client");
        v["OfficeId"] = f.Db.ScalarAs<int>("SELECT TOP 1 OfficeId FROM dbo.M_Office WHERE ServiceTypeCode = '51'");
        v["Method"] = "ベッド柵4点"; v["Reason"] = "転落の危険"; v["DecidedBy"] = "委員会";
        v["Urgency"] = true; v["NonAlternative"] = true; v["Temporary"] = false;
        Assert.Throws<ValidationException>(() => repo.Save(Entities.Restraint, v, isNew: true));
    }

    [Fact]
    public void 提供記録は認定期間とサービス種類を突合する()
    {
        var repo = new EntityRepository(f.Db, f.Audit);
        var c = f.Db.List("SELECT TOP 1 ClientId, CertStart, CareLevel FROM dbo.T_Client WHERE Status = N'利用中' AND CareLevel = N'要介護3'",
            x => (Id: x.Int("ClientId"), Start: x.Date("CertStart")!.Value, Level: x.Str("CareLevel"))).First();
        var v = repo.NewValues(Entities.ServiceRecord);
        v["ClientId"] = c.Id;
        v["OfficeId"] = f.Db.ScalarAs<int>("SELECT OfficeId FROM dbo.M_Office WHERE ServiceTypeCode = '11'");
        v["ServiceCodeId"] = f.Db.ScalarAs<int>("SELECT ServiceCodeId FROM dbo.M_ServiceCode WHERE ServiceTypeCode = '15' AND CareLevel = N'要介護3'");
        v["ServiceDate"] = c.Start.AddDays(-1);
        var r = repo.Validate(Entities.ServiceRecord, v);
        Assert.Contains(r.Errors, e => e.Contains("サービス種類"));
        Assert.Contains(r.Errors, e => e.Contains("認定有効期間"));
    }

    [Fact]
    public void 事故は治療ありで市町村報告対象になり_完了には最終報告が必要()
    {
        var repo = new EntityRepository(f.Db, f.Audit);
        var v = repo.NewValues(Entities.Incident);
        v["OfficeId"] = f.Db.ScalarAs<int>("SELECT TOP 1 OfficeId FROM dbo.M_Office");
        v["Category"] = "転倒"; v["Severity"] = "受診(治療あり)"; v["Description"] = "転倒し受診"; v["Status"] = "完了"; v["Prevention"] = "見守り強化";
        var ex = Assert.Throws<ValidationException>(() => repo.Save(Entities.Incident, v, isNew: true));
        Assert.True(v["MunicipalityRequired"] is true);
        Assert.Contains(ex.Errors, e => e.Contains("最終報告"));
    }

    [Fact]
    public void 操作ログは変更も削除もできない()
    {
        f.Audit.Write("テスト", "テスト", null, null);
        Assert.Throws<SqlException>(() => f.Db.Execute("DELETE FROM dbo.T_AuditLog"));
        Assert.Throws<SqlException>(() => f.Db.Execute("UPDATE dbo.T_AuditLog SET Detail = N'x'"));
    }

    [Fact]
    public void ログイン_成功と失敗とロック()
    {
        var session = new Session();
        var audit = new AuditService(f.Db, session);
        var auth = new AuthService(f.Db, session, audit);
        Assert.Null(auth.Login("staff", "Pass1234"));
        Assert.Equal(Roles.Staff, session.Role);
        for (var i = 0; i < AuthService.MaxFailures - 1; i++) Assert.NotNull(auth.Login("clerk", "wrong"));
        Assert.Contains("ロック", auth.Login("clerk", "wrong"));
        Assert.Contains("ロック中", auth.Login("clerk", "Pass1234"));
        f.Db.Execute("UPDATE dbo.M_Staff SET LockedUntil = NULL, FailedLogins = 0 WHERE LoginId = 'clerk'");
        Assert.Null(auth.Login("clerk", "Pass1234"));
    }
}

using System.Reflection;
using System.Text.RegularExpressions;
using CareErp.Core.Services;
using Microsoft.Data.SqlClient;

namespace CareErp.Core.Data;

/// <summary>DB が無ければ作り、スキーマと制度マスタを流し込む。サンプルデータは事業所が 0 件のときだけ入れる。</summary>
public static partial class DbInitializer
{
    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSplitter();

    public static void EnsureDatabase(string connectionString, bool withSample = true)
    {
        var b = new SqlConnectionStringBuilder(connectionString);
        var dbName = b.InitialCatalog;
        b.InitialCatalog = "master";
        using (var con = new SqlConnection(b.ConnectionString))
        {
            con.Open();
            using var cmd = new SqlCommand($"IF DB_ID(@n) IS NULL EXEC('CREATE DATABASE [' + @n + ']')", con);
            cmd.Parameters.AddWithValue("@n", dbName);
            cmd.ExecuteNonQuery();

            // SQL Server Express は新しい DB を AUTO_CLOSE ON で作る。使っていない間に DB が閉じ、
            // 起動のたびに開き直して数秒遅れるので OFF にする（既にある DB にも効く）
            using var autoClose = new SqlCommand(
                "IF EXISTS (SELECT 1 FROM sys.databases WHERE name = @n AND is_auto_close_on = 1) BEGIN DECLARE @off nvarchar(400) = N'ALTER DATABASE ' + QUOTENAME(@n) + N' SET AUTO_CLOSE OFF'; EXEC (@off); END", con);
            autoClose.Parameters.AddWithValue("@n", dbName);
            autoClose.ExecuteNonQuery();
        }

        var db = new Db(connectionString);
        RunSchema(db);
        SeedMasters(db);
        if (withSample && db.ScalarAs<int>("SELECT COUNT(*) FROM dbo.M_Office") == 0)
            SampleData.Load(db, DateTime.Today);
        EnsureAdmin(db);
    }

    private static void RunSchema(Db db)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CareErp.Core.Data.Schema.sql")!;
        using var rd = new StreamReader(s);
        var sql = rd.ReadToEnd();
        using var con = db.Open();
        foreach (var batch in GoSplitter().Split(sql).Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            using var cmd = new SqlCommand(batch, con);
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>制度マスタ。既にある行は上書きしない(利用者が改定に合わせて編集した値を守る)。</summary>
    private static void SeedMasters(Db db)
    {
        foreach (var (k, v, d) in RegulatoryData.Settings)
            db.Execute("IF NOT EXISTS (SELECT 1 FROM dbo.M_Setting WHERE SettingKey = @k) INSERT INTO dbo.M_Setting VALUES (@k, @v, @d)", ("k", k), ("v", v), ("d", d));

        foreach (var t in RegulatoryData.ServiceTypes)
            db.Execute("""
                IF NOT EXISTS (SELECT 1 FROM dbo.M_ServiceType WHERE ServiceTypeCode = @c)
                INSERT INTO dbo.M_ServiceType VALUES (@c, @n, @cat, @lr, @lim, @cp, @g)
                """, ("c", t.Code), ("n", t.Name), ("cat", t.Category), ("lr", t.LaborRatio), ("lim", t.LimitApplies), ("cp", t.CopayApplies),
                ("g", t.ComplianceGroup));

        foreach (var (type, grade, from, rate) in RegulatoryData.TreatmentRates)
            db.Execute("""
                IF NOT EXISTS (SELECT 1 FROM dbo.M_TreatmentRate WHERE ServiceTypeCode = @t AND Grade = @g AND EffectiveFrom = @f)
                INSERT INTO dbo.M_TreatmentRate (ServiceTypeCode, Grade, EffectiveFrom, Rate) VALUES (@t, @g, @f, @r)
                """, ("t", type), ("g", grade), ("f", from), ("r", rate));

        foreach (var (muni, years, start, basis) in RegulatoryData.RetentionRules)
            db.Execute("IF NOT EXISTS (SELECT 1 FROM dbo.M_RetentionRule WHERE Municipality = @m) INSERT INTO dbo.M_RetentionRule VALUES (@m, @y, @s, @b)",
                ("m", muni), ("y", years), ("s", start), ("b", basis));

        foreach (var (grade, ratio, price) in RegulatoryData.AreaPrices)
            db.Execute("""
                IF NOT EXISTS (SELECT 1 FROM dbo.M_AreaUnitPrice WHERE AreaGrade = @g AND LaborRatio = @r)
                INSERT INTO dbo.M_AreaUnitPrice (AreaGrade, LaborRatio, UnitPrice) VALUES (@g, @r, @p)
                """, ("g", grade), ("r", ratio), ("p", price));

        foreach (var (level, sort, units) in RegulatoryData.CareLevels)
            db.Execute("IF NOT EXISTS (SELECT 1 FROM dbo.M_CareLevel WHERE CareLevel = @l) INSERT INTO dbo.M_CareLevel VALUES (@l, @s, @u)",
                ("l", level), ("s", sort), ("u", units));

        foreach (var c in RegulatoryData.ServiceCodes)
            db.Execute("""
                IF NOT EXISTS (SELECT 1 FROM dbo.M_ServiceCode WHERE ServiceTypeCode = @t AND ItemCode = @i)
                INSERT INTO dbo.M_ServiceCode (ServiceTypeCode, ItemCode, Name, Units, UnitBasis, CareLevel) VALUES (@t, @i, @n, @u, @b, @l)
                """, ("t", c.Type), ("i", c.Item), ("n", c.Name), ("u", c.Units), ("b", c.Basis), ("l", c.Level));

        if (db.ScalarAs<int>("SELECT COUNT(*) FROM dbo.M_StaffingRule") == 0)
            foreach (var r in RegulatoryData.StaffingRules)
                db.Execute("INSERT INTO dbo.M_StaffingRule (ServiceTypeCode, JobRole, MinFte, ClientsPerStaff, Basis, Method) VALUES (@t, @r, @m, @p, @b, @x)",
                    ("t", r.Type), ("r", r.Role), ("m", r.Min), ("p", r.PerClients), ("b", r.Basis), ("x", r.Method));

        foreach (var r in RegulatoryData.ComplianceRules)
            db.Execute("""
                IF NOT EXISTS (SELECT 1 FROM dbo.M_ComplianceRule WHERE RuleCode = @c)
                INSERT INTO dbo.M_ComplianceRule VALUES (@c, @k, @s, @cat, @m, @p, @b)
                """, ("c", r.Code), ("k", r.Kind), ("s", r.Subject), ("cat", r.Category), ("m", r.Months), ("p", r.Penalty), ("b", r.Basis));
    }

    /// <summary>ログインできる管理者が 1 人もいなければ初期管理者を作る(初回ログイン後に変更する前提)。</summary>
    private static void EnsureAdmin(Db db)
    {
        if (db.ScalarAs<int>("SELECT COUNT(*) FROM dbo.M_Staff WHERE AppRole = N'管理者' AND LoginId IS NOT NULL") > 0) return;
        var office = db.Scalar("SELECT TOP 1 OfficeId FROM dbo.M_Office ORDER BY OfficeId");
        if (office == null)
        {
            office = db.Scalar("""
                INSERT INTO dbo.M_Office (OfficeNo, Name, ServiceTypeCode, Municipality, DesignationDate, DesignationExpiry)
                OUTPUT INSERTED.OfficeId VALUES ('0000000000', N'本部', '43', N'(未設定)', CAST(GETDATE() AS DATE), DATEADD(YEAR, 6, CAST(GETDATE() AS DATE)))
                """);
        }
        db.Execute("""
            INSERT INTO dbo.M_Staff (StaffCode, Name, OfficeId, JobRole, EmploymentType, HireDate, LoginId, PasswordHash, AppRole)
            VALUES (N'A0001', N'システム管理者', @o, N'事務員', N'常勤専従', CAST(GETDATE() AS DATE), N'admin', @h, N'管理者')
            """, ("o", office), ("h", PasswordHasher.Hash("Admin1234")));
    }
}

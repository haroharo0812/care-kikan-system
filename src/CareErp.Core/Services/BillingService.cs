using System.Data;
using CareErp.Core.Data;

namespace CareErp.Core.Services;

/// <summary>月次の介護給付費・利用者負担の計算と、会計システム連携用 CSV の作成。</summary>
public sealed class BillingService(Db db, AuditService audit)
{
    private sealed record Row(int ClientId, int OfficeId, DateTime Date, int Units, bool LimitApplies, bool CopayApplies,
        decimal UnitPrice, decimal Rate, string CareLevel, int LimitUnits, int CopayRate);

    /// <summary>提供月(yyyyMM)の実績から請求額を計算して T_Billing に保存する。確定済みの行は上書きしない。</summary>
    public (int Clients, int Rows, int Skipped) Calculate(string month)
    {
        var (from, to) = Range(month);
        var rates = LoadRates(db);
        var rows = db.List("""
            SELECT r.ClientId, r.OfficeId, r.ServiceDate, sc.Units * r.Quantity AS Units, t.LimitApplies, t.CopayApplies,
                   ap.UnitPrice, o.ServiceTypeCode, o.TreatmentGrade,
                   c.CareLevel, cl.LimitUnits, c.CopayRate
            FROM dbo.T_ServiceRecord r
            JOIN dbo.M_ServiceCode sc ON sc.ServiceCodeId = r.ServiceCodeId
            JOIN dbo.M_Office o ON o.OfficeId = r.OfficeId
            JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = o.ServiceTypeCode
            JOIN dbo.M_AreaUnitPrice ap ON ap.AreaGrade = o.AreaGrade AND ap.LaborRatio = t.LaborRatio
            JOIN dbo.T_Client c ON c.ClientId = r.ClientId
            JOIN dbo.M_CareLevel cl ON cl.CareLevel = c.CareLevel
            WHERE r.ServiceDate >= @f AND r.ServiceDate < @t
            """, x => new Row(x.Int("ClientId"), x.Int("OfficeId"), x.Date("ServiceDate")!.Value, x.Int("Units"),
                x.Bool("LimitApplies"), x.Bool("CopayApplies"), x.Dec("UnitPrice"),
                TreatmentRates.Resolve(rates, x.Str("ServiceTypeCode"), x.Str("TreatmentGrade"), month),
                x.Str("CareLevel"), x.Int("LimitUnits"), x.Int("CopayRate")), ("f", from), ("t", to));

        var confirmed = db.List("SELECT ClientId, OfficeId FROM dbo.T_Billing WHERE ServiceMonth = @m AND Status <> N'計算済'",
            x => (x.Int("ClientId"), x.Int("OfficeId")), ("m", month)).ToHashSet();

        int written = 0, skipped = 0;
        var byClient = rows.GroupBy(r => r.ClientId).ToList();
        db.InTransaction((con, tx) =>
        {
            using (var del = Db.Command(con, tx, "DELETE FROM dbo.T_Billing WHERE ServiceMonth = @m AND Status = N'計算済'", Db.P(("m", month))))
                del.ExecuteNonQuery();

            foreach (var g in byClient)
            {
                var first = g.First();
                var lines = g.Select(r => new BillingLine(r.OfficeId, r.Date, r.Units, r.LimitApplies, r.CopayApplies, r.UnitPrice, r.Rate));
                foreach (var b in BillingCalculator.Calculate(lines, first.LimitUnits, first.CopayRate))
                {
                    if (confirmed.Contains((g.Key, b.OfficeId))) { skipped++; continue; }
                    using var cmd = Db.Command(con, tx, """
                        INSERT INTO dbo.T_Billing (ServiceMonth, ClientId, OfficeId, BaseUnits, OverLimitUnits, TreatmentUnits, InsuredUnits,
                            UnitPrice, TotalCost, InsuranceClaim, Copay, OverLimitCharge)
                        VALUES (@m, @c, @o, @bu, @ou, @tu, @iu, @up, @tc, @ic, @cp, @oc)
                        """, Db.P(("m", month), ("c", g.Key), ("o", b.OfficeId), ("bu", b.BaseUnits), ("ou", b.OverLimitUnits),
                            ("tu", b.TreatmentUnits), ("iu", b.InsuredUnits), ("up", b.UnitPrice), ("tc", b.TotalCost),
                            ("ic", b.InsuranceClaim), ("cp", b.Copay), ("oc", b.OverLimitCharge)));
                    cmd.ExecuteNonQuery();
                    written++;
                }
            }
        });
        audit.Write("計算", "請求", month, $"利用者{byClient.Count}名 / {written}行 / 確定済スキップ{skipped}");
        return (byClient.Count, written, skipped);
    }

    public static List<TreatmentRate> LoadRates(Db db)
        => db.List("SELECT ServiceTypeCode, Grade, EffectiveFrom, Rate FROM dbo.M_TreatmentRate",
            x => new TreatmentRate(x.Str("ServiceTypeCode"), x.Str("Grade"), x.Str("EffectiveFrom"), x.Dec("Rate")));

    public DataTable List(string month) => db.Table("""
        SELECT b.BillingId AS ID, o.OfficeNo AS 事業所番号, o.Name AS 事業所, c.ClientCode AS 利用者コード, c.Name AS 利用者, c.CareLevel AS 要介護度,
               CAST(c.CopayRate AS NVARCHAR) + N'割' AS 負担割合, b.BaseUnits AS 実績単位, b.OverLimitUnits AS 限度超過単位, b.TreatmentUnits AS 処遇改善単位,
               b.InsuredUnits AS 保険対象単位, b.UnitPrice AS 単価, b.TotalCost AS 費用総額, b.InsuranceClaim AS 保険請求額,
               b.Copay AS 利用者負担, b.OverLimitCharge AS 限度超過負担, b.Copay + b.OverLimitCharge AS 利用者請求額, b.Status AS 状態
        FROM dbo.T_Billing b JOIN dbo.M_Office o ON o.OfficeId = b.OfficeId JOIN dbo.T_Client c ON c.ClientId = b.ClientId
        WHERE b.ServiceMonth = @m ORDER BY o.OfficeNo, c.Kana
        """, ("m", month));

    public int SetStatus(string month, string from, string to)
    {
        var n = db.Execute("UPDATE dbo.T_Billing SET Status = @to WHERE ServiceMonth = @m AND Status = @from", ("to", to), ("m", month), ("from", from));
        audit.Write("更新", "請求", month, $"{from}→{to} {n}件");
        return n;
    }

    /// <summary>会計システム連携用:事業所別の売上(保険請求=国保連への債権、利用者負担=利用者への債権)。</summary>
    public DataTable AccountingSummary(string month) => db.Table("""
        SELECT @m AS サービス提供月, o.OfficeNo AS 事業所番号, o.Name AS 事業所, COUNT(*) AS 利用者数,
               SUM(b.TotalCost) AS 費用総額, SUM(b.InsuranceClaim) AS 国保連請求額, SUM(b.Copay) AS 利用者負担額,
               SUM(b.OverLimitCharge) AS 限度超過負担額, SUM(b.InsuranceClaim + b.Copay + b.OverLimitCharge) AS 売上合計
        FROM dbo.T_Billing b JOIN dbo.M_Office o ON o.OfficeId = b.OfficeId
        WHERE b.ServiceMonth = @m GROUP BY o.OfficeNo, o.Name ORDER BY o.OfficeNo
        """, ("m", month));

    /// <summary>
    /// 国保連請求の締切(提供月の翌月10日)。土日祝の扱いは国保連ごとの案内に従うため、ここでは暦日のみ。
    /// </summary>
    public static DateTime ClaimDeadline(string month)
    {
        var (from, _) = Range(month);
        return from.AddMonths(1).AddDays(9);
    }

    public static (DateTime From, DateTime To) Range(string month)
    {
        if (month.Length != 6 || !int.TryParse(month[..4], out var y) || !int.TryParse(month[4..], out var m) || m is < 1 or > 12)
            throw new ArgumentException("月は yyyyMM 形式で指定してください。", nameof(month));
        var from = new DateTime(y, m, 1);
        return (from, from.AddMonths(1));
    }
}

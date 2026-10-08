namespace CareErp.Core.Services;

/// <summary>1件のサービス実績を請求計算に渡す形にしたもの。</summary>
public sealed record BillingLine(
    int OfficeId,
    DateTime ServiceDate,
    int Units,              // 単位数 × 回数
    bool LimitApplies,      // 区分支給限度基準額の対象サービスか
    bool CopayApplies,      // 利用者負担があるか
    decimal UnitPrice,      // 地域区分の1単位単価
    decimal TreatmentRate); // 介護職員等処遇改善加算の加算率(0 なら算定なし)

public sealed record OfficeBilling(
    int OfficeId,
    int BaseUnits,
    int OverLimitUnits,
    int TreatmentUnits,
    int InsuredUnits,
    decimal UnitPrice,
    int TotalCost,
    int InsuranceClaim,
    int Copay,
    int OverLimitCharge);

/// <summary>
/// 介護給付費の月次計算(利用者1人・1か月分)。
/// ・区分支給限度基準額を超えた単位は保険給付の対象外(10割負担)。超過分は月末に近い実績から割り当てる。
/// ・介護職員等処遇改善加算は限度額管理の対象外で、所定単位数×加算率(1単位未満四捨五入)。
/// ・費用総額 = 単位数×単価(1円未満切捨て)、保険請求額 = 費用総額×給付率(1円未満切捨て)、
///   利用者負担 = 費用総額 − 保険請求額。
/// 実際の請求では、サービスごとの端数処理や公費・社会福祉法人減免が絡むため、国保連伝送ソフトで最終確認する前提。
/// </summary>
public static class BillingCalculator
{
    public static IReadOnlyList<OfficeBilling> Calculate(IEnumerable<BillingLine> lines, int limitUnits, int copayRate)
    {
        if (copayRate is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(copayRate), "負担割合は1〜3割です。");
        var all = lines.ToList();

        // 限度超過単位を月末側の実績から割り当てる
        var limitTotal = all.Where(l => l.LimitApplies).Sum(l => l.Units);
        var remainingOver = Math.Max(0, limitTotal - limitUnits);
        var overByOffice = new Dictionary<int, int>();
        foreach (var l in all.Where(l => l.LimitApplies).OrderByDescending(l => l.ServiceDate))
        {
            if (remainingOver <= 0) break;
            var take = Math.Min(remainingOver, l.Units);
            overByOffice[l.OfficeId] = overByOffice.GetValueOrDefault(l.OfficeId) + take;
            remainingOver -= take;
        }

        var result = new List<OfficeBilling>();
        foreach (var g in all.GroupBy(l => l.OfficeId).OrderBy(g => g.Key))
        {
            var first = g.First();
            var baseUnits = g.Sum(l => l.Units);
            var over = overByOffice.GetValueOrDefault(g.Key);
            var withinLimit = baseUnits - over;
            var treatment = (int)Math.Round(withinLimit * first.TreatmentRate, MidpointRounding.AwayFromZero);
            var insuredUnits = withinLimit + treatment;
            var totalCost = (int)Math.Floor(insuredUnits * first.UnitPrice);
            var benefitRate = first.CopayApplies ? (10 - copayRate) / 10m : 1m;
            var claim = (int)Math.Floor(totalCost * benefitRate);
            var overCharge = (int)Math.Floor(over * first.UnitPrice);
            result.Add(new OfficeBilling(g.Key, baseUnits, over, treatment, insuredUnits, first.UnitPrice,
                totalCost, claim, totalCost - claim, overCharge));
        }
        return result;
    }
}

namespace CareErp.Core.Services;

public sealed record TreatmentRate(string ServiceType, string Grade, string EffectiveFrom, decimal Rate);

/// <summary>
/// 介護職員等処遇改善加算の加算率を「サービス種類 × 届出区分 × サービス提供月」で引く。
/// 令和8年6月の期中改定で(Ⅰ)(Ⅱ)がイ・ロに分かれたため、5月以前の月に「Ⅰロ」の事業所を計算するときは「Ⅰ」の率を使う。
/// </summary>
public static class TreatmentRates
{
    public static readonly string[] Grades = ["なし", "Ⅰ", "Ⅱ", "Ⅲ", "Ⅳ", "Ⅰイ", "Ⅰロ", "Ⅱイ", "Ⅱロ", "一律"];

    public static TreatmentRate? Find(IEnumerable<TreatmentRate> rates, string serviceType, string grade, string month)
    {
        if (string.IsNullOrEmpty(grade) || grade == "なし") return null;
        var list = rates.Where(r => r.ServiceType == serviceType && string.CompareOrdinal(r.EffectiveFrom, month) <= 0).ToList();
        foreach (var g in new[] { grade, grade.TrimEnd('イ', 'ロ'), "一律" }.Distinct())
        {
            var hit = list.Where(r => r.Grade == g).OrderByDescending(r => r.EffectiveFrom).FirstOrDefault();
            if (hit != null) return hit;
        }
        return null;
    }

    public static decimal Resolve(IEnumerable<TreatmentRate> rates, string serviceType, string grade, string month)
        => Find(rates, serviceType, grade, month)?.Rate ?? 0m;

    /// <summary>届出区分がその月の最新の率表に載っているか(改定後に旧区分のままになっていないか)。</summary>
    public static bool IsCurrent(IEnumerable<TreatmentRate> rates, string serviceType, string grade, string month)
    {
        if (string.IsNullOrEmpty(grade) || grade == "なし") return true;
        var all = rates.Where(r => r.ServiceType == serviceType && string.CompareOrdinal(r.EffectiveFrom, month) <= 0).ToList();
        if (all.Count == 0) return false;
        var latest = all.Max(r => r.EffectiveFrom);
        return all.Any(r => r.EffectiveFrom == latest && r.Grade == grade);
    }
}

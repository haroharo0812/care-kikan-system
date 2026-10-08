using System.Text.RegularExpressions;

namespace CareErp.Core.Services;

/// <summary>番号体系・日付などの形式チェック。</summary>
public static partial class Validators
{
    [GeneratedRegex(@"^\d{10}$")] private static partial Regex Ten();
    [GeneratedRegex(@"^\d{6}$")] private static partial Regex Six();

    public static bool IsOfficeNo(string? s) => s != null && Ten().IsMatch(s);
    public static bool IsInsuredNo(string? s) => s != null && Ten().IsMatch(s);

    /// <summary>保険者番号は6桁(都道府県2桁+保険者3桁+検証番号1桁)。検証番号の算式は一次情報で確認できなかったため桁数のみ見る。</summary>
    public static bool IsInsurerNo(string? s) => s != null && Six().IsMatch(s);

    /// <summary>満年齢(誕生日到来で加齢する表示用の計算)。</summary>
    public static int Age(DateTime birth, DateTime on)
    {
        var age = on.Year - birth.Year;
        if (on.Date < birth.Date.AddYears(age)) age--;
        return age;
    }

    /// <summary>
    /// 介護保険の被保険者区分。年齢計算ニ関スル法律により誕生日の前日に年齢が加算されるため、
    /// 65歳到達日(誕生日の前日)から第1号、40歳到達日から第2号(特定疾病による認定が要件)。
    /// </summary>
    public static string InsuredCategory(DateTime birth, DateTime on)
    {
        if (on.Date >= birth.Date.AddYears(65).AddDays(-1)) return "第1号";
        if (on.Date >= birth.Date.AddYears(40).AddDays(-1)) return "第2号";
        return "対象外";
    }

    /// <summary>指定の有効期間は6年(介護保険法 第70条の2 等)。</summary>
    public static DateTime DesignationExpiry(DateTime designatedOn) => designatedOn.Date.AddYears(6).AddDays(-1);

    /// <summary>負担割合証の有効期間は8月1日〜翌年7月31日。</summary>
    public static DateTime CopayCertEnd(DateTime on)
        => on.Month >= 8 ? new DateTime(on.Year + 1, 7, 31) : new DateTime(on.Year, 7, 31);
}

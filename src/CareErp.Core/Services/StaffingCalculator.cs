namespace CareErp.Core.Services;

public sealed record StaffingResult(string JobRole, decimal RequiredFte, decimal ActualFte, string Basis, string Method = "常勤換算")
{
    public bool Satisfied => ActualFte >= RequiredFte;
}

/// <summary>
/// 常勤換算方法による員数の計算。
/// 常勤換算 = 従業者の勤務延時間数 ÷ 常勤の従業者が勤務すべき時間数(小数点第2位以下切捨て)。
/// 月単位の勤務実績から「週所定時間 × 暦日数 ÷ 7」を常勤1人分として割る。
/// </summary>
public static class StaffingCalculator
{
    public static decimal Fte(decimal totalHours, decimal fullTimeWeeklyHours, int daysInMonth)
    {
        if (fullTimeWeeklyHours <= 0) throw new ArgumentOutOfRangeException(nameof(fullTimeWeeklyHours));
        var denominator = fullTimeWeeklyHours * daysInMonth / 7m;
        return Math.Floor(totalHours / denominator * 10m) / 10m;
    }

    /// <summary>
    /// 固定の最低人数と「利用者◯人またはその端数を増すごとに1」の大きい方を必要数とする(端数は1人に切上げ)。
    /// </summary>
    public static decimal Required(decimal minFte, decimal? clientsPerStaff, int clients)
    {
        var byRatio = clientsPerStaff is > 0 ? Math.Ceiling(clients / clientsPerStaff.Value) : 0m;
        return Math.Max(minFte, byRatio);
    }

    /// <summary>規則の職種名(「介護職員+看護職員」のような合算も可)に該当するか。</summary>
    public static bool RoleMatches(string ruleRole, string staffRole)
        => ruleRole.Split('+', StringSplitOptions.TrimEntries).Contains(staffRole);
}

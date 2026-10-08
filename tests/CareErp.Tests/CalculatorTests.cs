namespace CareErp.Tests;

public class BillingCalculatorTests
{
    private static BillingLine L(int office, int day, int units, bool limit = true, bool copay = true, decimal price = 11.40m, decimal rate = 0m)
        => new(office, new DateTime(2026, 9, day), units, limit, copay, price, rate);

    [Fact]
    public void 限度内_1割負担の基本計算()
    {
        // 387単位 × 10回 = 3,870単位、1級地 70% = 11.40円
        var lines = Enumerable.Range(1, 10).Select(d => L(1, d, 387));
        var r = BillingCalculator.Calculate(lines, 16765, 1).Single();
        Assert.Equal(3870, r.BaseUnits);
        Assert.Equal(0, r.OverLimitUnits);
        Assert.Equal(44118, r.TotalCost);          // 3870 × 11.40 = 44,118
        Assert.Equal(39706, r.InsuranceClaim);     // 44,118 × 0.9 = 39,706.2 → 切捨て
        Assert.Equal(4412, r.Copay);
    }

    [Fact]
    public void 処遇改善加算は限度額の対象外で四捨五入()
    {
        var r = BillingCalculator.Calculate([L(1, 1, 1000, rate: 0.245m)], 16765, 1).Single();
        Assert.Equal(245, r.TreatmentUnits);
        Assert.Equal(1245, r.InsuredUnits);
        var r2 = BillingCalculator.Calculate([L(1, 1, 1002, rate: 0.245m)], 16765, 1).Single();
        Assert.Equal(245, r2.TreatmentUnits);       // 245.49 → 245
        var r3 = BillingCalculator.Calculate([L(1, 1, 1004, rate: 0.245m)], 16765, 1).Single();
        Assert.Equal(246, r3.TreatmentUnits);       // 245.98 → 246
    }

    [Fact]
    public void 限度超過は月末側の実績から割り当て_10割負担()
    {
        // 限度 5,032(要支援1)。事業所1が月初に 4,000、事業所2が月末に 2,000 → 超過 968 は事業所2
        var lines = new[] { L(1, 1, 4000), L(2, 30, 2000, price: 10.90m) };
        var r = BillingCalculator.Calculate(lines, 5032, 1);
        Assert.Equal(0, r.Single(x => x.OfficeId == 1).OverLimitUnits);
        var o2 = r.Single(x => x.OfficeId == 2);
        Assert.Equal(968, o2.OverLimitUnits);
        Assert.Equal(1032, o2.InsuredUnits);
        Assert.Equal((int)Math.Floor(968 * 10.90m), o2.OverLimitCharge);
    }

    [Fact]
    public void 限度額対象外サービスは超過計算に含めない()
    {
        var lines = new[] { L(1, 1, 5000), L(2, 1, 1411, limit: false, copay: false) };
        var r = BillingCalculator.Calculate(lines, 5032, 1);
        Assert.All(r, x => Assert.Equal(0, x.OverLimitUnits));
        var cm = r.Single(x => x.OfficeId == 2);
        Assert.Equal(cm.TotalCost, cm.InsuranceClaim);   // 居宅介護支援は10割給付
        Assert.Equal(0, cm.Copay);
    }

    [Theory]
    [InlineData(1, 9000, 1000)]
    [InlineData(2, 8000, 2000)]
    [InlineData(3, 7000, 3000)]
    public void 負担割合ごとの給付率(int copay, int claim, int selfPay)
    {
        var r = BillingCalculator.Calculate([L(1, 1, 1000, price: 10m)], 16765, copay).Single();
        Assert.Equal(claim, r.InsuranceClaim);
        Assert.Equal(selfPay, r.Copay);
    }

    [Fact]
    public void 負担割合が範囲外なら例外()
        => Assert.Throws<ArgumentOutOfRangeException>(() => BillingCalculator.Calculate([L(1, 1, 100)], 16765, 4));
}

public class StaffingCalculatorTests
{
    [Fact]
    public void 常勤換算は小数第2位以下切捨て()
    {
        // 週40時間・30日の月 → 常勤1人分 = 40 × 30 / 7 = 171.43時間
        Assert.Equal(1.0m, StaffingCalculator.Fte(171.43m, 40m, 30));
        Assert.Equal(0.9m, StaffingCalculator.Fte(170m, 40m, 30));
        Assert.Equal(2.5m, StaffingCalculator.Fte(430m, 40m, 30));
    }

    [Fact]
    public void 必要数は固定値と比率の大きい方()
    {
        Assert.Equal(1m, StaffingCalculator.Required(1m, 44m, 30));
        Assert.Equal(2m, StaffingCalculator.Required(1m, 44m, 45));      // 44人またはその端数を増すごとに1 → 2
        Assert.Equal(21m, StaffingCalculator.Required(3m, 3m, 61));
        Assert.Equal(20m, StaffingCalculator.Required(3m, 3m, 60));
    }

    [Fact]
    public void 職種の合算指定()
    {
        Assert.True(StaffingCalculator.RoleMatches("介護職員+看護職員", "看護職員"));
        Assert.False(StaffingCalculator.RoleMatches("介護職員+看護職員", "生活相談員"));
    }
}

public class ValidatorTests
{
    [Theory]
    [InlineData("1370100011", true)]
    [InlineData("137010001", false)]
    [InlineData("13701000AA", false)]
    public void 事業所番号は10桁(string no, bool ok) => Assert.Equal(ok, Validators.IsOfficeNo(no));

    [Fact]
    public void 第1号被保険者は65歳到達日_誕生日の前日_から()
    {
        var birth = new DateTime(1961, 10, 6);
        Assert.Equal("第2号", Validators.InsuredCategory(birth, new DateTime(2026, 10, 4)));
        Assert.Equal("第1号", Validators.InsuredCategory(birth, new DateTime(2026, 10, 5)));
        Assert.Equal("対象外", Validators.InsuredCategory(new DateTime(1990, 1, 1), new DateTime(2026, 10, 5)));
    }

    [Fact]
    public void 指定有効期間は6年()
        => Assert.Equal(new DateTime(2032, 3, 31), Validators.DesignationExpiry(new DateTime(2026, 4, 1)));

    [Theory]
    [InlineData("2026-10-05", "2027-07-31")]
    [InlineData("2026-07-31", "2026-07-31")]
    [InlineData("2026-08-01", "2027-07-31")]
    public void 負担割合証は7月31日まで(string on, string expected)
        => Assert.Equal(DateTime.Parse(expected), Validators.CopayCertEnd(DateTime.Parse(on)));

    [Fact]
    public void パスワードのハッシュと検証()
    {
        var h = PasswordHasher.Hash("Abcd1234");
        Assert.True(PasswordHasher.Verify("Abcd1234", h));
        Assert.False(PasswordHasher.Verify("abcd1234", h));
        Assert.NotNull(PasswordHasher.CheckPolicy("short1"));
        Assert.NotNull(PasswordHasher.CheckPolicy("abcdefgh"));
        Assert.Null(PasswordHasher.CheckPolicy("abcdefg1"));
    }
}

public class TreatmentRateTests
{
    private static readonly TreatmentRate[] Rates =
    [
        new("11", "Ⅰ", "202406", 0.245m), new("11", "Ⅱ", "202406", 0.224m),
        new("11", "Ⅰイ", "202606", 0.270m), new("11", "Ⅰロ", "202606", 0.287m),
        new("43", "一律", "202606", 0.021m),
    ];

    [Fact]
    public void 改定前の月はイロを外した区分の率()
    {
        Assert.Equal(0.245m, TreatmentRates.Resolve(Rates, "11", "Ⅰロ", "202605"));
        Assert.Equal(0.287m, TreatmentRates.Resolve(Rates, "11", "Ⅰロ", "202606"));
    }

    [Fact]
    public void 居宅介護支援は令和8年6月から()
    {
        Assert.Equal(0m, TreatmentRates.Resolve(Rates, "43", "一律", "202605"));
        Assert.Equal(0.021m, TreatmentRates.Resolve(Rates, "43", "一律", "202606"));
        Assert.Equal(0m, TreatmentRates.Resolve(Rates, "11", "なし", "202606"));
    }

    [Fact]
    public void 改定後に旧区分のままなら最新でないと判定()
    {
        Assert.False(TreatmentRates.IsCurrent(Rates, "11", "Ⅰ", "202607"));
        Assert.True(TreatmentRates.IsCurrent(Rates, "11", "Ⅰイ", "202607"));
        Assert.True(TreatmentRates.IsCurrent(Rates, "11", "Ⅰ", "202605"));
    }
}

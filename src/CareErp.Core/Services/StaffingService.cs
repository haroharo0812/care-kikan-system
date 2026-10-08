using System.Data;
using CareErp.Core.Data;

namespace CareErp.Core.Services;

public sealed record OfficeStaffing(int OfficeId, string OfficeName, string ServiceType, int Clients, IReadOnlyList<StaffingResult> Results);

/// <summary>勤務実績から常勤換算数を出し、人員基準と比べる。</summary>
public sealed class StaffingService(Db db)
{
    public IReadOnlyList<OfficeStaffing> Check(string month)
    {
        var (from, to) = BillingService.Range(month);
        var days = (to - from).Days;
        var offices = db.List("""
            SELECT o.OfficeId, o.Name, o.ServiceTypeCode, t.Name AS TypeName, o.FullTimeHours,
                   (SELECT COUNT(DISTINCT r.ClientId) FROM dbo.T_ServiceRecord r WHERE r.OfficeId = o.OfficeId AND r.ServiceDate >= @f AND r.ServiceDate < @t) AS Clients
            FROM dbo.M_Office o JOIN dbo.M_ServiceType t ON t.ServiceTypeCode = o.ServiceTypeCode WHERE o.IsActive = 1 ORDER BY o.OfficeNo
            """, x => (Id: x.Int("OfficeId"), Name: x.Str("Name"), Type: x.Str("ServiceTypeCode"), TypeName: x.Str("TypeName"),
                Hours: x.Dec("FullTimeHours"), Clients: x.Int("Clients")), ("f", from), ("t", to));
        var rules = db.List("SELECT ServiceTypeCode, JobRole, MinFte, ClientsPerStaff, Basis, Method FROM dbo.M_StaffingRule",
            x => (Type: x.Str("ServiceTypeCode"), Role: x.Str("JobRole"), Min: x.Dec("MinFte"),
                Per: x["ClientsPerStaff"] is DBNull ? (decimal?)null : x.Dec("ClientsPerStaff"), Basis: x.Str("Basis"), Method: x.Str("Method")));
        var hours = db.List("""
            SELECT OfficeId, JobRole, StaffId, SUM(Hours) AS H FROM dbo.T_Shift WHERE WorkDate >= @f AND WorkDate < @t GROUP BY OfficeId, JobRole, StaffId
            """, x => (Office: x.Int("OfficeId"), Role: x.Str("JobRole"), Staff: x.Int("StaffId"), Hours: x.Dec("H")), ("f", from), ("t", to));

        var result = new List<OfficeStaffing>();
        foreach (var o in offices)
        {
            var list = new List<StaffingResult>();
            foreach (var rule in rules.Where(r => r.Type == o.Type))
            {
                var matched = hours.Where(x => x.Office == o.Id && StaffingCalculator.RoleMatches(rule.Role, x.Role)).ToList();
                // 員数:当月にその職種で従事した実人数(兼務可)。常勤換算:延べ時間から換算
                var actual = rule.Method == "員数"
                    ? matched.Select(x => x.Staff).Distinct().Count()
                    : StaffingCalculator.Fte(matched.Sum(x => x.Hours), o.Hours, days);
                var required = StaffingCalculator.Required(rule.Min, rule.Per, o.Clients);
                list.Add(new StaffingResult(rule.Role, required, actual, rule.Basis, rule.Method));
            }
            result.Add(new OfficeStaffing(o.Id, o.Name, o.TypeName, o.Clients, list));
        }
        return result;
    }

    public static DataTable ToTable(IEnumerable<OfficeStaffing> data)
    {
        var dt = new DataTable();
        dt.Columns.Add("事業所");
        dt.Columns.Add("サービス種類");
        dt.Columns.Add("実利用者数", typeof(int));
        dt.Columns.Add("職種");
        dt.Columns.Add("判定方法");
        dt.Columns.Add("必要数", typeof(decimal));
        dt.Columns.Add("実績", typeof(decimal));
        dt.Columns.Add("判定");
        dt.Columns.Add("根拠");
        foreach (var o in data)
            foreach (var r in o.Results)
                dt.Rows.Add(o.OfficeName, o.ServiceType, o.Clients, r.JobRole, r.Method, r.RequiredFte, r.ActualFte, r.Satisfied ? "充足" : "不足", r.Basis);
        return dt;
    }

    /// <summary>給与システム連携用:職員別の月間勤務時間。</summary>
    public DataTable PayrollExport(string month)
    {
        var (from, to) = BillingService.Range(month);
        return db.Table("""
            SELECT @m AS 対象月, s.StaffCode AS 職員コード, s.Name AS 氏名, o.OfficeNo AS 事業所番号, s.EmploymentType AS 勤務形態,
                   COUNT(DISTINCT h.WorkDate) AS 勤務日数, SUM(h.Hours) AS 勤務時間
            FROM dbo.T_Shift h JOIN dbo.M_Staff s ON s.StaffId = h.StaffId JOIN dbo.M_Office o ON o.OfficeId = s.OfficeId
            WHERE h.WorkDate >= @f AND h.WorkDate < @t
            GROUP BY s.StaffCode, s.Name, o.OfficeNo, s.EmploymentType ORDER BY s.StaffCode
            """, ("m", month), ("f", from), ("t", to));
    }
}

namespace CareErp.App;

/// <summary>画面から使うサービスの置き場。起動時に 1 度だけ組み立てる。</summary>
public static class AppServices
{
    public static AppSettings Settings { get; private set; } = null!;
    public static Db Db { get; private set; } = null!;
    public static Session Session { get; } = new();
    public static AuditService Audit { get; private set; } = null!;
    public static AuthService Auth { get; private set; } = null!;
    public static EntityRepository Repo { get; private set; } = null!;
    public static BillingService Billing { get; private set; } = null!;
    public static StaffingService Staffing { get; private set; } = null!;
    public static ComplianceService Compliance { get; private set; } = null!;

    public static void Init(AppSettings settings)
    {
        Settings = settings;
        Db = new Db(settings.ConnectionString);
        Audit = new AuditService(Db, Session);
        Auth = new AuthService(Db, Session, Audit);
        Repo = new EntityRepository(Db, Audit);
        Billing = new BillingService(Db, Audit);
        Staffing = new StaffingService(Db);
        Compliance = new ComplianceService(Db);
    }

    public static string Role => Session.Role;
    public static bool Can(string requiredRole) => Roles.AtLeast(Role, requiredRole);
}

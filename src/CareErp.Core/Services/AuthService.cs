using CareErp.Core.Data;

namespace CareErp.Core.Services;

/// <summary>ログイン認証。5回失敗で15分ロックする。</summary>
public sealed class AuthService(Db db, Session session, AuditService audit)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    public string? Login(string loginId, string password)
    {
        var row = db.List("""
            SELECT StaffId, LoginId, Name, AppRole, OfficeId, PasswordHash, FailedLogins, LockedUntil, RetireDate
            FROM dbo.M_Staff WHERE LoginId = @id
            """, r => new
        {
            Id = r.Int("StaffId"), Login = r.Str("LoginId"), Name = r.Str("Name"), Role = r.Str("AppRole"),
            Office = r.Int("OfficeId"), Hash = r.Str("PasswordHash"), Failed = r.Int("FailedLogins"),
            Locked = r.Date("LockedUntil"), Retired = r.Date("RetireDate"),
        }, ("id", loginId)).FirstOrDefault();

        if (row == null) return "ログインIDまたはパスワードが違います。";
        if (row.Retired is { } rd && rd.Date < DateTime.Today) return "退職済みの職員はログインできません。";
        if (row.Locked is { } lu && lu > DateTime.Now) return $"ロック中です。{lu:HH:mm} 以降に再度お試しください。";

        if (!PasswordHasher.Verify(password, row.Hash))
        {
            var failed = row.Failed + 1;
            db.Execute("UPDATE dbo.M_Staff SET FailedLogins = @f, LockedUntil = @l WHERE StaffId = @id",
                ("f", failed >= MaxFailures ? 0 : failed),
                ("l", failed >= MaxFailures ? DateTime.Now.Add(LockTime) : null), ("id", row.Id));
            session.User = null;
            audit.Write("ログイン失敗", "認証", loginId, $"{failed}回目");
            return failed >= MaxFailures ? "失敗が続いたため15分間ロックしました。" : "ログインIDまたはパスワードが違います。";
        }

        db.Execute("UPDATE dbo.M_Staff SET FailedLogins = 0, LockedUntil = NULL WHERE StaffId = @id", ("id", row.Id));
        session.User = new UserInfo(row.Id, row.Login, row.Name, row.Role, row.Office);
        audit.Write("ログイン", "認証", loginId, null);
        return null;
    }

    public string? ChangePassword(int staffId, string current, string next)
    {
        var hash = db.ScalarAs<string>("SELECT PasswordHash FROM dbo.M_Staff WHERE StaffId = @id", ("id", staffId));
        if (!PasswordHasher.Verify(current, hash)) return "現在のパスワードが違います。";
        return SetPassword(staffId, next);
    }

    public string? SetPassword(int staffId, string next)
    {
        if (PasswordHasher.CheckPolicy(next) is { } err) return err;
        db.Execute("UPDATE dbo.M_Staff SET PasswordHash = @h, FailedLogins = 0, LockedUntil = NULL WHERE StaffId = @id",
            ("h", PasswordHasher.Hash(next)), ("id", staffId));
        audit.Write("パスワード設定", "職員", staffId.ToString(), null);
        return null;
    }
}

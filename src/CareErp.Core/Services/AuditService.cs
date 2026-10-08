using CareErp.Core.Data;

namespace CareErp.Core.Services;

/// <summary>
/// 操作ログ。医療情報システムの安全管理に関するガイドラインが求める「アクセスの記録」に相当し、
/// 利用者情報の閲覧・更新・出力を誰がいつ行ったかを残す。
/// </summary>
public sealed class AuditService(Db db, Session session)
{
    public void Write(string action, string target, string? key, string? detail)
    {
        try
        {
            db.Execute("""
                INSERT INTO dbo.T_AuditLog (LoginId, Action, Target, TargetKey, Detail, Machine)
                VALUES (@u, @a, @t, @k, @d, @m)
                """,
                ("u", session.LoginId), ("a", action), ("t", target), ("k", key),
                ("d", detail is { Length: > 1000 } ? detail[..1000] : detail), ("m", Environment.MachineName));
        }
        catch
        {
            // ログ失敗で業務を止めない
        }
    }
}

namespace CareErp.Core.Services;

/// <summary>ログイン中の利用者。</summary>
public sealed record UserInfo(int StaffId, string LoginId, string Name, string Role, int OfficeId);

public sealed class Session
{
    public UserInfo? User { get; set; }
    public string LoginId => User?.LoginId ?? "system";
    public string Role => User?.Role ?? "";
}

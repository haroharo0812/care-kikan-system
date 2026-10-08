using CareErp.Core.Data;

namespace CareErp.Core.Meta;

public enum FieldKind { Text, Memo, Int, Decimal, Date, DateTime, Time, Bool, Choice, Lookup }

/// <summary>入力項目 1 つ分の定義。画面(入力ダイアログ)と SQL の両方をここから組み立てる。</summary>
public sealed class FieldDef
{
    public FieldDef(string column, string label, FieldKind kind)
    {
        Column = column;
        Label = label;
        Kind = kind;
    }

    public string Column { get; }
    public string Label { get; }
    public FieldKind Kind { get; }
    public bool Required { get; init; }
    public int MaxLength { get; init; }
    public string[]? Choices { get; init; }
    /// <summary>Lookup のときの候補 SQL。1列目=値, 2列目=表示。</summary>
    public string? LookupSql { get; init; }
    public Func<object?>? Default { get; init; }
    public string? Hint { get; init; }
    /// <summary>主キー(手入力キー)で、登録後は変更させない。</summary>
    public bool KeyOnInsertOnly { get; init; }
    public bool ReadOnly { get; init; }
}

/// <summary>入力値の検査結果。Errors があれば保存しない。Warnings は確認のうえ保存可。</summary>
public sealed class ValidationResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public bool Ok => Errors.Count == 0;
}

/// <summary>1 つの業務データ(テーブル)の定義。汎用の一覧・入力画面で扱う。</summary>
public sealed class EntityDef
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Table { get; init; }
    public required string KeyColumn { get; init; }
    public bool KeyIsIdentity { get; init; } = true;
    /// <summary>一覧の SELECT。先頭列はキー(列名は何でもよい)。</summary>
    public required string ListSql { get; init; }
    public required IReadOnlyList<FieldDef> Fields { get; init; }
    public string Group { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>利用者の個人情報を含む(閲覧時もアクセスログを残す)。</summary>
    public bool Sensitive { get; init; }
    public bool AllowInsert { get; init; } = true;
    public bool AllowUpdate { get; init; } = true;
    public bool AllowDelete { get; init; } = true;
    /// <summary>この権限以上でないと編集不可(閲覧は可)。</summary>
    public string EditRole { get; init; } = Roles.Staff;
    public Action<IDictionary<string, object?>, Db, ValidationResult>? Validate { get; init; }
    /// <summary>保存前に値を補完する(期限の自動計算など)。</summary>
    public Action<IDictionary<string, object?>, Db>? BeforeSave { get; init; }
}

public static class Roles
{
    public const string Admin = "管理者";
    public const string Manager = "事業所長";
    public const string Staff = "職員";
    public const string Clerk = "事務";
    public static readonly string[] All = [Admin, Manager, Staff, Clerk];

    /// <summary>権限の強さ。事務は請求・マスタを扱い、職員は記録系を扱う想定で同格とする。</summary>
    public static int Level(string role) => role switch
    {
        Admin => 3,
        Manager => 2,
        Staff or Clerk => 1,
        _ => 0,
    };

    public static bool AtLeast(string role, string required) => Level(role) >= Level(required);
}

using System.Data;
using CareErp.Core.Data;
using CareErp.Core.Services;

namespace CareErp.Core.Meta;

/// <summary>
/// EntityDef に従って登録・更新・削除する汎用リポジトリ。
/// 列名はすべて定義(コード)側の固定値で、利用者の入力が SQL 文字列に入ることはない。
/// </summary>
public sealed class EntityRepository(Db db, AuditService audit)
{
    public DataTable List(EntityDef def)
    {
        var dt = db.Table(def.ListSql);
        if (def.Sensitive) audit.Write("閲覧", def.Title, null, $"{dt.Rows.Count}件");
        return dt;
    }

    public Dictionary<string, object?> Load(EntityDef def, object key)
    {
        var cols = string.Join(", ", def.Fields.Select(f => $"[{f.Column}]"));
        var dt = db.Table($"SELECT {cols} FROM dbo.{def.Table} WHERE [{def.KeyColumn}] = @k", ("k", key));
        if (dt.Rows.Count == 0) throw new InvalidOperationException("対象のデータが見つかりません(他の端末で削除された可能性があります)。");
        var row = dt.Rows[0];
        if (def.Sensitive) audit.Write("閲覧", def.Title, key.ToString(), null);
        return def.Fields.ToDictionary(f => f.Column, f => row[f.Column] is DBNull ? null : row[f.Column]);
    }

    public Dictionary<string, object?> NewValues(EntityDef def)
        => def.Fields.ToDictionary(f => f.Column, f => f.Default?.Invoke());

    public ValidationResult Validate(EntityDef def, IDictionary<string, object?> values)
    {
        var r = new ValidationResult();
        foreach (var f in def.Fields)
        {
            values.TryGetValue(f.Column, out var v);
            if (f.Required && (v == null || v is string s && string.IsNullOrWhiteSpace(s)))
                r.Errors.Add($"「{f.Label}」は必須です。");
            if (f.MaxLength > 0 && v is string str && str.Length > f.MaxLength)
                r.Errors.Add($"「{f.Label}」は{f.MaxLength}文字以内で入力してください。");
            if (f.Kind == FieldKind.Choice && v is string c && c.Length > 0 && f.Choices != null && !f.Choices.Contains(c))
                r.Errors.Add($"「{f.Label}」の値が選択肢にありません。");
        }
        if (r.Ok) def.Validate?.Invoke(values, db, r);
        return r;
    }

    /// <summary>保存してキーを返す。isNew=false のときは key に更新対象のキーを渡す。</summary>
    public object Save(EntityDef def, IDictionary<string, object?> values, bool isNew, object? key = null)
    {
        if (!isNew) values["__key"] = key;
        def.BeforeSave?.Invoke(values, db);
        var check = Validate(def, values);
        if (!check.Ok) throw new ValidationException(check.Errors);

        var fields = def.Fields.Where(f => !f.ReadOnly).ToList();
        if (isNew)
        {
            var insertFields = fields.Where(f => !(def.KeyIsIdentity && f.Column == def.KeyColumn)).ToList();
            var cols = string.Join(", ", insertFields.Select(f => $"[{f.Column}]"));
            var ps = string.Join(", ", insertFields.Select(f => "@" + f.Column));
            var sql = def.KeyIsIdentity
                ? $"INSERT INTO dbo.{def.Table} ({cols}) OUTPUT INSERTED.[{def.KeyColumn}] VALUES ({ps})"
                : $"INSERT INTO dbo.{def.Table} ({cols}) VALUES ({ps}); SELECT @{def.KeyColumn}";
            object? newKey = null;
            db.InTransaction((con, tx) =>
            {
                using var cmd = Db.Command(con, tx, sql, insertFields.Select(f => KeyValuePair.Create(f.Column, Normalize(values[f.Column]))));
                newKey = cmd.ExecuteScalar();
            });
            audit.Write("登録", def.Title, newKey?.ToString(), Summary(def, values));
            return newKey!;
        }
        else
        {
            var updFields = fields.Where(f => f.Column != def.KeyColumn && !f.KeyOnInsertOnly).ToList();
            var set = string.Join(", ", updFields.Select(f => $"[{f.Column}] = @{f.Column}"));
            var sql = $"UPDATE dbo.{def.Table} SET {set} WHERE [{def.KeyColumn}] = @__key";
            var ps = updFields.Select(f => KeyValuePair.Create(f.Column, Normalize(values[f.Column])))
                .Append(KeyValuePair.Create<string, object?>("__key", key));
            var n = 0;
            db.InTransaction((con, tx) =>
            {
                using var cmd = Db.Command(con, tx, sql, ps);
                n = cmd.ExecuteNonQuery();
            });
            if (n == 0) throw new InvalidOperationException("更新対象が見つかりません。");
            audit.Write("更新", def.Title, key?.ToString(), Summary(def, values));
            return key!;
        }
    }

    public void Delete(EntityDef def, object key)
    {
        try
        {
            db.Execute($"DELETE FROM dbo.{def.Table} WHERE [{def.KeyColumn}] = @k", ("k", key));
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 547)
        {
            throw new InvalidOperationException("他のデータから参照されているため削除できません。終了日・状態の更新で対応してください。");
        }
        audit.Write("削除", def.Title, key.ToString(), null);
    }

    private static object? Normalize(object? v) => v switch
    {
        string s when string.IsNullOrWhiteSpace(s) => null,
        string s => s.Trim(),
        _ => v,
    };

    /// <summary>監査ログ用の要約。個人情報を丸ごと残さないよう先頭3項目だけ。</summary>
    private static string Summary(EntityDef def, IDictionary<string, object?> values)
        => string.Join(" / ", def.Fields.Where(f => f.Kind is not FieldKind.Memo).Take(3)
            .Select(f => $"{f.Label}={Fmt(values.TryGetValue(f.Column, out var v) ? v : null)}"));

    private static string Fmt(object? v) => v switch
    {
        null => "",
        DateTime d => d.ToString("yyyy-MM-dd"),
        _ => v.ToString() ?? "",
    };
}

public sealed class ValidationException(IReadOnlyList<string> errors) : Exception(string.Join(Environment.NewLine, errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

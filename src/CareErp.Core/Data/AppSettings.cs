using System.Text.Json;

namespace CareErp.Core.Data;

/// <summary>実行フォルダの appsettings.json。無ければ既定値で作る。</summary>
public sealed class AppSettings
{
    public string ConnectionString { get; set; } =
        @"Server=.\SQLEXPRESS;Database=CareErpDb;Integrated Security=True;TrustServerCertificate=True;Encrypt=False;";

    public string ExportFolder { get; set; } = "";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch
        {
            // 壊れていたら既定値で動かす
        }
        var s = new AppSettings();
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true })); } catch { }
        return s;
    }

    public string ResolveExportFolder()
    {
        var dir = string.IsNullOrWhiteSpace(ExportFolder) ? Path.Combine(AppContext.BaseDirectory, "export") : ExportFolder;
        Directory.CreateDirectory(dir);
        return dir;
    }
}

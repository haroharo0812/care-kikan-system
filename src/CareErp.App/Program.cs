using CareErp.App.Forms;

namespace CareErp.App;

internal static class Program
{
    /// <summary>--shots <フォルダ> で起動したときは全画面を自動で開いて PNG を保存して終了する(動作確認用)。</summary>
    public static bool ShotMode { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var settings = AppSettings.Load();
        AppServices.Init(settings);

        try
        {
            DbInitializer.EnsureDatabase(settings.ConnectionString);
        }
        catch (Exception ex)
        {
            MessageBox.Show("データベースを準備できませんでした。SQL Server(.\\SQLEXPRESS)が起動しているか、appsettings.json の接続文字列を確認してください。\n\n" + ex.Message,
                "起動エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        var shotIndex = Array.IndexOf(args, "--shots");
        if (shotIndex >= 0)
        {
            ShotMode = true;
            var dir = shotIndex + 1 < args.Length ? args[shotIndex + 1] : Path.Combine(AppContext.BaseDirectory, "shots");
            return ScreenShots.Run(dir);
        }

        while (true)
        {
            using (var login = new LoginForm())
                if (login.ShowDialog() != DialogResult.OK) return 0;
            using var main = new MainForm();
            Application.Run(main);
            if (main.DialogResult != DialogResult.Retry) return 0;
            AppServices.Audit.Write("ログアウト", "認証", AppServices.Session.LoginId, null);
            AppServices.Session.User = null;
        }
    }
}

using System.Drawing.Imaging;
using CareErp.App.Forms;

namespace CareErp.App;

/// <summary>動作確認用:管理者でログインし、全画面と代表的な入力ダイアログを順に開いて撮影する。</summary>
internal static class ScreenShots
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new List<string>();
        var err = AppServices.Auth.Login("admin", "Admin1234");
        if (err != null)
        {
            File.WriteAllText(Path.Combine(dir, "result.txt"), "login failed: " + err);
            return 2;
        }

        // ログイン画面
        using (var login = new LoginForm { StartPosition = FormStartPosition.Manual, Location = OffScreen, ShowInTaskbar = false })
        {
            login.Show();
            Pump();
            Capture(login, Path.Combine(dir, "00_ログイン.png"));
            login.Close();
        }

        // 利用者の作業を邪魔しないよう画面外に表示し、画面のコピーではなく DrawToBitmap で描画する
        var main = new MainForm { StartPosition = FormStartPosition.Manual, Location = OffScreen, ShowInTaskbar = false };
        var failures = 0;
        main.Shown += (_, _) =>
        {
            var n = 1;
            foreach (var key in main.ScreenKeys.ToList())
            {
                try
                {
                    main.SelectNode(key);
                    if (key == "billing" && main.Current is BillingView bv) bv.Calculate();
                    Pump();
                    var rows = main.Current is EntityListView lv ? lv.GridView.Rows.Count : -1;
                    Capture(main, Path.Combine(dir, $"{n:00}_{Safe(main.ScreenTitle(key))}.png"));
                    log.Add($"OK  {key,-16} {main.ScreenTitle(key)}{(rows >= 0 ? $"  rows={rows}" : "")}");
                }
                catch (Exception ex)
                {
                    failures++;
                    log.Add($"NG  {key,-16} {ex.GetType().Name}: {ex.Message}");
                }
                n++;
            }

            // 入力ダイアログ:利用者の編集
            Dialog(main, "client", false, Path.Combine(dir, $"{n++:00}_利用者_編集ダイアログ.png"), null, log, ref failures);
            // 身体的拘束:三要件を満たさない登録はエラー
            Dialog(main, "restraint", true, Path.Combine(dir, $"{n++:00}_身体的拘束_三要件エラー.png"), inputs =>
            {
                SetCombo(inputs["ClientId"], 1);
                SetCombo(inputs["OfficeId"], 3);
                ((TextBox)inputs["Method"]).Text = "車いすのY字型抑制帯";
                ((TextBox)inputs["Reason"]).Text = "立ち上がりによる転倒の危険";
                ((TextBox)inputs["DecidedBy"]).Text = "介護リーダー";
                ((CheckBox)inputs["Urgency"]).Checked = true;
            }, log, ref failures);
            // 提供記録:認定期間・サービス種類の突合エラー
            Dialog(main, "record", true, Path.Combine(dir, $"{n++:00}_提供記録_突合エラー.png"), inputs =>
            {
                SetCombo(inputs["ClientId"], 0);
                SetCombo(inputs["OfficeId"], 0);
                SetCombo(inputs["ServiceCodeId"], 10);
                ((DateTimePicker)inputs["ServiceDate"]).Value = new DateTime(2015, 4, 1);
            }, log, ref failures);
            // 事故報告の新規
            Dialog(main, "incident", true, Path.Combine(dir, $"{n++:00}_事故報告_新規.png"), null, log, ref failures);

            File.WriteAllLines(Path.Combine(dir, "result.txt"), log.Prepend($"failures={failures}"));
            main.Close();
        };
        Application.Run(main);
        return failures == 0 ? 0 : 3;
    }

    private static void Dialog(MainForm main, string key, bool isNew, string path, Action<Dictionary<string, Control>>? fill, List<string> log, ref int failures)
    {
        try
        {
            main.SelectNode(key);
            Pump();
            var lv = (EntityListView)main.Current!;
            using var dlg = lv.OpenEditorForShot(isNew);
            dlg.StartPosition = FormStartPosition.Manual;
            dlg.Location = OffScreen;
            dlg.ShowInTaskbar = false;
            dlg.Show(main);
            Pump();
            if (fill != null) dlg.TrySaveForShot(fill);
            Pump();
            Capture(dlg, path);
            log.Add($"OK  dialog:{key}");
            dlg.Close();
        }
        catch (Exception ex)
        {
            failures++;
            log.Add($"NG  dialog:{key} {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void SetCombo(Control c, int index)
    {
        var cb = (ComboBox)c;
        if (cb.Items.Count > index) cb.SelectedIndex = index;
    }

    private static void Pump()
    {
        for (var i = 0; i < 10; i++)
        {
            Application.DoEvents();
            Thread.Sleep(30);
        }
    }

    private static readonly Point OffScreen = new(-6000, 0);

    private static void Capture(Form f, string path)
    {
        Pump();
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(path, ImageFormat.Png);
    }

    private static string Safe(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch == '・' ? '_' : ch));
}

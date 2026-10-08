namespace CareErp.App.Forms;

public sealed class LoginForm : Form
{
    private readonly TextBox _id = new() { Width = 220 };
    private readonly TextBox _pw = new() { Width = 220, UseSystemPasswordChar = true };
    private readonly Label _msg = new() { AutoSize = false, Width = 330, Height = 36, ForeColor = Color.Firebrick };

    public LoginForm()
    {
        Text = "高齢者ケア事業 基幹システム — ログイン";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Icon = Ui.AppIcon;
        ClientSize = new Size(420, 280);
        BackColor = Color.White;

        var title = new Label { Text = "高齢者ケア事業 基幹システム", Font = Ui.TitleFont, ForeColor = Ui.Accent, AutoSize = true, Location = new Point(40, 24) };
        var sub = new Label { Text = "介護保険サービス(居宅・通所・施設・居住系)の業務管理", AutoSize = true, ForeColor = Color.DimGray, Location = new Point(42, 58) };
        var l1 = new Label { Text = "ログインID", AutoSize = true, Location = new Point(42, 100) };
        var l2 = new Label { Text = "パスワード", AutoSize = true, Location = new Point(42, 136) };
        _id.Location = new Point(140, 96);
        _pw.Location = new Point(140, 132);
        _msg.Location = new Point(42, 166);
        var ok = Ui.Button("ログイン", (_, _) => DoLogin(), 110);
        ok.Location = new Point(140, 206);
        var cancel = Ui.Button("終了", (_, _) => Close(), 90);
        cancel.Location = new Point(260, 206);
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = ok;
        CancelButton = cancel;
        var hint = new Label { Text = "初期ユーザー: admin / Admin1234(サンプル職員は Pass1234)", AutoSize = true, Font = Ui.SmallFont, ForeColor = Color.Gray, Location = new Point(42, 250) };
        Controls.AddRange([title, sub, l1, l2, _id, _pw, _msg, ok, cancel, hint]);
    }

    private void DoLogin()
    {
        try
        {
            var err = AppServices.Auth.Login(_id.Text.Trim(), _pw.Text);
            if (err == null)
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            _msg.Text = err;
            _pw.SelectAll();
            _pw.Focus();
        }
        catch (Exception ex)
        {
            _msg.Text = "データベースに接続できません: " + ex.Message;
        }
    }
}

public sealed class PasswordDialog : Form
{
    private readonly TextBox _current = new() { Width = 220, UseSystemPasswordChar = true };
    private readonly TextBox _next = new() { Width = 220, UseSystemPasswordChar = true };
    private readonly TextBox _confirm = new() { Width = 220, UseSystemPasswordChar = true };

    public string CurrentPassword => _current.Text;
    public string NewPassword => _next.Text;

    public PasswordDialog(bool requireCurrent)
    {
        Text = "パスワード設定";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(400, 220);
        var y = 20;
        void Row(string label, Control c, bool visible = true)
        {
            if (!visible) return;
            Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(20, y + 4) });
            c.Location = new Point(150, y);
            Controls.Add(c);
            y += 36;
        }
        Row("現在のパスワード", _current, requireCurrent);
        Row("新しいパスワード", _next);
        Row("確認のため再入力", _confirm);
        Controls.Add(new Label { Text = "8文字以上・英字と数字を含める", AutoSize = true, ForeColor = Color.Gray, Location = new Point(150, y) });
        var ok = Ui.Button("設定", (_, _) =>
        {
            if (_next.Text != _confirm.Text) { Ui.Error(this, "確認用のパスワードが一致しません。"); return; }
            if (PasswordHasher.CheckPolicy(_next.Text) is { } err) { Ui.Error(this, err); return; }
            DialogResult = DialogResult.OK;
            Close();
        });
        ok.Location = new Point(150, 170);
        var cancel = Ui.Button("キャンセル", (_, _) => Close());
        cancel.Location = new Point(260, 170);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}

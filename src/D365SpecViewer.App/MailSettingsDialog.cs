using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>メール通知の設定ダイアログ。パスワードは資格情報マネージャーへ保存する。</summary>
internal sealed class MailSettingsDialog : Form
{
    private readonly MailSettings _settings;

    private readonly CheckBox _enabled;
    private readonly TextBox _host;
    private readonly NumericUpDown _port;
    private readonly CheckBox _startTls;
    private readonly TextBox _from;
    private readonly TextBox _to;
    private readonly TextBox _user;
    private readonly TextBox _password;
    private readonly TextBox _prefix;
    private readonly ComboBox _trigger;
    private readonly CheckBox _attach;
    private readonly Label _passwordState;

    /// <summary>ダイアログを作る。</summary>
    public MailSettingsDialog()
    {
        _settings = MailSettings.Load();

        Text = "メール通知の設定";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(560, 430);
        BackColor = Color.White;
        Font = new Font(UiHelper.UiFont, 9f);

        var lead = new Label
        {
            Text = "更新チェックで要確認が出たときにメールで知らせます。"
                   + "パスワードは設定ファイルではなく Windows の資格情報マネージャー（"
                   + WindowsCredentialStore.SmtpTarget + "）に保存されます。",
            AutoSize = false,
            Size = new Size(520, 40),
            Location = new Point(20, 14),
            ForeColor = SpecColors.SubText,
        };

        _enabled = new CheckBox
        {
            Text = "メール通知を有効にする",
            AutoSize = true,
            Location = new Point(22, 58),
            Checked = _settings.Enabled,
            Font = new Font(UiHelper.UiFont, 9f, FontStyle.Bold),
        };

        _host = Text_(150, 90, 240, _settings.Host);
        _port = new NumericUpDown
        {
            Location = new Point(430, 90),
            Width = 80,
            Minimum = 1,
            Maximum = 65535,
            Value = Math.Clamp(_settings.Port, 1, 65535),
        };

        _startTls = new CheckBox
        {
            Text = "STARTTLS を使う（587 など。465 の暗黙 SSL には未対応）",
            AutoSize = true,
            Location = new Point(150, 122),
            Checked = _settings.UseStartTls,
        };

        _from = Text_(150, 150, 360, _settings.From);
        _to = Text_(150, 182, 360, string.Join(", ", _settings.To));
        _user = Text_(150, 214, 360, _settings.UserName);

        _password = Text_(150, 246, 240, "");
        _password.UseSystemPasswordChar = true;

        var stored = OperatingSystem.IsWindows() && WindowsCredentialStore.Exists(WindowsCredentialStore.SmtpTarget);
        _passwordState = new Label
        {
            Text = stored ? "保存済み（変更する場合のみ入力）" : "未設定",
            AutoSize = true,
            Location = new Point(400, 249),
            ForeColor = stored ? SpecColors.PowerPlatform : SpecColors.SubText,
        };

        _prefix = Text_(150, 278, 240, _settings.SubjectPrefix);

        _trigger = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(150, 310),
            Width = 240,
        };
        _trigger.Items.AddRange(["要確認があるときだけ送る", "毎回送る", "送らない"]);
        _trigger.SelectedIndex = _settings.Trigger switch
        {
            MailTrigger.Always => 1,
            MailTrigger.Never => 2,
            _ => 0,
        };

        _attach = new CheckBox
        {
            Text = "HTML 報告書を添付する",
            AutoSize = true,
            Location = new Point(150, 342),
            Checked = _settings.AttachReport,
        };

        var test = UiHelper.CreateButton("テスト送信", 110);
        test.Location = new Point(20, 380);
        test.Click += (_, _) => SendTest();

        var ok = UiHelper.CreateButton("保存", 100);
        ok.Location = new Point(340, 380);
        ok.Click += (_, _) => SaveAndClose();

        var cancel = UiHelper.CreateButton("キャンセル", 100);
        cancel.Location = new Point(448, 380);
        cancel.DialogResult = DialogResult.Cancel;

        Controls.AddRange(
        [
            lead, _enabled,
            Caption("SMTP サーバー", 22, 93), _host, Caption("ポート", 388, 93), _port,
            _startTls,
            Caption("差出人", 22, 153), _from,
            Caption("宛先（カンマ区切り）", 22, 185), _to,
            Caption("認証ユーザー名", 22, 217), _user,
            Caption("パスワード", 22, 249), _password, _passwordState,
            Caption("件名の先頭", 22, 281), _prefix,
            Caption("送る条件", 22, 313), _trigger,
            _attach, test, ok, cancel,
        ]);

        CancelButton = cancel;
    }

    private MailSettings Collect()
    {
        _settings.Enabled = _enabled.Checked;
        _settings.Host = _host.Text.Trim();
        _settings.Port = (int)_port.Value;
        _settings.UseStartTls = _startTls.Checked;
        _settings.From = _from.Text.Trim();
        _settings.To = _to.Text
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        _settings.UserName = _user.Text.Trim();
        _settings.SubjectPrefix = _prefix.Text.Trim();
        _settings.Trigger = _trigger.SelectedIndex switch
        {
            1 => MailTrigger.Always,
            2 => MailTrigger.Never,
            _ => MailTrigger.OnFindings,
        };
        _settings.AttachReport = _attach.Checked;
        return _settings;
    }

    private bool StorePassword()
    {
        if (_password.Text.Length == 0)
        {
            return true;
        }

        if (!OperatingSystem.IsWindows())
        {
            MessageBox.Show(this, "この OS では資格情報マネージャーを使えません。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (!WindowsCredentialStore.Save(WindowsCredentialStore.SmtpTarget, _user.Text.Trim(), _password.Text))
        {
            MessageBox.Show(this, "資格情報の保存に失敗しました。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        _password.Clear();
        _passwordState.Text = "保存済み（変更する場合のみ入力）";
        _passwordState.ForeColor = SpecColors.PowerPlatform;
        return true;
    }

    private void SendTest()
    {
        var settings = Collect();
        if (!settings.IsComplete)
        {
            MessageBox.Show(
                this,
                "有効化のうえ、サーバー・差出人・宛先を入力してください。",
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        if (!StorePassword())
        {
            return;
        }

        Cursor = Cursors.WaitCursor;
        var (sent, message) = MailNotifier.SendTest(settings);
        Cursor = Cursors.Default;

        MessageBox.Show(this, message, "テスト送信", MessageBoxButtons.OK,
            sent ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void SaveAndClose()
    {
        var settings = Collect();
        if (settings.Enabled && !settings.IsComplete)
        {
            MessageBox.Show(
                this,
                "有効にする場合は、サーバー・差出人・宛先が必要です。",
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        if (!StorePassword())
        {
            return;
        }

        try
        {
            settings.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"設定を保存できませんでした。{Environment.NewLine}{ex.Message}", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    /// <summary>設定の要約（画面表示用）。</summary>
    public static string Describe()
    {
        var s = MailSettings.Load();
        if (!s.Enabled || !s.IsComplete)
        {
            return "メール通知なし";
        }

        var when = s.Trigger switch
        {
            MailTrigger.Always => "毎回",
            MailTrigger.Never => "送らない",
            _ => "要確認時",
        };

        return $"メール通知 {when} → {string.Join(", ", s.To)}";
    }

    private static TextBox Text_(int x, int y, int width, string value)
        => new() { Location = new Point(x, y), Width = width, Text = value };

    private static Label Caption(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        Location = new Point(x, y),
    };
}

using D365SpecViewer.Core;

namespace D365SpecViewer.Cli;

/// <summary>メール通知の設定とテスト送信を対話式で行う。</summary>
internal static class MailConsole
{
    /// <summary>設定ウィザード。</summary>
    public static int Setup()
    {
        var settings = MailSettings.Load();

        Console.WriteLine("メール通知の設定");
        Console.WriteLine(new string('-', 60));
        Console.WriteLine("Enter だけ押すと、括弧内の現在値をそのまま使います。");
        Console.WriteLine();

        settings.Host = Ask("SMTP サーバー", settings.Host);
        settings.Port = AskInt("ポート（STARTTLS は 587、暗号化なしは 25）", settings.Port);
        settings.UseStartTls = AskYesNo("STARTTLS を使う", settings.UseStartTls);
        settings.From = Ask("差出人アドレス", settings.From);
        settings.To = Ask("宛先アドレス（複数はカンマ区切り）", string.Join(",", settings.To))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        settings.UserName = Ask("SMTP 認証のユーザー名（不要なら空のまま）", settings.UserName);
        settings.SubjectPrefix = Ask("件名の先頭に付ける文字列", settings.SubjectPrefix);

        Console.WriteLine();
        Console.WriteLine("送る条件: 1 = 要確認があるときだけ ／ 2 = 毎回 ／ 3 = 送らない");
        settings.Trigger = AskInt("選択", settings.Trigger switch
        {
            MailTrigger.Always => 2,
            MailTrigger.Never => 3,
            _ => 1,
        }) switch
        {
            2 => MailTrigger.Always,
            3 => MailTrigger.Never,
            _ => MailTrigger.OnFindings,
        };

        settings.AttachReport = AskYesNo("HTML 報告書を添付する", settings.AttachReport);
        settings.Enabled = AskYesNo("メール通知を有効にする", true);

        if (settings.UserName.Length > 0)
        {
            Console.WriteLine();
            Console.WriteLine("SMTP のパスワードを入力してください（画面には表示されません）。");
            Console.WriteLine("入力した値は設定ファイルではなく Windows の資格情報マネージャーに保存されます。");
            Console.WriteLine($"保存先の名前: {WindowsCredentialStore.SmtpTarget}");
            Console.WriteLine("変更しない場合は何も入力せず Enter を押してください。");
            Console.Write("パスワード: ");
            var password = ReadSecret();
            Console.WriteLine();

            if (password.Length > 0)
            {
                if (!OperatingSystem.IsWindows())
                {
                    Console.Error.WriteLine("この OS では資格情報マネージャーを使えません。");
                    return 2;
                }

                if (!WindowsCredentialStore.Save(WindowsCredentialStore.SmtpTarget, settings.UserName, password))
                {
                    Console.Error.WriteLine("資格情報の保存に失敗しました。");
                    return 2;
                }

                Console.WriteLine("パスワードを資格情報マネージャーに保存しました。");
            }
            else if (OperatingSystem.IsWindows() && !WindowsCredentialStore.Exists(WindowsCredentialStore.SmtpTarget))
            {
                Console.WriteLine("※ パスワードが未設定です。認証が必要なサーバーでは送信できません。");
            }
        }

        settings.Save();
        Console.WriteLine();
        Console.WriteLine($"設定を保存しました: {MailSettings.SettingsPath}");
        Console.WriteLine("テスト送信するには d365speccheck --mail-test を実行してください。");
        return 0;
    }

    /// <summary>SMTP のパスワードだけを登録する。</summary>
    public static int SetPassword()
    {
        var settings = MailSettings.Load();
        if (settings.Host.Length == 0)
        {
            Console.Error.WriteLine("メール通知が未設定です。先に d365speccheck --mail-setup を実行してください。");
            return 2;
        }

        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("この OS では資格情報マネージャーを使えません。");
            return 2;
        }

        Console.WriteLine($"サーバー  : {settings.Host}:{settings.Port}（STARTTLS {(settings.UseStartTls ? "あり" : "なし")}）");
        Console.WriteLine($"ユーザー名: {(settings.UserName.Length > 0 ? settings.UserName : "（認証なし）")}");
        Console.WriteLine($"保存先    : Windows 資格情報マネージャー {WindowsCredentialStore.SmtpTarget}");
        Console.WriteLine();

        if (settings.UserName.Length == 0)
        {
            Console.WriteLine("認証なしの設定のため、パスワードは不要です。");
            return 0;
        }

        Console.WriteLine("パスワード（Gmail の場合はアプリ パスワード）を入力してください。画面には表示されません。");
        Console.Write("パスワード: ");
        var password = ReadSecret();
        Console.WriteLine();

        if (password.Length == 0)
        {
            Console.Error.WriteLine("入力がなかったため、何も変更していません。");
            return 2;
        }

        if (!WindowsCredentialStore.Save(WindowsCredentialStore.SmtpTarget, settings.UserName, password))
        {
            Console.Error.WriteLine("資格情報の保存に失敗しました。");
            return 2;
        }

        Console.WriteLine("保存しました。テスト送信します...");
        var (sent, message) = MailNotifier.SendTest(settings);
        Console.WriteLine(message);
        return sent ? 0 : 2;
    }

    /// <summary>テスト送信。</summary>
    public static int Test()
    {
        var settings = MailSettings.Load();
        if (!settings.IsComplete)
        {
            Console.Error.WriteLine("メール通知が未設定です。d365speccheck --mail-setup を実行してください。");
            return 2;
        }

        Console.WriteLine($"{settings.Host}:{settings.Port} へテストメールを送ります...");
        var (sent, message) = MailNotifier.SendTest(settings);
        Console.WriteLine(message);
        return sent ? 0 : 2;
    }

    private static string Ask(string label, string current)
    {
        Console.Write($"{label}" + (current.Length > 0 ? $"（{current}）" : "") + ": ");
        var input = Console.ReadLine() ?? "";
        return input.Trim().Length > 0 ? input.Trim() : current;
    }

    private static int AskInt(string label, int current)
    {
        Console.Write($"{label}（{current}）: ");
        var input = Console.ReadLine();
        return int.TryParse(input, out var n) ? n : current;
    }

    private static bool AskYesNo(string label, bool current)
    {
        Console.Write($"{label}? [y/n]（{(current ? "y" : "n")}）: ");
        var input = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
        return input switch
        {
            "y" or "yes" => true,
            "n" or "no" => false,
            _ => current,
        };
    }

    /// <summary>画面に出さずに 1 行読む。</summary>
    private static string ReadSecret()
    {
        var value = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                {
                    value.Length--;
                    Console.Write("\b \b");
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                value.Append(key.KeyChar);
                Console.Write('*');
            }
        }

        return value.ToString();
    }
}

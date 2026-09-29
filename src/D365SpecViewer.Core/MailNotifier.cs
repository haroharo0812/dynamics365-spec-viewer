using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace D365SpecViewer.Core;

/// <summary>メールを送る条件。</summary>
public enum MailTrigger
{
    /// <summary>要確認があるときだけ送る。</summary>
    OnFindings,

    /// <summary>毎回送る。</summary>
    Always,

    /// <summary>送らない。</summary>
    Never,
}

/// <summary>メール通知の設定。パスワードはここには入れず、資格情報マネージャーに預ける。</summary>
public sealed class MailSettings
{
    /// <summary>通知を使うか。</summary>
    public bool Enabled { get; set; }

    /// <summary>SMTP サーバー。</summary>
    public string Host { get; set; } = "";

    /// <summary>ポート。STARTTLS は 587、暗号化なしは 25 が一般的。</summary>
    public int Port { get; set; } = 587;

    /// <summary>STARTTLS を使うか。</summary>
    public bool UseStartTls { get; set; } = true;

    /// <summary>SMTP 認証のユーザー名。空なら認証しない。</summary>
    public string UserName { get; set; } = "";

    /// <summary>差出人。</summary>
    public string From { get; set; } = "";

    /// <summary>宛先（複数可）。</summary>
    public List<string> To { get; set; } = [];

    /// <summary>件名の先頭に付ける文字列。</summary>
    public string SubjectPrefix { get; set; } = "[D365仕様]";

    /// <summary>送る条件。</summary>
    public MailTrigger Trigger { get; set; } = MailTrigger.OnFindings;

    /// <summary>HTML 報告書を添付するか。</summary>
    public bool AttachReport { get; set; } = true;

    /// <summary>設定ファイルの場所。</summary>
    public static string SettingsPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "D365SpecViewer",
        "mail.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>設定を読む。無ければ既定値。</summary>
    public static MailSettings Load(string? path = null)
    {
        try
        {
            var p = path ?? SettingsPath;
            return File.Exists(p)
                ? JsonSerializer.Deserialize<MailSettings>(File.ReadAllText(p), Options) ?? new MailSettings()
                : new MailSettings();
        }
        catch (Exception)
        {
            return new MailSettings();
        }
    }

    /// <summary>設定を保存する。</summary>
    public void Save(string? path = null)
    {
        var p = path ?? SettingsPath;
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);

        // 既存ファイルの上書きが効かない環境があるため、消してから書く
        if (File.Exists(p))
        {
            File.Delete(p);
        }

        File.WriteAllText(p, JsonSerializer.Serialize(this, Options), new UTF8Encoding(false));
    }

    /// <summary>送信できる設定になっているか。</summary>
    public bool IsComplete =>
        Enabled && Host.Length > 0 && Port > 0 && From.Length > 0 && To.Count > 0;

    /// <summary>この結果でメールを送るべきか。</summary>
    public bool ShouldSend(int reviewCount) => Trigger switch
    {
        MailTrigger.Never => false,
        MailTrigger.Always => IsComplete,
        _ => IsComplete && reviewCount > 0,
    };
}

/// <summary>更新チェックの結果をメールで知らせる。</summary>
public static class MailNotifier
{
    /// <summary>件名を組み立てる。</summary>
    public static string BuildSubject(MailSettings settings, UpdateRunResult result)
    {
        var head = result.ReviewCount > 0
            ? $"要確認 {result.ReviewCount} 件"
            : "要確認なし";

        if (result.FailedCount > 0)
        {
            head += $"（取得失敗 {result.FailedCount} 件）";
        }

        var stamp = result.Current.FetchedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        var prefix = settings.SubjectPrefix.Length > 0 ? settings.SubjectPrefix + " " : "";
        return $"{prefix}{head}　Dynamics 365 出典の更新チェック（{stamp}）";
    }

    /// <summary>本文を組み立てる。</summary>
    public static string BuildBody(UpdateRunResult result, string? reportPath)
    {
        var sb = new StringBuilder();
        sb.Append(UpdateReport.BuildText(result.Current, result.Findings));
        sb.AppendLine();
        sb.AppendLine($"スナップショット: {result.SavedPath}");
        if (reportPath is not null)
        {
            sb.AppendLine($"報告書          : {reportPath}");
        }

        sb.AppendLine();
        sb.AppendLine("このメールは Dynamics 365 調査結果ビューアーの更新チェック（d365speccheck）が自動送信しています。");
        return sb.ToString();
    }

    /// <summary>結果をメールで送る。</summary>
    /// <returns>送ったかどうかと、その理由。</returns>
    public static (bool Sent, string Message) Send(
        MailSettings settings, UpdateRunResult result, string? reportPath, string? password = null)
    {
        if (!settings.ShouldSend(result.ReviewCount))
        {
            return (false, settings.IsComplete ? "送信条件に当てはまらないため送信しませんでした。" : "メール通知が設定されていません。");
        }

        return SendMessage(
            settings,
            BuildSubject(settings, result),
            BuildBody(result, reportPath),
            settings.AttachReport ? reportPath : null,
            password);
    }

    /// <summary>テストメールを送る。</summary>
    public static (bool Sent, string Message) SendTest(MailSettings settings, string? password = null)
    {
        if (!settings.IsComplete)
        {
            return (false, "サーバー・差出人・宛先を設定してください。");
        }

        return SendMessage(
            settings,
            $"{settings.SubjectPrefix} テスト送信",
            "Dynamics 365 調査結果ビューアーの更新チェックからのテストメールです。"
            + Environment.NewLine
            + "このメールが届いていれば、要確認が出たときに同じ経路で通知されます。",
            null,
            password);
    }

    private static (bool Sent, string Message) SendMessage(
        MailSettings settings, string subject, string body, string? attachment, string? password)
    {
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(settings.From),
                Subject = subject,
                Body = body,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8,
            };

            foreach (var to in settings.To.Where(t => t.Trim().Length > 0))
            {
                message.To.Add(to.Trim());
            }

            Attachment? file = null;
            if (attachment is not null && File.Exists(attachment))
            {
                file = new Attachment(attachment);
                message.Attachments.Add(file);
            }

            using var client = new SmtpClient(settings.Host, settings.Port)
            {
                EnableSsl = settings.UseStartTls,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 60000,
            };

            if (settings.UserName.Length > 0)
            {
                client.Credentials = new NetworkCredential(settings.UserName, password ?? ReadStoredPassword());
                client.UseDefaultCredentials = false;
            }

            client.Send(message);
            file?.Dispose();
            return (true, $"{message.To.Count} 件の宛先に送信しました。");
        }
        catch (SmtpException ex)
        {
            return (false, $"SMTP エラー: {ex.StatusCode} {ex.Message}");
        }
        catch (Exception ex)
        {
            return (false, $"送信に失敗しました: {ex.Message}");
        }
    }

    private static string ReadStoredPassword()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "";
        }

        return WindowsCredentialStore.Read(WindowsCredentialStore.SmtpTarget)?.Secret ?? "";
    }
}

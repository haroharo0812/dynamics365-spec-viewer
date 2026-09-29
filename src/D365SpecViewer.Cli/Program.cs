using System.Globalization;
using System.Text;
using D365SpecViewer.Core;

namespace D365SpecViewer.Cli;

/// <summary>
/// 更新チェックをコマンドラインから実行する。タスクスケジューラからの定期実行を想定している。
/// 終了コード: 0 = 要確認なし ／ 1 = 要確認あり ／ 2 = エラー。
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        var options = CommandOptions.Parse(args);
        if (options.ShowHelp)
        {
            Console.WriteLine(CommandOptions.HelpText);
            return 0;
        }

        try
        {
            if (options.MailSetup)
            {
                return MailConsole.Setup();
            }

            if (options.MailPassword)
            {
                return MailConsole.SetPassword();
            }

            if (options.MailTest)
            {
                return MailConsole.Test();
            }

            return await RunAsync(options);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"エラー: {ex.Message}");
            Log(options, $"エラー: {ex}");
            return 2;
        }
    }

    private static async Task<int> RunAsync(CommandOptions options)
    {
        var folder = SpecWorkspaceLoader.ResolveFolder(options.SpecFolder);
        if (folder is null)
        {
            Console.Error.WriteLine("成果物フォルダー（dynamics365-spec-sheets）が見つかりません。--folder で指定してください。");
            return 2;
        }

        var workspace = SpecWorkspaceLoader.Load(folder);
        foreach (var w in workspace.Warnings)
        {
            Console.Error.WriteLine($"警告: {w}");
        }

        if (workspace.Sources.Count == 0)
        {
            Console.Error.WriteLine("出典が読み込めませんでした。");
            return 2;
        }

        if (!options.Quiet)
        {
            Console.WriteLine($"成果物: {folder}");
            Console.WriteLine($"出典 {workspace.Sources.Count} 件を取得します（同時 {options.Parallelism} 本）...");
        }

        using var cts = new CancellationTokenSource(options.Timeout);
        using var client = LearnFetcher.CreateClient();

        var progress = options.Quiet
            ? null
            : new Progress<(int Done, int Total)>(p =>
            {
                if (p.Done % 10 == 0 || p.Done == p.Total)
                {
                    Console.WriteLine($"  {p.Done} / {p.Total}");
                }
            });

        var result = await UpdateRunner.RunAsync(
            workspace, client, options.Parallelism, progress, options.SnapshotFolder, cts.Token);

        var text = UpdateReport.BuildText(result.Current, result.Findings);
        if (!options.Quiet)
        {
            Console.WriteLine();
            Console.WriteLine(text);
        }

        var reportPath = WriteReports(options, result, text);
        Log(options, UpdateReport.BuildSummaryLine(result.Current, result.Findings));

        if (!options.Quiet)
        {
            Console.WriteLine($"スナップショット: {result.SavedPath}");
            Console.WriteLine($"報告書          : {reportPath}");
        }

        if (!options.NoMail)
        {
            var mail = MailSettings.Load();
            var (sent, message) = MailNotifier.Send(mail, result, reportPath);
            if (sent || mail.IsComplete)
            {
                Log(options, $"メール通知: {message}");
                if (!options.Quiet)
                {
                    Console.WriteLine($"メール通知    : {message}");
                }

                if (!sent && mail.ShouldSend(result.ReviewCount))
                {
                    Console.Error.WriteLine($"メール通知に失敗しました: {message}");
                }
            }
        }

        if (result.ReviewCount > 0 && options.OpenReport)
        {
            OpenInBrowser(reportPath);
        }

        return result.ReviewCount > 0 ? 1 : 0;
    }

    private static string WriteReports(CommandOptions options, UpdateRunResult result, string text)
    {
        var dir = options.ReportFolder ?? Path.Combine(
            options.SnapshotFolder ?? SnapshotStore.DefaultFolder, "reports");
        Directory.CreateDirectory(dir);

        var stamp = result.Current.FetchedAt.LocalDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var html = UpdateReport.BuildHtml(result.Current, result.Findings);

        File.WriteAllText(Path.Combine(dir, $"report-{stamp}.html"), html, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, $"report-{stamp}.txt"), text, new UTF8Encoding(true));

        var latest = Path.Combine(dir, "latest-report.html");
        File.WriteAllText(latest, html, new UTF8Encoding(false));
        return latest;
    }

    private static void Log(CommandOptions options, string line)
    {
        try
        {
            var dir = options.ReportFolder ?? Path.Combine(
                options.SnapshotFolder ?? SnapshotStore.DefaultFolder, "reports");
            Directory.CreateDirectory(dir);

            // 追記が効かない環境があるので、読み直して書き直す（行数の少ないログなので十分）
            var path = Path.Combine(dir, "check.log");
            var entry = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}\t{line}{Environment.NewLine}";
            var body = File.Exists(path) ? File.ReadAllText(path) + entry : entry;
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.WriteAllText(path, body, new UTF8Encoding(true));
        }
        catch (Exception)
        {
            // ログが書けなくても本体の結果には影響させない
        }
    }

    private static void OpenInBrowser(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"報告書を開けませんでした: {ex.Message}");
        }
    }
}

/// <summary>コマンドライン引数。</summary>
internal sealed class CommandOptions
{
    /// <summary>使い方。</summary>
    public const string HelpText = """
        Dynamics 365 調査結果 更新チェック

        使い方: d365speccheck [オプション]

          --folder <パス>     成果物フォルダー（dynamics365-spec-sheets）
          --snapshots <パス>  スナップショットの保存先（既定: %APPDATA%\D365SpecViewer\learn-snapshots）
          --reports <パス>    報告書の出力先（既定: スナップショット保存先の reports）
          --parallel <数>     同時取得数（既定: 4）
          --timeout <分>      全体のタイムアウト（既定: 20）
          --open              要確認があれば報告書をブラウザーで開く
          --quiet             進捗と本文を出力しない（タスクスケジューラ向け）
          --no-mail           メール通知を行わない
          --mail-setup        メール通知の設定を対話式で行う（パスワードは資格情報マネージャーへ）
          --mail-password     SMTP のパスワードだけを登録する（他の設定は変更しない）
          --mail-test         設定内容でテストメールを 1 通送る
          --help              この説明を表示

        終了コード: 0 = 要確認なし ／ 1 = 要確認あり ／ 2 = エラー
        """;

    /// <summary>成果物フォルダー。</summary>
    public string? SpecFolder { get; private set; }

    /// <summary>スナップショットの保存先。</summary>
    public string? SnapshotFolder { get; private set; }

    /// <summary>報告書の出力先。</summary>
    public string? ReportFolder { get; private set; }

    /// <summary>同時取得数。</summary>
    public int Parallelism { get; private set; } = 4;

    /// <summary>全体のタイムアウト。</summary>
    public TimeSpan Timeout { get; private set; } = TimeSpan.FromMinutes(20);

    /// <summary>要確認があれば報告書を開くか。</summary>
    public bool OpenReport { get; private set; }

    /// <summary>出力を抑えるか。</summary>
    public bool Quiet { get; private set; }

    /// <summary>使い方を表示するか。</summary>
    public bool ShowHelp { get; private set; }

    /// <summary>メール通知の設定を行うか。</summary>
    public bool MailSetup { get; private set; }

    /// <summary>テストメールを送るか。</summary>
    public bool MailTest { get; private set; }

    /// <summary>SMTP のパスワードだけを登録するか。</summary>
    public bool MailPassword { get; private set; }

    /// <summary>メール通知を行わないか。</summary>
    public bool NoMail { get; private set; }

    /// <summary>引数を解釈する。</summary>
    public static CommandOptions Parse(string[] args)
    {
        var o = new CommandOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i].ToLowerInvariant();
            string Next() => i + 1 < args.Length ? args[++i] : "";

            switch (a)
            {
                case "--folder" or "-f":
                    o.SpecFolder = Next();
                    break;
                case "--snapshots":
                    o.SnapshotFolder = Next();
                    break;
                case "--reports":
                    o.ReportFolder = Next();
                    break;
                case "--parallel" or "-p":
                    o.Parallelism = int.TryParse(Next(), out var n) ? Math.Clamp(n, 1, 16) : 4;
                    break;
                case "--timeout":
                    o.Timeout = int.TryParse(Next(), out var m) ? TimeSpan.FromMinutes(Math.Clamp(m, 1, 180)) : o.Timeout;
                    break;
                case "--open":
                    o.OpenReport = true;
                    break;
                case "--quiet" or "-q":
                    o.Quiet = true;
                    break;
                case "--mail-setup":
                    o.MailSetup = true;
                    break;
                case "--mail-test":
                    o.MailTest = true;
                    break;
                case "--mail-password":
                    o.MailPassword = true;
                    break;
                case "--no-mail":
                    o.NoMail = true;
                    break;
                case "--help" or "-h" or "/?":
                    o.ShowHelp = true;
                    break;
                default:
                    if (!a.StartsWith('-') && o.SpecFolder is null)
                    {
                        o.SpecFolder = args[i];
                    }

                    break;
            }
        }

        return o;
    }
}

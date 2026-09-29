using System.Diagnostics;
using System.Text;

namespace D365SpecViewer.App;

/// <summary>更新チェックの繰り返し方。</summary>
internal enum AutoCheckFrequency
{
    /// <summary>毎日。</summary>
    Daily,

    /// <summary>毎週（曜日を指定）。</summary>
    Weekly,

    /// <summary>毎月 1 日。</summary>
    Monthly,
}

/// <summary>Windows タスクスケジューラへの登録を扱う。</summary>
/// <remarks>
/// schtasks.exe の出力は日本語環境では cp932 になり .NET では既定で読めないため、
/// 出力の解析はせず「終了コードで存在を判定し、予定の説明はこちら側で保存する」方針にしている。
/// </remarks>
internal static class AutoCheckTask
{
    /// <summary>登録するタスク名。</summary>
    public const string TaskName = "D365SpecViewer 更新チェック";

    /// <summary>定期実行に使う CLI の場所を探す。</summary>
    public static string? FindCli()
    {
        var names = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "cli", "d365speccheck.exe"),
            Path.Combine(AppContext.BaseDirectory, "d365speccheck.exe"),
        };

        foreach (var n in names)
        {
            if (File.Exists(n))
            {
                return n;
            }
        }

        // 開発時（bin を掘らずに動かしている場合）はソースツリーから探す
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            foreach (var config in new[] { "Release", "Debug" })
            {
                var candidate = Path.Combine(
                    dir.FullName, "src", "D365SpecViewer.Cli", "bin", config, "net10.0", "d365speccheck.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>タスクが登録されているか。</summary>
    public static bool IsRegistered() => Run($"/Query /TN \"{TaskName}\"").ExitCode == 0;

    /// <summary>タスクを登録する（既存があれば置き換える）。</summary>
    public static (bool Ok, string Message) Register(
        AutoCheckFrequency frequency, DayOfWeek day, TimeSpan time, string specFolder, bool openReport)
    {
        var cli = FindCli();
        if (cli is null)
        {
            return (false, "定期実行用の d365speccheck.exe が見つかりません。ソリューションをビルドしてください。");
        }

        var arguments = new StringBuilder();
        arguments.Append("--quiet");
        if (specFolder.Length > 0)
        {
            arguments.Append(" --folder \\\"").Append(specFolder).Append("\\\"");
        }

        if (openReport)
        {
            arguments.Append(" --open");
        }

        var schedule = frequency switch
        {
            AutoCheckFrequency.Daily => "/SC DAILY",
            AutoCheckFrequency.Monthly => "/SC MONTHLY /D 1",
            _ => $"/SC WEEKLY /D {EnglishDay(day)}",
        };

        var command = $"/Create /F /TN \"{TaskName}\" /TR \"\\\"{cli}\\\" {arguments}\" {schedule} /ST {time:hh\\:mm}";
        var result = Run(command);
        return result.ExitCode == 0
            ? (true, "登録しました。")
            : (false, $"登録に失敗しました（schtasks 終了コード {result.ExitCode}）。");
    }

    /// <summary>タスクを削除する。</summary>
    public static (bool Ok, string Message) Unregister()
    {
        var result = Run($"/Delete /F /TN \"{TaskName}\"");
        return result.ExitCode == 0
            ? (true, "解除しました。")
            : (false, $"解除に失敗しました（schtasks 終了コード {result.ExitCode}）。");
    }

    /// <summary>タスクスケジューラを開く。</summary>
    public static void OpenTaskScheduler()
        => Process.Start(new ProcessStartInfo("mmc.exe", "taskschd.msc") { UseShellExecute = true });

    private static string EnglishDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Sunday => "SUN",
        DayOfWeek.Monday => "MON",
        DayOfWeek.Tuesday => "TUE",
        DayOfWeek.Wednesday => "WED",
        DayOfWeek.Thursday => "THU",
        DayOfWeek.Friday => "FRI",
        _ => "SAT",
    };

    private static (int ExitCode, string Output) Run(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });

            if (process is null)
            {
                return (-1, "");
            }

            process.WaitForExit(20000);
            return (process.ExitCode, "");
        }
        catch (Exception)
        {
            return (-1, "");
        }
    }
}

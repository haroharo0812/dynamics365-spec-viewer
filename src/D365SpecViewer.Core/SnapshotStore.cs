using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace D365SpecViewer.Core;

/// <summary>1 回の取得結果。JSON ファイル 1 本に対応する。</summary>
public sealed class SnapshotSet
{
    /// <summary>ファイル形式の版。</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>
    /// 本文の取り出し方の版。異なる版どうしは本文を比較しない。
    /// 既定値を持たせないのは、この項目が無い古いファイルを「版が違う」と判定させるため。
    /// </summary>
    public int ExtractorVersion { get; init; }

    /// <summary>取得日時。</summary>
    public DateTimeOffset FetchedAt { get; init; }

    /// <summary>取得元になった成果物フォルダー。</summary>
    public string SpecFolder { get; init; } = "";

    /// <summary>成果物の調査基準日。</summary>
    public DateTimeOffset? BaselineDate { get; init; }

    /// <summary>取得したページ。</summary>
    public IReadOnlyList<PageSnapshot> Pages { get; init; } = [];

    /// <summary>出典番号からページを引く。</summary>
    public PageSnapshot? Find(string documentKey, int no)
        => Pages.FirstOrDefault(p => p.DocumentKey == documentKey && p.No == no);
}

/// <summary>取得結果を JSON ファイルで保存・読み出しする。</summary>
public static class SnapshotStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // 日本語を \uXXXX に落とさない（人が読めるファイルにする）
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>既定の保存先（%APPDATA%\D365SpecViewer\learn-snapshots）。</summary>
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "D365SpecViewer",
        "learn-snapshots");

    /// <summary>最新の取得結果のファイル名。</summary>
    public const string LatestFileName = "latest.json";

    /// <summary>最新の取得結果を読む。存在しない・壊れている場合は null。</summary>
    /// <remarks>
    /// タスクスケジューラから実行した場合に既存ファイルの上書きが効かない環境があるため、
    /// 可変の latest.json ではなく、毎回新しい名前で書かれる履歴の最新を優先して読む。
    /// </remarks>
    public static SnapshotSet? LoadLatest(string? folder = null)
    {
        foreach (var file in HistoryFiles(folder))
        {
            if (Load(file) is { } fromHistory)
            {
                return fromHistory;
            }
        }

        return Load(Path.Combine(folder ?? DefaultFolder, LatestFileName));
    }

    /// <summary>指定したファイルを読む。</summary>
    public static SnapshotSet? Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<SnapshotSet>(File.ReadAllText(path), Options)
                : null;
        }
        catch (Exception)
        {
            // 壊れたスナップショットは無かったものとして扱う
            return null;
        }
    }

    /// <summary>取得結果を保存する。latest.json と履歴の 2 本を書く。</summary>
    /// <returns>latest.json のパス。</returns>
    public static string Save(SnapshotSet set, string? folder = null)
    {
        var dir = folder ?? DefaultFolder;
        var history = Path.Combine(dir, "history");
        Directory.CreateDirectory(history);

        var json = JsonSerializer.Serialize(set, Options);
        var latest = Path.Combine(dir, LatestFileName);
        File.WriteAllText(latest, json);
        File.WriteAllText(
            Path.Combine(history, $"snapshot-{set.FetchedAt.LocalDateTime:yyyyMMdd-HHmmss}.json"),
            json);

        return latest;
    }

    /// <summary>履歴ファイルを新しい順に返す。</summary>
    public static IReadOnlyList<string> HistoryFiles(string? folder = null)
    {
        var history = Path.Combine(folder ?? DefaultFolder, "history");
        if (!Directory.Exists(history))
        {
            return [];
        }

        return Directory.GetFiles(history, "snapshot-*.json")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .ToList();
    }
}

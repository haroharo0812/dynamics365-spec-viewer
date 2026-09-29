namespace D365SpecViewer.Core;

/// <summary>1 回の更新チェックの結果。</summary>
/// <param name="Current">今回のスナップショット。</param>
/// <param name="Previous">比較に使った前回のスナップショット。</param>
/// <param name="Findings">判定結果。</param>
/// <param name="SavedPath">保存した latest.json のパス。</param>
public sealed record UpdateRunResult(
    SnapshotSet Current,
    SnapshotSet? Previous,
    IReadOnlyList<UpdateFinding> Findings,
    string SavedPath)
{
    /// <summary>要確認の件数。</summary>
    public int ReviewCount => Findings.Count(f => f.NeedsReview);

    /// <summary>取得に失敗した件数。</summary>
    public int FailedCount => Findings.Count(f => f.Status == UpdateStatus.Failed);
}

/// <summary>出典の取得・保存・比較を一連で実行する。画面からもコマンドラインからも同じ処理を使う。</summary>
public static class UpdateRunner
{
    /// <summary>全出典を取得し、保存して、前回分と比較する。</summary>
    /// <param name="workspace">対象の成果物。</param>
    /// <param name="client">取得に使う HttpClient。</param>
    /// <param name="parallelism">同時に取得する本数。</param>
    /// <param name="progress">(完了数, 全件数) を通知する。</param>
    /// <param name="folder">スナップショットの保存先。既定は SnapshotStore.DefaultFolder。</param>
    /// <param name="token">キャンセル用。</param>
    public static async Task<UpdateRunResult> RunAsync(
        SpecWorkspace workspace,
        HttpClient client,
        int parallelism = 4,
        IProgress<(int Done, int Total)>? progress = null,
        string? folder = null,
        CancellationToken token = default)
    {
        var sources = workspace.Sources.ToList();
        var done = 0;

        using var gate = new SemaphoreSlim(Math.Max(1, parallelism));
        var tasks = sources.Select(async source =>
        {
            await gate.WaitAsync(token);
            try
            {
                return await LearnFetcher.FetchAsync(client, source, token);
            }
            finally
            {
                gate.Release();
                progress?.Report((Interlocked.Increment(ref done), sources.Count));
            }
        });

        var pages = await Task.WhenAll(tasks);

        var previous = SnapshotStore.LoadLatest(folder);
        var current = new SnapshotSet
        {
            ExtractorVersion = LearnFetcher.ExtractorVersion,
            FetchedAt = DateTimeOffset.Now,
            SpecFolder = workspace.RootPath,
            BaselineDate = workspace.BaselineDate,
            Pages = pages.OrderBy(p => p.DocumentKey, StringComparer.Ordinal).ThenBy(p => p.No).ToList(),
        };

        var saved = SnapshotStore.Save(current, folder);
        var findings = UpdateComparer.Compare(current, previous, workspace);
        return new UpdateRunResult(current, previous, findings, saved);
    }
}

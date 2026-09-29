using System.Globalization;

namespace D365SpecViewer.Core;

/// <summary>更新確認の結果区分。</summary>
public enum UpdateStatus
{
    /// <summary>取得できなかった。</summary>
    Failed,

    /// <summary>前回取得時から本文が変わった。</summary>
    Changed,

    /// <summary>調査基準日より後に公開側が更新されている。</summary>
    NewerThanBaseline,

    /// <summary>前回取得時から変化なし。</summary>
    Unchanged,

    /// <summary>初回取得（比較対象なし）。</summary>
    FirstFetch,
}

/// <summary>出典 1 件についての更新確認結果。</summary>
public sealed class UpdateFinding
{
    /// <summary>今回のスナップショット。</summary>
    public required PageSnapshot Current { get; init; }

    /// <summary>前回のスナップショット。</summary>
    public PageSnapshot? Previous { get; init; }

    /// <summary>対応する出典（成果物側）。</summary>
    public SourceItem? Source { get; init; }

    /// <summary>調査基準日より後に更新されているか。</summary>
    public bool NewerThanBaseline { get; init; }

    /// <summary>前回取得時から本文が変わったか。</summary>
    public bool ContentChanged { get; init; }

    /// <summary>増えた見出し。</summary>
    public IReadOnlyList<string> AddedHeadings { get; init; } = [];

    /// <summary>消えた見出し。</summary>
    public IReadOnlyList<string> RemovedHeadings { get; init; } = [];

    /// <summary>この出典を根拠にしているパラメータ。</summary>
    public IReadOnlyList<ParameterItem> AffectedParameters { get; init; } = [];

    /// <summary>結果区分。</summary>
    public UpdateStatus Status
    {
        get
        {
            if (!Current.Ok)
            {
                return UpdateStatus.Failed;
            }

            if (ContentChanged)
            {
                return UpdateStatus.Changed;
            }

            if (NewerThanBaseline)
            {
                return UpdateStatus.NewerThanBaseline;
            }

            return Previous is null ? UpdateStatus.FirstFetch : UpdateStatus.Unchanged;
        }
    }

    /// <summary>結果区分の表示名。</summary>
    public string StatusLabel => Status switch
    {
        UpdateStatus.Failed => "取得失敗",
        UpdateStatus.Changed => "本文が変化",
        UpdateStatus.NewerThanBaseline => "基準日より新しい",
        UpdateStatus.Unchanged => "変化なし",
        _ => "初回取得",
    };

    /// <summary>要確認として扱うか。</summary>
    public bool NeedsReview => Status is UpdateStatus.Failed or UpdateStatus.Changed or UpdateStatus.NewerThanBaseline;

    /// <summary>差分の要約（1 行）。</summary>
    public string Summary { get; init; } = "";
}

/// <summary>取得結果を前回分および調査基準日と突き合わせる。</summary>
public static class UpdateComparer
{
    /// <summary>今回の取得結果を評価する。</summary>
    /// <param name="current">今回の取得結果。</param>
    /// <param name="previous">前回の取得結果。無ければ null。</param>
    /// <param name="workspace">影響するパラメータを数えるための成果物。</param>
    public static List<UpdateFinding> Compare(SnapshotSet current, SnapshotSet? previous, SpecWorkspace? workspace)
    {
        var baseline = current.BaselineDate;
        var findings = new List<UpdateFinding>();

        // 本文の取り出し方が変わっている場合、前回分と本文を比べても意味がない
        var incompatible = previous is not null && previous.ExtractorVersion != current.ExtractorVersion;
        if (incompatible)
        {
            previous = null;
        }

        foreach (var page in current.Pages)
        {
            var before = previous?.Find(page.DocumentKey, page.No);
            var published = page.PublishedDate;

            // 公開側の日付は UTC のまま比較する（表示も UTC で揃え、ページの meta 値とそのまま突き合わせられるようにする）
            var newer = baseline is not null && published is not null
                        && published.Value.UtcDateTime.Date > baseline.Value.UtcDateTime.Date;
            var changed = before is not null
                          && before.Ok
                          && page.Ok
                          && before.TextHash.Length > 0
                          && page.TextHash.Length > 0
                          && before.TextHash != page.TextHash;

            var added = before is null ? [] : page.Headings.Except(before.Headings, StringComparer.Ordinal).ToList();
            var removed = before is null ? [] : before.Headings.Except(page.Headings, StringComparer.Ordinal).ToList();

            var affected = workspace is null
                ? []
                : workspace.Parameters
                    .Where(p => SpecWorkspaceLoader.SourceKeyFor(p.DocumentKey) == page.DocumentKey
                                && p.SourceNumbers.Contains(page.No))
                    .ToList();

            findings.Add(new UpdateFinding
            {
                Current = page,
                Previous = before,
                Source = workspace?.FindSource(page.DocumentKey, page.No),
                NewerThanBaseline = newer,
                ContentChanged = changed,
                AddedHeadings = added,
                RemovedHeadings = removed,
                AffectedParameters = affected,
                Summary = BuildSummary(page, before, baseline, newer, changed, added.Count, removed.Count, incompatible),
            });
        }

        // 要確認のものを先に、次いで出典番号順
        return findings
            .OrderBy(f => f.Status switch
            {
                UpdateStatus.Failed => 0,
                UpdateStatus.Changed => 1,
                UpdateStatus.NewerThanBaseline => 2,
                UpdateStatus.FirstFetch => 3,
                _ => 4,
            })
            .ThenBy(f => f.Current.DocumentKey, StringComparer.Ordinal)
            .ThenBy(f => f.Current.No)
            .ToList();
    }

    private static string BuildSummary(
        PageSnapshot page,
        PageSnapshot? before,
        DateTimeOffset? baseline,
        bool newer,
        bool changed,
        int added,
        int removed,
        bool incompatible)
    {
        if (!page.Ok)
        {
            return page.Error.Length > 0 ? page.Error : $"HTTP {page.HttpStatus}";
        }

        var parts = new List<string>();

        if (newer && page.PublishedDate is { } d && baseline is { } b)
        {
            parts.Add($"公開更新日 {Ymd(d)} が調査基準日 {Ymd(b)} より新しい");
        }

        if (changed && before is not null)
        {
            var headline = added + removed > 0
                ? $"見出し +{added}／−{removed}"
                : "見出しの増減なし";
            parts.Add($"前回取得（{Ymd(before.FetchedAt)}）から本文が変化（{headline}、文字数 {before.TextLength:N0}→{page.TextLength:N0}）");
        }

        if (parts.Count == 0)
        {
            if (before is null)
            {
                var head = incompatible ? "本文の取り出し方が変わったため前回とは比較なし" : "初回取得";
                parts.Add(page.PublishedDate is { } p ? $"{head}（公開更新日 {Ymd(p)}）" : head);
            }
            else
            {
                parts.Add($"前回取得（{Ymd(before.FetchedAt)}）から変化なし");
            }
        }

        return string.Join("／", parts);
    }

    private static string Ymd(DateTimeOffset d)
        => d.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

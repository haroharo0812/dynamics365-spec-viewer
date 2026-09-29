using D365SpecViewer.Core;

namespace D365SpecViewer.Tests;

/// <summary>定期実行が出力する報告書を検証する（ネットワークは使わない）。</summary>
public sealed class UpdateReportTests
{
    private static PageSnapshot Page(int no, string title, string error = "", DateTimeOffset? updated = null) => new()
    {
        DocumentKey = "03",
        No = no,
        SourceTitle = title,
        Url = $"https://learn.microsoft.com/en-us/example/{no}",
        FinalUrl = $"https://learn.microsoft.com/en-us/example/{no}",
        HttpStatus = error.Length > 0 ? 404 : 200,
        Error = error,
        UpdatedAt = updated,
        FetchedAt = new DateTimeOffset(2026, 9, 29, 14, 0, 0, TimeSpan.FromHours(9)),
    };

    private static SnapshotSet Set(params PageSnapshot[] pages) => new()
    {
        ExtractorVersion = LearnFetcher.ExtractorVersion,
        FetchedAt = new DateTimeOffset(2026, 9, 29, 14, 0, 0, TimeSpan.FromHours(9)),
        SpecFolder = @"C:\spec",
        BaselineDate = new DateTimeOffset(2026, 9, 20, 0, 0, 0, TimeSpan.Zero),
        Pages = pages,
    };

    private static (SnapshotSet Set, List<UpdateFinding> Findings) WithFindings()
    {
        var set = Set(
            Page(1, "変化のないページ", updated: new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)),
            Page(2, "更新されたページ", updated: new DateTimeOffset(2026, 9, 25, 0, 0, 0, TimeSpan.Zero)),
            Page(3, "消えたページ", error: "HTTP 404 Not Found"));
        return (set, UpdateComparer.Compare(set, null, null));
    }

    [Fact]
    public void 要約行に内訳が出る()
    {
        var (set, findings) = WithFindings();
        var line = UpdateReport.BuildSummaryLine(set, findings);

        Assert.Contains("取得 3 件", line);
        Assert.Contains("要確認 2 件", line);
        Assert.Contains("取得失敗 1", line);
        Assert.Contains("基準日より新しい 1", line);
    }

    [Fact]
    public void テキスト報告書は要確認だけを並べる()
    {
        var (set, findings) = WithFindings();
        var text = UpdateReport.BuildText(set, findings);

        Assert.Contains("更新されたページ", text);
        Assert.Contains("消えたページ", text);
        Assert.DoesNotContain("変化のないページ", text);
        Assert.Contains("https://learn.microsoft.com/en-us/example/2", text);
        Assert.Contains("調査基準日", text);
    }

    [Fact]
    public void 要確認がなければその旨を書く()
    {
        var set = Set(Page(1, "変化のないページ", updated: new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)));
        var findings = UpdateComparer.Compare(set, null, null);

        Assert.Contains("要確認の出典はありません", UpdateReport.BuildText(set, findings));
        Assert.Contains("要確認の出典はありません", UpdateReport.BuildHtml(set, findings));
    }

    [Fact]
    public void HTML報告書の外部リンクは新しいタブで開く()
    {
        var (set, findings) = WithFindings();
        var html = UpdateReport.BuildHtml(set, findings);

        // 成果物の決まりに合わせて、外部リンクには必ず target と rel を付ける
        var links = System.Text.RegularExpressions.Regex.Matches(html, "<a [^>]*href=\"https?://[^>]*>");
        Assert.NotEmpty(links);
        Assert.All(links, m =>
        {
            Assert.Contains("target=\"_blank\"", m.Value);
            Assert.Contains("rel=\"noopener\"", m.Value);
        });
    }

    [Fact]
    public void HTML報告書は全件の一覧も持つ()
    {
        var (set, findings) = WithFindings();
        var html = UpdateReport.BuildHtml(set, findings);

        Assert.Contains("要確認の出典", html);
        Assert.Contains("取得したすべての出典", html);
        Assert.Contains("変化のないページ", html);
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
    }

    [Fact]
    public void 実行結果は要確認件数と失敗件数を数える()
    {
        var (set, findings) = WithFindings();
        var result = new UpdateRunResult(set, null, findings, @"C:\snap\latest.json");

        Assert.Equal(2, result.ReviewCount);
        Assert.Equal(1, result.FailedCount);
    }
}

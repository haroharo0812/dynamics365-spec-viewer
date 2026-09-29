using D365SpecViewer.Core;

namespace D365SpecViewer.Tests;

/// <summary>最新情報の取得・比較を検証する（ネットワークは使わない）。</summary>
public sealed class UpdateFeatureTests
{
    private const string LearnHtml = """
        <!DOCTYPE html>
        <html lang="en-us">
        <head>
          <title>Requests limits and allocations - Power Platform | Microsoft Learn</title>
          <meta name="description" content="Power Platform requests limits and allocations" />
          <meta name="ms.service" content="power-platform" />
          <meta name="ms.topic" content="concept-article" />
          <meta name="ms.date" content="2026-09-08T00:00:00Z" />
          <meta name="updated_at" content="2026-09-22T19:04:00Z" />
          <meta name="original_content_git_url" content="https://github.com/MicrosoftDocs/power-platform-pr/blob/live/power-platform/admin/api-request-limits-allocations.md" />
          <script>var telemetry = { a: 1 < 2 };</script>
          <style>.x { color: red; }</style>
        </head>
        <body>
          <nav><a href="/">ナビゲーションは本文に含めない</a></nav>
          <main>
            <h1>Requests limits and allocations</h1>
            <p>Each licensed user is entitled to a number of requests.</p>
            <h2>Licensed user requests</h2>
            <p>Base license grants 40,000 requests per 24 hours.</p>
          </main>
          <footer>フッターも含めない</footer>
        </body>
        </html>
        """;

    private static PageSnapshot Basis(int no = 3) => new()
    {
        DocumentKey = "03",
        No = no,
        SourceTitle = "Requests limits and allocations（Power Platform）",
        Url = "https://learn.microsoft.com/en-us/power-platform/admin/api-request-limits-allocations",
        HttpStatus = 200,
        ContentType = "text/html",
        FetchedAt = new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.FromHours(9)),
    };

    [Fact]
    public void Learnのメタ情報を取り出せる()
    {
        var snap = LearnFetcher.Enrich(Basis(), LearnHtml);

        Assert.Equal("Requests limits and allocations - Power Platform | Microsoft Learn", snap.PageTitle);
        Assert.Equal("power-platform", snap.MsService);
        Assert.Equal("concept-article", snap.MsTopic);
        Assert.Equal(new DateTimeOffset(2026, 9, 8, 0, 0, 0, TimeSpan.Zero), snap.MsDate);
        Assert.Equal(new DateTimeOffset(2026, 9, 22, 19, 4, 0, TimeSpan.Zero), snap.UpdatedAt);
        Assert.Contains("api-request-limits-allocations.md", snap.GitUrl);

        // 公開更新日は ms.date と updated_at の新しい方
        Assert.Equal(snap.UpdatedAt, snap.PublishedDate);
    }

    [Fact]
    public void 本文はmainの中だけを拾いスクリプトやナビを含まない()
    {
        var snap = LearnFetcher.Enrich(Basis(), LearnHtml);

        Assert.Contains("Base license grants 40,000 requests", snap.Excerpt);
        Assert.DoesNotContain("ナビゲーション", snap.Excerpt);
        Assert.DoesNotContain("フッター", snap.Excerpt);
        Assert.DoesNotContain("telemetry", snap.Excerpt);
        Assert.DoesNotContain("color: red", snap.Excerpt);

        Assert.Equal(
            ["# Requests limits and allocations", "## Licensed user requests"],
            snap.Headings);
    }

    [Fact]
    public void 本文が同じならハッシュも同じ()
    {
        var a = LearnFetcher.Enrich(Basis(), LearnHtml);
        var b = LearnFetcher.Enrich(Basis(), LearnHtml.Replace("concept-article", "conceptual"));
        var c = LearnFetcher.Enrich(Basis(), LearnHtml.Replace("40,000", "50,000"));

        Assert.Equal(a.TextHash, b.TextHash);
        Assert.NotEqual(a.TextHash, c.TextHash);
        Assert.Equal(32, a.TextHash.Length);
    }

    private const string ChromeHtml = """
        <html><head><title>T</title></head><body>
        <main>
          <div id="ms--content-header">Read in English Edit</div>
          <div id="action-panel" role="region">Action Panel</div>
          <div id="assertive-live-region" role="alert" class="visually-hidden">Access to this page requires authorization</div>
          <div class="popover-content" role="dialog">Ask Learn</div>
          <div id="article-header"><div id="article-header-breadcrumbs">Docs / Power Platform</div></div>
          <div unauthorized-private-section hidden><p>Access to this page requires authorization.</p></div>
          <span class="icon" aria-hidden="true"><span class="docon docon-exclamation"></span></span>
          <h1>Requests limits</h1>
          <p>Base license grants 40,000 requests per 24 hours.</p>
          <div id="user-feedback">Was this page helpful?</div>
          <div id="ms--additional-resources">Additional resources</div>
        </main>
        </body></html>
        """;

    [Fact]
    public void Learnのページ枠は本文に含めない()
    {
        var snap = LearnFetcher.Enrich(Basis(), ChromeHtml);

        Assert.StartsWith("Requests limits", snap.Excerpt);
        Assert.Contains("40,000", snap.Excerpt);
        foreach (var chrome in new[]
                 {
                     "Read in English", "Action Panel", "requires authorization",
                     "Ask Learn", "Docs /", "helpful", "Additional resources", "docon",
                 })
        {
            Assert.DoesNotContain(chrome, snap.Excerpt);
        }

        Assert.Equal(["# Requests limits"], snap.Headings);
    }

    [Fact]
    public void ハブページの本文は除外しない()
    {
        // ハブページは本文が ms--hub-page-content に入っているので、ms-- の一括除外はできない
        const string hub = """
            <html><head><title>Release plans</title></head><body>
            <main>
              <div id="ms--content-header">Read in English</div>
              <div id="ms--hub-page-content">
                <h1>Release plans for Dynamics 365 and Power Platform</h1>
                <p>Find release plans for each wave.</p>
              </div>
            </main>
            </body></html>
            """;

        var snap = LearnFetcher.Enrich(Basis(26), hub);

        Assert.Contains("Find release plans for each wave", snap.Excerpt);
        Assert.DoesNotContain("Read in English", snap.Excerpt);
        Assert.NotEqual("", snap.TextHash);
    }

    [Fact]
    public void 取り出し方の版が違う前回分とは本文を比較しない()
    {
        var stable = LearnHtml.Replace("2026-09-22T19:04:00Z", "2026-09-01T00:00:00Z");

        var oldSet = new SnapshotSet
        {
            ExtractorVersion = 1,
            FetchedAt = new DateTimeOffset(2026, 9, 25, 9, 0, 0, TimeSpan.FromHours(9)),
            BaselineDate = new DateTimeOffset(2026, 9, 20, 0, 0, 0, TimeSpan.Zero),
            Pages = [LearnFetcher.Enrich(Basis(), stable)],
        };

        var newSet = new SnapshotSet
        {
            ExtractorVersion = 2,
            FetchedAt = DateTimeOffset.Now,
            BaselineDate = oldSet.BaselineDate,
            Pages = [LearnFetcher.Enrich(Basis(), stable.Replace("40,000", "50,000"))],
        };

        var f = UpdateComparer.Compare(newSet, oldSet, null).Single();

        Assert.False(f.ContentChanged);
        Assert.Equal(UpdateStatus.FirstFetch, f.Status);
        Assert.Contains("取り出し方が変わった", f.Summary);
    }

    [Fact]
    public void 日付の解釈()
    {
        Assert.Equal(new DateTimeOffset(2026, 9, 8, 0, 0, 0, TimeSpan.Zero), LearnFetcher.ParseDate("2026-09-08T00:00:00Z"));
        Assert.Null(LearnFetcher.ParseDate(""));
        Assert.Null(LearnFetcher.ParseDate("最終更新日不明"));
    }

    [Fact]
    public void スナップショットを保存して読み直せる()
    {
        var folder = Path.Combine(Path.GetTempPath(), "d365viewer-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var set = new SnapshotSet
            {
                FetchedAt = new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.FromHours(9)),
                SpecFolder = @"C:\spec",
                BaselineDate = new DateTimeOffset(2026, 9, 20, 0, 0, 0, TimeSpan.Zero),
                Pages = [LearnFetcher.Enrich(Basis(), LearnHtml)],
            };

            var path = SnapshotStore.Save(set, folder);
            Assert.True(File.Exists(path));
            Assert.Single(SnapshotStore.HistoryFiles(folder));

            // 日本語が \uXXXX に落ちていないこと
            Assert.Contains("Power Platform", File.ReadAllText(path));

            var read = SnapshotStore.LoadLatest(folder);
            Assert.NotNull(read);
            Assert.Equal(set.BaselineDate, read.BaselineDate);
            Assert.Equal(set.Pages[0].TextHash, read.Find("03", 3)!.TextHash);
            Assert.Equal(2, read.Find("03", 3)!.Headings.Count);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [Fact]
    public void 最新の取得結果は履歴の最新から読む()
    {
        // タスクスケジューラ経由だと latest.json の上書きが効かない環境があるため、
        // 履歴（毎回新しい名前で書かれる）を優先して読めることを確かめる
        var folder = Path.Combine(Path.GetTempPath(), "d365viewer-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var older = new SnapshotSet
            {
                ExtractorVersion = LearnFetcher.ExtractorVersion,
                FetchedAt = new DateTimeOffset(2026, 9, 29, 10, 0, 0, TimeSpan.FromHours(9)),
                Pages = [LearnFetcher.Enrich(Basis(1), LearnHtml)],
            };
            SnapshotStore.Save(older, folder);

            var newer = new SnapshotSet
            {
                ExtractorVersion = LearnFetcher.ExtractorVersion,
                FetchedAt = new DateTimeOffset(2026, 9, 29, 16, 0, 0, TimeSpan.FromHours(9)),
                Pages = [LearnFetcher.Enrich(Basis(2), LearnHtml)],
            };
            SnapshotStore.Save(newer, folder);

            // latest.json をわざと古い内容に戻しても、履歴の最新が返る
            File.Copy(
                SnapshotStore.HistoryFiles(folder)[1],
                Path.Combine(folder, SnapshotStore.LatestFileName),
                overwrite: true);

            var read = SnapshotStore.LoadLatest(folder);
            Assert.NotNull(read);
            Assert.Equal(newer.FetchedAt, read.FetchedAt);
            Assert.NotNull(read.Find("03", 2));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [Fact]
    public void 壊れたスナップショットは無視される()
    {
        var folder = Path.Combine(Path.GetTempPath(), "d365viewer-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, SnapshotStore.LatestFileName), "{ これは JSON ではない");
            Assert.Null(SnapshotStore.LoadLatest(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static SnapshotSet SetOf(DateTimeOffset fetchedAt, params PageSnapshot[] pages) => new()
    {
        FetchedAt = fetchedAt,
        BaselineDate = new DateTimeOffset(2026, 9, 20, 0, 0, 0, TimeSpan.Zero),
        Pages = pages,
    };

    [Fact]
    public void 初回取得は初回取得として扱う()
    {
        var current = SetOf(DateTimeOffset.Now, LearnFetcher.Enrich(Basis(), LearnHtml.Replace("2026-09-22T19:04:00Z", "2026-09-01T00:00:00Z")));
        var f = UpdateComparer.Compare(current, null, null).Single();

        Assert.Equal(UpdateStatus.FirstFetch, f.Status);
        Assert.False(f.NeedsReview);
        Assert.Contains("初回取得", f.Summary);
    }

    [Fact]
    public void 調査基準日より新しい更新を検出する()
    {
        // updated_at 2026-09-22 は調査基準日 2026-09-20 より後
        var current = SetOf(DateTimeOffset.Now, LearnFetcher.Enrich(Basis(), LearnHtml));
        var f = UpdateComparer.Compare(current, null, null).Single();

        Assert.True(f.NewerThanBaseline);
        Assert.Equal(UpdateStatus.NewerThanBaseline, f.Status);
        Assert.True(f.NeedsReview);
        Assert.Contains("2026-09-22", f.Summary);
        Assert.Contains("2026-09-20", f.Summary);
    }

    [Fact]
    public void 前回から本文が変わったことと見出しの増減を検出する()
    {
        var before = SetOf(new DateTimeOffset(2026, 9, 25, 9, 0, 0, TimeSpan.FromHours(9)),
            LearnFetcher.Enrich(Basis(), LearnHtml));

        var changedHtml = LearnHtml
            .Replace("40,000", "50,000")
            .Replace("<h2>Licensed user requests</h2>", "<h2>Licensed user requests</h2><h3>Add-on capacity</h3>");
        var current = SetOf(DateTimeOffset.Now, LearnFetcher.Enrich(Basis(), changedHtml));

        var f = UpdateComparer.Compare(current, before, null).Single();

        Assert.True(f.ContentChanged);
        Assert.Equal(UpdateStatus.Changed, f.Status);
        Assert.Equal(["### Add-on capacity"], f.AddedHeadings);
        Assert.Empty(f.RemovedHeadings);
        Assert.Contains("本文が変化", f.Summary);
    }

    [Fact]
    public void 変化がなければ変化なしになる()
    {
        var html = LearnHtml.Replace("2026-09-22T19:04:00Z", "2026-09-01T00:00:00Z");
        var before = SetOf(new DateTimeOffset(2026, 9, 25, 9, 0, 0, TimeSpan.FromHours(9)), LearnFetcher.Enrich(Basis(), html));
        var current = SetOf(DateTimeOffset.Now, LearnFetcher.Enrich(Basis(), html));

        var f = UpdateComparer.Compare(current, before, null).Single();

        Assert.Equal(UpdateStatus.Unchanged, f.Status);
        Assert.False(f.NeedsReview);
    }

    [Fact]
    public void 取得失敗は最優先で並ぶ()
    {
        var ok = LearnFetcher.Enrich(Basis(9), LearnHtml.Replace("2026-09-22T19:04:00Z", "2026-09-01T00:00:00Z"));
        var ng = new PageSnapshot
        {
            DocumentKey = "03",
            No = 1,
            SourceTitle = "消えたページ",
            Url = "https://learn.microsoft.com/en-us/nothing",
            HttpStatus = 404,
            Error = "HTTP 404 Not Found",
            FetchedAt = DateTimeOffset.Now,
        };

        var findings = UpdateComparer.Compare(SetOf(DateTimeOffset.Now, ok, ng), null, null);

        Assert.Equal(UpdateStatus.Failed, findings[0].Status);
        Assert.Equal(1, findings[0].Current.No);
        Assert.True(findings[0].NeedsReview);
        Assert.Contains("404", findings[0].Summary);
    }

    [Fact]
    public void 影響するパラメータを成果物から数える()
    {
        var folder = TestPaths.SpecFolder;
        Assert.True(SpecWorkspaceLoader.LooksLikeSpecFolder(folder), $"成果物フォルダーが見つかりません: {folder}");
        var ws = SpecWorkspaceLoader.Load(folder);

        // 出典 2（ライセンスガイド）は本編の多くのパラメータの根拠になっている
        var page = new PageSnapshot
        {
            DocumentKey = "03",
            No = 2,
            SourceTitle = "Dynamics 365 Licensing Guide",
            Url = "https://example.invalid/guide.pdf",
            HttpStatus = 200,
            FetchedAt = DateTimeOffset.Now,
        };

        var f = UpdateComparer.Compare(SetOf(DateTimeOffset.Now, page), null, ws).Single();

        Assert.NotEmpty(f.AffectedParameters);
        Assert.All(f.AffectedParameters, p => Assert.Contains(2, p.SourceNumbers));
        Assert.All(f.AffectedParameters, p => Assert.Equal("02", p.DocumentKey));
        Assert.NotNull(f.Source);
        Assert.Equal(2, f.Source!.No);
    }

    [Fact]
    public void 調査基準日を成果物から読み取れる()
    {
        var ws = SpecWorkspaceLoader.Load(TestPaths.SpecFolder);

        Assert.NotNull(ws.BaselineDate);
        Assert.Equal(new DateTime(2026, 9, 29), ws.BaselineDate!.Value.Date);
    }
}

using D365SpecViewer.Core;

namespace D365SpecViewer.Tests;

/// <summary>実際の成果物 HTML を読み込んで解析結果を検証する。</summary>
public sealed class SpecParserTests
{
    private static readonly Lazy<SpecWorkspace> Workspace = new(() =>
    {
        var folder = TestPaths.SpecFolder;
        Assert.True(SpecWorkspaceLoader.LooksLikeSpecFolder(folder), $"成果物フォルダーが見つかりません: {folder}");
        return SpecWorkspaceLoader.Load(folder);
    });

    private static SpecWorkspace Ws => Workspace.Value;

    [Fact]
    public void 読み込み時に警告が出ない()
    {
        Assert.Empty(Ws.Warnings);
    }

    [Fact]
    public void 技術仕様書は本編24章とPP観点編18章()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var pp = Ws.TechnicalSpecs.Single(d => d.Key == "04");

        Assert.Equal(24, main.Sections.Count);
        Assert.Equal(18, pp.Sections.Count);
        Assert.Equal("Dynamics 365 技術仕様書", main.Title);
        Assert.Contains("Power Platform 観点編", pp.Title);
    }

    [Fact]
    public void 章番号と章名が分解される()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var first = main.Sections[0];

        Assert.Equal(1, first.ChapterNumber);
        Assert.Equal("Dynamics 365 の全体像とアプリケーション構成", first.ShortTitle);
        Assert.Equal(24, main.Sections[^1].ChapterNumber);
    }

    [Fact]
    public void 技術仕様書の表の数がHTMLと一致する()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var pp = Ws.TechnicalSpecs.Single(d => d.Key == "04");

        Assert.Equal(56, CountTables(main));
        Assert.Equal(37, CountTables(pp));

        static int CountTables(SpecDocument d)
            => d.Sections.Sum(s => s.Blocks.OfType<TableBlock>().Count());
    }

    [Fact]
    public void 注意喚起ボックスが本文を保持している()
    {
        var callouts = SearchService.CollectCallouts(Ws);

        Assert.Equal(46, callouts.Count);
        Assert.All(callouts, c => Assert.NotEmpty(c.Callout.Blocks));
        Assert.Contains(callouts, c => c.Callout.Kind == CalloutKind.Danger);
        Assert.Contains(callouts, c => c.Callout.Kind == CalloutKind.Warn);
    }

    [Fact]
    public void パラメータは本編447件とPP観点編301件()
    {
        var main = Ws.Parameters.Where(p => p.DocumentKey == "02").ToList();
        var pp = Ws.Parameters.Where(p => p.DocumentKey == "05").ToList();

        Assert.Equal(447, main.Count);
        Assert.Equal(301, pp.Count);
        Assert.Equal(748, Ws.Parameters.Count);
    }

    [Fact]
    public void 区分ごとの件数が見出しの宣言値と一致する()
    {
        foreach (var doc in Ws.ParameterSheets)
        {
            foreach (var section in doc.Sections)
            {
                var (id, _, declared) = SpecWorkspaceLoader.ParseGroupTitle(section.Title);
                if (declared == 0)
                {
                    continue;
                }

                var actual = Ws.Parameters.Count(p => p.DocumentKey == doc.Key && p.GroupId == id);
                Assert.True(declared == actual, $"{doc.Key} 区分 {id}: 宣言 {declared} 件 / 実際 {actual} 件");
            }
        }
    }

    [Fact]
    public void 区分記号はAから連続する()
    {
        var main = Ws.Parameters.Where(p => p.DocumentKey == "02").Select(p => p.GroupId).Distinct().ToList();
        var pp = Ws.Parameters.Where(p => p.DocumentKey == "05").Select(p => p.GroupId).Distinct().ToList();

        Assert.Equal(Enumerable.Range(0, 18).Select(i => ((char)('A' + i)).ToString()), main);
        Assert.Equal(Enumerable.Range(0, 14).Select(i => ((char)('A' + i)).ToString()), pp);
    }

    [Fact]
    public void 主要なパラメータの値が取得できる()
    {
        var aos = Ws.Parameters.Single(p => p.DocumentKey == "02" && p.No == "K-1");
        Assert.Equal("AOS 1 台に必要な PPR", aos.Item);
        Assert.Contains("650,000 PPR", aos.Value);
        Assert.Contains(12, aos.SourceNumbers);

        var ppr = Ws.Parameters.Single(p => p.DocumentKey == "02" && p.No == "F-1");
        Assert.Contains("40,000", ppr.Value);
    }

    [Fact]
    public void 未確認項目が赤字として検出される()
    {
        var unconfirmed = Ws.Parameters.Where(p => p.IsUnconfirmed).ToList();

        // HTML 上で span.unconfirmed を持つ行は 02 に 3 件、05 に 2 件（ほかはリード文中の凡例）
        Assert.Equal(5, unconfirmed.Count);
        Assert.All(unconfirmed, p =>
        {
            var text = p.Value + p.Note;
            Assert.True(
                text.Contains("未確認") || text.Contains("要再確認"),
                $"{p.DocumentKey} {p.No} に未確認の記載がありません: {text}");
        });

        Assert.Equal(
            ["02/A-36", "02/C-7", "02/R-8", "05/E-9", "05/G-13"],
            unconfirmed.Select(p => $"{p.DocumentKey}/{p.No}").Order());
    }

    [Fact]
    public void 出典は本編41件とPP観点編28件()
    {
        Assert.Equal(41, Ws.Sources.Count(s => s.DocumentKey == "03"));
        Assert.Equal(28, Ws.Sources.Count(s => s.DocumentKey == "06"));
    }

    [Fact]
    public void 出典のURLがhttpsで取得できる()
    {
        Assert.All(Ws.Sources, s => Assert.StartsWith("https://", s.Url));

        var first = Ws.Sources.First(s => s.DocumentKey == "03" && s.No == 1);
        Assert.Equal("What is Dynamics 365?", first.Title);
        Assert.Contains("learn.microsoft.com", first.Url);
    }

    [Fact]
    public void 出典番号は1から連番になっている()
    {
        foreach (var key in new[] { "03", "06" })
        {
            var numbers = Ws.Sources.Where(s => s.DocumentKey == key).Select(s => s.No).ToList();
            Assert.Equal(Enumerable.Range(1, numbers.Count), numbers);
        }
    }

    [Fact]
    public void パラメータの出典番号が出典一覧に存在する()
    {
        foreach (var p in Ws.Parameters)
        {
            var sourceKey = SpecWorkspaceLoader.SourceKeyFor(p.DocumentKey);
            foreach (var no in p.SourceNumbers)
            {
                Assert.True(
                    Ws.FindSource(sourceKey, no) is not null,
                    $"{p.DocumentKey} {p.No} が存在しない出典 {no} を参照しています。");
            }
        }
    }

    [Fact]
    public void 表の見出し行と列幅と改行が保持される()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var table = main.Sections
            .Single(s => s.ChapterNumber == 5)
            .Blocks.OfType<TableBlock>()
            .First();

        Assert.Equal(14, table.Rows.Count);
        Assert.All(table.Rows[0], c => Assert.True(c.IsHeader));
        Assert.Equal("アプリケーション", SpecHtmlParser.ToPlainText(table.Rows[0][0].Runs));
        Assert.Equal(24d, table.Rows[0][0].WidthPercent);

        // 見出しセルの <br> が改行として残っている
        Assert.Contains("\n", SpecHtmlParser.ToPlainText(table.Rows[0][1].Runs));
    }

    [Fact]
    public void 表のセル内の太字が保持される()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var boldCells = main.Sections
            .SelectMany(s => s.Blocks.OfType<TableBlock>())
            .SelectMany(t => t.Rows)
            .SelectMany(r => r)
            .Where(c => c.Runs.Any(x => x.Bold))
            .ToList();

        Assert.NotEmpty(boldCells);
        Assert.Contains(boldCells, c => SpecHtmlParser.ToPlainText(c.Runs).Contains("650,000 PPR"));
    }

    [Fact]
    public void 結合セルのcolspanが保持される()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var spans = main.Sections
            .SelectMany(s => s.Blocks.OfType<TableBlock>())
            .SelectMany(t => t.Rows)
            .SelectMany(r => r)
            .Where(c => c.ColSpan > 1)
            .ToList();

        Assert.NotEmpty(spans);
    }

    [Fact]
    public void 入れ子の箇条書きがレベル付きで保持される()
    {
        var nested = Ws.TechnicalSpecs
            .SelectMany(d => d.Sections)
            .SelectMany(s => s.Blocks.OfType<ListBlock>())
            .SelectMany(l => l.Items)
            .Where(i => i.Level > 0)
            .ToList();

        Assert.NotEmpty(nested);
    }

    [Fact]
    public void リード文が取得できる()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");

        Assert.NotEmpty(main.Lead);
        Assert.Contains("未確認", SpecHtmlParser.ToPlainText(main.Lead));
    }

    [Fact]
    public void 目次やツールバーの文字列は本文に混入しない()
    {
        var main = Ws.TechnicalSpecs.Single(d => d.Key == "01");
        var text = SpecHtmlParser.ToPlainText(main.Sections.SelectMany(s => s.Blocks));

        Assert.DoesNotContain("キーワードで絞り込み", text);

        var sheet = Ws.ParameterSheets.Single(d => d.Key == "02");
        var sheetText = SpecHtmlParser.ToPlainText(sheet.Sections.SelectMany(s => s.Blocks));
        Assert.DoesNotContain("キーワードで絞り込み", sheetText);
    }
}

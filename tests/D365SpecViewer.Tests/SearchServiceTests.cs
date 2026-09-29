using D365SpecViewer.Core;

namespace D365SpecViewer.Tests;

/// <summary>横断検索と要確認事項の抽出を検証する。</summary>
public sealed class SearchServiceTests
{
    private static readonly Lazy<SpecWorkspace> Workspace = new(() =>
    {
        var folder = TestPaths.SpecFolder;
        Assert.True(SpecWorkspaceLoader.LooksLikeSpecFolder(folder), $"成果物フォルダーが見つかりません: {folder}");
        return SpecWorkspaceLoader.Load(folder);
    });

    private static SpecWorkspace Ws => Workspace.Value;

    [Fact]
    public void 全角英数と大文字小文字の違いを吸収する()
    {
        Assert.Equal("dataverse", SearchService.Normalize("Ｄａｔａｖｅｒｓｅ"));
        Assert.Equal("ppr 100", SearchService.Normalize("ＰＰＲ　１００").Replace('　', ' '));
        Assert.True(SearchService.MatchesAll("Dataverse の容量", SearchService.SplitTerms("ｄａｔａｖｅｒｓｅ")));
    }

    [Fact]
    public void 空白区切りはAND条件になる()
    {
        var terms = SearchService.SplitTerms("Dataverse 容量");
        Assert.Equal(2, terms.Length);
        Assert.True(SearchService.MatchesAll("Dataverse の既定容量", terms));
        Assert.False(SearchService.MatchesAll("Dataverse のテーブル", terms));
    }

    [Fact]
    public void キーワードが空なら何も返さない()
    {
        Assert.Empty(SearchService.Search(Ws, "   "));
    }

    [Fact]
    public void 横断検索は3種別すべてから拾う()
    {
        var hits = SearchService.Search(Ws, "Dataverse");

        Assert.Contains(hits, h => h.Kind == HitKind.SpecText);
        Assert.Contains(hits, h => h.Kind == HitKind.Parameter);
        Assert.Contains(hits, h => h.Kind == HitKind.Source);

        // 技術仕様書のヒットは章へ、パラメータと出典は行へ戻れること
        Assert.All(hits.Where(h => h.Kind == HitKind.SpecText), h => Assert.NotEqual("", h.SectionId));
        Assert.All(hits.Where(h => h.Kind == HitKind.Parameter), h => Assert.NotNull(h.Parameter));
        Assert.All(hits.Where(h => h.Kind == HitKind.Source), h => Assert.NotNull(h.Source));
    }

    [Fact]
    public void 検索対象を絞ると該当種別だけになる()
    {
        var onlyParameters = SearchService.Search(Ws, "Dataverse", includeSpecText: false, includeSources: false);

        Assert.NotEmpty(onlyParameters);
        Assert.All(onlyParameters, h => Assert.Equal(HitKind.Parameter, h.Kind));
    }

    [Fact]
    public void 抜粋は検索語を含む位置から切り出される()
    {
        var hits = SearchService.Search(Ws, "PPR", includeSpecText: false, includeSources: false);

        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.DoesNotContain('\n', h.Snippet));
        Assert.Contains(hits, h => h.Snippet.Contains("PPR", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void 注意喚起ボックスは重要19件と注意17件()
    {
        var danger = SearchService.CollectCallouts(Ws, CalloutKind.Danger);
        var warn = SearchService.CollectCallouts(Ws, CalloutKind.Warn);

        Assert.Equal(19, danger.Count);
        Assert.Equal(17, warn.Count);

        // 種別を指定しなければ補足も含めた全件を返す
        Assert.Equal(
            SearchService.CollectCallouts(Ws).Count,
            danger.Count + warn.Count + SearchService.CollectCallouts(Ws, CalloutKind.Note).Count);
    }

    [Fact]
    public void 注意喚起ボックスは章に紐づいて取り出される()
    {
        foreach (var (doc, section, callout) in SearchService.CollectCallouts(Ws, CalloutKind.Danger, CalloutKind.Warn))
        {
            Assert.Contains(doc.Sections, s => ReferenceEquals(s, section));
            Assert.NotEqual("", SpecHtmlParser.ToPlainText(callout.Blocks).Trim());
        }
    }

    [Fact]
    public void 要確認事項の件数は未確認4件と注意喚起36件()
    {
        var unconfirmed = Ws.Parameters.Where(p => p.IsUnconfirmed).ToList();
        var callouts = SearchService.CollectCallouts(Ws, CalloutKind.Danger, CalloutKind.Warn);

        Assert.Equal(4, unconfirmed.Count);
        Assert.Equal(36, callouts.Count);
    }
}

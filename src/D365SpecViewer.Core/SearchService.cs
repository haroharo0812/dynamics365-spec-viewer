using System.Globalization;
using System.Text;

namespace D365SpecViewer.Core;

/// <summary>検索ヒットの種別。</summary>
public enum HitKind
{
    /// <summary>技術仕様書の本文。</summary>
    SpecText,
    /// <summary>パラメータシートの行。</summary>
    Parameter,
    /// <summary>出典一覧の行。</summary>
    Source,
}

/// <summary>検索結果の 1 件。</summary>
public sealed class SearchHit
{
    /// <summary>種別。</summary>
    public required HitKind Kind { get; init; }

    /// <summary>文書キー。</summary>
    public required string DocumentKey { get; init; }

    /// <summary>文書名。</summary>
    public required string DocumentTitle { get; init; }

    /// <summary>場所（章名・区分名など）。</summary>
    public required string Location { get; init; }

    /// <summary>見出し（項目名・ページ名など）。</summary>
    public required string Title { get; init; }

    /// <summary>該当箇所の抜粋。</summary>
    public required string Snippet { get; init; }

    /// <summary>ジャンプ先の章 id（技術仕様書）。</summary>
    public string SectionId { get; init; } = "";

    /// <summary>対応するパラメータ項目。</summary>
    public ParameterItem? Parameter { get; init; }

    /// <summary>対応する出典。</summary>
    public SourceItem? Source { get; init; }

    /// <summary>種別の表示名。</summary>
    public string KindLabel => Kind switch
    {
        HitKind.SpecText => "技術仕様書",
        HitKind.Parameter => "パラメータ",
        _ => "出典",
    };
}

/// <summary>調査結果の横断検索。</summary>
public static class SearchService
{
    /// <summary>検索用に正規化する（全角英数を半角へ、小文字化）。</summary>
    public static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return "";
        }

        return s.Normalize(NormalizationForm.FormKC).ToLower(CultureInfo.InvariantCulture);
    }

    /// <summary>空白区切りの検索語に分解する。</summary>
    public static string[] SplitTerms(string query)
        => Normalize(query)
            .Split([' ', '　', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Distinct()
            .ToArray();

    /// <summary>すべての検索語を含むか（AND 検索）。</summary>
    public static bool MatchesAll(string haystack, string[] terms)
    {
        if (terms.Length == 0)
        {
            return true;
        }

        var h = Normalize(haystack);
        return terms.All(t => h.Contains(t, StringComparison.Ordinal));
    }

    /// <summary>横断検索を実行する。</summary>
    public static List<SearchHit> Search(
        SpecWorkspace workspace,
        string query,
        bool includeSpecText = true,
        bool includeParameters = true,
        bool includeSources = true,
        int maxPerKind = 500)
    {
        var terms = SplitTerms(query);
        var hits = new List<SearchHit>();
        if (terms.Length == 0)
        {
            return hits;
        }

        if (includeParameters)
        {
            foreach (var p in workspace.Parameters)
            {
                if (!MatchesAll(p.SearchText, terms))
                {
                    continue;
                }

                hits.Add(new SearchHit
                {
                    Kind = HitKind.Parameter,
                    DocumentKey = p.DocumentKey,
                    DocumentTitle = p.DocumentTitle,
                    Location = $"{p.GroupId}. {p.GroupName}",
                    Title = $"{p.No}　{p.Item}",
                    Snippet = MakeSnippet($"{p.Value}　／　{p.Note}", terms),
                    Parameter = p,
                });

                if (hits.Count >= maxPerKind)
                {
                    break;
                }
            }
        }

        if (includeSpecText)
        {
            var added = 0;
            foreach (var doc in workspace.TechnicalSpecs)
            {
                foreach (var section in doc.Sections)
                {
                    foreach (var block in section.Blocks)
                    {
                        var text = SpecHtmlParser.ToPlainText([block]);
                        if (text.Trim().Length == 0 || !MatchesAll(text, terms))
                        {
                            continue;
                        }

                        hits.Add(new SearchHit
                        {
                            Kind = HitKind.SpecText,
                            DocumentKey = doc.Key,
                            DocumentTitle = doc.Title,
                            Location = section.Title,
                            Title = DescribeBlock(block),
                            Snippet = MakeSnippet(text, terms),
                            SectionId = section.Id,
                        });

                        if (++added >= maxPerKind)
                        {
                            break;
                        }
                    }

                    if (added >= maxPerKind)
                    {
                        break;
                    }
                }

                if (added >= maxPerKind)
                {
                    break;
                }
            }
        }

        if (includeSources)
        {
            var added = 0;
            foreach (var s in workspace.Sources)
            {
                if (!MatchesAll(s.SearchText, terms))
                {
                    continue;
                }

                hits.Add(new SearchHit
                {
                    Kind = HitKind.Source,
                    DocumentKey = s.DocumentKey,
                    DocumentTitle = s.DocumentTitle,
                    Location = $"出典 {s.No}",
                    Title = s.Title,
                    Snippet = MakeSnippet(s.Checked, terms),
                    Source = s,
                });

                if (++added >= maxPerKind)
                {
                    break;
                }
            }
        }

        return hits;
    }

    private static string DescribeBlock(SpecBlock block) => block switch
    {
        HeadingBlock h => SpecHtmlParser.ToPlainText(h.Runs),
        TableBlock => "（表）",
        ListBlock => "（箇条書き）",
        CalloutBlock c => c.Kind switch
        {
            CalloutKind.Danger => "【重要】",
            CalloutKind.Warn => "【注意】",
            _ => "【補足】",
        },
        _ => "（本文）",
    };

    /// <summary>最初に見つかった検索語の周辺を抜き出す。</summary>
    public static string MakeSnippet(string text, string[] terms, int radius = 60)
    {
        var flat = text.Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (flat.Length == 0)
        {
            return "";
        }

        var normalized = Normalize(flat);
        var index = -1;
        foreach (var t in terms)
        {
            var i = normalized.IndexOf(t, StringComparison.Ordinal);
            if (i >= 0 && (index < 0 || i < index))
            {
                index = i;
            }
        }

        if (index < 0)
        {
            return flat.Length <= radius * 2 ? flat : flat[..(radius * 2)] + "…";
        }

        // 正規化で長さが変わり得るため、安全側に丸めて元文字列から切り出す
        var start = Math.Max(0, Math.Min(index - radius, flat.Length - 1));
        var length = Math.Min(radius * 2, flat.Length - start);
        var sb = new StringBuilder();
        if (start > 0)
        {
            sb.Append('…');
        }

        sb.Append(flat.AsSpan(start, length));
        if (start + length < flat.Length)
        {
            sb.Append('…');
        }

        return sb.ToString();
    }

    /// <summary>注意喚起ボックスを場所付きで取り出す。</summary>
    public static List<(SpecDocument Doc, SpecSection Section, CalloutBlock Callout)> CollectCallouts(
        SpecWorkspace workspace,
        params CalloutKind[] kinds)
    {
        var wanted = kinds.Length == 0 ? [CalloutKind.Note, CalloutKind.Warn, CalloutKind.Danger] : kinds;
        var result = new List<(SpecDocument, SpecSection, CalloutBlock)>();

        foreach (var doc in workspace.TechnicalSpecs)
        {
            foreach (var section in doc.Sections)
            {
                foreach (var callout in Flatten(section.Blocks).OfType<CalloutBlock>())
                {
                    if (wanted.Contains(callout.Kind))
                    {
                        result.Add((doc, section, callout));
                    }
                }
            }
        }

        return result;
    }

    private static IEnumerable<SpecBlock> Flatten(IEnumerable<SpecBlock> blocks)
    {
        foreach (var b in blocks)
        {
            yield return b;
            if (b is CalloutBlock c)
            {
                foreach (var inner in Flatten(c.Blocks))
                {
                    yield return inner;
                }
            }
        }
    }
}

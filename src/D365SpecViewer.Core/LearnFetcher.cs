using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace D365SpecViewer.Core;

/// <summary>取得した 1 ページの状態。スナップショットとして JSON に保存する。</summary>
public sealed class PageSnapshot
{
    /// <summary>出典が属する文書キー。</summary>
    public string DocumentKey { get; init; } = "";

    /// <summary>出典番号。</summary>
    public int No { get; init; }

    /// <summary>出典一覧表に記載されたページ名。</summary>
    public string SourceTitle { get; init; } = "";

    /// <summary>出典一覧表に記載された URL。</summary>
    public string Url { get; init; } = "";

    /// <summary>リダイレクト後の URL。</summary>
    public string FinalUrl { get; init; } = "";

    /// <summary>HTTP ステータスコード。</summary>
    public int HttpStatus { get; init; }

    /// <summary>Content-Type。</summary>
    public string ContentType { get; init; } = "";

    /// <summary>ページの &lt;title&gt;。</summary>
    public string PageTitle { get; init; } = "";

    /// <summary>meta description。</summary>
    public string Description { get; init; } = "";

    /// <summary>meta ms.service。</summary>
    public string MsService { get; init; } = "";

    /// <summary>meta ms.topic。</summary>
    public string MsTopic { get; init; } = "";

    /// <summary>meta ms.date（記事の基準日）。</summary>
    public DateTimeOffset? MsDate { get; init; }

    /// <summary>meta updated_at（最終更新日時）。</summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>HTTP ヘッダーの Last-Modified（PDF など HTML 以外向け）。</summary>
    public DateTimeOffset? LastModified { get; init; }

    /// <summary>Content-Length。不明な場合は 0。</summary>
    public long ContentLength { get; init; }

    /// <summary>meta original_content_git_url（Markdown 原典）。</summary>
    public string GitUrl { get; init; } = "";

    /// <summary>本文の見出し（h1〜h3）。</summary>
    public IReadOnlyList<string> Headings { get; init; } = [];

    /// <summary>本文の文字数。</summary>
    public int TextLength { get; init; }

    /// <summary>本文の SHA-256（先頭 16 バイトを 16 進表記）。</summary>
    public string TextHash { get; init; } = "";

    /// <summary>本文の冒頭。</summary>
    public string Excerpt { get; init; } = "";

    /// <summary>取得に失敗した場合の理由。</summary>
    public string Error { get; init; } = "";

    /// <summary>取得日時。</summary>
    public DateTimeOffset FetchedAt { get; init; }

    /// <summary>正常に取得できたか。</summary>
    public bool Ok => Error.Length == 0 && HttpStatus is >= 200 and < 300;

    /// <summary>公開側の更新日。ms.date・updated_at・Last-Modified のうち最も新しいもの。</summary>
    public DateTimeOffset? PublishedDate
    {
        get
        {
            DateTimeOffset? best = null;
            foreach (var d in new[] { MsDate, UpdatedAt, LastModified })
            {
                if (d.HasValue && (best is null || d.Value > best.Value))
                {
                    best = d;
                }
            }

            return best;
        }
    }
}

/// <summary>Microsoft Learn などの出典ページを取得して状態を記録する。</summary>
public static class LearnFetcher
{
    /// <summary>
    /// 本文の取り出し方の版。上げると前回スナップショットとの本文比較を行わない
    /// （取り出し方の変更を「本文が変化」と誤検知しないため）。
    /// </summary>
    public const int ExtractorVersion = 3;

    private static readonly HashSet<string> SkipTags =
    [
        "script", "style", "nav", "header", "footer", "aside",
        "form", "button", "select", "svg", "noscript", "template",
    ];

    /// <summary>
    /// Microsoft Learn のページ内で本文ではない部品の id。
    /// 「ms-- で始まる id」で一括除外しないのは、ハブページの本文が
    /// ms--hub-page-content に入っていて本文ごと消えてしまうため。
    /// </summary>
    private static readonly HashSet<string> ChromeIds =
    [
        "ms--content-header", "ms--focus-mode-button", "ms--in-this-article",
        "ms--additional-resources", "ms--inline-notifications",
        "ms--ai-summary", "ms--ai-summary-cta", "ms--ai-summary-header",
        "action-panel", "article-header", "article-metadata", "user-feedback",
        "ai-summary", "ai-summary-cta", "center-doc-outline", "assertive-live-region",
        "unsupported-browser", "site-user-feedback-footer",
    ];

    /// <summary>本文ではない部品の role。</summary>
    private static readonly HashSet<string> ChromeRoles =
    [
        "dialog", "alert", "navigation", "banner", "contentinfo", "search",
    ];

    /// <summary>ページの枠（目次・フィードバック・ポップオーバー等）なら true。</summary>
    private static bool IsChrome(HtmlToken token)
    {
        // hidden なテンプレート（サインイン要求の告知など）は表示されないので本文に含めない
        if (token.Attributes.ContainsKey("hidden") || token.Attr("aria-hidden") == "true")
        {
            return true;
        }

        if (ChromeIds.Contains(token.Attr("id")))
        {
            return true;
        }

        if (ChromeRoles.Contains(token.Attr("role")))
        {
            return true;
        }

        foreach (var c in token.Attr("class").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (c is "popover-content" or "visually-hidden")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>取得用の HttpClient を作る。</summary>
    public static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40) };
        // Microsoft Learn は UA が無いと 406 を返すことがある
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) D365SpecViewer/1.0");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9,ja;q=0.8");
        return client;
    }

    /// <summary>出典 1 件を取得する。</summary>
    public static async Task<PageSnapshot> FetchAsync(HttpClient client, SourceItem source, CancellationToken token)
    {
        var now = DateTimeOffset.Now;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, source.Url);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

            var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
            var basis = new PageSnapshot
            {
                DocumentKey = source.DocumentKey,
                No = source.No,
                SourceTitle = source.Title,
                Url = source.Url,
                FinalUrl = response.RequestMessage?.RequestUri?.ToString() ?? source.Url,
                HttpStatus = (int)response.StatusCode,
                ContentType = contentType,
                ContentLength = response.Content.Headers.ContentLength ?? 0,
                LastModified = response.Content.Headers.LastModified,
                FetchedAt = now,
            };

            if (!response.IsSuccessStatusCode)
            {
                return With(basis, error: $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            // HTML 以外（ライセンスガイド PDF など）は本文を取らず、ヘッダーだけ記録する
            if (!contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                return basis;
            }

            var html = await response.Content.ReadAsStringAsync(token);
            return Enrich(basis, html);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Failure(source, now, "タイムアウト");
        }
        catch (Exception ex)
        {
            return Failure(source, now, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static PageSnapshot Failure(SourceItem source, DateTimeOffset now, string error) => new()
    {
        DocumentKey = source.DocumentKey,
        No = source.No,
        SourceTitle = source.Title,
        Url = source.Url,
        FetchedAt = now,
        Error = error,
    };

    private static PageSnapshot With(PageSnapshot s, string error) => new()
    {
        DocumentKey = s.DocumentKey,
        No = s.No,
        SourceTitle = s.SourceTitle,
        Url = s.Url,
        FinalUrl = s.FinalUrl,
        HttpStatus = s.HttpStatus,
        ContentType = s.ContentType,
        ContentLength = s.ContentLength,
        LastModified = s.LastModified,
        FetchedAt = s.FetchedAt,
        Error = error,
    };

    /// <summary>HTML からメタ情報と本文を取り出してスナップショットを仕上げる。</summary>
    public static PageSnapshot Enrich(PageSnapshot basis, string html)
    {
        var (meta, title, headings, text) = ParseHtml(html);

        return new PageSnapshot
        {
            DocumentKey = basis.DocumentKey,
            No = basis.No,
            SourceTitle = basis.SourceTitle,
            Url = basis.Url,
            FinalUrl = basis.FinalUrl,
            HttpStatus = basis.HttpStatus,
            ContentType = basis.ContentType,
            ContentLength = basis.ContentLength,
            LastModified = basis.LastModified,
            FetchedAt = basis.FetchedAt,
            PageTitle = title,
            Description = Get(meta, "description"),
            MsService = Get(meta, "ms.service"),
            MsTopic = Get(meta, "ms.topic"),
            MsDate = ParseDate(Get(meta, "ms.date")),
            UpdatedAt = ParseDate(Get(meta, "updated_at")),
            GitUrl = Get(meta, "original_content_git_url"),
            Headings = headings,
            TextLength = text.Length,
            TextHash = Hash(text),
            Excerpt = text.Length <= 400 ? text : text[..400] + "…",
        };
    }

    private static string Get(Dictionary<string, string> meta, string key)
        => meta.TryGetValue(key, out var v) ? v : "";

    /// <summary>文字列を SHA-256 の先頭 16 バイトで要約する。</summary>
    public static string Hash(string text)
    {
        if (text.Length == 0)
        {
            return "";
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes.AsSpan(0, 16)).ToLowerInvariant();
    }

    /// <summary>ISO 8601 など一般的な表記の日付を読む。</summary>
    public static DateTimeOffset? ParseDate(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            s,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var d)
            ? d
            : null;
    }

    /// <summary>HTML から meta・title・見出し・本文を取り出す。</summary>
    internal static (Dictionary<string, string> Meta, string Title, List<string> Headings, string Text) ParseHtml(string html)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var headings = new List<string>();
        var title = "";

        var body = new StringBuilder();
        var main = new StringBuilder();

        var inTitle = false;
        var inMain = false;
        var mainDepth = 0;
        var headingLevel = 0;
        var heading = new StringBuilder();
        var skipTag = "";
        var skipDepth = 0;

        foreach (var token in HtmlTokenizer.Tokenize(html))
        {
            switch (token.Kind)
            {
                case HtmlTokenKind.StartTag:
                    if (skipDepth > 0)
                    {
                        if (token.Name == skipTag)
                        {
                            skipDepth++;
                        }

                        continue;
                    }

                    if (SkipTags.Contains(token.Name) || IsChrome(token))
                    {
                        skipTag = token.Name;
                        skipDepth = 1;
                        continue;
                    }

                    switch (token.Name)
                    {
                        case "meta":
                            var name = token.Attr("name");
                            if (name.Length == 0)
                            {
                                name = token.Attr("property");
                            }

                            if (name.Length > 0 && !meta.ContainsKey(name))
                            {
                                meta[name] = token.Attr("content");
                            }

                            break;

                        case "title":
                            inTitle = true;
                            break;

                        case "main":
                            inMain = true;
                            mainDepth++;
                            break;

                        case "h1" or "h2" or "h3":
                            headingLevel = token.Name[1] - '0';
                            heading.Clear();
                            break;
                    }

                    break;

                case HtmlTokenKind.EndTag:
                    if (skipDepth > 0)
                    {
                        if (token.Name == skipTag)
                        {
                            skipDepth--;
                        }

                        continue;
                    }

                    switch (token.Name)
                    {
                        case "title":
                            inTitle = false;
                            break;

                        case "main":
                            mainDepth = Math.Max(0, mainDepth - 1);
                            if (mainDepth == 0)
                            {
                                inMain = false;
                            }

                            break;

                        case "h1" or "h2" or "h3":
                            if (headingLevel > 0)
                            {
                                var h = HtmlTokenizer.CollapseWhitespace(heading.ToString()).Trim();
                                if (h.Length > 0)
                                {
                                    headings.Add(new string('#', headingLevel) + " " + h);
                                }

                                headingLevel = 0;
                            }

                            break;
                    }

                    break;

                case HtmlTokenKind.Text:
                    if (skipDepth > 0)
                    {
                        continue;
                    }

                    if (inTitle)
                    {
                        title += token.Text;
                        continue;
                    }

                    if (headingLevel > 0)
                    {
                        heading.Append(token.Text);
                    }

                    body.Append(token.Text).Append(' ');
                    if (inMain)
                    {
                        main.Append(token.Text).Append(' ');
                    }

                    break;
            }
        }

        var text = main.Length > 0 ? main.ToString() : body.ToString();
        text = HtmlTokenizer.CollapseWhitespace(text).Replace('\n', ' ');
        text = HtmlTokenizer.CollapseWhitespace(text).Trim();

        return (meta, HtmlTokenizer.CollapseWhitespace(title).Trim(), headings, text);
    }
}

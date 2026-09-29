using System.Net;
using System.Text;

namespace D365SpecViewer.Core;

/// <summary>トークンの種別。</summary>
internal enum HtmlTokenKind
{
    /// <summary>開始タグ。</summary>
    StartTag,
    /// <summary>終了タグ。</summary>
    EndTag,
    /// <summary>テキスト。</summary>
    Text,
}

/// <summary>HTML の 1 トークン。</summary>
internal sealed class HtmlToken
{
    /// <summary>種別。</summary>
    public required HtmlTokenKind Kind { get; init; }

    /// <summary>タグ名（小文字）。テキストの場合は空。</summary>
    public string Name { get; init; } = "";

    /// <summary>テキスト内容（実体参照は解決済み）。</summary>
    public string Text { get; init; } = "";

    /// <summary>属性（キーは小文字）。</summary>
    public Dictionary<string, string> Attributes { get; init; } = [];

    /// <summary>属性値を取得する。存在しない場合は空文字。</summary>
    public string Attr(string name) => Attributes.TryGetValue(name, out var v) ? v : "";
}

/// <summary>
/// 本ツールが生成した HTML 成果物を読むための最小限のトークナイザー。
/// 汎用の HTML パーサーではなく、整形式であることを前提とする。
/// </summary>
internal static class HtmlTokenizer
{
    private static readonly HashSet<string> RawTextTags = ["script", "style"];

    /// <summary>HTML をトークン列に分解する。</summary>
    public static List<HtmlToken> Tokenize(string html)
    {
        var tokens = new List<HtmlToken>();
        var i = 0;
        var n = html.Length;

        while (i < n)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0)
            {
                AddText(tokens, html[i..]);
                break;
            }

            if (lt > i)
            {
                AddText(tokens, html[i..lt]);
            }

            // コメント・DOCTYPE は読み飛ばす
            if (lt + 3 < n && html[lt + 1] == '!' && html[lt + 2] == '-' && html[lt + 3] == '-')
            {
                var end = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                i = end < 0 ? n : end + 3;
                continue;
            }

            if (lt + 1 < n && html[lt + 1] == '!')
            {
                var end = html.IndexOf('>', lt);
                i = end < 0 ? n : end + 1;
                continue;
            }

            var gt = FindTagEnd(html, lt);
            if (gt < 0)
            {
                AddText(tokens, html[lt..]);
                break;
            }

            var inner = html[(lt + 1)..gt];
            i = gt + 1;

            if (inner.StartsWith('/'))
            {
                var name = inner[1..].Trim().ToLowerInvariant();
                tokens.Add(new HtmlToken { Kind = HtmlTokenKind.EndTag, Name = name });
                continue;
            }

            var token = ParseStartTag(inner);
            tokens.Add(token);

            // script / style の中身はテキストとして扱わず読み飛ばす
            if (RawTextTags.Contains(token.Name))
            {
                var close = html.IndexOf("</" + token.Name, i, StringComparison.OrdinalIgnoreCase);
                if (close < 0)
                {
                    i = n;
                }
                else
                {
                    var closeEnd = html.IndexOf('>', close);
                    i = closeEnd < 0 ? n : closeEnd + 1;
                    tokens.Add(new HtmlToken { Kind = HtmlTokenKind.EndTag, Name = token.Name });
                }
            }
        }

        return tokens;
    }

    private static void AddText(List<HtmlToken> tokens, string raw)
    {
        if (raw.Length == 0)
        {
            return;
        }

        tokens.Add(new HtmlToken { Kind = HtmlTokenKind.Text, Text = WebUtility.HtmlDecode(raw) });
    }

    /// <summary>属性値の引用符内にある '&gt;' を終端と誤認しないようにタグの終端を探す。</summary>
    private static int FindTagEnd(string html, int start)
    {
        var quote = '\0';
        for (var i = start + 1; i < html.Length; i++)
        {
            var c = html[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i;
            }
        }

        return -1;
    }

    private static HtmlToken ParseStartTag(string inner)
    {
        inner = inner.TrimEnd('/').Trim();
        var sp = inner.IndexOfAny([' ', '\t', '\r', '\n']);
        var name = (sp < 0 ? inner : inner[..sp]).ToLowerInvariant();
        var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (sp > 0)
        {
            ParseAttributes(inner[sp..], attrs);
        }

        return new HtmlToken { Kind = HtmlTokenKind.StartTag, Name = name, Attributes = attrs };
    }

    private static void ParseAttributes(string s, Dictionary<string, string> attrs)
    {
        var i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            if (i >= s.Length)
            {
                break;
            }

            var nameStart = i;
            while (i < s.Length && s[i] != '=' && !char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            var key = s[nameStart..i].Trim().ToLowerInvariant();
            if (key.Length == 0)
            {
                i++;
                continue;
            }

            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            var value = "";
            if (i < s.Length && s[i] == '=')
            {
                i++;
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }

                if (i < s.Length && (s[i] == '"' || s[i] == '\''))
                {
                    var q = s[i++];
                    var vs = i;
                    while (i < s.Length && s[i] != q)
                    {
                        i++;
                    }

                    value = s[vs..Math.Min(i, s.Length)];
                    i++;
                }
                else
                {
                    var vs = i;
                    while (i < s.Length && !char.IsWhiteSpace(s[i]))
                    {
                        i++;
                    }

                    value = s[vs..i];
                }
            }

            attrs[key] = WebUtility.HtmlDecode(value);
        }
    }

    /// <summary>実体参照を解決したうえで空白を 1 つに詰める。</summary>
    public static string CollapseWhitespace(string s)
    {
        var sb = new StringBuilder(s.Length);
        var lastWasSpace = false;
        foreach (var c in s)
        {
            if (c == '\n')
            {
                sb.Append('\n');
                lastWasSpace = false;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace)
                {
                    sb.Append(' ');
                }

                lastWasSpace = true;
            }
            else
            {
                sb.Append(c);
                lastWasSpace = false;
            }
        }

        return sb.ToString();
    }
}

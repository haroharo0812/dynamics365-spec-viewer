using System.Text;
using System.Text.RegularExpressions;

namespace D365SpecViewer.Core;

/// <summary>
/// 調査成果物の HTML を読み取って <see cref="SpecDocument"/> に変換する。
/// </summary>
public static partial class SpecHtmlParser
{
    private enum TextMode
    {
        None,
        HeaderTitle,
        HeaderSubtitle,
        SectionTitle,
        Heading3,
        Heading4,
        Paragraph,
        ListItem,
        TableCell,
    }

    /// <summary>HTML ファイルを読み込んで文書に変換する。</summary>
    public static SpecDocument ParseFile(string path, string key, DocumentKind kind)
    {
        var html = File.ReadAllText(path, Encoding.UTF8);
        return Parse(html, key, kind, path);
    }

    /// <summary>HTML 文字列を文書に変換する。</summary>
    public static SpecDocument Parse(string html, string key, DocumentKind kind, string path = "")
    {
        var state = new ParseState();
        foreach (var token in HtmlTokenizer.Tokenize(html))
        {
            switch (token.Kind)
            {
                case HtmlTokenKind.StartTag:
                    state.OnStart(token);
                    break;
                case HtmlTokenKind.EndTag:
                    state.OnEnd(token.Name);
                    break;
                default:
                    state.OnText(token.Text);
                    break;
            }
        }

        var sections = state.Sections
            .Select(s =>
            {
                var (number, shortTitle) = SplitChapterTitle(s.Title);
                return new SpecSection
                {
                    Id = s.Id,
                    Title = s.Title,
                    Blocks = s.Blocks,
                    ChapterNumber = number,
                    ShortTitle = shortTitle,
                };
            })
            .ToList();

        return new SpecDocument
        {
            Key = key,
            Title = state.DocumentTitle,
            Subtitle = state.DocumentSubtitle,
            Kind = kind,
            FilePath = path,
            Sections = sections,
            Lead = state.Lead,
        };
    }

    [GeneratedRegex(@"^第(\d+)章[\s　]*(.*)$")]
    private static partial Regex ChapterPattern();

    private static (int Number, string Short) SplitChapterTitle(string title)
    {
        var m = ChapterPattern().Match(title);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var no))
        {
            return (no, m.Groups[2].Value.Trim());
        }

        return (0, title);
    }

    /// <summary>連結したプレーンテキストを取り出す。</summary>
    public static string ToPlainText(IEnumerable<SpecRun> runs)
        => string.Concat(runs.Select(r => r.Text)).Trim();

    /// <summary>ブロック配下のテキストを再帰的に連結する。</summary>
    public static string ToPlainText(IEnumerable<SpecBlock> blocks)
    {
        var sb = new StringBuilder();
        Walk(blocks, sb);
        return sb.ToString();

        static void Walk(IEnumerable<SpecBlock> items, StringBuilder sb)
        {
            foreach (var b in items)
            {
                switch (b)
                {
                    case HeadingBlock h:
                        sb.AppendLine(ToPlainText(h.Runs));
                        break;
                    case ParagraphBlock p:
                        sb.AppendLine(ToPlainText(p.Runs));
                        break;
                    case ListBlock l:
                        foreach (var it in l.Items)
                        {
                            sb.AppendLine(ToPlainText(it.Runs));
                        }

                        break;
                    case TableBlock t:
                        foreach (var row in t.Rows)
                        {
                            sb.AppendLine(string.Join(" | ", row.Select(c => ToPlainText(c.Runs))));
                        }

                        break;
                    case CalloutBlock c:
                        Walk(c.Blocks, sb);
                        break;
                }
            }
        }
    }

    private sealed class MutableSection
    {
        public string Id { get; init; } = "";

        public string Title { get; set; } = "";

        public List<SpecBlock> Blocks { get; } = [];
    }

    private sealed class ParseState
    {
        private readonly List<SpecRun> _runs = [];
        private readonly Stack<string> _formatStack = new();

        private TextMode _mode = TextMode.None;
        private bool _bold;
        private bool _code;
        private bool _red;
        private bool _sup;
        private string? _href;

        private string _skipTag = "";        // nav / toolbar / footer の中
        private int _skipDepth;
        private bool _inHeader;

        private MutableSection? _current;
        private List<SpecBlock>? _calloutBlocks;
        private CalloutKind _calloutKind;

        private List<SpecListItem>? _listItems;
        private bool _listOrdered;
        private int _listDepth;

        private List<List<TableCellModel>>? _tableRows;
        private List<TableCellModel>? _tableRow;
        private bool _cellIsHeader;
        private int _cellColSpan = 1;
        private double? _cellWidth;
        private string _cellClass = "";

        public List<MutableSection> Sections { get; } = [];

        public List<SpecBlock> Lead { get; } = [];

        public string DocumentTitle { get; private set; } = "";

        public string DocumentSubtitle { get; private set; } = "";

        private List<SpecBlock> Target
        {
            get
            {
                if (_calloutBlocks is not null)
                {
                    return _calloutBlocks;
                }

                return _current?.Blocks ?? Lead;
            }
        }

        public void OnStart(HtmlToken t)
        {
            var cls = t.Attr("class");

            if (_skipDepth > 0)
            {
                if (t.Name == _skipTag)
                {
                    _skipDepth++;
                }

                return;
            }

            if (IsSkipContainer(t.Name, cls))
            {
                _skipTag = t.Name;
                _skipDepth = 1;
                return;
            }

            switch (t.Name)
            {
                case "header":
                    _inHeader = true;
                    return;
                case "section":
                    FlushPending();
                    _current = new MutableSection { Id = t.Attr("id") };
                    Sections.Add(_current);
                    return;
                case "h1" when _inHeader:
                    Begin(TextMode.HeaderTitle);
                    return;
                case "p" when _inHeader:
                    Begin(TextMode.HeaderSubtitle);
                    return;
                case "h2":
                    Begin(TextMode.SectionTitle);
                    return;
                case "h3":
                    Begin(TextMode.Heading3);
                    return;
                case "h4":
                    Begin(TextMode.Heading4);
                    return;
                case "p":
                    Begin(TextMode.Paragraph);
                    return;
                case "div" when IsCallout(cls):
                    _calloutKind = cls.Contains("danger") ? CalloutKind.Danger
                        : cls.Contains("warn") ? CalloutKind.Warn
                        : CalloutKind.Note;
                    _calloutBlocks = [];
                    Begin(TextMode.Paragraph);   // 注意喚起ボックスは素のテキストを直接持つ
                    return;
                case "ul":
                case "ol":
                    StartList(t.Name == "ol");
                    return;
                case "li":
                    Begin(TextMode.ListItem);
                    return;
                case "table":
                    _tableRows = [];
                    return;
                case "tr":
                    _tableRow = [];
                    return;
                case "td":
                case "th":
                    _cellIsHeader = t.Name == "th";
                    _cellColSpan = int.TryParse(t.Attr("colspan"), out var cs) ? Math.Max(1, cs) : 1;
                    _cellClass = cls;
                    _cellWidth = ParseWidth(t.Attr("style"));
                    Begin(TextMode.TableCell);
                    return;
                case "strong":
                case "b":
                    _formatStack.Push("bold");
                    _bold = true;
                    return;
                case "code":
                    _formatStack.Push("code");
                    _code = true;
                    return;
                case "sup":
                    _formatStack.Push("sup");
                    _sup = true;
                    return;
                case "span":
                    _formatStack.Push(cls.Contains("unconfirmed") ? "red" : "span");
                    if (cls.Contains("unconfirmed"))
                    {
                        _red = true;
                        _bold = true;
                    }

                    return;
                case "a":
                    _formatStack.Push("a");
                    _href = t.Attr("href");
                    return;
                case "br":
                    Add("\n");
                    return;
            }
        }

        public void OnEnd(string name)
        {
            if (_skipDepth > 0)
            {
                if (name == _skipTag)
                {
                    _skipDepth--;
                }

                return;
            }

            switch (name)
            {
                case "header":
                    _inHeader = false;
                    return;
                case "h1" when _mode == TextMode.HeaderTitle:
                    DocumentTitle = Flush();
                    return;
                case "p" when _mode == TextMode.HeaderSubtitle:
                    DocumentSubtitle = Flush();
                    return;
                case "h2" when _mode == TextMode.SectionTitle:
                {
                    var title = Flush();
                    if (_current is not null && _current.Title.Length == 0)
                    {
                        _current.Title = title;
                    }

                    return;
                }

                case "h3" when _mode == TextMode.Heading3:
                    Emit(new HeadingBlock(3, TakeRuns()));
                    return;
                case "h4" when _mode == TextMode.Heading4:
                    Emit(new HeadingBlock(4, TakeRuns()));
                    return;
                case "p" when _mode == TextMode.Paragraph:
                    EmitParagraph();
                    return;
                case "li" when _mode == TextMode.ListItem:
                {
                    var runs = TakeRuns();
                    if (_listItems is not null && runs.Count > 0)
                    {
                        _listItems.Add(new SpecListItem(Math.Max(0, _listDepth - 1), runs));
                    }

                    _mode = TextMode.None;
                    return;
                }

                case "ul":
                case "ol":
                    EndList();
                    return;
                case "td":
                case "th":
                    if (_mode == TextMode.TableCell)
                    {
                        EndCell();
                    }

                    return;
                case "tr":
                    if (_tableRow is { Count: > 0 })
                    {
                        _tableRows?.Add(_tableRow);
                    }

                    _tableRow = null;
                    return;
                case "table":
                    if (_tableRows is { Count: > 0 })
                    {
                        Emit(new TableBlock(_tableRows.Select(r => (IReadOnlyList<TableCellModel>)r).ToList()));
                    }

                    _tableRows = null;
                    return;
                case "div" when _calloutBlocks is not null:
                {
                    EmitParagraph();
                    var blocks = _calloutBlocks;
                    _calloutBlocks = null;
                    Target.Add(new CalloutBlock(_calloutKind, blocks));
                    return;
                }

                case "strong":
                case "b":
                case "code":
                case "sup":
                case "span":
                case "a":
                    PopFormat();
                    return;
            }
        }

        public void OnText(string text)
        {
            if (_skipDepth > 0 || _mode == TextMode.None)
            {
                return;
            }

            var normalized = HtmlTokenizer.CollapseWhitespace(text.Replace("\r", ""));
            if (normalized.Trim().Length == 0 && _runs.Count == 0)
            {
                return;
            }

            Add(normalized);
        }

        private static bool IsSkipContainer(string name, string cls)
            => name == "nav" || name == "footer" || (name == "div" && cls.Contains("toolbar"));

        private static bool IsCallout(string cls)
            => cls is "note" or "warn" or "danger" or "lead";

        private static double? ParseWidth(string style)
        {
            if (style.Length == 0)
            {
                return null;
            }

            var m = Regex.Match(style, @"width:\s*([\d.]+)%");
            return m.Success && double.TryParse(m.Groups[1].Value, out var v) ? v : null;
        }

        private void Begin(TextMode mode)
        {
            // 注意喚起ボックス内で <p> などが始まる場合、直前の素テキストを段落として確定する
            if (_mode == TextMode.Paragraph && _runs.Count > 0 && mode != TextMode.Paragraph)
            {
                EmitParagraph();
            }

            _mode = mode;
            _runs.Clear();
        }

        private void Add(string text)
        {
            if (text.Length == 0 || _mode == TextMode.None)
            {
                return;
            }

            _runs.Add(new SpecRun(text, _bold, _code, _red, _sup, _href));
        }

        private string Flush()
        {
            var s = string.Concat(_runs.Select(r => r.Text)).Trim();
            _runs.Clear();
            _mode = TextMode.None;
            return s;
        }

        private List<SpecRun> TakeRuns()
        {
            var list = _runs.Where(r => r.Text.Length > 0).ToList();
            _runs.Clear();
            _mode = TextMode.None;
            return list;
        }

        private void Emit(SpecBlock block)
        {
            Target.Add(block);
        }

        private void EmitParagraph()
        {
            var runs = TakeRuns();
            if (runs.Count > 0 && runs.Any(r => r.Text.Trim().Length > 0))
            {
                Emit(new ParagraphBlock(runs));
            }
        }

        private void StartList(bool ordered)
        {
            if (_mode == TextMode.ListItem && _listItems is not null)
            {
                var pending = TakeRuns();
                if (pending.Count > 0)
                {
                    _listItems.Add(new SpecListItem(Math.Max(0, _listDepth - 1), pending));
                }
            }

            if (_listDepth == 0)
            {
                _listItems = [];
                _listOrdered = ordered;
            }

            _listDepth++;
            _mode = TextMode.None;
        }

        private void EndList()
        {
            _listDepth = Math.Max(0, _listDepth - 1);
            if (_listDepth != 0)
            {
                return;
            }

            if (_listItems is { Count: > 0 })
            {
                Emit(new ListBlock(_listOrdered, _listItems));
            }

            _listItems = null;
        }

        private void EndCell()
        {
            var runs = TakeRuns();
            _tableRow?.Add(new TableCellModel(runs, _cellIsHeader, _cellColSpan, _cellWidth, _cellClass));
            _cellColSpan = 1;
            _cellWidth = null;
            _cellClass = "";
            _cellIsHeader = false;
        }

        private void PopFormat()
        {
            if (_formatStack.Count == 0)
            {
                return;
            }

            var kind = _formatStack.Pop();
            switch (kind)
            {
                case "bold":
                    _bold = _formatStack.Contains("bold") || _formatStack.Contains("red");
                    break;
                case "code":
                    _code = _formatStack.Contains("code");
                    break;
                case "sup":
                    _sup = _formatStack.Contains("sup");
                    break;
                case "red":
                    _red = _formatStack.Contains("red");
                    _bold = _formatStack.Contains("bold") || _red;
                    break;
                case "a":
                    _href = null;
                    break;
            }
        }

        private void FlushPending()
        {
            if (_mode == TextMode.Paragraph)
            {
                EmitParagraph();
            }

            _runs.Clear();
            _mode = TextMode.None;
        }
    }
}

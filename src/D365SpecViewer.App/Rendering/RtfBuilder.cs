using System.Drawing;
using System.Globalization;
using System.Text;
using D365SpecViewer.Core;

namespace D365SpecViewer.App.Rendering;

/// <summary>
/// <see cref="SpecRun"/> の並びから RichTextBox 用の RTF を組み立てる。
/// </summary>
internal sealed class RtfBuilder
{
    private readonly StringBuilder _body = new();
    private readonly List<Color> _colors = [];
    private readonly string _bodyFont;
    private readonly string _monoFont;
    private readonly int _fontHalfPoints;

    /// <summary>ビルダーを生成する。</summary>
    /// <param name="bodyFont">本文フォント名。</param>
    /// <param name="monoFont">等幅フォント名。</param>
    /// <param name="pointSize">本文の文字サイズ（pt）。</param>
    public RtfBuilder(string bodyFont, string monoFont, float pointSize)
    {
        _bodyFont = bodyFont;
        _monoFont = monoFont;
        _fontHalfPoints = (int)Math.Round(pointSize * 2);
        _colors.Add(Color.Black);
    }

    /// <summary>段落を追加する。</summary>
    public void AddParagraph(IReadOnlyList<SpecRun> runs, int indentTwips = 0, int spaceAfterTwips = 90)
    {
        _body.Append("\\pard");
        if (indentTwips > 0)
        {
            _body.Append(CultureInfo.InvariantCulture, $"\\li{indentTwips}");
        }

        _body.Append(CultureInfo.InvariantCulture, $"\\sa{spaceAfterTwips}\\sl-260\\slmult0 ");
        AppendRuns(runs);
        _body.Append("\\par\n");
    }

    /// <summary>箇条書きの 1 項目を追加する。</summary>
    public void AddListItem(IReadOnlyList<SpecRun> runs, int level, string bullet)
    {
        var indent = 200 + (level * 260);
        _body.Append(CultureInfo.InvariantCulture, $"\\pard\\li{indent + 200}\\fi-200\\sa60\\sl-260\\slmult0 ");
        AppendText(bullet + " ", false, false, null, false);
        AppendRuns(runs);
        _body.Append("\\par\n");
    }

    /// <summary>見出しを追加する。</summary>
    public void AddHeading(IReadOnlyList<SpecRun> runs, Color color, float pointSize)
    {
        var size = (int)Math.Round(pointSize * 2);
        _body.Append(CultureInfo.InvariantCulture, $"\\pard\\sb140\\sa70\\sl-280\\slmult0\\b\\fs{size}\\cf{ColorIndex(color)} ");
        foreach (var run in runs)
        {
            AppendText(run.Text, false, run.Code, null, run.Sup);
        }

        _body.Append(CultureInfo.InvariantCulture, $"\\b0\\fs{_fontHalfPoints}\\cf0\\par\n");
    }

    /// <summary>完成した RTF 文字列を返す。</summary>
    public string Build()
    {
        var sb = new StringBuilder();
        sb.Append("{\\rtf1\\ansi\\ansicpg65001\\deff0");
        sb.Append("{\\fonttbl{\\f0\\fnil\\fcharset128 ").Append(_bodyFont).Append(";}");
        sb.Append("{\\f1\\fmodern\\fcharset0 ").Append(_monoFont).Append(";}}");

        sb.Append("{\\colortbl ;");
        foreach (var c in _colors.Skip(1))
        {
            sb.Append(CultureInfo.InvariantCulture, $"\\red{c.R}\\green{c.G}\\blue{c.B};");
        }

        sb.Append('}');
        sb.Append(CultureInfo.InvariantCulture, $"\\f0\\fs{_fontHalfPoints}\n");
        sb.Append(_body);
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>本文が空かどうか。</summary>
    public bool IsEmpty => _body.Length == 0;

    private void AppendRuns(IReadOnlyList<SpecRun> runs)
    {
        foreach (var run in runs)
        {
            AppendText(run.Text, run.Bold, run.Code, run.Red ? SpecColors.Danger : null, run.Sup);
        }
    }

    private void AppendText(string text, bool bold, bool code, Color? color, bool sup)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (bold)
        {
            _body.Append("\\b ");
        }

        if (code)
        {
            _body.Append("\\f1 ");
        }

        if (sup)
        {
            _body.Append("\\super ");
        }

        if (color is { } c)
        {
            _body.Append(CultureInfo.InvariantCulture, $"\\cf{ColorIndex(c)} ");
        }

        Escape(text, _body);

        if (color is not null)
        {
            _body.Append("\\cf0 ");
        }

        if (sup)
        {
            _body.Append("\\nosupersub ");
        }

        if (code)
        {
            _body.Append("\\f0 ");
        }

        if (bold)
        {
            _body.Append("\\b0 ");
        }
    }

    private int ColorIndex(Color color)
    {
        for (var i = 1; i < _colors.Count; i++)
        {
            if (_colors[i].ToArgb() == color.ToArgb())
            {
                return i;
            }
        }

        _colors.Add(color);
        return _colors.Count - 1;
    }

    /// <summary>RTF の特殊文字と非 ASCII をエスケープする。</summary>
    internal static void Escape(string text, StringBuilder sb)
    {
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '{':
                    sb.Append("\\{");
                    break;
                case '}':
                    sb.Append("\\}");
                    break;
                case '\n':
                    sb.Append("\\line ");
                    break;
                case '\r':
                    break;
                default:
                    if (ch < 128)
                    {
                        sb.Append(ch);
                    }
                    else
                    {
                        // RichTextBox は \uN? 形式で確実に解釈できる
                        sb.Append(CultureInfo.InvariantCulture, $"\\u{(short)ch}?");
                    }

                    break;
            }
        }
    }
}

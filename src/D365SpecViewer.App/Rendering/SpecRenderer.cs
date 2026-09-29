using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.Core;

namespace D365SpecViewer.App.Rendering;

/// <summary>ホイール操作を親パネルへ転送する読み取り専用 RichTextBox。</summary>
internal sealed class ContentRichTextBox : RichTextBox
{
    private const int WmMouseWheel = 0x020A;

    /// <inheritdoc />
    protected override void WndProc(ref Message m)
    {
        // 自身はスクロールせず、外側のスクロールパネルに委ねる
        if (m.Msg == WmMouseWheel && Parent is not null)
        {
            _ = NativeMethods.SendMessage(GetScrollHost().Handle, WmMouseWheel, m.WParam, m.LParam);
            return;
        }

        base.WndProc(ref m);
    }

    private Control GetScrollHost()
    {
        var c = Parent;
        while (c is not null)
        {
            if (c is Panel { AutoScroll: true })
            {
                return c;
            }

            c = c.Parent;
        }

        return Parent ?? this;
    }
}

/// <summary>本文ブロックを WinForms のコントロールに描画する。</summary>
internal static class SpecRenderer
{
    private const string BodyFont = "Yu Gothic UI";
    private const string MonoFont = "Consolas";
    private const float BodyPoints = 9.75f;

    /// <summary>ブロック列をスクロール可能なパネルへ描画する。</summary>
    /// <returns>節見出しの文字列と、その見出しから始まるコントロールの対応。</returns>
    public static Dictionary<string, Control> Render(Panel host, IReadOnlyList<SpecBlock> blocks, int contentWidth)
    {
        host.SuspendLayout();
        foreach (Control c in host.Controls)
        {
            c.Dispose();
        }

        host.Controls.Clear();

        // Dock=Top の子は host の内側幅いっぱいに広がるため、実測値を優先する。
        // （呼び出し側の見積もりより狭いと、表の右側に地の色が帯状に残る）
        var usable = host.ClientSize.Width - host.Padding.Horizontal - 2;
        if (usable > 240)
        {
            contentWidth = usable;
        }

        var stack = new List<Control>();
        var anchors = new Dictionary<string, Control>(StringComparer.Ordinal);
        RtfBuilder? builder = null;
        string? pendingAnchor = null;

        void FlushText()
        {
            if (builder is null || builder.IsEmpty)
            {
                builder = null;
                return;
            }

            var box = CreateTextBox(builder.Build(), contentWidth, host.BackColor);
            if (pendingAnchor is not null)
            {
                anchors[pendingAnchor] = box;
                pendingAnchor = null;
            }

            stack.Add(box);
            builder = null;
        }

        RtfBuilder Current() => builder ??= new RtfBuilder(BodyFont, MonoFont, BodyPoints);

        foreach (var block in blocks)
        {
            switch (block)
            {
                case HeadingBlock h:
                    // 節見出しは必ず新しいコントロールから始めて、ジャンプ先にできるようにする
                    if (h.Level == 3)
                    {
                        FlushText();
                        pendingAnchor = SpecHtmlParser.ToPlainText(h.Runs);
                    }

                    Current().AddHeading(h.Runs, SpecColors.Heading, h.Level == 3 ? 11.5f : 10.5f);
                    break;

                case ParagraphBlock p:
                    Current().AddParagraph(p.Runs);
                    break;

                case ListBlock l:
                    foreach (var item in l.Items)
                    {
                        Current().AddListItem(item.Runs, item.Level, item.Level == 0 ? "・" : "－");
                    }

                    break;

                case TableBlock t:
                    FlushText();
                    stack.Add(CreateTable(t, contentWidth));
                    break;

                case CalloutBlock c:
                    FlushText();
                    stack.Add(CreateCallout(c, contentWidth));
                    break;
            }
        }

        FlushText();

        // Dock=Top は後に追加したものが上に来るため、逆順で追加する
        for (var i = stack.Count - 1; i >= 0; i--)
        {
            stack[i].Dock = DockStyle.Top;
            host.Controls.Add(stack[i]);
        }

        host.ResumeLayout(true);
        return anchors;
    }

    private static Control CreateTextBox(string rtf, int width, Color back)
    {
        var rtb = new ContentRichTextBox
        {
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            TabStop = false,
            BackColor = back,
            ScrollBars = RichTextBoxScrollBars.None,
            Width = width,
            Height = 40,
            Margin = new Padding(0),
            DetectUrls = false,
        };

        rtb.ContentsResized += (_, e) => rtb.Height = e.NewRectangle.Height + 6;
        rtb.Rtf = rtf;
        rtb.Enter += (_, _) => rtb.Parent?.Focus();
        return rtb;
    }

    private static Control CreateCallout(CalloutBlock callout, int width)
    {
        var (bar, back, label) = callout.Kind switch
        {
            CalloutKind.Danger => (SpecColors.DangerBar, SpecColors.DangerBack, "重要"),
            CalloutKind.Warn => (SpecColors.WarnBar, SpecColors.WarnBack, "注意"),
            _ => (SpecColors.NoteBar, SpecColors.NoteBack, "補足"),
        };

        var outer = new Panel
        {
            Width = width,
            BackColor = back,
            Padding = new Padding(10, 8, 8, 8),
            Margin = new Padding(0, 4, 0, 10),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };

        var accent = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = bar };

        var inner = new RtfBuilder(BodyFont, MonoFont, BodyPoints);
        inner.AddHeading([new SpecRun($"【{label}】")], bar, 9.75f);
        foreach (var b in callout.Blocks)
        {
            switch (b)
            {
                case ParagraphBlock p:
                    inner.AddParagraph(p.Runs, spaceAfterTwips: 60);
                    break;
                case ListBlock l:
                    foreach (var item in l.Items)
                    {
                        inner.AddListItem(item.Runs, item.Level, "・");
                    }

                    break;
                case HeadingBlock h:
                    inner.AddHeading(h.Runs, bar, 10f);
                    break;
            }
        }

        var text = CreateTextBox(inner.Build(), width - 30, back);
        text.Dock = DockStyle.Top;

        outer.Controls.Add(text);
        outer.Controls.Add(accent);
        outer.Height = text.Height + 18;
        text.SizeChanged += (_, _) => outer.Height = text.Height + 18;
        return outer;
    }

    private static Control CreateTable(TableBlock table, int width)
    {
        var columnCount = table.Rows.Max(r => r.Sum(c => c.ColSpan));
        var widths = ComputeColumnWidths(table, columnCount, width);

        var tlp = new TableLayoutPanel
        {
            ColumnCount = columnCount,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            GrowStyle = TableLayoutPanelGrowStyle.AddRows,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.Single,
            Margin = new Padding(0, 2, 0, 12),
            Width = width,
            BackColor = SpecColors.Line,
        };

        tlp.ColumnStyles.Clear();
        foreach (var w in widths)
        {
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w));
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var row = table.Rows[r];
            var col = 0;
            var isHeaderRow = row.All(c => c.IsHeader);

            foreach (var cell in row)
            {
                var span = Math.Max(1, Math.Min(cell.ColSpan, columnCount - col));
                var cellWidth = 0;
                for (var k = 0; k < span; k++)
                {
                    cellWidth += widths[Math.Min(col + k, widths.Length - 1)];
                }

                var label = CreateCellLabel(cell, cellWidth, isHeaderRow, r);
                tlp.Controls.Add(label, col, r);
                if (span > 1)
                {
                    tlp.SetColumnSpan(label, span);
                }

                col += span;
            }
        }

        return tlp;
    }

    private static Control CreateCellLabel(TableCellModel cell, int cellWidth, bool isHeaderRow, int rowIndex)
    {
        var padding = 12;
        var back = isHeaderRow || cell.IsHeader
            ? SpecColors.TableHeader
            : (rowIndex % 2 == 1 ? SpecColors.TableZebra : Color.White);

        var text = SpecHtmlParser.ToPlainText(cell.Runs);
        var hasEmphasis = cell.Runs.Any(r => r.Bold || r.Red);

        var label = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            MaximumSize = new Size(Math.Max(40, cellWidth - padding), 0),
            Text = text,
            BackColor = back,
            Margin = new Padding(0),
            Padding = new Padding(5, 4, 5, 4),
            Font = new Font(
                BodyFont,
                9f,
                isHeaderRow || cell.IsHeader || hasEmphasis ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = cell.Runs.Any(r => r.Red) ? SpecColors.Danger : Color.Black,
            TextAlign = ContentAlignment.TopLeft,
        };

        return label;
    }

    private static int[] ComputeColumnWidths(TableBlock table, int columnCount, int totalWidth)
    {
        var percents = new double?[columnCount];
        foreach (var row in table.Rows)
        {
            var i = 0;
            foreach (var cell in row)
            {
                if (cell.ColSpan == 1 && cell.WidthPercent is { } w && percents[Math.Min(i, columnCount - 1)] is null)
                {
                    percents[Math.Min(i, columnCount - 1)] = w;
                }

                i += cell.ColSpan;
            }
        }

        var known = percents.Where(p => p is not null).Sum(p => p!.Value);
        var unknownCount = percents.Count(p => p is null);
        var remaining = Math.Max(100 - known, unknownCount * 4);
        var each = unknownCount > 0 ? remaining / unknownCount : 0;

        var final = percents.Select(p => p ?? each).ToArray();
        var sum = final.Sum();
        var widths = final.Select(p => Math.Max(46, (int)Math.Round(p / sum * totalWidth))).ToArray();

        var diff = totalWidth - widths.Sum();
        widths[^1] = Math.Max(46, widths[^1] + diff);
        return widths;
    }
}

/// <summary>Win32 呼び出し。</summary>
internal static class NativeMethods
{
    /// <summary>ウィンドウメッセージを送る。</summary>
    // LibraryImport は AllowUnsafeBlocks を要求するため DllImport を使う
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    internal static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}

using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>要確認事項タブ。未確認項目と注意喚起ボックスを一覧にする。</summary>
internal sealed partial class MainForm
{
    private CheckBox _reviewDanger = null!;
    private CheckBox _reviewWarn = null!;
    private CheckBox _reviewNote = null!;
    private CheckBox _reviewUnconfirmed = null!;
    private TextBox _reviewSearch = null!;
    private Label _reviewCount = null!;
    private DataGridView _reviewGrid = null!;
    private Panel _reviewDetail = null!;
    private Button _reviewJump = null!;

    private TabPage BuildReviewTab()
    {
        var page = new TabPage("要確認事項") { BackColor = Color.White, Padding = new Padding(8) };

        _reviewDanger = CreateReviewFilter("重要", true, SpecColors.DangerBar);
        _reviewWarn = CreateReviewFilter("注意", true, SpecColors.WarnBar);
        _reviewNote = CreateReviewFilter("補足", false, SpecColors.NoteBar);
        _reviewUnconfirmed = CreateReviewFilter("未確認", true, SpecColors.Danger);

        _reviewSearch = new TextBox { Width = 260, Font = new Font(UiHelper.UiFont, 9f), PlaceholderText = "キーワード" };
        _reviewSearch.TextChanged += (_, _) => ApplyReviewFilter();

        _reviewCount = UiHelper.CreateLabel("", 9f, true, SpecColors.Heading);

        var csv = UiHelper.CreateButton("CSV 出力", 100);
        csv.Click += (_, _) => UiHelper.ExportCsv(_reviewGrid, "d365_review.csv", this);

        _reviewJump = UiHelper.CreateButton("該当箇所へ移動", 130);
        _reviewJump.Click += (_, _) => JumpFromReview();

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4, 4, 0, 0),
        };
        toolbar.Controls.AddRange(
        [
            UiHelper.CreateLabel("表示", 9f),
            _reviewDanger, _reviewWarn, _reviewNote, _reviewUnconfirmed,
            UiHelper.CreateLabel("　検索", 9f), _reviewSearch,
            _reviewJump, csv, _reviewCount,
        ]);

        _reviewGrid = UiHelper.CreateGrid();
        _reviewGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "種別", Name = "kind", Width = 60 },
            new DataGridViewTextBoxColumn { HeaderText = "文書", Name = "doc", Width = 78 },
            new DataGridViewTextBoxColumn { HeaderText = "場所", Name = "place", Width = 260 },
            new DataGridViewTextBoxColumn { HeaderText = "内容", Name = "body", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
        ]);
        _reviewGrid.SelectionChanged += (_, _) => ShowReviewDetail();
        _reviewGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                JumpFromReview();
            }
        };

        _reviewDetail = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(8, 4, 8, 8) };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_reviewGrid);
        split.Panel2.Controls.Add(_reviewDetail);

        var header = CreateHeader(
            "要確認事項",
            "公式に記載がない「未確認」項目と、本文中の注意喚起（重要・注意・補足）を一覧にします。設計前に目を通す箇所です。",
            SpecColors.DangerBar);

        page.Controls.AddRange([split, toolbar, header]);
        UiHelper.ApplySplitRatio(split, 0.52);
        return page;
    }

    private CheckBox CreateReviewFilter(string text, bool chequed, Color color)
    {
        var box = new CheckBox
        {
            Text = text,
            Checked = chequed,
            AutoSize = true,
            ForeColor = color,
            Font = new Font(UiHelper.UiFont, 9f, FontStyle.Bold),
            Margin = new Padding(6, 7, 3, 3),
        };
        box.CheckedChanged += (_, _) => ApplyReviewFilter();
        return box;
    }

    private void RefreshReview() => ApplyReviewFilter();

    private void ApplyReviewFilter()
    {
        if (_workspace is null)
        {
            return;
        }

        var terms = SearchService.SplitTerms(_reviewSearch.Text);
        var total = 0;

        _reviewGrid.SuspendLayout();
        _reviewGrid.Rows.Clear();

        if (_reviewUnconfirmed.Checked)
        {
            foreach (var p in Workspace.Parameters.Where(p => p.IsUnconfirmed))
            {
                total++;
                var body = $"{p.Item}：{p.Value}　{p.Note}";
                if (!SearchService.MatchesAll(body, terms))
                {
                    continue;
                }

                var index = _reviewGrid.Rows.Add(
                    "未確認",
                    ShortDocumentName(p.DocumentKey),
                    $"{p.GroupId}. {p.GroupName}　{p.No}",
                    UiHelper.Flatten(body));
                _reviewGrid.Rows[index].Tag = p;
                _reviewGrid.Rows[index].Cells["kind"].Style.ForeColor = SpecColors.Danger;
                _reviewGrid.Rows[index].Cells["kind"].Style.Font = new Font(UiHelper.UiFont, 9f, FontStyle.Bold);
            }
        }

        var kinds = new List<CalloutKind>();
        if (_reviewDanger.Checked)
        {
            kinds.Add(CalloutKind.Danger);
        }

        if (_reviewWarn.Checked)
        {
            kinds.Add(CalloutKind.Warn);
        }

        if (_reviewNote.Checked)
        {
            kinds.Add(CalloutKind.Note);
        }

        if (kinds.Count > 0)
        {
            foreach (var (doc, section, callout) in SearchService.CollectCallouts(Workspace, [.. kinds]))
            {
                total++;
                var body = SpecHtmlParser.ToPlainText(callout.Blocks);
                if (!SearchService.MatchesAll(body, terms))
                {
                    continue;
                }

                var (label, color) = callout.Kind switch
                {
                    CalloutKind.Danger => ("重要", SpecColors.DangerBar),
                    CalloutKind.Warn => ("注意", SpecColors.WarnBar),
                    _ => ("補足", SpecColors.NoteBar),
                };

                var index = _reviewGrid.Rows.Add(
                    label,
                    ShortDocumentName(doc.Key),
                    section.Title,
                    UiHelper.Flatten(body));
                _reviewGrid.Rows[index].Tag = new CalloutEntry(doc, section, callout);
                _reviewGrid.Rows[index].Cells["kind"].Style.ForeColor = color;
                _reviewGrid.Rows[index].Cells["kind"].Style.Font = new Font(UiHelper.UiFont, 9f, FontStyle.Bold);
            }
        }

        _reviewGrid.ResumeLayout();
        _reviewCount.Text = $"　{_reviewGrid.Rows.Count} / {total} 件";
        ShowReviewDetail();
    }

    private void ShowReviewDetail()
    {
        var width = Math.Max(360, _reviewDetail.ClientSize.Width - 28);

        switch (_reviewGrid.CurrentRow?.Tag)
        {
            case ParameterItem p:
                SpecRenderer.Render(_reviewDetail,
                [
                    new HeadingBlock(3, [new SpecRun($"{p.No}　{p.Item}")]),
                    new ParagraphBlock([new SpecRun("値・仕様：", true), new SpecRun(p.Value)]),
                    new ParagraphBlock([new SpecRun("備考：", true), new SpecRun(p.Note)]),
                    new ParagraphBlock([new SpecRun("所在：", true), new SpecRun($"{p.DocumentTitle}　区分 {p.GroupId}. {p.GroupName}")]),
                ], width);
                break;

            case CalloutEntry entry:
                SpecRenderer.Render(_reviewDetail,
                [
                    new HeadingBlock(3, [new SpecRun(entry.Section.Title)]),
                    entry.Callout,
                ], width);
                break;

            default:
                _reviewDetail.Controls.Clear();
                break;
        }
    }

    private void JumpFromReview()
    {
        switch (_reviewGrid.CurrentRow?.Tag)
        {
            case ParameterItem p:
                JumpToParameter(p);
                break;
            case CalloutEntry entry:
                JumpToSpecSection(entry.Document.Key, entry.Section.Id);
                break;
        }
    }

    /// <summary>注意喚起ボックスとその所在。</summary>
    private sealed record CalloutEntry(SpecDocument Document, SpecSection Section, CalloutBlock Callout);
}

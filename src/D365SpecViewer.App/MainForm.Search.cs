using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>横断検索タブ。6 冊すべてを 1 つのキーワードで探す。</summary>
internal sealed partial class MainForm
{
    private TextBox _searchQuery = null!;
    private CheckBox _searchSpecText = null!;
    private CheckBox _searchParameters = null!;
    private CheckBox _searchSources = null!;
    private Label _searchCount = null!;
    private DataGridView _searchGrid = null!;
    private Panel _searchDetail = null!;

    private TabPage BuildSearchTab()
    {
        var page = new TabPage("横断検索") { BackColor = Color.White, Padding = new Padding(8) };

        _searchQuery = new TextBox
        {
            Width = 380,
            Font = new Font(UiHelper.UiFont, 10f),
            PlaceholderText = "キーワード（空白区切りで AND 検索）",
            Margin = new Padding(3, 3, 3, 3),
        };
        _searchQuery.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunSearch();
            }
        };

        var run = UiHelper.CreateButton("検索", 78);
        run.Click += (_, _) => RunSearch();

        _searchSpecText = CreateSearchScope("技術仕様書");
        _searchParameters = CreateSearchScope("パラメータ");
        _searchSources = CreateSearchScope("出典");

        _searchCount = UiHelper.CreateLabel("", 9f, true, SpecColors.Heading);

        var jump = UiHelper.CreateButton("該当箇所へ移動", 130);
        jump.Click += (_, _) => JumpFromSearch();

        var csv = UiHelper.CreateButton("CSV 出力", 100);
        csv.Click += (_, _) => UiHelper.ExportCsv(_searchGrid, "d365_search.csv", this);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4, 5, 0, 0),
        };
        toolbar.Controls.AddRange(
        [
            _searchQuery, run,
            UiHelper.CreateLabel("　対象", 9f),
            _searchSpecText, _searchParameters, _searchSources,
            jump, csv, _searchCount,
        ]);

        _searchGrid = UiHelper.CreateGrid();
        _searchGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "種別", Name = "kind", Width = 86 },
            new DataGridViewTextBoxColumn { HeaderText = "文書", Name = "doc", Width = 78 },
            new DataGridViewTextBoxColumn { HeaderText = "場所", Name = "place", Width = 230 },
            new DataGridViewTextBoxColumn { HeaderText = "見出し・項目", Name = "title", Width = 280 },
            new DataGridViewTextBoxColumn { HeaderText = "抜粋", Name = "snippet", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
        ]);
        _searchGrid.SelectionChanged += (_, _) => ShowSearchDetail();
        _searchGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                JumpFromSearch();
            }
        };

        _searchDetail = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(8, 4, 8, 8) };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_searchGrid);
        split.Panel2.Controls.Add(_searchDetail);

        var header = CreateHeader(
            "横断検索",
            "技術仕様書の本文・表・注意喚起、パラメータ 728 項目、出典一覧をまとめて検索します。行をダブルクリックすると該当タブへ移動します。",
            SpecColors.Heading);

        page.Controls.AddRange([split, toolbar, header]);
        UiHelper.ApplySplitRatio(split, 0.55);

        // タブに切り替えたらすぐ入力できるようにする
        page.Enter += (_, _) => BeginInvoke(() => _searchQuery.Focus());
        return page;
    }

    private CheckBox CreateSearchScope(string text)
    {
        var box = new CheckBox
        {
            Text = text,
            Checked = true,
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 9f),
            Margin = new Padding(6, 8, 3, 3),
        };
        box.CheckedChanged += (_, _) => RunSearch();
        return box;
    }

    private void RefreshSearch()
    {
        _searchGrid.Rows.Clear();
        _searchDetail.Controls.Clear();
        _searchCount.Text = "";
        if (_searchQuery.Text.Trim().Length > 0)
        {
            RunSearch();
        }
    }

    private void RunSearch()
    {
        if (_workspace is null)
        {
            return;
        }

        var query = _searchQuery.Text.Trim();
        _searchGrid.SuspendLayout();
        _searchGrid.Rows.Clear();

        if (query.Length == 0)
        {
            _searchGrid.ResumeLayout();
            _searchCount.Text = "　キーワードを入力してください";
            _searchDetail.Controls.Clear();
            return;
        }

        var hits = SearchService.Search(
            Workspace,
            query,
            _searchSpecText.Checked,
            _searchParameters.Checked,
            _searchSources.Checked);

        foreach (var hit in hits.OrderBy(h => h.Kind).ThenBy(h => h.DocumentKey))
        {
            var index = _searchGrid.Rows.Add(
                hit.KindLabel,
                ShortDocumentName(hit.DocumentKey),
                UiHelper.Flatten(hit.Location),
                UiHelper.Flatten(hit.Title),
                UiHelper.Flatten(hit.Snippet));

            var row = _searchGrid.Rows[index];
            row.Tag = hit;
            row.Cells["kind"].Style.ForeColor = hit.Kind switch
            {
                HitKind.SpecText => SpecColors.Main,
                HitKind.Parameter => SpecColors.PowerPlatform,
                _ => SpecColors.NoteBar,
            };
        }

        _searchGrid.ResumeLayout();
        _searchCount.Text = $"　{hits.Count} 件";
        ShowSearchDetail();
    }

    private void ShowSearchDetail()
    {
        if (_searchGrid.CurrentRow?.Tag is not SearchHit hit)
        {
            _searchDetail.Controls.Clear();
            return;
        }

        var blocks = new List<SpecBlock>
        {
            new HeadingBlock(3, [new SpecRun(hit.Title)]),
            new ParagraphBlock(
            [
                new SpecRun("所在：", true),
                new SpecRun($"{hit.DocumentTitle}　{hit.Location}"),
            ]),
        };

        switch (hit.Kind)
        {
            case HitKind.Parameter when hit.Parameter is { } p:
                blocks.Add(new ParagraphBlock([new SpecRun("値・仕様：", true), new SpecRun(p.Value)]));
                if (p.Note.Length > 0 && p.Note != "-" && p.Note != "—")
                {
                    blocks.Add(new ParagraphBlock([new SpecRun("備考：", true), new SpecRun(p.Note)]));
                }

                blocks.Add(new ParagraphBlock([new SpecRun("出典：", true), new SpecRun(p.SourceRefs)]));
                break;

            case HitKind.Source when hit.Source is { } s:
                blocks.Add(new ParagraphBlock([new SpecRun("URL：", true), new SpecRun(s.Url)]));
                blocks.Add(new ParagraphBlock([new SpecRun("主に確認した内容：", true), new SpecRun(s.Checked)]));
                blocks.Add(new ParagraphBlock([new SpecRun("参照区分：", true), new SpecRun(s.Reference)]));
                break;

            default:
                blocks.Add(new ParagraphBlock([new SpecRun("抜粋：", true), new SpecRun(hit.Snippet)]));
                break;
        }

        SpecRenderer.Render(_searchDetail, blocks, Math.Max(360, _searchDetail.ClientSize.Width - 28));
    }

    private void JumpFromSearch()
    {
        if (_searchGrid.CurrentRow?.Tag is not SearchHit hit)
        {
            return;
        }

        switch (hit.Kind)
        {
            case HitKind.SpecText:
                JumpToSpecSection(hit.DocumentKey, hit.SectionId);
                break;
            case HitKind.Parameter when hit.Parameter is { } p:
                JumpToParameter(p);
                break;
            case HitKind.Source when hit.Source is { } s:
                JumpToSource(s);
                break;
        }
    }
}

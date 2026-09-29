using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>パラメータタブ。</summary>
internal sealed partial class MainForm
{
    private ComboBox _paramDoc = null!;
    private ComboBox _paramGroup = null!;
    private TextBox _paramSearch = null!;
    private CheckBox _paramUnconfirmed = null!;
    private Label _paramCount = null!;
    private DataGridView _paramGrid = null!;
    private Panel _paramDetail = null!;
    private DataGridView _paramSourceGrid = null!;

    private List<ParameterItem> _paramFiltered = [];

    private TabPage BuildParametersTab()
    {
        var page = new TabPage("パラメータ") { BackColor = Color.White, Padding = new Padding(8) };

        _paramDoc = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Font = new Font(UiHelper.UiFont, 9f) };
        _paramDoc.SelectedIndexChanged += (_, _) =>
        {
            PopulateGroupSelector();
            ApplyParameterFilter();
        };

        _paramGroup = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250, Font = new Font(UiHelper.UiFont, 9f) };
        _paramGroup.SelectedIndexChanged += (_, _) => ApplyParameterFilter();

        _paramSearch = new TextBox { Width = 240, Font = new Font(UiHelper.UiFont, 9f), PlaceholderText = "キーワード（空白区切りで AND）" };
        _paramSearch.TextChanged += (_, _) => ApplyParameterFilter();

        _paramUnconfirmed = new CheckBox
        {
            Text = "未確認のみ",
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 9f),
            Margin = new Padding(8, 7, 3, 3),
        };
        _paramUnconfirmed.CheckedChanged += (_, _) => ApplyParameterFilter();

        var clear = UiHelper.CreateButton("条件をクリア", 110);
        clear.Click += (_, _) =>
        {
            _paramSearch.Text = "";
            _paramUnconfirmed.Checked = false;
            _paramDoc.SelectedIndex = 0;
        };

        var csv = UiHelper.CreateButton("CSV 出力", 100);
        csv.Click += (_, _) => UiHelper.ExportCsv(_paramGrid, "d365_parameters.csv", this);

        _paramCount = UiHelper.CreateLabel("", 9f, true, SpecColors.Heading);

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
            UiHelper.CreateLabel("文書", 9f), _paramDoc,
            UiHelper.CreateLabel("　区分", 9f), _paramGroup,
            UiHelper.CreateLabel("　検索", 9f), _paramSearch,
            _paramCount, _paramUnconfirmed, clear, csv,
        ]);

        _paramGrid = UiHelper.CreateGrid();
        _paramGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "文書", Name = "doc", Width = 78 },
            new DataGridViewTextBoxColumn { HeaderText = "区分", Name = "grp", Width = 44 },
            new DataGridViewTextBoxColumn { HeaderText = "No.", Name = "no", Width = 56 },
            new DataGridViewTextBoxColumn { HeaderText = "項目", Name = "item", Width = 230 },
            new DataGridViewTextBoxColumn { HeaderText = "値・仕様", Name = "val", Width = 330 },
            new DataGridViewTextBoxColumn { HeaderText = "備考", Name = "note", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
            new DataGridViewTextBoxColumn { HeaderText = "出典", Name = "src", Width = 70 },
        ]);
        _paramGrid.SelectionChanged += (_, _) => ShowParameterDetail();

        _paramDetail = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(8, 4, 8, 8) };

        _paramSourceGrid = UiHelper.CreateGrid();
        _paramSourceGrid.Dock = DockStyle.Bottom;
        _paramSourceGrid.Height = 116;
        _paramSourceGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "出典", Name = "no", Width = 52 },
            new DataGridViewTextBoxColumn { HeaderText = "ページ名", Name = "title", Width = 300 },
            new DataGridViewTextBoxColumn { HeaderText = "URL（ダブルクリックで開く）", Name = "url", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
        ]);
        _paramSourceGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _paramSourceGrid.Rows[e.RowIndex].Tag is SourceItem s)
            {
                UiHelper.OpenExternal(s.Url, this);
            }
        };

        var detailHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        detailHost.Controls.AddRange([_paramDetail, _paramSourceGrid]);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
        };
        split.Panel1.Controls.Add(_paramGrid);
        split.Panel2.Controls.Add(detailHost);

        var header = CreateHeader(
            "パラメータ",
            "728 項目を横断して絞り込みます。行を選ぶと下段に値・備考の全文と、その根拠となる出典を表示します。",
            SpecColors.PowerPlatform);

        page.Controls.AddRange([split, toolbar, header]);
        UiHelper.ApplySplitRatio(split, 0.55);
        return page;
    }

    private void RefreshParameters()
    {
        _paramDoc.Items.Clear();
        _paramDoc.Items.Add("すべて");
        foreach (var doc in Workspace.ParameterSheets)
        {
            _paramDoc.Items.Add(new DocumentChoice(doc));
        }

        _paramDoc.SelectedIndex = 0;
        PopulateGroupSelector();
        ApplyParameterFilter();
    }

    private void PopulateGroupSelector()
    {
        var docKey = (_paramDoc.SelectedItem as DocumentChoice)?.Document.Key;
        _paramGroup.Items.Clear();
        _paramGroup.Items.Add("すべて");

        var groups = Workspace.Parameters
            .Where(p => docKey is null || p.DocumentKey == docKey)
            .Select(p => (p.DocumentKey, p.GroupId, p.GroupName))
            .Distinct()
            .OrderBy(g => g.DocumentKey)
            .ThenBy(g => g.GroupId);

        foreach (var g in groups)
        {
            _paramGroup.Items.Add(new GroupChoice(g.DocumentKey, g.GroupId, g.GroupName));
        }

        _paramGroup.SelectedIndex = 0;
    }

    private void ApplyParameterFilter()
    {
        if (_workspace is null)
        {
            return;
        }

        var docKey = (_paramDoc.SelectedItem as DocumentChoice)?.Document.Key;
        var group = _paramGroup.SelectedItem as GroupChoice;
        var terms = SearchService.SplitTerms(_paramSearch.Text);

        _paramFiltered = Workspace.Parameters
            .Where(p => docKey is null || p.DocumentKey == docKey)
            .Where(p => group is null || (p.DocumentKey == group.DocumentKey && p.GroupId == group.GroupId))
            .Where(p => !_paramUnconfirmed.Checked || p.IsUnconfirmed)
            .Where(p => SearchService.MatchesAll(p.SearchText, terms))
            .ToList();

        _paramGrid.SuspendLayout();
        _paramGrid.Rows.Clear();
        foreach (var p in _paramFiltered)
        {
            var index = _paramGrid.Rows.Add(
                ShortDocumentName(p.DocumentKey),
                p.GroupId,
                p.No,
                UiHelper.Flatten(p.Item),
                UiHelper.Flatten(p.Value),
                UiHelper.Flatten(p.Note),
                p.SourceRefs);

            var row = _paramGrid.Rows[index];
            row.Tag = p;
            if (p.IsUnconfirmed)
            {
                row.DefaultCellStyle.ForeColor = SpecColors.Danger;
                row.DefaultCellStyle.Font = new Font(UiHelper.UiFont, 9f, FontStyle.Bold);
            }
        }

        _paramGrid.ResumeLayout();
        _paramCount.Text = $"　{_paramFiltered.Count} / {Workspace.Parameters.Count} 項目";
        ShowParameterDetail();
    }

    private void ShowParameterDetail()
    {
        var item = _paramGrid.CurrentRow?.Tag as ParameterItem;
        _paramSourceGrid.Rows.Clear();

        if (item is null)
        {
            _paramDetail.Controls.Clear();
            return;
        }

        var blocks = new List<SpecBlock>
        {
            new HeadingBlock(3, [new SpecRun($"{item.No}　{item.Item}")]),
            new ParagraphBlock([new SpecRun("値・仕様：", true), new SpecRun(item.Value)]),
        };

        if (item.Note.Length > 0 && item.Note != "-" && item.Note != "—")
        {
            blocks.Add(new ParagraphBlock([new SpecRun("備考：", true), new SpecRun(item.Note)]));
        }

        blocks.Add(new ParagraphBlock(
        [
            new SpecRun("所在：", true),
            new SpecRun($"{item.DocumentTitle}　区分 {item.GroupId}. {item.GroupName}"),
        ]));

        if (item.IsUnconfirmed)
        {
            blocks.Add(new CalloutBlock(CalloutKind.Warn,
            [
                new ParagraphBlock([new SpecRun("この項目は公式ドキュメントに記載がない「未確認」項目です。実機または最新の公式ドキュメントで確認してください。")]),
            ]));
        }

        SpecRenderer.Render(_paramDetail, blocks, Math.Max(360, _paramDetail.ClientSize.Width - 28));

        var sourceKey = SpecWorkspaceLoader.SourceKeyFor(item.DocumentKey);
        foreach (var no in item.SourceNumbers)
        {
            var source = Workspace.FindSource(sourceKey, no);
            var index = _paramSourceGrid.Rows.Add(
                no.ToString(),
                source?.Title ?? "（出典一覧に見つかりません）",
                source?.Url ?? "");
            _paramSourceGrid.Rows[index].Tag = source;
        }
    }

    private static string ShortDocumentName(string documentKey) => documentKey switch
    {
        "01" or "02" or "03" => "本編",
        _ => "PP観点編",
    };

    /// <summary>横断検索などからパラメータ行へジャンプする。</summary>
    private void JumpToParameter(ParameterItem item)
    {
        _tabs.SelectedTab = _pageParameters;
        _paramUnconfirmed.Checked = false;
        _paramSearch.Text = "";
        _paramDoc.SelectedIndex = 0;
        _paramGroup.SelectedIndex = 0;

        var index = _paramFiltered.FindIndex(p => p.DocumentKey == item.DocumentKey && p.No == item.No);
        if (index >= 0 && index < _paramGrid.Rows.Count)
        {
            _paramGrid.ClearSelection();
            _paramGrid.Rows[index].Selected = true;
            _paramGrid.CurrentCell = _paramGrid.Rows[index].Cells[0];
            _paramGrid.FirstDisplayedScrollingRowIndex = Math.Max(0, index - 4);
        }
    }

    /// <summary>コンボボックスに表示する区分。</summary>
    private sealed class GroupChoice(string documentKey, string groupId, string groupName)
    {
        /// <summary>所属文書キー。</summary>
        public string DocumentKey { get; } = documentKey;

        /// <summary>区分記号。</summary>
        public string GroupId { get; } = groupId;

        /// <summary>区分名。</summary>
        public string GroupName { get; } = groupName;

        /// <inheritdoc />
        public override string ToString() => $"{ShortDocumentName(DocumentKey)}　{GroupId}. {GroupName}";
    }
}

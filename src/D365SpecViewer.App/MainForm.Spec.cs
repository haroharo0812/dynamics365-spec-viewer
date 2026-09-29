using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>技術仕様書タブ。</summary>
internal sealed partial class MainForm
{
    private ComboBox _specDocSelector = null!;
    private TextBox _specFilter = null!;
    private Label _specFilterInfo = null!;
    private TreeView _specTree = null!;
    private Label _specTitle = null!;
    private Panel _specContent = null!;
    private System.Windows.Forms.Timer _specResizeTimer = null!;

    private SpecSection? _specCurrentSection;
    private Dictionary<string, Control> _specAnchors = [];
    private int _specRenderedWidth;

    private TabPage BuildSpecTab()
    {
        var page = new TabPage("技術仕様書") { BackColor = Color.White, Padding = new Padding(8) };

        _specDocSelector = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 330,
            Font = new Font(UiHelper.UiFont, 9f),
        };
        _specDocSelector.SelectedIndexChanged += (_, _) => PopulateSpecTree();

        _specFilter = new TextBox { Width = 240, Font = new Font(UiHelper.UiFont, 9f), PlaceholderText = "章を絞り込む" };
        _specFilter.TextChanged += (_, _) => PopulateSpecTree();

        _specFilterInfo = UiHelper.CreateLabel("", 8.5f, false, SpecColors.SubText);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4, 4, 0, 0),
        };
        toolbar.Controls.AddRange(
        [
            UiHelper.CreateLabel("文書", 9f),
            _specDocSelector,
            UiHelper.CreateLabel("　絞り込み", 9f),
            _specFilter,
            _specFilterInfo,
        ]);

        _specTree = new TreeView
        {
            Dock = DockStyle.Fill,
            Font = new Font(UiHelper.UiFont, 9f),
            HideSelection = false,
            ShowLines = true,
            ShowRootLines = true,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _specTree.AfterSelect += SpecTreeAfterSelect;

        _specTitle = new Label
        {
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font(UiHelper.UiFont, 11.5f, FontStyle.Bold),
            ForeColor = SpecColors.Main,
            Padding = new Padding(6, 5, 0, 0),
            Text = "",
        };

        _specContent = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Padding = new Padding(10, 4, 10, 10),
        };

        _specResizeTimer = new System.Windows.Forms.Timer { Interval = 220 };
        _specResizeTimer.Tick += (_, _) =>
        {
            _specResizeTimer.Stop();
            if (_specCurrentSection is not null && Math.Abs(SpecContentWidth() - _specRenderedWidth) > 12)
            {
                RenderCurrentSection();
            }
        };
        _specContent.SizeChanged += (_, _) =>
        {
            _specResizeTimer.Stop();
            _specResizeTimer.Start();
        };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_specTree);
        split.Panel2.Controls.AddRange([_specContent, _specTitle]);

        var header = CreateHeader(
            "技術仕様書",
            "左の章を選ぶと本文を表示します。表・箇条書き・注意喚起ボックスは成果物 HTML と同じ内容です。",
            SpecColors.Main);

        page.Controls.AddRange([split, toolbar, header]);
        UiHelper.ApplySplitRatio(split, 0.26);
        return page;
    }

    private int SpecContentWidth()
        => Math.Max(360, _specContent.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 24);

    private void RefreshSpec()
    {
        _specDocSelector.Items.Clear();
        foreach (var doc in Workspace.TechnicalSpecs)
        {
            _specDocSelector.Items.Add(new DocumentChoice(doc));
        }

        if (_specDocSelector.Items.Count > 0)
        {
            _specDocSelector.SelectedIndex = 0;
        }
        else
        {
            _specTree.Nodes.Clear();
            _specContent.Controls.Clear();
        }
    }

    private SpecDocument? CurrentSpecDocument
        => (_specDocSelector.SelectedItem as DocumentChoice)?.Document;

    private void PopulateSpecTree()
    {
        var doc = CurrentSpecDocument;
        _specTree.BeginUpdate();
        _specTree.Nodes.Clear();

        if (doc is null)
        {
            _specTree.EndUpdate();
            return;
        }

        var terms = SearchService.SplitTerms(_specFilter.Text);
        var shown = 0;

        foreach (var section in doc.Sections)
        {
            var sectionText = section.Title + " " + SpecHtmlParser.ToPlainText(section.Blocks);
            if (!SearchService.MatchesAll(sectionText, terms))
            {
                continue;
            }

            shown++;
            var node = new TreeNode(section.Title) { Tag = section };
            foreach (var heading in section.Blocks.OfType<HeadingBlock>().Where(h => h.Level == 3))
            {
                var text = SpecHtmlParser.ToPlainText(heading.Runs);
                node.Nodes.Add(new TreeNode(text) { Tag = new SectionAnchor(section, text) });
            }

            _specTree.Nodes.Add(node);
        }

        _specTree.EndUpdate();

        _specFilterInfo.Text = terms.Length == 0
            ? $"　{doc.Sections.Count} 章"
            : $"　{shown} / {doc.Sections.Count} 章が該当";

        _specTitle.ForeColor = SpecColors.ForDocument(doc.Key);

        if (_specTree.Nodes.Count > 0)
        {
            _specTree.SelectedNode = _specTree.Nodes[0];
        }
        else
        {
            _specCurrentSection = null;
            _specTitle.Text = "該当する章がありません";
            _specContent.Controls.Clear();
        }
    }

    private void SpecTreeAfterSelect(object? sender, TreeViewEventArgs e)
    {
        switch (e.Node?.Tag)
        {
            case SpecSection section:
                ShowSection(section);
                break;
            case SectionAnchor anchor:
                ShowSection(anchor.Section);
                ScrollToAnchor(anchor.Heading);
                break;
        }
    }

    private void ShowSection(SpecSection section)
    {
        if (ReferenceEquals(_specCurrentSection, section))
        {
            return;
        }

        _specCurrentSection = section;
        RenderCurrentSection();
    }

    private void RenderCurrentSection()
    {
        if (_specCurrentSection is null)
        {
            return;
        }

        _specTitle.Text = _specCurrentSection.Title;
        _specRenderedWidth = SpecContentWidth();
        _specContent.AutoScrollPosition = new Point(0, 0);
        _specAnchors = SpecRenderer.Render(_specContent, _specCurrentSection.Blocks, _specRenderedWidth);
    }

    private void ScrollToAnchor(string heading)
    {
        if (_specAnchors.TryGetValue(heading, out var control))
        {
            _specContent.ScrollControlIntoView(control);
        }
    }

    /// <summary>横断検索などから章へジャンプする。</summary>
    private void JumpToSpecSection(string documentKey, string sectionId)
    {
        var index = Workspace.TechnicalSpecs.ToList().FindIndex(d => d.Key == documentKey);
        if (index < 0)
        {
            return;
        }

        _tabs.SelectedTab = _pageSpec;
        _specFilter.Text = "";
        if (_specDocSelector.SelectedIndex != index)
        {
            _specDocSelector.SelectedIndex = index;
        }
        else
        {
            PopulateSpecTree();
        }

        foreach (TreeNode node in _specTree.Nodes)
        {
            if (node.Tag is SpecSection s && s.Id == sectionId)
            {
                _specTree.SelectedNode = node;
                node.EnsureVisible();
                return;
            }
        }
    }

    /// <summary>コンボボックスに表示する文書。</summary>
    private sealed class DocumentChoice(SpecDocument document)
    {
        /// <summary>対象の文書。</summary>
        public SpecDocument Document { get; } = document;

        /// <inheritdoc />
        public override string ToString() => Document.Title;
    }

    /// <summary>章の中の節を指す。</summary>
    private sealed record SectionAnchor(SpecSection Section, string Heading);
}

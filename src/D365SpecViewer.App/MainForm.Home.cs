using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>ホームタブ。</summary>
internal sealed partial class MainForm
{
    private FlowLayoutPanel _homeStats = null!;
    private DataGridView _homeFiles = null!;
    private Panel _homeLead = null!;
    private Label _homeSubtitle = null!;

    private TabPage BuildHomeTab()
    {
        var page = new TabPage("ホーム") { BackColor = Color.White, Padding = new Padding(8) };

        _homeStats = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 92,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = false,
            Padding = new Padding(8, 8, 8, 0),
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
        };

        var filesHeader = UiHelper.CreateLabel("成果物一覧（行をダブルクリックすると既定のアプリで開きます）", 9f, true, SpecColors.Heading);
        filesHeader.Dock = DockStyle.Top;
        filesHeader.Height = 24;
        filesHeader.Padding = new Padding(4, 4, 0, 0);
        filesHeader.AutoSize = false;

        _homeFiles = UiHelper.CreateGrid();
        _homeFiles.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "ファイル", Name = "file", Width = 300 },
            new DataGridViewTextBoxColumn { HeaderText = "形式", Name = "type", Width = 62 },
            new DataGridViewTextBoxColumn { HeaderText = "内容・規模", Name = "size", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
        ]);
        _homeFiles.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _homeFiles.Rows[e.RowIndex].Tag is string path)
            {
                UiHelper.OpenExternal(path, this);
            }
        };

        split.Panel1.Controls.AddRange([_homeFiles, filesHeader]);

        var leadHeader = UiHelper.CreateLabel("本書の方針（各技術仕様書の冒頭）", 9f, true, SpecColors.Heading);
        leadHeader.Dock = DockStyle.Top;
        leadHeader.Height = 24;
        leadHeader.AutoSize = false;
        leadHeader.Padding = new Padding(4, 4, 0, 0);

        _homeLead = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(6) };
        split.Panel2.Controls.AddRange([_homeLead, leadHeader]);

        var header = CreateHeader(
            "Dynamics 365 調査結果ビューアー",
            "成果物 HTML を直接読み込んで表示しています。数値は Microsoft の一次情報に基づく記載のみです。",
            SpecColors.Main,
            out _homeSubtitle);

        page.Controls.AddRange([split, _homeStats, header]);
        UiHelper.ApplySplitRatio(split, 0.52);
        return page;
    }

    private void RefreshHome()
    {
        var ws = Workspace;
        _homeSubtitle.Text = BuildHomeSubtitle(ws);

        _homeStats.Controls.Clear();
        var callouts = SearchService.CollectCallouts(ws);
        _homeStats.Controls.AddRange(
        [
            CreateStatCard(ws.TechnicalSpecs.Sum(d => d.Sections.Count).ToString(), "技術仕様書の章", SpecColors.Main),
            CreateStatCard(ws.Parameters.Count.ToString(), "パラメータ項目", SpecColors.PowerPlatform),
            CreateStatCard(ws.Sources.Count.ToString(), "出典", SpecColors.NoteBar),
            CreateStatCard(callouts.Count(c => c.Callout.Kind == CalloutKind.Danger).ToString(), "重要（不可逆・停止など）", SpecColors.DangerBar),
            CreateStatCard(callouts.Count(c => c.Callout.Kind == CalloutKind.Warn).ToString(), "注意", SpecColors.WarnBar),
            CreateStatCard(ws.Parameters.Count(p => p.IsUnconfirmed).ToString(), "未確認の項目", SpecColors.Danger),
        ]);

        _homeFiles.Rows.Clear();
        foreach (var (path, type, description) in EnumerateDeliverables(ws))
        {
            var index = _homeFiles.Rows.Add(Path.GetFileName(path), type, description);
            _homeFiles.Rows[index].Tag = path;
        }

        var leadBlocks = new List<SpecBlock>();
        foreach (var doc in ws.TechnicalSpecs)
        {
            leadBlocks.Add(new HeadingBlock(3, [new SpecRun(doc.Title)]));
            leadBlocks.AddRange(doc.Lead);
        }

        SpecRenderer.Render(_homeLead, leadBlocks, Math.Max(320, _homeLead.ClientSize.Width - 28));
    }

    /// <summary>調査基準日と最新情報の取得状況を 1 行にまとめる。</summary>
    private string BuildHomeSubtitle(SpecWorkspace ws)
    {
        var baseline = ws.BaselineDate is { } b
            ? $"調査基準日 {b:yyyy年M月d日}"
            : "調査基準日 不明";

        string fetched;
        if (_updateFindings.Count == 0)
        {
            fetched = "最新情報の取得 未実行";
        }
        else
        {
            var at = _updateFindings[0].Current.FetchedAt.ToLocalTime();
            var review = _updateFindings.Count(f => f.NeedsReview);
            fetched = $"最新情報の取得 {at:yyyy年M月d日 HH:mm}（要確認 {review} 件）";
        }

        return $"{baseline} ／ {fetched} ／ 成果物 HTML を直接読み込んで表示しています。";
    }

    private IEnumerable<(string Path, string Type, string Description)> EnumerateDeliverables(SpecWorkspace ws)
    {
        var items = new List<(string Path, string Type, string Description, int Order)>();

        foreach (var doc in ws.TechnicalSpecs.Concat(ws.ParameterSheets).Concat(ws.SourceLists))
        {
            var description = doc.Kind switch
            {
                DocumentKind.TechnicalSpec => $"技術仕様書　全 {doc.Sections.Count} 章",
                DocumentKind.ParameterSheet =>
                    $"パラメータシート　{doc.Sections.Count} 区分・{ws.Parameters.Count(p => p.DocumentKey == doc.Key)} 項目",
                _ => $"出典一覧表　{ws.Sources.Count(s => s.DocumentKey == doc.Key)} 件",
            };

            items.Add((doc.FilePath, "HTML", description, int.TryParse(doc.Key, out var k) ? k : 99));
        }

        foreach (var file in Directory.EnumerateFiles(ws.RootPath))
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            var name = Path.GetFileName(file);
            if (ext is ".docx")
            {
                items.Add((file, "Word", "技術仕様書（表紙・改訂履歴・目次・付録A 出典一覧表）", OrderOf(name)));
            }
            else if (ext is ".xlsx")
            {
                items.Add((file, "Excel", "パラメータシート（表紙・目次・全項目一覧・区分別・出典一覧）", OrderOf(name)));
            }
            else if (name.Equals("index.html", StringComparison.OrdinalIgnoreCase))
            {
                items.Add((file, "HTML", "成果物一覧（目次ページ）", 0));
            }
        }

        return items.OrderBy(i => i.Order).ThenBy(i => i.Path)
            .Select(i => (i.Path, i.Type, i.Description));

        static int OrderOf(string name)
            => name.Length >= 2 && int.TryParse(name[..2], out var n) ? n : 98;
    }

    private static Panel CreateStatCard(string value, string caption, Color accent)
    {
        var card = new Panel
        {
            Width = 186,
            Height = 74,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 10, 0),
            Padding = new Padding(10, 6, 6, 6),
            BorderStyle = BorderStyle.FixedSingle,
        };

        var valueLabel = new Label
        {
            Text = value,
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 20f, FontStyle.Bold),
            ForeColor = accent,
            Location = new Point(10, 2),
        };

        var captionLabel = new Label
        {
            Text = caption,
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 8.5f),
            ForeColor = SpecColors.SubText,
            Location = new Point(12, 46),
        };

        var bar = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accent };

        card.Controls.AddRange([valueLabel, captionLabel, bar]);
        return card;
    }
}

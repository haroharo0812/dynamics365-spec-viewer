using System.Drawing;
using System.Net;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>出典タブ。</summary>
internal sealed partial class MainForm
{
    private static readonly HttpClient HttpClient = CreateHttpClient();

    private ComboBox _sourceDoc = null!;
    private TextBox _sourceSearch = null!;
    private Label _sourceCount = null!;
    private Button _sourceCheckButton = null!;
    private DataGridView _sourceGrid = null!;
    private Panel _sourceDetail = null!;
    private CancellationTokenSource? _sourceCheckCts;

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = true, AutomaticDecompression = DecompressionMethods.All };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) D365SpecViewer/1.0");
        return client;
    }

    private TabPage BuildSourcesTab()
    {
        var page = new TabPage("出典") { BackColor = Color.White, Padding = new Padding(8) };

        _sourceDoc = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Font = new Font(UiHelper.UiFont, 9f) };
        _sourceDoc.SelectedIndexChanged += (_, _) => ApplySourceFilter();

        _sourceSearch = new TextBox { Width = 300, Font = new Font(UiHelper.UiFont, 9f), PlaceholderText = "キーワード（空白区切りで AND）" };
        _sourceSearch.TextChanged += (_, _) => ApplySourceFilter();

        _sourceCount = UiHelper.CreateLabel("", 9f, true, SpecColors.Heading);

        var open = UiHelper.CreateButton("URL を開く", 110);
        open.Click += (_, _) =>
        {
            if (_sourceGrid.CurrentRow?.Tag is SourceItem s)
            {
                UiHelper.OpenExternal(s.Url, this);
            }
        };

        _sourceCheckButton = UiHelper.CreateButton("URL 疎通確認", 120);
        _sourceCheckButton.Click += async (_, _) => await CheckSourceUrlsAsync();

        var csv = UiHelper.CreateButton("CSV 出力", 100);
        csv.Click += (_, _) => UiHelper.ExportCsv(_sourceGrid, "d365_sources.csv", this);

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
            UiHelper.CreateLabel("文書", 9f), _sourceDoc,
            UiHelper.CreateLabel("　検索", 9f), _sourceSearch,
            open, _sourceCheckButton, csv, _sourceCount,
        ]);

        _sourceGrid = UiHelper.CreateGrid();
        _sourceGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "文書", Name = "doc", Width = 78 },
            new DataGridViewTextBoxColumn { HeaderText = "No.", Name = "no", Width = 48 },
            new DataGridViewTextBoxColumn { HeaderText = "ページ名", Name = "title", Width = 300 },
            new DataGridViewTextBoxColumn { HeaderText = "URL", Name = "url", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
            new DataGridViewTextBoxColumn { HeaderText = "参照区分", Name = "ref", Width = 150 },
            new DataGridViewTextBoxColumn { HeaderText = "状態", Name = "state", Width = 90 },
        ]);
        _sourceGrid.SelectionChanged += (_, _) => ShowSourceDetail();
        _sourceGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _sourceGrid.Rows[e.RowIndex].Tag is SourceItem s)
            {
                UiHelper.OpenExternal(s.Url, this);
            }
        };

        _sourceDetail = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(8, 4, 8, 8) };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_sourceGrid);
        split.Panel2.Controls.Add(_sourceDetail);

        var header = CreateHeader(
            "出典",
            "本文とパラメータの根拠。行をダブルクリックすると既定のブラウザーで開きます。［URL 疎通確認］で到達可否をまとめて確認できます。",
            SpecColors.NoteBar);

        page.Controls.AddRange([split, toolbar, header]);
        UiHelper.ApplySplitRatio(split, 0.55);
        return page;
    }

    private void RefreshSources()
    {
        _sourceDoc.Items.Clear();
        _sourceDoc.Items.Add("すべて");
        foreach (var doc in Workspace.SourceLists)
        {
            _sourceDoc.Items.Add(new DocumentChoice(doc));
        }

        _sourceDoc.SelectedIndex = 0;
        ApplySourceFilter();
    }

    private void ApplySourceFilter()
    {
        if (_workspace is null)
        {
            return;
        }

        var docKey = (_sourceDoc.SelectedItem as DocumentChoice)?.Document.Key;
        var terms = SearchService.SplitTerms(_sourceSearch.Text);

        var list = Workspace.Sources
            .Where(s => docKey is null || s.DocumentKey == docKey)
            .Where(s => SearchService.MatchesAll(s.SearchText, terms))
            .ToList();

        _sourceGrid.SuspendLayout();
        _sourceGrid.Rows.Clear();
        foreach (var s in list)
        {
            var index = _sourceGrid.Rows.Add(
                ShortDocumentName(s.DocumentKey),
                s.No.ToString(),
                s.Title,
                s.Url,
                s.Reference,
                "");
            _sourceGrid.Rows[index].Tag = s;
        }

        _sourceGrid.ResumeLayout();
        _sourceCount.Text = $"　{list.Count} / {Workspace.Sources.Count} 件";
        ShowSourceDetail();
    }

    private void ShowSourceDetail()
    {
        if (_sourceGrid.CurrentRow?.Tag is not SourceItem s)
        {
            _sourceDetail.Controls.Clear();
            return;
        }

        var blocks = new List<SpecBlock>
        {
            new HeadingBlock(3, [new SpecRun($"出典 {s.No}　{s.Title}")]),
            new ParagraphBlock([new SpecRun("URL：", true), new SpecRun(s.Url)]),
            new ParagraphBlock([new SpecRun("主に確認した内容：", true), new SpecRun(s.Checked)]),
            new ParagraphBlock([new SpecRun("参照区分：", true), new SpecRun(s.Reference)]),
        };

        SpecRenderer.Render(_sourceDetail, blocks, Math.Max(360, _sourceDetail.ClientSize.Width - 28));
    }

    private async Task CheckSourceUrlsAsync()
    {
        if (_sourceCheckCts is not null)
        {
            await _sourceCheckCts.CancelAsync();
            return;
        }

        var rows = _sourceGrid.Rows.Cast<DataGridViewRow>()
            .Where(r => r.Tag is SourceItem)
            .ToList();

        if (rows.Count == 0)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"表示中の {rows.Count} 件の URL に接続して到達可否を確認します。" + Environment.NewLine +
            "インターネットへ接続します。よろしいですか。",
            "URL 疎通確認",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.OK)
        {
            return;
        }

        _sourceCheckCts = new CancellationTokenSource();
        _sourceCheckButton.Text = "中止";
        var done = 0;

        try
        {
            using var gate = new SemaphoreSlim(4);
            var tasks = rows.Select(async row =>
            {
                var item = (SourceItem)row.Tag!;
                await gate.WaitAsync(_sourceCheckCts.Token);
                try
                {
                    var result = await ProbeAsync(item.Url, _sourceCheckCts.Token);
                    row.Cells["state"].Value = result.Text;
                    row.Cells["state"].Style.ForeColor = result.Ok ? Color.FromArgb(0x0F, 0x6B, 0x4D) : SpecColors.Danger;
                }
                finally
                {
                    gate.Release();
                    done++;
                    _statusCounts.Text = $"URL 疎通確認 {done} / {rows.Count}";
                }
            });

            await Task.WhenAll(tasks);

            var ng = rows.Count(r => r.Cells["state"].Value is string v && !v.StartsWith("200", StringComparison.Ordinal));
            MessageBox.Show(
                this,
                $"確認しました。{Environment.NewLine}到達 {rows.Count - ng} 件 ／ 要確認 {ng} 件",
                "URL 疎通確認",
                MessageBoxButtons.OK,
                ng == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (OperationCanceledException)
        {
            _statusCounts.Text = "URL 疎通確認を中止しました";
        }
        finally
        {
            _sourceCheckCts.Dispose();
            _sourceCheckCts = null;
            _sourceCheckButton.Text = "URL 疎通確認";
        }
    }

    private static async Task<(bool Ok, string Text)> ProbeAsync(string url, CancellationToken token)
    {
        try
        {
            using var head = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await HttpClient.SendAsync(head, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.IsSuccessStatusCode)
            {
                return (true, $"{(int)response.StatusCode} OK");
            }

            // HEAD を受け付けないサイトがあるため GET で再確認する
            using var get = new HttpRequestMessage(HttpMethod.Get, url);
            using var response2 = await HttpClient.SendAsync(get, HttpCompletionOption.ResponseHeadersRead, token);
            return (response2.IsSuccessStatusCode, $"{(int)response2.StatusCode} {(response2.IsSuccessStatusCode ? "OK" : response2.ReasonPhrase)}");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return (false, "タイムアウト");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, ex.GetType().Name);
        }
    }

    /// <summary>横断検索などから出典行へジャンプする。</summary>
    private void JumpToSource(SourceItem item)
    {
        _tabs.SelectedTab = _pageSources;
        _sourceSearch.Text = "";
        _sourceDoc.SelectedIndex = 0;

        foreach (DataGridViewRow row in _sourceGrid.Rows)
        {
            if (row.Tag is SourceItem s && s.DocumentKey == item.DocumentKey && s.No == item.No)
            {
                _sourceGrid.ClearSelection();
                row.Selected = true;
                _sourceGrid.CurrentCell = row.Cells[0];
                _sourceGrid.FirstDisplayedScrollingRowIndex = Math.Max(0, row.Index - 4);
                return;
            }
        }
    }
}

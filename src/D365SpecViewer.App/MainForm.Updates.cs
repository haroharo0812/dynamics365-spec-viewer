using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>最新情報の更新タブ。出典ページを取り直して成果物との差を見る。</summary>
internal sealed partial class MainForm
{
    private static readonly HttpClient LearnClient = LearnFetcher.CreateClient();

    private Button _updateFetchButton = null!;
    private CheckBox _updateNeedsReviewOnly = null!;
    private ComboBox _updateDoc = null!;
    private Label _updateInfo = null!;
    private ProgressBar _updateProgress = null!;
    private DataGridView _updateGrid = null!;
    private Panel _updateDetail = null!;
    private DataGridView _updateParamGrid = null!;

    private Label _autoCheckStatus = null!;
    private Button _autoCheckRegister = null!;
    private Button _autoCheckRemove = null!;

    private IReadOnlyList<UpdateFinding> _updateFindings = [];
    private CancellationTokenSource? _updateCts;

    private TabPage BuildUpdatesTab()
    {
        var page = new TabPage("最新情報の更新") { BackColor = Color.White, Padding = new Padding(8) };

        _updateFetchButton = UiHelper.CreateButton("最新情報を取得", 130);
        _updateFetchButton.Click += async (_, _) => await FetchLatestAsync();

        _updateDoc = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Font = new Font(UiHelper.UiFont, 9f) };
        _updateDoc.Items.AddRange(["すべて", "本編", "PP観点編"]);
        _updateDoc.SelectedIndex = 0;
        _updateDoc.SelectedIndexChanged += (_, _) => ShowUpdateFindings();

        _updateNeedsReviewOnly = new CheckBox
        {
            Text = "要確認のみ",
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 9f),
            Margin = new Padding(8, 7, 3, 3),
        };
        _updateNeedsReviewOnly.CheckedChanged += (_, _) => ShowUpdateFindings();

        var openFolder = UiHelper.CreateButton("保存先を開く", 110);
        openFolder.Click += (_, _) =>
        {
            Directory.CreateDirectory(SnapshotStore.DefaultFolder);
            UiHelper.OpenExternal(SnapshotStore.DefaultFolder, this);
        };

        var csv = UiHelper.CreateButton("CSV 出力", 100);
        csv.Click += (_, _) => UiHelper.ExportCsv(_updateGrid, "d365_updates.csv", this);

        _updateInfo = UiHelper.CreateLabel("", 9f, true, SpecColors.Heading);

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
            _updateFetchButton,
            UiHelper.CreateLabel("　表示", 9f), _updateDoc, _updateNeedsReviewOnly,
            openFolder, csv, _updateInfo,
        ]);

        _updateProgress = new ProgressBar { Dock = DockStyle.Top, Height = 6, Visible = false, Style = ProgressBarStyle.Continuous };

        _autoCheckRegister = UiHelper.CreateButton("自動チェックを登録...", 150);
        _autoCheckRegister.Click += (_, _) => RegisterAutoCheck();

        _autoCheckRemove = UiHelper.CreateButton("解除", 70);
        _autoCheckRemove.Click += (_, _) => UnregisterAutoCheck();

        var openReport = UiHelper.CreateButton("最新の報告書", 110);
        openReport.Click += (_, _) => OpenLatestReport();

        var mail = UiHelper.CreateButton("メール通知...", 110);
        mail.Click += (_, _) =>
        {
            using var dialog = new MailSettingsDialog();
            dialog.ShowDialog(this);
            RefreshAutoCheckStatus();
        };

        var openScheduler = UiHelper.CreateButton("タスクスケジューラ", 130);
        openScheduler.Click += (_, _) =>
        {
            try
            {
                AutoCheckTask.OpenTaskScheduler();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "タスクスケジューラ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        _autoCheckStatus = UiHelper.CreateLabel("", 9f, false, SpecColors.SubText);

        var autoBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4, 2, 0, 0),
        };
        autoBar.Controls.AddRange(
        [
            UiHelper.CreateLabel("定期実行", 9f, true, SpecColors.Heading),
            _autoCheckRegister, _autoCheckRemove, mail, openReport, openScheduler, _autoCheckStatus,
        ]);

        _updateGrid = UiHelper.CreateGrid();
        _updateGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "状態", Name = "state", Width = 108 },
            new DataGridViewTextBoxColumn { HeaderText = "文書", Name = "doc", Width = 74 },
            new DataGridViewTextBoxColumn { HeaderText = "No.", Name = "no", Width = 46 },
            new DataGridViewTextBoxColumn { HeaderText = "ページ名", Name = "title", Width = 260 },
            new DataGridViewTextBoxColumn { HeaderText = "公開更新日", Name = "pub", Width = 92 },
            new DataGridViewTextBoxColumn { HeaderText = "影響", Name = "affected", Width = 60 },
            new DataGridViewTextBoxColumn { HeaderText = "内容", Name = "summary", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
        ]);
        _updateGrid.SelectionChanged += (_, _) => ShowUpdateDetail();
        _updateGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _updateGrid.Rows[e.RowIndex].Tag is UpdateFinding f)
            {
                UiHelper.OpenExternal(f.Current.FinalUrl.Length > 0 ? f.Current.FinalUrl : f.Current.Url, this);
            }
        };

        _updateDetail = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(8, 4, 8, 8) };

        _updateParamGrid = UiHelper.CreateGrid();
        _updateParamGrid.Dock = DockStyle.Bottom;
        _updateParamGrid.Height = 116;
        _updateParamGrid.Columns.AddRange(
        [
            new DataGridViewTextBoxColumn { HeaderText = "区分", Name = "grp", Width = 44 },
            new DataGridViewTextBoxColumn { HeaderText = "No.", Name = "no", Width = 56 },
            new DataGridViewTextBoxColumn { HeaderText = "項目", Name = "item", Width = 240 },
            new DataGridViewTextBoxColumn { HeaderText = "値・仕様（ダブルクリックでパラメータタブへ）", Name = "val", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill },
        ]);
        _updateParamGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _updateParamGrid.Rows[e.RowIndex].Tag is ParameterItem p)
            {
                JumpToParameter(p);
            }
        };

        var detailHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        detailHost.Controls.AddRange([_updateDetail, _updateParamGrid]);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_updateGrid);
        split.Panel2.Controls.Add(detailHost);

        var header = CreateHeader(
            "最新情報の更新",
            "出典に記載された Microsoft Learn 等のページを取得し直し、調査基準日より後の更新や前回取得時からの変化を洗い出します。取得結果は JSON で保存され、次回の比較に使われます。",
            SpecColors.PowerPlatform);

        page.Controls.AddRange([split, _updateProgress, autoBar, toolbar, header]);
        UiHelper.ApplySplitRatio(split, 0.5);
        return page;
    }

    /// <summary>定期実行の登録状況を表示に反映する。</summary>
    private void RefreshAutoCheckStatus()
    {
        var registered = AutoCheckTask.IsRegistered();
        _autoCheckRemove.Enabled = registered;
        _autoCheckRegister.Text = registered ? "予定を変更..." : "自動チェックを登録...";

        var schedule = registered
            ? $"登録済み（{_settings.AutoCheckSchedule ?? "予定はタスクスケジューラで確認"}）"
            : "未登録";
        _autoCheckStatus.Text = $"　{schedule}　／　{MailSettingsDialog.Describe()}";
        _autoCheckStatus.ForeColor = registered ? SpecColors.PowerPlatform : SpecColors.SubText;
    }

    private void RegisterAutoCheck()
    {
        if (AutoCheckTask.FindCli() is null)
        {
            MessageBox.Show(
                this,
                "定期実行用の d365speccheck.exe が見つかりません。" + Environment.NewLine +
                "ソリューションをビルドしてから登録してください。",
                "自動チェックの登録",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        using var dialog = new AutoCheckDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var (ok, message) = AutoCheckTask.Register(
            dialog.Frequency, dialog.Day, dialog.Time, _workspace?.RootPath ?? "", dialog.OpenReport);

        if (ok)
        {
            _settings.AutoCheckSchedule = dialog.Describe();
            _settings.Save();
        }

        RefreshAutoCheckStatus();
        MessageBox.Show(
            this,
            ok ? $"{dialog.Describe()} に更新チェックを実行します。{Environment.NewLine}{message}" : message,
            "自動チェックの登録",
            MessageBoxButtons.OK,
            ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void UnregisterAutoCheck()
    {
        if (MessageBox.Show(
                this,
                "自動チェックの登録を解除します。よろしいですか。",
                "自動チェックの解除",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        var (ok, message) = AutoCheckTask.Unregister();
        if (ok)
        {
            _settings.AutoCheckSchedule = null;
            _settings.Save();
        }

        RefreshAutoCheckStatus();
        MessageBox.Show(this, message, "自動チェックの解除", MessageBoxButtons.OK,
            ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void OpenLatestReport()
    {
        var path = FindLatestReport();
        if (path is null)
        {
            MessageBox.Show(
                this,
                "報告書がまだありません。［最新情報を取得］を実行するか、定期実行を登録してください。" + Environment.NewLine +
                "（報告書は定期実行（d365speccheck）が作成します）",
                "最新の報告書",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        UiHelper.OpenExternal(path, this);
    }

    /// <summary>報告書フォルダーから最も新しいものを探す。</summary>
    private static string? FindLatestReport()
    {
        var dir = Path.Combine(SnapshotStore.DefaultFolder, "reports");
        if (!Directory.Exists(dir))
        {
            return null;
        }

        // latest-report.html は環境によって更新に失敗しうるので、時刻付きの実ファイルを優先する
        var newest = Directory.EnumerateFiles(dir, "report-*.html")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .FirstOrDefault();

        if (newest is not null)
        {
            return newest;
        }

        var latest = Path.Combine(dir, "latest-report.html");
        return File.Exists(latest) ? latest : null;
    }

    private void RefreshUpdates()
    {
        RefreshAutoCheckStatus();

        // 起動時は保存済みのスナップショットを読み、直前の履歴と比較して前回の結果を再現する
        var latest = SnapshotStore.LoadLatest();
        if (latest is null)
        {
            _updateFindings = [];
            _updateInfo.Text = "　未取得";
            ShowUpdateFindings();
            return;
        }

        var history = SnapshotStore.HistoryFiles();
        var previous = history.Count >= 2 ? SnapshotStore.Load(history[1]) : null;
        _updateFindings = UpdateComparer.Compare(latest, previous, _workspace);
        ShowUpdateFindings();
    }

    private async Task FetchLatestAsync()
    {
        if (_updateCts is not null)
        {
            await _updateCts.CancelAsync();
            return;
        }

        if (_workspace is null || Workspace.Sources.Count == 0)
        {
            return;
        }

        var sources = Workspace.Sources.ToList();
        var confirm = MessageBox.Show(
            this,
            $"出典 {sources.Count} 件のページをインターネットから取得します。" + Environment.NewLine +
            "取得結果は次の場所に JSON で保存され、次回の比較に使われます。" + Environment.NewLine + Environment.NewLine +
            SnapshotStore.DefaultFolder + Environment.NewLine + Environment.NewLine +
            "よろしいですか。",
            "最新情報の取得",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.OK)
        {
            return;
        }

        _updateCts = new CancellationTokenSource();
        _updateFetchButton.Text = "中止";
        _updateProgress.Visible = true;
        _updateProgress.Maximum = sources.Count;
        _updateProgress.Value = 0;
        Cursor = Cursors.AppStarting;

        try
        {
            // 画面とコマンドライン（d365speccheck）で同じ処理を使う
            var progress = new Progress<(int Done, int Total)>(p =>
            {
                _updateProgress.Value = Math.Min(p.Done, _updateProgress.Maximum);
                _statusCounts.Text = $"最新情報を取得中 {p.Done} / {p.Total}";
            });

            var result = await UpdateRunner.RunAsync(
                Workspace, LearnClient, parallelism: 4, progress: progress, token: _updateCts.Token);

            _updateFindings = result.Findings;
            ShowUpdateFindings();
            RefreshHome();

            MessageBox.Show(
                this,
                $"{result.Current.Pages.Count} 件を取得しました。" + Environment.NewLine + Environment.NewLine +
                $"要確認 {result.ReviewCount} 件（うち取得失敗 {result.FailedCount} 件）" + Environment.NewLine +
                $"保存先: {result.SavedPath}",
                "最新情報の取得",
                MessageBoxButtons.OK,
                result.ReviewCount == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (OperationCanceledException)
        {
            _statusCounts.Text = "最新情報の取得を中止しました";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"取得に失敗しました。{Environment.NewLine}{ex.Message}", "最新情報の取得", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _updateCts.Dispose();
            _updateCts = null;
            _updateFetchButton.Text = "最新情報を取得";
            _updateProgress.Visible = false;
            Cursor = Cursors.Default;
            ShowStatusCounts();
        }
    }

    private void ShowUpdateFindings()
    {
        var docKey = _updateDoc.SelectedIndex switch
        {
            1 => "03",
            2 => "06",
            _ => null,
        };

        var list = _updateFindings
            .Where(f => docKey is null || f.Current.DocumentKey == docKey)
            .Where(f => !_updateNeedsReviewOnly.Checked || f.NeedsReview)
            .ToList();

        _updateGrid.SuspendLayout();
        _updateGrid.Rows.Clear();

        foreach (var f in list)
        {
            var index = _updateGrid.Rows.Add(
                f.StatusLabel,
                ShortDocumentName(f.Current.DocumentKey),
                f.Current.No.ToString(CultureInfo.InvariantCulture),
                UiHelper.Flatten(f.Current.SourceTitle),
                f.Current.PublishedDate?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-",
                f.AffectedParameters.Count == 0 ? "-" : $"{f.AffectedParameters.Count} 項目",
                UiHelper.Flatten(f.Summary));

            var row = _updateGrid.Rows[index];
            row.Tag = f;
            row.Cells["state"].Style.ForeColor = f.Status switch
            {
                UpdateStatus.Failed => SpecColors.Danger,
                UpdateStatus.Changed => SpecColors.DangerBar,
                UpdateStatus.NewerThanBaseline => SpecColors.WarnBar,
                UpdateStatus.FirstFetch => SpecColors.NoteBar,
                _ => SpecColors.SubText,
            };

            if (f.NeedsReview)
            {
                row.Cells["state"].Style.Font = new Font(UiHelper.UiFont, 9f, FontStyle.Bold);
            }
        }

        _updateGrid.ResumeLayout();

        if (_updateFindings.Count == 0)
        {
            _updateInfo.Text = "　未取得（［最新情報を取得］を押すと出典ページを取得します）";
        }
        else
        {
            var fetched = _updateFindings[0].Current.FetchedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var review = _updateFindings.Count(f => f.NeedsReview);
            _updateInfo.Text = $"　{list.Count} / {_updateFindings.Count} 件　最終取得 {fetched}　要確認 {review} 件";
        }

        ShowUpdateDetail();
    }

    private void ShowUpdateDetail()
    {
        _updateParamGrid.Rows.Clear();

        if (_updateGrid.CurrentRow?.Tag is not UpdateFinding f)
        {
            _updateDetail.Controls.Clear();
            return;
        }

        var page = f.Current;
        var blocks = new List<SpecBlock>
        {
            new HeadingBlock(3, [new SpecRun($"出典 {page.No}　{page.SourceTitle}")]),
            new ParagraphBlock([new SpecRun("判定：", true), new SpecRun(f.StatusLabel + "　"), new SpecRun(f.Summary)]),
            new ParagraphBlock([new SpecRun("URL：", true), new SpecRun(page.FinalUrl.Length > 0 ? page.FinalUrl : page.Url)]),
        };

        if (page.PageTitle.Length > 0)
        {
            blocks.Add(new ParagraphBlock([new SpecRun("現在のページ名：", true), new SpecRun(page.PageTitle)]));
        }

        var dates = new List<string>();
        if (page.MsDate is { } d1)
        {
            dates.Add($"ms.date {d1.UtcDateTime:yyyy-MM-dd}");
        }

        if (page.UpdatedAt is { } d2)
        {
            dates.Add($"updated_at {d2.UtcDateTime:yyyy-MM-dd}");
        }

        if (page.LastModified is { } d3)
        {
            dates.Add($"Last-Modified {d3.UtcDateTime:yyyy-MM-dd}");
        }

        if (dates.Count > 0)
        {
            blocks.Add(new ParagraphBlock([new SpecRun("公開側の日付：", true), new SpecRun(string.Join("　／　", dates))]));
        }

        if (f.Source is { } src)
        {
            blocks.Add(new ParagraphBlock([new SpecRun("成果物での参照：", true), new SpecRun(src.Reference)]));
            blocks.Add(new ParagraphBlock([new SpecRun("主に確認した内容：", true), new SpecRun(src.Checked)]));
        }

        if (f.AddedHeadings.Count > 0 || f.RemovedHeadings.Count > 0)
        {
            var items = new List<SpecListItem>();
            items.AddRange(f.AddedHeadings.Select(h => new SpecListItem(0, [new SpecRun("追加: " + h)])));
            items.AddRange(f.RemovedHeadings.Select(h => new SpecListItem(0, [new SpecRun("削除: " + h)])));
            blocks.Add(new HeadingBlock(4, [new SpecRun("見出しの差分")]));
            blocks.Add(new ListBlock(false, items));
        }

        if (page.Excerpt.Length > 0)
        {
            blocks.Add(new HeadingBlock(4, [new SpecRun("取得した本文の冒頭")]));
            blocks.Add(new ParagraphBlock([new SpecRun(page.Excerpt)]));
        }

        if (f.NeedsReview)
        {
            blocks.Add(new CalloutBlock(
                f.Status == UpdateStatus.Failed ? CalloutKind.Danger : CalloutKind.Warn,
                [
                    new ParagraphBlock([new SpecRun(
                        f.Status == UpdateStatus.Failed
                            ? "このページを取得できませんでした。URL の変更や廃止の可能性があります。"
                            : "この出典を根拠にしている記載は、現行ページと突き合わせて確認してください。下段の一覧をダブルクリックすると該当パラメータへ移動します。")]),
                ]));
        }

        SpecRenderer.Render(_updateDetail, blocks, Math.Max(360, _updateDetail.ClientSize.Width - 28));

        foreach (var p in f.AffectedParameters)
        {
            var index = _updateParamGrid.Rows.Add(
                p.GroupId,
                p.No,
                UiHelper.Flatten(p.Item),
                UiHelper.Flatten(p.Value));
            _updateParamGrid.Rows[index].Tag = p;
        }
    }
}

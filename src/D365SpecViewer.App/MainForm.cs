using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;
using D365SpecViewer.Core;

namespace D365SpecViewer.App;

/// <summary>Dynamics 365 調査結果ビューアーのメイン画面。</summary>
internal sealed partial class MainForm : Form
{
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly string? _initialFolder;

    private SpecWorkspace? _workspace;

    private TabControl _tabs = null!;
    private ToolStripStatusLabel _statusFolder = null!;
    private ToolStripStatusLabel _statusCounts = null!;

    private TabPage _pageHome = null!;
    private TabPage _pageSpec = null!;
    private TabPage _pageParameters = null!;
    private TabPage _pageSources = null!;
    private TabPage _pageReview = null!;
    private TabPage _pageSearch = null!;
    private TabPage _pageUpdates = null!;

    /// <summary>画面を生成する。</summary>
    /// <param name="initialFolder">起動引数で指定された成果物フォルダー。</param>
    public MainForm(string? initialFolder)
    {
        _initialFolder = initialFolder;
        BuildUi();
        Load += (_, _) => InitialLoad();
    }

    /// <summary>読み込み済みの調査結果。未読み込みの場合は例外。</summary>
    private SpecWorkspace Workspace => _workspace
        ?? throw new InvalidOperationException("調査結果が読み込まれていません。");

    private void BuildUi()
    {
        Text = "Dynamics 365 調査結果ビューアー";
        Icon = LoadAppIcon() ?? Icon;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1320, 880);
        MinimumSize = new Size(1040, 700);
        Font = new Font(UiHelper.UiFont, 9f);
        BackColor = Color.White;

        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(16, 6),
            Font = new Font(UiHelper.UiFont, 9.75f),
        };

        _pageHome = BuildHomeTab();
        _pageSpec = BuildSpecTab();
        _pageParameters = BuildParametersTab();
        _pageSources = BuildSourcesTab();
        _pageReview = BuildReviewTab();
        _pageSearch = BuildSearchTab();
        _pageUpdates = BuildUpdatesTab();

        _tabs.TabPages.AddRange([_pageHome, _pageSpec, _pageParameters, _pageSources, _pageReview, _pageSearch, _pageUpdates]);

        var status = new StatusStrip { SizingGrip = false, Font = new Font(UiHelper.UiFont, 9f) };
        _statusFolder = new ToolStripStatusLabel("未読み込み") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _statusCounts = new ToolStripStatusLabel("");
        status.Items.AddRange([_statusFolder, _statusCounts]);

        var menu = BuildMenu();

        // Dock=Fill のコントロールを先に追加しないと Top/Bottom に隠れる
        Controls.AddRange([_tabs, status, menu]);
        MainMenuStrip = menu;
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip { Font = new Font(UiHelper.UiFont, 9f) };

        var file = new ToolStripMenuItem("ファイル(&F)");
        var open = new ToolStripMenuItem("成果物フォルダーを開く(&O)...", null, (_, _) => ChooseFolder())
        {
            ShortcutKeys = Keys.Control | Keys.O,
        };
        var reload = new ToolStripMenuItem("再読み込み(&R)", null, (_, _) => ReloadCurrent())
        {
            ShortcutKeys = Keys.F5,
        };
        var openFolder = new ToolStripMenuItem("成果物フォルダーをエクスプローラーで開く(&E)", null, (_, _) =>
        {
            if (_workspace is not null)
            {
                UiHelper.OpenExternal(_workspace.RootPath, this);
            }
        });
        var fetch = new ToolStripMenuItem("最新情報を取得(&U)", null, async (_, _) =>
        {
            _tabs.SelectedTab = _pageUpdates;
            await FetchLatestAsync();
        });
        var exit = new ToolStripMenuItem("終了(&X)", null, (_, _) => Close());
        file.DropDownItems.AddRange([open, reload, openFolder, new ToolStripSeparator(), fetch, new ToolStripSeparator(), exit]);

        var view = new ToolStripMenuItem("表示(&V)");
        var names = new[] { "ホーム", "技術仕様書", "パラメータ", "出典", "要確認事項", "横断検索", "最新情報の更新" };
        for (var i = 0; i < names.Length; i++)
        {
            var index = i;
            view.DropDownItems.Add(new ToolStripMenuItem(names[i], null, (_, _) => _tabs.SelectedIndex = index)
            {
                ShortcutKeys = Keys.Control | (Keys)((int)Keys.D1 + i),
            });
        }

        var help = new ToolStripMenuItem("ヘルプ(&H)");
        help.DropDownItems.Add(new ToolStripMenuItem("バージョン情報(&A)", null, (_, _) => ShowAbout()));

        menu.Items.AddRange([file, view, help]);
        return menu;
    }

    private void ShowAbout()
    {
        var lines = new List<string>
        {
            "Dynamics 365 調査結果ビューアー",
            "",
            "dynamics365-spec-sheets の HTML 成果物を読み込んで、",
            "技術仕様書・パラメータシート・出典一覧を横断的に確認します。",
            "",
            $"読み込み元: {_workspace?.RootPath ?? "未読み込み"}",
        };

        if (_workspace is not null)
        {
            lines.Add($"技術仕様書: {_workspace.TechnicalSpecs.Sum(d => d.Sections.Count)} 章");
            lines.Add($"パラメータ: {_workspace.Parameters.Count} 項目");
            lines.Add($"出典: {_workspace.Sources.Count} 件");
        }

        MessageBox.Show(this, string.Join(Environment.NewLine, lines), "バージョン情報", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void InitialLoad()
    {
        var folder = SpecWorkspaceLoader.ResolveFolder(_initialFolder ?? _settings.LastFolder);
        if (folder is null)
        {
            _statusFolder.Text = "成果物フォルダーが見つかりません。［ファイル］＞［成果物フォルダーを開く］で指定してください。";
            MessageBox.Show(
                this,
                "dynamics365-spec-sheets フォルダーが見つかりませんでした。" + Environment.NewLine +
                "［ファイル］＞［成果物フォルダーを開く］で、HTML 成果物のあるフォルダーを指定してください。",
                "フォルダーの指定",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        LoadFolder(folder);
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "dynamics365-spec-sheets フォルダー（HTML 成果物のある場所）を選択してください。",
            UseDescriptionForTitle = true,
            SelectedPath = _workspace?.RootPath ?? "",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (!SpecWorkspaceLoader.LooksLikeSpecFolder(dialog.SelectedPath))
        {
            MessageBox.Show(
                this,
                "そのフォルダーには成果物 HTML（01_d365_technical_spec.html など）が見つかりません。",
                "フォルダーの指定",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        LoadFolder(dialog.SelectedPath);
    }

    private void ReloadCurrent()
    {
        if (_workspace is null)
        {
            InitialLoad();
            return;
        }

        LoadFolder(_workspace.RootPath);
    }

    private void LoadFolder(string folder)
    {
        Cursor = Cursors.WaitCursor;
        try
        {
            _workspace = SpecWorkspaceLoader.Load(folder);
            _settings.LastFolder = folder;
            _settings.Save();

            RefreshUpdates();
            RefreshHome();
            RefreshSpec();
            RefreshParameters();
            RefreshSources();
            RefreshReview();
            RefreshSearch();

            _statusFolder.Text = $"読み込み元: {folder}";
            ShowStatusCounts();

            if (_workspace.Warnings.Count > 0)
            {
                MessageBox.Show(
                    this,
                    "一部のファイルを読み込めませんでした。" + Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, _workspace.Warnings),
                    "読み込み",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"読み込みに失敗しました。{Environment.NewLine}{ex.Message}", "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    /// <summary>EXE に埋め込んだアイコンを読み込む。</summary>
    private static Icon? LoadAppIcon()
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("D365SpecViewer.App.app.ico");
        return stream is null ? null : new Icon(stream);
    }

    /// <summary>ステータスバーに全体の件数を表示する。</summary>
    private void ShowStatusCounts()
    {
        if (_workspace is null)
        {
            _statusCounts.Text = "";
            return;
        }

        _statusCounts.Text =
            $"章 {_workspace.TechnicalSpecs.Sum(d => d.Sections.Count)} ／ " +
            $"パラメータ {_workspace.Parameters.Count} ／ " +
            $"出典 {_workspace.Sources.Count}";
    }

    /// <summary>上部に見出しと説明を置いた共通ヘッダーを作る。</summary>
    private static Panel CreateHeader(string title, string description, Color accent)
        => CreateHeader(title, description, accent, out _);

    /// <summary>説明文を後から差し替えられるヘッダーを作る。</summary>
    private static Panel CreateHeader(string title, string description, Color accent, out Label descriptionLabel)
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.White, Padding = new Padding(10, 6, 10, 4) };
        var titleLabel = new Label
        {
            Text = title,
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 12f, FontStyle.Bold),
            ForeColor = accent,
            Location = new Point(12, 6),
        };
        var descLabel = new Label
        {
            Text = description,
            AutoSize = true,
            Font = new Font(UiHelper.UiFont, 8.5f),
            ForeColor = SpecColors.SubText,
            Location = new Point(14, 30),
        };
        var rule = new Panel { Dock = DockStyle.Bottom, Height = 2, BackColor = accent };

        panel.Controls.AddRange([titleLabel, descLabel, rule]);
        descriptionLabel = descLabel;
        return panel;
    }
}

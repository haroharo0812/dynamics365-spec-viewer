using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;

namespace D365SpecViewer.App;

/// <summary>画面部品の共通処理。</summary>
internal static class UiHelper
{
    /// <summary>画面共通のフォント名。</summary>
    public const string UiFont = "Yu Gothic UI";

    /// <summary>一覧表の見た目を統一する。</summary>
    public static DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            EnableHeadersVisualStyles = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 30,
            RowTemplate = { Height = 24 },
            Font = new Font(UiFont, 9f),
        };

        grid.ColumnHeadersDefaultCellStyle.BackColor = SpecColors.TableHeader;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = SpecColors.Heading;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font(UiFont, 9f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 0, 0);
        grid.DefaultCellStyle.Padding = new Padding(4, 2, 4, 2);
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0xCC, 0xDD, 0xF3);
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.AlternatingRowsDefaultCellStyle.BackColor = SpecColors.TableZebra;
        grid.GridColor = SpecColors.Line;
        return grid;
    }

    /// <summary>説明用のラベルを作る。</summary>
    public static Label CreateLabel(string text, float size = 9f, bool bold = false, Color? color = null)
        => new()
        {
            AutoSize = true,
            Text = text,
            Font = new Font(UiFont, size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color ?? Color.Black,
            Margin = new Padding(3, 6, 3, 3),
        };

    /// <summary>ボタンを作る。</summary>
    public static Button CreateButton(string text, int width = 130)
        => new()
        {
            Text = text,
            Width = width,
            Height = 27,
            Font = new Font(UiFont, 9f),
            UseVisualStyleBackColor = true,
            Margin = new Padding(3),
        };

    /// <summary>既定のアプリで URL やファイルを開く。</summary>
    public static bool OpenExternal(string target, IWin32Window? owner = null)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                owner,
                $"開けませんでした。{Environment.NewLine}{target}{Environment.NewLine}{ex.Message}",
                "エラー",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }
    }

    /// <summary>グリッドの内容を CSV として保存する。</summary>
    public static void ExportCsv(DataGridView grid, string suggestedName, IWin32Window? owner = null)
    {
        if (grid.Rows.Count == 0)
        {
            MessageBox.Show(owner, "出力できる行がありません。", "CSV 出力", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = suggestedName,
            DefaultExt = "csv",
        };

        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return;
        }

        var sb = new StringBuilder();
        var columns = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToList();
        sb.AppendLine(string.Join(",", columns.Select(c => Quote(c.HeaderText))));

        foreach (DataGridViewRow row in grid.Rows)
        {
            sb.AppendLine(string.Join(",", columns.Select(c => Quote(row.Cells[c.Index].Value?.ToString() ?? ""))));
        }

        // Excel で開くことを前提に BOM 付き UTF-8 で保存する
        File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
        MessageBox.Show(owner, $"保存しました。{Environment.NewLine}{dialog.FileName}", "CSV 出力", MessageBoxButtons.OK, MessageBoxIcon.Information);

        static string Quote(string s) => "\"" + s.Replace("\"", "\"\"").Replace("\r\n", " ").Replace('\n', ' ') + "\"";
    }

    /// <summary>分割位置を割合で指定する。</summary>
    /// <remarks>
    /// SplitContainer は生成直後の既定サイズ（150x150）のままだと SplitterDistance への代入が
    /// 例外になるため、実際のサイズが決まる最初の SizeChanged で適用する。
    /// </remarks>
    public static void ApplySplitRatio(SplitContainer split, double ratio)
    {
        void Apply(object? sender, EventArgs e)
        {
            var total = split.Orientation == Orientation.Horizontal ? split.Height : split.Width;
            var min = split.Panel1MinSize;
            var max = total - split.Panel2MinSize - split.SplitterWidth;
            if (total <= 0 || max < min)
            {
                return;
            }

            split.SplitterDistance = Math.Clamp((int)(total * ratio), min, max);
            split.SizeChanged -= Apply;
        }

        split.SizeChanged += Apply;
        Apply(split, EventArgs.Empty);
    }

    /// <summary>1 行に収まるよう改行を空白へ置き換える。</summary>
    public static string Flatten(string s)
        => s.Replace("\r", "").Replace('\n', ' ');
}

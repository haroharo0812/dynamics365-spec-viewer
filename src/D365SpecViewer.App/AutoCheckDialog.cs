using System.Drawing;
using System.Windows.Forms;
using D365SpecViewer.App.Rendering;

namespace D365SpecViewer.App;

/// <summary>自動チェックの予定を決めるダイアログ。</summary>
internal sealed class AutoCheckDialog : Form
{
    private readonly ComboBox _frequency;
    private readonly ComboBox _day;
    private readonly DateTimePicker _time;
    private readonly CheckBox _openReport;

    /// <summary>ダイアログを作る。</summary>
    public AutoCheckDialog()
    {
        Text = "自動チェックの登録";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(460, 240);
        BackColor = Color.White;
        Font = new Font(UiHelper.UiFont, 9f);

        var lead = new Label
        {
            Text = "Windows のタスクスケジューラに「" + AutoCheckTask.TaskName + "」を登録し、"
                   + "出典ページの更新を定期的に確認します。サインインしているときに実行されます。",
            AutoSize = false,
            Size = new Size(420, 40),
            Location = new Point(20, 16),
            ForeColor = SpecColors.SubText,
        };

        _day = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(250, 66),
            Width = 100,
        };
        _day.Items.AddRange(["月曜", "火曜", "水曜", "木曜", "金曜", "土曜", "日曜"]);
        _day.SelectedIndex = 0;

        _frequency = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(110, 66),
            Width = 130,
        };
        _frequency.Items.AddRange(["毎日", "毎週", "毎月 1 日"]);
        _frequency.SelectedIndex = 1;
        _frequency.SelectedIndexChanged += (_, _) => _day.Enabled = _frequency.SelectedIndex == 1;

        _time = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "HH:mm",
            ShowUpDown = true,
            Location = new Point(110, 104),
            Width = 90,
            Value = DateTime.Today.AddHours(9),
        };

        _openReport = new CheckBox
        {
            Text = "要確認があれば報告書をブラウザーで開く",
            AutoSize = true,
            Location = new Point(110, 140),
        };

        var ok = UiHelper.CreateButton("登録", 100);
        ok.Location = new Point(240, 186);
        ok.DialogResult = DialogResult.OK;

        var cancel = UiHelper.CreateButton("キャンセル", 100);
        cancel.Location = new Point(348, 186);
        cancel.DialogResult = DialogResult.Cancel;

        Controls.AddRange(
        [
            lead,
            Caption("頻度", 20, 69), _frequency, _day,
            Caption("時刻", 20, 107), _time,
            _openReport, ok, cancel,
        ]);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    /// <summary>選ばれた頻度。</summary>
    public AutoCheckFrequency Frequency => _frequency.SelectedIndex switch
    {
        0 => AutoCheckFrequency.Daily,
        2 => AutoCheckFrequency.Monthly,
        _ => AutoCheckFrequency.Weekly,
    };

    /// <summary>選ばれた曜日。</summary>
    public DayOfWeek Day => _day.SelectedIndex switch
    {
        0 => DayOfWeek.Monday,
        1 => DayOfWeek.Tuesday,
        2 => DayOfWeek.Wednesday,
        3 => DayOfWeek.Thursday,
        4 => DayOfWeek.Friday,
        5 => DayOfWeek.Saturday,
        _ => DayOfWeek.Sunday,
    };

    /// <summary>選ばれた時刻。</summary>
    public TimeSpan Time => new(_time.Value.Hour, _time.Value.Minute, 0);

    /// <summary>要確認があれば報告書を開くか。</summary>
    public bool OpenReport => _openReport.Checked;

    /// <summary>登録内容を 1 行で表す。</summary>
    public string Describe() => Frequency switch
    {
        AutoCheckFrequency.Daily => $"毎日 {Time:hh\\:mm}",
        AutoCheckFrequency.Monthly => $"毎月 1 日 {Time:hh\\:mm}",
        _ => $"毎週{_day.Text} {Time:hh\\:mm}",
    };

    private static Label Caption(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        Location = new Point(x, y),
    };
}

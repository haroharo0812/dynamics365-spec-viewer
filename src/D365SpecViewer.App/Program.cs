using System.Windows.Forms;

namespace D365SpecViewer.App;

/// <summary>アプリケーションのエントリーポイント。</summary>
internal static class Program
{
    /// <summary>起動する。</summary>
    /// <param name="args">
    /// 省略可。1 つ目の引数に成果物フォルダー（dynamics365-spec-sheets）のパスを指定できる。
    /// </param>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        // 起動中の例外で無言終了しないよう、内容を表示してから終わらせる
        Application.ThreadException += (_, e) => ReportFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportFatal(e.ExceptionObject as Exception);

        try
        {
            Application.Run(new MainForm(args.FirstOrDefault()));
        }
        catch (Exception ex)
        {
            ReportFatal(ex);
        }
    }

    private static void ReportFatal(Exception? ex)
    {
        MessageBox.Show(
            $"想定外のエラーが発生しました。{Environment.NewLine}{Environment.NewLine}{ex}",
            "Dynamics 365 調査結果ビューアー",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}

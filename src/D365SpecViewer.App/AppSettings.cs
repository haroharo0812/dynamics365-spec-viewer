using System.Text.Json;

namespace D365SpecViewer.App;

/// <summary>ユーザー設定（最後に開いたフォルダーなど）。</summary>
internal sealed class AppSettings
{
    /// <summary>最後に読み込んだ成果物フォルダー。</summary>
    public string? LastFolder { get; set; }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "D365SpecViewer",
        "settings.json");

    /// <summary>設定を読み込む。失敗した場合は既定値を返す。</summary>
    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch (Exception)
        {
            // 設定が壊れていても起動を妨げない
        }

        return new AppSettings();
    }

    /// <summary>設定を保存する。</summary>
    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (dir is not null)
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // 保存できなくても動作には影響しない
        }
    }
}

using D365SpecViewer.Core;

namespace D365SpecViewer.Tests;

/// <summary>テストから成果物フォルダーを解決する。</summary>
internal static class TestPaths
{
    /// <summary>成果物 HTML が置かれたフォルダー。</summary>
    public static string SpecFolder { get; } = Resolve();

    private static string Resolve()
    {
        var found = SpecWorkspaceLoader.ResolveFolder(
            Environment.GetEnvironmentVariable("D365_SPEC_FOLDER"));

        return found ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "Calude",
            "dynamics365-spec-sheets");
    }
}

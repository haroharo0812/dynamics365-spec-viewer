using System.Drawing;

namespace D365SpecViewer.App.Rendering;

/// <summary>画面全体で使う配色。HTML 成果物の配色に合わせている。</summary>
internal static class SpecColors
{
    /// <summary>本編（Dynamics 365）のテーマ色。</summary>
    public static readonly Color Main = Color.FromArgb(0x5B, 0x2D, 0x8E);

    /// <summary>Power Platform 観点編のテーマ色。</summary>
    public static readonly Color PowerPlatform = Color.FromArgb(0x0B, 0x6B, 0x5B);

    /// <summary>見出し（節）の色。</summary>
    public static readonly Color Heading = Color.FromArgb(0x1F, 0x38, 0x64);

    /// <summary>補足の枠色。</summary>
    public static readonly Color NoteBar = Color.FromArgb(0x2E, 0x74, 0xB5);

    /// <summary>補足の背景色。</summary>
    public static readonly Color NoteBack = Color.FromArgb(0xEA, 0xF1, 0xF8);

    /// <summary>注意の枠色。</summary>
    public static readonly Color WarnBar = Color.FromArgb(0xBF, 0x8F, 0x00);

    /// <summary>注意の背景色。</summary>
    public static readonly Color WarnBack = Color.FromArgb(0xFF, 0xF4, 0xE0);

    /// <summary>重要の枠色。</summary>
    public static readonly Color DangerBar = Color.FromArgb(0xC0, 0x00, 0x00);

    /// <summary>重要の背景色。</summary>
    public static readonly Color DangerBack = Color.FromArgb(0xFD, 0xEA, 0xEA);

    /// <summary>未確認などの警告色。</summary>
    public static readonly Color Danger = Color.FromArgb(0xC0, 0x00, 0x00);

    /// <summary>表の見出し背景。</summary>
    public static readonly Color TableHeader = Color.FromArgb(0xD9, 0xE2, 0xF3);

    /// <summary>表の交互行の背景。</summary>
    public static readonly Color TableZebra = Color.FromArgb(0xF7, 0xF9, 0xFC);

    /// <summary>罫線色。</summary>
    public static readonly Color Line = Color.FromArgb(0xBF, 0xBF, 0xBF);

    /// <summary>補助的な文字色。</summary>
    public static readonly Color SubText = Color.FromArgb(0x59, 0x59, 0x59);

    /// <summary>文書キーに対応するテーマ色を返す。</summary>
    public static Color ForDocument(string documentKey)
        => documentKey is "01" or "02" or "03" ? Main : PowerPlatform;
}

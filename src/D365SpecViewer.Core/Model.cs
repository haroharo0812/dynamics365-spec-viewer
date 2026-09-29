namespace D365SpecViewer.Core;

/// <summary>文書の種別。</summary>
public enum DocumentKind
{
    /// <summary>技術仕様書。</summary>
    TechnicalSpec,
    /// <summary>パラメータシート。</summary>
    ParameterSheet,
    /// <summary>出典一覧表。</summary>
    SourceList,
}

/// <summary>注意喚起ボックスの種別。</summary>
public enum CalloutKind
{
    /// <summary>補足。</summary>
    Note,
    /// <summary>注意。</summary>
    Warn,
    /// <summary>重要。</summary>
    Danger,
}

/// <summary>書式付きの文字列断片。</summary>
public sealed record SpecRun(
    string Text,
    bool Bold = false,
    bool Code = false,
    bool Red = false,
    bool Sup = false,
    string? Href = null);

/// <summary>本文を構成するブロックの基底。</summary>
public abstract record SpecBlock;

/// <summary>見出し（節・小見出し）。</summary>
public sealed record HeadingBlock(int Level, IReadOnlyList<SpecRun> Runs) : SpecBlock;

/// <summary>段落。</summary>
public sealed record ParagraphBlock(IReadOnlyList<SpecRun> Runs) : SpecBlock;

/// <summary>箇条書きの 1 項目。</summary>
public sealed record SpecListItem(int Level, IReadOnlyList<SpecRun> Runs);

/// <summary>箇条書き。</summary>
public sealed record ListBlock(bool Ordered, IReadOnlyList<SpecListItem> Items) : SpecBlock;

/// <summary>表のセル。</summary>
public sealed record TableCellModel(
    IReadOnlyList<SpecRun> Runs,
    bool IsHeader = false,
    int ColSpan = 1,
    double? WidthPercent = null,
    string CssClass = "");

/// <summary>表。</summary>
public sealed record TableBlock(IReadOnlyList<IReadOnlyList<TableCellModel>> Rows) : SpecBlock;

/// <summary>注意喚起ボックス。</summary>
public sealed record CalloutBlock(CalloutKind Kind, IReadOnlyList<SpecBlock> Blocks) : SpecBlock;

/// <summary>章（技術仕様書）または区分（パラメータシート）。</summary>
public sealed class SpecSection
{
    /// <summary>HTML の section id。</summary>
    public required string Id { get; init; }

    /// <summary>見出し文字列（例「第3章　ライセンス体系」）。</summary>
    public required string Title { get; init; }

    /// <summary>本文ブロック。</summary>
    public required IReadOnlyList<SpecBlock> Blocks { get; init; }

    /// <summary>章番号（技術仕様書のみ。取得できない場合は 0）。</summary>
    public int ChapterNumber { get; init; }

    /// <summary>見出しから章番号を除いた部分。</summary>
    public string ShortTitle { get; init; } = "";

    /// <inheritdoc />
    public override string ToString() => Title;
}

/// <summary>1 冊の文書。</summary>
public sealed class SpecDocument
{
    /// <summary>識別キー（ファイル名の先頭 2 桁など）。</summary>
    public required string Key { get; init; }

    /// <summary>文書名。</summary>
    public required string Title { get; init; }

    /// <summary>副題（ヘッダーの説明行）。</summary>
    public string Subtitle { get; init; } = "";

    /// <summary>種別。</summary>
    public required DocumentKind Kind { get; init; }

    /// <summary>読み込み元の HTML ファイルパス。</summary>
    public required string FilePath { get; init; }

    /// <summary>章・区分。</summary>
    public required IReadOnlyList<SpecSection> Sections { get; init; }

    /// <summary>冒頭のリード文（本文前の note ボックス）。</summary>
    public IReadOnlyList<SpecBlock> Lead { get; init; } = [];

    /// <inheritdoc />
    public override string ToString() => Title;
}

/// <summary>パラメータシートの 1 行。</summary>
public sealed class ParameterItem
{
    /// <summary>所属文書のキー。</summary>
    public required string DocumentKey { get; init; }

    /// <summary>所属文書名。</summary>
    public required string DocumentTitle { get; init; }

    /// <summary>区分記号（A〜R）。</summary>
    public required string GroupId { get; init; }

    /// <summary>区分名。</summary>
    public required string GroupName { get; init; }

    /// <summary>項目番号（A-1 など）。</summary>
    public required string No { get; init; }

    /// <summary>項目名。</summary>
    public required string Item { get; init; }

    /// <summary>値・仕様。</summary>
    public required string Value { get; init; }

    /// <summary>備考。</summary>
    public required string Note { get; init; }

    /// <summary>出典番号（カンマ区切りの原文）。</summary>
    public required string SourceRefs { get; init; }

    /// <summary>「未確認」を含む項目か。</summary>
    public bool IsUnconfirmed { get; init; }

    /// <summary>出典番号を数値の一覧にしたもの。</summary>
    public IReadOnlyList<int> SourceNumbers { get; init; } = [];

    /// <summary>検索用に連結した全文。</summary>
    public string SearchText => $"{No} {Item} {Value} {Note} {GroupName}";
}

/// <summary>出典一覧の 1 行。</summary>
public sealed class SourceItem
{
    /// <summary>所属文書のキー。</summary>
    public required string DocumentKey { get; init; }

    /// <summary>所属文書名。</summary>
    public required string DocumentTitle { get; init; }

    /// <summary>出典番号。</summary>
    public required int No { get; init; }

    /// <summary>ページ名。</summary>
    public required string Title { get; init; }

    /// <summary>URL。</summary>
    public required string Url { get; init; }

    /// <summary>主に確認した内容。</summary>
    public required string Checked { get; init; }

    /// <summary>参照区分。</summary>
    public required string Reference { get; init; }

    /// <summary>検索用に連結した全文。</summary>
    public string SearchText => $"{No} {Title} {Url} {Checked} {Reference}";
}

/// <summary>調査結果一式。</summary>
public sealed class SpecWorkspace
{
    /// <summary>読み込み元フォルダー。</summary>
    public required string RootPath { get; init; }

    /// <summary>技術仕様書（本編・Power Platform 観点編）。</summary>
    public required IReadOnlyList<SpecDocument> TechnicalSpecs { get; init; }

    /// <summary>パラメータシート。</summary>
    public required IReadOnlyList<SpecDocument> ParameterSheets { get; init; }

    /// <summary>出典一覧表。</summary>
    public required IReadOnlyList<SpecDocument> SourceLists { get; init; }

    /// <summary>全パラメータ項目。</summary>
    public required IReadOnlyList<ParameterItem> Parameters { get; init; }

    /// <summary>全出典。</summary>
    public required IReadOnlyList<SourceItem> Sources { get; init; }

    /// <summary>読み込めなかったファイルの説明。</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>調査基準日。技術仕様書の冒頭「〇年〇月〇日に取得して確認」から読み取る。</summary>
    public DateTimeOffset? BaselineDate { get; init; }

    /// <summary>キーを指定して出典を引く。</summary>
    public SourceItem? FindSource(string documentKey, int no)
        => Sources.FirstOrDefault(s => s.DocumentKey == documentKey && s.No == no);
}

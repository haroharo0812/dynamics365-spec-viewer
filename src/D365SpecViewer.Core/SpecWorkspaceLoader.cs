using System.Text.RegularExpressions;

namespace D365SpecViewer.Core;

/// <summary>調査成果物フォルダーを読み込む。</summary>
public static partial class SpecWorkspaceLoader
{
    /// <summary>想定するファイル構成。</summary>
    public static readonly IReadOnlyList<(string Key, string FileName, DocumentKind Kind)> ExpectedFiles =
    [
        ("01", "01_d365_technical_spec.html", DocumentKind.TechnicalSpec),
        ("02", "02_d365_parameter_sheet.html", DocumentKind.ParameterSheet),
        ("03", "03_d365_sources.html", DocumentKind.SourceList),
        ("04", "04_pp_technical_spec.html", DocumentKind.TechnicalSpec),
        ("05", "05_pp_parameter_sheet.html", DocumentKind.ParameterSheet),
        ("06", "06_pp_sources.html", DocumentKind.SourceList),
    ];

    /// <summary>パラメータシートと出典一覧表の対応。</summary>
    public static string SourceKeyFor(string documentKey) => documentKey switch
    {
        "01" or "02" or "03" => "03",
        _ => "06",
    };

    /// <summary>指定フォルダーに成果物 HTML が揃っているか。</summary>
    public static bool LooksLikeSpecFolder(string folder)
        => Directory.Exists(folder)
           && ExpectedFiles.Count(f => File.Exists(Path.Combine(folder, f.FileName))) >= 4;

    /// <summary>フォルダーを読み込む。</summary>
    public static SpecWorkspace Load(string folder)
    {
        var warnings = new List<string>();
        var docs = new List<SpecDocument>();

        foreach (var (key, fileName, kind) in ExpectedFiles)
        {
            var path = Path.Combine(folder, fileName);
            if (!File.Exists(path))
            {
                warnings.Add($"{fileName} が見つかりません。");
                continue;
            }

            try
            {
                docs.Add(SpecHtmlParser.ParseFile(path, key, kind));
            }
            catch (Exception ex)
            {
                warnings.Add($"{fileName} の読み込みに失敗しました: {ex.Message}");
            }
        }

        var parameters = new List<ParameterItem>();
        foreach (var doc in docs.Where(d => d.Kind == DocumentKind.ParameterSheet))
        {
            parameters.AddRange(ExtractParameters(doc));
        }

        var sources = new List<SourceItem>();
        foreach (var doc in docs.Where(d => d.Kind == DocumentKind.SourceList))
        {
            sources.AddRange(ExtractSources(doc));
        }

        return new SpecWorkspace
        {
            RootPath = folder,
            TechnicalSpecs = docs.Where(d => d.Kind == DocumentKind.TechnicalSpec).ToList(),
            ParameterSheets = docs.Where(d => d.Kind == DocumentKind.ParameterSheet).ToList(),
            SourceLists = docs.Where(d => d.Kind == DocumentKind.SourceList).ToList(),
            Parameters = parameters,
            Sources = sources,
            Warnings = warnings,
            BaselineDate = ExtractBaselineDate(docs),
        };
    }

    [GeneratedRegex(@"^([A-Z])\.\s*(.+?)(?:（(\d+)項目）)?$")]
    private static partial Regex GroupTitlePattern();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"(\d{4})\s*年\s*(\d{1,2})\s*月\s*(\d{1,2})\s*日")]
    private static partial Regex JapaneseDatePattern();

    /// <summary>技術仕様書の冒頭から調査基準日を読み取る。</summary>
    private static DateTimeOffset? ExtractBaselineDate(IEnumerable<SpecDocument> docs)
    {
        foreach (var doc in docs.Where(d => d.Kind == DocumentKind.TechnicalSpec))
        {
            var lead = SpecHtmlParser.ToPlainText(doc.Lead);
            foreach (Match m in JapaneseDatePattern().Matches(lead))
            {
                if (int.TryParse(m.Groups[1].Value, out var y)
                    && int.TryParse(m.Groups[2].Value, out var mo)
                    && int.TryParse(m.Groups[3].Value, out var d)
                    && y is >= 2000 and <= 2100 && mo is >= 1 and <= 12 && d is >= 1 and <= 31)
                {
                    return new DateTimeOffset(new DateTime(y, mo, d), TimeSpan.Zero);
                }
            }
        }

        return null;
    }

    /// <summary>区分見出しを記号・名称・宣言項目数に分解する。</summary>
    public static (string Id, string Name, int Declared) ParseGroupTitle(string title)
    {
        var m = GroupTitlePattern().Match(title.Trim());
        if (!m.Success)
        {
            return ("?", title.Trim(), 0);
        }

        var declared = m.Groups[3].Success && int.TryParse(m.Groups[3].Value, out var d) ? d : 0;
        return (m.Groups[1].Value, m.Groups[2].Value.Trim(), declared);
    }

    private static IEnumerable<ParameterItem> ExtractParameters(SpecDocument doc)
    {
        foreach (var section in doc.Sections)
        {
            var (groupId, groupName, _) = ParseGroupTitle(section.Title);
            var table = section.Blocks.OfType<TableBlock>().FirstOrDefault();
            if (table is null)
            {
                continue;
            }

            foreach (var row in table.Rows)
            {
                if (row.Count == 0 || row.All(c => c.IsHeader))
                {
                    continue;
                }

                var no = CellText(row, "no", 0);
                if (no.Length == 0)
                {
                    continue;
                }

                var refs = CellText(row, "src", 4);
                yield return new ParameterItem
                {
                    DocumentKey = doc.Key,
                    DocumentTitle = doc.Title,
                    GroupId = groupId,
                    GroupName = groupName,
                    No = no,
                    Item = CellText(row, "item", 1),
                    Value = CellText(row, "val", 2),
                    Note = CellText(row, "note", 3),
                    SourceRefs = refs,
                    IsUnconfirmed = row.Any(c => c.Runs.Any(r => r.Red)),
                    SourceNumbers = NumberPattern().Matches(refs)
                        .Select(m => int.Parse(m.Value))
                        .Distinct()
                        .ToList(),
                };
            }
        }
    }

    private static IEnumerable<SourceItem> ExtractSources(SpecDocument doc)
    {
        foreach (var section in doc.Sections)
        {
            var table = section.Blocks.OfType<TableBlock>().FirstOrDefault();
            if (table is null)
            {
                continue;
            }

            foreach (var row in table.Rows)
            {
                if (row.Count == 0 || row.All(c => c.IsHeader))
                {
                    continue;
                }

                var noText = CellText(row, "no", 0);
                if (!int.TryParse(noText, out var no))
                {
                    continue;
                }

                var urlCell = FindCell(row, "url", 2);
                var url = urlCell?.Runs.FirstOrDefault(r => !string.IsNullOrEmpty(r.Href))?.Href
                          ?? SpecHtmlParser.ToPlainText(urlCell?.Runs ?? []);

                yield return new SourceItem
                {
                    DocumentKey = doc.Key,
                    DocumentTitle = doc.Title,
                    No = no,
                    Title = CellText(row, "ttl", 1),
                    Url = url,
                    Checked = CellText(row, "chk", 3),
                    Reference = CellText(row, "ch", 4),
                };
            }
        }
    }

    private static TableCellModel? FindCell(IReadOnlyList<TableCellModel> row, string cssClass, int fallbackIndex)
    {
        var byClass = row.FirstOrDefault(c => c.CssClass.Split(' ').Contains(cssClass));
        if (byClass is not null)
        {
            return byClass;
        }

        return fallbackIndex < row.Count ? row[fallbackIndex] : null;
    }

    private static string CellText(IReadOnlyList<TableCellModel> row, string cssClass, int fallbackIndex)
    {
        var cell = FindCell(row, cssClass, fallbackIndex);
        return cell is null ? "" : SpecHtmlParser.ToPlainText(cell.Runs);
    }

    /// <summary>既定の成果物フォルダー候補を上から順に返す。</summary>
    public static IEnumerable<string> CandidateFolders(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            yield return explicitPath;
        }

        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "spec-data");

        var dir = new DirectoryInfo(baseDir);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            yield return Path.Combine(dir.FullName, "dynamics365-spec-sheets");
        }

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Path.Combine(desktop, "Calude", "dynamics365-spec-sheets");
        yield return Path.Combine(desktop, "dynamics365-spec-sheets");
    }

    /// <summary>候補フォルダーから最初に見つかった成果物フォルダーを返す。</summary>
    public static string? ResolveFolder(string? explicitPath)
        => CandidateFolders(explicitPath).FirstOrDefault(LooksLikeSpecFolder);
}

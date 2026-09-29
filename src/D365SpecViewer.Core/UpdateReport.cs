using System.Globalization;
using System.Net;
using System.Text;

namespace D365SpecViewer.Core;

/// <summary>更新確認の結果をテキスト／HTML の報告書にする。</summary>
public static class UpdateReport
{
    /// <summary>コンソールやログに出す 1 行要約。</summary>
    public static string BuildSummaryLine(SnapshotSet current, IReadOnlyList<UpdateFinding> findings)
    {
        var failed = findings.Count(f => f.Status == UpdateStatus.Failed);
        var changed = findings.Count(f => f.Status == UpdateStatus.Changed);
        var newer = findings.Count(f => f.Status == UpdateStatus.NewerThanBaseline);

        return $"{Stamp(current.FetchedAt)}　取得 {findings.Count} 件／要確認 {failed + changed + newer} 件"
               + $"（取得失敗 {failed}・本文が変化 {changed}・基準日より新しい {newer}）";
    }

    /// <summary>テキスト形式の報告書。</summary>
    public static string BuildText(SnapshotSet current, IReadOnlyList<UpdateFinding> findings)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Dynamics 365 調査結果　更新チェック");
        sb.AppendLine(new string('-', 72));
        sb.AppendLine(BuildSummaryLine(current, findings));
        sb.AppendLine($"成果物フォルダー: {current.SpecFolder}");
        sb.AppendLine("調査基準日      : " + (current.BaselineDate is { } b ? Ymd(b) : "不明"));
        sb.AppendLine();

        var review = findings.Where(f => f.NeedsReview).ToList();
        if (review.Count == 0)
        {
            sb.AppendLine("要確認の出典はありません。");
            return sb.ToString();
        }

        foreach (var f in review)
        {
            sb.AppendLine($"[{f.StatusLabel}] {DocumentLabel(f.Current.DocumentKey)} 出典 {f.Current.No}　{f.Current.SourceTitle}");
            sb.AppendLine($"    {f.Summary}");
            sb.AppendLine("    " + (f.Current.FinalUrl.Length > 0 ? f.Current.FinalUrl : f.Current.Url));
            if (f.AffectedParameters.Count > 0)
            {
                var nos = string.Join("、", f.AffectedParameters.Take(12).Select(p => p.No));
                var more = f.AffectedParameters.Count > 12 ? " ほか" : "";
                sb.AppendLine($"    影響するパラメータ {f.AffectedParameters.Count} 項目: {nos}{more}");
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>HTML 形式の報告書。ブラウザーで開いて確認する用。</summary>
    public static string BuildHtml(SnapshotSet current, IReadOnlyList<UpdateFinding> findings)
    {
        var review = findings.Where(f => f.NeedsReview).ToList();
        var sb = new StringBuilder();

        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"ja\"><head><meta charset=\"utf-8\">");
        sb.AppendLine("<title>Dynamics 365 調査結果　更新チェック</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body{font-family:'Yu Gothic UI','Meiryo',sans-serif;margin:24px;color:#1f2933;background:#fff;}");
        sb.AppendLine("h1{font-size:20px;color:#5b2d8e;border-bottom:3px solid #5b2d8e;padding-bottom:6px;}");
        sb.AppendLine("h2{font-size:15px;margin-top:28px;color:#1f3864;}");
        sb.AppendLine("table{border-collapse:collapse;width:100%;font-size:13px;margin-top:10px;}");
        sb.AppendLine("th,td{border:1px solid #bfbfbf;padding:6px 8px;vertical-align:top;text-align:left;}");
        sb.AppendLine("th{background:#d9e2f3;color:#1f3864;}");
        sb.AppendLine("tr:nth-child(even) td{background:#f7f9fc;}");
        sb.AppendLine(".ok{color:#0f6b4d;font-weight:bold;}");
        sb.AppendLine(".failed,.changed{color:#c00000;font-weight:bold;}");
        sb.AppendLine(".newer{color:#bf8f00;font-weight:bold;}");
        sb.AppendLine(".meta{font-size:13px;color:#595959;}");
        sb.AppendLine(".none{padding:14px;background:#eaf1f8;border-left:4px solid #2e74b5;}");
        sb.AppendLine("</style></head><body>");

        sb.AppendLine("<h1>Dynamics 365 調査結果　更新チェック</h1>");
        sb.AppendLine($"<p class=\"meta\">{Esc(BuildSummaryLine(current, findings))}<br>");
        sb.AppendLine($"成果物フォルダー: {Esc(current.SpecFolder)}<br>");
        sb.AppendLine("調査基準日: " + (current.BaselineDate is { } b2 ? Ymd(b2) : "不明") + "</p>");

        if (review.Count == 0)
        {
            sb.AppendLine("<p class=\"none\">要確認の出典はありません。すべての出典が調査基準日以降に更新されておらず、前回取得時からの本文の変化もありませんでした。</p>");
        }
        else
        {
            sb.AppendLine("<h2>要確認の出典</h2>");
            sb.AppendLine("<table><tr><th style=\"width:110px\">状態</th><th style=\"width:80px\">文書</th><th style=\"width:50px\">No.</th><th>ページ名と内容</th><th style=\"width:90px\">影響</th></tr>");
            foreach (var f in review)
            {
                var cls = f.Status switch
                {
                    UpdateStatus.Failed => "failed",
                    UpdateStatus.Changed => "changed",
                    _ => "newer",
                };
                var url = f.Current.FinalUrl.Length > 0 ? f.Current.FinalUrl : f.Current.Url;
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td class=\"{cls}\">{Esc(f.StatusLabel)}</td>");
                sb.AppendLine($"<td>{Esc(DocumentLabel(f.Current.DocumentKey))}</td>");
                sb.AppendLine($"<td>{f.Current.No}</td>");
                sb.AppendLine($"<td><a href=\"{Esc(url)}\" target=\"_blank\" rel=\"noopener\">{Esc(f.Current.SourceTitle)}</a><br>{Esc(f.Summary)}");
                if (f.AffectedParameters.Count > 0)
                {
                    sb.AppendLine($"<br><span class=\"meta\">対象パラメータ: {Esc(string.Join("、", f.AffectedParameters.Select(p => p.No)))}</span>");
                }

                sb.AppendLine("</td>");
                sb.AppendLine("<td>" + (f.AffectedParameters.Count == 0 ? "-" : f.AffectedParameters.Count + " 項目") + "</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>取得したすべての出典</h2>");
        sb.AppendLine("<table><tr><th style=\"width:110px\">状態</th><th style=\"width:80px\">文書</th><th style=\"width:50px\">No.</th><th>ページ名</th><th style=\"width:100px\">公開更新日</th></tr>");
        foreach (var f in findings)
        {
            var cls = f.Status switch
            {
                UpdateStatus.Failed or UpdateStatus.Changed => "failed",
                UpdateStatus.NewerThanBaseline => "newer",
                _ => "ok",
            };
            sb.AppendLine($"<tr><td class=\"{cls}\">{Esc(f.StatusLabel)}</td><td>{Esc(DocumentLabel(f.Current.DocumentKey))}</td>"
                          + $"<td>{f.Current.No}</td><td>{Esc(f.Current.SourceTitle)}</td>"
                          + "<td>" + (f.Current.PublishedDate is { } d ? Ymd(d) : "-") + "</td></tr>");
        }

        sb.AppendLine("</table>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static string DocumentLabel(string documentKey) => documentKey switch
    {
        "01" or "02" or "03" => "本編",
        _ => "PP観点編",
    };

    private static string Ymd(DateTimeOffset d)
        => d.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Stamp(DateTimeOffset d)
        => d.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Esc(string s) => WebUtility.HtmlEncode(s);
}

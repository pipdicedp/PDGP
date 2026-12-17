using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InvestPuducherry.Helpers
{
    /// <summary>
    /// One block (paragraph / row) of a department's approval letter. The whole letter is a list of
    /// these, stored as JSON in CafApprovalDocuments.BlocksJson. The GM edits the blocks in the
    /// browser; the same blocks are rendered to the applicant's PDF.
    ///
    /// Kind:   "p"         one paragraph (uses Align + Indent)
    ///         "split"     two equal columns on one line (Text left, Text2 right-aligned) — "No. ... / Date: ..."
    ///         "label"     narrow first column + wide second column — "Sub: ...", "(i) ...", "1. ..."
    ///         "cols"      N columns (Cells, Widths in points — 0 = take the rest, Bordered = grid lines) — licence tables
    ///         "pagebreak" starts a new page
    /// Text / Text2 hold a tiny HTML subset: &lt;b&gt;..&lt;/b&gt; and &lt;br&gt;; everything else is entity-escaped.
    /// </summary>
    public sealed class ApprovalBlock
    {
        public string Kind { get; set; } = "p";
        public string Text { get; set; } = string.Empty;
        public string? Text2 { get; set; }
        public string Align { get; set; } = "left";   // left | center | right | justify (Kind "p" only)
        public int Indent { get; set; }               // 0..3 levels (Kind "p" only)

        public List<string>? Cells { get; set; }      // Kind "cols": one markup string per column
        public List<double>? Widths { get; set; }     // Kind "cols": column width in points, 0 = fill the remaining width
        public bool Bordered { get; set; }            // Kind "cols": draw a thin border around every cell
    }

    public static class CafApprovalDocumentModel
    {
        public const int MaxBlocks = 300;
        public const int MaxTextLength = 5000;

        private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal) { "p", "split", "label", "cols", "pagebreak" };
        private static readonly HashSet<string> Aligns = new(StringComparer.Ordinal) { "left", "center", "right", "justify" };

        private static readonly Regex TagSplit = new(@"(</?b>|<br\s*/?>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex BareAmp = new(@"&(?!(amp|lt|gt|quot|#39);)", RegexOptions.Compiled);

        // ---------- JSON ----------

        public static string Serialize(IEnumerable<ApprovalBlock> blocks) => JsonSerializer.Serialize(blocks);

        public static List<ApprovalBlock> Deserialize(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<ApprovalBlock>();
            try
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                return JsonSerializer.Deserialize<List<ApprovalBlock>>(json, options) ?? new List<ApprovalBlock>();
            }
            catch (JsonException) { return new List<ApprovalBlock>(); }
        }

        // ---------- validation / sanitising (the blocks come from the browser) ----------

        /// <summary>
        /// Validates and cleans blocks posted by the editor. Returns null and sets <paramref name="error"/>
        /// when the request is not acceptable. Only &lt;b&gt;, &lt;/b&gt; and &lt;br&gt; survive in the text.
        /// </summary>
        public static List<ApprovalBlock>? Sanitize(IEnumerable<ApprovalBlock>? input, out string? error)
        {
            error = null;
            var list = input?.Where(b => b != null).ToList();
            if (list == null || list.Count == 0) { error = "The document is empty."; return null; }
            if (list.Count > MaxBlocks) { error = "The document is too long."; return null; }

            var result = new List<ApprovalBlock>(list.Count);
            foreach (var b in list)
            {
                var kind = Kinds.Contains(b.Kind ?? "") ? b.Kind! : "p";
                var align = Aligns.Contains(b.Align ?? "") ? b.Align! : "left";

                if (kind == "pagebreak") { result.Add(new ApprovalBlock { Kind = "pagebreak" }); continue; }

                if (kind == "cols")
                {
                    var cells = (b.Cells ?? new List<string>()).Take(8).ToList();
                    if (cells.Count == 0) cells.Add(string.Empty);
                    if (cells.Any(c => (c?.Length ?? 0) > MaxTextLength)) { error = "One of the table cells is too long."; return null; }

                    var widths = (b.Widths ?? new List<double>()).Take(cells.Count)
                        .Select(w => double.IsNaN(w) || double.IsInfinity(w) ? 0 : Math.Clamp(w, 0, 450)).ToList();
                    while (widths.Count < cells.Count) widths.Add(0);

                    result.Add(new ApprovalBlock
                    {
                        Kind = "cols",
                        Text = string.Empty,
                        Cells = cells.Select(SanitizeMarkup).ToList(),
                        Widths = widths,
                        Bordered = b.Bordered,
                        Align = align
                    });
                    continue;
                }

                if ((b.Text?.Length ?? 0) > MaxTextLength || (b.Text2?.Length ?? 0) > MaxTextLength)
                { error = "One of the paragraphs is too long."; return null; }

                result.Add(new ApprovalBlock
                {
                    Kind = kind,
                    Text = SanitizeMarkup(b.Text),
                    Text2 = kind == "p" ? null : SanitizeMarkup(b.Text2),
                    Align = kind == "p" ? align : "left",
                    Indent = kind == "p" ? Math.Clamp(b.Indent, 0, 3) : 0
                });
            }

            if (result.All(BlockIsBlank))
            { error = "The document is empty."; return null; }

            return result;
        }

        public static bool BlockIsBlank(ApprovalBlock b) =>
            b.Kind == "pagebreak"
            || (b.Kind == "cols"
                ? (b.Cells ?? new List<string>()).All(IsBlank)
                : IsBlank(b.Text) && IsBlank(b.Text2));

        /// <summary>Keeps &lt;b&gt;, &lt;/b&gt;, &lt;br&gt;; turns newlines into &lt;br&gt;; entity-escapes everything else.</summary>
        public static string SanitizeMarkup(string? markup)
        {
            if (string.IsNullOrEmpty(markup)) return string.Empty;

            var sb = new System.Text.StringBuilder();
            foreach (var piece in TagSplit.Split(markup.Replace("\r", "")))
            {
                if (piece.Length == 0) continue;
                if (piece.Equals("<b>", StringComparison.OrdinalIgnoreCase)) sb.Append("<b>");
                else if (piece.Equals("</b>", StringComparison.OrdinalIgnoreCase)) sb.Append("</b>");
                else if (piece.StartsWith("<br", StringComparison.OrdinalIgnoreCase) && TagSplit.IsMatch(piece)) sb.Append("<br>");
                else
                {
                    var t = BareAmp.Replace(piece, "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
                    sb.Append(t.Replace("\n", "<br>"));
                }
            }
            return sb.ToString();
        }

        // ---------- helpers for templates / renderer ----------

        /// <summary>Plain text -> markup (escapes &amp; &lt; &gt;). Use for every value that comes from the database.</summary>
        public static string Esc(string? plain) =>
            (plain ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\r", "").Replace("\n", "<br>");

        public static string Bold(string? plain) => "<b>" + Esc(plain) + "</b>";

        /// <summary>Splits markup into (text, bold) runs with entities decoded and &lt;br&gt; as "\n".</summary>
        public static IEnumerable<(string Text, bool Bold)> Runs(string? markup)
        {
            var bold = false;
            foreach (var piece in TagSplit.Split(markup ?? string.Empty))
            {
                if (piece.Length == 0) continue;
                if (piece.Equals("<b>", StringComparison.OrdinalIgnoreCase)) { bold = true; continue; }
                if (piece.Equals("</b>", StringComparison.OrdinalIgnoreCase)) { bold = false; continue; }
                if (piece.StartsWith("<br", StringComparison.OrdinalIgnoreCase) && TagSplit.IsMatch(piece)) { yield return ("\n", bold); continue; }
                yield return (Decode(piece), bold);
            }
        }

        public static bool IsBlank(string? markup) => Runs(markup).All(r => string.IsNullOrWhiteSpace(r.Text));

        private static string Decode(string s) =>
            s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&#39;", "'").Replace("&amp;", "&");
    }
}

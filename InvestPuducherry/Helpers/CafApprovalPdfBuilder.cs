using System;
using System.Collections.Generic;
using System.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace InvestPuducherry.Helpers
{
    /// <summary>
    /// Renders a department's approval letter to the PDF the applicant downloads once the department has
    /// APPROVED the CAF forwarded to it. The letter itself is a list of <see cref="ApprovalBlock"/>s: the
    /// starting text comes from <see cref="CafApprovalDocumentTemplates"/>, the GM can edit it in the browser,
    /// and this class turns whatever is saved into the PDF (see CafApprovalDocumentService).
    ///
    /// To add another department's approval: add a line to <see cref="Templates"/> and a case in
    /// CafApprovalDocumentTemplates.Build — the "View Approval Document" button, the editor and the applicant's
    /// download all pick it up automatically.
    /// Static on purpose (same as CafPdfBuilder). QuestPDF's licence is set once in Program.cs.
    /// </summary>
    public static class CafApprovalPdfBuilder
    {
        private sealed record Template(string FileTag);

        // key = Officers.Department / CafDepartmentApplication.Department value
        private static readonly Dictionary<string, Template> Templates = new(StringComparer.OrdinalIgnoreCase)
        {
            [CafWorkflowConfig.RevenueDepartment] = new("Revenue"),
            [CafWorkflowConfig.TownAndCountryPlanningDepartment] = new("TownCountryPlanning"),
            [CafWorkflowConfig.PlanningAuthorityDepartment] = new("PlanningAuthority"),
            [CafWorkflowConfig.WaterDepartment] = new("Water")
        };

        /// <summary>True if approving a CAF at this department gives the applicant a downloadable approval.</summary>
        public static bool HasApproval(string? department) =>
            !string.IsNullOrWhiteSpace(department) && Templates.ContainsKey(department.Trim());

        /// <summary>File-name friendly tag for the department, e.g. "Revenue".</summary>
        public static string FileTag(string department) =>
            Templates.TryGetValue(department.Trim(), out var t) ? t.FileTag : "Approval";

        /// <summary>Renders the letter's blocks to a (non-editable) PDF.</summary>
        public static byte[] Render(IReadOnlyList<ApprovalBlock> blocks)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2f, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(11).LineHeight(1.35f));

                    page.Content().Column(col =>
                    {
                        col.Spacing(7);
                        foreach (var block in blocks) AddBlock(col, block);
                    });
                });
            }).GeneratePdf();
        }

        private static void AddBlock(ColumnDescriptor col, ApprovalBlock b)
        {
            switch (b.Kind)
            {
                case "split":
                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text(t => Fill(t, b.Text, "left"));
                        r.RelativeItem().Text(t => Fill(t, b.Text2, "right"));
                    });
                    break;

                case "pagebreak":
                    col.Item().PageBreak();
                    break;

                case "cols":
                    {
                        var cells = b.Cells ?? new List<string>();
                        var widths = b.Widths ?? new List<double>();
                        col.Item().Row(r =>
                        {
                            for (var i = 0; i < cells.Count; i++)
                            {
                                var markup = cells[i];
                                var width = i < widths.Count ? (float)widths[i] : 0f;
                                var item = width > 0 ? r.ConstantItem(width) : r.RelativeItem();
                                var box = b.Bordered
                                    ? item.Border(0.5f).BorderColor(Colors.Grey.Darken1).Padding(3)
                                    : item;
                                box.Text(t => Fill(t, markup, b.Align));
                            }
                        });
                        break;
                    }

                case "label":
                    col.Item().Row(r =>
                    {
                        r.ConstantItem(36).Text(t => Fill(t, b.Text, "left"));
                        r.RelativeItem().Text(t => Fill(t, b.Text2, "justify"));
                    });
                    break;

                default:
                    if (CafApprovalDocumentModel.IsBlank(b.Text))
                    {
                        col.Item().Height(8);          // an empty paragraph is just vertical space
                        break;
                    }
                    col.Item().PaddingLeft(Math.Clamp(b.Indent, 0, 3) * 28f).Text(t => Fill(t, b.Text, b.Align));
                    break;
            }
        }

        private static void Fill(TextDescriptor t, string? markup, string? align)
        {
            switch (align)
            {
                case "center": t.AlignCenter(); break;
                case "right": t.AlignRight(); break;
                case "justify": t.Justify(); break;
                default: t.AlignLeft(); break;
            }

            var any = false;
            foreach (var (text, bold) in CafApprovalDocumentModel.Runs(markup))
            {
                if (text.Length == 0) continue;
                var span = t.Span(text);
                if (bold) span.Bold();
                any = true;
            }
            if (!any) t.Span(" ");
        }
    }
}

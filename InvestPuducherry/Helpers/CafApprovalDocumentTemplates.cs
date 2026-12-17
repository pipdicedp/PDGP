using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static InvestPuducherry.Helpers.CafApprovalDocumentModel;

namespace InvestPuducherry.Helpers
{
    /// <summary>Everything a department's approval letter needs from the applicant's CAF and the workflow.</summary>
    public sealed class CafApprovalContext
    {
        public long LoginId { get; set; }
        public string Department { get; set; } = string.Empty;
        public DateTime ApprovedOnUtc { get; set; }
        public DateTime? AppliedOn { get; set; }

        /// <summary>caf_basic_details row (column -> value).</summary>
        public IReadOnlyDictionary<string, string?> Main { get; set; } = new Dictionary<string, string?>();
        /// <summary>caf_electricity_table row (column -> value); used for the installed machinery capacity.</summary>
        public IReadOnlyDictionary<string, string?> Electricity { get; set; } = new Dictionary<string, string?>();

        /// <summary>The officer who approves (the GM) — printed as signatory / "Approved by".</summary>
        public string? ApproverName { get; set; }
        public string? ApproverDesignation { get; set; }
        /// <summary>The officer who held the Inspection stage — printed as "Inspected by" on the Water letter.</summary>
        public string? InspectorName { get; set; }
        public string? InspectorDesignation { get; set; }
    }

    /// <summary>Values for the Water "Letter for Commencement of Work" (CAF Water department and Water Connection service).</summary>
    public sealed class WaterLetterData
    {
        public string LetterNo { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string ToName { get; set; } = "\u2014";
        public string ToAddress { get; set; } = "\u2014";
        public string SitePlace { get; set; } = "\u2014";
        /// <summary>e.g. "ARIYANKUPPAM COMMUNE PANCHAYAT" (printed in capitals).</summary>
        public string Authority { get; set; } = "COMMUNE PANCHAYAT";
        public string Purpose { get; set; } = "\u2014";
        public string ApplicationNo { get; set; } = string.Empty;
        /// <summary>Licensed plumber's name; null prints "a licensed plumber".</summary>
        public string? Plumber { get; set; }
        /// <summary>"Name, Designation" — the Authority is appended.</summary>
        public string InspectedBy { get; set; } = "\u2014";
        public string ApprovedBy { get; set; } = "\u2014";
    }

    /// <summary>Values for the Trade Licence (Trade_Licence.docx).</summary>
    public sealed class TradeLicenceLetterData
    {
        public string? MunicipalityName { get; set; }
        public string LicenceNo { get; set; } = string.Empty;
        public DateTime LicenceDate { get; set; }
        public string? ApplicantName { get; set; }
        public string? FatherHusbandName { get; set; }
        public string? ResidentialAddress { get; set; }
        public string? TradePlaceAddress { get; set; }
        public string? Nature { get; set; }
        public string? NameAndStyle { get; set; }
        public int Managers { get; set; }
        public int Staff { get; set; }
        public decimal AreaSqFt { get; set; }
        public int Floors { get; set; }
        public string? Machineries { get; set; }
        public DateTime? ValidUpTo { get; set; }
        public decimal? FeeAmount { get; set; }
        public string? FeeYear { get; set; }
        public DateTime? ReceiptDate { get; set; }
        /// <summary>e.g. "2024-25" — printed in the renewal sheet's first row.</summary>
        public string? ValidityFrom { get; set; }
        public string? ValidityTo { get; set; }
    }

    /// <summary>
    /// The starting text of each department's approval letter, built from the applicant's own CAF data.
    /// The GM can edit every line afterwards; whatever he saves is what the applicant's PDF shows.
    ///
    /// Wording of the Town &amp; Country Planning and Water letters follows town_and_country_planning.docx and
    /// Water_Connection.docx; Revenue and Planning Authority keep the existing No Objection Certificate text.
    /// To add a department: add a case in <see cref="Build"/> and an entry in CafApprovalPdfBuilder.Templates.
    /// </summary>
    public static class CafApprovalDocumentTemplates
    {
        public static List<ApprovalBlock> Build(CafApprovalContext c)
        {
            var dept = c.Department.Trim();
            if (dept.Equals(CafWorkflowConfig.TownAndCountryPlanningDepartment, StringComparison.OrdinalIgnoreCase)) return TownAndCountry(c);
            if (dept.Equals(CafWorkflowConfig.WaterDepartment, StringComparison.OrdinalIgnoreCase)) return Water(c);
            if (dept.Equals(CafWorkflowConfig.RevenueDepartment, StringComparison.OrdinalIgnoreCase))
                return NoObjection(c, "REVENUE AND DISASTER MANAGEMENT", "Revenue and Disaster Management");
            if (dept.Equals(CafWorkflowConfig.PlanningAuthorityDepartment, StringComparison.OrdinalIgnoreCase))
                return NoObjection(c, "PUDUCHERRY PLANNING AUTHORITY", "Puducherry Planning Authority");

            throw new ArgumentException($"No approval letter is defined for '{c.Department}'.", nameof(c));
        }

        // =====================================================================================
        // Town & Country Planning — Site Clearance letter (town_and_country_planning.docx)
        // =====================================================================================
        private static List<ApprovalBlock> TownAndCountry(CafApprovalContext c)
        {
            var d = Data.From(c);
            var unit = d.Unit == "\u2014" ? "\u2014" : "M/s. " + d.Unit;
            var sitePlace = JoinParts(
                d.Has("resurveyno") ? "R.S.No." + d.Get("resurveyno") : "",
                d.Get("siteaddress"),
                d.Has("sitevillagename") ? d.Get("sitevillagename") + " Village" : "",
                d.Has("sitecommune") ? d.Get("sitecommune") + " Commune" : "");

            var capacity = MachineryCapacity(c);
            var applied = c.AppliedOn.HasValue ? c.AppliedOn.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : "\u2014";
            var commune = d.Has("sitecommune") ? d.Get("sitecommune") + " Commune Panchayat," : "Commune Panchayat,";

            var blocks = new List<ApprovalBlock>
            {
                P(Bold("No. TCP/SC/" + d.Date.Year + "/" + c.LoginId)),
                P(Bold("Government of Puducherry"), "center"),
                P(Bold("Town and Country Planning Department"), "center"),
                P("*******", "center"),
                P("Puducherry, the " + Bold(d.Date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant())),
                P("To"),
                P(Esc("The Commissioner,") + "<br>" + Esc(commune) + "<br>Puducherry.", indent: 1),
                P("Sir,"),
                Label("Sub:", "TCPD - Issue of Site Clearance to \u201C" + Esc(unit) + "\u201D at " + Esc(sitePlace) + ", Puducherry - Reg", rawBody: true),
                Label("Ref:", "CAF Ref. No. " + Esc(c.LoginId.ToString()) + ", dt: " + Esc(applied) + " of the Assistant Director, DIC, IGB, Puducherry.", rawBody: true),
                P("..ooOoo..", "center"),
                P("Kindly refer to the letters cited above. It is informed that this Department has No Objection in according Site Clearance for the proposed setting up of an industry by name \u201C" + Esc(unit) + "\u201D at " + Esc(sitePlace) + " with installed capacity of machineries of " + Esc(capacity) + " subject to the following condition.", "justify"),
                Label("(i)", "Proposed building plan must be got approved from Puducherry Planning Authority before commencement of work at site.", rawBody: false),
                P("This site clearance is issued from the Town Planning angle only."),
                P(Esc("Yours faithfully,") + "<br><br><br>" + Bold("( " + OrDefault(c.ApproverName, "SIGNING AUTHORITY").ToUpperInvariant() + " )") + "<br>" + Bold("CHIEF TOWN PLANNER"), "right"),
                P("Copy to:"),
                Label("1.", "The Assistant Director,<br>Directorate of Industries & Commerce,<br>Industrial Guidance Bureau,<br>Puducherry.", rawBody: true, escapeAmp: true),
                Label("2.", "The Member Secretary,<br>Puducherry Planning Authority,<br>Puducherry.", rawBody: true),
                Label("3.", Esc(d.Authorised) + "<br>" + Esc(d.PromoterAddress), rawBody: true),
                P(Bold("DESPATCHED"))
            };
            return blocks;
        }

        // =====================================================================================
        // Water — Letter for Commencement of Work (Water_Connection.docx)
        // Shared by the CAF "Water" department and the Water Connection online service.
        // =====================================================================================
        private static List<ApprovalBlock> Water(CafApprovalContext c)
        {
            var d = Data.From(c);
            var commune = d.Has("sitecommune") ? d.Get("sitecommune").ToUpperInvariant() + " COMMUNE PANCHAYAT" : "COMMUNE PANCHAYAT";
            var sitePlace = JoinParts(
                d.Has("resurveyno") ? "R.S.No." + d.Get("resurveyno") : "",
                d.Get("siteaddress"), d.Get("sitevillagename"),
                d.Get("udistrict"), d.Get("sitepincode"));

            return WaterLetter(new WaterLetterData
            {
                LetterNo = "LAD/CAF/" + d.Date.Year + "/" + c.LoginId,
                Date = d.Date,
                ToName = d.Authorised,
                ToAddress = d.PromoterAddress,
                SitePlace = sitePlace,
                Authority = commune,
                Purpose = d.Has("nactivityname") ? d.Get("nactivityname") + " (Industrial)" : "Industrial",
                ApplicationNo = c.LoginId.ToString(),
                Plumber = null,
                InspectedBy = OrDefault(c.InspectorName, "\u2014") + ", " + OrDefault(c.InspectorDesignation, "Inspection Officer"),
                ApprovedBy = OrDefault(c.ApproverName, "\u2014") + ", " + OrDefault(c.ApproverDesignation, "GM")
            });
        }

        /// <summary>Water letter for the Water Connection online service (built from its own application row).</summary>
        public static List<ApprovalBlock> WaterOnline(WaterLetterData data) => WaterLetter(data);

        private static List<ApprovalBlock> WaterLetter(WaterLetterData w)
        {
            var plumber = string.IsNullOrWhiteSpace(w.Plumber) ? "a licensed plumber" : "the licensed plumber " + Bold(w.Plumber);

            return new List<ApprovalBlock>
            {
                P(Bold("GOVERNMENT OF PUDUCHERRY"), "center"),
                P(Bold("LOCAL ADMINISTRATION DEPARTMENT"), "center"),
                P("*******", "center"),
                P(Bold("LETTER FOR COMMENCEMENT OF WORK"), "center"),
                new ApprovalBlock { Kind = "split",
                    Text = "No. " + Esc(w.LetterNo),
                    Text2 = "Date: " + Esc(w.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)) },
                P("To"),
                P("Thiru/Tmt. " + Esc(w.ToName) + ",<br>" + Esc(w.ToAddress), indent: 1),
                P("Sir/Madam,"),
                Label("Sub:", "PWD \u2013 ACP \u2013 Extension of Water Connection - Work Execution at " + Esc(w.SitePlace) + " \u2013 " + Bold("Intimation for Commencement of Work (Work Order)") + " \u2013 reg.", rawBody: true),
                P("*******", "center"),
                P("This is to inform you that the permission is hereby accorded by the " + Bold(w.Authority) + " to carry out the extension of the new water service connection for " + Bold(w.Purpose) + " purpose as per your application no. " + Bold(w.ApplicationNo) + ".", "justify"),
                P("You are advised to contact the concerned Junior Engineer for the extension of water service connection. The work shall be executed by " + plumber + " in the presence of departmental staff(s), without damaging the existing drainage, electric cables and telephone lines. In case of road cutting, prior intimation shall be given to the concerned road owning division, whose officials may also be present at the site. The trench shall be properly backfilled, and the surface restored with 15 cm PCC (1:5:10 mix) and a 10 cm cement concrete (1:2:4 mix) top layer by the applicant.", "justify"),
                P("This water connection is issued solely on temporary basis for a period of one year. The permission is granted exclusively to meet drinking water requirements and shall not confer, imply, or be construed as evidence of any property ownership rights.", "justify"),
                P(Bold("Inspected by: " + w.InspectedBy + ", " + w.Authority)),
                P(Bold("Approved by: " + w.ApprovedBy + ", " + w.Authority)),
                P(Bold("This is an auto-generated letter approved by the concerned department.")),
                P(Bold("No signature is required."))
            };
        }

        // =====================================================================================
        // Trade Licence — Licence (Trade_Licence.docx); online service, not part of the CAF
        // =====================================================================================
        public static List<ApprovalBlock> TradeLicence(TradeLicenceLetterData t)
        {
            string Dash(string? v) => string.IsNullOrWhiteSpace(v) ? "\u2014" : v.Trim();
            string Date(DateTime? v) => v.HasValue ? v.Value.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) : "\u2014";

            var municipality = Dash(t.MunicipalityName).ToUpperInvariant();
            if (!municipality.Contains("MUNICIPALITY")) municipality += " MUNICIPALITY";

            var licensee = "Thiru/Tmt/M/s. " + Dash(t.ApplicantName) + (string.IsNullOrWhiteSpace(t.FatherHusbandName) ? "" : " S/D/W/o " + t.FatherHusbandName.Trim());
            var address = Dash(t.TradePlaceAddress);
            var nature = Dash(t.Nature);
            var fee = t.FeeAmount.HasValue
                ? "Rs." + t.FeeAmount.Value.ToString("0.##", CultureInfo.InvariantCulture) + " (" + Dash(t.FeeYear) + ")"
                : "\u2014";

            ApprovalBlock Item(string no, string label, string valueMarkup) => new()
            {
                Kind = "cols", Bordered = true,
                Cells = new List<string> { Esc(no), Esc(label), ":", valueMarkup },
                Widths = new List<double> { 26, 170, 12, 0 }
            };

            var blocks = new List<ApprovalBlock>
            {
                P(Bold(municipality), "center"),
                P(Bold("PUDUCHERRY"), "center"),
                P("*******", "center"),
                P(Bold("LICENCE"), "center"),
                P(Bold("(Trade/Industries/Factories/Lodge)"), "center"),
                P("(Under section 355)", "center"),
                new ApprovalBlock
                {
                    Kind = "cols", Bordered = true,
                    Cells = new List<string>
                    {
                        "Licence No. & Date : " + Bold(t.LicenceNo) + " " + Bold(Date(t.LicenceDate)) + "<br>Gazette Notification Item No. : \u2014",
                        "Fee : " + Esc(fee) + "<br>Fee Receipt No. & Date : \u2014 " + Esc(Date(t.ReceiptDate))
                    },
                    Widths = new List<double> { 0, 0 }
                },
                P("Subject to the provisions of the Pondicherry Municipalities Act, 1973 and the rules made there under in this behalf and the terms and conditions of licence " + Bold(licensee) + " is/are hereby authorized to carry on the following trade as detailed below:", "justify"),
                Item("1.", "Name of the licensee", Esc(licensee) + "<br>" + Esc(Dash(t.ResidentialAddress))),
                Item("2.", "Place of the trade", Esc(address)),
                Item("3.", "Nature of the trade", Esc(nature)),
                Item("4.", "Name and style of the trade", Bold("M/s. " + Dash(t.NameAndStyle))),
                Item("5.", "Number of Persons Engaged in the Unit", (t.Managers + t.Staff) + "   Manager/Supervisor: " + t.Managers + "   Staff/Worker: " + t.Staff),
                Item("6.", "Business Premises", "Area covered: " + t.AreaSqFt.ToString("0.##", CultureInfo.InvariantCulture) + " sq. ft   No. of floors: " + t.Floors),
                Item("7.", "Details of Machineries provided in the Factories/Industries", Esc(string.IsNullOrWhiteSpace(t.Machineries) ? "-" : t.Machineries)),
                Item("8.", "The licence is valid up to", Bold(t.ValidUpTo.HasValue ? OrdinalDate(t.ValidUpTo.Value) : "\u2014")),
                new ApprovalBlock { Kind = "split",
                    Text = "To " + Bold("Thiru/Tmt. " + Dash(t.ApplicantName) + (string.IsNullOrWhiteSpace(t.FatherHusbandName) ? "" : " S/D/W/o " + t.FatherHusbandName.Trim())) + "<br>" + Esc(Dash(t.ResidentialAddress)),
                    Text2 = "<br><br>" + Bold("COMMISSIONER") },
                P(Bold("\u201CThis is a computer generated Trade Licence and does not require seal and signature\u201D"), "center"),
                P(Bold("Please see the conditions on back side"), "center"),
                new ApprovalBlock { Kind = "pagebreak" },
                P(Bold("RENEWAL SHEET"), "center"),
                new ApprovalBlock
                {
                    Kind = "cols", Bordered = true, Align = "center",
                    Cells = new List<string> { Bold("Sl.No."), Bold("Date of Renewal"), Bold("Fees paid for Renewal In Rs."), Bold("Validity period upto") },
                    Widths = new List<double> { 44, 110, 150, 0 }
                }
            };

            for (var i = 1; i <= 7; i++)
            {
                var first = i == 1;
                blocks.Add(new ApprovalBlock
                {
                    Kind = "cols", Bordered = true, Align = "center",
                    Cells = new List<string>
                    {
                        Esc(i + "."),
                        first ? Esc(Date(t.LicenceDate)) : "",
                        first && t.FeeAmount.HasValue ? Esc(t.FeeAmount.Value.ToString("N2", CultureInfo.InvariantCulture)) : "",
                        first ? Esc(Dash(t.ValidityFrom) + " to " + Dash(t.ValidityTo)) : ""
                    },
                    Widths = new List<double> { 44, 110, 150, 0 }
                });
            }
            return blocks;
        }

        private static string OrdinalDate(DateTime d)
        {
            var suffix = (d.Day % 100) is >= 11 and <= 13 ? "th" : (d.Day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return d.Day + suffix + " " + d.ToString("MMMM, yyyy", CultureInfo.InvariantCulture);
        }

        // =====================================================================================
        // Revenue / Planning Authority — No Objection Certificate (existing wording)
        // =====================================================================================
        private static List<ApprovalBlock> NoObjection(CafApprovalContext c, string headingLine, string pointOfView)
        {
            var d = Data.From(c);
            var industry = d.Unit;
            var commAddress = JoinParts(d.Get("CommunicationAddress1"), d.Get("CommunicationAddress2"), d.Get("CommunicationAddress3"),
                                        d.Get("CommunicationDistrict"), d.Get("CommunicationState"), d.Get("pincode"));

            return new List<ApprovalBlock>
            {
                P(Bold("GOVERNMENT OF PUDUCHERRY"), "center"),
                P(Bold(headingLine), "center"),
                P(Bold("(NO OBJECTION CERTIFICATE)"), "center"),
                new ApprovalBlock { Kind = "split",
                    Text = "EoDB Application No.: " + Esc(c.LoginId.ToString()),
                    Text2 = "Puducherry, dt. " + Esc(d.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)) },
                P("This is to certify that the " + Esc(industry) + " of Mr./Ms. " + Esc(d.Authorised) + " at " + Esc(OrDefault(commAddress, "\u2014")) +
                  " has been inspected and examined by the official of this Department from the " + Esc(pointOfView) +
                  " point of view. Hence, there is \u201CNo Objection\u201D.", "justify"),
                P("<br><br>" + Bold("SIGNATURE OF SIGNING AUTHORITY") + "<br>" + Bold("PUDUCHERRY"), "right"),
                P("To<br>Mr./Ms. " + Esc(d.Authorised) + "<br>" + Esc(d.PromoterAddress))
            };
        }

        // ------------------------------------------------------------------ helpers

        private static ApprovalBlock P(string markup, string align = "left", int indent = 0) =>
            new() { Kind = "p", Text = markup, Align = align, Indent = indent };

        // rawBody = the body is already markup (already escaped); otherwise it is escaped here.
        private static ApprovalBlock Label(string label, string body, bool rawBody, bool escapeAmp = false)
        {
            // "Directorate of Industries & Commerce" is literal template text: escape the bare ampersand only.
            var text = rawBody ? (escapeAmp ? body.Replace("&", "&amp;") : body) : Esc(body);
            return new ApprovalBlock { Kind = "label", Text = Esc(label), Text2 = text };
        }

        private static string OrDefault(string? v, string fallback) => string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();

        private static string JoinParts(params string[] parts) =>
            string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().TrimEnd(',')));

        /// <summary>"80.HP (Eighty Only)" from the CAF's electricity step (connected load, else power load).</summary>
        private static string MachineryCapacity(CafApprovalContext c)
        {
            string Raw(string col) => c.Electricity.FirstOrDefault(kv => string.Equals(kv.Key, col, StringComparison.OrdinalIgnoreCase)).Value?.Trim() ?? "";
            var raw = Raw("connectedhp");
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var hp) || hp <= 0)
                raw = Raw("powerloadhp");
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out hp) || hp <= 0) return "\u2014 HP";

            if (hp == decimal.Truncate(hp) && hp < 1_000_000)
                return $"{(long)hp}.HP ({NumberToWords((long)hp)} Only)";
            return hp.ToString("0.##", CultureInfo.InvariantCulture) + ".HP";
        }

        private static readonly string[] Ones =
        {
            "Zero","One","Two","Three","Four","Five","Six","Seven","Eight","Nine","Ten","Eleven","Twelve","Thirteen",
            "Fourteen","Fifteen","Sixteen","Seventeen","Eighteen","Nineteen"
        };
        private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

        public static string NumberToWords(long n)
        {
            if (n < 0) return "Minus " + NumberToWords(-n);
            if (n < 20) return Ones[n];
            if (n < 100) return Tens[n / 10] + (n % 10 == 0 ? "" : " " + Ones[n % 10]);
            if (n < 1000) return Ones[n / 100] + " Hundred" + (n % 100 == 0 ? "" : " " + NumberToWords(n % 100));
            if (n < 100_000) return NumberToWords(n / 1000) + " Thousand" + (n % 1000 == 0 ? "" : " " + NumberToWords(n % 1000));
            return NumberToWords(n / 100_000) + " Lakh" + (n % 100_000 == 0 ? "" : " " + NumberToWords(n % 100_000));
        }

        /// <summary>Values pulled from the CAF once, with the dash fallback used across the letters.</summary>
        private sealed class Data
        {
            private readonly IReadOnlyDictionary<string, string?> _main;
            public DateTime Date { get; private init; }
            public string Unit { get; private init; } = "\u2014";
            public string Authorised { get; private init; } = "\u2014";
            public string PromoterAddress { get; private init; } = "\u2014";

            private Data(IReadOnlyDictionary<string, string?> main) { _main = main; }

            public string Get(string col) =>
                _main.FirstOrDefault(kv => string.Equals(kv.Key, col, StringComparison.OrdinalIgnoreCase)).Value?.Trim() ?? string.Empty;
            public bool Has(string col) => !string.IsNullOrWhiteSpace(Get(col));

            public static Data From(CafApprovalContext c)
            {
                var tmp = new Data(c.Main);
                var authorised = tmp.Get("authpersonname");
                if (authorised.Length == 0) authorised = tmp.Get("promotername");
                var promoter = JoinParts(tmp.Get("PromotorAddress1"), tmp.Get("PromotorAddress2"), tmp.Get("PromotorAddress3"),
                                         tmp.Get("PromotorDistrict"), tmp.Get("PromotorState"), tmp.Get("PromotorPinCode"));
                var unit = tmp.Get("indname");

                return new Data(c.Main)
                {
                    Date = ToIndiaTime(c.ApprovedOnUtc),
                    Unit = unit.Length == 0 ? "\u2014" : unit,
                    Authorised = authorised.Length == 0 ? "\u2014" : authorised,
                    PromoterAddress = promoter.Length == 0 ? "\u2014" : promoter
                };
            }
        }

        // The date printed on a letter is the Indian date regardless of the server's time zone.
        private static DateTime ToIndiaTime(DateTime utc)
        {
            var asUtc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            foreach (var id in new[] { "India Standard Time", "Asia/Kolkata" })
            {
                try { return TimeZoneInfo.ConvertTimeFromUtc(asUtc, TimeZoneInfo.FindSystemTimeZoneById(id)); }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }
            return asUtc.AddHours(5.5);
        }
    }
}

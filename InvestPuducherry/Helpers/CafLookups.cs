using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using InvestPuducherry.Models.Caf;

namespace InvestPuducherry.Helpers
{
    /// <summary>
    /// Which master (mst_*) table feeds each dropdown of the Common Application Form.
    ///
    /// The Key of every definition IS the table name, so CafFormMetadata can say
    /// <c>Lookup = CafLookups.State</c> and the reader knows exactly which table is meant.
    /// Table and column names below are fixed identifiers written in code (never taken from a
    /// request), which is why they can be placed straight into the SELECT in CafLookupService.
    /// </summary>
    public static class CafLookups
    {
        public const string UnitCategory        = "mst_UnitCategory";
        public const string NatureOfOrganisation = "mst_NatureOfOrganisation";
        public const string NatureOfApplication = "mst_NatureOfApplication";
        public const string NatureOfActivity    = "mst_NatureOfActivity";
        public const string ApplicantCategory   = "mst_ApplicantCategory";
        public const string State               = "mst_State";
        public const string District            = "mst_District";
        public const string StatusOfSite        = "mst_StatusOfSite";
        public const string Country             = "mst_Country";
        public const string Commune             = "mst_Commune";
        public const string RevenueVillage      = "mst_RevenueVillage";
        public const string OwnedRentedLeased   = "mst_OwnedRentedLeased";
        public const string YesNo               = "mst_YesNo";
        public const string LandFor             = "mst_LandFor";
        public const string SourceOfProcess     = "mst_SourceOfProcess";
        public const string Unit                = "mst_Unit";

        /// <summary>
        /// One master table: the column whose text is STORED in the caf_* column, the column shown to the
        /// applicant, and the column the list is sorted by. For most tables the stored value and the
        /// label are the same description column; mst_UnitCategory and mst_YesNo keep a separate code.
        /// </summary>
        public sealed record Def(string Table, string ValueColumn, string LabelColumn, string OrderBy);

        public static readonly IReadOnlyDictionary<string, Def> Definitions = new Dictionary<string, Def>(StringComparer.OrdinalIgnoreCase)
        {
            [UnitCategory]         = new(UnitCategory,         "unit_value",    "unit_category", "Id"),
            [NatureOfOrganisation] = new(NatureOfOrganisation, "Name",          "Name",          "Id"),
            [NatureOfApplication]  = new(NatureOfApplication,  "Name",          "Name",          "Id"),
            [NatureOfActivity]     = new(NatureOfActivity,     "Activity_Name", "Activity_Name", "Id"),
            [ApplicantCategory]    = new(ApplicantCategory,    "Name",          "Name",          "Id"),
            [State]                = new(State,                "State_desc",    "State_desc",    "State_desc"),
            [District]             = new(District,             "Dist_Desc",     "Dist_Desc",     "Dist_Desc"),
            [StatusOfSite]         = new(StatusOfSite,         "Name",          "Name",          "Id"),
            [Country]              = new(Country,              "state_desc",    "state_desc",    "state_desc"),
            [Commune]              = new(Commune,              "Commune_Desc",  "Commune_Desc",  "Commune_Desc"),
            [RevenueVillage]       = new(RevenueVillage,       "revenue_desc",  "revenue_desc",  "revenue_desc"),
            [OwnedRentedLeased]    = new(OwnedRentedLeased,    "Name",          "Name",          "Id"),
            [YesNo]                = new(YesNo,                "Value",         "Text",          "Id"),
            [LandFor]              = new(LandFor,              "land_desc",     "land_desc",     "land_id"),
            [SourceOfProcess]      = new(SourceOfProcess,      "source_desc",   "source_desc",   "source_id"),
            [Unit]                 = new(Unit,                 "Name",          "Name",          "Id"),
        };

        // ---- process-wide snapshot of the master tables (they change rarely) ----

        internal sealed record Entry(DateTime LoadedUtc, IReadOnlyList<CafOption> Options);

        internal static readonly ConcurrentDictionary<string, Entry> Cache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>How long a loaded list is reused before the table is read again.</summary>
        public static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

        /// <summary>
        /// Text to show for a stored value, from the last snapshot of the master table — or null when that
        /// table has not been loaded yet or the value is not in it (the caller then shows the stored text as is).
        /// CafFormService.LoadPreviewAsync makes sure the snapshot is loaded before any preview or PDF is built.
        /// </summary>
        public static string? TryGetLabel(string lookupKey, string value)
        {
            if (!Cache.TryGetValue(lookupKey, out var entry)) return null;
            var hit = entry.Options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
            return hit?.Label;
        }
    }
}

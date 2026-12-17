using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using InvestPuducherry.Models.Caf;

namespace InvestPuducherry.Interfaces
{
    /// <summary>Reads the mst_* master tables that feed the Common Application Form's dropdowns.</summary>
    public interface ICafLookupService
    {
        /// <summary>The options of one master table (key = table name, see CafLookups), in display order.</summary>
        Task<IReadOnlyList<CafOption>> GetOptionsAsync(string lookupKey);

        /// <summary>The options of several master tables at once, keyed by table name.</summary>
        Task<Dictionary<string, IReadOnlyList<CafOption>>> GetManyAsync(IEnumerable<string> lookupKeys);

        /// <summary>Loads every table used by the form into the shared snapshot (used before building a preview / PDF).</summary>
        Task EnsureAllLoadedAsync();

        /// <summary>
        /// For each posted field that is backed by a master table, checks that the value really is one of the
        /// table's entries (the browser's dropdown is not trusted) and rewrites it to the table's exact spelling.
        /// Returns errors keyed by field name; empty when everything is valid. Fields that already failed
        /// elsewhere (blank etc.) are left alone — pass only the fields you want checked.
        /// </summary>
        Task<Dictionary<string, string>> ValidateAsync(
            IEnumerable<CafField> fields, Dictionary<string, string?> posted, Func<CafField, string> labelOf);
    }
}

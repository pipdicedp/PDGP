using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models.Caf;

namespace InvestPuducherry.Services
{
    /// <summary>
    /// Reads the dropdown lists of the Common Application Form from the mst_* master tables of NewEODB
    /// (plain ADO.NET on the ApplicationDbContext's connection, like CafFormService). Each list is kept in a
    /// process-wide snapshot for CafLookups.CacheLifetime, so a page load normally costs no extra query.
    /// </summary>
    public class CafLookupService : ICafLookupService
    {
        private readonly ApplicationDbContext _context;

        public CafLookupService(ApplicationDbContext context) => _context = context;

        public async Task<IReadOnlyList<CafOption>> GetOptionsAsync(string lookupKey)
        {
            if (!CafLookups.Definitions.TryGetValue(lookupKey, out var def))
                throw new ArgumentException($"Unknown CAF lookup '{lookupKey}'.", nameof(lookupKey));

            if (CafLookups.Cache.TryGetValue(def.Table, out var cached) &&
                DateTime.UtcNow - cached.LoadedUtc < CafLookups.CacheLifetime)
                return cached.Options;

            try
            {
                var options = await ReadTableAsync(def);
                CafLookups.Cache[def.Table] = new CafLookups.Entry(DateTime.UtcNow, options);
                return options;
            }
            catch (SqlException ex)
            {
                // A stale list is better than a broken form if the database hiccups after a successful load.
                if (cached != null) return cached.Options;
                throw new InvalidOperationException(
                    $"Could not read the dropdown list from dbo.{def.Table} ({ex.Message}).", ex);
            }
        }

        public async Task<Dictionary<string, IReadOnlyList<CafOption>>> GetManyAsync(IEnumerable<string> lookupKeys)
        {
            var result = new Dictionary<string, IReadOnlyList<CafOption>>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in lookupKeys.Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.OrdinalIgnoreCase))
                result[key] = await GetOptionsAsync(key);
            return result;
        }

        public async Task EnsureAllLoadedAsync()
        {
            foreach (var key in CafLookups.Definitions.Keys)
                await GetOptionsAsync(key);
        }

        public async Task<Dictionary<string, string>> ValidateAsync(
            IEnumerable<CafField> fields, Dictionary<string, string?> posted, Func<CafField, string> labelOf)
        {
            var errors = new Dictionary<string, string>();

            foreach (var f in fields.Where(x => !string.IsNullOrEmpty(x.Lookup)))
            {
                posted.TryGetValue(f.Name, out var raw);
                var value = (raw ?? string.Empty).Trim();
                if (value.Length == 0) continue;   // "required" is reported by CafFieldValidator

                var options = await GetOptionsAsync(f.Lookup!);
                var hit = options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));

                if (hit == null) errors[f.Name] = $"{labelOf(f)}: please choose a value from the list.";
                else posted[f.Name] = hit.Value;   // store the table's exact spelling
            }

            return errors;
        }

        private async Task<IReadOnlyList<CafOption>> ReadTableAsync(CafLookups.Def def)
        {
            var conn = (SqlConnection)_context.Database.GetDbConnection();
            var weOpenedIt = conn.State != ConnectionState.Open;
            if (weOpenedIt) await conn.OpenAsync();

            try
            {
                // Identifiers come from the fixed CafLookups.Definitions, never from user input.
                var sql = $"SELECT CAST([{def.ValueColumn}] AS nvarchar(250)) AS V, CAST([{def.LabelColumn}] AS nvarchar(250)) AS L " +
                          $"FROM dbo.[{def.Table}] " +
                          $"WHERE [{def.ValueColumn}] IS NOT NULL AND LTRIM(RTRIM(CAST([{def.ValueColumn}] AS nvarchar(250)))) <> N'' " +
                          $"ORDER BY [{def.OrderBy}]";

                var list = new List<CafOption>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                using var cmd = new SqlCommand(sql, conn);
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var value = reader.GetString(0).Trim();
                    var label = reader.IsDBNull(1) ? value : reader.GetString(1).Trim();
                    if (label.Length == 0) label = value;
                    if (seen.Add(value)) list.Add(new CafOption { Value = value, Label = label });
                }

                return list;
            }
            finally
            {
                if (weOpenedIt) conn.Close();
            }
        }
    }
}

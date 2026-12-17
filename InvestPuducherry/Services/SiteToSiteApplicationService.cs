using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;

namespace InvestPuducherry.Services
{
    /// <summary>A status reply from a department, after its token was verified: appno / service / regno / status / remarks.</summary>
    public record SiteToSiteReplyMessage(long AppNo, int Service, long RegNo, string Status, string Remarks);

    public class SiteToSiteReplyResult
    {
        public bool Success { get; init; }
        public int HttpStatus { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;

        public static SiteToSiteReplyResult Ok(string message, bool alreadyRecorded = false) => new()
        {
            Success = true,
            HttpStatus = 200,
            Code = alreadyRecorded ? "ALREADY_RECORDED" : "OK",
            Message = message
        };

        public static SiteToSiteReplyResult Fail(int httpStatus, string code, string message) => new()
        {
            Success = false,
            HttpStatus = httpStatus,
            Code = code,
            Message = message
        };
    }

    public class SiteToSiteApplicationService : ISiteToSiteApplicationService
    {
        /// <summary>Written to allserviceapplication.apptype: separates our rows from every other service's rows.</summary>
        public const string OriginMarker = "S2S";

        private const int MaxAttempts = 5;

        private readonly PortalCatalogDbContext _db;
        private readonly ILogger<SiteToSiteApplicationService> _logger;

        public SiteToSiteApplicationService(PortalCatalogDbContext db, ILogger<SiteToSiteApplicationService> logger)
        {
            _db = db;
            _logger = logger;
        }

        // =====================================================================================
        // Launch: the applicant clicked a Site to Site card
        // =====================================================================================

        public async Task<long> GetOrCreateApplicationAsync(ApplicationUser user, int serviceId, short? deptCode, string? remoteIp)
        {
            decimal registrationId = user.UserId;

            // Statuses marked "final" in PortalStatusMap end an application; anything else (including no status yet) is still open.
            var finalCodes = await _db.PortalStatusMaps.AsNoTracking()
                .Where(s => s.IsFinal)
                .Select(s => s.StatusCode)
                .ToListAsync();

            var open = await _db.AllServiceApplications
                .Where(a => a.AppType == OriginMarker
                            && a.RegistrationId == registrationId
                            && a.ServiceId == serviceId
                            && (a.Status == null || !finalCodes.Contains(a.Status)))
                .OrderByDescending(a => a.AppCode)
                .FirstOrDefaultAsync();

            if (open != null)
            {
                var existingNo = (long)open.AppCode;
                _db.ChangeTracker.Clear();
                await LogAsync(existingNo, serviceId, user.UserId, "Launch", open.Status, "Re-opened the existing application", null, remoteIp, null);
                return existingNo;
            }

            var name = string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName!;

            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                var appCode = await NextApplicationNumberAsync();

                var app = new AllServiceApplication
                {
                    AppCode = appCode,
                    ServiceId = serviceId,
                    DeptCode = deptCode,
                    RegistrationId = registrationId,
                    AppliedOn = DateTime.Today,
                    ApplicantName = Cut(name, 200),
                    AppType = OriginMarker,
                    Status = null          // nothing has been reported by the department yet
                };
                _db.AllServiceApplications.Add(app);

                try
                {
                    await _db.SaveChangesAsync();
                }
                catch (DbUpdateException ex) when (IsDuplicateKey(ex) && attempt < MaxAttempts)
                {
                    // that number was already taken by someone else - take the next one
                    _db.Entry(app).State = EntityState.Detached;
                    continue;
                }

                _db.ChangeTracker.Clear();
                await LogAsync(appCode, serviceId, user.UserId, "Launch", null, "New application created", null, remoteIp, null);
                return appCode;
            }

            throw new InvalidOperationException("Could not allocate an application number.");
        }

        // NEXT VALUE FOR cannot sit inside a sub-query, and EF Core always wraps SqlQuery<T> in one, so this goes
        // straight to the database with a plain command instead.
        private async Task<long> NextApplicationNumberAsync()
        {
            var connection = _db.Database.GetDbConnection();
            var wasClosed = connection.State != ConnectionState.Open;
            if (wasClosed) await connection.OpenAsync();
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT NEXT VALUE FOR dbo.ApplicationNumberSequence";
                var value = await command.ExecuteScalarAsync();
                return Convert.ToInt64(value, CultureInfo.InvariantCulture);   // works whether the sequence is int, bigint or numeric
            }
            finally
            {
                if (wasClosed) await connection.CloseAsync();
            }
        }

        // =====================================================================================
        // Reply: the department tells us where the application stands
        // =====================================================================================

        public async Task<SiteToSiteReplyResult> ApplyReplyAsync(SiteToSiteReplyMessage m, string partnerId, string? remoteIp)
        {
            if (m.Status.Length != 1 || char.IsWhiteSpace(m.Status[0]))
                return await RejectAsync(m, partnerId, remoteIp, 400, "BAD_STATUS", "status must be exactly one character.");
            if (m.Remarks.Length > 400)
                return await RejectAsync(m, partnerId, remoteIp, 400, "REMARKS_TOO_LONG", "remarks must be at most 400 characters.");

            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                _db.ChangeTracker.Clear();

                decimal appNo = m.AppNo;

                var app = await _db.AllServiceApplications
                    .FirstOrDefaultAsync(a => a.AppCode == appNo && a.AppType == OriginMarker);
                if (app == null)
                    return await RejectAsync(m, partnerId, remoteIp, 404, "APP_NOT_FOUND", "No Site to Site application with this appno.");

                // the reply must describe THIS application...
                if (app.ServiceId != m.Service)
                    return await RejectAsync(m, partnerId, remoteIp, 422, "SERVICE_MISMATCH", "service does not match the application.");
                if (app.RegistrationId != (decimal)m.RegNo)
                    return await RejectAsync(m, partnerId, remoteIp, 422, "REGNO_MISMATCH", "regno does not match the application.");

                // ...and the sender must be the department that owns that service
                var owner = await _db.PortalServiceConfigs.AsNoTracking()
                    .Where(c => c.ServiceId == m.Service && c.Section == "SiteToSite" && c.IsActive)
                    .Select(c => c.SsoAudience)
                    .FirstOrDefaultAsync();
                if (string.IsNullOrWhiteSpace(owner) || !string.Equals(owner, partnerId, StringComparison.OrdinalIgnoreCase))
                    return await RejectAsync(m, partnerId, remoteIp, 403, "NOT_YOUR_SERVICE", "This service does not belong to the sender.");

                // the same update sent twice (a retry) is accepted but recorded once
                var last = await _db.AllServiceApplicationTransactions.AsNoTracking()
                    .Where(t => t.AppCode == appNo)
                    .OrderByDescending(t => t.Serial)
                    .FirstOrDefaultAsync();
                if (last != null && last.TransStatusId == m.Status && (last.Remarks ?? string.Empty) == m.Remarks)
                    return SiteToSiteReplyResult.Ok("This status was already recorded.", alreadyRecorded: true);

                await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                try
                {
                    // "serial" has no identity: next = highest + 1, under a range lock so two updates cannot take the same number
                    var maxSerial = await _db.AllServiceApplicationTransactions.MaxAsync(t => (decimal?)t.Serial) ?? 0m;
                    var now = DateTime.Now;

                    _db.AllServiceApplicationTransactions.Add(new AllServiceApplicationTransaction
                    {
                        Serial = maxSerial + 1,
                        AppCode = app.AppCode,
                        TransStatusId = m.Status,
                        Remarks = m.Remarks,
                        DeptUpdateDt = now,
                        UpdatedBy = Cut(partnerId, 50),
                        UpdatedOn = now.Date
                    });
                    app.Status = m.Status;

                    _db.PortalSiteToSiteLogs.Add(new PortalSiteToSiteLog
                    {
                        AppCode = app.AppCode,
                        ServiceId = m.Service,
                        UserId = (int?)app.RegistrationId,
                        EventType = "StatusUpdate",
                        StatusCode = m.Status,
                        Remarks = Cut(m.Remarks, 500),
                        PartnerId = Cut(partnerId, 100),
                        RemoteIp = Cut(remoteIp, 45)
                    });

                    await _db.SaveChangesAsync();
                    await tx.CommitAsync();
                    return SiteToSiteReplyResult.Ok("Status recorded.");
                }
                catch (Exception ex) when (IsDuplicateKey(ex) || IsDeadlock(ex))
                {
                    await tx.RollbackAsync();
                    _logger.LogWarning(ex, "Site to Site status update for {AppNo} hit a conflict (attempt {Attempt}).", m.AppNo, attempt);
                }
            }

            return SiteToSiteReplyResult.Fail(503, "BUSY", "The status could not be saved right now. Please send it again.");
        }

        private async Task<SiteToSiteReplyResult> RejectAsync(SiteToSiteReplyMessage m, string partnerId, string? ip, int http, string code, string message)
        {
            _db.ChangeTracker.Clear();
            await LogAsync(m.AppNo, m.Service, null, "Rejected", m.Status, Cut(m.Remarks, 500), partnerId, ip, $"{code}: {message}");
            return SiteToSiteReplyResult.Fail(http, code, message);
        }

        // =====================================================================================
        // Reading, for the applicant's pages
        // =====================================================================================

        public async Task<List<SiteToSiteApplicationVm>> GetUserApplicationsAsync(int userId, IEnumerable<int>? onlyServiceIds = null)
        {
            decimal registrationId = userId;

            var apps = await _db.AllServiceApplications.AsNoTracking()
                .Where(a => a.AppType == OriginMarker && a.RegistrationId == registrationId)
                .OrderByDescending(a => a.AppCode)
                .ToListAsync();

            if (onlyServiceIds != null)
            {
                var wanted = onlyServiceIds.ToHashSet();
                apps = apps.Where(a => a.ServiceId.HasValue && wanted.Contains(a.ServiceId.Value)).ToList();
            }
            if (apps.Count == 0) return new List<SiteToSiteApplicationVm>();

            var serviceIds = apps.Where(a => a.ServiceId.HasValue).Select(a => a.ServiceId!.Value).Distinct().ToList();

            var masters = await _db.EodbServices.AsNoTracking()
                .Where(s => serviceIds.Contains(s.ServiceId))
                .ToDictionaryAsync(s => s.ServiceId);
            var configs = await _db.PortalServiceConfigs.AsNoTracking()
                .Where(c => serviceIds.Contains(c.ServiceId))
                .ToDictionaryAsync(c => c.ServiceId);

            var deptCodes = configs.Values.Where(c => c.DeptCode.HasValue).Select(c => (short)c.DeptCode!.Value).Distinct().ToList();
            var departments = await _db.EodbDepartments.AsNoTracking()
                .Where(d => deptCodes.Contains(d.DeptCode))
                .ToDictionaryAsync(d => d.DeptCode, d => d.DeptName);

            var statusMap = await _db.PortalStatusMaps.AsNoTracking()
                .ToDictionaryAsync(s => s.StatusCode.Trim(), StringComparer.OrdinalIgnoreCase);

            var appCodes = apps.Select(a => a.AppCode).ToList();
            var transactions = await _db.AllServiceApplicationTransactions.AsNoTracking()
                .Where(t => t.AppCode != null && appCodes.Contains(t.AppCode.Value))
                .ToListAsync();
            var historyByApp = transactions
                .GroupBy(t => t.AppCode!.Value)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.Serial).ToList());

            var rows = new List<SiteToSiteApplicationVm>();
            foreach (var a in apps)
            {
                masters.TryGetValue(a.ServiceId ?? 0, out var master);
                configs.TryGetValue(a.ServiceId ?? 0, out var cfg);

                var title = !string.IsNullOrWhiteSpace(cfg?.Title)
                    ? cfg!.Title!.Trim()
                    : Regex.Replace(master?.ServiceDesc ?? string.Empty, @"\s+", " ").Trim();
                if (title.Length == 0) title = $"Service {a.ServiceId}";

                string? department = null;
                if (cfg?.DeptCode != null && departments.TryGetValue((short)cfg.DeptCode.Value, out var deptName))
                    department = deptName?.Trim();

                var (label, tone, isFinal) = Describe(a.Status, statusMap);

                historyByApp.TryGetValue(a.AppCode, out var txs);
                var history = (txs ?? new List<AllServiceApplicationTransaction>())
                    .Select(t =>
                    {
                        var d = Describe(t.TransStatusId, statusMap);
                        return new SiteToSiteHistoryItem { When = t.DeptUpdateDt, Label = d.Label, Tone = d.Tone, Remarks = t.Remarks };
                    })
                    .ToList();

                rows.Add(new SiteToSiteApplicationVm
                {
                    AppCode = (long)a.AppCode,
                    ServiceId = a.ServiceId,
                    Title = title,
                    Department = department,
                    AppliedOn = a.AppliedOn,
                    StatusCode = a.Status,
                    StatusLabel = label,
                    Tone = tone,
                    IsFinal = isFinal,
                    Remarks = txs?.FirstOrDefault()?.Remarks,
                    LastUpdated = txs?.FirstOrDefault()?.DeptUpdateDt,
                    History = history
                });
            }
            return rows;
        }

        // no status yet = launched; a code missing from PortalStatusMap is still shown, as "Status X"
        private static (string Label, string Tone, bool IsFinal) Describe(string? code, IDictionary<string, PortalStatusMap> map)
        {
            if (string.IsNullOrWhiteSpace(code)) return ("Launched - awaiting the department", "neutral", false);
            var key = code.Trim();
            return map.TryGetValue(key, out var m) ? (m.Label, m.Tone, m.IsFinal) : ($"Status {key}", "info", false);
        }

        // =====================================================================================
        // helpers
        // =====================================================================================

        private async Task LogAsync(decimal? appCode, int? serviceId, int? userId, string eventType, string? status,
            string? remarks, string? partnerId, string? ip, string? detail)
        {
            try
            {
                _db.PortalSiteToSiteLogs.Add(new PortalSiteToSiteLog
                {
                    AppCode = appCode,
                    ServiceId = serviceId,
                    UserId = userId,
                    EventType = eventType,
                    StatusCode = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
                    Remarks = Cut(remarks, 500),
                    PartnerId = Cut(partnerId, 100),
                    RemoteIp = Cut(ip, 45),
                    Detail = Cut(detail, 500)
                });
                await _db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                // the audit row must never break the real work
                _logger.LogWarning(ex, "Could not write the Site to Site audit log ({EventType}).", eventType);
                _db.ChangeTracker.Clear();
            }
        }

        private static string? Cut(string? value, int max) =>
            value == null ? null : (value.Length <= max ? value : value[..max]);

        private static bool IsDuplicateKey(Exception ex) => HasSqlError(ex, 2627, 2601);
        private static bool IsDeadlock(Exception ex) => HasSqlError(ex, 1205);

        private static bool HasSqlError(Exception ex, params int[] numbers)
        {
            for (Exception? e = ex; e != null; e = e.InnerException)
                if (e is SqlException s && numbers.Contains(s.Number)) return true;
            return false;
        }
    }
}
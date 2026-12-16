using InvestPuducherry.Models;
using InvestPuducherry.Services;

namespace InvestPuducherry.Interfaces
{
    /// <summary>
    /// Site to Site applications: creates the application when an applicant opens another department's portal,
    /// applies the status the department sends back, and reads the applications for the applicant's pages.
    /// </summary>
    public interface ISiteToSiteApplicationService
    {
        /// <summary>
        /// The application number (appcode) to send in the token. Re-opens the applicant's current application for
        /// this service while the department has not finished it; otherwise creates a new one.
        /// </summary>
        Task<long> GetOrCreateApplicationAsync(ApplicationUser user, int serviceId, short? deptCode, string? remoteIp);

        /// <summary>Validates and saves a status reply from a department (already authenticated as partnerId).</summary>
        Task<SiteToSiteReplyResult> ApplyReplyAsync(SiteToSiteReplyMessage message, string partnerId, string? remoteIp);

        /// <summary>The applicant's Site to Site applications, newest first. onlyServiceIds = limit to those services.</summary>
        Task<List<SiteToSiteApplicationVm>> GetUserApplicationsAsync(int userId, IEnumerable<int>? onlyServiceIds = null);
    }
}

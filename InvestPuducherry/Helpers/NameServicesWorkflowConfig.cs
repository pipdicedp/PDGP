namespace InvestPuducherry.Helpers
{
    /// <summary>
    /// Shared workflow settings for the four name services:
    ///   - Name Availability of Societies
    ///   - Name Availability of Firms
    ///   - Name Change of Society
    ///   - Name Change of Firms
    ///
    /// All four plug into the shared Officer Workflow Engine
    /// (Initial Scrutiny -&gt; Verification -&gt; Inspection -&gt; Approval) and are
    /// worked ONLY by the four "Society Registration" stage officers created by
    /// Database/SocietyAdmin_Tables.sql:
    ///   SOCDEO (DEO), SOCMANAGER (Manager),
    ///   SOCINSPECTION (Inspection Officer), SOCGM (GM)
    /// all with password "Society@123". No separate name-service admin accounts.
    /// </summary>
    public static class NameServicesWorkflowConfig
    {
        public const string Department = "Society Registration";

        public const string NameAvailabilitySocietyServiceType = "Name Availability of Society";
        public const string NameAvailabilityFirmServiceType = "Name Availability of Firms";
        public const string NameChangeSocietyServiceType = "Name Change of Society";
        public const string NameChangeFirmServiceType = "Name Change of Firms";

        public static bool IsSocietyDepartment(string? department) =>
            string.Equals(department, Department, StringComparison.OrdinalIgnoreCase);

        /// <summary>Only the four Society Registration stage designations may work these services.</summary>
        public static bool IsAuthorizedDesignation(string? designation) =>
            IsSocietyStageDesignation(designation);

        public static bool IsSocietyStageDesignation(string? designation) =>
            string.Equals(designation, "DEO", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "Manager", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "Inspection Officer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "GM", StringComparison.OrdinalIgnoreCase);
    }
}

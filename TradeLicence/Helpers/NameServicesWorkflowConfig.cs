namespace TradeLicence.Helpers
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
    /// worked by the same "Society Registration" stage officers created by
    /// Database/SocietyAdmin_Tables.sql. Admin designations can also review
    /// them directly (Fire NOC-style admin override).
    /// </summary>
    public static class NameServicesWorkflowConfig
    {
        public const string Department = "Society Registration";

        public const string NameAvailabilitySocietyServiceType = "Name Availability of Society";
        public const string NameAvailabilityFirmServiceType = "Name Availability of Firms";
        public const string NameChangeSocietyServiceType = "Name Change of Society";
        public const string NameChangeFirmServiceType = "Name Change of Firms";

        public const string NameAvailabilityAdminDesignation = "Name Availability Admin";
        public const string NameChangeAdminDesignation = "Name Change Admin";
        public const string AdminDesignation = "Admin";

        public static bool IsSocietyDepartment(string? department) =>
            string.Equals(department, Department, StringComparison.OrdinalIgnoreCase);

        /// <summary>Designations allowed to work the four name services.</summary>
        public static bool IsAuthorizedDesignation(string? designation) =>
            IsSocietyStageDesignation(designation)
            || string.Equals(designation, NameAvailabilityAdminDesignation, StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, NameChangeAdminDesignation, StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, AdminDesignation, StringComparison.OrdinalIgnoreCase);

        /// <summary>Dedicated name-service administrator accounts.</summary>
        public static bool IsNameServiceAdminDesignation(string? designation) =>
            string.Equals(designation, NameAvailabilityAdminDesignation, StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, NameChangeAdminDesignation, StringComparison.OrdinalIgnoreCase);

        /// <summary>Stage-less administrators may approve/reject from any stage.</summary>
        public static bool IsAdminOverride(string? designation) =>
            IsNameServiceAdminDesignation(designation)
            || string.Equals(designation, AdminDesignation, StringComparison.OrdinalIgnoreCase);

        public static bool IsSocietyStageDesignation(string? designation) =>
            string.Equals(designation, "DEO", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "Manager", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "Inspection Officer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "GM", StringComparison.OrdinalIgnoreCase);
    }
}

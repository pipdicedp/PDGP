namespace TradeLicence.Helpers
{
    /// <summary>
    /// Fixed settings for the CAF officer workflow. Edit here, not in the controllers.
    /// </summary>
    public static class CafWorkflowConfig
    {
        /// <summary>
        /// The Officers.Department value of the Industry department officers who review
        /// submitted CAFs and forward them. Must match the Officers table exactly.
        /// </summary>
        public const string IndustryDepartment = "Industry";

        /// <summary>
        /// ServiceType used in WorkflowHistories / WorkflowPayments / WorkflowSupportingDocuments
        /// for CAF department workflows. CafDepartmentApplications.Id is unique across all
        /// departments, so one service type is enough.
        /// </summary>
        public const string ServiceType = "CAF";

        /// <summary>Department name for the Puducherry Planning Authority NOC (Drugs/CAF certificates).</summary>
        public const string PlanningAuthorityDepartment = "Puducherry Planning Authority";

        /// <summary>Department name for the Revenue and Disaster Management NOC.</summary>
        public const string RevenueDepartment = "Revenue";

        /// <summary>Department name for the Town &amp; Country Planning NOC.</summary>
        public const string TownAndCountryPlanningDepartment = "Town & Country Planning";
    }
}

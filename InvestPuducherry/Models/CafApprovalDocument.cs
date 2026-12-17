using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using InvestPuducherry.Helpers;

namespace InvestPuducherry.Models
{
    /// <summary>
    /// The approval letter of ONE department for ONE forwarded CAF, in the form the GM left it:
    /// BlocksJson is a list of <see cref="ApprovalBlock"/>. A row is created the first time the GM saves an
    /// edit, or — if he never opens the document — when he approves (a snapshot of the generated letter).
    /// The applicant's PDF is always rendered from this row once it exists. One row per CafDepartmentApplication.
    /// </summary>
    public class CafApprovalDocument
    {
        public int Id { get; set; }

        /// <summary>CafDepartmentApplications.Id (unique — one letter per forwarded CAF).</summary>
        public int CafDepartmentApplicationId { get; set; }

        [Required, StringLength(150)]
        public string Department { get; set; } = string.Empty;

        /// <summary>JSON list of ApprovalBlock.</summary>
        [Required]
        public string BlocksJson { get; set; } = "[]";

        /// <summary>True once an officer saved changes in the editor (false = untouched generated letter).</summary>
        public bool IsEdited { get; set; }

        public int? LastEditedByOfficerId { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
        public DateTime? LastEditedDate { get; set; }
    }

    /// <summary>Body of the editor's Save request.</summary>
    public class ApprovalDocumentSaveRequest
    {
        public List<ApprovalBlock>? Blocks { get; set; }
    }

    /// <summary>
    /// Same idea as <see cref="CafApprovalDocument"/>, for the online services that are not part of the CAF
    /// (Trade Licence, Water Connection): one row per (ServiceType, ApplicationId).
    /// </summary>
    public class ServiceApprovalDocument
    {
        public int Id { get; set; }

        /// <summary>"TradeLicence" or "Water".</summary>
        [Required, StringLength(50)]
        public string ServiceType { get; set; } = string.Empty;

        public int ApplicationId { get; set; }

        [Required]
        public string BlocksJson { get; set; } = "[]";

        public bool IsEdited { get; set; }
        public int? LastEditedByOfficerId { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
        public DateTime? LastEditedDate { get; set; }
    }

    /// <summary>"View Approval Document" page (shared by the CAF departments and the online services).</summary>
    public class ApprovalDocumentVm
    {
        public int ApplicationId { get; set; }
        /// <summary>Page title, e.g. "Town &amp; Country Planning" or "Trade Licence".</summary>
        public string Heading { get; set; } = string.Empty;
        /// <summary>Line under the title, e.g. unit name and reference number.</summary>
        public string Subheading { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string CurrentStage { get; set; } = string.Empty;
        public List<ApprovalBlock> Blocks { get; set; } = new();
        public bool CanEdit { get; set; }
        public bool IsEdited { get; set; }
        public string? LastEditedBy { get; set; }
        public DateTime? LastEditedDate { get; set; }
    }
}

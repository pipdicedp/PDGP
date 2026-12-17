using System.ComponentModel.DataAnnotations;
using InvestPuducherry.Models;
using WaterConnection.Models.Masters;

namespace WaterConnection.Models
{
    // Maps to dbo.WaterConnectionApplication
    public class WaterConnectionApplication : IWorkflowApplication
    {
        [Key]
        public int ApplicationId { get; set; }

        public int Id => ApplicationId;

        // Owning user (Users.UserId). Nullable because older/legacy rows may not
        // have one, but every new application (draft or submitted) always sets it
        // from the logged-in user's claim -- see WaterConnectionController.
        public int? UserId { get; set; }

        // Applicant Details
        [Required]
        [StringLength(150)]
        public string Name { get; set; } = string.Empty;

        [StringLength(150)]
        public string? PowerOfAttorney { get; set; }

        [StringLength(150)]
        public string? FatherName { get; set; }

        [Required]
        [StringLength(15)]
        public string PhoneNumber { get; set; } = string.Empty;

        [StringLength(150)]
        public string? Email { get; set; }

        [StringLength(150)]
        public string? SpouseName { get; set; }

        // Communication Address
        [StringLength(50)]
        public string? CommDoorNo { get; set; }

        [StringLength(200)]
        public string? CommAddress1 { get; set; }

        [StringLength(200)]
        public string? CommAddress2 { get; set; }

        [StringLength(100)]
        public string? CommCity { get; set; }

        // Connection Address
        [StringLength(50)]
        public string? ConnDoorNo { get; set; }

        [StringLength(200)]
        public string? ConnAddress1 { get; set; }

        [StringLength(200)]
        public string? ConnAddress2 { get; set; }

        [StringLength(100)]
        public string? ConnCity { get; set; }

        // Master-backed lookups (foreign keys in the new schema).
        // All nullable at the entity/DB level -- required only for a real
        // "Submitted" application; a Draft row can legitimately have any of
        // these unset because the user hasn't reached that part of the form yet.
        public int? PurposeCode { get; set; }
        public PurposeMaster? Purpose { get; set; }

        public int? DeptCode { get; set; }
        public DepartmentMaster? Department { get; set; }

        public int? SectionCode { get; set; }
        public SectionMaster? Section { get; set; }

        public int? ContractorCode { get; set; }
        public ContractorMaster? Contractor { get; set; }

        public int? AreaCode { get; set; }
        public AreaMaster? Area { get; set; }

        public int? NaVerifyCode { get; set; }
        public NameAddressVerificationMaster? NameAddressVerification { get; set; }

        public int? OwnFileCode { get; set; }
        public OwnershipVerificationMaster? OwnershipVerification { get; set; }

        public DateTime ApplicationDate { get; set; } = DateTime.Now;

        // "Draft" while the user is still filling the form and clicks "Save Application",
        // "Submitted" once they click "Submit Application" with everything complete.
        [Required]
        [StringLength(30)]
        public string Status { get; set; } = "Draft";

        // ---------------- Officer workflow (added for the shared WorkflowEngineService) ----------------
        // Same 4-stage pattern as TradeLicenceApplication — see OfficerWorkflow.cs.
        // Stays "Initial Scrutiny" (unassigned) right after citizen submission.
        [StringLength(50)]
        public string CurrentStage { get; set; } = "Initial Scrutiny";

        // Null = not yet picked up by anyone at CurrentStage's designation.
        public int? AssignedOfficerId { get; set; }

        // "NotRequested" / "Pending" / "Paid" — mirrors TradeLicenceApplication.PaymentStatus.
        [StringLength(20)]
        public string PaymentStatus { get; set; } = "NotRequested";

        [StringLength(1000)]
        public string? OfficerRemarks { get; set; }

        public DateTime? ModifiedDate { get; set; }

        public ICollection<ApplicationDocument>? Documents { get; set; }
    }
}

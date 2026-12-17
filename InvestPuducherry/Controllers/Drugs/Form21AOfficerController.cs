using InvestPuducherry.Data;
using InvestPuducherry.Models.Drugs;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    public class Form21AOfficerController : DrugLicenceOfficerControllerBase<Form21AApplication>
    {
        public Form21AOfficerController(DrugsApplicationDbContext ctx, ApplicationDbContext shared, IFileEncryptionService encryption)
            : base(DrugLicenceConfig.Form21A, ctx, shared, encryption) { }
    }
}

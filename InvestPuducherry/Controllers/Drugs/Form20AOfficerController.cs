using InvestPuducherry.Data;
using InvestPuducherry.Models.Drugs;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    public class Form20AOfficerController : DrugLicenceOfficerControllerBase<Form20AApplication>
    {
        public Form20AOfficerController(DrugsApplicationDbContext ctx, ApplicationDbContext shared, IFileEncryptionService encryption)
            : base(DrugLicenceConfig.Form20A, ctx, shared, encryption) { }
    }
}

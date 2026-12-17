using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;
using static InvestPuducherry.Models.TradeLicenceApplication;

namespace InvestPuducherry.Services
{
    public class TradeLicenceService : ITradeLicenceService
    {
        private readonly ITradeLicenceRepository _repo;
        private readonly IFileEncryptionService _encryption;

        public TradeLicenceService(ITradeLicenceRepository repo, IFileEncryptionService encryption)
        {
            _repo = repo;
            _encryption = encryption;
        }

        public async Task SaveDraftAsync(TradeLicenceApplication model, List<int>? selectedDocuments)
        {
            model.Status = "Draft";

            bool isNewApplication = model.ApplicationId == 0;

            if (isNewApplication)
            {
                model.CreatedDate = DateTime.UtcNow;
            }
            else
            {
                model.ModifiedDate = DateTime.UtcNow;
            }

            if (string.IsNullOrEmpty(model.ApplicationNumber))
            {
                model.ApplicationNumber = await GenerateApplicationNumberAsync();   // <-- was the hardcoded TL/GUID line
            }

            await _repo.AddApplicationAsync(model);

            if (selectedDocuments != null)
            {
                foreach (var docId in selectedDocuments)
                {
                    var doc = new ApplicationDocument { DocumentItemId = docId };

                    // New application: ID isn't known yet until SaveChanges runs the
                    // INSERT, so set the navigation and let EF fix up the FK afterward.
                    // Existing application: ID is already known — assign it directly
                    // instead of referencing `model`, which avoids attaching a second
                    // tracked instance for the same key (AddApplicationAsync already
                    // tracks the existing row separately when updating a draft).
                    if (isNewApplication)
                    {
                        doc.Application = model;
                    }
                    else
                    {
                        doc.ApplicationId = model.ApplicationId;
                    }

                    await _repo.AddApplicationDocumentAsync(doc);
                }
            }

            await _repo.SaveChangesAsync();
        }


        public async Task SubmitApplicationAsync(TradeLicenceApplication model, List<int>? selectedDocuments)
        {
            model.Status = "Submitted";

            bool isNewApplication = model.ApplicationId == 0;

            if (isNewApplication)
            {
                model.CreatedDate = DateTime.UtcNow;
            }
            else
            {
                model.ModifiedDate = DateTime.UtcNow;
            }

            // SubmittedDate is set here only — this is the one place Status
            // actually becomes "Submitted", so it's the true "citizen hit
            // Submit" timestamp (CreatedDate is set earlier, at first Draft save).
            model.SubmittedDate = DateTime.UtcNow;

            if (string.IsNullOrEmpty(model.ApplicationNumber))
            {
                model.ApplicationNumber = await GenerateApplicationNumberAsync();
            }

            await _repo.AddApplicationAsync(model);

            if (selectedDocuments != null)
            {
                foreach (var docId in selectedDocuments)
                {
                    var doc = new ApplicationDocument { DocumentItemId = docId };

                    if (isNewApplication)
                    {
                        doc.Application = model;
                    }
                    else
                    {
                        doc.ApplicationId = model.ApplicationId;
                    }

                    await _repo.AddApplicationDocumentAsync(doc);
                }
            }

            await _repo.SaveChangesAsync();
        }

        public async Task<TradeLicenceApplication?> GetApplicationAsync(int id)
        {
            return await _repo.GetApplicationWithDocumentsAsync(id);
        }

        // ---------------- Partners (Step 2) ----------------

        public async Task<List<TradeLicencePartner>> GetPartnersAsync(int applicationId)
        {
            return await _repo.GetPartnersAsync(applicationId);
        }

        public async Task<TradeLicencePartner> AddPartnerAsync(int applicationId, string partnerName, string designation, string address)
        {
            var partner = new TradeLicencePartner
            {
                ApplicationId = applicationId,
                PartnerName = partnerName.Trim(),
                Designation = designation.Trim(),
                Address = address.Trim()
            };
            await _repo.AddPartnerAsync(partner);
            await _repo.SaveChangesAsync();
            return partner;
        }

        public async Task<bool> DeletePartnerAsync(int partnerId)
        {
            var partner = await _repo.GetPartnerAsync(partnerId);
            if (partner == null) return false;
            _repo.RemovePartner(partner);
            await _repo.SaveChangesAsync();
            return true;
        }
        public async Task<bool> UpdateCurrentStepAsync(int applicationId, int step)
        {
            var result = await _repo.UpdateCurrentStepAsync(applicationId, step);
            if (result)
            {
                await _repo.SaveChangesAsync();
            }
            return result;
        }

        public async Task<TradeLicenceMachinery> AddMachineryAsync(int applicationId, string machineryName, int quantity, decimal horsePower)
        {
            var machinery = new TradeLicenceMachinery
            {
                ApplicationId = applicationId,
                MachineryName = machineryName.Trim(),
                Quantity = quantity,
                HorsePower = horsePower
            };
            await _repo.AddMachineryAsync(machinery);
            await _repo.SaveChangesAsync();
            return machinery;
        }

        // ---------------- Photographs (Step 4) ----------------

        public async Task SavePhotographsAsync(int applicationId, byte[]? applicantPhotoBytes, string? applicantPhotoContentType, byte[]? partnerPhotoBytes, string? partnerPhotoContentType)
        {
            var photo = await _repo.GetPhotographByApplicationIdAsync(applicationId);
            if (photo == null)
            {
                photo = new TradeLicencePhotograph { ApplicationId = applicationId };
                await _repo.AddPhotographAsync(photo);
            }

            if (applicantPhotoBytes != null)
            {
                var (cipher, iv) = _encryption.Encrypt(applicantPhotoBytes);
                photo.ApplicantPhotoData = cipher;
                photo.ApplicantPhotoIV = iv;
                photo.ApplicantPhotoContentType = applicantPhotoContentType;
            }

            if (partnerPhotoBytes != null)
            {
                var (cipher, iv) = _encryption.Encrypt(partnerPhotoBytes);
                photo.PartnerPhotoData = cipher;
                photo.PartnerPhotoIV = iv;
                photo.PartnerPhotoContentType = partnerPhotoContentType;
            }

            photo.UploadedDate = DateTime.UtcNow;

            await _repo.SaveChangesAsync();
        }

        public async Task<(byte[] Bytes, string ContentType)?> GetDecryptedApplicantPhotoAsync(int applicationId)
        {
            var photo = await _repo.GetPhotographByApplicationIdAsync(applicationId);
            if (photo?.ApplicantPhotoData == null || photo.ApplicantPhotoIV == null) return null;

            var bytes = _encryption.Decrypt(photo.ApplicantPhotoData, photo.ApplicantPhotoIV);
            return (bytes, photo.ApplicantPhotoContentType ?? "application/octet-stream");
        }

        public async Task<(byte[] Bytes, string ContentType)?> GetDecryptedPartnerPhotoAsync(int applicationId)
        {
            var photo = await _repo.GetPhotographByApplicationIdAsync(applicationId);
            if (photo?.PartnerPhotoData == null || photo.PartnerPhotoIV == null) return null;

            var bytes = _encryption.Decrypt(photo.PartnerPhotoData, photo.PartnerPhotoIV);
            return (bytes, photo.PartnerPhotoContentType ?? "application/octet-stream");
        }

        // ---------------- Documents (Step 5) ----------------

        public async Task<TradeLicenceDocument> SaveDocumentAsync(int applicationId, string documentName, string fileName, byte[] fileBytes, string contentType)
        {
            var (cipher, iv) = _encryption.Encrypt(fileBytes);

            var doc = await _repo.GetDocumentByApplicationAndNameAsync(applicationId, documentName);
            if (doc == null)
            {
                doc = new TradeLicenceDocument
                {
                    ApplicationId = applicationId,
                    DocumentName = documentName
                };
                await _repo.AddDocumentAsync(doc);
            }

            doc.FileName = fileName;
            doc.DocumentData = cipher;
            doc.DocumentIV = iv;
            doc.DocumentContentType = contentType;
            doc.UploadedDate = DateTime.UtcNow;

            await _repo.SaveChangesAsync();
            return doc;
        }

        public async Task<List<TradeLicenceDocument>> GetDocumentsAsync(int applicationId)
        {
            return await _repo.GetDocumentsByApplicationIdAsync(applicationId);
        }

        public async Task<(byte[] Bytes, string ContentType, string FileName)?> GetDecryptedDocumentAsync(int documentId)
        {
            var doc = await _repo.GetDocumentByIdAsync(documentId);
            if (doc?.DocumentData == null || doc.DocumentIV == null) return null;

            var bytes = _encryption.Decrypt(doc.DocumentData, doc.DocumentIV);
            return (bytes, doc.DocumentContentType ?? "application/octet-stream", doc.FileName ?? "document");
        }

        public async Task<bool> DeleteDocumentAsync(int documentId)
        {
            var doc = await _repo.GetDocumentByIdAsync(documentId);
            if (doc == null) return false;

            _repo.RemoveDocument(doc);
            await _repo.SaveChangesAsync();
            return true;
        }

        // ---------------- Shop Establishment Registration (Step 6) ----------------

        public async Task<ShopEstablishmentRegistration> SaveShopEstablishmentAsync(int applicationId, ShopEstablishmentRegistration input)
        {
            var registration = await _repo.GetShopRegistrationByApplicationIdAsync(applicationId);
            if (registration == null)
            {
                registration = new ShopEstablishmentRegistration { ApplicationId = applicationId };
                await _repo.AddShopRegistrationAsync(registration);
            }

            registration.ApplicantName = input.ApplicantName;
            registration.ShopOrEstablishmentName = input.ShopOrEstablishmentName;
            registration.RegistrationPeriod = input.RegistrationPeriod;
            registration.TypeOfEstablishment = input.TypeOfEstablishment;
            registration.MobileNumber = input.MobileNumber;
            registration.EmailId = input.EmailId;

            registration.ShopAddressLine1 = input.ShopAddressLine1;
            registration.ShopAddressLine2 = input.ShopAddressLine2;
            registration.ShopDistrictRegion = input.ShopDistrictRegion;
            registration.ShopCommune = input.ShopCommune;
            registration.ShopPinCode = input.ShopPinCode;

            registration.CommAddressLine1 = input.CommAddressLine1;
            registration.CommAddressLine2 = input.CommAddressLine2;
            registration.CommDistrictRegion = input.CommDistrictRegion;
            registration.CommCommune = input.CommCommune;
            registration.CommPinCode = input.CommPinCode;

            registration.MaxEmployeesProposed = input.MaxEmployeesProposed;
            registration.MaleEmployees = input.MaleEmployees;
            registration.FemaleEmployees = input.FemaleEmployees;
            registration.TransgenderEmployees = input.TransgenderEmployees;
            registration.TotalEmployees = input.TotalEmployees;

            registration.ManagerFullName = input.ManagerFullName;
            registration.ManagerAddressLine1 = input.ManagerAddressLine1;
            registration.ManagerAddressLine2 = input.ManagerAddressLine2;
            registration.ManagerCountry = input.ManagerCountry;
            registration.ManagerState = input.ManagerState;
            registration.ManagerDistrict = input.ManagerDistrict;
            registration.ManagerPostalZipCode = input.ManagerPostalZipCode;
            registration.ManagerMobileNumber = input.ManagerMobileNumber;

            registration.MigrantWorkersDirect = input.MigrantWorkersDirect;
            registration.MigrantWorkersThroughContractor = input.MigrantWorkersThroughContractor;

            registration.DateOfPaymentOfWages = input.DateOfPaymentOfWages;
            registration.AmountPaid = input.AmountPaid;
            registration.GrasReferenceNumber = input.GrasReferenceNumber;
            registration.DateOfPayment = input.DateOfPayment;

            registration.ModifiedDate = DateTime.UtcNow;

            await _repo.SaveChangesAsync();
            return registration;
        }

        public async Task<ShopEstablishmentRegistration?> GetShopEstablishmentAsync(int applicationId)
        {
            return await _repo.GetShopRegistrationByApplicationIdAsync(applicationId);
        }

        public async Task<List<TradeLicenceMachinery>> GetMachineryAsync(int applicationId)
        {
            return await _repo.GetMachineryByApplicationIdAsync(applicationId);
        }

        // ---------------- Employer other than Manager ----------------

        public async Task<List<ShopEmployer>> GetEmployersAsync(int applicationId)
        {
            return await _repo.GetEmployersByApplicationIdAsync(applicationId);
        }

        public async Task<ShopEmployer> AddEmployerAsync(int applicationId, EmployerRowDto input)
        {
            var employer = new ShopEmployer
            {
                ApplicationId = applicationId,
                EmployerType = input.EmployerType,
                EmployerName = input.EmployerName?.Trim(),
                IsMinor = input.IsMinor,
                MobileNumber = input.MobileNumber,
                Email = input.Email,
                ResidentialAddress = input.ResidentialAddress,
                District = input.District,
                PinCode = input.PinCode,
                RcToBeIssued = input.RcToBeIssued
            };
            await _repo.AddEmployerAsync(employer);
            await _repo.SaveChangesAsync();
            return employer;
        }

        public async Task<bool> DeleteEmployerAsync(int employerRowId)
        {
            var employer = await _repo.GetEmployerAsync(employerRowId);
            if (employer == null) return false;
            _repo.RemoveEmployer(employer);
            await _repo.SaveChangesAsync();
            return true;
        }

        // ---------------- Form IX, Part-A ----------------

        public async Task<List<ShopFormIXPartA>> GetFormIXPartAAsync(int applicationId)
        {
            return await _repo.GetFormIXPartAByApplicationIdAsync(applicationId);
        }

        public async Task<ShopFormIXPartA> AddFormIXPartARowAsync(int applicationId, FormIXPartARowDto input)
        {
            var row = new ShopFormIXPartA
            {
                ApplicationId = applicationId,
                EmployeeName = input.EmployeeName?.Trim(),
                Sex = input.Sex,
                FatherHusbandName = input.FatherHusbandName,
                Designation = input.Designation,
                EmployeeNumber = input.EmployeeNumber,
                DateOfEntryIntoService = input.DateOfEntryIntoService,
                PersonCategory = input.PersonCategory,
                Shift = input.Shift,
                TimeOfCommencementOfWork = input.TimeOfCommencementOfWork,
                RestIntervalHours = input.RestIntervalHours,
                TimeWorkEnds = input.TimeWorkEnds,
                WeeklyHoliday = input.WeeklyHoliday
            };
            await _repo.AddFormIXPartARowAsync(row);
            await _repo.SaveChangesAsync();
            return row;
        }

        public async Task<bool> DeleteFormIXPartARowAsync(int partARowId)
        {
            var row = await _repo.GetFormIXPartARowAsync(partARowId);
            if (row == null) return false;
            _repo.RemoveFormIXPartARow(row);
            await _repo.SaveChangesAsync();
            return true;
        }

        // ---------------- Form IX, Part-B ----------------

        public async Task<List<ShopFormIXPartB>> GetFormIXPartBAsync(int applicationId)
        {
            return await _repo.GetFormIXPartBByApplicationIdAsync(applicationId);
        }

        public async Task<ShopFormIXPartB> AddFormIXPartBRowAsync(int applicationId, FormIXPartBRowDto input)
        {
            var row = new ShopFormIXPartB
            {
                ApplicationId = applicationId,
                ClassOfWorkers = input.ClassOfWorkers?.Trim(),
                MaxRateOfWage = input.MaxRateOfWage,
                MinRateOfWage = input.MinRateOfWage
            };
            await _repo.AddFormIXPartBRowAsync(row);
            await _repo.SaveChangesAsync();
            return row;
        }

        public async Task<bool> DeleteFormIXPartBRowAsync(int partBRowId)
        {
            var row = await _repo.GetFormIXPartBRowAsync(partBRowId);
            if (row == null) return false;
            _repo.RemoveFormIXPartBRow(row);
            await _repo.SaveChangesAsync();
            return true;
        }

        // ---------------- Shop Establishment Annexure Documents ----------------
        // Same encrypted-bytes pattern as SaveDocumentAsync (Step 5).

        public async Task<ShopAnnexureDocument> SaveAnnexureDocumentAsync(int applicationId, string documentName, string fileName, byte[] fileBytes, string contentType)
        {
            var (cipher, iv) = _encryption.Encrypt(fileBytes);

            var doc = await _repo.GetAnnexureDocumentByApplicationAndNameAsync(applicationId, documentName);
            if (doc == null)
            {
                doc = new ShopAnnexureDocument
                {
                    ApplicationId = applicationId,
                    DocumentName = documentName
                };
                await _repo.AddAnnexureDocumentAsync(doc);
            }

            doc.FileName = fileName;
            doc.FileData = cipher;
            doc.FileDataIV = iv;
            doc.ContentType = contentType;
            doc.UploadedDate = DateTime.UtcNow;

            await _repo.SaveChangesAsync();
            return doc;
        }

        public async Task<List<ShopAnnexureDocument>> GetAnnexureDocumentsAsync(int applicationId)
        {
            return await _repo.GetAnnexureDocumentsByApplicationIdAsync(applicationId);
        }

        public async Task<(byte[] Bytes, string ContentType, string FileName)?> GetDecryptedAnnexureDocumentAsync(int documentId)
        {
            var doc = await _repo.GetAnnexureDocumentByIdAsync(documentId);
            if (doc?.FileData == null || doc.FileDataIV == null) return null;

            var bytes = _encryption.Decrypt(doc.FileData, doc.FileDataIV);
            return (bytes, doc.ContentType ?? "application/octet-stream", doc.FileName ?? "document");
        }

        public async Task<bool> DeleteAnnexureDocumentAsync(int documentId)
        {
            var doc = await _repo.GetAnnexureDocumentByIdAsync(documentId);
            if (doc == null) return false;

            _repo.RemoveAnnexureDocument(doc);
            await _repo.SaveChangesAsync();
            return true;
        }

        // ---------------- Acknowledgement PDF ----------------

        // ---------------- Application Preview (shared by citizen wizard and officer view) ----------------

        public async Task<ApplicationPreviewViewModel?> GetApplicationPreviewAsync(int applicationId)
        {
            var application = await GetApplicationAsync(applicationId);
            if (application == null) return null;

            var model = new ApplicationPreviewViewModel
            {
                Application = application,
                Partners = await GetPartnersAsync(applicationId),
                Machinery = await GetMachineryAsync(applicationId),
                Documents = await GetDocumentsAsync(applicationId),
                ShopRegistration = application.IsRegistrationForShopsEstablishment
                    ? await GetShopEstablishmentAsync(applicationId)
                    : null,
                Employers = application.IsRegistrationForShopsEstablishment
                    ? await GetEmployersAsync(applicationId)
                    : new List<ShopEmployer>(),
                FormIXPartA = application.IsRegistrationForShopsEstablishment
                    ? await GetFormIXPartAAsync(applicationId)
                    : new List<ShopFormIXPartA>(),
                FormIXPartB = application.IsRegistrationForShopsEstablishment
                    ? await GetFormIXPartBAsync(applicationId)
                    : new List<ShopFormIXPartB>()
            };

            if (application.MunicipalityId.HasValue)
            {
                var municipalities = await GetMunicipalitiesAsync();
                model.MunicipalityName = municipalities.FirstOrDefault(m => m.MunicipalityId == application.MunicipalityId)?.MunicipalityName;
            }
            if (application.WardId.HasValue && application.MunicipalityId.HasValue)
            {
                var wards = await GetWardsAsync(application.MunicipalityId.Value);
                model.WardName = wards.FirstOrDefault(w => w.WardId == application.WardId)?.WardName;
            }
            if (application.AreaId.HasValue && application.WardId.HasValue)
            {
                var areas = await GetAreasAsync(application.WardId.Value);
                model.AreaName = areas.FirstOrDefault(a => a.AreaId == application.AreaId)?.AreaName;
            }
            if (application.StreetId.HasValue && application.AreaId.HasValue)
            {
                var streets = await GetStreetsAsync(application.AreaId.Value);
                model.StreetName = streets.FirstOrDefault(s => s.StreetId == application.StreetId)?.StreetName;
            }

            return model;
        }

        public async Task<byte[]> GenerateAcknowledgementPdfAsync(int applicationId)
        {
            var application = await _repo.GetApplicationWithDocumentsAsync(applicationId)
                ?? throw new InvalidOperationException("Application not found.");

            var partners = await _repo.GetPartnersAsync(applicationId);
            var machinery = await _repo.GetMachineryByApplicationIdAsync(applicationId);
            var documents = await _repo.GetDocumentsByApplicationIdAsync(applicationId);
            var shop = application.IsRegistrationForShopsEstablishment
                ? await _repo.GetShopRegistrationByApplicationIdAsync(applicationId)
                : null;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(30);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Header().Column(col =>
                    {
                        col.Item().AlignCenter().Text("Trade Licence Application — Acknowledgement Slip")
                            .Bold().FontSize(16).FontColor("#1a3a52");
                        col.Item().AlignCenter().Text("Government of Puducherry — Local Administration Department")
                            .FontSize(9).FontColor(Colors.Grey.Darken1);
                        col.Item().PaddingTop(10).LineHorizontal(1).LineColor("#1a3a52");
                    });

                    page.Content().PaddingTop(15).Column(col =>
                    {
                        col.Spacing(12);

                        col.Item().Background("#f5f9fa").Padding(10).Row(row =>
                        {
                            row.RelativeItem(2).Column(c =>
                            {
                                c.Item().Text("Application Number").FontSize(9).FontColor("#5a6b78");
                                c.Item().Text(application.ApplicationNumber ?? "-").FontSize(12).SemiBold();
                            });

                            row.RelativeItem(2).Column(c =>
                            {
                                c.Item().Text("Submitted Date").FontSize(9).FontColor("#5a6b78");
                                c.Item().Text(application.SubmittedDate.HasValue
                                    ? application.SubmittedDate.Value.ToString("dd-MM-yyyy hh:mm tt")
                                    : "-").FontSize(12).SemiBold();
                            });

                            row.ConstantItem(100).AlignRight().AlignMiddle().Background("#1a7f4b")
                                .PaddingVertical(4).PaddingHorizontal(10)
                                .Text(application.Status).FontColor("#ffffff").FontSize(10).SemiBold();
                        });

                        col.Item().Text("Applicant & Trade Details").Bold().FontSize(12).FontColor("#1a3a52");
                        col.Item().Element(c => AddDetailTable(c, new (string, string?)[]
                        {
                            ("Applicant Name", application.ApplicantName),
                            ("Father/Husband Name", application.ApplicantFatherHusbandName),
                            ("Age", application.AgeOfApplicant.ToString()),
                            ("Mobile Number", application.MobileNumber),
                            ("Residential Address", application.ApplicantResidentialAddress),
                            ("Ownership Type", application.OwnershipType),
                            ("Name & Style of Factory/Trade", application.NameAndStyleOfFactory),
                            ("Purpose of Licence", application.PurposeOfLicence),
                            ("Trade Place Address", application.TradePlaceCommunicationAddress),
                            ("Total Area (Sq.Ft.)", application.TotalAreaCoveredSqFt.ToString()),
                            ("Date of Commencement", application.DateOfCommencement.ToString("dd-MM-yyyy")),
                            ("Licence Period", application.LicencePeriod)
                        }));

                        if (partners.Any())
                        {
                            col.Item().PaddingTop(8).Text("Partners").Bold().FontSize(12).FontColor("#1a3a52");
                            col.Item().Element(c => AddListTable(c,
                                new[] { "Partner Name", "Designation", "Address" },
                                partners.Select(p => new[] { p.PartnerName, p.Designation, p.Address })));
                        }

                        if (machinery.Any())
                        {
                            col.Item().PaddingTop(8).Text("Machinery Details").Bold().FontSize(12).FontColor("#1a3a52");
                            col.Item().Element(c => AddListTable(c,
                                new[] { "Machinery Name", "Quantity", "Horse Power" },
                                machinery.Select(m => new[] { m.MachineryName, m.Quantity.ToString(), m.HorsePower.ToString() })));
                        }

                        if (documents.Any())
                        {
                            col.Item().PaddingTop(8).Text("Documents Submitted").Bold().FontSize(12).FontColor("#1a3a52");
                            col.Item().Element(c => AddListTable(c,
                                new[] { "Document Name", "File Name", "Uploaded Date" },
                                documents.Select(d => new[]
                                {
                                    d.DocumentName,
                                    d.FileName ?? "-",
                                    d.UploadedDate?.ToLocalTime().ToString("dd-MM-yyyy") ?? "-"
                                })));
                        }

                        if (shop != null)
                        {
                            col.Item().PaddingTop(8).Text("Shop / Establishment Registration").Bold().FontSize(12).FontColor("#1a3a52");
                            col.Item().Element(c => AddDetailTable(c, new (string, string?)[]
                            {
                                ("Shop/Establishment Name", shop.ShopOrEstablishmentName ?? "-"),
                                ("Registration Period", shop.RegistrationPeriod ?? "-"),
                                ("Type of Establishment", shop.TypeOfEstablishment ?? "-"),
                                ("Total Employees", shop.TotalEmployees.ToString()),
                                ("Manager Name", shop.ManagerFullName ?? "-")
                            }));
                        }

                        col.Item().PaddingTop(15).Background("#FFF8E6").Padding(10).Text(
                            "Please keep this acknowledgement for your records. You can track the status of your application anytime using the Application Number above.")
                            .FontSize(9).FontColor(Colors.Grey.Darken2);
                    });

                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.Span("Generated on ").FontSize(8);
                        t.Span(DateTime.Now.ToString("dd-MM-yyyy hh:mm tt")).FontSize(8);
                    });
                });
            });

            return document.GeneratePdf();
        }

        // NOTE: Dummy/placeholder certificate for now — layout, seal, QR code,
        // signatory block etc. can be refined once the actual certificate
        // format from the department is finalized.
        public async Task<byte[]> GenerateCertificatePdfAsync(int applicationId)
        {
            var application = await _repo.GetApplicationWithDocumentsAsync(applicationId)
                ?? throw new InvalidOperationException("Application not found.");

            if (application.Status != "Approved")
                throw new InvalidOperationException("Certificate is available only for approved applications.");

            var certificateNumber = $"TLC/{application.ApplicationNumber ?? application.ApplicationId.ToString()}";
            var issueDate = (application.ModifiedDate ?? DateTime.UtcNow).ToLocalTime();
            var validUpto = issueDate.AddYears(1);

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(30);
                    page.DefaultTextStyle(x => x.FontSize(10));
                    page.Background().Border(3).BorderColor("#c9a227").Padding(6).Border(1).BorderColor("#1a3a52");

                    page.Header().PaddingTop(15).Column(col =>
                    {
                        col.Item().AlignCenter().Text("GOVERNMENT OF PUDUCHERRY")
                            .Bold().FontSize(14).FontColor("#1a3a52");
                        col.Item().AlignCenter().Text("Local Administration Department")
                            .FontSize(10).FontColor(Colors.Grey.Darken1);
                        col.Item().PaddingTop(8).AlignCenter().Text("TRADE LICENCE CERTIFICATE")
                            .Bold().FontSize(18).FontColor("#c9a227");
                        col.Item().PaddingTop(10).LineHorizontal(1).LineColor("#c9a227");
                    });

                    page.Content().PaddingTop(20).Column(col =>
                    {
                        col.Spacing(14);

                        col.Item().Background("#f5f9fa").Padding(10).Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Certificate Number").FontSize(9).FontColor("#5a6b78");
                                c.Item().Text(certificateNumber).FontSize(12).SemiBold();
                            });
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Date of Issue").FontSize(9).FontColor("#5a6b78");
                                c.Item().Text(issueDate.ToString("dd-MM-yyyy")).FontSize(12).SemiBold();
                            });
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Valid Upto").FontSize(9).FontColor("#5a6b78");
                                c.Item().Text(validUpto.ToString("dd-MM-yyyy")).FontSize(12).SemiBold();
                            });
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().Text("Status").FontSize(9).FontColor("#5a6b78");
                                c.Item().PaddingTop(2).Element(e =>
                                {
                                    e.AlignLeft().Background("#1a7f4b").PaddingVertical(3).PaddingHorizontal(10)
                                        .Text(application.Status).FontColor("#ffffff").FontSize(10).SemiBold();
                                });
                            });
                        });

                        col.Item().PaddingTop(4).Text(text =>
                        {
                            text.Span("This is to certify that a Trade Licence has been granted to ").FontSize(11);
                            text.Span(application.ApplicantName).Bold().FontSize(11);
                            text.Span(" for carrying on the trade/business of ").FontSize(11);
                            text.Span(application.PurposeOfLicence).Bold().FontSize(11);
                            text.Span(" under the name and style of ").FontSize(11);
                            text.Span(application.NameAndStyleOfFactory).Bold().FontSize(11);
                            text.Span(", at the premises described below, subject to the provisions of the applicable Municipal/Local Body Act and Rules.").FontSize(11);
                        });

                        col.Item().Element(c => AddDetailTable(c, new (string, string?)[]
                        {
                            ("Applicant Name", application.ApplicantName),
                            ("Father/Husband Name", application.ApplicantFatherHusbandName),
                            ("Trade Place Address", application.TradePlaceCommunicationAddress),
                            ("Ownership Type", application.OwnershipType),
                            ("Total Area (Sq.Ft.)", application.TotalAreaCoveredSqFt.ToString()),
                            ("Licence Period", application.LicencePeriod)
                        }));

                        col.Item().PaddingTop(20).Row(row =>
                        {
                            row.RelativeItem();
                            row.ConstantItem(180).Column(c =>
                            {
                                c.Item().AlignCenter().PaddingBottom(30).Text("");
                                c.Item().LineHorizontal(1).LineColor(Colors.Grey.Darken1);
                                c.Item().AlignCenter().Text("Issuing Authority").FontSize(9).FontColor(Colors.Grey.Darken2);
                            });
                        });

                        col.Item().PaddingTop(10).Background("#FFF8E6").Padding(8).Text(
                            "This is a system-generated placeholder certificate for demo purposes.")
                            .FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
                    });

                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.Span("Generated on ").FontSize(8);
                        t.Span(DateTime.Now.ToString("dd-MM-yyyy hh:mm tt")).FontSize(8);
                    });
                });
            });

            return document.GeneratePdf();
        }

        // ---------------- Certificate download tracking ----------------
        public async Task<bool> MarkCertificateDownloadedAsync(int applicationId)
        {
            var result = await _repo.MarkCertificateDownloadedAsync(applicationId);
            if (result)
            {
                await _repo.SaveChangesAsync();
            }
            return result;
        }

        private static void AddDetailTable(IContainer container, (string Label, string? Value)[] rows)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                });

                foreach (var (label, value) in rows)
                {
                    table.Cell().Background("#f5f9fa").Padding(5).Text(label).SemiBold();
                    table.Cell().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(value ?? "-");
                }
            });
        }

        private static void AddListTable(IContainer container, string[] headers, IEnumerable<string?[]> rows)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    foreach (var _ in headers) columns.RelativeColumn();
                });

                table.Header(header =>
                {
                    foreach (var h in headers)
                        header.Cell().Background("#1a3a52").Padding(5).Text(h).FontColor(Colors.White).SemiBold();
                });

                foreach (var row in rows)
                {
                    foreach (var cell in row)
                        table.Cell().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(cell ?? "-");
                }
            });
        }
        private async Task<string> GenerateApplicationNumberAsync()
        {
            var datePart = DateTime.Now.ToString("ddMMyyyy");
            var sequenceNumber = await _repo.GetNextApplicationSequenceNumberAsync();
            return $"{datePart}{sequenceNumber:D2}";
        }

        public async Task<List<Municipality>> GetMunicipalitiesAsync() => await _repo.GetMunicipalitiesAsync();
        public async Task<List<Ward>> GetWardsAsync(int municipalityId) => await _repo.GetWardsByMunicipalityAsync(municipalityId);
        public async Task<List<Area>> GetAreasAsync(int wardId) => await _repo.GetAreasByWardAsync(wardId);
        public async Task<List<Street>> GetStreetsAsync(int areaId) => await _repo.GetStreetsByAreaAsync(areaId);
        public async Task<List<DoorNumberLookup>> GetDoorNumbersAsync(int streetId) => await _repo.GetDoorNumbersByStreetAsync(streetId);
        public async Task<List<DocumentChecklistItem>> GetDocumentChecklistAsync() => await _repo.GetDocumentChecklistAsync();
    }
}
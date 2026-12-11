using System.IO;
using System.Text.Json;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed partial class ClinicDataStore
{
    private ClinicData? TryLoadLegacyData()
    {
        if (TenantId != "tenant-a" || BranchId != "tenant-a-main") return null;
        var legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCare", "clinic-data.json");
        if (!File.Exists(legacyPath)) return null;
        try { return JsonSerializer.Deserialize<ClinicData>(File.ReadAllText(legacyPath), _jsonOptions); }
        catch { return null; }
    }

    private static ClinicData Seed(string tenantId = "tenant-a")
    {
        var today = DateTime.Today;
        var (receptionist, manager, primaryVet, admin) = tenantId switch
        {
            "tenant-b" => ("Sam Reyes", "Jamie Tan", "Dr. Noah Lim", "Morgan Yu"),
            "tenant-c" => ("Riley Cruz", "Drew Santos", "Dr. Zoe Ramos", "Taylor Cruz"),
            _ => ("Alex Morgan", "Jordan Lee", "Dr. Mia Garcia", "Casey Rivera")
        };
        var data = new ClinicData
        {
            Clients =
            [
                new() { Id = "CL-1048", ClientName = "Sofia Reyes", Phone = "0917 554 2890", Email = "sofia.reyes@email.com", Address = "Makati City", MarketingConsent = true, PetName = "Milo", Species = "Dog", Breed = "Shih Tzu", Sex = "Male", Birthday = new DateTime(2022, 4, 18), LastVisit = today.AddDays(-12) },
                new() { Id = "CL-1047", ClientName = "Gabriel Cruz", Phone = "0918 331 9042", Email = "gabriel.c@email.com", Address = "Taguig City", MarketingConsent = true, PetName = "Luna", Species = "Cat", Breed = "Persian", Sex = "Female", Birthday = new DateTime(2021, 9, 2), LastVisit = today.AddDays(-18) },
                new() { Id = "CL-1046", ClientName = "Amelia Santos", Phone = "0920 842 1175", Email = "amelia.s@email.com", Address = "Pasig City", MarketingConsent = false, PetName = "Coco", Species = "Dog", Breed = "Golden Retriever", Sex = "Female", Birthday = new DateTime(2020, 11, 11), LastVisit = today.AddDays(-26) },
                new() { Id = "CL-1045", ClientName = "Daniel Lim", Phone = "0916 279 6681", Email = "daniel.lim@email.com", Address = "Quezon City", MarketingConsent = true, PetName = "Pepper", Species = "Rabbit", Breed = "Mini Rex", Sex = "Male", Birthday = new DateTime(2023, 1, 23), LastVisit = null },
                new() { Id = "CL-1044", ClientName = "Isabella Tan", Phone = "0919 650 4872", Email = "isabella.t@email.com", Address = "Mandaluyong City", MarketingConsent = true, PetName = "Atlas", Species = "Dog", Breed = "Aspin", Sex = "Male", Birthday = new DateTime(2019, 6, 14), LastVisit = today.AddDays(-41) },
                new() { Id = "CL-1043", ClientName = "Marco Bautista", Phone = "0917 441 8820", Email = "marco.bautista@email.com", Address = "San Juan City", MarketingConsent = true, PetName = "Biscuit", Species = "Dog", Breed = "Beagle", Sex = "Male", Birthday = new DateTime(2020, 3, 9), LastVisit = today.AddDays(-195) }
            ],
            Appointments =
            [
                new() { Id = "AP-2088", Date = today, Time = "09:00", ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo", Service = "Annual wellness exam", Veterinarian = primaryVet, Status = "Confirmed", Notes = "First visit after grooming allergy." },
                new() { Id = "AP-2089", Date = today, Time = "10:30", ClientId = "CL-1047", ClientName = "Gabriel Cruz", PetName = "Luna", Service = "Core vaccination", Veterinarian = "Dr. Luis Mendoza", Status = "Checked in" },
                new() { Id = "AP-2090", Date = today, Time = "13:00", ClientId = "CL-1046", ClientName = "Amelia Santos", PetName = "Coco", Service = "Dermatology follow-up", Veterinarian = primaryVet, Status = "Pending", Notes = "Review response to prescribed shampoo." },
                new() { Id = "AP-2091", Date = today, Time = "15:30", ClientId = "CL-1045", ClientName = "Daniel Lim", PetName = "Pepper", Service = "Nail trim & wellness", Veterinarian = "Dr. Ava Villanueva", Status = "Confirmed" },
                new() { Id = "AP-2092", Date = today.AddDays(1), Time = "09:30", ClientId = "CL-1044", ClientName = "Isabella Tan", PetName = "Atlas", Service = "Senior care assessment", Veterinarian = primaryVet, Status = "Scheduled" }
            ],
            Inquiries =
            [
                new() { Id = "INQ-3021", Created = today.AddDays(-1), ClientName = "Sofia Reyes", Contact = "sofia.reyes@email.com", PetName = "Milo", Channel = "Phone", Category = "Post-visit care", Subject = "Mild redness after grooming", Details = "Asked whether mild skin redness needs an earlier follow-up.", Priority = "Medium", Status = "Follow-up", PreferredChannel = "Email", CommunicationConsent = true, Owner = receptionist, FollowUpDate = today },
                new() { Id = "INQ-3020", Created = today.AddDays(-1), ClientName = "New lead — Rafael Ong", Contact = "rafael.ong@email.com", PetName = "Unnamed puppy", Channel = "Website", Category = "New client", Subject = "First puppy wellness package", Details = "Comparing vaccination and wellness package inclusions.", Priority = "Low", Status = "New", PreferredChannel = "Email", CommunicationConsent = true, Owner = receptionist, FollowUpDate = today.AddDays(1) },
                new() { Id = "INQ-3019", Created = today.AddDays(-2), ClientName = "Gabriel Cruz", Contact = "gabriel.c@email.com", PetName = "Luna", Channel = "Messenger", Category = "Appointment", Subject = "Request to move vaccination schedule", Details = "Client needs an afternoon slot this week.", Priority = "Medium", Status = "Resolved", PreferredChannel = "Email", CommunicationConsent = true, Owner = receptionist },
                new() { Id = "INQ-3018", Created = today.AddDays(-3), ClientName = "Amelia Santos", Contact = "amelia.s@email.com", PetName = "Coco", Channel = "Walk-in", Category = "Billing", Subject = "Clarify dermatology package price", Details = "Requested detailed cost breakdown before next visit.", Priority = "High", Status = "Open", PreferredChannel = "Email", CommunicationConsent = false, Owner = receptionist, FollowUpDate = today }
            ],
            Reminders =
            [
                new() { Id = "REM-810", ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo", Type = "Post-visit check-in", Channel = "Email", DueDate = today, Status = "Pending", Message = "Hi Sofia, how is Milo feeling after the visit?" },
                new() { Id = "REM-811", ClientId = "CL-1047", ClientName = "Gabriel Cruz", PetName = "Luna", Type = "Vaccination reminder", Channel = "Email", DueDate = today.AddDays(2), Status = "Scheduled", Message = "Luna’s vaccination appointment is coming up." },
                new() { Id = "REM-812", ClientId = "CL-1044", ClientName = "Isabella Tan", PetName = "Atlas", Type = "Appointment reminder", Channel = "Email", DueDate = today.AddDays(1), Status = "Scheduled", Message = "A friendly reminder for Atlas’s senior care assessment." }
            ],
            Promotions =
            [
                new()
                {
                    Id = "PRO-110", Name = "Golden Years Wellness", Code = "SENIOR20", OfferValue = "20% off",
                    Audience = "Senior pets (7+ years)", Channel = "Email",
                    StartDate = today.AddDays(-5), EndDate = today.AddDays(25),
                    Status = "Active", Approval = "Approved",
                    SubmittedBy = receptionist, SubmittedUtc = today.AddDays(-7).ToUniversalTime(),
                    ApprovedBy = admin, ApprovedUtc = today.AddDays(-6).ToUniversalTime(),
                    LaunchedUtc = today.AddDays(-5).ToUniversalTime(),
                    Goal = "Increase senior wellness assessments and early screening uptake.",
                    Reach = 184, Claims = 27, Conversion = 15, CreatedBy = receptionist
                },
                new()
                {
                    Id = "PRO-109", Name = "New Puppy Welcome", Code = "HELLOPUP", OfferValue = "₱500 off",
                    Audience = "New puppy leads", Channel = "Email",
                    StartDate = today.AddDays(3), EndDate = today.AddDays(35),
                    Status = "Scheduled", Approval = "Approved",
                    SubmittedBy = receptionist, SubmittedUtc = today.AddDays(-2).ToUniversalTime(),
                    ApprovedBy = admin, ApprovedUtc = today.AddDays(-1).ToUniversalTime(),
                    Goal = "Convert first-time puppy inquiries into wellness appointments.",
                    Reach = 0, Claims = 0, Conversion = 0, CreatedBy = receptionist
                },
                new()
                {
                    Id = "PRO-108", Name = "Dental Care Month", Code = "SMILE15", OfferValue = "15% off",
                    Audience = "Pets due for dental care", Channel = "Email",
                    StartDate = today.AddDays(10), EndDate = today.AddDays(40),
                    Status = "Draft", Approval = "Needs review",
                    SubmittedBy = receptionist, SubmittedUtc = today.AddHours(-4).ToUniversalTime(),
                    Goal = "Re-engage clients with overdue dental assessments.",
                    CreatedBy = receptionist
                },
                new()
                {
                    Id = "PRO-107", Name = "Preventive Care Kickoff", Code = "CARE15", OfferValue = "15% off",
                    Audience = "All consented clients", Channel = "Email",
                    StartDate = today.AddDays(-40), EndDate = today.AddDays(-10),
                    Status = "Completed", Approval = "Approved",
                    SubmittedBy = receptionist, SubmittedUtc = today.AddDays(-43).ToUniversalTime(),
                    ApprovedBy = admin, ApprovedUtc = today.AddDays(-42).ToUniversalTime(),
                    LaunchedUtc = today.AddDays(-40).ToUniversalTime(),
                    CompletedUtc = today.AddDays(-10).ToUniversalTime(),
                    Goal = "Encourage annual preventive checkups among consented clinic clients.",
                    Reach = 76, Claims = 12, Conversion = 16, CreatedBy = receptionist
                },
                new()
                {
                    Id = "PRO-106", Name = "Lapsed Client Recall", Code = "BACK10", OfferValue = "10% off",
                    Audience = "Inactive clients (6+ months)", Channel = "Email",
                    StartDate = today.AddDays(-55), EndDate = today.AddDays(-20),
                    Status = "Completed", Approval = "Approved",
                    SubmittedBy = receptionist, SubmittedUtc = today.AddDays(-58).ToUniversalTime(),
                    ApprovedBy = admin, ApprovedUtc = today.AddDays(-57).ToUniversalTime(),
                    LaunchedUtc = today.AddDays(-55).ToUniversalTime(),
                    CompletedUtc = today.AddDays(-20).ToUniversalTime(),
                    Goal = "Re-activate clients without a visit in the past six months through Gmail outreach.",
                    Reach = 92, Claims = 8, Conversion = 9, CreatedBy = receptionist
                }
            ],
            Feedback =
            [
                new() { Id = "FB-512", Date = today.AddDays(-1), ClientName = "Sofia Reyes", Contact = "sofia.reyes@email.com", PetName = "Milo", CaseType = "Compliment", Channel = "Email", Rating = 5, Category = "Service", Priority = "Low", Comment = "The receptionist explained every next step clearly.", Status = "Reviewed", Escalation = "None", ConsentToFollowUp = true, Owner = receptionist },
                new() { Id = "FB-511", Date = today.AddDays(-2), ClientName = "Amelia Santos", Contact = "amelia.s@email.com", PetName = "Coco", CaseType = "Complaint", Channel = "Phone", Rating = 3, Category = "Wait time", Priority = "Medium", Comment = "Coco was seen later than our appointment time.", Status = "Open", Escalation = "Manager review", ConsentToFollowUp = true, Owner = receptionist, FollowUpDate = today },
                new() { Id = "FB-510", Date = today.AddDays(-4), ClientName = "Daniel Lim", Contact = "daniel.lim@email.com", PetName = "Pepper", CaseType = "Feedback", Channel = "Email", Rating = 5, Category = "Veterinarian", Priority = "Low", Comment = "Very gentle handling and helpful care advice.", Status = "Reviewed", Escalation = "None", ConsentToFollowUp = true, Owner = receptionist },
                new() { Id = "FB-509", Date = today.AddDays(-6), ClientName = "Isabella Tan", Contact = "isabella.t@email.com", PetName = "Atlas", CaseType = "Complaint", Channel = "Walk-in", Rating = 2, Category = "Billing", Priority = "Urgent", Comment = "The final invoice was not the amount I expected.", Status = "Escalated", Escalation = "Urgent", ConsentToFollowUp = true, Owner = manager, FollowUpDate = today, ResolutionNotes = "Manager to review invoice breakdown with the client." }
            ],
            Consultations =
            [
                new() { Id = "CON-100", AppointmentId = "AP-2088", Date = today, ClientName = "Sofia Reyes", PetName = "Milo", Veterinarian = primaryVet, ChiefComplaint = "Post-grooming skin redness", Assessment = "Mild contact dermatitis", TreatmentPlan = "Continue hypoallergenic shampoo and monitor for seven days.", Prescriptions = "Hypoallergenic soothing wash 2x weekly", FollowUpPlan = "Recheck skin response in 7 days.", ClientInstructions = "Avoid scented grooming sprays and return early if scratching worsens.", MedicalNotes = "Skin redness reduced since last contact.", Status = "In progress" },
                new() { Id = "CON-101", AppointmentId = "AP-2089", Date = today, ClientName = "Gabriel Cruz", PetName = "Luna", Veterinarian = primaryVet, ChiefComplaint = "Annual booster vaccination", Assessment = "Fit for vaccination", TreatmentPlan = "Routine observation after vaccination.", Vaccinations = "FVRCP booster", FollowUpPlan = "Annual booster due in 12 months.", ClientInstructions = "Monitor injection site and appetite for 24 hours.", MedicalNotes = "No adverse reaction observed.", Status = "Completed" }
            ],
            Inventory =
            [
                new() { Id = "INV-100", ItemName = "Rabies vaccine", Category = "Vaccines", BatchNumber = "RAB-2026-04", ExpiryDate = today.AddMonths(8), Quantity = 24, ReorderLevel = 10, Unit = "doses", UpdatedUtc = DateTime.UtcNow },
                new() { Id = "INV-101", ItemName = "FVRCP vaccine", Category = "Vaccines", BatchNumber = "FVR-2026-11", ExpiryDate = today.AddDays(18), Quantity = 8, ReorderLevel = 10, Unit = "doses", UpdatedUtc = DateTime.UtcNow },
                new() { Id = "INV-102", ItemName = "Hypoallergenic shampoo", Category = "Treatment", BatchNumber = "SHP-2026-02", ExpiryDate = today.AddMonths(14), Quantity = 16, ReorderLevel = 6, Unit = "bottles", UpdatedUtc = DateTime.UtcNow },
                new() { Id = "INV-103", ItemName = "Amoxicillin oral drops", Category = "Medication", BatchNumber = "AMX-2025-09", ExpiryDate = today.AddDays(-5), Quantity = 3, ReorderLevel = 5, Unit = "bottles", UpdatedUtc = DateTime.UtcNow }
            ],
            Billing =
            [
                new()
                {
                    Id = "BIL-1001", Date = today, ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo",
                    AppointmentId = "AP-2088", Service = "Annual wellness exam", Description = "Annual wellness exam & allergy check",
                    SubtotalAmount = 1200m, DiscountAmount = 0m, FinalAmount = 1200m,
                    PaymentMethod = "GCash", PaymentStatus = "Paid", HandledBy = receptionist, CreatedUtc = DateTime.UtcNow.AddHours(-2)
                },
                new()
                {
                    Id = "BIL-1002", Date = today.AddDays(-2), ClientId = "CL-1044", ClientName = "Isabella Tan", PetName = "Atlas",
                    AppointmentId = "AP-2092", Service = "Senior care assessment", Description = "Senior wellness checkup package",
                    SubtotalAmount = 2000m,
                    PromotionId = tenantId is "tenant-b" or "tenant-c" ? "PRO-110" : string.Empty,
                    PromotionCode = tenantId is "tenant-b" or "tenant-c" ? "SENIOR20" : string.Empty,
                    PromotionName = tenantId is "tenant-b" or "tenant-c" ? "Golden Years Wellness" : string.Empty,
                    DiscountAmount = tenantId is "tenant-b" or "tenant-c" ? 400m : 0m,
                    FinalAmount = tenantId is "tenant-b" or "tenant-c" ? 1600m : 2000m,
                    PaymentMethod = "Card", PaymentStatus = "Paid", HandledBy = receptionist,
                    PromotionClaimRecorded = tenantId is "tenant-b" or "tenant-c",
                    CreatedUtc = DateTime.UtcNow.AddDays(-2)
                },
                new()
                {
                    Id = "BIL-1003", Date = today, ClientId = "CL-1046", ClientName = "Amelia Santos", PetName = "Coco",
                    AppointmentId = "AP-2090", Service = "Dermatology follow-up", Description = "Dermatology check & soothing wash",
                    SubtotalAmount = 1500m, DiscountAmount = 0m, FinalAmount = 1500m,
                    PaymentMethod = "Cash", PaymentStatus = "Unpaid", HandledBy = receptionist, CreatedUtc = DateTime.UtcNow.AddHours(-1)
                }
            ],
            Activities =
            [
                new() { Id = "ACT-100", Icon = "✉", Title = "Inquiry logged for Milo", Detail = "Post-visit care · Phone", Time = "18 min ago" },
                new() { Id = "ACT-101", Icon = "▣", Title = "Luna checked in", Detail = "Core vaccination · Clinical intake", Time = "34 min ago" },
                new() { Id = "ACT-102", Icon = "◇", Title = "Promotion claim recorded", Detail = "Golden Years Wellness", Time = "1 hr ago" },
                new() { Id = "ACT-103", Icon = "●", Title = "Client profile updated", Detail = "Sofia Reyes · Contact consent", Time = "2 hrs ago" }
            ]
        };
        TransactionSeederService.PopulateTransactions(data, tenantId, 200);
        return data;
    }
}

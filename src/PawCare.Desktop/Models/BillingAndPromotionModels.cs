using System.Collections.ObjectModel;

namespace PawCare.Desktop.Models;

public sealed class PromotionRecord
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string OfferValue { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime EndDate { get; set; } = DateTime.Today.AddDays(30);
    public string Status { get; set; } = "Draft";
    public string Approval { get; set; } = "Needs review";
    public string SubmittedBy { get; set; } = string.Empty;
    public DateTime? SubmittedUtc { get; set; }
    public string ApprovedBy { get; set; } = string.Empty;
    public DateTime? ApprovedUtc { get; set; }
    public string RejectionReason { get; set; } = string.Empty;
    public DateTime? LaunchedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public string Goal { get; set; } = string.Empty;
    public int Reach { get; set; }
    public int Claims { get; set; }
    public int Conversion { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public List<string> ContactedClientIds { get; set; } = [];
    public string Schedule => $"{StartDate:MMM d} – {EndDate:MMM d, yyyy}";
    public string Performance => $"{Reach} reached · {Claims} claims · {Conversion}%";
    public string EffectiveStatus => Approval == "Approved" && Status == "Active" && DateTime.Today > EndDate.Date ? "Expired" : Status;
    public string OfferSummary => string.IsNullOrWhiteSpace(OfferValue) ? Code : $"{OfferValue} · {Code}";
    public string ReviewStatus => Approval switch
    {
        "Approved" when !string.IsNullOrWhiteSpace(ApprovedBy) => $"Approved by {ApprovedBy}",
        "Rejected" when !string.IsNullOrWhiteSpace(RejectionReason) => $"Changes requested: {RejectionReason}",
        "Needs review" when !string.IsNullOrWhiteSpace(SubmittedBy) => $"Submitted by {SubmittedBy}",
        _ => Approval
    };
}

public sealed class BillingRecord
{
    public string Id { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.Today;
    public string ClientId { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string PetName { get; set; } = string.Empty;
    public string AppointmentId { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal SubtotalAmount { get; set; }
    public string PromotionId { get; set; } = string.Empty;
    public string PromotionCode { get; set; } = string.Empty;
    public string PromotionName { get; set; } = string.Empty;
    public decimal DiscountAmount { get; set; }
    public decimal FinalAmount { get; set; }
    public string PaymentMethod { get; set; } = "Cash";
    public string PaymentStatus { get; set; } = "Paid";
    public string HandledBy { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public decimal RefundedAmount { get; set; }
    public string RefundReason { get; set; } = string.Empty;
    public DateTime? RefundedUtc { get; set; }
    public string RefundedBy { get; set; } = string.Empty;
    public bool PromotionClaimRecorded { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public decimal NetCollectedAmount => PaymentStatus is "Paid" or "Partial"
        ? Math.Max(0m, FinalAmount - RefundedAmount)
        : 0m;
    public string DateDisplay => Date.ToString("MMM d, yyyy");
    public string ClientPatient => string.IsNullOrWhiteSpace(PetName) ? ClientName : $"{ClientName} · {PetName}";
    public string SubtotalDisplay => $"₱{SubtotalAmount:N2}";
    public string DiscountDisplay => DiscountAmount > 0 ? $"-₱{DiscountAmount:N2}" : "—";
    public string FinalDisplay => PaymentStatus == "Refunded"
        ? $"₱{FinalAmount:N2} (Refunded ₱{RefundedAmount:N0})"
        : $"₱{FinalAmount:N2}";
    public string PromoDisplay => string.IsNullOrWhiteSpace(PromotionCode)
        ? "None"
        : DiscountAmount > 0 ? $"{PromotionCode} (-₱{DiscountAmount:N0})" : PromotionCode;
}

public sealed class ClinicData
{
    public ObservableCollection<ClientRecord> Clients { get; set; } = [];
    public ObservableCollection<AppointmentRecord> Appointments { get; set; } = [];
    public ObservableCollection<InquiryRecord> Inquiries { get; set; } = [];
    public ObservableCollection<ReminderRecord> Reminders { get; set; } = [];
    public ObservableCollection<PromotionRecord> Promotions { get; set; } = [];
    public ObservableCollection<FeedbackRecord> Feedback { get; set; } = [];
    public ObservableCollection<ConsultationRecord> Consultations { get; set; } = [];
    public ObservableCollection<InventoryRecord> Inventory { get; set; } = [];
    public ObservableCollection<BillingRecord> Billing { get; set; } = [];
    public ObservableCollection<ActivityRecord> Activities { get; set; } = [];
}

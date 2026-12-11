namespace PawCare.Desktop.Models;

public sealed class ConsultationRecord
{
    public string Id { get; set; } = string.Empty;
    public string AppointmentId { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.Today;
    public string ClientName { get; set; } = string.Empty;
    public string PetName { get; set; } = string.Empty;
    public string Veterinarian { get; set; } = string.Empty;
    public string ChiefComplaint { get; set; } = string.Empty;
    public string Vitals { get; set; } = string.Empty;
    public string Assessment { get; set; } = string.Empty;
    public string TreatmentPlan { get; set; } = string.Empty;
    public string Prescriptions { get; set; } = string.Empty;
    public string Vaccinations { get; set; } = string.Empty;
    public string MedicalNotes { get; set; } = string.Empty;
    public string FollowUpPlan { get; set; } = string.Empty;
    public string ClientInstructions { get; set; } = string.Empty;
    public string UsedInventoryItemId { get; set; } = string.Empty;
    public string UsedInventoryItemName { get; set; } = string.Empty;
    public int UsedInventoryQuantity { get; set; }
    public string Status { get; set; } = "Draft";
    public string PatientVisit => $"{PetName} · {ClientName}";
    public string Summary => string.IsNullOrWhiteSpace(Assessment) ? "Assessment pending" : Assessment;
    public string StockUsageSummary => UsedInventoryQuantity > 0 && !string.IsNullOrWhiteSpace(UsedInventoryItemName)
        ? $"{UsedInventoryItemName} × {UsedInventoryQuantity}"
        : "None";
}

public sealed class InventoryRecord
{
    public string Id { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string BatchNumber { get; set; } = string.Empty;
    public DateTime? ExpiryDate { get; set; }
    public int Quantity { get; set; }
    public int ReorderLevel { get; set; }
    public string Unit { get; set; } = string.Empty;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public bool IsExpired => ExpiryDate is { } exp && exp.Date < DateTime.Today;
    public bool IsExpiringSoon => ExpiryDate is { } exp && exp.Date >= DateTime.Today && exp.Date <= DateTime.Today.AddDays(30);
    public string BatchDisplay => string.IsNullOrWhiteSpace(BatchNumber) ? "—" : BatchNumber.Trim();
    public string ExpiryDisplay => ExpiryDate?.ToString("MMM d, yyyy") ?? "No expiry";
    public string StockStatus => IsExpired
        ? "Expired"
        : Quantity <= 0
            ? "Out of stock"
            : Quantity <= ReorderLevel
                ? "Reorder"
                : IsExpiringSoon
                    ? "Expiring soon"
                    : "In stock";
    public string Updated => UpdatedUtc.ToLocalTime().ToString("MMM d, h:mm tt");
}

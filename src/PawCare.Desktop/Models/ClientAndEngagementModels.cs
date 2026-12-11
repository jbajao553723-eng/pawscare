namespace PawCare.Desktop.Models;

public sealed class ClientRecord
{
    public string Id { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public bool MarketingConsent { get; set; }
    public DateTime? LastVisit { get; set; }
    public string PetName { get; set; } = string.Empty;
    public string Species { get; set; } = string.Empty;
    public string Breed { get; set; } = string.Empty;
    public string Sex { get; set; } = string.Empty;
    public DateTime? Birthday { get; set; }
    public string WeightKg { get; set; } = string.Empty;
    public string Allergies { get; set; } = string.Empty;
    public string MicrochipNumber { get; set; } = string.Empty;
    public string Patient => $"{PetName} · {Breed}";
    public string ClinicalAlerts => string.IsNullOrWhiteSpace(Allergies) ? "None" : Allergies.Trim();
    public string ConsentLabel => MarketingConsent ? "Opted in" : "No consent";
    public string Display => $"{ClientName} — {PetName}";
}

public sealed class AppointmentRecord
{
    public string Id { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.Today;
    public string Time { get; set; } = "09:00";
    public string ClientId { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string PetName { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public string Veterinarian { get; set; } = string.Empty;
    public string Status { get; set; } = "Scheduled";
    public string Notes { get; set; } = string.Empty;
    public string CancellationReason { get; set; } = string.Empty;
    public DateTime? CancelledUtc { get; set; }
    public string CancelledBy { get; set; } = string.Empty;
    public decimal CancellationFee { get; set; }
    public string Visit => $"{Date:MMM d, yyyy} · {FormatTime(Time)}";
    public string ClientPatient => $"{PetName} · {ClientName}";
    public string PolicySummary => Status is "Cancelled" or "No-show"
        ? (CancellationFee > 0 ? $"{CancellationReason} (Fee ₱{CancellationFee:N0})" : string.IsNullOrWhiteSpace(CancellationReason) ? Status : CancellationReason)
        : string.Empty;

    private static string FormatTime(string value) =>
        TimeSpan.TryParse(value, out var time) ? DateTime.Today.Add(time).ToString("h:mm tt") : value;
}

public sealed class InquiryRecord
{
    public string Id { get; set; } = string.Empty;
    public DateTime Created { get; set; } = DateTime.Today;
    public string ClientName { get; set; } = string.Empty;
    public string Contact { get; set; } = string.Empty;
    public string PetName { get; set; } = string.Empty;
    public string Channel { get; set; } = "Phone";
    public string Category { get; set; } = "Appointment";
    public string Subject { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Priority { get; set; } = "Medium";
    public string Status { get; set; } = "New";
    public string PreferredChannel { get; set; } = "Email";
    public bool CommunicationConsent { get; set; }
    public string Owner { get; set; } = string.Empty;
    public DateTime? FollowUpDate { get; set; }
    public string LastContactChannel { get; set; } = string.Empty;
    public string LastContactOutcome { get; set; } = string.Empty;
    public DateTime? LastContactUtc { get; set; }
    public string ClientContact => $"{ClientName} · {Contact}";
    public string Source => $"{Channel} · prefers {PreferredChannel}";
    public string FollowUp => FollowUpDate?.ToString("MMM d, yyyy") ?? "—";
    public string LastContact => LastContactUtc?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "Not contacted";
}

public sealed class ReminderRecord
{
    public string Id { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string PetName { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Channel { get; set; } = "Email";
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(1);
    public string Status { get; set; } = "Scheduled";
    public string Message { get; set; } = string.Empty;
    public DateTime? SentUtc { get; set; }
    public string ClientPatient => $"{ClientName} · {PetName}";
    public string DueDisplay => DueDate.ToString("MMM d, yyyy");
    public string SentDisplay => SentUtc?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? (Status == "Sent" ? "Recorded sent" : "Not sent");
    public string ScheduleState => Status == "Sent"
        ? "Sent"
        : DueDate.Date < DateTime.Today
            ? "Overdue"
            : DueDate.Date == DateTime.Today
                ? "Due today"
                : Status;
}

public sealed class FeedbackRecord
{
    public string Id { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.Today;
    public string ClientName { get; set; } = string.Empty;
    public string Contact { get; set; } = string.Empty;
    public string PetName { get; set; } = string.Empty;
    public string CaseType { get; set; } = "Feedback";
    public string Channel { get; set; } = "Phone";
    public int Rating { get; set; } = 5;
    public string Category { get; set; } = string.Empty;
    public string Priority { get; set; } = "Medium";
    public string Comment { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string Escalation { get; set; } = "None";
    public bool ConsentToFollowUp { get; set; }
    public string Owner { get; set; } = string.Empty;
    public DateTime? FollowUpDate { get; set; }
    public string ResolutionNotes { get; set; } = string.Empty;
    public string LastContactChannel { get; set; } = string.Empty;
    public string LastContactOutcome { get; set; } = string.Empty;
    public DateTime? LastContactUtc { get; set; }
    public string ClientPatient => $"{ClientName} · {PetName}";
    public string ClientContact => $"{ClientName} · {Contact}";
    public string FollowUp => FollowUpDate?.ToString("MMM d, yyyy") ?? "—";
    public string LastContact => LastContactUtc?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "Not contacted";
    public string Stars => new string('★', Rating) + new string('☆', 5 - Rating);
}

public sealed class ActivityRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Icon { get; set; } = "●";
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Time { get; set; } = string.Empty;
}

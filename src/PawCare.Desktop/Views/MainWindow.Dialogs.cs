using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;
using System.Net.Mail;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private void OpenClientDialog(ClientRecord? existing = null)
    {
        if (!RequireSubscribed("clients")) return;
        var dialog = new RecordDialog(this, existing is null ? "Add client & patient" : "Client & patient profile",
            "Contact and patient details stay connected across Appointments, Inquiries, Reminders, Feedback, and Promotions.",
            [
                new("client", "Client name", Value: existing?.ClientName),
                new("phone", "Mobile number", Value: existing?.Phone),
                new("email", "Email address", Value: existing?.Email, Help: "Used for automated appointment reminders, feedback updates, and promotional offers."),
                new("address", "City / address", Value: existing?.Address),
                new("pet", "Patient name", Value: existing?.PetName),
                new("species", "Species", FieldKind.Choice, existing?.Species ?? "Dog", ["Dog", "Cat", "Rabbit", "Bird", "Other"]),
                new("breed", "Breed", Value: existing?.Breed),
                new("sex", "Sex", FieldKind.Choice, existing?.Sex ?? "Male", ["Male", "Female", "Unknown"]),
                new("birthday", "Birthday", FieldKind.Date, existing?.Birthday, Required: false),
                new("consent", "Client consents to clinic reminders and promotional offers (required to appear in Promotions).", FieldKind.CheckBox, existing?.MarketingConsent ?? true, Required: false, SpanColumns: true)
            ],
            validate: values =>
            {
                var email = (Convert.ToString(values["email"]) ?? string.Empty).Trim();
                if (!string.IsNullOrWhiteSpace(email) && !ClientEmailService.IsValidAddress(email))
                    return "Enter a valid email address (for example, client@example.com).";
                return null;
            });
        if (dialog.ShowModal() != true) return;

        var oldName = existing?.ClientName;
        var oldPet = existing?.PetName;
        var oldPhone = existing?.Phone;
        var oldEmail = existing?.Email;

        var record = existing ?? new ClientRecord { Id = _store.NextId("CL", 1050, Data.Clients.Count) };
        record.ClientName = dialog.Text("client"); record.Phone = dialog.Text("phone"); record.Email = dialog.Text("email"); record.Address = dialog.Text("address");
        record.PetName = dialog.Text("pet"); record.Species = dialog.Text("species"); record.Breed = dialog.Text("breed"); record.Sex = dialog.Text("sex");
        record.Birthday = dialog.Date("birthday"); record.MarketingConsent = dialog.Bool("consent");
        if (existing is null)
            Data.Clients.Insert(0, record);
        else
            PropagateClientProfileChanges(record, oldName, oldPet, oldPhone, oldEmail);

        PersistAndRefresh("clients", "●", existing is null ? "New client added" : "Client profile updated", $"{record.ClientName} · {record.PetName}");
    }

    private void PropagateClientProfileChanges(ClientRecord updated, string? oldName, string? oldPet, string? oldPhone, string? oldEmail)
    {
        foreach (var appointment in Data.Appointments.Where(x => x.ClientId == updated.Id || (Same(x.ClientName, oldName) && Same(x.PetName, oldPet))))
        {
            appointment.ClientId = updated.Id;
            appointment.ClientName = updated.ClientName;
            appointment.PetName = updated.PetName;
        }
        foreach (var inquiry in Data.Inquiries.Where(x => Same(x.ClientName, oldName) && (string.IsNullOrWhiteSpace(x.PetName) || Same(x.PetName, oldPet))))
        {
            inquiry.ClientName = updated.ClientName;
            if (!string.IsNullOrWhiteSpace(inquiry.PetName)) inquiry.PetName = updated.PetName;
            if (Same(inquiry.Contact, oldEmail) && !string.IsNullOrWhiteSpace(updated.Email)) inquiry.Contact = updated.Email;
            else if (Same(inquiry.Contact, oldPhone) && !string.IsNullOrWhiteSpace(updated.Phone)) inquiry.Contact = updated.Phone;
        }
        foreach (var reminder in Data.Reminders.Where(x => x.ClientId == updated.Id || (Same(x.ClientName, oldName) && Same(x.PetName, oldPet))))
        {
            reminder.ClientId = updated.Id;
            reminder.ClientName = updated.ClientName;
            reminder.PetName = updated.PetName;
        }
        foreach (var feedback in Data.Feedback.Where(x => Same(x.ClientName, oldName) && Same(x.PetName, oldPet)))
        {
            feedback.ClientName = updated.ClientName;
            feedback.PetName = updated.PetName;
            if (Same(feedback.Contact, oldEmail) && !string.IsNullOrWhiteSpace(updated.Email)) feedback.Contact = updated.Email;
            else if (Same(feedback.Contact, oldPhone) && !string.IsNullOrWhiteSpace(updated.Phone)) feedback.Contact = updated.Phone;
        }
        foreach (var consultation in Data.Consultations.Where(x => Same(x.ClientName, oldName) && Same(x.PetName, oldPet)))
        {
            consultation.ClientName = updated.ClientName;
            consultation.PetName = updated.PetName;
        }
    }

    private Dictionary<string, ClientRecord> BuildRegisteredClientChoices(out List<string> labels, string manualOption)
    {
        labels = [manualOption];
        var map = new Dictionary<string, ClientRecord>(StringComparer.Ordinal);
        foreach (var client in Data.Clients)
        {
            var contact = ClientEmailService.IsValidAddress(client.Email) ? client.Email.Trim() : client.Phone.Trim();
            var label = $"{client.ClientName} — {client.PetName} · {contact} ({client.Id})";
            if (!map.ContainsKey(label))
            {
                map[label] = client;
                labels.Add(label);
            }
        }
        return map;
    }

    private void OpenAppointmentDialog(AppointmentRecord? existing = null)
    {
        if (!RequireSubscribed("appointments")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Admin)) return;
        var clientMap = Data.Clients.ToDictionary(x => $"{x.ClientName} — {x.PetName} ({x.Id})", x => x, StringComparer.Ordinal);
        if (clientMap.Count == 0)
        {
            System.Windows.MessageBox.Show(this, "Add a client and patient profile before booking an appointment.", "Client profile needed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            return;
        }
        var selectedDisplay = existing is null
            ? clientMap.Keys.First()
            : clientMap.FirstOrDefault(x => x.Value.Id == existing.ClientId || (Same(x.Value.ClientName, existing.ClientName) && Same(x.Value.PetName, existing.PetName))).Key ?? clientMap.Keys.First();
        var veterinarianOptions = _master.GetStaff(_session.TenantId, UserRole.Veterinarian)
            .Where(x => x.IsActive)
            .Select(x => x.FullName.Trim())
            .Append(existing?.Veterinarian ?? string.Empty)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (veterinarianOptions.Length == 0)
        {
            System.Windows.MessageBox.Show(this, "Add or activate a veterinarian account before booking an appointment.", "Veterinarian needed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            return;
        }
        var dialog = new RecordDialog(this, existing is null ? "Book appointment" : "Update appointment",
            "Record the visit details needed by the front desk and care team.",
            [
                new("client", "Client & patient", FieldKind.Choice, selectedDisplay, clientMap.Keys.ToArray()),
                new("service", "Service", FieldKind.Choice, existing?.Service ?? "Annual wellness exam", ["Annual wellness exam", "Core vaccination", "Dermatology follow-up", "Dental assessment", "Senior care assessment", "Nail trim & wellness"]),
                new("date", "Date", FieldKind.Date, existing?.Date ?? DateTime.Today),
                new("time", "Appointment time", FieldKind.Time12, existing?.Time ?? "09:00", Help: "Choose the hour, minutes, and AM or PM."),
                new("vet", "Veterinarian", FieldKind.Choice, existing?.Veterinarian ?? veterinarianOptions[0], veterinarianOptions),
                new("status", "Status", FieldKind.Choice, existing?.Status ?? "Scheduled", ["Scheduled", "Confirmed", "Checked in", "Pending", "Completed", "Cancelled"]),
                new("notes", "Appointment notes", FieldKind.Multiline, existing?.Notes, Required: false, SpanColumns: true)
            ]);
        if (dialog.ShowModal() != true) return;

        var client = clientMap[dialog.Text("client")];
        var record = existing ?? new AppointmentRecord { Id = _store.NextId("AP", 2093, Data.Appointments.Count) };
        record.ClientId = client.Id; record.ClientName = client.ClientName; record.PetName = client.PetName; record.Service = dialog.Text("service");
        record.Date = dialog.Date("date") ?? DateTime.Today; record.Time = dialog.Text("time"); record.Veterinarian = dialog.Text("vet");
        record.Status = dialog.Text("status"); record.Notes = dialog.Text("notes");
        if (existing is null) Data.Appointments.Add(record);
        PersistAndRefresh("appointments", "▣", existing is null ? "Appointment booked" : "Appointment updated", $"{record.PetName} · {record.Service}");
    }

    private void OpenInquiryDialog(InquiryRecord? existing = null)
    {
        if (!RequireSubscribed("inquiries")) return;
        if (_session.Role != UserRole.Receptionist) return;
        const string manualOption = "(New lead / enter manually)";
        var clientMap = BuildRegisteredClientChoices(out var clientLabels, manualOption);
        var matchedClientLabel = existing is null
            ? manualOption
            : clientMap.FirstOrDefault(x => Same(x.Value.ClientName, existing.ClientName) && (string.IsNullOrWhiteSpace(existing.PetName) || Same(x.Value.PetName, existing.PetName))).Key ?? manualOption;

        var dialog = new RecordDialog(this, existing is null ? "Log client inquiry" : "Inquiry record",
            "Choose a registered client to auto-fill their profile, or keep 'New lead' to log an unregistered caller.",
            [
                new("registeredClient", "Registered client (auto-fill)", FieldKind.Choice, matchedClientLabel, clientLabels, Required: false,
                    Help: "Any client added in Client profiles appears here immediately and fills name, contact, pet, and consent.", SpanColumns: true),
                new("client", "Client or lead name", Value: existing?.ClientName, Help: "Use the registered client name when available, or enter the caller's name for a new lead."),
                new("contact", "Contact detail", Value: existing?.Contact, Help: "Enter the phone number, email address, or Messenger name used for the response."),
                new("pet", "Patient name", Value: existing?.PetName, Required: false, Help: "Optional when the caller has not registered a patient yet."),
                new("channel", "Inquiry channel", FieldKind.Choice, existing?.Channel ?? "Phone", ["Phone", "Website", "Messenger", "Email", "Walk-in", "SMS"]),
                new("category", "Category", FieldKind.Choice, existing?.Category ?? "Appointment", ["Appointment", "New client", "Post-visit care", "Billing", "Services & pricing", "Promotion", "Other"]),
                new("priority", "Priority", FieldKind.Choice, existing?.Priority ?? "Medium", ["Low", "Medium", "High", "Urgent"], Help: "Urgent concerns should be escalated to the clinical team."),
                new("subject", "Subject", Value: existing?.Subject, SpanColumns: true),
                new("details", "Conversation details", FieldKind.Multiline, existing?.Details, Help: "Capture the question, guidance given, and any promise made.", SpanColumns: true),
                new("preferred", "Preferred response channel", FieldKind.Choice, existing?.PreferredChannel ?? "SMS", ["Phone", "SMS", "Email", "Messenger"]),
                new("followUp", "Follow-up date", FieldKind.Date, existing?.FollowUpDate ?? DateTime.Today.AddDays(1), Required: false, Help: "Required for Follow-up status. Urgent open inquiries must be followed up today."),
                new("status", "Status", FieldKind.Choice, existing?.Status ?? "New", ["New", "Open", "Follow-up", "Resolved", "Closed"]),
                new("owner", "Assigned owner", Value: existing?.Owner ?? _session.Name),
                new("consent", "Client consented to receive service follow-up messages on the preferred response channel.", FieldKind.CheckBox, existing?.CommunicationConsent ?? false, Required: false, SpanColumns: true)
            ],
            validate: ValidateInquiry,
            onFieldChanged: (key, dlg) =>
            {
                if (key is not ("registeredClient" or "preferred")) return;
                if (!clientMap.TryGetValue(dlg.CurrentText("registeredClient"), out var selected)) return;
                if (key == "registeredClient")
                {
                    dlg.SetText("client", selected.ClientName);
                    dlg.SetText("pet", selected.PetName);
                    dlg.SetBool("consent", selected.MarketingConsent);
                    if (ClientEmailService.IsValidAddress(selected.Email) && !PromotionWorkflowService.HasValidPhone(selected.Phone))
                        dlg.SetChoice("preferred", "Email");
                }
                var preferred = dlg.CurrentText("preferred");
                var bestContact = preferred == "Email" && ClientEmailService.IsValidAddress(selected.Email)
                    ? selected.Email.Trim()
                    : PromotionWorkflowService.HasValidPhone(selected.Phone)
                        ? selected.Phone.Trim()
                        : selected.Email.Trim();
                if (!string.IsNullOrWhiteSpace(bestContact))
                    dlg.SetText("contact", bestContact);
            });
        if (dialog.ShowModal() != true) return;

        var duplicate = Data.Inquiries.FirstOrDefault(x => x != existing && x.Status is not "Resolved" and not "Closed" &&
            string.Equals(x.Contact.Trim(), dialog.Text("contact").Trim(), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Subject.Trim(), dialog.Text("subject").Trim(), StringComparison.OrdinalIgnoreCase));
        if (duplicate is not null && System.Windows.MessageBox.Show(this,
            $"A similar open inquiry already exists ({duplicate.Id}). Save another record anyway?",
            "Possible duplicate inquiry", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
            return;

        var record = existing ?? new InquiryRecord { Id = _store.NextId("INQ", 3022, Data.Inquiries.Count), Created = DateTime.Today };
        record.ClientName = dialog.Text("client"); record.Contact = dialog.Text("contact"); record.PetName = dialog.Text("pet");
        record.Channel = dialog.Text("channel"); record.Category = dialog.Text("category"); record.Priority = dialog.Text("priority");
        record.Subject = dialog.Text("subject"); record.Details = dialog.Text("details"); record.PreferredChannel = dialog.Text("preferred");
        record.Status = dialog.Text("status");
        record.FollowUpDate = record.Status is "Resolved" or "Closed" ? null : dialog.Date("followUp");
        record.Owner = dialog.Text("owner");
        record.CommunicationConsent = dialog.Bool("consent");
        if (existing is null) Data.Inquiries.Insert(0, record);
        PersistAndRefresh("inquiries", "✉", existing is null ? "Inquiry logged" : "Inquiry updated", $"{record.ClientName} · {record.Category}");
    }

    private static string? ValidateInquiry(IReadOnlyDictionary<string, object?> values)
    {
        var status = Convert.ToString(values["status"]) ?? string.Empty;
        var priority = Convert.ToString(values["priority"]) ?? string.Empty;
        var preferred = Convert.ToString(values["preferred"]) ?? string.Empty;
        var contact = (Convert.ToString(values["contact"]) ?? string.Empty).Trim();
        var followUp = values["followUp"] as DateTime?;

        if (preferred == "Email" && !MailAddress.TryCreate(contact, out _))
            return "Enter a valid email address for an email response.";
        if (preferred is "Phone" or "SMS" && contact.Count(char.IsDigit) < 7)
            return "Enter a valid phone number for a phone or SMS response.";
        if (status == "Follow-up" && followUp is null)
            return "Choose a follow-up date before setting this inquiry to Follow-up.";
        if (status is "New" or "Open" or "Follow-up" && followUp?.Date < DateTime.Today)
            return "Choose today or a future date for an open inquiry follow-up.";
        if (priority == "Urgent" && status is not ("Resolved" or "Closed") && followUp?.Date != DateTime.Today)
            return "Urgent open inquiries need a follow-up date of today so they appear in the immediate queue.";
        return null;
    }

    private void OpenFeedbackDialog(FeedbackRecord? existing = null)
    {
        if (!RequireSubscribed("feedback")) return;
        const string manualOption = "(Enter manually)";
        var clientMap = BuildRegisteredClientChoices(out var clientLabels, manualOption);
        var matchedClientLabel = existing is null
            ? manualOption
            : clientMap.FirstOrDefault(x => Same(x.Value.ClientName, existing.ClientName) && Same(x.Value.PetName, existing.PetName)).Key ?? manualOption;

        var dialog = new RecordDialog(this, existing is null ? "Record complaint or feedback" : "Review complaint or feedback",
            "Capture the client experience, ownership, escalation, and promised follow-up in one record.",
            [
                new("registeredClient", "Registered client (auto-fill)", FieldKind.Choice, matchedClientLabel, clientLabels, Required: false,
                    Help: "Select any registered client to auto-fill name, email/phone, patient, and consent.", SpanColumns: true),
                new("client", "Client name", Value: existing?.ClientName),
                new("contact", "Contact detail", Value: existing?.Contact, Help: "Use the phone number, email address, or Messenger name the client expects PawCare to use."),
                new("pet", "Patient name", Value: existing?.PetName),
                new("caseType", "Case type", FieldKind.Choice, existing?.CaseType ?? "Complaint", ["Complaint", "Feedback", "Compliment"]),
                new("channel", "Collection channel", FieldKind.Choice, existing?.Channel ?? "Phone", ["Phone", "Email", "SMS", "Messenger", "Website", "Walk-in"]),
                new("rating", "Rating", FieldKind.Choice, (existing?.Rating ?? 5).ToString(), ["5", "4", "3", "2", "1"]),
                new("category", "Category", FieldKind.Choice, existing?.Category ?? "Service", ["Service", "Veterinarian", "Wait time", "Billing", "Facilities", "Follow-up"]),
                new("priority", "Priority", FieldKind.Choice, existing?.Priority ?? "Medium", ["Low", "Medium", "High", "Urgent"], Help: "Urgent complaints should be escalated to the manager immediately."),
                new("status", "Status", FieldKind.Choice, existing?.Status ?? "Open", ["Open", "Escalated", "Reviewed", "Closed"]),
                new("escalation", "Escalation", FieldKind.Choice, existing?.Escalation ?? "None", ["None", "Manager review", "Urgent"]),
                new("owner", "Assigned owner", Value: existing?.Owner ?? _session.Name, Help: "The person accountable for the next client update."),
                new("followUp", "Follow-up date", FieldKind.Date, existing?.FollowUpDate ?? DateTime.Today.AddDays(1), Required: false, Help: "Required while a case is escalated; use today for urgent concerns."),
                new("lastContact", "Last client contact", FieldKind.ReadOnly, existing?.LastContact ?? "Not contacted", Required: false),
                new("comment", "Client narrative", FieldKind.Multiline, existing?.Comment, Help: "Record the client’s concern or feedback in their own words and any immediate response given.", SpanColumns: true),
                new("resolution", "Resolution and internal notes", FieldKind.Multiline, existing?.ResolutionNotes, Required: false, Help: "Document investigation, actions promised, and the final resolution.", SpanColumns: true),
                new("consent", "Client consents to be contacted about this complaint or feedback case.", FieldKind.CheckBox, existing?.ConsentToFollowUp ?? false, Required: false, SpanColumns: true),
                new("autoEmail", existing is null
                    ? "Send an automated acknowledgement email to the client upon saving (requires consent and valid email)."
                    : "Send an automated status update email to the client upon saving (requires consent and valid email).",
                    FieldKind.CheckBox, false, Required: false, SpanColumns: true)
            ],
            validate: ValidateFeedbackCase,
            onFieldChanged: (key, dlg) =>
            {
                if (key != "registeredClient") return;
                if (!clientMap.TryGetValue(dlg.CurrentText("registeredClient"), out var selected)) return;
                dlg.SetText("client", selected.ClientName);
                dlg.SetText("pet", selected.PetName);
                var bestContact = ClientEmailService.IsValidAddress(selected.Email)
                    ? selected.Email.Trim()
                    : selected.Phone.Trim();
                if (!string.IsNullOrWhiteSpace(bestContact))
                    dlg.SetText("contact", bestContact);
                dlg.SetBool("consent", selected.MarketingConsent);
            });
        if (dialog.ShowModal() != true) return;
        var record = existing ?? new FeedbackRecord { Id = _store.NextId("FB", 513, Data.Feedback.Count), Date = DateTime.Today };
        record.ClientName = dialog.Text("client"); record.Contact = dialog.Text("contact"); record.PetName = dialog.Text("pet");
        record.CaseType = dialog.Text("caseType"); record.Channel = dialog.Text("channel"); record.Rating = int.Parse(dialog.Text("rating"));
        record.Category = dialog.Text("category"); record.Priority = dialog.Text("priority"); record.Status = dialog.Text("status");
        record.Escalation = dialog.Text("escalation"); record.Owner = dialog.Text("owner"); record.FollowUpDate = dialog.Date("followUp");
        record.Comment = dialog.Text("comment"); record.ResolutionNotes = dialog.Text("resolution"); record.ConsentToFollowUp = dialog.Bool("consent");
        if (record.Escalation != "None" && record.Status == "Open") record.Status = "Escalated";
        if (record.Status is "Reviewed" or "Closed") record.FollowUpDate = null;
        if (existing is null) Data.Feedback.Insert(0, record);
        var destination = _session.Role == UserRole.Receptionist ? "feedback-intake" : "feedback";
        PersistAndRefresh(destination, "△", existing is null ? $"{record.CaseType} recorded" : $"{record.CaseType} updated", $"{record.ClientName} · {record.Category} · {record.Priority}");
        if (dialog.Bool("autoEmail"))
            TrySendAutomaticFeedbackEmailAsync(record, existing is null, destination);
    }

    private static string? ValidateFeedbackCase(IReadOnlyDictionary<string, object?> values)
    {
        var status = Convert.ToString(values["status"]) ?? string.Empty;
        var caseType = Convert.ToString(values["caseType"]) ?? string.Empty;
        var priority = Convert.ToString(values["priority"]) ?? string.Empty;
        var escalation = Convert.ToString(values["escalation"]) ?? string.Empty;
        var owner = Convert.ToString(values["owner"]) ?? string.Empty;
        var resolution = Convert.ToString(values["resolution"]) ?? string.Empty;
        var followUp = values["followUp"] as DateTime?;

        if (status == "Closed" && string.IsNullOrWhiteSpace(resolution))
            return "Record the investigation, action taken, and final resolution before closing this case.";
        if (caseType == "Complaint" && priority == "Urgent" && escalation == "None")
            return "Choose Manager review or Urgent escalation for an urgent complaint.";
        if (status == "Escalated" || escalation != "None")
        {
            if (string.IsNullOrWhiteSpace(owner)) return "Assign an owner before escalating this case.";
            if (followUp is null) return "Choose the next client follow-up date before escalating this case.";
        }
        if (status is "Open" or "Escalated" && followUp?.Date < DateTime.Today)
            return "Choose today or a future date for an open case follow-up.";
        if (priority == "Urgent" && status is not ("Reviewed" or "Closed") && followUp?.Date != DateTime.Today)
            return "Urgent cases need a follow-up date of today.";
        return null;
    }
}

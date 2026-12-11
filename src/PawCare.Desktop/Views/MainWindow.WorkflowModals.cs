using System.Runtime.InteropServices;
using System.Windows;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private void OpenClientRecordModal(ClientRecord client)
    {
        var visits = Data.Appointments
            .Where(x => x.ClientId == client.Id || Same(x.ClientName, client.ClientName) && Same(x.PetName, client.PetName))
            .OrderByDescending(x => x.Date)
            .Take(5)
            .Select(x => $"{x.Visit} - {x.Service} - {x.Status}")
            .ToArray();
        var clinical = Data.Consultations
            .Where(x => Same(x.ClientName, client.ClientName) && Same(x.PetName, client.PetName))
            .OrderByDescending(x => x.Date)
            .FirstOrDefault();

        var dialog = new RecordDialog(this, $"{client.PetName}'s patient record",
            "Owner contact, patient identity, and recent care context are shown together without changing the source record.",
            [
                new("owner", "Client / owner", FieldKind.ReadOnly, client.ClientName),
                new("patient", "Patient", FieldKind.ReadOnly, client.PetName),
                new("phone", "Phone", FieldKind.ReadOnly, EmptyLabel(client.Phone)),
                new("email", "Email", FieldKind.ReadOnly, EmptyLabel(client.Email)),
                new("species", "Species and breed", FieldKind.ReadOnly, $"{EmptyLabel(client.Species)} / {EmptyLabel(client.Breed)}"),
                new("sex", "Sex", FieldKind.ReadOnly, EmptyLabel(client.Sex)),
                new("birthday", "Birthday", FieldKind.ReadOnly, client.Birthday?.ToString("MMM d, yyyy") ?? "Not recorded"),
                new("lastVisit", "Last visit", FieldKind.ReadOnly, client.LastVisit?.ToString("MMM d, yyyy") ?? "No completed visit recorded"),
                new("weight", "Weight (kg)", FieldKind.ReadOnly, EmptyLabel(client.WeightKg)),
                new("microchip", "Microchip / Tag #", FieldKind.ReadOnly, EmptyLabel(client.MicrochipNumber)),
                new("allergies", "Allergies / Medical alerts", FieldKind.ReadOnly, client.ClinicalAlerts, SpanColumns: true),
                new("visits", "Recent appointment history", FieldKind.ReadOnlyMultiline, visits.Length == 0 ? "No appointment history found." : string.Join(Environment.NewLine, visits), SpanColumns: true),
                new("clinical", "Latest clinical summary", FieldKind.ReadOnlyMultiline,
                    clinical is null ? "No consultation record found." : $"{clinical.Date:MMM d, yyyy} - {clinical.Summary}\nTreatment: {EmptyLabel(clinical.TreatmentPlan)}\nFollow-up: {EmptyLabel(clinical.FollowUpPlan)}", SpanColumns: true)
            ], "Close", showCancel: false);
        dialog.ShowModal();
    }

    private async void OpenClientContactModal(ClientRecord? client)
    {
        if (client is null) { ShowSelectionRequired("client profile"); return; }
        var channels = ContactChannels(client.Email);
        if (channels.Count == 0)
        {
            ShowWorkflowNotice("Gmail address needed", "This client profile has no valid email address on file. Ask the receptionist to update the client's email first.");
            return;
        }

        var dialog = new RecordDialog(this, "Prepare client Gmail follow-up",
            "Review the message below. PawCare sends follow-ups automatically when Gmail SMTP is configured, or opens a local email draft.",
            [
                new("client", "Client and patient", FieldKind.ReadOnly, $"{client.ClientName} - {client.PetName}", SpanColumns: true),
                new("channel", "Contact channel", FieldKind.Choice, channels[0], channels),
                new("destination", "Gmail / Email address", FieldKind.ReadOnly, ContactSummary(client.Email)),
                new("subject", "Subject", Value: $"PawCare follow-up for {client.PetName}", SpanColumns: true),
                new("message", "Email message", FieldKind.Multiline,
                    $"Hello {client.ClientName}, this is {_session.Name} from PawCare. We are following up regarding {client.PetName}. Please reply if you have any questions or would like to schedule a visit.", SpanColumns: true)
            ], "Prepare email");
        if (dialog.ShowModal() != true) return;

        if (!await ReviewAndSendDraftAsync(new ClientEmailDraft(client.Email.Trim(), dialog.Text("subject"), dialog.Text("message")), "Review client email", $"Client follow-up - {client.ClientName}"))
            return;

        _store.AddActivity("message", "Client Gmail follow-up sent", $"{client.ClientName} - Email");
        _store.Save();
    }

    private void OpenManagerInquiryModal(InquiryRecord inquiry)
    {
        var dialog = new RecordDialog(this, "Review inquiry follow-up",
            "Confirm priority, ownership, and the next promised response. The original conversation remains visible for context.",
            [
                new("subject", "Subject", FieldKind.ReadOnly, inquiry.Subject, SpanColumns: true),
                new("client", "Client and contact", FieldKind.ReadOnly, inquiry.ClientContact),
                new("patient", "Patient", FieldKind.ReadOnly, EmptyLabel(inquiry.PetName)),
                new("details", "Conversation record", FieldKind.ReadOnlyMultiline, inquiry.Details, SpanColumns: true),
                new("preferred", "Preferred response channel", FieldKind.ReadOnly, inquiry.PreferredChannel),
                new("consent", "Service follow-up consent", FieldKind.ReadOnly, inquiry.CommunicationConsent ? "Recorded" : "Not recorded"),
                new("priority", "Priority", FieldKind.Choice, inquiry.Priority, ["Low", "Medium", "High", "Urgent"]),
                new("status", "Status", FieldKind.Choice, inquiry.Status, ["New", "Open", "Follow-up", "Resolved", "Closed"]),
                new("owner", "Assigned owner", Value: inquiry.Owner, Help: "Name the person accountable for the next response."),
                new("followUp", "Next response date", FieldKind.Date, inquiry.FollowUpDate ?? DateTime.Today, Required: false),
                new("lastContact", "Last recorded contact", FieldKind.ReadOnly, inquiry.LastContact, Required: false)
            ], "Save review", ValidateManagerInquiry);
        if (dialog.ShowModal() != true) return;

        inquiry.Priority = dialog.Text("priority");
        inquiry.Status = dialog.Text("status");
        inquiry.Owner = dialog.Text("owner");
        inquiry.FollowUpDate = inquiry.Status is "Resolved" or "Closed" ? null : dialog.Date("followUp");
        PersistAndRefresh("inquiries", "message", "Inquiry follow-up reviewed", $"{inquiry.ClientName} - {inquiry.Status}");
    }

    private static string? ValidateManagerInquiry(IReadOnlyDictionary<string, object?> values)
    {
        var status = Convert.ToString(values["status"]) ?? string.Empty;
        var priority = Convert.ToString(values["priority"]) ?? string.Empty;
        var owner = Convert.ToString(values["owner"]) ?? string.Empty;
        var followUp = values["followUp"] as DateTime?;
        if (status is not ("Resolved" or "Closed") && string.IsNullOrWhiteSpace(owner))
            return "Assign an owner while this inquiry remains open.";
        if (status == "Follow-up" && followUp is null)
            return "Choose the next response date for a follow-up inquiry.";
        if (status is "New" or "Open" or "Follow-up" && followUp?.Date < DateTime.Today)
            return "Choose today or a future date for the next client response.";
        if (priority == "Urgent" && status is not ("Resolved" or "Closed") && followUp?.Date != DateTime.Today)
            return "Urgent inquiries require a response date of today.";
        return null;
    }

    private async void OpenInquiryContactModal(InquiryRecord? inquiry)
    {
        if (inquiry is null) { ShowSelectionRequired("inquiry"); return; }
        if (!inquiry.CommunicationConsent)
        {
            ShowWorkflowNotice("Follow-up consent needed", "This inquiry does not contain recorded service follow-up consent. Ask the receptionist to confirm and record consent before contacting the client.");
            return;
        }
        var profile = Data.Clients.FirstOrDefault(x => Same(x.ClientName, inquiry.ClientName));
        var email = ClientEmailService.IsValidAddress(inquiry.Contact) ? inquiry.Contact : profile?.Email ?? string.Empty;
        var channels = ContactChannels(email);
        if (channels.Count == 0)
        {
            ShowWorkflowNotice("Gmail address needed", "No valid email address was found for this inquiry. Update the inquiry contact or client profile email first.");
            return;
        }
        var dialog = new RecordDialog(this, "Contact inquiry client via Gmail",
            "Prepare the promised follow-up and record its outcome. PawCare sends automatically when Gmail SMTP is configured.",
            [
                new("client", "Client", FieldKind.ReadOnly, inquiry.ClientName),
                new("subject", "Inquiry", FieldKind.ReadOnly, inquiry.Subject),
                new("channel", "Response channel", FieldKind.Choice, channels[0], channels),
                new("destination", "Gmail / Email address", FieldKind.ReadOnly, ContactSummary(email)),
                new("message", "Response", FieldKind.Multiline,
                    $"Hello {inquiry.ClientName}, this is {_session.Name} from PawCare following up about {inquiry.Subject}. {inquiry.Details}", SpanColumns: true),
                new("outcome", "Contact outcome", FieldKind.Choice, "Response prepared", ["Response prepared", "Reached - awaiting decision", "Reached - follow-up scheduled", "Unable to reach"]),
                new("followUp", "Next follow-up", FieldKind.Date, inquiry.FollowUpDate ?? DateTime.Today.AddDays(1), Required: false)
            ], "Send & record contact");
        if (dialog.ShowModal() != true) return;

        if (!await ReviewAndSendDraftAsync(new ClientEmailDraft(email.Trim(), $"PawCare follow-up: {inquiry.Subject}", dialog.Text("message")), "Review inquiry email", $"Inquiry follow-up - {inquiry.ClientName}"))
            return;

        inquiry.LastContactChannel = "Email";
        inquiry.LastContactOutcome = dialog.Text("outcome");
        inquiry.LastContactUtc = DateTime.UtcNow;
        inquiry.Owner = string.IsNullOrWhiteSpace(inquiry.Owner) ? _session.Name : inquiry.Owner;
        inquiry.Status = inquiry.Status is "Resolved" or "Closed" ? inquiry.Status : "Follow-up";
        inquiry.FollowUpDate = inquiry.Status is "Resolved" or "Closed" ? null : dialog.Date("followUp");
        PersistAndRefresh("inquiries", "message", "Inquiry Gmail contact recorded", $"{inquiry.ClientName} - Email - {inquiry.LastContactOutcome}");
    }

    private async void OpenFeedbackContactModal(FeedbackRecord? feedback)
    {
        if (feedback is null) { ShowSelectionRequired("client case"); return; }
        if (!feedback.ConsentToFollowUp)
        {
            ShowWorkflowNotice("Follow-up consent needed", "Open this case and record the client's consent for service follow-up before preparing contact.");
            return;
        }

        var profile = Data.Clients.FirstOrDefault(x => Same(x.ClientName, feedback.ClientName) && Same(x.PetName, feedback.PetName))
            ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, feedback.ClientName));
        var email = ClientEmailService.IsValidAddress(feedback.Contact) ? feedback.Contact : profile?.Email ?? string.Empty;
        var channels = ContactChannels(email);
        if (channels.Count == 0)
        {
            ShowWorkflowNotice("Gmail address needed", "No valid email address was found for this client case. Update the client profile or case email first.");
            return;
        }

        var message = feedback.Status == "Escalated"
            ? $"Hello {feedback.ClientName}, this is {_session.Name}, the manager at PawCare. I am following up personally regarding your {feedback.Category.ToLowerInvariant()} concern for {feedback.PetName}. We are reviewing the case and would like to discuss the next steps with you."
            : $"Hello {feedback.ClientName}, this is {_session.Name} from PawCare. Thank you for sharing feedback about {feedback.PetName}. We would like to follow up and make sure your concern is addressed.";
        var dialog = new RecordDialog(this, "Contact client via Gmail",
            "Use the recorded consent and case context to send an automated Gmail follow-up, then document the result.",
            [
                new("case", "Case", FieldKind.ReadOnly, $"{feedback.CaseType} - {feedback.Category} - {feedback.Priority}"),
                new("client", "Client and patient", FieldKind.ReadOnly, $"{feedback.ClientName} - {feedback.PetName}"),
                new("channel", "Contact channel", FieldKind.Choice, channels[0], channels),
                new("destination", "Gmail / Email address", FieldKind.ReadOnly, ContactSummary(email)),
                new("message", "Email message", FieldKind.Multiline, message, SpanColumns: true),
                new("outcome", "Contact outcome", FieldKind.Choice, "Response prepared", ["Response prepared", "Reached - resolution explained", "Reached - follow-up scheduled", "Unable to reach"]),
                new("followUp", "Next follow-up", FieldKind.Date, feedback.FollowUpDate ?? DateTime.Today.AddDays(1), Required: false),
                new("notes", "Manager contact notes", FieldKind.Multiline, string.Empty, Required: false, Help: "Record facts discussed, commitments made, or why the client could not be reached.", SpanColumns: true)
            ], "Send & record contact", values => values["outcome"]?.ToString() == "Reached - follow-up scheduled" && values["followUp"] is null
                ? "Choose the date promised to the client." : null);
        if (dialog.ShowModal() != true) return;

        if (!await ReviewAndSendDraftAsync(new ClientEmailDraft(email.Trim(), $"PawCare case follow-up: {feedback.PetName}", dialog.Text("message")), "Review case follow-up email", $"{feedback.CaseType} follow-up - {feedback.ClientName}"))
            return;

        feedback.LastContactChannel = "Email";
        feedback.LastContactOutcome = dialog.Text("outcome");
        feedback.LastContactUtc = DateTime.UtcNow;
        feedback.Owner = string.IsNullOrWhiteSpace(feedback.Owner) ? _session.Name : feedback.Owner;
        feedback.FollowUpDate = dialog.Date("followUp");
        if (feedback.Escalation != "None" && feedback.Status == "Open") feedback.Status = "Escalated";
        var contactNote = $"[{DateTime.Now:MMM d, yyyy h:mm tt}] Email - {feedback.LastContactOutcome}. {dialog.Text("notes")}".Trim();
        feedback.ResolutionNotes = string.IsNullOrWhiteSpace(feedback.ResolutionNotes) ? contactNote : $"{feedback.ResolutionNotes}{Environment.NewLine}{contactNote}";
        PersistAndRefresh("feedback", "message", "Client Gmail contact recorded", $"{feedback.ClientName} - Email - {feedback.LastContactOutcome}");
    }

    private void ShowWorkflowNotice(string title, string message)
    {
        var dialog = new RecordDialog(this, title, "PawCare kept your current workspace and record selection unchanged.",
            [new("message", "Details", FieldKind.ReadOnlyMultiline, message, SpanColumns: true)], "Close", showCancel: false);
        dialog.ShowModal();
    }

    private static List<string> ContactChannels(string email) =>
        ClientEmailService.IsValidAddress(email) ? ["Email"] : [];

    private static string ContactSummary(string email) =>
        ClientEmailService.IsValidAddress(email) ? $"Gmail / Email: {email.Trim()}" : "No valid email recorded";

    private static string EmptyLabel(string? value) => string.IsNullOrWhiteSpace(value) ? "Not recorded" : value.Trim();
}

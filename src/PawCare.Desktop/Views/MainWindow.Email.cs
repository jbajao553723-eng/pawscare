using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private async void OpenReminderEmail(ReminderRecord? reminder)
    {
        if (!RequireSubscribed("reminders")) return;
        if (reminder is null) { ShowEmailNotice("Select a reminder first.", MessageBoxImage.Information); return; }
        if (reminder.Channel != "Email") { ShowEmailNotice("This reminder uses another channel. Use 'Copy handoff' for SMS, Phone, or Messenger, or edit the reminder channel to Email.", MessageBoxImage.Warning); return; }
        var client = ResolveReminderClient(reminder);
        if (client is null || !ClientEmailService.IsValidAddress(client.Email)) { ShowEmailNotice("Add a matching client profile with a valid email address first.", MessageBoxImage.Warning); return; }
        var sentDirectly = await TryReviewAndSendDraftAsync(() => ClientEmailService.Reminder(client, reminder), "Review reminder email", $"Reminder · {reminder.Type}");
        if (sentDirectly && EmailDeliveryService.IsConfigured && reminder.Status != "Sent")
        {
            reminder.Status = "Sent";
            reminder.SentUtc = DateTime.UtcNow;
            _selectedReminderId = reminder.Id;
            PersistAndRefresh("reminders", "♢", "Reminder email sent", $"{reminder.Type} · {reminder.ClientName}");
        }
    }

    private async void OpenAppointmentEmail(AppointmentRecord? appointment)
    {
        if (!RequireSubscribed("appointments")) return;
        if (appointment is null)
        {
            ShowEmailNotice("Select an appointment first.", MessageBoxImage.Information);
            return;
        }

        var client = Data.Clients.FirstOrDefault(x => x.Id == appointment.ClientId)
            ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, appointment.ClientName) && Same(x.PetName, appointment.PetName));
        if (client is null)
        {
            ShowEmailNotice("No matching client profile was found. Link this appointment to a client profile with an email address first.", MessageBoxImage.Warning);
            return;
        }

        await TryReviewAndSendDraftAsync(
            () => ClientEmailService.AppointmentReminder(client, appointment),
            "Review appointment reminder",
            $"Appointment reminder · {appointment.PetName}");
    }

    private async void OpenPromotionEmail(PromotionRecord? promotion)
    {
        if (!RequireSubscribed("promotions")) return;
        if (promotion is null)
        {
            ShowEmailNotice("Select a promotional offer first.", MessageBoxImage.Information);
            return;
        }
        if (!PromotionWorkflowService.CanDeliverEmail(promotion, DateTime.Today))
        {
            ShowEmailNotice("The offer must be approved, active, within its scheduled dates, and include email delivery.", MessageBoxImage.Warning);
            return;
        }

        var hasConsentedEmailClients = Data.Clients.Any(x => x.MarketingConsent && ClientEmailService.IsValidAddress(x.Email));
        if (!hasConsentedEmailClients)
        {
            ShowEmailNotice("There are no client profiles with both a valid email address and promotional consent. Add or update a client profile first.", MessageBoxImage.Warning);
            return;
        }

        var smtpConfigured = EmailDeliveryService.IsConfigured;
        var picker = new PromotionRecipientPickerDialog(this, promotion, Data, smtpConfigured);
        if (picker.ShowModal() != true || picker.SelectedClient is not { } client) return;

        if (!await TryReviewAndSendDraftAsync(
            () => ClientEmailService.PromotionOffer(client, promotion),
            "Review promotional email",
            $"Promotional offer · {promotion.Name}")) return;

        if (!smtpConfigured)
        {
            var sent = MessageBox.Show(this, "After sending the draft in your email app, choose Yes to record this client as reached. Choose No if you did not send it.",
                "Confirm campaign delivery", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (sent != MessageBoxResult.Yes) return;
        }

        var added = PromotionWorkflowService.RecordContactedClients(promotion, [client.Id]);
        _selectedPromotionId = promotion.Id;
        var summary = added > 0
            ? $"{promotion.Name} · {added} new client reached"
            : $"{promotion.Name} · resent to already-reached client";
        PersistAndRefresh("promotions", "message", smtpConfigured ? "Promotional email sent" : "Individual campaign email recorded", summary);
    }

    private void OpenCampaignDelivery(PromotionRecord? promotion)
    {
        if (!RequireSubscribed("promotions")) return;
        if (promotion is null) { ShowEmailNotice("Select a promotional offer first.", MessageBoxImage.Information); return; }
        if (!PromotionWorkflowService.CanDeliver(promotion, DateTime.Today))
        {
            var reason = promotion.Approval != "Approved"
                ? "Submit and approve this campaign before preparing delivery."
                : promotion.Status == "Scheduled"
                    ? $"Start this approved campaign on or after {promotion.StartDate:MMMM d, yyyy} before preparing delivery."
                    : promotion.Status == "Completed"
                        ? "This campaign is already completed and can no longer be delivered."
                        : $"This campaign's schedule ended on {promotion.EndDate:MMMM d, yyyy}. Complete it or duplicate it for a new cycle.";
            ShowEmailNotice(reason, MessageBoxImage.Warning);
            return;
        }

        var supportsEmail = promotion.Channel.Contains("Email", StringComparison.OrdinalIgnoreCase);
        var supportsSms = promotion.Channel.Contains("SMS", StringComparison.OrdinalIgnoreCase);
        if (supportsEmail && supportsSms)
        {
            var stats = PromotionWorkflowService.GetAudienceStats(Data, promotion, DateTime.Today);
            var emailVerb = EmailDeliveryService.IsConfigured ? "Automated Email batch" : "Email batch (BCC)";
            var emailChoice = $"{emailVerb} — {stats.RemainingEmailCount} remaining";
            var smsChoice = $"SMS handoff batch — {stats.RemainingSmsCount} remaining";
            var defaultChoice = stats.RemainingEmailCount > 0 || stats.RemainingSmsCount == 0 ? emailChoice : smsChoice;
            var modeDialog = new RecordDialog(this, "Choose campaign delivery channel",
                $"\"{promotion.Name}\" supports both Email and SMS. Choose which consented batch to deliver now.",
                [
                    new("mode", "Delivery method", FieldKind.Choice, defaultChoice, [emailChoice, smsChoice], SpanColumns: true),
                    new("summary", "Audience readiness", FieldKind.ReadOnly,
                        $"{stats.EligibleCount} consented eligible · {stats.ContactedCount} already contacted · {stats.RemainingTotalCount} remaining", SpanColumns: true)
                ], "Continue");
            if (modeDialog.ShowModal() != true) return;
            if (modeDialog.Text("mode") == emailChoice) OpenCampaignEmail(promotion);
            else OpenCampaignSmsHandoff(promotion);
            return;
        }

        if (supportsEmail) OpenCampaignEmail(promotion);
        else if (supportsSms) OpenCampaignSmsHandoff(promotion);
        else ShowEmailNotice("This campaign does not have a supported delivery channel. Edit it and choose Email, SMS, or SMS + Email.", MessageBoxImage.Warning);
    }

    private async void OpenCampaignEmail(PromotionRecord? promotion)
    {
        if (!RequireSubscribed("promotions")) return;
        if (promotion is null) { ShowEmailNotice("Select a promotional offer first.", MessageBoxImage.Information); return; }
        if (!PromotionWorkflowService.CanDeliverEmail(promotion, DateTime.Today))
        {
            ShowEmailNotice("Approve and start this campaign within its scheduled dates, and make sure its channel includes email.", MessageBoxImage.Warning);
            return;
        }

        var stats = PromotionWorkflowService.GetAudienceStats(Data, promotion, DateTime.Today);
        var recipients = PromotionWorkflowService.RemainingEmailRecipients(Data, promotion, DateTime.Today);
        if (recipients.Count == 0)
        {
            var message = stats.ValidEmailCount == 0
                ? "No consented clients with valid email addresses match this audience segment."
                : $"All {stats.ValidEmailCount} eligible email recipient{(stats.ValidEmailCount == 1 ? " has" : "s have")} already been recorded as contacted for this campaign.";
            ShowEmailNotice(message, MessageBoxImage.Information);
            return;
        }

        var emailSettings = EmailSettingsStore.Load();
        if (emailSettings.IsConfigured)
        {
            var batches = recipients.Chunk(25).ToArray();
            var choices = Enumerable.Range(1, batches.Length).Select(x => $"Batch {x} of {batches.Length} ({batches[x - 1].Length} personalized emails)").ToArray();
            var previewList = string.Join(Environment.NewLine, recipients.Take(8).Select(x => $"• {x.ClientName} ({x.PetName}) <{x.Email.Trim()}>"))
                + (recipients.Count > 8 ? $"{Environment.NewLine}…and {recipients.Count - 8} more." : string.Empty);
            var dialog = new RecordDialog(this, "Send automated promotional emails",
                $"PawCare will send personalized emails automatically from {emailSettings.SenderName} <{emailSettings.SenderEmail}>. Reach is recorded only for confirmed deliveries.",
                [
                    new("batch", "Recipient batch", FieldKind.Choice, choices[0], choices, SpanColumns: true),
                    new("subject", "Email subject", FieldKind.ReadOnly, $"PawCare offer: {promotion.Name} — {promotion.OfferValue}", SpanColumns: true),
                    new("recipients", "Consented recipients queued", FieldKind.ReadOnlyMultiline, previewList, SpanColumns: true)
                ], "Send batch now");
            if (dialog.ShowModal() != true) return;
            var index = Array.IndexOf(choices, dialog.Text("batch"));
            if (index < 0) return;

            var batch = batches[index];
            CampaignEmailBatchResult result;
            var previousCursor = Cursor;
            Cursor = Cursors.Wait;
            try
            {
                result = await EmailDeliveryService.SendPromotionBatchAsync(promotion, batch, emailSettings);
            }
            catch (InvalidOperationException exception)
            {
                ShowEmailNotice(exception.Message, MessageBoxImage.Error);
                return;
            }
            finally
            {
                Cursor = previousCursor;
            }

            var added = result.SentClientIds.Count > 0
                ? PromotionWorkflowService.RecordContactedClients(promotion, result.SentClientIds)
                : 0;
            _selectedPromotionId = promotion.Id;
            if (added > 0)
                PersistAndRefresh("promotions", "message", "Automated campaign emails sent", $"{promotion.Name} · {added} clients reached");

            var report = $"Sent {result.SentClientIds.Count} of {batch.Length} personalized email{(batch.Length == 1 ? "" : "s")} from {emailSettings.SenderEmail}.";
            if (result.Failures.Count > 0)
            {
                var failedLines = string.Join(Environment.NewLine, result.Failures.Take(8).Select(f => $"• {f.ClientName} ({f.Email}): {f.Error}"));
                report += $"{Environment.NewLine}{Environment.NewLine}Failed ({result.Failures.Count}) — not counted in reach:{Environment.NewLine}{failedLines}";
            }
            ShowWorkflowNotice(result.Failures.Count == 0 ? "Campaign emails delivered" : "Campaign batch partially delivered", report);
            return;
        }

        // Fallback to manual mailto BCC when SMTP is not configured
        var manualBatches = recipients.Chunk(15).ToArray();
        var manualChoices = Enumerable.Range(1, manualBatches.Length).Select(x => $"Batch {x} of {manualBatches.Length} ({manualBatches[x - 1].Length} recipients)").ToArray();
        var manualDialog = new RecordDialog(this, "Prepare consented email batch", $"{recipients.Count} eligible email recipients have not yet been contacted. Each draft uses BCC to protect client addresses.",
            [new("batch", "Recipient batch", FieldKind.Choice, manualChoices[0], manualChoices, SpanColumns: true)], "Open email draft");
        if (manualDialog.ShowModal() != true) return;
        var manualIndex = Array.IndexOf(manualChoices, manualDialog.Text("batch"));
        if (manualIndex < 0) return;
        var draft = ClientEmailService.PromotionCampaign(promotion);
        var manualBatch = manualBatches[manualIndex];
        var query = $"bcc={Uri.EscapeDataString(string.Join(',', manualBatch.Select(x => x.Email.Trim())))}&subject={Uri.EscapeDataString(draft.Subject)}&body={Uri.EscapeDataString(draft.Body)}";
        try
        {
            Process.Start(new ProcessStartInfo { FileName = $"mailto:?{query}", UseShellExecute = true });
            var sent = MessageBox.Show(this, "The protected BCC draft is open in your email app. After you send it, choose Yes to record this batch as reached. Choose No if you did not send it.",
                "Confirm campaign delivery", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (sent != MessageBoxResult.Yes) return;
            var added = PromotionWorkflowService.RecordContactedClients(promotion, manualBatch.Select(x => x.Id));
            _selectedPromotionId = promotion.Id;
            PersistAndRefresh("promotions", "message", "Campaign email batch recorded", $"{promotion.Name} · {added} clients reached");
        }
        catch (System.ComponentModel.Win32Exception)
        { ShowEmailNotice("No default email application could open this campaign draft.", MessageBoxImage.Error); }
    }

    private void OpenCampaignSmsHandoff(PromotionRecord promotion)
    {
        if (!RequireSubscribed("promotions")) return;
        if (!PromotionWorkflowService.CanDeliverSms(promotion, DateTime.Today))
        {
            ShowEmailNotice("Approve and start this campaign within its scheduled dates, and make sure its channel includes SMS.", MessageBoxImage.Warning);
            return;
        }

        var stats = PromotionWorkflowService.GetAudienceStats(Data, promotion, DateTime.Today);
        var recipients = PromotionWorkflowService.RemainingSmsRecipients(Data, promotion, DateTime.Today);
        if (recipients.Count == 0)
        {
            var message = stats.ValidPhoneCount == 0
                ? "No consented clients with valid phone numbers match this audience segment."
                : $"All {stats.ValidPhoneCount} eligible SMS recipient{(stats.ValidPhoneCount == 1 ? " has" : "s have")} already been recorded as contacted for this campaign.";
            ShowEmailNotice(message, MessageBoxImage.Information);
            return;
        }

        var batches = recipients.Chunk(25).ToArray();
        var choices = Enumerable.Range(1, batches.Length).Select(x => $"Batch {x} of {batches.Length} ({batches[x - 1].Length} recipients)").ToArray();
        var dialog = new RecordDialog(this, "Prepare consented SMS batch", "Copy a deduplicated recipient list and message for your approved SMS provider, then confirm only after sending.",
            [new("batch", "Recipient batch", FieldKind.Choice, choices[0], choices, SpanColumns: true)], "Copy SMS handoff");
        if (dialog.ShowModal() != true) return;
        var index = Array.IndexOf(choices, dialog.Text("batch"));
        if (index < 0) return;
        var batch = batches[index];
        var handoff = $"Recipients:\r\n{string.Join("\r\n", batch.Select(x => $"{x.Phone.Trim()} — {x.ClientName}"))}\r\n\r\nMessage:\r\n{ClientEmailService.PromotionSmsMessage(promotion)}";
        try
        {
            Clipboard.SetText(handoff);
            var sent = MessageBox.Show(this, "The SMS recipient list and message were copied. After sending them through your approved provider, choose Yes to record this batch as reached.",
                "Confirm campaign delivery", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (sent != MessageBoxResult.Yes) return;
            var added = PromotionWorkflowService.RecordContactedClients(promotion, batch.Select(x => x.Id));
            _selectedPromotionId = promotion.Id;
            PersistAndRefresh("promotions", "message", "Campaign SMS batch recorded", $"{promotion.Name} · {added} clients reached");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowEmailNotice("Windows could not copy the SMS handoff. Try again after closing another clipboard application.", MessageBoxImage.Error);
        }
    }

    private async void OpenFeedbackEmail(FeedbackRecord? feedback)
    {
        if (feedback is null)
        {
            ShowEmailNotice("Select a feedback or escalation case first.", MessageBoxImage.Information);
            return;
        }
        if (!feedback.ConsentToFollowUp)
        {
            ShowEmailNotice("This case does not have client consent for follow-up. Open the case and record consent before contacting the client.", MessageBoxImage.Warning);
            return;
        }

        var client = ResolveFeedbackClient(feedback);
        if (client is null)
        {
            ShowEmailNotice("No valid client email was found. Add an email to the matching client profile or to this case's contact field.", MessageBoxImage.Warning);
            return;
        }

        var sent = await TryReviewAndSendDraftAsync(
            () => ClientEmailService.FeedbackFollowUp(client, feedback),
            feedback.Status == "Escalated" ? "Review escalation follow-up" : "Review feedback follow-up",
            $"{feedback.CaseType} follow-up · {feedback.ClientName} · {feedback.Status}");
        if (!sent || !EmailDeliveryService.IsConfigured) return;

        feedback.LastContactChannel = "Email";
        feedback.LastContactOutcome = $"Automated {feedback.Status.ToLowerInvariant()} update emailed";
        feedback.LastContactUtc = DateTime.UtcNow;
        var destination = _session.Role == UserRole.Receptionist ? "feedback-intake" : "feedback";
        PersistAndRefresh(destination, "message", "Feedback update emailed", $"{feedback.ClientName} · {feedback.Status}");
    }

    private async void TrySendAutomaticFeedbackEmailAsync(FeedbackRecord feedback, bool isNewCase, string destinationPage)
    {
        if (!feedback.ConsentToFollowUp)
        {
            ShowEmailNotice("The case was saved, but no email was sent because follow-up consent is not checked.", MessageBoxImage.Information);
            return;
        }
        var client = ResolveFeedbackClient(feedback);
        if (client is null)
        {
            ShowEmailNotice("The case was saved, but no valid client email address was found in the case contact or client profile.", MessageBoxImage.Warning);
            return;
        }
        if (!EmailDeliveryService.IsConfigured)
        {
            ShowEmailNotice("The case was saved, but automated SMTP email is not configured yet. Ask an administrator to configure Email settings.", MessageBoxImage.Warning);
            return;
        }

        ClientEmailDraft draft;
        try
        {
            draft = isNewCase
                ? ClientEmailService.FeedbackAcknowledgement(client, feedback)
                : ClientEmailService.FeedbackFollowUp(client, feedback);
        }
        catch (InvalidOperationException exception)
        {
            ShowEmailNotice(exception.Message, MessageBoxImage.Warning);
            return;
        }

        var previousCursor = Cursor;
        Cursor = Cursors.Wait;
        EmailSendResult result;
        try
        {
            result = await EmailDeliveryService.SendAsync(draft);
        }
        finally
        {
            Cursor = previousCursor;
        }

        if (!result.Success)
        {
            ShowEmailNotice($"The case was saved, but automatic email delivery failed: {result.ErrorMessage}", MessageBoxImage.Error);
            return;
        }

        feedback.LastContactChannel = "Email";
        feedback.LastContactOutcome = isNewCase ? "Auto-acknowledgement emailed" : $"Automated {feedback.Status.ToLowerInvariant()} update emailed";
        feedback.LastContactUtc = DateTime.UtcNow;
        PersistAndRefresh(destinationPage, "message", isNewCase ? "Feedback acknowledgement emailed" : "Feedback update emailed", $"{feedback.ClientName} · {result.Recipient}");
        ShowWorkflowNotice("Automated email sent", $"Sent {(isNewCase ? "an acknowledgement" : "a status update")} email automatically to {result.Recipient}.");
    }

    private async void OpenEmailSettingsDialog()
    {
        if (_session.Role != UserRole.Admin) return;
        var current = EmailSettingsStore.Load();
        var dialog = new RecordDialog(this, "Automated email settings (Gmail SMTP)",
            "Configure Gmail SMTP with a 16-character App Password. Credentials are stored locally encrypted with Windows DPAPI.",
            [
                new("enabled", "Enable automated SMTP email delivery (when unchecked, PawCare opens local email drafts instead).", FieldKind.CheckBox, current.Enabled, Required: false, SpanColumns: true),
                new("senderName", "Sender display name", Value: current.SenderName),
                new("senderEmail", "Gmail / sender address", Value: current.SenderEmail),
                new("host", "SMTP server", Value: string.IsNullOrWhiteSpace(current.SmtpHost) ? "smtp.gmail.com" : current.SmtpHost),
                new("port", "SMTP port", FieldKind.Number, current.SmtpPort <= 0 ? 587 : current.SmtpPort),
                new("password", "Gmail App Password", Value: string.Empty, Required: !current.HasPassword,
                    Help: current.HasPassword ? "An encrypted App Password is already saved. Leave blank to keep it, or paste a new 16-character App Password to replace it." : "Paste your 16-character Gmail App Password (spaces are removed automatically).", SpanColumns: true),
                new("testRecipient", "Send a test email to (optional)", Value: string.Empty, Required: false,
                    Help: "Enter an email address to verify live Gmail delivery right after saving.", SpanColumns: true)
            ],
            "Save settings",
            values =>
            {
                var enabled = values["enabled"] is true;
                var sender = Convert.ToString(values["senderEmail"])?.Trim() ?? string.Empty;
                var testTo = Convert.ToString(values["testRecipient"])?.Trim() ?? string.Empty;
                if (enabled && !ClientEmailService.IsValidAddress(sender))
                    return "Enter a valid Gmail / sender email address.";
                if (!string.IsNullOrWhiteSpace(testTo) && !ClientEmailService.IsValidAddress(testTo))
                    return "Enter a valid test recipient email address, or leave it blank.";
                return null;
            });
        if (dialog.ShowModal() != true) return;

        current.Enabled = dialog.Bool("enabled");
        current.SenderName = dialog.Text("senderName");
        current.SenderEmail = dialog.Text("senderEmail");
        current.SmtpHost = dialog.Text("host");
        current.SmtpPort = dialog.Number("port");
        current.UseSsl = true;

        var newPassword = dialog.Text("password");
        try
        {
            EmailSettingsStore.Save(current, string.IsNullOrWhiteSpace(newPassword) ? null : newPassword);
        }
        catch (Exception exception)
        {
            ShowEmailNotice($"Could not save email settings: {exception.Message}", MessageBoxImage.Error);
            return;
        }

        var testRecipient = dialog.Text("testRecipient");
        if (!string.IsNullOrWhiteSpace(testRecipient))
        {
            var previousCursor = Cursor;
            Cursor = Cursors.Wait;
            EmailSendResult result;
            try
            {
                result = await EmailDeliveryService.SendTestEmailAsync(testRecipient, current);
            }
            finally
            {
                Cursor = previousCursor;
            }

            if (result.Success)
                ShowWorkflowNotice("Email settings saved & test delivered", $"A test email was sent successfully from {current.SenderEmail} to {result.Recipient}.");
            else
                ShowEmailNotice($"Settings were saved, but the test email failed: {result.ErrorMessage}", MessageBoxImage.Error);
        }
        else
        {
            ShowWorkflowNotice("Email settings saved", current.IsConfigured
                ? $"Automated Gmail SMTP delivery is active for {current.SenderName} <{current.SenderEmail}>."
                : "Email settings updated. Automated SMTP delivery is currently disabled or incomplete.");
        }

        Navigate(_activePage);
    }

    private ClientRecord? ResolveFeedbackClient(FeedbackRecord feedback)
    {
        var profile = Data.Clients.FirstOrDefault(x => Same(x.ClientName, feedback.ClientName) && Same(x.PetName, feedback.PetName))
            ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, feedback.ClientName));
        if (profile is not null && ClientEmailService.IsValidAddress(profile.Email)) return profile;
        if (!ClientEmailService.IsValidAddress(feedback.Contact)) return null;

        return new ClientRecord
        {
            ClientName = feedback.ClientName,
            PetName = feedback.PetName,
            Email = feedback.Contact.Trim()
        };
    }

    private async Task<bool> TryReviewAndSendDraftAsync(Func<ClientEmailDraft> draftFactory, string title, string activityDetail)
    {
        try
        {
            return await ReviewAndSendDraftAsync(draftFactory(), title, activityDetail);
        }
        catch (InvalidOperationException exception)
        {
            ShowEmailNotice(exception.Message, MessageBoxImage.Warning);
            return false;
        }
    }

    private async Task<bool> ReviewAndSendDraftAsync(ClientEmailDraft draft, string title, string activityDetail)
    {
        var settings = EmailSettingsStore.Load();
        var useSmtp = settings.IsConfigured;
        var dialog = new RecordDialog(this, title,
            useSmtp
                ? $"Review the message below. PawCare will send it automatically from {settings.SenderName} <{settings.SenderEmail}>."
                : "Review the recipient and message. PawCare will open this draft in the computer's default email application; press Send there to deliver it.",
            [
                new("to", "Client email", FieldKind.ReadOnly, draft.To, SpanColumns: true),
                new("subject", "Subject", Value: draft.Subject, SpanColumns: true),
                new("body", "Message", FieldKind.Multiline, draft.Body, SpanColumns: true)
            ],
            useSmtp ? "Send email now" : "Open email draft");
        if (dialog.ShowModal() != true) return false;

        var reviewed = new ClientEmailDraft(dialog.Text("to"), dialog.Text("subject"), dialog.Text("body"));
        if (useSmtp)
        {
            var previousCursor = Cursor;
            Cursor = Cursors.Wait;
            EmailSendResult result;
            try
            {
                result = await EmailDeliveryService.SendAsync(reviewed, settings);
            }
            finally
            {
                Cursor = previousCursor;
            }

            if (!result.Success)
            {
                ShowEmailNotice($"PawCare could not send the email: {result.ErrorMessage}", MessageBoxImage.Error);
                return false;
            }

            _store.AddActivity("message", "Email sent", $"{activityDetail} · {reviewed.To}");
            _store.Save();
            ShowWorkflowNotice("Email sent", $"Delivered automatically from {settings.SenderEmail} to {reviewed.To}.");
            return true;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = ClientEmailService.CreateMailToUri(reviewed).AbsoluteUri,
                UseShellExecute = true
            });
            _store.AddActivity("message", "Email draft opened", $"{activityDetail} · {reviewed.To}");
            _store.Save();
            ShowEmailNotice("The email draft was opened for final review. Press Send in your email application to deliver it to the client.", MessageBoxImage.Information);
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ShowEmailNotice("PawCare could not open an email draft. Confirm that Outlook, Windows Mail, or another default email application is configured, or enable automated Gmail SMTP in Email settings.", MessageBoxImage.Error);
            return false;
        }
    }

    private void ShowEmailNotice(string message, MessageBoxImage icon) =>
        ShowWorkflowNotice(icon == MessageBoxImage.Error ? "Client email unavailable" : "Client email", message);

    private static bool Same(string? left, string? right) =>
        string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}

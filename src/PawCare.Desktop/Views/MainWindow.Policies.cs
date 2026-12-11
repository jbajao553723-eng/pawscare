using System.ComponentModel;
using System.Globalization;
using System.Windows;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private static void ApplyViewSort(ICollectionView view, params (string Property, ListSortDirection Direction)[] sorts)
    {
        using (view.DeferRefresh())
        {
            view.SortDescriptions.Clear();
            foreach (var (property, direction) in sorts)
                view.SortDescriptions.Add(new SortDescription(property, direction));
        }
    }

    private static string FormatFilterSummary(ICollectionView view, int totalCount, string noun)
    {
        var shown = view.Cast<object>().Count();
        return shown == totalCount
            ? $"{totalCount} {noun}{(totalCount == 1 ? "" : "s")}"
            : $"Showing {shown} of {totalCount} {noun}{(totalCount == 1 ? "" : "s")}";
    }

    private static int PriorityWeight(string? priority) => priority switch
    {
        "Urgent" => 0,
        "High" => 1,
        "Medium" => 2,
        _ => 3
    };

    private void OpenClinicPoliciesDialog()
    {
        var hasPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        var hasInventory = PageIncluded("inventory");
        var handbook = ClinicPolicyService.BuildPolicyHandbookText(hasPromotions, hasInventory);

        var dialog = new RecordDialog(this, "PawCare Clinic Policies",
            $"Active clinic operational rules for {_session.TenantName} ({_session.Title}).",
            [
                new("handbook", "Enforced veterinary clinic policies", FieldKind.ReadOnlyMultiline, handbook, SpanColumns: true)
            ],
            "Close",
            showCancel: false);
        dialog.ShowModal();
    }

    private void OpenCancelAppointmentDialog(AppointmentRecord? appointment)
    {
        if (appointment is null) { ShowSelectionRequired("appointment"); return; }
        if (!RequireSubscribed("appointments")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Manager or UserRole.Admin)) return;

        var evalCancel = ClinicPolicyService.EvaluateCancellation(appointment, Data.Billing, _session.Role, "Cancelled", DateTime.Now);
        if (!evalCancel.IsAllowed)
        {
            ShowWorkflowNotice("Cancellation not allowed", evalCancel.BlockReason ?? "This appointment cannot be cancelled.");
            return;
        }

        var canBillFee = PageIncluded("billing");
        var fields = new List<FieldDefinition>
        {
            new("visit", "Appointment", FieldKind.ReadOnly, $"{appointment.Id} · {appointment.Visit} · {appointment.ClientPatient}", SpanColumns: true),
            new("policy", "Applicable clinic policy", FieldKind.ReadOnlyMultiline, evalCancel.PolicySummary, SpanColumns: true),
            new("targetStatus", "Cancellation type", FieldKind.Choice, "Cancelled", ["Cancelled", "No-show"]),
            new("reasonCategory", "Reason category", FieldKind.Choice, "Client requested cancellation",
                ["Client requested cancellation", "Client rescheduled", "Client did not arrive (No-show)", "Pet medical emergency", "Clinic / vet schedule conflict", "Other"]),
            new("reason", "Detailed reason (required for clinic record)", FieldKind.Multiline, "",
                Help: "Record why the visit was cancelled or missed (at least 5 characters).", SpanColumns: true)
        };

        if (evalCancel.CanWaiveFee)
        {
            fields.Add(new("waiveFee", "Waive late-cancellation / no-show policy fee (Manager / Admin authority)", FieldKind.CheckBox, false, Required: false, SpanColumns: true));
        }
        if (canBillFee)
        {
            fields.Add(new("createFeeBill", $"Create an unpaid ₱{ClinicPolicyService.LateCancellationFee:N0} policy-fee invoice if a fee applies", FieldKind.CheckBox, false, Required: false, SpanColumns: true));
        }

        var dialog = new RecordDialog(this, "Cancel appointment or mark No-show",
            "PawCare enforces the 24-hour free cancellation window and logs an audit trail for every cancelled or missed visit.",
            fields,
            confirmLabel: "Confirm cancellation",
            validate: values =>
            {
                var statusChoice = Convert.ToString(values["targetStatus"]) ?? "Cancelled";
                var currentEval = ClinicPolicyService.EvaluateCancellation(appointment, Data.Billing, _session.Role, statusChoice, DateTime.Now);
                var reasonText = (Convert.ToString(values["reason"]) ?? string.Empty).Trim();
                var waive = values.TryGetValue("waiveFee", out var w) && w is true;
                return ClinicPolicyService.ValidateCancellationSubmission(currentEval, reasonText, waive, _session.Role);
            },
            onFieldChanged: (key, dlg) =>
            {
                if (key == "reasonCategory")
                {
                    var cat = dlg.CurrentText("reasonCategory");
                    if (cat.Contains("No-show", StringComparison.OrdinalIgnoreCase))
                        dlg.SetChoice("targetStatus", "No-show");
                    if (string.IsNullOrWhiteSpace(dlg.CurrentText("reason")))
                        dlg.SetText("reason", cat);
                }
            });

        if (dialog.ShowModal() != true) return;

        var finalStatus = dialog.Text("targetStatus");
        var finalEval = ClinicPolicyService.EvaluateCancellation(appointment, Data.Billing, _session.Role, finalStatus, DateTime.Now);
        var waiveFee = finalEval.CanWaiveFee && dialog.Bool("waiveFee");
        var appliedFee = waiveFee ? 0m : finalEval.RecommendedFee;
        var fullReason = $"{dialog.Text("reasonCategory")}: {dialog.Text("reason").Trim()}";

        ClinicPolicyService.ApplyCancellation(appointment, finalStatus, fullReason, appliedFee, _session.Name, DateTime.UtcNow);

        if (canBillFee && appliedFee > 0m && dialog.Bool("createFeeBill"))
        {
            var feeBill = new BillingRecord
            {
                Id = _store.NextId("BIL", 1001, Data.Billing.Count),
                Date = DateTime.Today,
                ClientId = appointment.ClientId,
                ClientName = appointment.ClientName,
                PetName = appointment.PetName,
                AppointmentId = appointment.Id,
                Service = finalStatus == "No-show" ? "No-show policy fee" : "Late cancellation fee",
                Description = $"{finalStatus} fee for {appointment.Id} ({appointment.Visit})",
                SubtotalAmount = appliedFee,
                DiscountAmount = 0m,
                FinalAmount = appliedFee,
                PaymentMethod = "Cash",
                PaymentStatus = "Unpaid",
                HandledBy = _session.Name,
                Notes = fullReason,
                CreatedUtc = DateTime.UtcNow
            };
            Data.Billing.Insert(0, feeBill);
        }

        PersistAndRefresh("appointments", "calendar",
            finalStatus == "No-show" ? "Appointment marked No-show" : "Appointment cancelled",
            appliedFee > 0 ? $"{appointment.PetName} · Policy fee ₱{appliedFee:N0}" : $"{appointment.PetName} · No fee");

        if (finalEval.HasPaidInvoice)
        {
            ShowWorkflowNotice("Linked paid invoice found",
                $"Appointment {appointment.Id} was marked {finalStatus}, and linked invoice {finalEval.PaidInvoiceId} is currently marked Paid.\n\nOpen Billing & payments → Refund / Void to issue a refund if the client is owed money back.");
        }
    }

    private void OpenRefundOrVoidBillingDialog(BillingRecord? bill)
    {
        if (bill is null) { ShowSelectionRequired("billing transaction"); return; }
        if (!RequireSubscribed("billing")) return;

        var defaultAction = bill.PaymentStatus == "Unpaid" ? "Voided" : "Refunded";
        var evaluation = ClinicPolicyService.EvaluateRefundOrVoid(bill, _session.Role, defaultAction, DateTime.Today);
        if (!evaluation.IsAllowed)
        {
            ShowWorkflowNotice("Policy approval required", evaluation.BlockReason ?? "This invoice cannot be refunded or voided.");
            return;
        }

        string[] actionChoices = bill.PaymentStatus == "Unpaid"
            ? ["Voided"]
            : ["Refunded", "Voided"];

        static bool TryParseAmount(object? raw, out decimal value)
        {
            var text = (Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty).Replace("₱", string.Empty).Replace(",", string.Empty).Trim();
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
        }

        var fields = new List<FieldDefinition>
        {
            new("invoice", "Invoice", FieldKind.ReadOnly, $"{bill.Id} · {bill.DateDisplay} · {bill.ClientPatient} · {bill.FinalDisplay}", SpanColumns: true),
            new("policy", "Refund & void policy", FieldKind.ReadOnlyMultiline, evaluation.PolicySummary, SpanColumns: true),
            new("action", "Adjustment type", FieldKind.Choice, defaultAction, actionChoices)
        };
        if (bill.PaymentStatus != "Unpaid")
        {
            fields.Add(new("refundAmount", "Refund amount (₱)", FieldKind.Text, bill.FinalAmount.ToString("0.00", CultureInfo.InvariantCulture),
                Help: $"Full or partial refund up to ₱{bill.FinalAmount:N2}. Ignored when Voiding."));
        }
        fields.Add(new("reason", "Refund / void reason (required)", FieldKind.Multiline, "",
            Help: "Required for clinic audit trail and printed on the official receipt (min 6 characters).", SpanColumns: true));

        var dialog = new RecordDialog(this, $"Refund or void invoice {bill.Id}",
            "Refunding or voiding a paid invoice reverses any redeemed promo claim and logs a full audit trail.",
            fields,
            confirmLabel: "Apply adjustment",
            validate: values =>
            {
                var action = Convert.ToString(values["action"]) ?? defaultAction;
                var eval = ClinicPolicyService.EvaluateRefundOrVoid(bill, _session.Role, action, DateTime.Today);
                var amount = 0m;
                if (action == "Refunded" && (!values.TryGetValue("refundAmount", out var rawAmt) || !TryParseAmount(rawAmt, out amount)))
                    return "Enter a valid peso amount to refund (for example, 1200.00).";
                var reason = Convert.ToString(values["reason"]) ?? string.Empty;
                return ClinicPolicyService.ValidateRefundOrVoidSubmission(eval, action, amount, reason);
            });

        if (dialog.ShowModal() != true) return;

        var chosenAction = dialog.Text("action");
        var refundAmount = 0m;
        if (chosenAction == "Refunded")
            TryParseAmount(dialog.Text("refundAmount"), out refundAmount);

        BillingWorkflowService.ApplyRefundOrVoid(Data, bill, chosenAction, refundAmount, dialog.Text("reason"), _session.Role, _session.Name, DateTime.Now);

        var detail = chosenAction == "Refunded"
            ? $"{bill.Id} · Refunded ₱{bill.RefundedAmount:N2} ({bill.ClientName})"
            : $"{bill.Id} · Voided ({bill.ClientName})";
        PersistAndRefresh("billing", "₱", chosenAction == "Refunded" ? "Invoice refunded" : "Invoice voided", detail);
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public static partial class BillingWorkflowService
{
    public static readonly IReadOnlyDictionary<string, decimal> ServiceCatalog =
        new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["Annual wellness exam"] = 1200m,
            ["Core vaccination"] = 950m,
            ["Dermatology follow-up"] = 1500m,
            ["Dental assessment"] = 1800m,
            ["Senior care assessment"] = 2000m,
            ["Nail trim & wellness"] = 650m
        };

    public static decimal DefaultPriceForService(string? service)
    {
        if (!string.IsNullOrWhiteSpace(service) && ServiceCatalog.TryGetValue(service.Trim(), out var price))
            return price;
        return 1000m;
    }

    public static decimal CalculateDiscount(decimal subtotal, string? offerValue)
    {
        if (subtotal <= 0 || string.IsNullOrWhiteSpace(offerValue)) return 0m;
        var text = offerValue.Trim();
        if (text.Contains("free", StringComparison.OrdinalIgnoreCase))
            return subtotal;

        var percentMatch = PercentRegex().Match(text);
        if (percentMatch.Success && decimal.TryParse(percentMatch.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var pct))
            return Math.Clamp(Math.Round(subtotal * pct / 100m, 2, MidpointRounding.AwayFromZero), 0m, subtotal);

        var amountMatch = NumberRegex().Match(text.Replace(",", string.Empty));
        if (amountMatch.Success && decimal.TryParse(amountMatch.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var fixedAmount))
            return Math.Clamp(Math.Round(fixedAmount, 2, MidpointRounding.AwayFromZero), 0m, subtotal);

        return 0m;
    }

    public static string? ValidateBilling(
        decimal subtotal,
        decimal discount,
        PromotionRecord? selectedPromo,
        string paymentStatus,
        BillingRecord? existing,
        DateTime billDate)
    {
        if (subtotal < 0)
            return "Subtotal cannot be negative.";
        if (paymentStatus is "Paid" or "Partial" && subtotal <= 0)
            return "Enter a subtotal greater than ₱0.00 for a paid or partial bill.";
        if (discount < 0)
            return "Discount cannot be negative.";
        if (discount > subtotal)
            return "Discount cannot be larger than the subtotal.";

        if (selectedPromo is not null)
        {
            var sameAsExisting = existing is not null
                && !string.IsNullOrWhiteSpace(existing.PromotionId)
                && string.Equals(existing.PromotionId, selectedPromo.Id, StringComparison.OrdinalIgnoreCase);

            if (!sameAsExisting && !PromotionWorkflowService.CanDeliver(selectedPromo, billDate.Date))
                return $"Promotion {selectedPromo.Code} is not currently active and approved for {billDate:MMM d, yyyy}.";
        }

        return null;
    }

    public static void ApplyBillingTransaction(ClinicData data, BillingRecord bill, PromotionRecord? selectedPromo)
    {
        var error = ValidateBilling(bill.SubtotalAmount, bill.DiscountAmount, selectedPromo, bill.PaymentStatus, bill, bill.Date);
        if (!string.IsNullOrWhiteSpace(error))
            throw new InvalidOperationException(error);

        bill.FinalAmount = Math.Max(0m, Math.Round(bill.SubtotalAmount - bill.DiscountAmount, 2, MidpointRounding.AwayFromZero));

        var isPaidOrPartial = bill.PaymentStatus is "Paid" or "Partial";
        var samePromo = selectedPromo is not null
            && !string.IsNullOrWhiteSpace(bill.PromotionId)
            && string.Equals(bill.PromotionId, selectedPromo.Id, StringComparison.OrdinalIgnoreCase);

        // 1. Reconcile previous promotion claim if removed, changed, or voided/unpaid
        if (bill.PromotionClaimRecorded && (!isPaidOrPartial || !samePromo))
        {
            var previousPromo = data.Promotions.FirstOrDefault(x =>
                string.Equals(x.Id, bill.PromotionId, StringComparison.OrdinalIgnoreCase));
            if (previousPromo is not null && previousPromo.Claims > 0)
            {
                previousPromo.Claims--;
                previousPromo.Conversion = previousPromo.Reach == 0
                    ? 0
                    : (int)Math.Round(previousPromo.Claims * 100d / previousPromo.Reach);
            }
            bill.PromotionClaimRecorded = false;
        }

        // 2. Store current promotion metadata on the bill
        if (selectedPromo is not null)
        {
            bill.PromotionId = selectedPromo.Id;
            bill.PromotionCode = selectedPromo.Code;
            bill.PromotionName = selectedPromo.Name;
        }
        else
        {
            bill.PromotionId = string.Empty;
            bill.PromotionCode = string.Empty;
            bill.PromotionName = string.Empty;
        }

        // 3. Record verified promotion claim idempotently for Paid/Partial bills
        if (selectedPromo is not null && isPaidOrPartial && !bill.PromotionClaimRecorded)
        {
            if (!string.IsNullOrWhiteSpace(bill.ClientId))
                PromotionWorkflowService.RecordContactedClients(selectedPromo, [bill.ClientId]);
            if (selectedPromo.Reach <= selectedPromo.Claims)
                selectedPromo.Reach = selectedPromo.Claims + 1;
            PromotionWorkflowService.RecordClaims(selectedPromo, 1);
            bill.PromotionClaimRecorded = true;
        }

        // 4. Sync Client Retention (LastVisit) and linked appointment status
        if (isPaidOrPartial)
        {
            var client = data.Clients.FirstOrDefault(x =>
                (!string.IsNullOrWhiteSpace(bill.ClientId) && string.Equals(x.Id, bill.ClientId, StringComparison.OrdinalIgnoreCase))
                || string.Equals(x.ClientName, bill.ClientName, StringComparison.OrdinalIgnoreCase));
            if (client is not null && (!client.LastVisit.HasValue || bill.Date.Date > client.LastVisit.Value.Date))
                client.LastVisit = bill.Date.Date;

            if (bill.PaymentStatus == "Paid" && !string.IsNullOrWhiteSpace(bill.AppointmentId))
            {
                var appointment = data.Appointments.FirstOrDefault(x =>
                    string.Equals(x.Id, bill.AppointmentId, StringComparison.OrdinalIgnoreCase));
                if (appointment is not null && appointment.Status is "Checked in" or "Confirmed" or "Scheduled" or "Pending")
                    appointment.Status = "Completed";
            }
        }
    }

    public static void ApplyRefundOrVoid(
        ClinicData data,
        BillingRecord bill,
        string targetStatus,
        decimal refundAmount,
        string reason,
        UserRole actorRole,
        string actorName,
        DateTime asOfLocal)
    {
        var evaluation = ClinicPolicyService.EvaluateRefundOrVoid(bill, actorRole, targetStatus, asOfLocal);
        var error = ClinicPolicyService.ValidateRefundOrVoidSubmission(evaluation, targetStatus, refundAmount, reason);
        if (!string.IsNullOrWhiteSpace(error))
            throw new InvalidOperationException(error);

        bill.PaymentStatus = targetStatus;
        bill.RefundedAmount = string.Equals(targetStatus, "Refunded", StringComparison.OrdinalIgnoreCase)
            ? Math.Round(refundAmount, 2, MidpointRounding.AwayFromZero)
            : 0m;
        bill.RefundReason = reason.Trim();
        bill.RefundedBy = actorName;
        bill.RefundedUtc = DateTime.UtcNow;

        var auditNote = string.Equals(targetStatus, "Refunded", StringComparison.OrdinalIgnoreCase)
            ? $"[Refunded ₱{bill.RefundedAmount:N2} by {actorName}: {bill.RefundReason}]"
            : $"[Voided by {actorName}: {bill.RefundReason}]";
        bill.Notes = string.IsNullOrWhiteSpace(bill.Notes)
            ? auditNote
            : $"{bill.Notes.Trim()} | {auditNote}";

        // Reconcile promotion claims if a redeemed promo bill is refunded or voided
        if (bill.PromotionClaimRecorded && !string.IsNullOrWhiteSpace(bill.PromotionId))
        {
            var promo = data.Promotions.FirstOrDefault(x =>
                string.Equals(x.Id, bill.PromotionId, StringComparison.OrdinalIgnoreCase));
            if (promo is not null && promo.Claims > 0)
            {
                promo.Claims--;
                promo.Conversion = promo.Reach == 0
                    ? 0
                    : (int)Math.Round(promo.Claims * 100d / promo.Reach);
            }
            bill.PromotionClaimRecorded = false;
        }
    }

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*%")]
    private static partial Regex PercentRegex();

    [GeneratedRegex(@"(\d+(?:\.\d+)?)")]
    private static partial Regex NumberRegex();
}

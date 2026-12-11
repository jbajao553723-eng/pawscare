using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed record CancellationPolicyEvaluation(
    bool IsAllowed,
    string? BlockReason,
    bool IsLateCancellation,
    decimal RecommendedFee,
    bool CanWaiveFee,
    bool HasPaidInvoice,
    string? PaidInvoiceId,
    string PolicySummary);

public sealed record RefundPolicyEvaluation(
    bool IsAllowed,
    string? BlockReason,
    bool RequiresAdminOverride,
    int DaysSinceBilling,
    decimal MaxRefundableAmount,
    string PolicySummary);

public static class ClinicPolicyService
{
    public const int FreeCancellationNoticeHours = 24;
    public const decimal LateCancellationFee = 300m;
    public const decimal NoShowFee = 300m;
    public const int StandardRefundWindowDays = 7;
    public const int RepeatNoShowWarningThreshold = 2;

    public static DateTime CombineAppointmentDateTime(DateTime date, string? time)
    {
        if (!string.IsNullOrWhiteSpace(time) && TimeSpan.TryParse(time.Trim(), out var parsed))
            return date.Date.Add(parsed);
        return date.Date.AddHours(9);
    }

    public static string? ValidateAppointmentSlot(
        IEnumerable<AppointmentRecord> existingAppointments,
        AppointmentRecord? editing,
        string veterinarian,
        DateTime date,
        string time,
        string status)
    {
        if (status is "Cancelled" or "No-show") return null;
        if (string.IsNullOrWhiteSpace(veterinarian)) return "Choose a veterinarian for this appointment.";

        var conflict = existingAppointments.FirstOrDefault(x =>
            !ReferenceEquals(x, editing)
            && (editing is null || !string.Equals(x.Id, editing.Id, StringComparison.OrdinalIgnoreCase))
            && x.Status is not ("Cancelled" or "No-show")
            && x.Date.Date == date.Date
            && string.Equals(x.Time.Trim(), time.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Veterinarian.Trim(), veterinarian.Trim(), StringComparison.OrdinalIgnoreCase));

        if (conflict is not null)
            return $"Double-booking policy: {veterinarian} already has an active appointment ({conflict.Id} for {conflict.PetName}) on {date:MMM d, yyyy} at {time}. Pick another time slot or veterinarian.";

        return null;
    }

    public static int CountClientMissedVisits(IEnumerable<AppointmentRecord> appointments, string clientId, string clientName) =>
        appointments.Count(x =>
            (x.Status == "No-show" || (x.Status == "Cancelled" && x.CancellationFee > 0))
            && ((!string.IsNullOrWhiteSpace(clientId) && string.Equals(x.ClientId, clientId, StringComparison.OrdinalIgnoreCase))
                || string.Equals(x.ClientName, clientName, StringComparison.OrdinalIgnoreCase)));

    public static CancellationPolicyEvaluation EvaluateCancellation(
        AppointmentRecord appointment,
        IEnumerable<BillingRecord> billingRecords,
        UserRole actorRole,
        string targetStatus,
        DateTime asOfLocal)
    {
        if (appointment.Status == "Completed")
            return new CancellationPolicyEvaluation(false,
                "Completed visits cannot be cancelled. Use Billing → Refund / Void if a payment adjustment is required.",
                false, 0m, false, false, null, "Completed visits are locked from cancellation.");

        if (appointment.Status == targetStatus)
            return new CancellationPolicyEvaluation(false,
                $"This appointment is already marked as {targetStatus}.",
                false, appointment.CancellationFee, false, false, null, $"Already {targetStatus}.");

        var paidBill = billingRecords.FirstOrDefault(x =>
            string.Equals(x.AppointmentId, appointment.Id, StringComparison.OrdinalIgnoreCase)
            && x.PaymentStatus is "Paid" or "Partial");

        var visitDateTime = CombineAppointmentDateTime(appointment.Date, appointment.Time);
        var hoursUntilVisit = (visitDateTime - asOfLocal).TotalHours;
        var isNoShow = string.Equals(targetStatus, "No-show", StringComparison.OrdinalIgnoreCase);
        var isLate = isNoShow || hoursUntilVisit < FreeCancellationNoticeHours;
        var recommendedFee = isNoShow ? NoShowFee : isLate ? LateCancellationFee : 0m;
        var canWaive = actorRole is UserRole.Manager or UserRole.Admin;

        var summary = isNoShow
            ? $"No-show policy: standard ₱{NoShowFee:N2} no-show fee applies.{(canWaive ? " Manager/Admin may waive with reason." : " Fee waivers require Manager or Admin approval.")}"
            : isLate
                ? $"Late cancellation (<{FreeCancellationNoticeHours}h notice): standard ₱{LateCancellationFee:N2} fee applies.{(canWaive ? " Manager/Admin may waive with reason." : " Fee waivers require Manager or Admin approval.")}"
                : $"Free cancellation: cancelled with at least {FreeCancellationNoticeHours} hours notice (₱0.00 fee).";

        if (paidBill is not null)
            summary += $" Note: Linked paid invoice {paidBill.Id} ({paidBill.FinalDisplay}) must be handled via Billing → Refund / Void.";

        return new CancellationPolicyEvaluation(true, null, isLate, recommendedFee, canWaive, paidBill is not null, paidBill?.Id, summary);
    }

    public static string? ValidateCancellationSubmission(
        CancellationPolicyEvaluation evaluation,
        string reason,
        bool waiveFee,
        UserRole actorRole)
    {
        if (!evaluation.IsAllowed)
            return evaluation.BlockReason ?? "This appointment cannot be cancelled.";
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            return "Enter a clear cancellation or no-show reason (at least 5 characters) for clinic records.";
        if (waiveFee && evaluation.RecommendedFee > 0 && actorRole is not (UserRole.Manager or UserRole.Admin))
            return "Only a Clinic Manager or Admin/Owner can waive a late-cancellation or no-show fee.";
        return null;
    }

    public static void ApplyCancellation(
        AppointmentRecord appointment,
        string targetStatus,
        string reason,
        decimal appliedFee,
        string actorName,
        DateTime nowUtc)
    {
        appointment.Status = targetStatus;
        appointment.CancellationReason = reason.Trim();
        appointment.CancellationFee = Math.Max(0m, Math.Round(appliedFee, 2, MidpointRounding.AwayFromZero));
        appointment.CancelledBy = actorName;
        appointment.CancelledUtc = nowUtc;

        var policyTag = appliedFee > 0
            ? $"[{targetStatus}: {appointment.CancellationReason} · Policy fee ₱{appliedFee:N2}]"
            : $"[{targetStatus}: {appointment.CancellationReason} · No fee]";
        appointment.Notes = string.IsNullOrWhiteSpace(appointment.Notes)
            ? policyTag
            : $"{appointment.Notes.Trim()} | {policyTag}";
    }

    public static RefundPolicyEvaluation EvaluateRefundOrVoid(
        BillingRecord bill,
        UserRole actorRole,
        string action,
        DateTime asOfDate)
    {
        var isVoid = string.Equals(action, "Voided", StringComparison.OrdinalIgnoreCase);
        var daysElapsed = Math.Max(0, (asOfDate.Date - bill.Date.Date).Days);

        if (bill.PaymentStatus is "Refunded" or "Voided")
            return new RefundPolicyEvaluation(false, $"Invoice {bill.Id} is already {bill.PaymentStatus}.", false, daysElapsed, 0m, $"Already {bill.PaymentStatus}.");

        if (isVoid && bill.PaymentStatus == "Unpaid")
        {
            if (actorRole is not (UserRole.Receptionist or UserRole.Manager or UserRole.Admin))
                return new RefundPolicyEvaluation(false, "Your role cannot void billing transactions.", false, daysElapsed, 0m, "Unauthorized role.");
            return new RefundPolicyEvaluation(true, null, false, daysElapsed, 0m, "Unpaid invoice can be voided with a recorded reason.");
        }

        // Paid or Partial bills require Manager or Admin authority for Refunds or Voids
        if (actorRole is not (UserRole.Manager or UserRole.Admin))
            return new RefundPolicyEvaluation(false,
                "Clinic refund policy: Only a Clinic Manager or Admin/Owner can refund or void a paid invoice. Escalate this invoice to your Manager.",
                false, daysElapsed, bill.FinalAmount, "Manager or Admin approval required.");

        var pastWindow = daysElapsed > StandardRefundWindowDays;
        if (pastWindow && actorRole != UserRole.Admin)
            return new RefundPolicyEvaluation(false,
                $"7-day refund window policy: This invoice is {daysElapsed} days old (past the {StandardRefundWindowDays}-day standard window). Only the Admin/Owner can override and approve late refunds.",
                true, daysElapsed, bill.FinalAmount, "Requires Admin/Owner override.");

        var summary = isVoid
            ? $"Voiding paid invoice {bill.Id} ({bill.FinalDisplay}) will exclude it from clinic revenue and reverse any redeemed promo claim."
            : pastWindow
                ? $"Admin override ({daysElapsed} days old): Refunding up to {bill.FinalDisplay} will record the refund trail and reverse any redeemed promo claim."
                : $"Within {StandardRefundWindowDays}-day refund window ({daysElapsed}d old): Refunding up to {bill.FinalDisplay} will reverse any redeemed promo claim.";

        return new RefundPolicyEvaluation(true, null, pastWindow, daysElapsed, bill.FinalAmount, summary);
    }

    public static string? ValidateRefundOrVoidSubmission(
        RefundPolicyEvaluation evaluation,
        string targetStatus,
        decimal refundAmount,
        string reason)
    {
        if (!evaluation.IsAllowed)
            return evaluation.BlockReason ?? "This billing adjustment is not allowed under clinic policy.";
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 6)
            return "Enter a clear refund or void reason (at least 6 characters) for the audit trail.";
        if (string.Equals(targetStatus, "Refunded", StringComparison.OrdinalIgnoreCase))
        {
            if (refundAmount <= 0m)
                return "Enter a refund amount greater than ₱0.00.";
            if (refundAmount > evaluation.MaxRefundableAmount)
                return $"Refund amount cannot exceed the paid invoice total (₱{evaluation.MaxRefundableAmount:N2}).";
        }
        return null;
    }

    public static string BuildPolicyHandbookText(bool hasPromotions, bool hasInventory)
    {
        var lines = new List<string>
        {
            "1. APPOINTMENT CANCELLATION & NO-SHOW POLICY",
            $"   • Free cancellation: At least {FreeCancellationNoticeHours} hours before the scheduled visit (₱0.00 fee).",
            $"   • Late cancellation (<{FreeCancellationNoticeHours}h) or No-show: Standard ₱{LateCancellationFee:N2} clinic policy fee.",
            "   • Fee waivers: Only a Clinic Manager or Admin/Owner may waive fees (e.g., pet emergency) with a documented reason.",
            $"   • Repeat missed-visit alert: Clients with {RepeatNoShowWarningThreshold}+ prior no-shows/late cancels trigger a front-desk confirmation reminder.",
            "   • Double-booking guard: The same veterinarian cannot be booked for two active visits in the same date/time slot.",
            "",
            "2. BILLING REFUND & VOID POLICY",
            $"   • Standard refund window: Paid visits may be refunded within {StandardRefundWindowDays} days of billing date.",
            "   • Role approval: Receptionists may void unpaid drafts only. Refunds or voiding paid bills require Clinic Manager or Admin/Owner.",
            $"   • Late refunds (>{StandardRefundWindowDays} days): Require Admin/Owner override.",
            "   • Mandatory audit reason: Every refund or void requires a documented reason and prints on the clinic receipt."
        };

        if (hasPromotions)
        {
            lines.Add("");
            lines.Add("3. PROMOTIONS & CONSENT POLICY");
            lines.Add("   • Only Owner/Admin-approved active campaigns can be applied at checkout or sent via Gmail.");
            lines.Add("   • Refunding or voiding a promo bill automatically reverses the campaign claim count.");
            lines.Add("   • Promotional messages are sent only to clients with recorded marketing consent.");
        }

        if (hasInventory)
        {
            lines.Add("");
            lines.Add(hasPromotions ? "4. CLINICAL & INVENTORY SAFETY POLICY" : "3. CLINICAL & INVENTORY SAFETY POLICY");
            lines.Add("   • Expired vaccines and medications are automatically blocked from consultation stock deduction.");
            lines.Add("   • Patient allergy alerts are displayed to veterinarians on patient charts and consultation forms.");
            lines.Add("   • Consultations cannot be signed Completed without Assessment, Treatment Plan, and Owner Care Instructions.");
        }
        else
        {
            lines.Add("");
            lines.Add("3. CLINICAL DOCUMENTATION & SAFETY POLICY");
            lines.Add("   • Patient allergy alerts are displayed to veterinarians on patient charts and consultation forms.");
            lines.Add("   • Consultations cannot be signed Completed without Assessment, Treatment Plan, and Owner Care Instructions.");
        }

        return string.Join(Environment.NewLine, lines);
    }
}

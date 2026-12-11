using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed record PromotionAudienceStats(
    int EligibleCount,
    int ValidEmailCount,
    int ValidPhoneCount,
    int ContactedCount,
    int RemainingEmailCount,
    int RemainingSmsCount,
    int RemainingTotalCount);

public static class PromotionWorkflowService
{
    public static IReadOnlyList<string> SupportedAudiences { get; } =
    [
        "New puppy leads",
        "Senior pets (7+ years)",
        "Pets due for dental care",
        "Inactive clients (6+ months)",
        "All consented clients"
    ];

    public static IReadOnlyList<string> SupportedChannels { get; } =
    [
        "Email"
    ];

    private static readonly HashSet<string> Audiences = new(SupportedAudiences, StringComparer.Ordinal);
    private static readonly HashSet<string> Channels = new(SupportedChannels, StringComparer.Ordinal);

    public static string? ValidateForSubmission(PromotionRecord promotion, IEnumerable<PromotionRecord> campaigns, DateTime today)
    {
        var name = (promotion.Name ?? string.Empty).Trim();
        var code = (promotion.Code ?? string.Empty).Trim();
        var offerValue = (promotion.OfferValue ?? string.Empty).Trim();
        var goal = (promotion.Goal ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(name)) return "Enter a campaign name.";
        if (name.Length > 120) return "Keep the campaign name to 120 characters or fewer.";
        if (string.IsNullOrWhiteSpace(code)) return "Enter an offer code.";
        if (code.Length is < 3 or > 24 || code.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not '-' and not '_'))
            return "Use 3–24 letters, numbers, hyphens, or underscores for the offer code.";
        if (campaigns.Any(x => x.Id != promotion.Id && string.Equals(x.Code?.Trim(), code, StringComparison.OrdinalIgnoreCase)))
            return $"Offer code {code.ToUpperInvariant()} is already used by another campaign.";
        if (string.IsNullOrWhiteSpace(offerValue)) return "Describe the offer value, such as 20% off or ₱500 off.";
        if (!Audiences.Contains(promotion.Audience)) return "Choose a supported audience segment.";
        if (!Channels.Contains(promotion.Channel)) return "Choose Email (Gmail) as the delivery channel.";
        if (promotion.EndDate.Date < promotion.StartDate.Date) return "The end date must be on or after the start date.";
        if (promotion.EndDate.Date < today.Date) return "Move the campaign end date to today or a future date.";
        if (string.IsNullOrWhiteSpace(goal)) return "Add a measurable campaign goal before submission.";
        if (goal.Length > 600) return "Keep the campaign goal to 600 characters or fewer.";
        return null;
    }

    public static string? ValidateForPersistence(PromotionRecord promotion)
    {
        if (promotion.Reach < 0 || promotion.Claims < 0) return "Campaign reach and claims cannot be negative.";
        if (promotion.Claims > promotion.Reach) return "Campaign claims cannot exceed recorded reach.";
        var expectedConversion = promotion.Reach == 0 ? 0 : (int)Math.Round(promotion.Claims * 100d / promotion.Reach);
        if (promotion.Conversion != expectedConversion) return "Campaign conversion must match its recorded reach and claims.";
        if (promotion.Approval is not ("Draft" or "Needs review" or "Approved" or "Rejected")) return "The campaign has an invalid approval state.";
        if (promotion.Status is not ("Draft" or "Scheduled" or "Active" or "Completed")) return "The campaign has an invalid delivery status.";
        if (promotion.Approval != "Approved" && promotion.Status != "Draft") return "Only an approved campaign can be scheduled, activated, or completed.";
        if (promotion.Approval == "Rejected" && string.IsNullOrWhiteSpace(promotion.RejectionReason)) return "A rejected campaign needs a reason.";
        if (promotion.Approval == "Approved" && (string.IsNullOrWhiteSpace(promotion.ApprovedBy) || promotion.ApprovedUtc is null)) return "An approved campaign needs approver details.";
        if (promotion.EndDate.Date < promotion.StartDate.Date) return "The campaign schedule is invalid.";
        if (promotion.ContactedClientIds is not null && promotion.ContactedClientIds.Count != promotion.ContactedClientIds.Distinct(StringComparer.Ordinal).Count())
            return "The campaign contains duplicate delivery recipients.";
        return null;
    }

    public static bool HasMaterialChanges(PromotionRecord existing, PromotionRecord updated) =>
        !string.Equals(existing.Name?.Trim(), updated.Name?.Trim(), StringComparison.Ordinal) ||
        !string.Equals(existing.Code?.Trim(), updated.Code?.Trim(), StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(existing.OfferValue?.Trim(), updated.OfferValue?.Trim(), StringComparison.Ordinal) ||
        !string.Equals(existing.Audience?.Trim(), updated.Audience?.Trim(), StringComparison.Ordinal) ||
        !string.Equals(existing.Channel?.Trim(), updated.Channel?.Trim(), StringComparison.Ordinal) ||
        existing.StartDate.Date != updated.StartDate.Date ||
        existing.EndDate.Date != updated.EndDate.Date ||
        !string.Equals(existing.Goal?.Trim(), updated.Goal?.Trim(), StringComparison.Ordinal);

    public static bool NormalizeLegacyRecord(PromotionRecord promotion)
    {
        var changed = false;
        if (!string.Equals(promotion.Channel?.Trim(), "Email", StringComparison.OrdinalIgnoreCase))
        {
            promotion.Channel = "Email";
            changed = true;
        }
        if (promotion.ContactedClientIds is null)
        {
            promotion.ContactedClientIds = [];
            changed = true;
        }
        else
        {
            var deduped = promotion.ContactedClientIds.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToList();
            if (deduped.Count != promotion.ContactedClientIds.Count)
            {
                promotion.ContactedClientIds = deduped;
                changed = true;
            }
        }

        if (promotion.Approval == "Approved")
        {
            if (string.IsNullOrWhiteSpace(promotion.ApprovedBy))
            {
                promotion.ApprovedBy = "Branch Administrator";
                changed = true;
            }
            if (promotion.ApprovedUtc is null)
            {
                var baseline = promotion.StartDate.Date <= DateTime.Today ? promotion.StartDate.Date : DateTime.Today;
                promotion.ApprovedUtc = DateTime.SpecifyKind(baseline, DateTimeKind.Local).ToUniversalTime();
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(promotion.SubmittedBy))
            {
                promotion.SubmittedBy = string.IsNullOrWhiteSpace(promotion.CreatedBy) ? "Front Desk" : promotion.CreatedBy;
                changed = true;
            }
            if (promotion.SubmittedUtc is null)
            {
                promotion.SubmittedUtc = promotion.ApprovedUtc.Value.AddHours(-2);
                changed = true;
            }
            if (promotion.Status == "Active" && promotion.LaunchedUtc is null)
            {
                promotion.LaunchedUtc = DateTime.SpecifyKind(promotion.StartDate.Date, DateTimeKind.Local).ToUniversalTime();
                changed = true;
            }
            if (promotion.Status == "Completed" && promotion.CompletedUtc is null)
            {
                promotion.CompletedUtc = DateTime.SpecifyKind(promotion.EndDate.Date, DateTimeKind.Local).ToUniversalTime();
                changed = true;
            }
        }
        else if (promotion.Approval == "Needs review")
        {
            if (string.IsNullOrWhiteSpace(promotion.SubmittedBy))
            {
                promotion.SubmittedBy = string.IsNullOrWhiteSpace(promotion.CreatedBy) ? "Front Desk" : promotion.CreatedBy;
                changed = true;
            }
            if (promotion.SubmittedUtc is null)
            {
                promotion.SubmittedUtc = DateTime.UtcNow;
                changed = true;
            }
            if (promotion.Status != "Draft")
            {
                promotion.Status = "Draft";
                changed = true;
            }
        }

        var expectedConversion = promotion.Reach == 0 ? 0 : (int)Math.Round(promotion.Claims * 100d / promotion.Reach);
        if (promotion.Conversion != expectedConversion)
        {
            promotion.Conversion = expectedConversion;
            changed = true;
        }
        return changed;
    }

    public static void Submit(PromotionRecord promotion, IEnumerable<PromotionRecord> campaigns, string actorName, DateTime now)
    {
        promotion.Code = (promotion.Code ?? string.Empty).Trim().ToUpperInvariant();
        var error = ValidateForSubmission(promotion, campaigns, now.Date);
        if (error is not null) throw new InvalidOperationException(error);
        if (promotion.Approval == "Needs review") throw new InvalidOperationException("This campaign is already waiting for review.");
        if (promotion.Approval == "Approved") throw new InvalidOperationException("This campaign is already approved. Revise its terms before submitting it again.");
        promotion.Approval = "Needs review";
        promotion.Status = "Draft";
        promotion.SubmittedBy = actorName;
        promotion.SubmittedUtc = now.ToUniversalTime();
        promotion.ApprovedBy = string.Empty;
        promotion.ApprovedUtc = null;
        promotion.RejectionReason = string.Empty;
    }

    public static void Approve(PromotionRecord promotion, IEnumerable<PromotionRecord> campaigns, string actorName, DateTime now)
    {
        if (promotion.Approval != "Needs review") throw new InvalidOperationException("Only a campaign waiting for review can be approved.");
        promotion.Code = (promotion.Code ?? string.Empty).Trim().ToUpperInvariant();
        var error = ValidateForSubmission(promotion, campaigns, now.Date);
        if (error is not null) throw new InvalidOperationException(error);
        promotion.Approval = "Approved";
        promotion.ApprovedBy = actorName;
        promotion.ApprovedUtc = now.ToUniversalTime();
        promotion.RejectionReason = string.Empty;
        promotion.Status = promotion.StartDate.Date <= now.Date ? "Active" : "Scheduled";
        if (promotion.Status == "Active") promotion.LaunchedUtc ??= now.ToUniversalTime();
    }

    public static void Reject(PromotionRecord promotion, string actorName, string reason, DateTime now)
    {
        if (promotion.Approval != "Needs review") throw new InvalidOperationException("Only a campaign waiting for review can be rejected.");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Enter the changes needed before rejecting this campaign.");
        promotion.Approval = "Rejected";
        promotion.Status = "Draft";
        promotion.ApprovedBy = actorName;
        promotion.ApprovedUtc = now.ToUniversalTime();
        promotion.RejectionReason = reason.Trim();
    }

    public static void ResetAfterMaterialEdit(PromotionRecord promotion)
    {
        promotion.Approval = "Draft";
        promotion.Status = "Draft";
        promotion.SubmittedBy = string.Empty;
        promotion.SubmittedUtc = null;
        promotion.ApprovedBy = string.Empty;
        promotion.ApprovedUtc = null;
        promotion.RejectionReason = string.Empty;
        promotion.LaunchedUtc = null;
        promotion.CompletedUtc = null;
    }

    public static void Start(PromotionRecord promotion, DateTime now)
    {
        if (promotion.Approval != "Approved") throw new InvalidOperationException("Approve this campaign before starting it.");
        if (promotion.Status == "Completed") throw new InvalidOperationException("A completed campaign cannot be restarted.");
        if (promotion.Status == "Active") throw new InvalidOperationException("This campaign is already active.");
        if (now.Date < promotion.StartDate.Date) throw new InvalidOperationException($"This campaign starts on {promotion.StartDate:MMMM d, yyyy}.");
        if (now.Date > promotion.EndDate.Date) throw new InvalidOperationException("This campaign has already passed its end date. Complete it or revise and resubmit it.");
        promotion.Status = "Active";
        promotion.LaunchedUtc ??= now.ToUniversalTime();
    }

    public static void Complete(PromotionRecord promotion, DateTime now)
    {
        var canCompleteScheduledExpired = promotion.Approval == "Approved" && promotion.Status == "Scheduled" && now.Date > promotion.EndDate.Date;
        if (promotion.Approval != "Approved" || (promotion.Status != "Active" && !canCompleteScheduledExpired))
            throw new InvalidOperationException("Only an active approved campaign (or a scheduled campaign past its end date) can be completed.");
        promotion.Status = "Completed";
        promotion.CompletedUtc = now.ToUniversalTime();
    }

    public static void RecordReach(PromotionRecord promotion, int count)
    {
        RequirePerformanceState(promotion);
        if (count <= 0) throw new InvalidOperationException("Enter a reach greater than zero.");
        promotion.Reach = checked(promotion.Reach + count);
        UpdateConversion(promotion);
    }

    public static void RecordClaims(PromotionRecord promotion, int count)
    {
        RequirePerformanceState(promotion);
        if (count <= 0) throw new InvalidOperationException("Enter a claim count greater than zero.");
        if (promotion.Claims + count > promotion.Reach) throw new InvalidOperationException("Record campaign reach before adding these claims.");
        promotion.Claims = checked(promotion.Claims + count);
        UpdateConversion(promotion);
    }

    public static int RecordContactedClients(PromotionRecord promotion, IEnumerable<string> clientIds)
    {
        RequirePerformanceState(promotion);
        promotion.ContactedClientIds ??= [];
        var existing = new HashSet<string>(promotion.ContactedClientIds, StringComparer.Ordinal);
        var added = clientIds.Where(x => !string.IsNullOrWhiteSpace(x) && existing.Add(x)).ToArray();
        promotion.ContactedClientIds.AddRange(added);
        promotion.Reach = checked(promotion.Reach + added.Length);
        UpdateConversion(promotion);
        return added.Length;
    }

    public static bool CanEdit(PromotionRecord promotion, UserRole role) =>
        role is UserRole.Receptionist or UserRole.Admin && promotion.Status is not ("Active" or "Completed");

    public static bool CanSubmit(PromotionRecord promotion, UserRole role) =>
        role is UserRole.Receptionist or UserRole.Admin && promotion.Approval is "Draft" or "Rejected" && promotion.Status == "Draft";

    public static bool CanApproveOrReject(PromotionRecord promotion, UserRole role) =>
        role == UserRole.Admin && promotion.Approval == "Needs review";

    public static bool CanStart(PromotionRecord promotion, UserRole role, DateTime today) =>
        role is UserRole.Receptionist or UserRole.Admin &&
        promotion.Approval == "Approved" &&
        promotion.Status == "Scheduled" &&
        today.Date >= promotion.StartDate.Date &&
        today.Date <= promotion.EndDate.Date;

    public static bool CanComplete(PromotionRecord promotion, UserRole role, DateTime today) =>
        role is UserRole.Receptionist or UserRole.Admin &&
        promotion.Approval == "Approved" &&
        (promotion.Status == "Active" || (promotion.Status == "Scheduled" && today.Date > promotion.EndDate.Date));

    public static bool CanDeliver(PromotionRecord promotion, DateTime today) =>
        promotion.Approval == "Approved" && promotion.Status == "Active" &&
        today.Date >= promotion.StartDate.Date && today.Date <= promotion.EndDate.Date;

    public static bool CanDeliverEmail(PromotionRecord promotion, DateTime today) =>
        CanDeliver(promotion, today) && promotion.Channel.Contains("Email", StringComparison.OrdinalIgnoreCase);

    public static bool CanDeliverSms(PromotionRecord promotion, DateTime today) =>
        CanDeliver(promotion, today) && promotion.Channel.Contains("SMS", StringComparison.OrdinalIgnoreCase);

    public static bool CanRecordMetrics(PromotionRecord promotion, UserRole role) =>
        role is UserRole.Receptionist or UserRole.Admin &&
        promotion.Approval == "Approved" &&
        promotion.Status is "Active" or "Completed";

    public static bool CanArchive(PromotionRecord promotion, UserRole role)
    {
        if (promotion.Status == "Active") return false;
        return role switch
        {
            UserRole.Admin => true,
            UserRole.Receptionist => promotion.Approval is "Draft" or "Rejected" && promotion.Status == "Draft",
            _ => false
        };
    }

    public static IReadOnlyList<ClientRecord> MatchingAudience(ClinicData data, PromotionRecord promotion, DateTime? asOfDate = null)
    {
        var today = (asOfDate ?? DateTime.Today).Date;
        return data.Clients
            .Where(x => x.MarketingConsent && MatchesAudience(data, x, promotion, today))
            .OrderBy(x => x.ClientName).ThenBy(x => x.PetName).ToArray();
    }

    public static bool MatchesAudience(ClinicData data, ClientRecord client, PromotionRecord promotion, DateTime? asOfDate = null)
    {
        var today = (asOfDate ?? DateTime.Today).Date;
        return promotion.Audience switch
        {
            "All consented clients" => true,
            "New puppy leads" => string.Equals(client.Species?.Trim(), "Dog", StringComparison.OrdinalIgnoreCase) &&
                client.Birthday is { } puppyBirthday && puppyBirthday.Date >= today.AddYears(-1) && puppyBirthday.Date <= today,
            "Senior pets (7+ years)" => client.Birthday is { } seniorBirthday && seniorBirthday.Date <= today.AddYears(-7),
            "Pets due for dental care" => data.Appointments.Any(x =>
                (x.ClientId == client.Id ||
                 (string.Equals(x.ClientName?.Trim(), client.ClientName?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                  string.Equals(x.PetName?.Trim(), client.PetName?.Trim(), StringComparison.OrdinalIgnoreCase))) &&
                x.Service?.Contains("Dental", StringComparison.OrdinalIgnoreCase) == true),
            "Inactive clients (6+ months)" => client.LastVisit is null || client.LastVisit.Value.Date <= today.AddMonths(-6),
            _ => false
        };
    }

    public static IReadOnlyList<ClientRecord> RemainingEmailRecipients(ClinicData data, PromotionRecord promotion, DateTime? asOfDate = null)
    {
        var audience = MatchingAudience(data, promotion, asOfDate);
        var contactedIds = new HashSet<string>(promotion.ContactedClientIds ?? [], StringComparer.Ordinal);
        var contactedEmails = audience
            .Where(x => contactedIds.Contains(x.Id) && ClientEmailService.IsValidAddress(x.Email))
            .Select(x => x.Email.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return audience
            .Where(x => !contactedIds.Contains(x.Id) && ClientEmailService.IsValidAddress(x.Email) && !contactedEmails.Contains(x.Email.Trim()))
            .GroupBy(x => x.Email.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(x => x.First())
            .OrderBy(x => x.ClientName).ThenBy(x => x.PetName)
            .ToArray();
    }

    public static IReadOnlyList<ClientRecord> RemainingSmsRecipients(ClinicData data, PromotionRecord promotion, DateTime? asOfDate = null)
    {
        var audience = MatchingAudience(data, promotion, asOfDate);
        var contactedIds = new HashSet<string>(promotion.ContactedClientIds ?? [], StringComparer.Ordinal);
        var contactedPhones = audience
            .Where(x => contactedIds.Contains(x.Id) && HasValidPhone(x.Phone))
            .Select(x => NormalizePhone(x.Phone))
            .ToHashSet(StringComparer.Ordinal);

        return audience
            .Where(x => !contactedIds.Contains(x.Id) && HasValidPhone(x.Phone) && !contactedPhones.Contains(NormalizePhone(x.Phone)))
            .GroupBy(x => NormalizePhone(x.Phone), StringComparer.Ordinal)
            .Select(x => x.First())
            .OrderBy(x => x.ClientName).ThenBy(x => x.PetName)
            .ToArray();
    }

    public static PromotionAudienceStats GetAudienceStats(ClinicData data, PromotionRecord promotion, DateTime? asOfDate = null)
    {
        var audience = MatchingAudience(data, promotion, asOfDate);
        var contactedIds = new HashSet<string>(promotion.ContactedClientIds ?? [], StringComparer.Ordinal);
        var validEmail = audience.Count(x => ClientEmailService.IsValidAddress(x.Email));
        var validPhone = audience.Count(x => HasValidPhone(x.Phone));
        var contacted = audience.Count(x => contactedIds.Contains(x.Id));
        var remainingEmail = RemainingEmailRecipients(data, promotion, asOfDate).Count;
        var remainingSms = RemainingSmsRecipients(data, promotion, asOfDate).Count;
        var remainingTotal = Math.Max(0, audience.Count - contacted);
        return new PromotionAudienceStats(audience.Count, validEmail, validPhone, contacted, remainingEmail, remainingSms, remainingTotal);
    }

    public static string AudienceRule(string audience) => audience switch
    {
        "New puppy leads" => "Consented dog owners whose patient birthday is within the last year.",
        "Senior pets (7+ years)" => "Consented owners with a patient aged seven years or older.",
        "Pets due for dental care" => "Consented clients linked to a dental appointment in this branch.",
        "Inactive clients (6+ months)" => "Consented clients with no recorded visit in the last six months.",
        _ => "All client profiles with recorded promotional consent."
    };

    public static bool HasValidPhone(string? phone) =>
        !string.IsNullOrWhiteSpace(phone) && phone.Count(char.IsDigit) >= 7;

    public static string NormalizePhone(string? phone) =>
        string.IsNullOrWhiteSpace(phone) ? string.Empty : new string(phone.Where(char.IsDigit).ToArray());

    private static void RequirePerformanceState(PromotionRecord promotion)
    {
        if (promotion.Approval != "Approved" || promotion.Status is not ("Active" or "Completed"))
            throw new InvalidOperationException("Campaign performance can be recorded only after an approved campaign starts.");
    }

    private static void UpdateConversion(PromotionRecord promotion) =>
        promotion.Conversion = promotion.Reach == 0 ? 0 : (int)Math.Round(promotion.Claims * 100d / promotion.Reach);
}

using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public enum BusinessChartType
{
    Line,
    Column,
    HorizontalBar,
    StackedHorizontal
}

public sealed record BusinessIntelligencePoint(
    string Label,
    double PrimaryValue,
    double SecondaryValue = 0,
    string Detail = "");

public sealed record BusinessIntelligenceChart(
    string Title,
    string Subtitle,
    string BusinessQuestion,
    string PrimaryMetric,
    string SecondaryMetric,
    string Unit,
    BusinessChartType ChartType,
    IReadOnlyList<BusinessIntelligencePoint> Points,
    int SampleSize,
    string Finding,
    string RecommendedAction,
    string Source,
    string DecisionRationale = "",
    string DecisionOwner = "Manager & Admin/Owner",
    string DecisionThreshold = "",
    string Formula = "",
    double? BenchmarkTarget = null);

public enum BusinessKpiStatus
{
    OnTrack,
    Watch,
    NeedsAttention,
    NoData
}

public sealed record BusinessKpi(
    string Name,
    string DisplayValue,
    string TargetDisplay,
    string Period,
    string Formula,
    BusinessKpiStatus Status,
    int SampleSize);

public sealed record ClientRetentionRow(
    string ClientId,
    string ClientName,
    string PetName,
    string Species,
    string Status,
    int VisitCount,
    DateTime? LastVisitDate,
    DateTime? NextVisitDate,
    string Contact,
    string RecommendedAction,
    decimal TotalSpent = 0m,
    int PromoRedemptions = 0)
{
    public string LastVisitDisplay => LastVisitDate?.ToString("MMM d, yyyy") ?? "No visit yet";
    public string NextVisitDisplay => NextVisitDate?.ToString("MMM d, yyyy") ?? "None booked";
    public string TotalSpentDisplay => $"₱{TotalSpent:N2}";
}

public sealed record ClientRetentionSummary(
    int TotalClients,
    int ReturningRegulars,
    int RecentSingleVisit,
    int DueForReturn,
    int NeverVisited,
    double RetentionRate,
    IReadOnlyList<ClientRetentionRow> Rows);

public sealed record BiDrillDownRow(
    string Col1,
    string Col2,
    string Col3,
    string Col4,
    string Col5);

public sealed record BiDrillDownResult(
    string ChartTitle,
    string SliceLabel,
    string Summary,
    string ActionTip,
    string TargetPage,
    string TargetPageLabel,
    string Header1,
    string Header2,
    string Header3,
    string Header4,
    string Header5,
    IReadOnlyList<BiDrillDownRow> Rows);

public static class BusinessIntelligenceService
{
    public static IReadOnlyList<BusinessIntelligenceChart> Build(ClinicData data, bool includesPromotions, DateTime asOfDate)
    {
        var today = asOfDate.Date;
        return includesPromotions
            ?
            [
                CampaignReachAndClaims(data),
                AudiencePerformance(data),
                CampaignChannelEffectiveness(data),
                ClientExperience(data),
                CampaignConversion(data),
                ClientRetention(data, today)
            ]
            :
            [
                AppointmentDemandTrend(data, today),
                AppointmentPipeline(data),
                ServiceDemand(data),
                InquiryBacklog(data),
                ChannelEffectiveness(data),
                ClientExperience(data),
                ClientRetention(data, today)
            ];
    }

    public static ClientRetentionSummary AnalyzeClientRetention(ClinicData data, DateTime asOfDate)
    {
        var today = asOfDate.Date;
        var rows = new List<ClientRetentionRow>();

        foreach (var client in data.Clients)
        {
            var clientVisits = data.Appointments
                .Where(x => x.Status != "Cancelled"
                    && (string.Equals(x.ClientId, client.Id, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.ClientName, client.ClientName, StringComparison.OrdinalIgnoreCase)))
                .Select(x => x.Date.Date)
                .ToList();

            var clientBills = data.Billing
                .Where(x => x.PaymentStatus is "Paid" or "Partial"
                    && (string.Equals(x.ClientId, client.Id, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.ClientName, client.ClientName, StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            var visitDates = new HashSet<DateTime>(clientVisits);
            foreach (var bill in clientBills)
                visitDates.Add(bill.Date.Date);
            if (client.LastVisit.HasValue)
                visitDates.Add(client.LastVisit.Value.Date);

            var totalSpent = clientBills.Sum(x => x.FinalAmount);
            var promoRedemptions = clientBills.Count(x => !string.IsNullOrWhiteSpace(x.PromotionId));

            var visitCount = visitDates.Count;
            DateTime? lastVisit = visitDates.Where(d => d <= today).OrderByDescending(d => d).Cast<DateTime?>().FirstOrDefault();
            DateTime? nextVisit = clientVisits.Where(d => d > today).OrderBy(d => d).Cast<DateTime?>().FirstOrDefault();
            var hasRecentVisit = lastVisit.HasValue && (today - lastVisit.Value).TotalDays <= 90;

            string status;
            string recommendedAction;
            if (visitCount == 0)
            {
                status = "Never visited yet";
                recommendedAction = "Reach out with a warm welcome and help book their first visit.";
            }
            else if (!nextVisit.HasValue && !hasRecentVisit)
            {
                status = "Due for return (90+d)";
                recommendedAction = "Send a check-in email or wellness reminder to invite them back.";
            }
            else if (visitCount >= 2)
            {
                status = "Returning regular";
                recommendedAction = nextVisit.HasValue
                    ? $"Upcoming visit on {nextVisit.Value:MMM d} — keep up the great care."
                    : "Loyal returning pet owner — schedule their next preventive checkup.";
            }
            else
            {
                status = "Recent single visit";
                recommendedAction = "Follow up after their first visit to turn them into a returning regular.";
            }

            var contact = !string.IsNullOrWhiteSpace(client.Email) ? client.Email.Trim() : client.Phone.Trim();
            rows.Add(new ClientRetentionRow(
                client.Id,
                client.ClientName,
                client.PetName,
                client.Species,
                status,
                visitCount,
                lastVisit,
                nextVisit,
                string.IsNullOrWhiteSpace(contact) ? "No contact info" : contact,
                recommendedAction,
                totalSpent,
                promoRedemptions));
        }

        var orderedRows = rows
            .OrderBy(x => x.Status switch
            {
                "Due for return (90+d)" => 0,
                "Never visited yet" => 1,
                "Recent single visit" => 2,
                _ => 3
            })
            .ThenBy(x => x.LastVisitDate ?? DateTime.MinValue)
            .ThenBy(x => x.ClientName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var returning = orderedRows.Count(x => x.Status == "Returning regular");
        var recentSingle = orderedRows.Count(x => x.Status == "Recent single visit");
        var dueForReturn = orderedRows.Count(x => x.Status == "Due for return (90+d)");
        var neverVisited = orderedRows.Count(x => x.Status == "Never visited yet");
        var retentionRate = Percentage(returning + recentSingle, orderedRows.Length);

        return new ClientRetentionSummary(
            orderedRows.Length,
            returning,
            recentSingle,
            dueForReturn,
            neverVisited,
            retentionRate,
            orderedRows);
    }

    public static IReadOnlyList<BusinessKpi> BuildKpis(ClinicData data, bool includesPromotions, DateTime asOfDate)
    {
        return includesPromotions ? BuildPromotionKpis(data, asOfDate.Date) : BuildOperationalKpis(data, asOfDate.Date);
    }

    private static IReadOnlyList<BusinessKpi> BuildPromotionKpis(ClinicData data, DateTime today)
    {
        var totalReach = data.Promotions.Sum(x => x.Reach);
        var totalClaims = data.Promotions.Sum(x => x.Claims);
        var conversion = Percentage(totalClaims, totalReach);
        var consentedClients = data.Clients.Where(x => x.MarketingConsent).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var contactedClients = data.Promotions
            .SelectMany(x => x.ContactedClientIds ?? [])
            .Where(consentedClients.Contains)
            .Distinct(StringComparer.Ordinal)
            .Count();
        if (contactedClients == 0 && totalReach > 0)
            contactedClients = Math.Min(totalReach, consentedClients.Count);
        var coverage = Percentage(contactedClients, consentedClients.Count);
        var approvals = data.Promotions
            .Where(x => x.Approval == "Approved" && x.SubmittedUtc.HasValue && x.ApprovedUtc.HasValue && x.ApprovedUtc >= x.SubmittedUtc)
            .Select(x => (x.ApprovedUtc!.Value - x.SubmittedUtc!.Value).TotalHours)
            .ToArray();
        var approvalHours = approvals.Length == 0 ? 0 : approvals.Average();
        var satisfaction = data.Feedback.Count == 0 ? 0 : data.Feedback.Average(x => x.Rating);
        var active = data.Promotions.Count(x => PromotionWorkflowService.CanDeliver(x, today));

        return
        [
            HigherKpi("Campaign conversion", conversion, 10, "%", "Out of every 100 pet owners messaged, how many actually used the promo.", totalReach, "All clinic promos"),
            HigherKpi("Consented audience reached", coverage, 60, "%", "Share of opted-in pet owners who have been sent at least one promo.", consentedClients.Count, "Clients who agreed to promos"),
            HigherKpi("Verified claims", totalClaims, 20, "", "Total number of times pet owners claimed a promo at the clinic.", data.Promotions.Count, "All clinic promos", "0"),
            HigherKpi("Active approved campaigns", active, 1, "", "Approved promos currently running and ready to send today.", data.Promotions.Count, $"As of {today:MMM d, yyyy}", "0"),
            LowerKpi("Approval turnaround", approvalHours, 24, " hrs", "Average hours it takes the owner/admin to approve a submitted promo.", approvals.Length, "Approved promos", "0.0"),
            HigherKpi("Client satisfaction", satisfaction, 4, "/5", "Average star rating pet owners gave the clinic in feedback.", data.Feedback.Count, "All client feedback", "0.0")
        ];
    }

    private static IReadOnlyList<BusinessKpi> BuildOperationalKpis(ClinicData data, DateTime today)
    {
        var openInquiries = data.Inquiries.Count(x => !IsClosed(x.Status));
        var resolved = data.Inquiries.Count(x => IsClosed(x.Status));
        var resolution = Percentage(resolved, data.Inquiries.Count);
        var completion = Percentage(data.Appointments.Count(x => x.Status == "Completed"), data.Appointments.Count);
        var satisfaction = data.Feedback.Count == 0 ? 0 : data.Feedback.Average(x => x.Rating);
        var nextThirtyDays = data.Appointments.Count(x => x.Status != "Cancelled" && x.Date.Date >= today && x.Date.Date <= today.AddDays(30));

        return
        [
            HigherKpi("Inquiry resolution", resolution, 80, "%", "Share of client questions that the staff have already answered and closed.", data.Inquiries.Count, "All client inquiries"),
            HigherKpi("Appointment completion", completion, 75, "%", "Share of booked pet visits that were successfully completed.", data.Appointments.Count, "All booked appointments"),
            HigherKpi("Client satisfaction", satisfaction, 4, "/5", "Average star rating pet owners gave the clinic in feedback.", data.Feedback.Count, "All client feedback", "0.0"),
            HigherKpi("Upcoming visits", nextThirtyDays, 1, "", "Booked pet appointments coming up in the next 30 days (not cancelled).", data.Appointments.Count, $"{today:MMM d} - {today.AddDays(30):MMM d, yyyy}", "0"),
            LowerKpi("Open inquiries", openInquiries, 10, "", "Client questions still waiting for a reply or follow-up.", data.Inquiries.Count, "Current open questions", "0"),
            HigherKpi("Active client profiles", data.Clients.Count, 1, "", "Total pet owners currently registered in the clinic.", data.Clients.Count, "Registered pet owners", "0")
        ];
    }

    private static BusinessKpi HigherKpi(string name, double value, double target, string suffix, string formula, int sampleSize, string period, string format = "0.#")
    {
        var status = sampleSize == 0 ? BusinessKpiStatus.NoData
            : value >= target ? BusinessKpiStatus.OnTrack
            : value >= target * 0.8 ? BusinessKpiStatus.Watch
            : BusinessKpiStatus.NeedsAttention;
        return new BusinessKpi(name, sampleSize == 0 ? "-" : $"{value.ToString(format)}{suffix}", $">= {target.ToString(format)}{suffix}", period, formula, status, sampleSize);
    }

    private static BusinessKpi LowerKpi(string name, double value, double target, string suffix, string formula, int sampleSize, string period, string format = "0.#")
    {
        var status = sampleSize == 0 ? BusinessKpiStatus.NoData
            : value <= target ? BusinessKpiStatus.OnTrack
            : value <= target * 1.25 ? BusinessKpiStatus.Watch
            : BusinessKpiStatus.NeedsAttention;
        return new BusinessKpi(name, sampleSize == 0 ? "-" : $"{value.ToString(format)}{suffix}", $"<= {target.ToString(format)}{suffix}", period, formula, status, sampleSize);
    }

    private static BusinessIntelligenceChart AppointmentDemandTrend(ClinicData data, DateTime today)
    {
        var start = StartOfWeek(today.AddDays(-14));
        var points = Enumerable.Range(0, 9).Select(index =>
        {
            var week = start.AddDays(index * 7);
            var count = data.Appointments.Count(x => x.Status != "Cancelled" && x.Date.Date >= week && x.Date.Date < week.AddDays(7));
            return new BusinessIntelligencePoint(week.ToString("MMM d"), count, Detail: $"{count} non-cancelled bookings");
        }).ToArray();
        var peak = points.OrderByDescending(x => x.PrimaryValue).First();
        return new BusinessIntelligenceChart(
            "Appointment demand trend",
            $"Weekly booked pet visits from {start:MMM d} to {start.AddDays(62):MMM d, yyyy}",
            "Which weeks will the clinic be busiest?",
            "Booked visits", "", "visits", BusinessChartType.Line, points,
            data.Appointments.Count,
            peak.PrimaryValue == 0 ? "No appointments are scheduled in this 9-week period yet."
                : $"The busiest week is {peak.Label} with {peak.PrimaryValue:0} booked pet visits.",
            peak.PrimaryValue == 0 ? "Start booking appointments with dates so you can see busy weeks ahead of time."
                : $"Make sure enough vets and front-desk staff are scheduled for the week of {peak.Label} so pet owners do not wait too long.",
            "Clinic appointment schedule",
            "Helps the clinic owner and manager spot busy weeks early so staff and vet schedules are ready and wait times stay short.",
            "Manager & Owner",
            "Check staffing whenever an upcoming week is much busier than usual.",
            "Counts every booked pet visit each week (cancelled visits are not counted).");
    }

    private static BusinessIntelligenceChart AppointmentPipeline(ClinicData data)
    {
        string[] statuses = ["Scheduled", "Confirmed", "Checked in", "Pending", "Completed", "Cancelled"];
        var points = statuses.Select(status => new BusinessIntelligencePoint(status,
            data.Appointments.Count(x => string.Equals(x.Status, status, StringComparison.OrdinalIgnoreCase)),
            Detail: $"Visits currently marked {status.ToLowerInvariant()}")).ToArray();
        var total = data.Appointments.Count;
        var completed = data.Appointments.Count(x => x.Status == "Completed");
        var cancelled = data.Appointments.Count(x => x.Status == "Cancelled");
        var completionRate = Percentage(completed, total);
        return new BusinessIntelligenceChart(
            "Appointment pipeline",
            "Where all booked appointments currently stand",
            "Are booked visits finishing smoothly, or getting stuck and cancelled?",
            "Visits", "", "visits", BusinessChartType.Column, points, total,
            total == 0 ? "No appointments have been recorded yet."
                : $"{completionRate:0}% of booked visits are completed, and {cancelled} {(cancelled == 1 ? "visit was" : "visits were")} cancelled.",
            total == 0 ? "Keep updating appointment statuses so you can track how smoothly visits finish."
                : "Follow up on Pending and Scheduled bookings to confirm them, and check why clients cancelled if cancellations grow.",
            "Clinic appointment statuses",
            "Shows if appointments are sitting unconfirmed or getting cancelled, helping the team reduce no-shows and keep the schedule full.",
            "Manager",
            "Follow up if fewer than 75% of visits finish or if Pending/Cancelled visits grow past 20%.",
            "Counts how many appointments are in each status (Scheduled, Confirmed, Checked in, Pending, Completed, Cancelled).");
    }

    private static BusinessIntelligenceChart ServiceDemand(ClinicData data)
    {
        var points = data.Appointments
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Service) ? "Unspecified" : x.Service)
            .Select(group => new BusinessIntelligencePoint(group.Key, group.Count(), Detail: $"{group.Count()} booked visits"))
            .OrderByDescending(x => x.PrimaryValue).ThenBy(x => x.Label)
            .Take(6).ToArray();
        var leader = points.FirstOrDefault();
        var share = leader is null ? 0 : Percentage(leader.PrimaryValue, data.Appointments.Count);
        return new BusinessIntelligenceChart(
            "Service demand portfolio",
            "Most requested clinic services (top 6)",
            "Which veterinary services do pet owners book the most?",
            "Visits", "", "visits", BusinessChartType.HorizontalBar, points, data.Appointments.Count,
            leader is null ? "No clinic services have been booked yet."
                : $"{leader.Label} is the most booked service with {leader.PrimaryValue:0} visits ({share:0}% of all bookings).",
            leader is null ? "Pick a service for every booked visit so you can see what pet owners need most."
                : $"Keep enough time slots and supplies ready for {leader.Label}, and promote slower preventive services if needed.",
            "Booked appointment services",
            "Shows which services bring the most pets through the door so the owner can plan supplies, rooms, and vet schedules wisely.",
            "Manager & Owner",
            "Watch closely if 1 or 2 services take up most of the schedule so supplies and vet slots never run short.",
            "Counts how many visits were booked for each clinic service (top 6 shown).");
    }

    private static BusinessIntelligenceChart InquiryBacklog(ClinicData data)
    {
        var points = data.Inquiries
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "Unspecified" : x.Category)
            .Select(group =>
            {
                var open = group.Count(x => !IsClosed(x.Status));
                var resolved = group.Count() - open;
                return new BusinessIntelligencePoint(group.Key, open, resolved, $"{open} still open · {resolved} answered");
            })
            .OrderByDescending(x => x.PrimaryValue).ThenByDescending(x => x.SecondaryValue)
            .Take(6).ToArray();
        var risk = points.FirstOrDefault();
        var totalOpen = points.Sum(x => x.PrimaryValue);
        return new BusinessIntelligenceChart(
            "Inquiry backlog by category",
            "Unanswered vs. answered client questions by topic",
            "Which client questions are piling up and still waiting for a reply?",
            "Still open", "Answered", "questions", BusinessChartType.StackedHorizontal, points, data.Inquiries.Count,
            risk is null ? "No client inquiries have been logged yet."
                : $"{risk.Label} has the most unanswered questions ({risk.PrimaryValue:0} open); there are {totalOpen:0} open questions shown here.",
            risk is null ? "Log every client question with a topic so nothing gets forgotten."
                : $"Have staff reply to the oldest open {risk.Label.ToLowerInvariant()} questions first and set a clear follow-up date.",
            "Client inquiry log",
            "Makes sure potential new clients and pet owners with care questions never get ignored or forgotten.",
            "Manager",
            "Step in when any topic has more than 3 open questions or total open questions pass 10.",
            "Compares unanswered questions against answered ones for each topic.");
    }

    private static BusinessIntelligenceChart ChannelEffectiveness(ClinicData data)
    {
        var points = data.Inquiries
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Channel) ? "Unspecified" : x.Channel)
            .Select(group =>
            {
                var resolved = group.Count(x => IsClosed(x.Status));
                var rate = Percentage(resolved, group.Count());
                return new BusinessIntelligencePoint(group.Key, rate, Detail: $"{resolved} answered out of {group.Count()} received");
            })
            .OrderByDescending(x => x.PrimaryValue).ThenBy(x => x.Label)
            .ToArray();
        var best = points.FirstOrDefault();
        return new BusinessIntelligenceChart(
            "Inquiry channel effectiveness",
            "How often staff finish answering questions from each source",
            "Where do client questions come from, and which ones get answered fastest?",
            "Answered rate", "", "%", BusinessChartType.HorizontalBar, points, data.Inquiries.Count,
            best is null ? "No inquiry source data is available yet."
                : $"{best.Label} has the best answer rate at {best.PrimaryValue:0}% ({best.Detail}).",
            best is null ? "Record where each client question came from (Phone, Email, Website, Walk-in)."
                : $"Use the same quick reply habits from {best.Label} on any slower channels so no client is left waiting.",
            "Client inquiry sources",
            "Spots if questions coming from a specific source (like Website or Messenger) are getting missed compared to walk-ins or calls.",
            "Manager",
            "Review staff follow-up if any active source drops below an 80% answer rate.",
            "Percentage of client questions from each source that have been answered and closed.",
            80);
    }

    private static BusinessIntelligenceChart CampaignReachAndClaims(ClinicData data)
    {
        var points = data.Promotions
            .Where(x => x.Reach > 0 || x.Claims > 0)
            .OrderByDescending(x => x.Reach)
            .ThenBy(x => x.Name)
            .Take(6)
            .Select(x => new BusinessIntelligencePoint(x.Name, Math.Max(0, x.Reach - x.Claims), x.Claims,
                $"{x.Reach} messaged · {x.Claims} used promo · {Percentage(x.Claims, x.Reach):0.0}% used it · {x.Status}"))
            .ToArray();
        var totalReach = data.Promotions.Sum(x => x.Reach);
        var totalClaims = data.Promotions.Sum(x => x.Claims);
        var portfolioRate = Percentage(totalClaims, totalReach);
        return new BusinessIntelligenceChart(
            "Campaign reach and claims",
            "How many pet owners received each promo vs. how many actually used it",
            "Are the pet owners we message actually coming in to use our promos?",
            "Did not claim yet", "Used the promo", "pet owners", BusinessChartType.StackedHorizontal, points, data.Promotions.Count,
            totalReach == 0 ? "No promos have been sent to pet owners yet."
                : $"So far, {totalReach:N0} pet owners received your promos and {totalClaims:N0} came in to claim them ({portfolioRate:0.0}% overall).",
            totalReach == 0 ? "Send your first approved promo to opted-in pet owners to start seeing results."
                : "Look at promos where many people were messaged but few claimed — try a clearer discount, better timing, or a reminder email.",
            "Clinic promo tracking",
            "Sending lots of emails doesn't help if nobody claims the offer. This shows the real number of pet owners who took action.",
            "Manager & Owner",
            "Rethink the offer if fewer than 1 in 10 messaged pet owners (10%) claim the promo.",
            "Shows total pet owners messaged for each promo, split into those who claimed it and those who haven't yet.");
    }

    private static BusinessIntelligenceChart AudiencePerformance(ClinicData data)
    {
        var points = data.Promotions
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Audience) ? "Unspecified" : x.Audience)
            .Select(group =>
            {
                var reach = group.Sum(x => x.Reach);
                var claims = group.Sum(x => x.Claims);
                return new BusinessIntelligencePoint(group.Key, Math.Max(0, reach - claims), claims,
                    $"{reach} messaged · {claims} used promo · {Percentage(claims, reach):0.0}% claim rate");
            })
            .OrderByDescending(x => x.SecondaryValue)
            .ThenByDescending(x => x.PrimaryValue)
            .ThenBy(x => x.Label)
            .Take(6)
            .ToArray();
        var leader = points.FirstOrDefault();
        return new BusinessIntelligenceChart(
            "Audience segment performance",
            "Which groups of pet owners respond best to your promos",
            "Which pet-owner groups (like senior pets or new puppies) claim the most offers?",
            "Did not claim yet", "Used the promo", "pet owners", BusinessChartType.StackedHorizontal, points, data.Promotions.Count,
            leader is null ? "No pet-owner group results are recorded yet."
                : $"{leader.Label} responds the best so far with {leader.SecondaryValue:0} verified promo claims ({leader.Detail}).",
            leader is null ? "Pick a target pet group when creating promos so you can see who responds best."
                : $"Keep sending relevant offers to {leader.Label}, and test simpler or more helpful offers for quieter groups.",
            "Promo target groups",
            "Helps you send the right offer to the right pet owners instead of emailing everyone with offers that don't fit their pets.",
            "Manager & Owner",
            "Adjust the message or discount if a group claims less than 10% after reaching at least 25 pet owners.",
            "Adds up how many pet owners in each group received a promo and how many claimed it.");
    }

    private static BusinessIntelligenceChart CampaignChannelEffectiveness(ClinicData data)
    {
        var points = data.Promotions
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Channel) ? "Unspecified" : x.Channel)
            .Select(group =>
            {
                var reach = group.Sum(x => x.Reach);
                var claims = group.Sum(x => x.Claims);
                return new BusinessIntelligencePoint(group.Key, Percentage(claims, reach),
                    Detail: $"{claims} claimed out of {reach} messaged across {group.Count()} promo{(group.Count() == 1 ? "" : "s")}");
            })
            .OrderByDescending(x => x.PrimaryValue)
            .ThenBy(x => x.Label)
            .ToArray();
        var leader = points.FirstOrDefault();
        return new BusinessIntelligenceChart(
            "Campaign channel effectiveness",
            "How well your Gmail / email promos turn into real clinic visits (goal: 10% or higher)",
            "Are our Gmail promo messages bringing pet owners back to the clinic?",
            "Claim rate", "", "%", BusinessChartType.HorizontalBar, points, data.Promotions.Count,
            leader is null ? "No promo delivery results are recorded yet."
                : $"{leader.Label} promos have a {leader.PrimaryValue:0.0}% claim rate ({leader.Detail}).",
            leader is null ? "Send approved Gmail promos and log claims to see how well your emails work."
                : $"If the claim rate drops below 10%, try shorter email subjects, clearer expiry dates, or sending closer to payday/weekends.",
            "Gmail promo results",
            "Shows whether your Gmail outreach is actually bringing pets into the clinic instead of just sitting unread in inboxes.",
            "Manager & Owner",
            "Review your email wording and timing whenever the claim rate drops below 10%.",
            "Out of every 100 pet owners emailed, how many came in and claimed the promo.",
            10);
    }

    private static BusinessIntelligenceChart CampaignConversion(ClinicData data)
    {
        var points = data.Promotions
            .Where(x => x.Reach > 0 || x.Claims > 0)
            .Select(x => new BusinessIntelligencePoint(x.Name, x.Reach == 0 ? 0 : x.Claims / (double)x.Reach * 100,
                Detail: $"{x.Claims} claimed out of {x.Reach} messaged · {x.OfferValue}"))
            .OrderByDescending(x => x.PrimaryValue).ThenBy(x => x.Label)
            .Take(6).ToArray();
        var leader = points.FirstOrDefault();
        var belowTarget = points.Count(x => x.PrimaryValue < 10);
        return new BusinessIntelligenceChart(
            "Campaign conversion",
            "Best-performing promo offers ranked by claim rate (goal: 10% or higher)",
            "Which specific promo offer convinces the highest percentage of pet owners to visit?",
            "Claim rate", "", "%", BusinessChartType.HorizontalBar, points, data.Promotions.Count,
            leader is null ? "No promo has recorded deliveries and claims yet."
                : $"{leader.Label} is your strongest offer at {leader.PrimaryValue:0.0}% ({leader.Detail}); {belowTarget} promo{(belowTarget == 1 ? " is" : "s are")} below the 10% goal.",
            leader is null ? "Track who received each promo and who claimed it so you can spot winning offers."
                : $"Reuse the style of {leader.Label} for future promos, and tweak any offer below 10% before running it again.",
            "Individual promo results",
            "Even a small promo can be a big winner if a high percentage of people use it. This ranks which offers work best so you repeat your winners.",
            "Manager & Owner",
            "Improve the discount, wording, or target pet group for any offer scoring under 10%.",
            "For each promo, the percentage of messaged pet owners who actually claimed the offer.",
            10);
    }

    private static BusinessIntelligenceChart ClientExperience(ClinicData data)
    {
        var points = data.Feedback
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "Unspecified" : x.Category)
            .Select(group =>
            {
                var average = group.Average(x => x.Rating);
                var open = group.Count(x => x.Status is "Open" or "Escalated");
                return new BusinessIntelligencePoint(group.Key, average / 5d * 100,
                    Detail: $"{average:0.0} out of 5 stars · {group.Count()} review{(group.Count() == 1 ? "" : "s")} · {open} still open");
            })
            .OrderBy(x => x.PrimaryValue).ThenBy(x => x.Label)
            .Take(6).ToArray();
        var weakest = points.FirstOrDefault();
        return new BusinessIntelligenceChart(
            "Client experience by category",
            "How happy pet owners are with each part of the clinic (goal: 80% / 4.0 stars or higher)",
            "What parts of the clinic experience are making pet owners unhappy?",
            "Happiness score", "", "%", BusinessChartType.HorizontalBar, points, data.Feedback.Count,
            weakest is null ? "No client ratings have been collected yet."
                : $"{weakest.Label} currently has the lowest rating at {weakest.PrimaryValue:0}% ({weakest.Detail}).",
            weakest is null ? "Ask pet owners for quick feedback after visits so you can catch problems early."
                : $"Fix open {weakest.Label.ToLowerInvariant()} complaints first and follow up with unhappy clients before sending them new promos.",
            "Client feedback & complaints",
            "Discounts alone won't keep pet owners coming back if they had a bad experience with wait times, billing, or service. This shows what to fix first.",
            "Manager & Owner",
            "Fix the issue right away whenever any area drops below 80% (4.0 out of 5 stars) or has open complaints.",
            "Turns average star ratings (out of 5) into a 0–100% happiness score, showing the lowest scores first.",
            80);
    }

    private static BusinessIntelligenceChart ClientRetention(ClinicData data, DateTime today)
    {
        var summary = AnalyzeClientRetention(data, today);
        BusinessIntelligencePoint[] points =
        [
            new("Returning regular", summary.ReturningRegulars, Detail: "Visited 2+ times and active within 90 days or booked ahead"),
            new("Recent single visit", summary.RecentSingleVisit, Detail: "Visited once in the last 90 days — ready for a follow-up"),
            new("Due for return (90+d)", summary.DueForReturn, Detail: "Last visit was over 90 days ago with no upcoming appointment"),
            new("Never visited yet", summary.NeverVisited, Detail: "Registered pet owner with no recorded visit yet")
        ];
        var atRisk = summary.DueForReturn + summary.NeverVisited;
        var repeatRate = Percentage(summary.ReturningRegulars, summary.TotalClients);
        var returningSpend = summary.Rows.Where(x => x.Status == "Returning regular").Sum(x => x.TotalSpent);
        var spendNote = returningSpend > 0 ? $" Returning regulars have spent ₱{returningSpend:N0} in paid billing." : string.Empty;
        return new BusinessIntelligenceChart(
            "Client retention & repeat visits",
            "How many pet owners keep coming back vs. who is overdue for a clinic visit",
            "Are pet owners returning to our clinic, or are some slipping away?",
            "Pet owners", "", "clients", BusinessChartType.Column, points, summary.TotalClients,
            summary.TotalClients == 0
                ? "No pet owner profiles are registered yet."
                : $"{summary.RetentionRate:0}% of pet owners are active ({summary.ReturningRegulars} returning regular{(summary.ReturningRegulars == 1 ? "" : "s")}, {repeatRate:0}% repeat rate), while {atRisk} {(atRisk == 1 ? "needs" : "need")} a check-in.{spendNote}",
            atRisk == 0
                ? "Great client loyalty! Keep sending timely vaccination and annual wellness reminders."
                : $"Click the overdue or single-visit bars above to see which pet owners to invite back with a friendly Gmail reminder.",
            "Client profiles, appointments & billing",
            "Keeping existing pet owners coming back is much easier and healthier for pets than constantly finding brand-new clients. This graph spots slipping clients early and tracks repeat spend.",
            "Manager & Owner",
            "Send check-in reminders whenever any pet owner goes past 90 days without a booking or repeat rate drops below 60%.",
            "Groups every registered pet owner by visits, paid billing history, and how recently they visited.");
    }

    public static BiDrillDownResult BuildDrillDown(ClinicData data, string chartTitle, string sliceLabel, DateTime asOfDate)
    {
        var today = asOfDate.Date;

        if (string.Equals(chartTitle, "Client retention & repeat visits", StringComparison.OrdinalIgnoreCase))
        {
            var retention = AnalyzeClientRetention(data, today);
            var matched = retention.Rows
                .Where(x => string.Equals(x.Status, sliceLabel, StringComparison.OrdinalIgnoreCase))
                .Select(x => new BiDrillDownRow(
                    x.ClientName,
                    $"{x.PetName} ({x.Species})",
                    $"{x.VisitCount} visit{(x.VisitCount == 1 ? "" : "s")} · Last: {x.LastVisitDisplay}",
                    $"{x.TotalSpentDisplay}{(x.PromoRedemptions > 0 ? $" ({x.PromoRedemptions} promo)" : string.Empty)}",
                    x.Contact))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} pet owner{(matched.Length == 1 ? "" : "s")} currently in \"{sliceLabel}\".",
                sliceLabel is "Due for return (90+d)" or "Never visited yet"
                    ? "Invite these pet owners back with a friendly reminder or check-in call."
                    : "Keep these pet owners engaged with timely vaccination and wellness reminders.",
                "clients", "Open Client Profiles",
                "CLIENT", "PATIENT", "VISIT HISTORY", "PAID SPEND", "CONTACT", matched);
        }

        if (string.Equals(chartTitle, "Client recency & retention", StringComparison.OrdinalIgnoreCase))
        {
            var matched = data.Clients
                .Where(c =>
                {
                    var days = c.LastVisit.HasValue ? (today - c.LastVisit.Value.Date).TotalDays : 9999;
                    return sliceLabel switch
                    {
                        "0–30 days" => days <= 30,
                        "31–90 days" => days is > 30 and <= 90,
                        "91–180 days" => days is > 90 and <= 180,
                        _ => days > 180
                    };
                })
                .Select(c => new BiDrillDownRow(
                    c.ClientName,
                    $"{c.PetName} ({c.Species})",
                    c.LastVisit?.ToString("MMM d, yyyy") ?? "No visit recorded",
                    c.MarketingConsent ? "Opted in" : "No promo consent",
                    string.IsNullOrWhiteSpace(c.Email) ? c.Phone : c.Email))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} registered pet owner{(matched.Length == 1 ? "" : "s")} in the {sliceLabel} group.",
                "Review these profiles and schedule reminders for anyone overdue for a wellness check.",
                "clients", "Open Client Profiles",
                "CLIENT", "PATIENT", "LAST VISIT", "CONSENT", "CONTACT", matched);
        }

        if (string.Equals(chartTitle, "Appointment demand trend", StringComparison.OrdinalIgnoreCase))
        {
            var start = StartOfWeek(today.AddDays(-14));
            DateTime? targetWeek = null;
            for (var i = 0; i < 9; i++)
            {
                var week = start.AddDays(i * 7);
                if (string.Equals(week.ToString("MMM d"), sliceLabel, StringComparison.OrdinalIgnoreCase))
                {
                    targetWeek = week;
                    break;
                }
            }
            var matched = (targetWeek is { } w
                ? data.Appointments.Where(x => x.Status != "Cancelled" && x.Date.Date >= w && x.Date.Date < w.AddDays(7))
                : [])
                .OrderBy(x => x.Date).ThenBy(x => x.Time)
                .Select(x => new BiDrillDownRow(x.Visit, x.ClientPatient, x.Service, x.Veterinarian, x.Status))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, $"Week of {sliceLabel}",
                $"{matched.Length} non-cancelled appointment{(matched.Length == 1 ? "" : "s")} scheduled during the week of {sliceLabel}.",
                "Check veterinarian coverage and confirm pending visits ahead of busy days.",
                "appointments", "Open Appointments",
                "DATE & TIME", "CLIENT & PATIENT", "SERVICE", "VETERINARIAN", "STATUS", matched);
        }

        if (string.Equals(chartTitle, "Appointment pipeline", StringComparison.OrdinalIgnoreCase))
        {
            var matched = data.Appointments
                .Where(x => string.Equals(x.Status, sliceLabel, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Date).ThenBy(x => x.Time)
                .Select(x => new BiDrillDownRow(x.Visit, x.ClientPatient, x.Service, x.Veterinarian, x.Status))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} appointment{(matched.Length == 1 ? "" : "s")} currently marked \"{sliceLabel}\".",
                sliceLabel is "Pending" or "Scheduled"
                    ? "Confirm these bookings with the pet owner so they don't become no-shows."
                    : "Review these visits to keep the clinic schedule running smoothly.",
                "appointments", "Open Appointments",
                "DATE & TIME", "CLIENT & PATIENT", "SERVICE", "VETERINARIAN", "STATUS", matched);
        }

        if (string.Equals(chartTitle, "Service demand portfolio", StringComparison.OrdinalIgnoreCase)
            || string.Equals(chartTitle, "Top requested services", StringComparison.OrdinalIgnoreCase))
        {
            var matched = data.Appointments
                .Where(x => string.Equals(string.IsNullOrWhiteSpace(x.Service) ? "Unspecified" : x.Service, sliceLabel, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Date)
                .Select(x => new BiDrillDownRow(x.Visit, x.ClientPatient, x.Service, x.Veterinarian, x.Status))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} appointment{(matched.Length == 1 ? "" : "s")} booked for {sliceLabel}.",
                "Make sure exam rooms, vet slots, and supplies are ready for high-demand services.",
                "appointments", "Open Appointments",
                "DATE & TIME", "CLIENT & PATIENT", "SERVICE", "VETERINARIAN", "STATUS", matched);
        }

        if (string.Equals(chartTitle, "Inquiry backlog by category", StringComparison.OrdinalIgnoreCase))
        {
            var matched = data.Inquiries
                .Where(x => string.Equals(string.IsNullOrWhiteSpace(x.Category) ? "Unspecified" : x.Category, sliceLabel, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => IsClosed(x.Status) ? 1 : 0).ThenBy(x => x.Created)
                .Select(x => new BiDrillDownRow(x.ClientName, x.Subject, x.Channel, x.Owner, x.Status))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} client question{(matched.Length == 1 ? "" : "s")} in \"{sliceLabel}\" ({matched.Count(r => !IsClosed(r.Col5))} still open).",
                "Reply to open questions first and record the follow-up date so no lead goes cold.",
                "inquiries", "Open Client Inquiries",
                "CLIENT", "SUBJECT", "SOURCE", "ASSIGNED TO", "STATUS", matched);
        }

        if (string.Equals(chartTitle, "Inquiry channel effectiveness", StringComparison.OrdinalIgnoreCase))
        {
            var matched = data.Inquiries
                .Where(x => string.Equals(string.IsNullOrWhiteSpace(x.Channel) ? "Unspecified" : x.Channel, sliceLabel, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => IsClosed(x.Status) ? 1 : 0).ThenBy(x => x.Created)
                .Select(x => new BiDrillDownRow(x.ClientName, x.Subject, x.Category, x.Owner, x.Status))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} client question{(matched.Length == 1 ? "" : "s")} received via {sliceLabel}.",
                "Check any open items from this source to keep response times fast.",
                "inquiries", "Open Client Inquiries",
                "CLIENT", "SUBJECT", "CATEGORY", "ASSIGNED TO", "STATUS", matched);
        }

        if (string.Equals(chartTitle, "Client experience by category", StringComparison.OrdinalIgnoreCase))
        {
            var matched = data.Feedback
                .Where(x => string.Equals(string.IsNullOrWhiteSpace(x.Category) ? "Unspecified" : x.Category, sliceLabel, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Rating).ThenByDescending(x => x.Date)
                .Select(x => new BiDrillDownRow(x.ClientName, $"{x.Rating}/5 ★ · {x.CaseType}", x.Comment, x.Owner, x.Status))
                .ToArray();
            return new BiDrillDownResult(
                chartTitle, sliceLabel,
                $"{matched.Length} client review{(matched.Length == 1 ? "" : "s")} under \"{sliceLabel}\".",
                "Follow up with any low-rating or open complaints to turn unhappy clients into loyal advocates.",
                "feedback", "Open Client Feedback",
                "CLIENT", "RATING & TYPE", "COMMENT", "ASSIGNED TO", "STATUS", matched);
        }

        // Promotional graphs (Campaign reach & claims, Approval pipeline, Audience, Channel, Conversion)
        IEnumerable<PromotionRecord> promos = chartTitle switch
        {
            "Campaign approval pipeline" => data.Promotions.Where(x => string.Equals(x.Approval, sliceLabel, StringComparison.OrdinalIgnoreCase)),
            "Audience segment performance" => data.Promotions.Where(x => string.Equals(string.IsNullOrWhiteSpace(x.Audience) ? "Unspecified" : x.Audience, sliceLabel, StringComparison.OrdinalIgnoreCase)),
            "Campaign channel effectiveness" => data.Promotions.Where(x => string.Equals(string.IsNullOrWhiteSpace(x.Channel) ? "Unspecified" : x.Channel, sliceLabel, StringComparison.OrdinalIgnoreCase)),
            _ => data.Promotions.Where(x => string.Equals(x.Name, sliceLabel, StringComparison.OrdinalIgnoreCase))
        };
        var promoRows = promos
            .OrderByDescending(x => x.StartDate)
            .Select(x => new BiDrillDownRow(
                $"{x.Name} ({x.Code})",
                x.Audience,
                $"{x.Reach} messaged · {x.Claims} claimed ({Percentage(x.Claims, x.Reach):0.0}%)",
                x.Approval,
                x.Status))
            .ToArray();
        return new BiDrillDownResult(
            chartTitle, sliceLabel,
            $"{promoRows.Length} promotional campaign{(promoRows.Length == 1 ? "" : "s")} matching \"{sliceLabel}\".",
            "Review promo performance, approve waiting drafts, or send reminders for active offers.",
            "promotions", "Open Promotional Offers",
            "CAMPAIGN", "TARGET GROUP", "REACH & CLAIMS", "APPROVAL", "STATUS", promoRows);
    }

    private static bool IsClosed(string status) => status is "Resolved" or "Closed";

    private static DateTime StartOfWeek(DateTime date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-offset);
    }

    private static double Percentage(double value, double total) => total <= 0 ? 0 : value / total * 100;
}

using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public static class TransactionSeederService
{
    private static readonly (string Owner, string Phone, string Email, string Address, string Pet, string Species, string Breed, string Sex, string WeightKg, string Allergies)[] ClientCatalog =
    [
        ("Camille Navarro", "0917 612 3301", "camille.navarro@email.com", "Makati City", "Mocha", "Dog", "Pomeranian", "Female", "3.4 kg", "Chicken meal sensitivity"),
        ("Miguel Villanueva", "0918 441 7209", "miguel.v@email.com", "Quezon City", "Rocky", "Dog", "Labrador Retriever", "Male", "29.2 kg", ""),
        ("Patricia Mendoza", "0920 519 8842", "patricia.mendoza@email.com", "Taguig City", "Mochi", "Cat", "Scottish Fold", "Female", "4.1 kg", ""),
        ("Joshua Aquino", "0917 883 1450", "joshua.aquino@email.com", "Pasig City", "Bruno", "Dog", "French Bulldog", "Male", "11.8 kg", "Dust & scented wipes"),
        ("Clarissa Torres", "0919 302 9174", "clarissa.torres@email.com", "Mandaluyong City", "Cleo", "Cat", "Siamese", "Female", "3.9 kg", ""),
        ("Nathaniel Ramos", "0916 745 2033", "nathaniel.ramos@email.com", "San Juan City", "Kobe", "Dog", "Corgi", "Male", "12.4 kg", ""),
        ("Bianca Castaneda", "0917 209 6618", "bianca.c@email.com", "Paranaque City", "Peaches", "Dog", "Poodle", "Female", "5.6 kg", "Beef protein allergy"),
        ("Lorenzo Pascual", "0918 921 4407", "lorenzo.pascual@email.com", "Alabang, Muntinlupa", "Simba", "Cat", "Maine Coon", "Male", "6.8 kg", ""),
        ("Andrea Morales", "0920 338 5521", "andrea.morales@email.com", "Marikina City", "Chico", "Dog", "Chihuahua", "Male", "2.6 kg", "Penicillin sensitivity"),
        ("Christian Delgado", "0917 490 7734", "christian.d@email.com", "Makati City", "Bella", "Dog", "Siberian Husky", "Female", "22.5 kg", ""),
        ("Hannah Soriano", "0919 615 8029", "hannah.soriano@email.com", "Taguig City", "Nala", "Cat", "British Shorthair", "Female", "4.5 kg", ""),
        ("Rafael Evangelista", "0916 832 1190", "rafael.e@email.com", "Quezon City", "Toby", "Dog", "Dachshund", "Male", "6.2 kg", ""),
        ("Denise Gutierrez", "0917 754 9382", "denise.g@email.com", "Pasig City", "Olive", "Cat", "Ragdoll", "Female", "4.9 kg", "Dairy sensitivity"),
        ("Kenneth Salazar", "0918 267 4512", "kenneth.salazar@email.com", "Mandaluyong City", "Max", "Dog", "German Shepherd", "Male", "32.0 kg", ""),
        ("Katrina Velasquez", "0920 694 3187", "katrina.v@email.com", "Las Pinas City", "Daisy", "Dog", "Bichon Frise", "Female", "5.1 kg", ""),
        ("Paolo Mercado", "0917 118 6405", "paolo.mercado@email.com", "Makati City", "Oreo", "Cat", "Domestic Shorthair", "Male", "4.3 kg", ""),
        ("Samantha Ocampo", "0919 843 2271", "samantha.ocampo@email.com", "Taguig City", "Shadow", "Dog", "Aspin", "Male", "14.7 kg", ""),
        ("Adrian Enriquez", "0916 509 7843", "adrian.enriquez@email.com", "Quezon City", "Cinnamon", "Rabbit", "Holland Lop", "Female", "2.1 kg", ""),
        ("Tricia Tolentino", "0917 936 5014", "tricia.t@email.com", "Pasig City", "Ginger", "Cat", "Persian", "Female", "3.7 kg", "Flea collar irritation"),
        ("Jerome Alcantara", "0918 174 8926", "jerome.a@email.com", "San Juan City", "Cooper", "Dog", "Beagle", "Male", "10.9 kg", ""),
        ("Mikaela Santiago", "0920 482 6139", "mikaela.s@email.com", "Paranaque City", "Boba", "Dog", "Shih Tzu", "Male", "5.8 kg", ""),
        ("Francis Concepcion", "0917 325 9740", "francis.c@email.com", "Makati City", "Yuki", "Cat", "Japanese Bobtail", "Female", "3.6 kg", ""),
        ("angelica.perez", "0919 711 3568", "angelica.perez@email.com", "Taguig City", "Loki", "Dog", "Jack Russell Terrier", "Male", "7.4 kg", ""),
        ("Dominic Galang", "0916 298 4415", "dominic.galang@email.com", "Quezon City", "Kiko", "Bird", "Cockatiel", "Male", "0.1 kg", ""),
        ("Bea Domingo", "0917 643 1829", "bea.domingo@email.com", "Pasig City", "Poppy", "Dog", "Maltese", "Female", "3.5 kg", ""),
        ("Carlo Espiritu", "0918 552 7094", "carlo.espiritu@email.com", "Mandaluyong City", "Buster", "Dog", "Pug", "Male", "8.3 kg", "Heat sensitivity"),
        ("Tessa Roxas", "0920 187 9632", "tessa.roxas@email.com", "Makati City", "Mittens", "Cat", "Calico", "Female", "4.0 kg", ""),
        ("Vince Magbanua", "0917 805 2417", "vince.m@email.com", "Taguig City", "Zorro", "Dog", "Schnauzer", "Male", "9.1 kg", ""),
        ("Erika Limjoco", "0919 428 6350", "erika.limjoco@email.com", "Quezon City", "Sunny", "Dog", "Golden Retriever", "Female", "26.4 kg", ""),
        ("Gavin De Leon", "0916 961 5208", "gavin.deleon@email.com", "San Juan City", "Tofu", "Cat", "Puspin", "Male", "4.2 kg", ""),
        ("Nicole Adriano", "0917 249 8173", "nicole.adriano@email.com", "Pasig City", "Teddy", "Dog", "Chow Chow", "Male", "24.8 kg", "Poultry allergy"),
        ("Marco Javier", "0918 730 1945", "marco.javier@email.com", "Paranaque City", "Kiwi", "Bird", "Lovebird", "Female", "0.1 kg", ""),
        ("Lianne Pineda", "0920 853 4726", "lianne.pineda@email.com", "Makati City", "Cloud", "Dog", "Samoyed", "Male", "23.1 kg", ""),
        ("Sean Macapagal", "0917 516 9082", "sean.m@email.com", "Taguig City", "Matcha", "Cat", "Siamese", "Female", "3.8 kg", "")
    ];

    private static readonly string[] Services =
    [
        "Annual wellness exam",
        "Core vaccination",
        "Dermatology follow-up",
        "Dental assessment",
        "Senior care assessment",
        "Nail trim & wellness"
    ];

    private static readonly string[] TimeSlots =
    [
        "08:30", "09:00", "09:30", "10:00", "10:30", "11:00", "11:30",
        "13:00", "13:30", "14:00", "14:30", "15:00", "15:30", "16:00", "16:30"
    ];

    private static readonly string[] PaymentMethods = ["Cash", "GCash", "Card", "Bank transfer"];

    private static readonly (string Subject, string Category, string Details)[] InquiryTemplates =
    [
        ("5-in-1 and anti-rabies booster schedule", "Appointment", "Asked about available weekday morning vaccination slots and required vaccine booklet."),
        ("New puppy starter package pricing", "New client", "Comparing consultation, deworming, and first puppy shot inclusions."),
        ("Mild itching after ear drop medication", "Post-visit care", "Requested vet advice on whether to continue ear drops for two more days."),
        ("Dental prophylaxis estimate and fasting prep", "Services & pricing", "Asked how many hours of fasting are needed before scaling and approximate fee."),
        ("Reschedule afternoon wellness check", "Appointment", "Needs to move visit from Tuesday morning to Thursday afternoon."),
        ("Senior blood chemistry package availability", "Services & pricing", "Checking whether fasting senior wellness labs are available on Saturdays."),
        ("Official receipt copy for pet insurance", "Billing", "Requested a printed and emailed copy of last week's clinic invoice."),
        ("Skin redness around paws after rainy walk", "Post-visit care", "Owner noticed paw licking and asked if an earlier dermatology slot is open."),
        ("Promo eligibility for annual checkup", "Promotion", "Asked whether active wellness promo codes apply to multi-pet families."),
        ("First-time cat boarding & wellness requirements", "New client", "Asked which vaccinations are required prior to checkup and grooming.")
    ];

    private static readonly (string CaseType, int Rating, string Category, string Priority, string Comment, string Resolution)[] FeedbackTemplates =
    [
        ("Compliment", 5, "Veterinarian", "Low", "The veterinarian handled my pet calmly and explained the vaccine schedule clearly.", "Shared compliment with the care team."),
        ("Compliment", 5, "Service", "Low", "Fast check-in and smooth GCash billing checkout at the front desk.", "Thanked client via Gmail."),
        ("Feedback", 4, "Service", "Low", "Great care overall; clearer signage for cat waiting area would help.", "Added to monthly clinic facility review."),
        ("Feedback", 4, "Follow-up", "Low", "Helpful post-visit care instructions and quick reply to our email question.", "Logged as positive follow-through."),
        ("Complaint", 3, "Wait time", "Medium", "Waited 25 minutes past our confirmed slot during Saturday morning rush.", "Apologized and offered priority check-in for next booster."),
        ("Feedback", 5, "Facilities", "Low", "Examination rooms smelled clean and our dog was relaxed throughout the checkup.", "Shared with clinic staff."),
        ("Complaint", 2, "Wait time", "High", "Queue moved slowly after an emergency walk-in without timely status updates.", "Manager contacted client and updated lobby wait-time protocol."),
        ("Feedback", 4, "Billing", "Medium", "Clear itemized receipt; would love digital vaccine history attached next time.", "Enabled printable chart summary during checkout."),
        ("Compliment", 5, "Veterinarian", "Low", "Dr. checked every detail of our senior dog's joints and diet plan.", "Shared with attending veterinarian."),
        ("Complaint", 3, "Follow-up", "Medium", "Expected a follow-up check-in message sooner after ear treatment.", "Scheduled automated 7-day follow-up reminder.")
    ];

    private static readonly (string Complaint, string Vitals, string Assessment, string Plan, string Rx, string Vaccines, string FollowUp, string Instructions)[] ConsultationTemplates =
    [
        ("Annual preventive wellness exam", "Temp 38.4°C, HR 98 bpm, BCS 5/9, alert and hydrated.", "Healthy adult patient; coat and dentition in good condition.", "Routine preventive care and monthly parasite prevention.", "Broad-spectrum chewable monthly", "", "Annual wellness check in 12 months.", "Continue balanced diet and fresh water daily."),
        ("Core vaccination booster visit", "Temp 38.5°C, HR 104 bpm, lymph nodes normal.", "Clinically fit for scheduled booster vaccination.", "Administered scheduled vaccine and monitored 15 minutes post-injection.", "", "5-in-1 DHPPiL + Anti-Rabies booster", "Next annual booster in 12 months.", "Monitor injection site and appetite for 24 hours; avoid bathing for 5 days."),
        ("Intermittent scratching and ear shake", "Temp 38.6°C, mild erythema in right ear canal.", "Mild allergic otitis externa secondary to seasonal sensitivity.", "Gentle ear cleanse and topical anti-inflammatory drops for 7 days.", "Soothing ear cleanser & medicated drops BID", "", "Recheck ear canal in 7 days.", "Keep ears dry after baths and prevent scratching with soft collar if needed."),
        ("Routine dental tartar assessment", "Temp 38.3°C, mild grade 1 calculus on upper premolars.", "Mild gingivitis without loose teeth.", "Home dental brushing routine and scheduled dental wellness follow-up.", "Enzymatic pet toothpaste daily", "", "Dental reassessment in 6 months.", "Brush teeth 3–4 times weekly and offer vet-approved dental chews."),
        ("Senior mobility and wellness check", "Temp 38.2°C, HR 92 bpm, mild hind-limb stiffness.", "Early age-related joint stiffness; heart and lungs clear.", "Joint support supplementation and controlled low-impact daily walks.", "Omega-3 + glucosamine chewable once daily", "", "Recheck mobility and weight in 30 days.", "Provide warm non-slip bedding and avoid jumping from high furniture."),
        ("Nail trim and paw pad wellness check", "Temp 38.5°C, paw pads intact, nails overgrown.", "Healthy paws; routine grooming maintenance completed.", "Trimmed nails safely and inspected interdigital spaces.", "", "", "Routine nail trim every 4–6 weeks.", "Wipe paws clean after outdoor walks to prevent irritation.")
    ];

    public static void PopulateTransactions(ClinicData data, string tenantId, int targetTransactionCount = 200)
    {
        var today = DateTime.Today;
        var allowPromotions = tenantId is "tenant-b" or "tenant-c";
        var allowEngagementAndInventory = tenantId is "tenant-b" or "tenant-c";
        var (receptionist, manager, primaryVet, _) = tenantId switch
        {
            "tenant-b" => ("Sam Reyes", "Jamie Tan", "Dr. Noah Lim", "Morgan Yu"),
            "tenant-c" => ("Riley Cruz", "Drew Santos", "Dr. Zoe Ramos", "Taylor Cruz"),
            _ => ("Alex Morgan", "Jordan Lee", "Dr. Mia Garcia", "Casey Rivera")
        };
        var veterinarians = new[] { primaryVet, "Dr. Luis Mendoza", "Dr. Ava Villanueva" };
        var seedValue = tenantId switch
        {
            "tenant-b" => 202602,
            "tenant-c" => 202603,
            _ => 202601
        };
        var rng = new Random(seedValue);

        // 0. Enrich base clients with realistic clinical metadata if empty (never changes IDs or LastVisit)
        EnrichBaseClients(data.Clients);

        // 1. Ensure 40 clients total (6 base + 34 realistic generated clients CL-1050..CL-1083)
        var existingClientIds = data.Clients.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ClientCatalog.Length; i++)
        {
            var id = $"CL-{1050 + i}";
            if (existingClientIds.Contains(id)) continue;
            var entry = ClientCatalog[i];
            var ownerName = entry.Owner == "angelica.perez" ? "Angelica Perez" : entry.Owner;
            DateTime? lastVisit = i switch
            {
                < 24 => today.AddDays(-rng.Next(2, 48)),        // Returning regulars
                < 28 => null,                                   // Recent single visit (1 appt in last 10 days)
                < 32 => today.AddDays(-rng.Next(110, 175)),     // Due for return (90+d)
                _ => null                                       // Never visited yet
            };
            data.Clients.Add(new ClientRecord
            {
                Id = id,
                ClientName = ownerName,
                Phone = entry.Phone,
                Email = entry.Email,
                Address = entry.Address,
                MarketingConsent = i % 6 != 4,
                LastVisit = lastVisit,
                PetName = entry.Pet,
                Species = entry.Species,
                Breed = entry.Breed,
                Sex = entry.Sex,
                Birthday = today.AddMonths(-rng.Next(8, 108)),
                WeightKg = entry.WeightKg,
                Allergies = entry.Allergies,
                MicrochipNumber = $"MC-900{1050 + i}"
            });
            existingClientIds.Add(id);
        }

        // Preserve smoke-test invariant clients untouched for generated appointments/billing:
        // CL-1043 (Marco, lapsed), CL-1044 (Isabella, exact ₱1,600 / 1 promo), CL-1045 (Daniel)
        var returningPool = data.Clients
            .Where(x => x.Id is not ("CL-1043" or "CL-1044" or "CL-1045") &&
                        int.TryParse(x.Id.Split('-').LastOrDefault(), out var num) &&
                        (num >= 1046 && num <= 1073))
            .ToArray();
        if (returningPool.Length == 0)
            returningPool = data.Clients.Where(x => x.Id is not ("CL-1043" or "CL-1044" or "CL-1045")).ToArray();

        var recentSinglePool = data.Clients
            .Where(x => int.TryParse(x.Id.Split('-').LastOrDefault(), out var num) && num is >= 1074 and <= 1077)
            .ToArray();

        // 2. Ensure extra Inventory items on Tenant B & C (keep INV-100..INV-103 untouched!)
        if (allowEngagementAndInventory)
        {
            var existingInv = data.Inventory.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!existingInv.Contains("INV-104"))
                data.Inventory.Add(new InventoryRecord { Id = "INV-104", ItemName = "Heartworm chewables", Category = "Medication", BatchNumber = "HWC-2026-07", ExpiryDate = today.AddMonths(10), Quantity = 22, ReorderLevel = 8, Unit = "packs", UpdatedUtc = DateTime.UtcNow });
            if (!existingInv.Contains("INV-105"))
                data.Inventory.Add(new InventoryRecord { Id = "INV-105", ItemName = "Dental scaling gel", Category = "Supplies", BatchNumber = "DNT-2026-05", ExpiryDate = today.AddMonths(9), Quantity = 14, ReorderLevel = 5, Unit = "tubes", UpdatedUtc = DateTime.UtcNow });
        }

        // 3. Top up Appointments to targetTransactionCount (200)
        var existingApptIds = data.Appointments.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextApptNum = MaxNumericSuffix(existingApptIds, 2092) + 1;
        var generatedAppointments = new List<AppointmentRecord>();

        // Ensure each recent-single-visit client (CL-1074..CL-1077) gets exactly 1 recent visit if not present yet
        foreach (var singleClient in recentSinglePool)
        {
            if (data.Appointments.Count >= targetTransactionCount) break;
            if (data.Appointments.Any(x => string.Equals(x.ClientId, singleClient.Id, StringComparison.OrdinalIgnoreCase))) continue;
            var appt = new AppointmentRecord
            {
                Id = $"AP-{nextApptNum++}",
                Date = today.AddDays(-rng.Next(2, 12)),
                Time = TimeSlots[rng.Next(TimeSlots.Length)],
                ClientId = singleClient.Id,
                ClientName = singleClient.ClientName,
                PetName = singleClient.PetName,
                Service = Services[rng.Next(Services.Length)],
                Veterinarian = veterinarians[rng.Next(veterinarians.Length)],
                Status = "Completed",
                Notes = "First clinic wellness visit completed smoothly."
            };
            data.Appointments.Add(appt);
            existingApptIds.Add(appt.Id);
            generatedAppointments.Add(appt);
        }

        while (data.Appointments.Count < targetTransactionCount)
        {
            var idx = data.Appointments.Count;
            var client = returningPool[rng.Next(returningPool.Length)];
            var service = Services[rng.Next(Services.Length)];
            var vet = rng.Next(100) < 52 ? primaryVet : veterinarians[rng.Next(1, veterinarians.Length)];

            DateTime date;
            string status;
            if (idx < 12)
            {
                // Today's active clinic queue
                date = today;
                status = (idx % 4) switch
                {
                    0 => "Confirmed",
                    1 => "Checked in",
                    2 => "Scheduled",
                    _ => "Pending"
                };
            }
            else if (idx < 36)
            {
                // Upcoming appointments over next 21 days
                date = today.AddDays(rng.Next(1, 22));
                status = rng.Next(100) < 62 ? "Confirmed" : "Scheduled";
            }
            else
            {
                // Historical appointments spread over the past 115 days
                date = today.AddDays(-rng.Next(1, 116));
                status = rng.Next(100) < 92 ? "Completed" : "Cancelled";
            }

            var appt = new AppointmentRecord
            {
                Id = $"AP-{nextApptNum++}",
                Date = date,
                Time = TimeSlots[rng.Next(TimeSlots.Length)],
                ClientId = client.Id,
                ClientName = client.ClientName,
                PetName = client.PetName,
                Service = service,
                Veterinarian = vet,
                Status = status,
                Notes = status switch
                {
                    "Cancelled" => "Client requested cancellation due to schedule conflict.",
                    "Checked in" => "Arrived at front desk; weight and temperature logged.",
                    "Completed" => $"Completed {service.ToLowerInvariant()} with care notes recorded.",
                    _ => $"Scheduled {service.ToLowerInvariant()} for {client.PetName}."
                }
            };
            data.Appointments.Add(appt);
            existingApptIds.Add(appt.Id);
            generatedAppointments.Add(appt);
        }

        // 4. Top up Billing Transactions to targetTransactionCount (200)
        // Strict rule: Tenant A has ZERO promotions on any billing record!
        var existingBillIds = data.Billing.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var billedApptIds = data.Billing.Where(x => !string.IsNullOrWhiteSpace(x.AppointmentId))
            .Select(x => x.AppointmentId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextBillNum = MaxNumericSuffix(existingBillIds, 1003) + 1;

        var billableAppointments = data.Appointments
            .Where(x => x.Status is "Completed" or "Checked in" or "Confirmed"
                        && x.Date.Date <= today
                        && x.ClientId is not ("CL-1043" or "CL-1044" or "CL-1045")
                        && !billedApptIds.Contains(x.Id))
            .OrderByDescending(x => x.Date)
            .ToList();

        var redeemablePromos = allowPromotions
            ? data.Promotions.Where(x => x.Approval == "Approved" && x.Id is "PRO-110" or "PRO-107" or "PRO-106").ToArray()
            : [];

        var billCursor = 0;
        while (data.Billing.Count < targetTransactionCount)
        {
            AppointmentRecord? linkedAppt = billCursor < billableAppointments.Count ? billableAppointments[billCursor++] : null;
            ClientRecord client;
            string service;
            DateTime billDate;
            string appointmentId;

            if (linkedAppt is not null)
            {
                client = data.Clients.FirstOrDefault(x => string.Equals(x.Id, linkedAppt.ClientId, StringComparison.OrdinalIgnoreCase))
                    ?? returningPool[rng.Next(returningPool.Length)];
                service = linkedAppt.Service;
                billDate = linkedAppt.Date.Date;
                appointmentId = linkedAppt.Id;
                billedApptIds.Add(linkedAppt.Id);
            }
            else
            {
                client = returningPool[rng.Next(returningPool.Length)];
                service = Services[rng.Next(Services.Length)];
                billDate = today.AddDays(-rng.Next(0, 110));
                appointmentId = string.Empty;
            }

            // Recent single-visit clients shouldn't have LastVisit stamped via bills if we want them in "Recent single visit"
            var isRecentSingle = int.TryParse(client.Id.Split('-').LastOrDefault(), out var cidNum) && cidNum is >= 1074 and <= 1077;
            var subtotal = BillingWorkflowService.DefaultPriceForService(service);
            if (rng.Next(100) < 25) subtotal += 250m; // optional add-on supply/lab fee

            var statusRoll = rng.Next(100);
            var paymentStatus = billDate == today && statusRoll >= 80
                ? "Unpaid"
                : statusRoll < 86 ? "Paid"
                : statusRoll < 91 ? "Partial"
                : statusRoll < 97 ? "Unpaid"
                : "Voided";

            PromotionRecord? promo = null;
            var discount = 0m;
            if (allowPromotions && redeemablePromos.Length > 0 && paymentStatus is "Paid" or "Partial" && !isRecentSingle && rng.Next(100) < 36)
            {
                promo = billDate >= today.AddDays(-5)
                    ? redeemablePromos.FirstOrDefault(x => x.Id == "PRO-110") ?? redeemablePromos[0]
                    : redeemablePromos[rng.Next(redeemablePromos.Length)];
                discount = BillingWorkflowService.CalculateDiscount(subtotal, promo.OfferValue);
            }

            var finalAmount = Math.Max(0m, subtotal - discount);
            var bill = new BillingRecord
            {
                Id = $"BIL-{nextBillNum++}",
                Date = billDate,
                ClientId = client.Id,
                ClientName = client.ClientName,
                PetName = client.PetName,
                AppointmentId = appointmentId,
                Service = service,
                Description = string.IsNullOrWhiteSpace(appointmentId) ? $"Walk-in {service.ToLowerInvariant()}" : $"{service} checkout",
                SubtotalAmount = subtotal,
                PromotionId = promo?.Id ?? string.Empty,
                PromotionCode = promo?.Code ?? string.Empty,
                PromotionName = promo?.Name ?? string.Empty,
                DiscountAmount = discount,
                FinalAmount = finalAmount,
                PaymentMethod = PaymentMethods[rng.Next(PaymentMethods.Length)],
                PaymentStatus = paymentStatus,
                HandledBy = rng.Next(100) < 75 ? receptionist : manager,
                Notes = promo is not null ? $"Applied approved clinic promo {promo.Code}." : string.Empty,
                PromotionClaimRecorded = promo is not null && paymentStatus is "Paid" or "Partial",
                CreatedUtc = DateTime.SpecifyKind(billDate.AddHours(9 + rng.Next(0, 8)), DateTimeKind.Utc)
            };
            data.Billing.Add(bill);
            existingBillIds.Add(bill.Id);

            if (!isRecentSingle && paymentStatus is "Paid" or "Partial" && (!client.LastVisit.HasValue || billDate > client.LastVisit.Value.Date))
                client.LastVisit = billDate;
        }

        // Sync promotion claim metrics on Tenant B / C without breaking PromotionWorkflowService validation
        if (allowPromotions)
        {
            foreach (var promo in data.Promotions.Where(x => x.Id is "PRO-110" or "PRO-107" or "PRO-106"))
            {
                var redeemedCount = data.Billing.Count(x => string.Equals(x.PromotionId, promo.Id, StringComparison.OrdinalIgnoreCase) && x.PaymentStatus is "Paid" or "Partial");
                if (redeemedCount > promo.Claims)
                    promo.Claims = redeemedCount;
                if (promo.Reach < promo.Claims * 4)
                    promo.Reach = Math.Max(promo.Reach, promo.Claims * 4 + 12);
                promo.Conversion = promo.Reach == 0 ? 0 : Math.Clamp((int)Math.Round(promo.Claims * 100.0 / promo.Reach), 0, 100);
            }
        }

        // 5. Top up Inquiries to 45
        var existingInqIds = data.Inquiries.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextInqNum = MaxNumericSuffix(existingInqIds, 3021) + 1;
        string[] inquiryChannels = ["Email", "Phone", "Website", "Messenger", "Walk-in"];
        string[] inquiryStatuses = ["New", "Open", "Follow-up", "Resolved", "Closed"];
        string[] priorities = ["Low", "Medium", "High", "Urgent"];
        while (data.Inquiries.Count < 45)
        {
            var client = returningPool[rng.Next(returningPool.Length)];
            var template = InquiryTemplates[rng.Next(InquiryTemplates.Length)];
            var created = today.AddDays(-rng.Next(0, 45));
            var status = created < today.AddDays(-7)
                ? (rng.Next(100) < 78 ? "Resolved" : "Closed")
                : inquiryStatuses[rng.Next(inquiryStatuses.Length)];
            var priority = status is "Resolved" or "Closed" ? priorities[rng.Next(3)] : priorities[rng.Next(priorities.Length)];
            DateTime? followUp = status is "Resolved" or "Closed"
                ? null
                : priority == "Urgent" ? today : today.AddDays(rng.Next(0, 4));
            data.Inquiries.Add(new InquiryRecord
            {
                Id = $"INQ-{nextInqNum++}",
                Created = created,
                ClientName = client.ClientName,
                Contact = client.Email,
                PetName = client.PetName,
                Channel = inquiryChannels[rng.Next(inquiryChannels.Length)],
                Category = template.Category,
                Subject = template.Subject,
                Details = template.Details,
                Priority = priority,
                Status = status,
                PreferredChannel = "Email",
                CommunicationConsent = client.MarketingConsent,
                Owner = rng.Next(100) < 75 ? receptionist : manager,
                FollowUpDate = followUp,
                LastContactChannel = status is "Resolved" or "Closed" ? "Email" : string.Empty,
                LastContactOutcome = status is "Resolved" or "Closed" ? "Answered via Gmail and booked follow-up" : string.Empty,
                LastContactUtc = status is "Resolved" or "Closed" ? created.AddHours(3).ToUniversalTime() : null
            });
        }

        // 6. Top up Complaints & Feedback to 40
        var existingFbIds = data.Feedback.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextFbNum = MaxNumericSuffix(existingFbIds, 512) + 1;
        string[] fbChannels = ["Email", "Phone", "Website", "Messenger", "Walk-in"];
        while (data.Feedback.Count < 40)
        {
            var client = returningPool[rng.Next(returningPool.Length)];
            var template = FeedbackTemplates[rng.Next(FeedbackTemplates.Length)];
            var date = today.AddDays(-rng.Next(1, 75));
            var isComplaint = template.CaseType == "Complaint";
            var isOpen = isComplaint && date >= today.AddDays(-6) && rng.Next(100) < 40;
            var status = isOpen ? (template.Priority == "High" ? "Escalated" : "Open") : (isComplaint ? "Closed" : "Reviewed");
            data.Feedback.Add(new FeedbackRecord
            {
                Id = $"FB-{nextFbNum++}",
                Date = date,
                ClientName = client.ClientName,
                Contact = client.Email,
                PetName = client.PetName,
                CaseType = template.CaseType,
                Channel = fbChannels[rng.Next(fbChannels.Length)],
                Rating = template.Rating,
                Category = template.Category,
                Priority = template.Priority,
                Comment = template.Comment,
                Status = status,
                Escalation = status == "Escalated" ? "Manager review" : "None",
                ConsentToFollowUp = true,
                Owner = isComplaint ? manager : receptionist,
                FollowUpDate = isOpen ? today.AddDays(1) : null,
                ResolutionNotes = isOpen ? string.Empty : template.Resolution,
                LastContactChannel = isOpen ? string.Empty : "Email",
                LastContactUtc = isOpen ? null : date.AddHours(6).ToUniversalTime()
            });
        }

        // 7. Top up Consultations / Medical Records to 60 (assigned to primaryVet, linking to real appointments)
        // Reassign any legacy AP-DEMO-* appointments created under Tenant A's vet name inside Tenant B or C
        if (tenantId is "tenant-b" or "tenant-c")
        {
            foreach (var legacyDemoAppt in data.Appointments.Where(x =>
                         x.Id.StartsWith("AP-DEMO-", StringComparison.OrdinalIgnoreCase) &&
                         string.Equals(x.Veterinarian, "Dr. Mia Garcia", StringComparison.OrdinalIgnoreCase)))
            {
                legacyDemoAppt.Veterinarian = primaryVet;
            }
        }

        var existingConIds = data.Consultations.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usedApptForCon = data.Consultations.Select(x => x.AppointmentId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextConNum = MaxNumericSuffix(existingConIds, 101) + 1;
        var vetVisits = data.Appointments
            .Where(x => string.Equals(x.Veterinarian, primaryVet, StringComparison.OrdinalIgnoreCase)
                        && x.Date.Date <= today
                        && x.Status != "Cancelled"
                        && !usedApptForCon.Contains(x.Id))
            .OrderByDescending(x => x.Date)
            .ToArray();

        foreach (var visit in vetVisits)
        {
            if (data.Consultations.Count >= 60) break;
            var tpl = ConsultationTemplates[rng.Next(ConsultationTemplates.Length)];
            var isHistorical = visit.Date.Date < today;
            var useSupply = allowEngagementAndInventory && rng.Next(100) < 40;
            data.Consultations.Add(new ConsultationRecord
            {
                Id = $"CON-{nextConNum++}",
                AppointmentId = visit.Id,
                Date = visit.Date.Date,
                ClientName = visit.ClientName,
                PetName = visit.PetName,
                Veterinarian = primaryVet,
                ChiefComplaint = tpl.Complaint,
                Vitals = tpl.Vitals,
                Assessment = tpl.Assessment,
                TreatmentPlan = tpl.Plan,
                Prescriptions = tpl.Rx,
                Vaccinations = tpl.Vaccines,
                FollowUpPlan = tpl.FollowUp,
                ClientInstructions = tpl.Instructions,
                MedicalNotes = $"Recorded during {visit.Service.ToLowerInvariant()} visit.",
                Status = isHistorical ? "Completed" : "In progress",
                UsedInventoryItemId = useSupply ? "INV-102" : string.Empty,
                UsedInventoryItemName = useSupply ? "Hypoallergenic shampoo" : string.Empty,
                UsedInventoryQuantity = useSupply ? 1 : 0
            });
            usedApptForCon.Add(visit.Id);
        }

        // 8. Top up Reminders to 35 on Tenant B & C (all Gmail / Email-only)
        if (allowEngagementAndInventory)
        {
            var existingRemIds = data.Reminders.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var nextRemNum = MaxNumericSuffix(existingRemIds, 812) + 1;
            string[] reminderTypes = ["Vaccination reminder", "Appointment reminder", "Post-visit check-in", "Wellness recall", "Follow-up visit"];
            while (data.Reminders.Count < 35)
            {
                var client = returningPool[rng.Next(returningPool.Length)];
                var idx = data.Reminders.Count;
                DateTime due;
                string status;
                DateTime? sentUtc = null;
                if (idx < 18)
                {
                    due = today.AddDays(-rng.Next(2, 40));
                    status = "Sent";
                    sentUtc = due.AddHours(10).ToUniversalTime();
                }
                else if (idx < 23)
                {
                    due = today;
                    status = "Pending";
                }
                else if (idx < 26)
                {
                    due = today.AddDays(-rng.Next(1, 5));
                    status = "Pending";
                }
                else
                {
                    due = today.AddDays(rng.Next(1, 21));
                    status = "Scheduled";
                }

                var type = reminderTypes[rng.Next(reminderTypes.Length)];
                data.Reminders.Add(new ReminderRecord
                {
                    Id = $"REM-{nextRemNum++}",
                    ClientId = client.Id,
                    ClientName = client.ClientName,
                    PetName = client.PetName,
                    Type = type,
                    Channel = "Email",
                    DueDate = due,
                    Status = status,
                    SentUtc = sentUtc,
                    Message = $"Hi {client.ClientName}, friendly PawCare reminder for {client.PetName}'s {type.ToLowerInvariant()}."
                });
            }
        }
    }

    private static void EnrichBaseClients(IEnumerable<ClientRecord> clients)
    {
        var metadata = new Dictionary<string, (string Weight, string Allergies, string Microchip)>(StringComparer.OrdinalIgnoreCase)
        {
            ["CL-1048"] = ("5.4 kg", "Scented grooming sprays", "MC-9001048"),
            ["CL-1047"] = ("3.8 kg", "", "MC-9001047"),
            ["CL-1046"] = ("28.5 kg", "Chicken-based kibble", "MC-9001046"),
            ["CL-1045"] = ("1.9 kg", "", "MC-9001045"),
            ["CL-1044"] = ("16.2 kg", "Penicillin sensitivity", "MC-9001044"),
            ["CL-1043"] = ("11.4 kg", "", "MC-9001043")
        };
        foreach (var client in clients)
        {
            if (!metadata.TryGetValue(client.Id, out var info)) continue;
            if (string.IsNullOrWhiteSpace(client.WeightKg)) client.WeightKg = info.Weight;
            if (string.IsNullOrWhiteSpace(client.Allergies) && !string.IsNullOrWhiteSpace(info.Allergies)) client.Allergies = info.Allergies;
            if (string.IsNullOrWhiteSpace(client.MicrochipNumber)) client.MicrochipNumber = info.Microchip;
        }
    }

    private static int MaxNumericSuffix(IEnumerable<string> ids, int floor) =>
        ids.Select(x => int.TryParse(x.Split('-').LastOrDefault(), out var val) ? val : floor)
            .DefaultIfEmpty(floor)
            .Max();
}

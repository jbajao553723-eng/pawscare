using Microsoft.Data.SqlClient;
using PawCare.Desktop.Controllers;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

var testRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCare", "data", "test-runs", Guid.NewGuid().ToString("N"));
var databasePrefix = $"PawCareTest{Guid.NewGuid():N}"[..19];
var firstServer = Environment.GetEnvironmentVariable("PAWCARE_TEST_SQL_SERVER") ?? @".\SQLEXPRESS";
var paths = new DatabasePaths(testRoot, firstServer, databasePrefix);
var secondPaths = new DatabasePaths(Path.Combine(testRoot, "alternate-deployment"), firstServer, databasePrefix + "Other");
var cleanupNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var alternateCleanupNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

try
{
    var master = new MasterDatabase(paths);
    master.Initialize();
    cleanupNames.UnionWith([paths.MasterDatabaseName, paths.TenantDatabaseName("tenant-a"), paths.TenantDatabaseName("tenant-b"), paths.TenantDatabaseName("tenant-c")]);

    var tenants = master.GetTenants();
    Assert(DatabaseExists(paths, paths.MasterDatabaseName), "master SQL Server database created");
    Assert(tenants.Count == 3, "three tenant organizations registered");
    Assert(tenants.Single(x => x.Id == "tenant-a").SubscriptionPlanCode == "MAIN", "tenant A starts on Main Transaction");
    Assert(tenants.Single(x => x.Id == "tenant-b").SubscriptionPlanCode == "PROMO", "tenant B starts on Promotional");
    Assert(tenants.Single(x => x.Id == "tenant-c").SubscriptionPlanCode == "FULL", "tenant C starts on Full Clinic");
    Assert(tenants.Single(x => x.Id == "tenant-a").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Clinical), "Main Transaction includes minimum clinical workflow");
    Assert(tenants.Single(x => x.Id == "tenant-a").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Reports), "Main Transaction includes business intelligence reports");
    Assert(tenants.Single(x => x.Id == "tenant-a").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Backup) &&
        !tenants.Single(x => x.Id == "tenant-a").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Satisfaction) &&
        !tenants.Single(x => x.Id == "tenant-a").SubscriptionFeatures.HasFlag(SubscriptionFeatures.IncrementalSync),
        "Main Transaction keeps backup while advanced engagement and sync stay locked");
    Assert(tenants.Single(x => x.Id == "tenant-b").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Promotions) &&
        tenants.Single(x => x.Id == "tenant-b").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Satisfaction) &&
        tenants.Single(x => x.Id == "tenant-b").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Inventory) &&
        tenants.Single(x => x.Id == "tenant-b").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Reports) &&
        !tenants.Single(x => x.Id == "tenant-b").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching), "Promotional adds engagement and veterinary inventory without branching");
    Assert(tenants.Single(x => x.Id == "tenant-c").SubscriptionFeatures.HasFlag(SubscriptionFeatures.IncrementalSync) &&
        tenants.Single(x => x.Id == "tenant-c").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Inventory),
        "Full Clinic includes advanced sync and inventory");

    foreach (var tenant in tenants)
    {
        var tenantStore = new ClinicDataStore(tenant.DatabasePath, tenant.Id, "bootstrap", "Bootstrap", paths);
        tenantStore.Load();
        Assert(DatabaseExists(paths, tenant.DatabasePath), $"isolated SQL Server database created for {tenant.Code}");
        Assert(tenantStore.Data.Appointments.Count >= 200 && tenantStore.Data.Billing.Count >= 200,
            $"{tenant.Code} seeds at least 200 appointments ({tenantStore.Data.Appointments.Count}) and 200 billing transactions ({tenantStore.Data.Billing.Count})");
        if (tenant.Id == "tenant-a")
        {
            Assert(tenantStore.Data.Billing.All(x => string.IsNullOrWhiteSpace(x.PromotionId) && string.IsNullOrWhiteSpace(x.PromotionCode) && x.DiscountAmount == 0m),
                "Tenant A (Main Transaction) seeds 200 billing transactions with zero promotions attached");
        }
        else
        {
            Assert(tenantStore.Data.Billing.Any(x => !string.IsNullOrWhiteSpace(x.PromotionId) && x.DiscountAmount > 0m),
                $"{tenant.Code} seeds realistic promotional billing redemptions");
        }
        using var countConn = OpenDatabase(paths, tenant.DatabasePath);
        Assert(TableCount(countConn, "AppointmentTransactions") >= 200 && TableCount(countConn, "BillingTransactions") >= 200,
            $"{tenant.Code} normalized 3NF tables contain >= 200 AppointmentTransactions and >= 200 BillingTransactions");
        using var optCmd = countConn.CreateCommand();
        optCmd.CommandText = """
            SELECT CASE
                WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Billing_ActiveUpdated' AND object_id = OBJECT_ID(N'dbo.Billing'))
                 AND EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AppointmentTransactions_DateStatus' AND object_id = OBJECT_ID(N'dbo.AppointmentTransactions'))
                 AND EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConsultationRecords_VetDate' AND object_id = OBJECT_ID(N'dbo.ConsultationRecords'))
                 AND OBJECT_ID(N'dbo.CK_BillingTransactions_NonNegativeAmounts', N'C') IS NOT NULL
                 AND OBJECT_ID(N'dbo.CK_InventoryItems_NonNegativeStock', N'C') IS NOT NULL
                THEN 1 ELSE 0 END;
            """;
        Assert(Convert.ToInt32(optCmd.ExecuteScalar()) == 1,
            $"{tenant.Code} has non-clustered performance indexes and CHECK constraints installed");
    }
    Assert(paths.MasterConnectionString.Contains("Encrypt=False", StringComparison.OrdinalIgnoreCase),
        "local SQL Express connection disables Shared Memory TLS to prevent post-login timeouts");
    Assert(cleanupNames.All(name => DatabaseExists(paths, name)), "one master and three isolated tenant databases created");

    var receptionist = RequireLogin(master, "receptionista", UserRole.Receptionist, "tenant-a");
    var manager = RequireLogin(master, "managera", UserRole.Manager, "tenant-a");
    var veterinarian = RequireLogin(master, "veterinariana", UserRole.Veterinarian, "tenant-a");
    var adminA = RequireLogin(master, "admina", UserRole.Admin, "tenant-a");
    var superAdmin = RequireLogin(master, "superadmin", UserRole.SuperAdmin, string.Empty);
    AssertThrows<UnauthorizedAccessException>(() => master.SaveBranch(superAdmin, null, "tenant-a", "NORTH", "North Branch", true),
        "Tenant A cannot branch on Main Transaction");
    AssertThrows<UnauthorizedAccessException>(() => master.SaveBranch(superAdmin, null, "tenant-b", "NORTH", "North Branch", true),
        "Tenant B cannot branch on Promotional");
    master.SaveBranch(superAdmin, null, "tenant-c", "NORTH", "North Branch", true);
    var tenantCNorth = master.GetBranches("tenant-c").Single(x => x.Code == "NORTH");
    cleanupNames.Add(tenantCNorth.DatabasePath);
    Assert(tenantCNorth.DatabasePath == $"{paths.TenantDatabaseName("tenant-c")}_NORTH",
        "Tenant C Full Clinic branch uses a readable isolated database name");
    var promoPlan = master.GetSubscriptionPlans().Single(x => x.Code == "PROMO");
    master.SaveSubscriptionPlan(superAdmin, promoPlan, promoPlan.Code, promoPlan.Name, promoPlan.Features & ~SubscriptionFeatures.Reports, 1, true);
    Assert(master.GetSubscriptionPlans().Single(x => x.Code == "PROMO").Features.HasFlag(SubscriptionFeatures.Reports), "Promotional keeps its required business intelligence module");
    Assert(!RoleAccessPolicy.CanViewBusinessIntelligence(UserRole.Receptionist) && RoleAccessPolicy.CanViewBusinessIntelligence(UserRole.Manager) &&
        RoleAccessPolicy.CanViewBusinessIntelligence(UserRole.Admin) && !RoleAccessPolicy.CanViewBusinessIntelligence(UserRole.Veterinarian) &&
        !RoleAccessPolicy.CanViewBusinessIntelligence(UserRole.SuperAdmin), "business intelligence role policy is manager and admin only");
    Assert(manager.TenantName == receptionist.TenantName && veterinarian.TenantName == receptionist.TenantName,
        "master login resolves organization without a tenant selector");
    Assert(master.Authenticate("receptionista", "wrong-password") is null, "invalid password rejected");

    var tenantADatabase = paths.TenantDatabaseName("tenant-a");
    var tenantBDatabase = paths.TenantDatabaseName("tenant-b");
    var storeA = new ClinicDataStore(tenantADatabase, "tenant-a", receptionist.UserId, "receptionista", paths);
    storeA.Load();
    Assert(storeA.Data.Clients.Count >= 5, "seeded client profiles");
    Assert(storeA.Data.Appointments.Count >= 5, "seeded appointments");
    Assert(storeA.Data.Inquiries.Count >= 4, "seeded inquiry collection");
    var mainCharts = BusinessIntelligenceService.Build(storeA.Data, false, DateTime.Today);
    var promotionalCharts = BusinessIntelligenceService.Build(storeA.Data, true, DateTime.Today);
    var operationalKpis = BusinessIntelligenceService.BuildKpis(storeA.Data, false, DateTime.Today);
    var promotionalKpis = BusinessIntelligenceService.BuildKpis(storeA.Data, true, DateTime.Today);
    Assert(mainCharts.Count == 7 && mainCharts.Select(x => x.Title).Distinct().Count() == 7 && mainCharts.Any(x => x.Title == "Client retention & repeat visits") && mainCharts.All(x => !string.IsNullOrWhiteSpace(x.Finding) && !string.IsNullOrWhiteSpace(x.RecommendedAction) && !string.IsNullOrWhiteSpace(x.DecisionRationale) && !string.IsNullOrWhiteSpace(x.DecisionThreshold) && !string.IsNullOrWhiteSpace(x.Formula)),
        "Main Transaction BI produces seven documented decision-ready graphs including Client retention");
    Assert(promotionalCharts.Count == 6 && promotionalCharts.Any(x => x.Title == "Campaign conversion") && promotionalCharts[^1].Title == "Client retention & repeat visits" && promotionalCharts.All(x => x.Title != "Campaign approval pipeline"),
        "Promotional BI produces six graphs including Campaign conversion and Client retention without approval pipeline");
    Assert(promotionalCharts.Any(x => x.Title == "Campaign reach and claims") && promotionalCharts.All(x => x.Title != "Appointment demand trend") &&
        promotionalCharts.All(x => !string.IsNullOrWhiteSpace(x.DecisionRationale) && !string.IsNullOrWhiteSpace(x.DecisionOwner) && !string.IsNullOrWhiteSpace(x.DecisionThreshold) && !string.IsNullOrWhiteSpace(x.Formula)),
        "Promotional BI uses six documented campaign and retention decision graphs");
    Assert(operationalKpis.Count == 6 && promotionalKpis.Count == 6 && promotionalKpis.Any(x => x.Name == "Campaign conversion") &&
        promotionalKpis.All(x => !string.IsNullOrWhiteSpace(x.TargetDisplay) && !string.IsNullOrWhiteSpace(x.Formula)),
        "BI KPI layer supplies six measured outcomes with targets and formulas");

    var syntheticRetentionData = new ClinicData();
    syntheticRetentionData.Clients.Add(new ClientRecord { Id = "CL-R1", ClientName = "Regular Owner", PetName = "Milo", Species = "Dog", LastVisit = DateTime.Today.AddDays(-20) });
    syntheticRetentionData.Clients.Add(new ClientRecord { Id = "CL-R2", ClientName = "First Visit Owner", PetName = "Luna", Species = "Cat", LastVisit = null });
    syntheticRetentionData.Clients.Add(new ClientRecord { Id = "CL-R3", ClientName = "Overdue Owner", PetName = "Biscuit", Species = "Dog", LastVisit = DateTime.Today.AddDays(-150) });
    syntheticRetentionData.Clients.Add(new ClientRecord { Id = "CL-R4", ClientName = "Brand New Owner", PetName = "Coco", Species = "Rabbit", LastVisit = null });
    syntheticRetentionData.Appointments.Add(new AppointmentRecord { Id = "AP-R1", ClientId = "CL-R1", ClientName = "Regular Owner", PetName = "Milo", Date = DateTime.Today, Status = "Confirmed" });
    syntheticRetentionData.Appointments.Add(new AppointmentRecord { Id = "AP-R2", ClientId = "CL-R2", ClientName = "First Visit Owner", PetName = "Luna", Date = DateTime.Today, Status = "Completed" });
    var retention = BusinessIntelligenceService.AnalyzeClientRetention(syntheticRetentionData, DateTime.Today);
    Assert(retention.TotalClients == 4 && retention.ReturningRegulars == 1 && retention.RecentSingleVisit == 1 && retention.DueForReturn == 1 && retention.NeverVisited == 1,
        "client retention analyzer classifies returning regulars, recent single visits, overdue clients, and never-visited clients");
    var retentionDrillDown = BusinessIntelligenceService.BuildDrillDown(syntheticRetentionData, "Client retention & repeat visits", "Due for return (90+d)", DateTime.Today);
    Assert(retentionDrillDown.Rows.Count == 1 && retentionDrillDown.Rows[0].Col1 == "Overdue Owner" && retentionDrillDown.TargetPage == "clients",
        "clicking retention graph slice resolves exact overdue client records");
    var pipelineDrillDown = BusinessIntelligenceService.BuildDrillDown(storeA.Data, "Appointment pipeline", "Confirmed", DateTime.Today);
    Assert(pipelineDrillDown.Rows.Count == storeA.Data.Appointments.Count(x => x.Status == "Confirmed") && pipelineDrillDown.TargetPage == "appointments",
        "clicking appointment pipeline bar resolves exact matching appointments");
    var promoDrillDown = BusinessIntelligenceService.BuildDrillDown(storeA.Data, "Campaign conversion", storeA.Data.Promotions.First().Name, DateTime.Today);
    Assert(promoDrillDown.Rows.Count >= 1 && promoDrillDown.TargetPage == "promotions",
        "clicking campaign conversion bar resolves exact promotional campaign record");

    var archivedAppointment = storeA.Data.Appointments
        .OrderByDescending(x => int.TryParse(x.Id.Split('-').LastOrDefault(), out var number) ? number : 0)
        .First();
    storeA.Data.Appointments.Remove(archivedAppointment);
    storeA.Save();
    Assert(storeA.GetArchivedAppointments().Any(x => x.Id == archivedAppointment.Id), "archived appointment remains recoverable");
    Assert(storeA.NextId("AP", 2093, storeA.Data.Appointments.Count) != archivedAppointment.Id, "new appointment IDs do not reuse archived IDs");
    storeA.Data.Appointments.Add(storeA.GetArchivedAppointments().Single(x => x.Id == archivedAppointment.Id));
    storeA.Save();
    Assert(storeA.GetArchivedAppointments().All(x => x.Id != archivedAppointment.Id) && storeA.Data.Appointments.Any(x => x.Id == archivedAppointment.Id),
        "archived appointment restores to the active schedule");
    Assert(storeA.GetAuditLogs().Any(x => x.Action == "Restore" && x.EntityId == archivedAppointment.Id), "appointment restore has a named audit event");

    const string isolatedSubject = "Tenant A SQL Server wellness inquiry";
    storeA.Data.Inquiries.Insert(0, NewInquiry(storeA, isolatedSubject));
    storeA.Data.Feedback.Insert(0, NewComplaint(storeA));
    storeA.Save();
    Assert(storeA.PendingSyncEvents() > 0, "local SQL transaction atomically queues outbox events");

    var storeB = new ClinicDataStore(tenantBDatabase, "tenant-b", "test", "Tenant B Tester", paths);
    storeB.Load();
    Assert(storeB.Data.Inquiries.All(x => x.Subject != isolatedSubject), "tenant data remains isolated by SQL Server database");
    Assert(storeB.Data.Appointments.Any(x => x.Veterinarian == "Dr. Noah Lim") && storeB.Data.Consultations.Any(x => x.Veterinarian == "Dr. Noah Lim"),
        "Tenant B seeds clinical visits and records assigned to Dr. Noah Lim");
    Assert(storeB.Data.Promotions.All(x => x.Channel == "Email") &&
        storeB.Data.Reminders.All(x => x.Channel == "Email") &&
        storeB.Data.Promotions.All(x => PromotionWorkflowService.ValidateForPersistence(x) is null),
        "Tenant B seeds valid Gmail/Email-only promotional campaigns and reminders");

    using (var connection = OpenDatabase(paths, tenantADatabase))
    {
        Assert(TableCount(connection, "Inquiries") > 0, "inquiries use a dedicated transaction table");
        Assert(TableCount(connection, "Complaints") > 0, "complaints use a dedicated transaction table");
        Assert(TableCount(connection, "Feedback") > 0, "feedback uses a dedicated transaction table");
    }

    var concurrentOne = new ClinicDataStore(tenantADatabase, "tenant-a", "writer-1", "Writer One", paths);
    var concurrentTwo = new ClinicDataStore(tenantADatabase, "tenant-a", "writer-2", "Writer Two", paths);
    concurrentOne.Load();
    concurrentTwo.Load();
    concurrentOne.Data.Inquiries.Insert(0, NewInquiry(concurrentOne, "Writer one SQL record"));
    concurrentOne.Save();
    concurrentTwo.Data.Inquiries.Insert(0, NewInquiry(concurrentTwo, "Stale writer SQL record"));
    AssertThrows<DataConcurrencyException>(() => concurrentTwo.Save(), "stale SQL writer rejected instead of overwriting newer data");
    concurrentTwo.Load();
    Assert(concurrentTwo.Data.Inquiries.Any(x => x.Subject == "Writer one SQL record"), "conflicted store reloads committed SQL data");

    var sync = new CloudSyncService(paths, concurrentTwo);
    var incremental = sync.SyncIncremental();
    Assert(File.Exists(incremental.Destination), "incremental cloud package created from SQL outbox");
    Assert(concurrentTwo.PendingSyncEvents() == 0, "outbox marked synced only after package commit");
    var backup = sync.CreateCloudBackup();
    Assert(File.Exists(backup.LocalDestination) && File.Exists(backup.CloudDestination) &&
        Path.GetExtension(backup.CloudDestination) == ".bak" && backup.LocalDestination != backup.CloudDestination,
        "cloud backup preserves a local SQL backup and an independent cloud mirror copy");

    var managerStore = new ClinicDataStore(tenantADatabase, "tenant-a", manager.UserId, manager.Name, paths);
    managerStore.Load(); managerStore.SetActor(manager);
    var managedInquiry = managerStore.Data.Inquiries.First();
    managedInquiry.Status = "Follow-up";
    managedInquiry.Owner = manager.Name;
    managedInquiry.FollowUpDate = DateTime.Today.AddDays(1);
    managedInquiry.LastContactChannel = "Phone";
    managedInquiry.LastContactOutcome = "Reached - follow-up scheduled";
    managedInquiry.LastContactUtc = DateTime.UtcNow;
    var managedAppointment = managerStore.Data.Appointments.First();
    managedAppointment.Status = "Confirmed";
    managerStore.Save();
    var managerReload = new ClinicDataStore(tenantADatabase, "tenant-a", manager.UserId, manager.Name, paths);
    managerReload.Load();
    Assert(managerReload.Data.Inquiries.Single(x => x.Id == managedInquiry.Id).LastContactChannel == "Phone",
        "manager can record inquiry follow-through on Main Transaction");
    Assert(managerReload.Data.Appointments.Single(x => x.Id == managedAppointment.Id).Status == "Confirmed",
        "manager can manage and update appointments");

    var veterinarianStore = new ClinicDataStore(tenantADatabase, "tenant-a", veterinarian.UserId, veterinarian.Name, paths);
    veterinarianStore.Load(); veterinarianStore.SetActor(veterinarian);
    var assignedVisit = veterinarianStore.Data.Appointments.First(x => x.Veterinarian == veterinarian.Name);
    var clinicalRecord = new ConsultationRecord
    {
        Id = veterinarianStore.NextId("CON", 100, veterinarianStore.Data.Consultations.Count),
        AppointmentId = assignedVisit.Id,
        Date = DateTime.Today,
        ClientName = assignedVisit.ClientName,
        PetName = assignedVisit.PetName,
        Veterinarian = veterinarian.Name,
        ChiefComplaint = "Regression test visit reason",
        Vitals = "Weight and temperature recorded",
        Assessment = "Stable for outpatient care",
        TreatmentPlan = "Supportive care and monitoring",
        Prescriptions = "Medication instructions recorded",
        FollowUpPlan = "Recheck in seven days",
        ClientInstructions = "Monitor appetite and contact PawCare if symptoms worsen.",
        Status = "In progress"
    };
    veterinarianStore.Data.Consultations.Add(clinicalRecord);
    veterinarianStore.Save();
    var veterinarianReload = new ClinicDataStore(tenantADatabase, "tenant-a", veterinarian.UserId, veterinarian.Name, paths);
    veterinarianReload.Load();
    Assert(veterinarianReload.Data.Consultations.Single(x => x.Id == clinicalRecord.Id).ClientInstructions.Contains("Monitor appetite"),
        "veterinarian clinical details persist on Main Transaction");

    var suffix = Guid.NewGuid().ToString("N")[..8];
    var vetUsername = $"branchvet{suffix}";
    master.SaveBranchStaff(adminA, null, vetUsername, "Dr. Branch Vet", UserRole.Veterinarian, "VetPass!42");
    RequireLogin(master, vetUsername, UserRole.Veterinarian, "tenant-a", "VetPass!42");
    var branchVet = master.GetStaff("tenant-a").Single(x => x.Username == vetUsername);
    master.SetAccountActive(adminA, branchVet, false);
    Assert(master.Authenticate(vetUsername, "VetPass!42") is null, "deactivated staff cannot sign in");
    master.SetAccountActive(adminA, master.GetStaff("tenant-a").Single(x => x.Username == vetUsername), true);
    RequireLogin(master, vetUsername, UserRole.Veterinarian, "tenant-a", "VetPass!42");
    AssertThrows<UnauthorizedAccessException>(
        () => master.SaveBranchStaff(adminA, null, $"forbidden{suffix}", "Forbidden Admin", UserRole.Admin, "Pass!123"),
        "branch admin cannot create another administrator");
    var branchAdminUsername = $"newadmin{suffix}";
    master.SaveBranchAdmin(superAdmin, null, "tenant-b", branchAdminUsername, "New Branch Admin", "AdminPass!42");
    var adminB = RequireLogin(master, branchAdminUsername, UserRole.Admin, "tenant-b", "AdminPass!42");
    var tenantBStaffUser = $"staffb{suffix}";
    master.SaveBranchStaff(adminB, null, tenantBStaffUser, "Tenant B Added Receptionist", UserRole.Receptionist, "StaffB!42");
    RequireLogin(master, tenantBStaffUser, UserRole.Receptionist, "tenant-b", "StaffB!42");
    var tenantBMgrUser = $"mgrb{suffix}";
    master.SaveBranchStaff(adminB, null, tenantBMgrUser, "Tenant B Added Manager", UserRole.Manager, "MgrB!42");
    RequireLogin(master, tenantBMgrUser, UserRole.Manager, "tenant-b", "MgrB!42");
    Assert(master.GetAuditLogs(limit: 100).Any(x => x.EntityType == "User"), "account changes recorded in master audit log");

    var secondMaster = new MasterDatabase(secondPaths);
    secondMaster.Initialize();
    alternateCleanupNames.UnionWith([secondPaths.MasterDatabaseName, secondPaths.TenantDatabaseName("tenant-a"), secondPaths.TenantDatabaseName("tenant-b"), secondPaths.TenantDatabaseName("tenant-c")]);
    Assert(DatabaseExists(secondPaths, secondPaths.MasterDatabaseName), "alternate database prefix has its own master database");
    Assert(paths.MasterDatabaseName != secondPaths.MasterDatabaseName, "test deployment database locations are distinct");
    Assert(secondMaster.GetStaff("tenant-a").All(x => x.Username != vetUsername), "users are isolated between independent database sets");
    var secondTenant = secondMaster.GetTenant("tenant-a");
    Assert(DatabaseExists(secondPaths, secondTenant.DatabasePath), "alternate database prefix has its own tenant database");

    var newCode = $"TEST-{suffix.ToUpperInvariant()}";
    master.SaveTenant(superAdmin, null, newCode, "Test Organization", true);
    var newTenant = master.GetTenants().Single(x => x.Code == newCode);
    cleanupNames.Add(newTenant.DatabasePath);
    Assert(DatabaseExists(paths, newTenant.DatabasePath), "new organization gets an isolated database");
    var newTenantStore = new ClinicDataStore(newTenant.DatabasePath, newTenant.Id, paths: paths);
    newTenantStore.Load();
    Assert(newTenantStore.Data.Clients.Count == 0, "new organization starts without another branch's demo clients");
    master.SaveTenant(superAdmin, newTenant, newCode, "Test Organization", false);
    Assert(!master.GetTenants().Single(x => x.Id == newTenant.Id).IsActive, "organization deactivation persists");

    var promotionStore = new ClinicDataStore(tenantADatabase, "tenant-a", receptionist.UserId, receptionist.Name, paths);
    promotionStore.Load(); promotionStore.SetActor(receptionist);
    var promotion = new PromotionRecord { Id = promotionStore.NextId("PRO", 900, promotionStore.Data.Promotions.Count), Name = "Test approval", Code = "TEST", OfferValue = "10%", Audience = "All consented clients", Channel = "Email", StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(1) };
    promotionStore.Data.Promotions.Add(promotion);
    AssertThrows<UnauthorizedAccessException>(() => promotionStore.Save(), "Main Transaction subscription blocks promotions");
    promotionStore.Reload();

    var mainFeatures = master.GetTenant("tenant-a").SubscriptionFeatures;
    var navCheck = new NavigationController();
    Assert(navCheck.GetNavigationEntries(UserRole.Receptionist, mainFeatures).Any(x => x.Page == "billing") &&
        navCheck.GetNavigationEntries(UserRole.Receptionist, mainFeatures).All(x => x.Page != "promotions") &&
        navCheck.GetNavigationEntries(UserRole.Manager, mainFeatures).Any(x => x.Page == "billing") &&
        navCheck.GetNavigationEntries(UserRole.Admin, mainFeatures).Any(x => x.Page == "billing"),
        "Main Transaction (Tenant A) includes Billing without Promotions across Receptionist, Manager, and Admin");
    var mainBillClient = promotionStore.Data.Clients.First();
    var mainBill = new BillingRecord
    {
        Id = promotionStore.NextId("BIL", 1001, promotionStore.Data.Billing.Count),
        Date = DateTime.Today,
        ClientId = mainBillClient.Id,
        ClientName = mainBillClient.ClientName,
        PetName = mainBillClient.PetName,
        Service = "Annual wellness exam",
        Description = "Main Transaction wellness visit",
        SubtotalAmount = 1200m,
        DiscountAmount = 0m,
        PaymentMethod = "Cash",
        PaymentStatus = "Paid",
        HandledBy = receptionist.Name
    };
    BillingWorkflowService.ApplyBillingTransaction(promotionStore.Data, mainBill, null);
    promotionStore.Data.Billing.Insert(0, mainBill);
    promotionStore.Save();
    Assert(promotionStore.Data.Billing.Any(x => x.Id == mainBill.Id && x.FinalAmount == 1200m && string.IsNullOrEmpty(x.PromotionCode)),
        "Tenant A records Main Transaction billing without promotions");
    var promoBillOnMain = new BillingRecord
    {
        Id = promotionStore.NextId("BIL", 1001, promotionStore.Data.Billing.Count),
        Date = DateTime.Today,
        ClientId = mainBillClient.Id,
        ClientName = mainBillClient.ClientName,
        PetName = mainBillClient.PetName,
        Service = "Annual wellness exam",
        SubtotalAmount = 1200m,
        PromotionCode = "SENIOR20",
        DiscountAmount = 240m,
        FinalAmount = 960m,
        PaymentMethod = "Cash",
        PaymentStatus = "Paid",
        HandledBy = receptionist.Name
    };
    promotionStore.Data.Billing.Insert(0, promoBillOnMain);
    AssertThrows<UnauthorizedAccessException>(() => promotionStore.Save(),
        "Main Transaction (Tenant A) blocks attaching promotions to billing transactions");
    promotionStore.Reload();

    var tenantA = master.GetTenant("tenant-a");
    master.SaveTenant(superAdmin, tenantA, tenantA.Code, tenantA.Name, true, "FULL");
    Assert(master.GetTenant("tenant-a").SubscriptionFeatures.HasFlag(SubscriptionFeatures.Promotions), "Super Admin can upgrade a company subscription");
    promotionStore.Data.Promotions.Add(promotion);
    promotionStore.Save();
    promotion.Approval = "Approved";
    AssertThrows<UnauthorizedAccessException>(() => promotionStore.Save(), "receptionist cannot approve a promotion");
    promotionStore.Reload();
    var adminStore = new ClinicDataStore(tenantADatabase, "tenant-a", adminA.UserId, adminA.Name, paths);
    adminStore.Load(); adminStore.SetActor(adminA);
    var adminPromotion = adminStore.Data.Promotions.Single(x => x.Id == promotion.Id);
    adminPromotion.Status = "Active";
    AssertThrows<InvalidOperationException>(() => adminStore.Save(), "unapproved campaign cannot activate");
    adminPromotion.Approval = "Approved"; adminPromotion.ApprovedBy = adminA.Name; adminPromotion.ApprovedUtc = DateTime.UtcNow;
    adminStore.Save();
    Assert(adminStore.GetAuditLogs().Any(x => x.Action == "Approve promotion" && x.EntityId == promotion.Id), "promotion approval has a named audit event");
    Assert(adminStore.Data.Promotions.All(x => PromotionWorkflowService.ValidateForPersistence(x) is null), "all seeded and saved promotions satisfy persistence validation");

    adminStore.Data.Promotions.Remove(adminPromotion);
    AssertThrows<InvalidOperationException>(() => adminStore.Save(), "active campaign cannot be archived before completion");
    adminStore.Reload();
    adminPromotion = adminStore.Data.Promotions.Single(x => x.Id == promotion.Id);
    PromotionWorkflowService.Complete(adminPromotion, DateTime.Now);
    adminStore.Save();
    Assert(adminStore.GetAuditLogs().Any(x => x.Action == "Complete promotion" && x.EntityId == promotion.Id), "promotion completion has a named audit event");

    promotionStore.Reload();
    var receptionistCompleted = promotionStore.Data.Promotions.Single(x => x.Id == promotion.Id);
    promotionStore.Data.Promotions.Remove(receptionistCompleted);
    AssertThrows<UnauthorizedAccessException>(() => promotionStore.Save(), "receptionist cannot archive an approved or completed campaign");
    promotionStore.Reload();

    adminStore.Reload();
    adminPromotion = adminStore.Data.Promotions.Single(x => x.Id == promotion.Id);
    adminStore.Data.Promotions.Remove(adminPromotion);
    adminStore.Save();
    Assert(adminStore.GetArchivedPromotions().Any(x => x.Id == promotion.Id), "archived promotion remains recoverable");
    adminStore.Data.Promotions.Add(adminStore.GetArchivedPromotions().Single(x => x.Id == promotion.Id));
    adminStore.Save();
    Assert(adminStore.Data.Promotions.Any(x => x.Id == promotion.Id), "archived promotion restores cleanly");

    promotionStore.Reload();
    var testReminder = new ReminderRecord
    {
        Id = promotionStore.NextId("REM", 900, promotionStore.Data.Reminders.Count),
        ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo",
        Type = "Wellness recall", Channel = "Email", DueDate = DateTime.Today.AddDays(-1),
        Status = "Pending", Message = "Overdue check-in test."
    };
    Assert(testReminder.ScheduleState == "Overdue", "past-due unsent reminder reports Overdue");
    promotionStore.Data.Reminders.Insert(0, testReminder);
    promotionStore.Save();
    promotionStore.Data.Reminders.Remove(testReminder);
    promotionStore.Save();
    Assert(promotionStore.GetArchivedReminders().Any(x => x.Id == testReminder.Id), "archived reminder remains recoverable");
    var restoredReminder = promotionStore.GetArchivedReminders().Single(x => x.Id == testReminder.Id);
    restoredReminder.Status = "Sent";
    restoredReminder.SentUtc = DateTime.UtcNow;
    Assert(restoredReminder.ScheduleState == "Sent", "sent reminder reports Sent state");
    promotionStore.Data.Reminders.Add(restoredReminder);
    promotionStore.Save();
    Assert(promotionStore.Data.Reminders.Any(x => x.Id == testReminder.Id && x.Status == "Sent"), "archived reminder restores cleanly");

    master.SaveBranch(adminA, null, "tenant-a", "SOUTH", "South Branch", true);
    var south = master.GetBranches("tenant-a").Single(x => x.Code == "SOUTH");
    cleanupNames.Add(south.DatabasePath);
    var southStore = new ClinicDataStore(south.DatabasePath, "tenant-a", paths: paths, branchId: south.Id);
    southStore.Load();
    Assert(southStore.Data.Clients.Count == 0, "new branch has its own empty operational database");
    Assert(southStore.BranchId != adminStore.BranchId, "branch identifiers separate sync and outbox scope");

    VerifyPromotionWorkflow();
    VerifyClientEmailFlows();
    VerifyInventoryExpiryAndDeduction(paths, master);
    VerifyBillingPromotionsAndNormalizedSchema(paths, master);
    VerifyClinicPolicies(paths, master);
    VerifyUseCaseLoopholeFixes(paths, master);
    VerifyCloudSqlSyncAndBackup(paths, databasePrefix, storeB, cleanupNames);
    VerifyMvcControllers(storeB, master, receptionist, manager, veterinarian, adminA);

    Console.WriteLine("PASS  PawCare SQL Server multi-tenant architecture tests");
    Console.WriteLine($"PASS  1 master + {tenants.Count} tenant databases; {incremental.EventCount} incremental events synced");
    return 0;
}
finally
{
    SqlConnection.ClearAllPools();
    DropTestDatabases(secondPaths, alternateCleanupNames);
    DropTestDatabases(paths, cleanupNames);
    if (Directory.Exists(testRoot)) Directory.Delete(testRoot, true);
}

static bool DatabaseExists(DatabasePaths paths, string databaseName)
{
    using var connection = new SqlConnection(paths.DatabaseConnectionString(databaseName));
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT DB_NAME();";
    return string.Equals(Convert.ToString(command.ExecuteScalar()), databaseName, StringComparison.OrdinalIgnoreCase);
}

static void DropTestDatabases(DatabasePaths paths, IEnumerable<string> databaseNames)
{
    var names = databaseNames.Where(x => x != paths.MasterDatabaseName).Append(paths.MasterDatabaseName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    using var connection = new SqlConnection(paths.ServerConnectionString);
    connection.Open();
    foreach (var name in names)
    {
        if (!name.StartsWith("PawCareTest", StringComparison.Ordinal) || !name.All(x => char.IsLetterOrDigit(x) || x == '_'))
            throw new InvalidOperationException("Refusing to remove a database outside the test prefix.");
        using var command = connection.CreateCommand();
        command.CommandTimeout = 120;
        command.CommandText = $"IF DB_ID(@name) IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END;";
        command.Parameters.AddWithValue("@name", name);
        command.ExecuteNonQuery();
    }
}

static UserSession RequireLogin(MasterDatabase master, string username, UserRole role, string tenantId, string password = "pawcare123")
{
    var session = master.Authenticate(username, password);
    Assert(session is not null, $"{username} authenticates");
    Assert(session!.Role == role && session.TenantId == tenantId, $"{username} resolves {role} and tenant");
    return session;
}

static InquiryRecord NewInquiry(ClinicDataStore store, string subject) => new()
{
    Id = store.NextId("INQ", 4000, store.Data.Inquiries.Count), ClientName = "Architecture Test Client",
    Contact = "architecture@example.test", PetName = "Pixel", Channel = "Email", Category = "New client",
    Subject = subject, Details = "SQL Server persistence and tenant-isolation verification record.", Priority = "Low",
    Status = "New", PreferredChannel = "Email", CommunicationConsent = true, Owner = "Alex Morgan",
    FollowUpDate = DateTime.Today.AddDays(1)
};

static FeedbackRecord NewComplaint(ClinicDataStore store) => new()
{
    Id = store.NextId("FB", 700, store.Data.Feedback.Count), Date = DateTime.Today,
    ClientName = "Architecture Test Client", Contact = "0917 000 0000", PetName = "Pixel", CaseType = "Complaint",
    Channel = "Phone", Rating = 2, Category = "Wait time", Priority = "High",
    Comment = "The appointment started later than expected.", Status = "Open", Escalation = "Manager review",
    ConsentToFollowUp = true, Owner = "Alex Morgan", FollowUpDate = DateTime.Today.AddDays(1),
    ResolutionNotes = "Manager callback requested."
};

static SqlConnection OpenDatabase(DatabasePaths paths, string databaseName)
{
    var connection = new SqlConnection(paths.DatabaseConnectionString(databaseName));
    connection.Open();
    return connection;
}

static long TableCount(SqlConnection connection, string table)
{
    if (!new[] { "Inquiries", "Complaints", "Feedback", "AppointmentTransactions", "BillingTransactions", "PromotionRedemptions" }.Contains(table))
        throw new ArgumentOutOfRangeException(nameof(table));
    using var command = connection.CreateCommand();
    command.CommandText = $"SELECT COUNT(*) FROM dbo.[{table}];";
    return Convert.ToInt64(command.ExecuteScalar());
}

static void VerifyPromotionWorkflow()
{
    var now = DateTime.Now;
    var campaign = new PromotionRecord
    {
        Id = "PRO-WORKFLOW", Name = "Wellness Week", Code = "WELL20", OfferValue = "20% off",
        Audience = "All consented clients", Channel = "Email", StartDate = now.Date,
        EndDate = now.Date.AddDays(14), Goal = "Increase preventive wellness bookings.", Approval = "Draft", Status = "Draft"
    };
    PromotionWorkflowService.Submit(campaign, [campaign], "Reception Test", now);
    Assert(campaign.Approval == "Needs review" && campaign.SubmittedBy == "Reception Test", "campaign draft submits for named review");
    PromotionWorkflowService.Approve(campaign, [campaign], "Admin Test", now);
    Assert(campaign.Approval == "Approved" && campaign.Status == "Active" && campaign.LaunchedUtc is not null, "approved current campaign becomes active");

    var data = new ClinicData();
    data.Clients.Add(new ClientRecord { Id = "CL-PROMO-1", ClientName = "Consented Client", PetName = "Mochi", MarketingConsent = true, Email = "consented@example.com", Phone = "0917 000 0001" });
    data.Clients.Add(new ClientRecord { Id = "CL-PROMO-2", ClientName = "Private Client", PetName = "Milo", MarketingConsent = false, Email = "private@example.com", Phone = "0917 000 0002" });
    Assert(PromotionWorkflowService.MatchingAudience(data, campaign).Count == 1, "campaign audience excludes clients without marketing consent");
    Assert(PromotionWorkflowService.RecordContactedClients(campaign, ["CL-PROMO-1"]) == 1, "first campaign delivery records reach");
    Assert(PromotionWorkflowService.RecordContactedClients(campaign, ["CL-PROMO-1"]) == 0 && campaign.Reach == 1, "repeat delivery does not double-count reach");
    PromotionWorkflowService.RecordClaims(campaign, 1);
    Assert(campaign.Claims == 1 && campaign.Conversion == 100, "verified claim updates campaign conversion");
    PromotionWorkflowService.Complete(campaign, now.AddDays(1));
    Assert(campaign.Status == "Completed" && campaign.CompletedUtc is not null, "active campaign completes with timestamp");

    var duplicate = new PromotionRecord
    {
        Id = "PRO-DUPLICATE", Name = "Duplicate", Code = "WELL20", OfferValue = "10% off", Audience = "All consented clients",
        Channel = "Email", StartDate = now.Date, EndDate = now.Date.AddDays(5), Goal = "Validate unique campaign codes.", Approval = "Draft"
    };
    Assert(PromotionWorkflowService.ValidateForSubmission(duplicate, [campaign, duplicate], now.Date)?.Contains("already used") == true,
        "duplicate offer codes are rejected");
    Assert(PromotionWorkflowService.SupportedChannels.SequenceEqual(["Email"]), "promotional outreach channel is Email (Gmail) only");

    // Verify rejection -> material revision -> resubmit -> expired scheduled completion -> audience deduplication
    var revisable = new PromotionRecord
    {
        Id = "PRO-REVISE", Name = "Autumn Dental", Code = "DENT10", OfferValue = "10% off",
        Audience = "All consented clients", Channel = "Email", StartDate = now.Date.AddDays(1),
        EndDate = now.Date.AddDays(5), Goal = "Promote dental exams.", Approval = "Draft", Status = "Draft"
    };
    PromotionWorkflowService.Submit(revisable, [revisable], "Reception Test", now);
    PromotionWorkflowService.Reject(revisable, "Admin Test", "Increase offer to 15% off.", now);
    Assert(revisable.Approval == "Rejected" && PromotionWorkflowService.CanSubmit(revisable, UserRole.Receptionist), "rejected campaign can be revised and resubmitted");
    revisable.OfferValue = "15% off";
    PromotionWorkflowService.ResetAfterMaterialEdit(revisable);
    PromotionWorkflowService.Submit(revisable, [revisable], "Reception Test", now);
    PromotionWorkflowService.Approve(revisable, [revisable], "Admin Test", now);
    Assert(revisable.Status == "Scheduled" && !PromotionWorkflowService.CanDeliver(revisable, now.Date), "future approved campaign stays scheduled until start date");
    PromotionWorkflowService.Complete(revisable, now.AddDays(10));
    Assert(revisable.Status == "Completed", "expired scheduled campaign can be completed");

    var dedupCampaign = new PromotionRecord
    {
        Id = "PRO-DEDUP", Name = "Multi-pet household", Code = "HOUSE10", OfferValue = "10% off",
        Audience = "All consented clients", Channel = "Email", StartDate = now.Date,
        EndDate = now.Date.AddDays(7), Goal = "Avoid duplicate household outreach.", Approval = "Approved",
        Status = "Active", ApprovedBy = "Admin Test", ApprovedUtc = now.ToUniversalTime(), LaunchedUtc = now.ToUniversalTime()
    };
    data.Clients.Add(new ClientRecord { Id = "CL-PROMO-3", ClientName = "Consented Client", PetName = "Biscuit", MarketingConsent = true, Email = "consented@example.com", Phone = "0917-000-0001" });
    Assert(PromotionWorkflowService.RemainingEmailRecipients(data, dedupCampaign, now.Date).Count == 1, "remaining email recipients deduplicate shared email addresses");
    PromotionWorkflowService.RecordContactedClients(dedupCampaign, ["CL-PROMO-1"]);
    Assert(PromotionWorkflowService.RemainingEmailRecipients(data, dedupCampaign, now.Date).Count == 0,
        "contacting one pet record suppresses duplicate email outreach to the same household");
}

static void VerifyClientEmailFlows()
{
    var client = new ClientRecord { ClientName = "Email Test Client", PetName = "Pixel", Email = "client@example.com", MarketingConsent = true };
    var appointment = ClientEmailService.AppointmentReminder(client, new AppointmentRecord
    {
        ClientName = client.ClientName, PetName = client.PetName, Date = DateTime.Today.AddDays(2), Time = "13:30",
        Service = "Annual wellness exam", Veterinarian = "Dr. Mia Garcia"
    });
    Assert(appointment.To == client.Email && appointment.Body.Contains("Pixel") && appointment.Body.Contains("Annual wellness exam"), "appointment email draft content");

    var offer = ClientEmailService.PromotionOffer(client, new PromotionRecord
    {
        Name = "Healthy Pets Week", Code = "CARE20", OfferValue = "20% off", StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(7)
    });
    Assert(offer.Body.Contains("CARE20") && offer.Subject.Contains("20% off"), "consented promotional email draft");
    client.MarketingConsent = false;
    AssertThrows<InvalidOperationException>(() => ClientEmailService.PromotionOffer(client, new PromotionRecord()), "promotion email consent enforcement");
    client.MarketingConsent = true;

    var feedback = ClientEmailService.FeedbackFollowUp(client, new FeedbackRecord
    {
        ClientName = client.ClientName, PetName = client.PetName, CaseType = "Complaint", Category = "Wait time",
        Status = "Escalated", ConsentToFollowUp = true, ResolutionNotes = "A manager will call tomorrow."
    });
    Assert(feedback.Body.Contains("manager review") && feedback.Body.Contains("A manager will call tomorrow."), "manager escalation email draft");
    Assert(ClientEmailService.CreateMailToUri(feedback).AbsoluteUri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase), "default email application link");

    var ack = ClientEmailService.FeedbackAcknowledgement(client, new FeedbackRecord
    {
        Id = "FB-900", ClientName = client.ClientName, PetName = client.PetName, CaseType = "Complaint",
        Category = "Service", Status = "Open", ConsentToFollowUp = true, FollowUpDate = DateTime.Today.AddDays(1)
    });
    Assert(ack.Subject.Contains("FB-900") && ack.Body.Contains("Pixel"), "feedback acknowledgement email template");

    var tempSettingsPath = Path.Combine(Path.GetTempPath(), $"pawcare-email-test-{Guid.NewGuid():N}.json");
    try
    {
        var settings = new EmailSettings { Enabled = true, SenderName = "PawCare Test", SenderEmail = "clinic@example.com", SmtpHost = "smtp.gmail.com", SmtpPort = 587 };
        EmailSettingsStore.Save(settings, "abcd efgh ijkl mnop", tempSettingsPath);
        var loaded = EmailSettingsStore.Load(tempSettingsPath);
        Assert(loaded.IsConfigured && !File.ReadAllText(tempSettingsPath).Contains("abcdefghijklmnop", StringComparison.Ordinal),
            "SMTP app password is stored encrypted with DPAPI");
        Assert(EmailSettingsStore.GetDecryptedPassword(loaded) == "abcdefghijklmnop",
            "SMTP app password normalizes spaces and decrypts cleanly");
    }
    finally
    {
        if (File.Exists(tempSettingsPath)) File.Delete(tempSettingsPath);
    }
}

static void VerifyInventoryExpiryAndDeduction(DatabasePaths paths, MasterDatabase master)
{
    var expiredSample = new InventoryRecord { Id = "INV-T1", ItemName = "Expired Drops", Quantity = 10, ReorderLevel = 5, Unit = "bottles", ExpiryDate = DateTime.Today.AddDays(-2) };
    var expiringSample = new InventoryRecord { Id = "INV-T2", ItemName = "Soon Vaccine", Quantity = 10, ReorderLevel = 5, Unit = "doses", ExpiryDate = DateTime.Today.AddDays(15) };
    var outOfStockSample = new InventoryRecord { Id = "INV-T3", ItemName = "Empty Bandages", Quantity = 0, ReorderLevel = 5, Unit = "packs", ExpiryDate = DateTime.Today.AddDays(90) };
    var reorderSample = new InventoryRecord { Id = "INV-T4", ItemName = "Low Syringes", Quantity = 3, ReorderLevel = 5, Unit = "boxes", ExpiryDate = DateTime.Today.AddDays(90) };
    var healthySample = new InventoryRecord { Id = "INV-T5", ItemName = "Fresh Rabies", Quantity = 12, ReorderLevel = 5, Unit = "doses", ExpiryDate = DateTime.Today.AddDays(90) };

    Assert(expiredSample.IsExpired && expiredSample.StockStatus == "Expired", "expired inventory item reports Expired status");
    Assert(expiringSample.IsExpiringSoon && expiringSample.StockStatus == "Expiring soon", "item expiring within 30 days reports Expiring soon");
    Assert(outOfStockSample.StockStatus == "Out of stock", "zero-quantity item reports Out of stock");
    Assert(reorderSample.StockStatus == "Reorder", "low-stock non-expired item reports Reorder");
    Assert(healthySample.StockStatus == "In stock", "stocked fresh item reports In stock");

    Assert(InventoryStockService.ValidateConsultationStockUsage(expiredSample, 1)?.Contains("expired", StringComparison.OrdinalIgnoreCase) == true,
        "expired inventory item is blocked from consultation deduction");
    Assert(InventoryStockService.ValidateConsultationStockUsage(healthySample, 13)?.Contains("available", StringComparison.OrdinalIgnoreCase) == true,
        "over-deduction beyond available stock is blocked");
    Assert(InventoryStockService.ValidateConsultationStockUsage(healthySample, -1) is not null,
        "negative stock deduction quantity is blocked");
    Assert(InventoryStockService.ValidateConsultationStockUsage(null, 1) is not null,
        "positive quantity without a selected inventory item is blocked");

    var vetC = RequireLogin(master, "veterinarianc", UserRole.Veterinarian, "tenant-c");
    var tenantCDb = paths.TenantDatabaseName("tenant-c");
    var vetCStore = new ClinicDataStore(tenantCDb, "tenant-c", vetC.UserId, vetC.Name, paths);
    vetCStore.Load();
    vetCStore.SetActor(vetC);
    Assert(vetCStore.Data.Inventory.Any(x => x.IsExpired) && vetCStore.Data.Inventory.Any(x => x.IsExpiringSoon),
        "Tenant C seeds both expired and expiring-soon inventory alerts");

    var rabies = vetCStore.Data.Inventory.Single(x => x.Id == "INV-100");
    var initialQty = rabies.Quantity;
    var visit = vetCStore.Data.Appointments.First();
    var consult = new ConsultationRecord
    {
        Id = vetCStore.NextId("CON", 900, vetCStore.Data.Consultations.Count),
        AppointmentId = visit.Id,
        Date = DateTime.Today,
        ClientName = visit.ClientName,
        PetName = visit.PetName,
        Veterinarian = vetC.Name,
        Assessment = "Routine annual vaccination",
        TreatmentPlan = "Administered rabies vaccine",
        Status = "In progress"
    };
    InventoryStockService.ApplyConsultationStockUsage(vetCStore.Data.Inventory, consult, rabies, 2);
    vetCStore.Data.Consultations.Insert(0, consult);
    vetCStore.Save();

    var reload1 = new ClinicDataStore(tenantCDb, "tenant-c", vetC.UserId, vetC.Name, paths);
    reload1.Load();
    var savedConsult = reload1.Data.Consultations.Single(x => x.Id == consult.Id);
    var savedRabies = reload1.Data.Inventory.Single(x => x.Id == "INV-100");
    Assert(savedRabies.Quantity == initialQty - 2 && savedConsult.UsedInventoryQuantity == 2 && savedConsult.StockUsageSummary.Contains("× 2"),
        "consultation deducts inventory quantity and persists atomically on Full Clinic");

    reload1.SetActor(vetC);
    InventoryStockService.ApplyConsultationStockUsage(reload1.Data.Inventory, savedConsult, savedRabies, 1);
    reload1.Save();

    var reload2 = new ClinicDataStore(tenantCDb, "tenant-c", vetC.UserId, vetC.Name, paths);
    reload2.Load();
    Assert(reload2.Data.Inventory.Single(x => x.Id == "INV-100").Quantity == initialQty - 1 &&
        reload2.Data.Consultations.Single(x => x.Id == consult.Id).UsedInventoryQuantity == 1,
        "editing consultation stock usage reconciles inventory cleanly without double-deduction");
}

static void VerifyBillingPromotionsAndNormalizedSchema(DatabasePaths paths, MasterDatabase master)
{
    Assert(BillingWorkflowService.CalculateDiscount(2000m, "20% off") == 400m, "billing calculates percentage promo discount");
    Assert(BillingWorkflowService.CalculateDiscount(1200m, "₱500 off") == 500m, "billing calculates fixed peso promo discount");
    Assert(BillingWorkflowService.CalculateDiscount(300m, "₱500 off") == 300m, "billing caps fixed discount at subtotal");

    // Verify Tenant B Veterinarian now has Inventory & consultation stock deduction enabled
    var vetB = RequireLogin(master, "veterinarianb", UserRole.Veterinarian, "tenant-b");
    var tenantBDb = paths.TenantDatabaseName("tenant-b");
    var vetBStore = new ClinicDataStore(tenantBDb, "tenant-b", vetB.UserId, vetB.Name, paths);
    vetBStore.Load();
    vetBStore.SetActor(vetB);
    var rabiesB = vetBStore.Data.Inventory.Single(x => x.Id == "INV-100");
    var beforeQtyB = rabiesB.Quantity;
    var visitB = vetBStore.Data.Appointments.First();
    var consultB = new ConsultationRecord
    {
        Id = vetBStore.NextId("CON", 900, vetBStore.Data.Consultations.Count),
        AppointmentId = visitB.Id,
        Date = DateTime.Today,
        ClientName = visitB.ClientName,
        PetName = visitB.PetName,
        Veterinarian = vetB.Name,
        Assessment = "Tenant B veterinary stock deduction check",
        TreatmentPlan = "Administered vaccine dose",
        Status = "In progress"
    };
    InventoryStockService.ApplyConsultationStockUsage(vetBStore.Data.Inventory, consultB, rabiesB, 1);
    vetBStore.Data.Consultations.Insert(0, consultB);
    vetBStore.Save();
    var vetBReload = new ClinicDataStore(tenantBDb, "tenant-b", vetB.UserId, vetB.Name, paths);
    vetBReload.Load();
    Assert(vetBReload.Data.Inventory.Single(x => x.Id == "INV-100").Quantity == beforeQtyB - 1,
        "Tenant B veterinarian can manage inventory and deduct stock during consultations");

    // Verify Billing transaction + Promo redemption + Retention update on Tenant B
    var recB = RequireLogin(master, "receptionistb", UserRole.Receptionist, "tenant-b");
    var billStore = new ClinicDataStore(tenantBDb, "tenant-b", recB.UserId, recB.Name, paths);
    billStore.Load();
    billStore.SetActor(recB);
    var activePromo = billStore.Data.Promotions.Single(x => x.Id == "PRO-110");
    var initialClaims = activePromo.Claims;
    var lapsedClient = billStore.Data.Clients.Single(x => x.Id == "CL-1043");
    var newBill = new BillingRecord
    {
        Id = billStore.NextId("BIL", 1001, billStore.Data.Billing.Count),
        Date = DateTime.Today,
        ClientId = lapsedClient.Id,
        ClientName = lapsedClient.ClientName,
        PetName = lapsedClient.PetName,
        Service = "Senior care assessment",
        Description = "Senior wellness checkup with promo",
        SubtotalAmount = 2000m,
        DiscountAmount = BillingWorkflowService.CalculateDiscount(2000m, activePromo.OfferValue),
        PaymentMethod = "GCash",
        PaymentStatus = "Paid",
        HandledBy = recB.Name
    };
    BillingWorkflowService.ApplyBillingTransaction(billStore.Data, newBill, activePromo);
    billStore.Data.Billing.Insert(0, newBill);
    billStore.Save();

    var billReload = new ClinicDataStore(tenantBDb, "tenant-b", recB.UserId, recB.Name, paths);
    billReload.Load();
    var savedBill = billReload.Data.Billing.Single(x => x.Id == newBill.Id);
    var savedPromo = billReload.Data.Promotions.Single(x => x.Id == "PRO-110");
    var savedClient = billReload.Data.Clients.Single(x => x.Id == "CL-1043");
    Assert(savedBill.FinalAmount == 1600m && savedBill.PromotionCode == "SENIOR20" && savedBill.PromotionClaimRecorded,
        "billing transaction applies active promo discount and persists to SQL Server");
    Assert(savedPromo.Claims == initialClaims + 1,
        "paid promo billing transaction automatically increments verified promotion claims");
    Assert(savedClient.LastVisit?.Date == DateTime.Today,
        "paid billing transaction refreshes client LastVisit for retention tracking");

    var retentionAfterBilling = BusinessIntelligenceService.AnalyzeClientRetention(billReload.Data, DateTime.Today);
    var marcoRow = retentionAfterBilling.Rows.Single(x => x.ClientId == "CL-1043");
    var isabellaRow = retentionAfterBilling.Rows.Single(x => x.ClientId == "CL-1044");
    Assert(marcoRow.TotalSpent == 1600m && marcoRow.PromoRedemptions == 1 && marcoRow.Status != "Due for return (90+d)" &&
        isabellaRow.Status == "Returning regular" && isabellaRow.TotalSpent == 1600m && isabellaRow.PromoRedemptions == 1,
        "paid promo bills feed client lifetime spend, promo count, and reactivate lapsed clients in retention");

    // Verify 3NF Normalized SQL Server Relational Tables & Foreign Key Joins
    using (var connection = OpenDatabase(paths, tenantBDb))
    {
        using var joinCmd = connection.CreateCommand();
        joinCmd.CommandText = """
            SELECT COUNT(*)
            FROM dbo.BillingTransactions b
            JOIN dbo.ClientProfiles c ON c.ClientId = b.ClientId
            JOIN dbo.Patients p ON p.PatientId = b.PatientId
            JOIN dbo.Services s ON s.ServiceId = b.ServiceId
            JOIN dbo.PromotionCampaigns pr ON pr.PromotionId = b.PromotionId
            JOIN dbo.PromotionRedemptions r ON r.BillingId = b.BillingId AND r.PromotionId = pr.PromotionId
            WHERE b.BillingId = @bid AND b.FinalAmount = 1600.00 AND r.DiscountApplied = 400.00;
            """;
        joinCmd.Parameters.AddWithValue("@bid", newBill.Id);
        Assert(Convert.ToInt32(joinCmd.ExecuteScalar()) == 1,
            "3NF normalized SQL Server tables (ClientProfiles, Patients, Services, PromotionCampaigns, BillingTransactions, PromotionRedemptions) join cleanly via FKs");

        using var invCmd = connection.CreateCommand();
        invCmd.CommandText = "SELECT COUNT(*) FROM dbo.ConsultationRecords cr JOIN dbo.InventoryItems i ON i.ItemId = cr.UsedInventoryItemId WHERE cr.ConsultationId = @cid;";
        invCmd.Parameters.AddWithValue("@cid", consultB.Id);
        Assert(Convert.ToInt32(invCmd.ExecuteScalar()) == 1,
            "3NF ConsultationRecords links to normalized InventoryItems via FK");
    }

    // Verify Receptionist is blocked from voiding/refunding a Paid bill under Clinic Refund Policy,
    // while Manager can refund it within 7 days and reconcile promotion claims back down idempotently
    billReload.SetActor(recB);
    savedBill.PaymentStatus = "Voided";
    AssertThrows<UnauthorizedAccessException>(() => billReload.Save(),
        "Clinic Refund Policy blocks Receptionist from voiding or refunding a paid invoice");
    billReload.Reload();

    var managerB = RequireLogin(master, "managerb", UserRole.Manager, "tenant-b");
    billReload.SetActor(managerB);
    var paidBillToRefund = billReload.Data.Billing.Single(x => x.Id == newBill.Id);
    BillingWorkflowService.ApplyRefundOrVoid(billReload.Data, paidBillToRefund, "Refunded", paidBillToRefund.FinalAmount, "Client requested duplicate charge refund", UserRole.Manager, managerB.Name, DateTime.Now);
    billReload.Save();
    var billReload2 = new ClinicDataStore(tenantBDb, "tenant-b", managerB.UserId, managerB.Name, paths);
    billReload2.Load();
    var refundedBill = billReload2.Data.Billing.Single(x => x.Id == newBill.Id);
    Assert(refundedBill.PaymentStatus == "Refunded" && refundedBill.RefundedAmount == 1600m && refundedBill.NetCollectedAmount == 0m &&
        billReload2.Data.Promotions.Single(x => x.Id == "PRO-110").Claims == initialClaims,
        "Manager refund within 7-day window persists refund audit fields and reconciles promotion claims cleanly");
}

static void VerifyClinicPolicies(DatabasePaths paths, MasterDatabase master)
{
    var now = new DateTime(2026, 12, 10, 10, 0, 0);

    // 1. Free (>24h) vs Late (<24h) Cancellation & No-Show Policy + Fee Waiver RBAC
    var futureAppt = new AppointmentRecord { Id = "AP-POL-1", Date = now.Date.AddDays(3), Time = "10:00", ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo", Veterinarian = "Dr. Mia Garcia", Status = "Confirmed" };
    var freeEval = ClinicPolicyService.EvaluateCancellation(futureAppt, [], UserRole.Receptionist, "Cancelled", now);
    Assert(freeEval.IsAllowed && !freeEval.IsLateCancellation && freeEval.RecommendedFee == 0m,
        "24-hour cancellation policy grants free cancellation when >24h before visit");

    var lateAppt = new AppointmentRecord { Id = "AP-POL-2", Date = now.Date, Time = "15:00", ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo", Veterinarian = "Dr. Mia Garcia", Status = "Confirmed" };
    var lateRecEval = ClinicPolicyService.EvaluateCancellation(lateAppt, [], UserRole.Receptionist, "Cancelled", now);
    Assert(lateRecEval.IsAllowed && lateRecEval.IsLateCancellation && lateRecEval.RecommendedFee == ClinicPolicyService.LateCancellationFee && !lateRecEval.CanWaiveFee,
        "Late cancellation (<24h) applies ₱300 policy fee and restricts waiver from Receptionist");
    Assert(ClinicPolicyService.ValidateCancellationSubmission(lateRecEval, "Emergency", true, UserRole.Receptionist) is not null,
        "Receptionist cannot waive a late-cancellation fee");

    var lateMgrEval = ClinicPolicyService.EvaluateCancellation(lateAppt, [], UserRole.Manager, "No-show", now);
    Assert(lateMgrEval.IsAllowed && lateMgrEval.CanWaiveFee && ClinicPolicyService.ValidateCancellationSubmission(lateMgrEval, "Pet hospitalized elsewhere", true, UserRole.Manager) is null,
        "Manager can waive a no-show fee with a documented reason");

    // 2. Double-Booking Prevention & Repeat No-Show Detection
    var conflictError = ClinicPolicyService.ValidateAppointmentSlot([futureAppt], null, "Dr. Mia Garcia", futureAppt.Date, "10:00", "Scheduled");
    Assert(conflictError is not null && conflictError.Contains("Double-booking", StringComparison.OrdinalIgnoreCase),
        "Double-booking policy blocks scheduling the same veterinarian in the same date/time slot");
    Assert(ClinicPolicyService.ValidateAppointmentSlot([futureAppt], null, "Dr. Luis Mendoza", futureAppt.Date, "10:00", "Scheduled") is null,
        "Different veterinarian at the same date/time slot is allowed");

    var missedHistory = new[]
    {
        new AppointmentRecord { Id = "AP-M1", ClientId = "CL-1048", ClientName = "Sofia Reyes", Status = "No-show" },
        new AppointmentRecord { Id = "AP-M2", ClientId = "CL-1048", ClientName = "Sofia Reyes", Status = "Cancelled", CancellationFee = 300m }
    };
    Assert(ClinicPolicyService.CountClientMissedVisits(missedHistory, "CL-1048", "Sofia Reyes") >= ClinicPolicyService.RepeatNoShowWarningThreshold,
        "Repeat no-show tracker flags clients with 2+ prior missed or late-cancelled visits");

    // 3. 7-Day Refund Window & Admin Override Policy
    var oldPaidBill = new BillingRecord { Id = "BIL-OLD", Date = now.Date.AddDays(-12), FinalAmount = 1200m, PaymentStatus = "Paid" };
    var mgrLateRefund = ClinicPolicyService.EvaluateRefundOrVoid(oldPaidBill, UserRole.Manager, "Refunded", now.Date);
    var adminLateRefund = ClinicPolicyService.EvaluateRefundOrVoid(oldPaidBill, UserRole.Admin, "Refunded", now.Date);
    Assert(!mgrLateRefund.IsAllowed && mgrLateRefund.RequiresAdminOverride && adminLateRefund.IsAllowed,
        "7-day refund policy blocks Manager past 7 days and allows Admin/Owner override");

    // 4. Completed appointment cannot be cancelled directly in SQL persistence
    var managerA = RequireLogin(master, "managera", UserRole.Manager, "tenant-a");
    var tenantADb = paths.TenantDatabaseName("tenant-a");
    var polStore = new ClinicDataStore(tenantADb, "tenant-a", managerA.UserId, managerA.Name, paths);
    polStore.Load();
    polStore.SetActor(managerA);
    var completedVisit = polStore.Data.Appointments.First(x => x.Status == "Completed");
    completedVisit.Status = "Cancelled";
    AssertThrows<InvalidOperationException>(() => polStore.Save(),
        "Completed appointment cannot be cancelled directly in SQL persistence");
    polStore.Reload();
}

static void VerifyUseCaseLoopholeFixes(DatabasePaths paths, MasterDatabase master)
{
    var nav = new NavigationController();
    var mainFeatures = master.GetSubscriptionPlans().Single(x => x.Code == "MAIN").Features;
    var promoFeatures = master.GetTenant("tenant-b").SubscriptionFeatures;
    var fullFeatures = master.GetTenant("tenant-c").SubscriptionFeatures;

    // Verify Tenant A (Main Transaction) sidebar compliance
    var mgrA = nav.GetNavigationEntries(UserRole.Manager, mainFeatures);
    Assert(mgrA.Any(x => x.Page == "billing") && mgrA.Any(x => x.Page == "audit") && mgrA.Any(x => x.Page == "reports") &&
        mgrA.All(x => x.Page is not ("promotions" or "reminders" or "inventory" or "satisfaction" or "branches")),
        "Tenant A Manager has Main Transaction + Billing + Audit + BI without Promo/Inventory/Branching");

    // Verify Tenant B (Promotional) Manager & Admin Use Case loopholes closed
    var mgrB = nav.GetNavigationEntries(UserRole.Manager, promoFeatures);
    Assert(mgrB.Any(x => x.Page == "reminders") && mgrB.Any(x => x.Page == "promotions") && mgrB.Any(x => x.Page == "audit") &&
        mgrB.Any(x => x.Page == "inventory") && mgrB.Any(x => x.Page == "satisfaction") && mgrB.All(x => x.Page != "branches"),
        "Tenant B Manager has Reminders, read-only Promotions oversight, Audit Logs, Inventory, and Satisfaction without Branching");
    var adminBNav = nav.GetNavigationEntries(UserRole.Admin, promoFeatures);
    Assert(adminBNav.Any(x => x.Page == "reminders") && adminBNav.Any(x => x.Page == "promotions") && adminBNav.Any(x => x.Page == "inventory") &&
        adminBNav.All(x => x.Page != "branches"),
        "Tenant B Admin has Reminders, Promotions, and Inventory without Branching");
    var adminCNav = nav.GetNavigationEntries(UserRole.Admin, fullFeatures);
    Assert(adminCNav.Any(x => x.Page == "branches") && adminCNav.Any(x => x.Page == "sync") && adminCNav.Any(x => x.Page == "reminders"),
        "Tenant C Admin has full modules plus Branching and Incremental Sync");

    // Verify Manager on Tenant B can edit Clients (with WeightKg/Allergies/Microchip), log Inquiries, and create Reminders,
    // while still being blocked from approving/mutating Promotions
    var managerB = RequireLogin(master, "managerb", UserRole.Manager, "tenant-b");
    var tenantBDb = paths.TenantDatabaseName("tenant-b");
    var mgrStore = new ClinicDataStore(tenantBDb, "tenant-b", managerB.UserId, managerB.Name, paths);
    mgrStore.Load();
    mgrStore.SetActor(managerB);

    var editedClient = mgrStore.Data.Clients.First(x => x.Id == "CL-1048");
    editedClient.WeightKg = "5.7 kg";
    editedClient.Allergies = "Scented sprays & beef";
    editedClient.MicrochipNumber = "MC-9001048-UPD";
    var mgrInquiry = NewInquiry(mgrStore, "Manager logged CRM follow-up inquiry");
    mgrStore.Data.Inquiries.Insert(0, mgrInquiry);
    var mgrReminder = new ReminderRecord
    {
        Id = mgrStore.NextId("REM", 950, mgrStore.Data.Reminders.Count),
        ClientId = editedClient.Id, ClientName = editedClient.ClientName, PetName = editedClient.PetName,
        Type = "Wellness recall", Channel = "Email", DueDate = DateTime.Today.AddDays(5),
        Status = "Scheduled", Message = "Manager scheduled Gmail wellness reminder."
    };
    mgrStore.Data.Reminders.Insert(0, mgrReminder);
    mgrStore.Save();

    var verifyMgr = new ClinicDataStore(tenantBDb, "tenant-b", managerB.UserId, managerB.Name, paths);
    verifyMgr.Load();
    var reloadedClient = verifyMgr.Data.Clients.Single(x => x.Id == "CL-1048");
    Assert(reloadedClient.WeightKg == "5.7 kg" && reloadedClient.Allergies.Contains("beef") && reloadedClient.MicrochipNumber == "MC-9001048-UPD",
        "Client clinical alerts (WeightKg, Allergies, MicrochipNumber) persist cleanly for Manager edits");
    Assert(verifyMgr.Data.Inquiries.Any(x => x.Id == mgrInquiry.Id) && verifyMgr.Data.Reminders.Any(x => x.Id == mgrReminder.Id),
        "Manager can log Inquiries and schedule Reminders on Promotional plan");

    verifyMgr.SetActor(managerB);
    var pendingPromo = verifyMgr.Data.Promotions.First(x => x.Approval == "Needs review");
    pendingPromo.Approval = "Approved";
    AssertThrows<UnauthorizedAccessException>(() => verifyMgr.Save(),
        "Manager remains read-only on Promotions and cannot approve campaigns");
    verifyMgr.Reload();

    // Verify Veterinarian can auto-schedule a follow-up Email reminder from a Consultation
    var vetB = RequireLogin(master, "veterinarianb", UserRole.Veterinarian, "tenant-b");
    var vetStore = new ClinicDataStore(tenantBDb, "tenant-b", vetB.UserId, vetB.Name, paths);
    vetStore.Load();
    vetStore.SetActor(vetB);
    var vetReminder = new ReminderRecord
    {
        Id = vetStore.NextId("REM", 960, vetStore.Data.Reminders.Count),
        ClientId = "CL-1048", ClientName = "Sofia Reyes", PetName = "Milo",
        Type = "Follow-up visit", Channel = "Email", DueDate = DateTime.Today.AddDays(7),
        Status = "Scheduled", Message = "7-day post-consultation check-in."
    };
    vetStore.Data.Reminders.Insert(0, vetReminder);
    vetStore.Save();
    var verifyVet = new ClinicDataStore(tenantBDb, "tenant-b", vetB.UserId, vetB.Name, paths);
    verifyVet.Load();
    Assert(verifyVet.Data.Reminders.Any(x => x.Id == vetReminder.Id),
        "Veterinarian can auto-schedule a 7-day follow-up reminder from a consultation");

    // Verify Billing soft-delete & restore (Archived Bills)
    var recB = RequireLogin(master, "receptionistb", UserRole.Receptionist, "tenant-b");
    var recStore = new ClinicDataStore(tenantBDb, "tenant-b", recB.UserId, recB.Name, paths);
    recStore.Load();
    recStore.SetActor(recB);
    var billToArchive = recStore.Data.Billing.First(x => x.Id != "BIL-1002" && string.IsNullOrWhiteSpace(x.PromotionId));
    recStore.Data.Billing.Remove(billToArchive);
    recStore.Save();
    Assert(recStore.GetArchivedBilling().Any(x => x.Id == billToArchive.Id),
        "archived billing transaction remains recoverable via GetArchivedBilling");
    recStore.Data.Billing.Insert(0, recStore.GetArchivedBilling().Single(x => x.Id == billToArchive.Id));
    recStore.Save();
    Assert(recStore.Data.Billing.Any(x => x.Id == billToArchive.Id) && recStore.GetArchivedBilling().All(x => x.Id != billToArchive.Id),
        "archived billing transaction restores cleanly");
}

static void VerifyCloudSqlSyncAndBackup(DatabasePaths paths, string databasePrefix, ClinicDataStore sourceStore, HashSet<string> cleanupNames)
{
    var tempCloudSettingsPath = Path.Combine(Path.GetTempPath(), $"pawcare-cloudsql-test-{Guid.NewGuid():N}.json");
    try
    {
        var monsterSettings = new CloudSqlSettings
        {
            Enabled = true,
            ProviderName = "MonsterASP.NET SQL Server",
            ServerHost = "db99999.public.databaseasp.net",
            DatabaseName = "db99999",
            Username = "db99999",
            UseWindowsAuth = false,
            Encrypt = true,
            TrustServerCertificate = true
        };
        CloudSqlSettingsStore.Save(monsterSettings, "MonsterPass!2026", tempCloudSettingsPath);
        var loaded = CloudSqlSettingsStore.Load(tempCloudSettingsPath);
        Assert(loaded.IsConfigured && !File.ReadAllText(tempCloudSettingsPath).Contains("MonsterPass!2026", StringComparison.Ordinal),
            "MonsterASP Cloud SQL password is stored encrypted with DPAPI");
        Assert(CloudSqlSettingsStore.GetDecryptedPassword(loaded) == "MonsterPass!2026" &&
            loaded.BuildConnectionString().Contains("User ID=db99999", StringComparison.OrdinalIgnoreCase),
            "MonsterASP Cloud SQL connection string builds SQL Auth credentials cleanly");
    }
    finally
    {
        if (File.Exists(tempCloudSettingsPath)) File.Delete(tempCloudSettingsPath);
    }

    var cloudDbName = $"{databasePrefix}Cloud";
    cleanupNames.Add(cloudDbName);
    using (var serverConn = new SqlConnection(paths.ServerConnectionString))
    {
        serverConn.Open();
        using var createDb = serverConn.CreateCommand();
        createDb.CommandTimeout = 120;
        createDb.CommandText = $"IF DB_ID(@name) IS NULL CREATE DATABASE [{cloudDbName}];";
        createDb.Parameters.AddWithValue("@name", cloudDbName);
        createDb.ExecuteNonQuery();
    }

    var liveCloudSettings = new CloudSqlSettings
    {
        Enabled = true,
        ProviderName = "MonsterASP.NET SQL Server",
        ServerHost = paths.ServerName,
        DatabaseName = cloudDbName,
        UseWindowsAuth = true,
        Encrypt = true,
        TrustServerCertificate = true
    };
    Assert(CloudSqlSettingsStore.TestConnection(liveCloudSettings).Success, "Cloud SQL connection test succeeds");

    sourceStore.Reload();
    var cloudSync = new CloudSyncService(paths, sourceStore, liveCloudSettings);
    var syncResult = cloudSync.SyncIncremental();
    Assert(!string.IsNullOrWhiteSpace(syncResult.CloudSqlTarget), "incremental sync replicates live to Cloud SQL");
    var backupResult = cloudSync.CreateCloudBackup();
    Assert(!string.IsNullOrWhiteSpace(backupResult.CloudSqlTarget), "cloud backup pushes live snapshot and tables to Cloud SQL");

    using var cloudConn = OpenDatabase(paths, cloudDbName);
    using var verifyCmd = cloudConn.CreateCommand();
    verifyCmd.CommandText = """
        SELECT
            (SELECT COUNT(*) FROM dbo.CloudBackups WHERE TenantId=@tenant),
            (SELECT COUNT(*) FROM dbo.CloudClients WHERE TenantId=@tenant),
            (SELECT COUNT(*) FROM dbo.CloudAppointments WHERE TenantId=@tenant),
            (SELECT COUNT(*) FROM dbo.CloudBillingTransactions WHERE TenantId=@tenant),
            (SELECT COUNT(*) FROM dbo.CloudInventoryItems WHERE TenantId=@tenant),
            (SELECT COUNT(*) FROM dbo.CloudPromotions WHERE TenantId=@tenant);
        """;
    verifyCmd.Parameters.AddWithValue("@tenant", sourceStore.TenantId);
    using var reader = verifyCmd.ExecuteReader();
    Assert(reader.Read() && reader.GetInt32(0) >= 1 && reader.GetInt32(1) >= 6 && reader.GetInt32(2) >= 200 && reader.GetInt32(3) >= 200 && reader.GetInt32(4) >= 4 && reader.GetInt32(5) >= 5,
        "batched OPENJSON Cloud SQL backup replicates 200+ appointments, 200+ billing rows, clients, inventory, and promotions");
}

static void VerifyMvcControllers(ClinicDataStore storeB, MasterDatabase master, UserSession receptionist, UserSession manager, UserSession veterinarian, UserSession adminA)
{
    var nav = new NavigationController();
    var promoFeatures = master.GetTenant("tenant-b").SubscriptionFeatures;
    var vetTenantBNav = nav.GetNavigationEntries(UserRole.Veterinarian, promoFeatures);
    Assert(vetTenantBNav.Any(x => x.Page == "inventory") && vetTenantBNav.All(x => x.Page != "promotions"),
        "NavigationController includes Inventory and excludes Promotions for Tenant B Veterinarian");
    var managerTenantBNav = nav.GetNavigationEntries(UserRole.Manager, promoFeatures);
    Assert(managerTenantBNav.Any(x => x.Page == "reports") && managerTenantBNav.Any(x => x.Page == "billing") && managerTenantBNav.Any(x => x.Page == "inventory"),
        "NavigationController includes BI reports, Billing, and Inventory for Tenant B Manager");
    var receptionistNav = nav.GetNavigationEntries(UserRole.Receptionist, promoFeatures);
    Assert(receptionistNav.Any(x => x.Page == "promotions") && receptionistNav.Any(x => x.Page == "billing") && receptionistNav.All(x => x.Page != "reports"),
        "NavigationController includes Promotions and Billing while excluding BI reports for Tenant B Receptionist");
    var superAdminNav = nav.GetNavigationEntries(UserRole.SuperAdmin, SubscriptionFeatures.All);
    Assert(superAdminNav.Count == 6 &&
        superAdminNav.Select(x => x.Page).SequenceEqual(["dashboard", "organizations", "subscriptions", "branch-admins", "audit", "sync"]),
        "NavigationController streamlines Super Admin into six non-duplicating modules");

    var bi = new BusinessIntelligenceController();
    Assert(bi.CanAccess(manager.Role) && bi.CanAccess(adminA.Role) && !bi.CanAccess(receptionist.Role) && !bi.CanAccess(veterinarian.Role),
        "BusinessIntelligenceController enforces Manager and Admin access");
    Assert(bi.GetCharts(storeB.Data, promoFeatures, DateTime.Today).Count == 6 && bi.GetKpis(storeB.Data, promoFeatures, DateTime.Today).Count == 6,
        "BusinessIntelligenceController returns six documented charts (including retention) and six KPIs for Tenant B");
    Assert(bi.GetClientRetention(storeB.Data, DateTime.Today).TotalClients >= 6 &&
        bi.GetDrillDown(storeB.Data, "Client retention & repeat visits", "Returning regular", DateTime.Today).Rows.Count >= 1,
        "BusinessIntelligenceController exposes client retention analytics and clickable drill-down results");

    var adminController = new AdministrationController(() => master, storeB);
    Assert(adminController.GetBranchStaff("tenant-b").Count >= 3 && adminController.GetBranchAdmins().Count >= 3,
        "AdministrationController loads tenant staff and branch administrators");

    var recordController = new ClinicRecordController(storeB);
    Assert(recordController.Data.Clients.Count >= 5, "ClinicRecordController exposes branch model data");
}

static void Assert(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException($"FAIL  {label}");
    Console.WriteLine($"PASS  {label}");
}

static void AssertThrows<TException>(Action action, string label) where TException : Exception
{
    try { action(); }
    catch (TException) { Console.WriteLine($"PASS  {label}"); return; }
    throw new InvalidOperationException($"FAIL  {label}");
}

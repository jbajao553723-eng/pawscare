using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed partial class ClinicDataStore
{
    private void InitializeSchema(SqlConnection connection)
    {
        if (InitializedSchemas.ContainsKey(_connectionString))
            return;

        using (var quickCheck = connection.CreateCommand())
        {
            quickCheck.CommandTimeout = 30;
            quickCheck.CommandText = """
                SELECT CASE
                    WHEN OBJECT_ID(N'dbo.Billing', N'U') IS NOT NULL
                     AND OBJECT_ID(N'dbo.PromotionRedemptions', N'U') IS NOT NULL
                     AND OBJECT_ID(N'dbo.BillingTransactions', N'U') IS NOT NULL
                     AND OBJECT_ID(N'dbo.TenantAuditLog', N'U') IS NOT NULL
                     AND OBJECT_ID(N'dbo.OutboxEvents', N'U') IS NOT NULL
                     AND EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Billing_ActiveUpdated' AND object_id = OBJECT_ID(N'dbo.Billing'))
                     AND EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConsultationRecords_VetDate' AND object_id = OBJECT_ID(N'dbo.ConsultationRecords'))
                     AND OBJECT_ID(N'dbo.CK_BillingTransactions_NonNegativeAmounts', N'C') IS NOT NULL
                    THEN 1 ELSE 0 END;
                """;
            if (Convert.ToInt32(quickCheck.ExecuteScalar()) == 1)
            {
                InitializedSchemas[_connectionString] = true;
                return;
            }
        }

        using var command = connection.CreateCommand();
        command.CommandTimeout = 120;
        var entitySql = string.Join(Environment.NewLine, EntityTables.Select(table => $"""
            IF OBJECT_ID(N'dbo.{table}', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.{table} (
                    Id nvarchar(100) NOT NULL CONSTRAINT PK_{table} PRIMARY KEY,
                    Payload nvarchar(max) NOT NULL,
                    Version bigint NOT NULL,
                    UpdatedUtc datetime2(7) NOT NULL,
                    DeviceId nvarchar(200) NOT NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_{table}_IsDeleted DEFAULT 0
                );
            END;
            """));
        command.CommandText = entitySql + """
            IF OBJECT_ID(N'dbo.TenantMetadata', N'U') IS NULL
                CREATE TABLE dbo.TenantMetadata([Key] nvarchar(100) NOT NULL CONSTRAINT PK_TenantMetadata PRIMARY KEY, Value nvarchar(max) NOT NULL);
            IF OBJECT_ID(N'dbo.OutboxEvents', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.OutboxEvents(
                    Sequence bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_OutboxEvents PRIMARY KEY,
                    EventId nvarchar(64) NOT NULL CONSTRAINT UQ_OutboxEvents_EventId UNIQUE,
                    IdempotencyKey nvarchar(300) NOT NULL CONSTRAINT UQ_OutboxEvents_IdempotencyKey UNIQUE,
                    EntityType nvarchar(100) NOT NULL,
                    EntityId nvarchar(100) NOT NULL,
                    Operation nvarchar(30) NOT NULL,
                    Version bigint NOT NULL,
                    Payload nvarchar(max) NOT NULL,
                    OccurredUtc datetime2(7) NOT NULL,
                    SyncState nvarchar(30) NOT NULL CONSTRAINT DF_OutboxEvents_SyncState DEFAULT 'Pending',
                    SyncedUtc datetime2(7) NULL
                );
                CREATE INDEX IX_OutboxEvents_StateSequence ON dbo.OutboxEvents(SyncState, Sequence);
            END;
            IF OBJECT_ID(N'dbo.SyncLease', N'U') IS NULL
                CREATE TABLE dbo.SyncLease(Id int NOT NULL CONSTRAINT PK_SyncLease PRIMARY KEY CONSTRAINT CK_SyncLease_Id CHECK(Id=1), OwnerId nvarchar(200) NOT NULL, ExpiresUtc datetime2(7) NOT NULL);
            IF OBJECT_ID(N'dbo.SyncMetadata', N'U') IS NULL
                CREATE TABLE dbo.SyncMetadata([Key] nvarchar(100) NOT NULL CONSTRAINT PK_SyncMetadata PRIMARY KEY, Value nvarchar(max) NOT NULL);
            IF OBJECT_ID(N'dbo.TenantAuditLog', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.TenantAuditLog(
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_TenantAuditLog PRIMARY KEY,
                    OccurredUtc datetime2(7) NOT NULL,
                    ActorId nvarchar(64) NOT NULL,
                    ActorName nvarchar(200) NOT NULL,
                    Action nvarchar(50) NOT NULL,
                    EntityType nvarchar(100) NOT NULL,
                    EntityId nvarchar(100) NOT NULL,
                    Details nvarchar(1000) NOT NULL
                );
                CREATE INDEX IX_TenantAuditLog_Time ON dbo.TenantAuditLog(OccurredUtc DESC);
            END;
            IF NOT EXISTS(SELECT 1 FROM dbo.TenantMetadata WHERE [Key]='DataRevision')
                INSERT INTO dbo.TenantMetadata([Key],Value) VALUES('DataRevision','0');

            -- 3NF Normalized Relational Tables (Primary Keys, Typed Atomic Columns, Foreign Keys)
            IF OBJECT_ID(N'dbo.ClientProfiles', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ClientProfiles (
                    ClientId nvarchar(100) NOT NULL CONSTRAINT PK_ClientProfiles PRIMARY KEY,
                    ClientName nvarchar(200) NOT NULL,
                    Phone nvarchar(60) NOT NULL,
                    Email nvarchar(200) NOT NULL,
                    Address nvarchar(300) NOT NULL,
                    MarketingConsent bit NOT NULL,
                    LastVisitDate date NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_ClientProfiles_IsDeleted DEFAULT 0
                );
            END;
            IF OBJECT_ID(N'dbo.Patients', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Patients (
                    PatientId nvarchar(120) NOT NULL CONSTRAINT PK_Patients PRIMARY KEY,
                    ClientId nvarchar(100) NOT NULL CONSTRAINT FK_Patients_ClientProfiles REFERENCES dbo.ClientProfiles(ClientId),
                    PetName nvarchar(150) NOT NULL,
                    Species nvarchar(60) NOT NULL,
                    Breed nvarchar(120) NOT NULL,
                    Sex nvarchar(20) NOT NULL,
                    Birthday date NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_Patients_IsDeleted DEFAULT 0
                );
                CREATE INDEX IX_Patients_ClientId ON dbo.Patients(ClientId);
            END;
            IF OBJECT_ID(N'dbo.Services', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Services (
                    ServiceId nvarchar(100) NOT NULL CONSTRAINT PK_Services PRIMARY KEY,
                    ServiceName nvarchar(150) NOT NULL CONSTRAINT UQ_Services_Name UNIQUE,
                    DefaultPrice decimal(12,2) NOT NULL
                );
            END;
            IF OBJECT_ID(N'dbo.InventoryItems', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.InventoryItems (
                    ItemId nvarchar(100) NOT NULL CONSTRAINT PK_InventoryItems PRIMARY KEY,
                    ItemName nvarchar(200) NOT NULL,
                    Category nvarchar(80) NOT NULL,
                    BatchNumber nvarchar(100) NOT NULL,
                    ExpiryDate date NULL,
                    Quantity int NOT NULL,
                    ReorderLevel int NOT NULL,
                    Unit nvarchar(40) NOT NULL,
                    UpdatedUtc datetime2(7) NOT NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_InventoryItems_IsDeleted DEFAULT 0
                );
            END;
            IF OBJECT_ID(N'dbo.PromotionCampaigns', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.PromotionCampaigns (
                    PromotionId nvarchar(100) NOT NULL CONSTRAINT PK_PromotionCampaigns PRIMARY KEY,
                    Code nvarchar(60) NOT NULL,
                    Name nvarchar(200) NOT NULL,
                    OfferValue nvarchar(100) NOT NULL,
                    Audience nvarchar(150) NOT NULL,
                    Channel nvarchar(60) NOT NULL,
                    StartDate date NOT NULL,
                    EndDate date NOT NULL,
                    Approval nvarchar(40) NOT NULL,
                    Status nvarchar(40) NOT NULL,
                    Reach int NOT NULL,
                    Claims int NOT NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_PromotionCampaigns_IsDeleted DEFAULT 0
                );
            END;
            IF OBJECT_ID(N'dbo.AppointmentTransactions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.AppointmentTransactions (
                    AppointmentId nvarchar(100) NOT NULL CONSTRAINT PK_AppointmentTransactions PRIMARY KEY,
                    ClientId nvarchar(100) NULL CONSTRAINT FK_AppointmentTransactions_ClientProfiles REFERENCES dbo.ClientProfiles(ClientId),
                    PatientId nvarchar(120) NULL CONSTRAINT FK_AppointmentTransactions_Patients REFERENCES dbo.Patients(PatientId),
                    ServiceId nvarchar(100) NULL CONSTRAINT FK_AppointmentTransactions_Services REFERENCES dbo.Services(ServiceId),
                    AppointmentDate date NOT NULL,
                    AppointmentTime nvarchar(20) NOT NULL,
                    Veterinarian nvarchar(150) NOT NULL,
                    Status nvarchar(40) NOT NULL,
                    Notes nvarchar(1000) NOT NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_AppointmentTransactions_IsDeleted DEFAULT 0
                );
                CREATE INDEX IX_AppointmentTransactions_ClientDate ON dbo.AppointmentTransactions(ClientId, AppointmentDate);
            END;
            IF OBJECT_ID(N'dbo.ConsultationRecords', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ConsultationRecords (
                    ConsultationId nvarchar(100) NOT NULL CONSTRAINT PK_ConsultationRecords PRIMARY KEY,
                    AppointmentId nvarchar(100) NULL CONSTRAINT FK_ConsultationRecords_Appointments REFERENCES dbo.AppointmentTransactions(AppointmentId),
                    UsedInventoryItemId nvarchar(100) NULL CONSTRAINT FK_ConsultationRecords_Inventory REFERENCES dbo.InventoryItems(ItemId),
                    ConsultationDate date NOT NULL,
                    Veterinarian nvarchar(150) NOT NULL,
                    ChiefComplaint nvarchar(500) NOT NULL,
                    Assessment nvarchar(1000) NOT NULL,
                    TreatmentPlan nvarchar(1000) NOT NULL,
                    UsedInventoryQuantity int NOT NULL,
                    Status nvarchar(40) NOT NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_ConsultationRecords_IsDeleted DEFAULT 0
                );
            END;
            IF OBJECT_ID(N'dbo.BillingTransactions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.BillingTransactions (
                    BillingId nvarchar(100) NOT NULL CONSTRAINT PK_BillingTransactions PRIMARY KEY,
                    ClientId nvarchar(100) NULL CONSTRAINT FK_BillingTransactions_ClientProfiles REFERENCES dbo.ClientProfiles(ClientId),
                    PatientId nvarchar(120) NULL CONSTRAINT FK_BillingTransactions_Patients REFERENCES dbo.Patients(PatientId),
                    AppointmentId nvarchar(100) NULL CONSTRAINT FK_BillingTransactions_Appointments REFERENCES dbo.AppointmentTransactions(AppointmentId),
                    ServiceId nvarchar(100) NULL CONSTRAINT FK_BillingTransactions_Services REFERENCES dbo.Services(ServiceId),
                    PromotionId nvarchar(100) NULL CONSTRAINT FK_BillingTransactions_Promotions REFERENCES dbo.PromotionCampaigns(PromotionId),
                    BillingDate date NOT NULL,
                    SubtotalAmount decimal(12,2) NOT NULL,
                    DiscountAmount decimal(12,2) NOT NULL,
                    FinalAmount decimal(12,2) NOT NULL,
                    PaymentMethod nvarchar(40) NOT NULL,
                    PaymentStatus nvarchar(30) NOT NULL,
                    HandledBy nvarchar(150) NOT NULL,
                    Notes nvarchar(1000) NOT NULL,
                    IsDeleted bit NOT NULL CONSTRAINT DF_BillingTransactions_IsDeleted DEFAULT 0
                );
                CREATE INDEX IX_BillingTransactions_ClientDate ON dbo.BillingTransactions(ClientId, BillingDate DESC);
                CREATE INDEX IX_BillingTransactions_Promo ON dbo.BillingTransactions(PromotionId);
            END;
            IF OBJECT_ID(N'dbo.PromotionRedemptions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.PromotionRedemptions (
                    RedemptionId nvarchar(120) NOT NULL CONSTRAINT PK_PromotionRedemptions PRIMARY KEY,
                    PromotionId nvarchar(100) NOT NULL CONSTRAINT FK_PromotionRedemptions_Promotions REFERENCES dbo.PromotionCampaigns(PromotionId),
                    ClientId nvarchar(100) NULL CONSTRAINT FK_PromotionRedemptions_ClientProfiles REFERENCES dbo.ClientProfiles(ClientId),
                    BillingId nvarchar(100) NOT NULL CONSTRAINT UQ_PromotionRedemptions_Billing UNIQUE CONSTRAINT FK_PromotionRedemptions_Billing REFERENCES dbo.BillingTransactions(BillingId),
                    DiscountApplied decimal(12,2) NOT NULL,
                    RedeemedUtc datetime2(7) NOT NULL
                );
            END;
            """;
        command.ExecuteNonQuery();
        EnsurePerformanceIndexesAndConstraints(connection);
        InitializedSchemas[_connectionString] = true;
    }

    private static void EnsurePerformanceIndexesAndConstraints(SqlConnection connection)
    {
        var entityIndexSql = string.Join(Environment.NewLine, EntityTables.Select(table => $"""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_{table}_ActiveUpdated' AND object_id = OBJECT_ID(N'dbo.{table}'))
                CREATE INDEX IX_{table}_ActiveUpdated ON dbo.{table}(IsDeleted, UpdatedUtc DESC);
            """));

        using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = 120;
        cmd.CommandText = entityIndexSql + """
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AppointmentTransactions_DateStatus' AND object_id = OBJECT_ID(N'dbo.AppointmentTransactions'))
                CREATE INDEX IX_AppointmentTransactions_DateStatus ON dbo.AppointmentTransactions(AppointmentDate, Status);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AppointmentTransactions_VetDate' AND object_id = OBJECT_ID(N'dbo.AppointmentTransactions'))
                CREATE INDEX IX_AppointmentTransactions_VetDate ON dbo.AppointmentTransactions(Veterinarian, AppointmentDate);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BillingTransactions_Appointment' AND object_id = OBJECT_ID(N'dbo.BillingTransactions'))
                CREATE INDEX IX_BillingTransactions_Appointment ON dbo.BillingTransactions(AppointmentId);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BillingTransactions_DateStatus' AND object_id = OBJECT_ID(N'dbo.BillingTransactions'))
                CREATE INDEX IX_BillingTransactions_DateStatus ON dbo.BillingTransactions(BillingDate DESC, PaymentStatus);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConsultationRecords_Appointment' AND object_id = OBJECT_ID(N'dbo.ConsultationRecords'))
                CREATE INDEX IX_ConsultationRecords_Appointment ON dbo.ConsultationRecords(AppointmentId);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConsultationRecords_VetDate' AND object_id = OBJECT_ID(N'dbo.ConsultationRecords'))
                CREATE INDEX IX_ConsultationRecords_VetDate ON dbo.ConsultationRecords(Veterinarian, ConsultationDate DESC);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConsultationRecords_Inventory' AND object_id = OBJECT_ID(N'dbo.ConsultationRecords'))
                CREATE INDEX IX_ConsultationRecords_Inventory ON dbo.ConsultationRecords(UsedInventoryItemId);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_InventoryItems_ExpiryQty' AND object_id = OBJECT_ID(N'dbo.InventoryItems'))
                CREATE INDEX IX_InventoryItems_ExpiryQty ON dbo.InventoryItems(ExpiryDate, Quantity);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PromotionRedemptions_PromoDate' AND object_id = OBJECT_ID(N'dbo.PromotionRedemptions'))
                CREATE INDEX IX_PromotionRedemptions_PromoDate ON dbo.PromotionRedemptions(PromotionId, RedeemedUtc DESC);
            IF OBJECT_ID(N'dbo.CK_BillingTransactions_NonNegativeAmounts', N'C') IS NULL
                ALTER TABLE dbo.BillingTransactions WITH NOCHECK ADD CONSTRAINT CK_BillingTransactions_NonNegativeAmounts CHECK (SubtotalAmount >= 0 AND DiscountAmount >= 0 AND FinalAmount >= 0);
            IF OBJECT_ID(N'dbo.CK_InventoryItems_NonNegativeStock', N'C') IS NULL
                ALTER TABLE dbo.InventoryItems WITH NOCHECK ADD CONSTRAINT CK_InventoryItems_NonNegativeStock CHECK (Quantity >= 0 AND ReorderLevel >= 0);
            """;
        cmd.ExecuteNonQuery();
    }

    private void BackfillInitialBillingIfNeverSeeded(SqlConnection connection)
    {
        using var countCmd = connection.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM dbo.Billing;";
        if (Convert.ToInt32(countCmd.ExecuteScalar()) > 0) return;

        var seededBills = Seed(TenantId).Billing;
        foreach (var bill in seededBills)
        {
            if (TenantId == "tenant-a")
            {
                bill.PromotionId = string.Empty;
                bill.PromotionCode = string.Empty;
                bill.PromotionName = string.Empty;
                bill.DiscountAmount = 0m;
                bill.FinalAmount = bill.SubtotalAmount;
                bill.PromotionClaimRecorded = false;
            }
            Data.Billing.Add(bill);
        }

        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        foreach (var bill in Data.Billing)
        {
            var payload = JsonSerializer.Serialize(bill, _jsonOptions);
            UpsertEntity(connection, transaction, "Billing", bill.Id, payload, 1, false);
        }
        SyncNormalizedTables(connection, transaction);
        transaction.Commit();
        _storedSnapshot.Remove("Billing");
    }

    private void BackfillLegacyInventoryExpiryMetadata(SqlConnection connection)
    {
        if (Data.Inventory.Count == 0 || Data.Inventory.Any(x => x.ExpiryDate.HasValue || !string.IsNullOrWhiteSpace(x.BatchNumber)))
            return;

        var seedMap = Seed(TenantId).Inventory.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        var updatedItems = new List<InventoryRecord>();
        foreach (var item in Data.Inventory)
        {
            if (seedMap.TryGetValue(item.Id, out var seedItem))
            {
                item.BatchNumber = seedItem.BatchNumber;
                item.ExpiryDate = seedItem.ExpiryDate;
                updatedItems.Add(item);
            }
        }
        if (seedMap.TryGetValue("INV-103", out var expiredSample) && Data.Inventory.All(x => !string.Equals(x.Id, "INV-103", StringComparison.OrdinalIgnoreCase)))
        {
            using var checkDel = connection.CreateCommand();
            checkDel.CommandText = "SELECT COUNT(*) FROM dbo.Inventory WHERE Id='INV-103';";
            if (Convert.ToInt32(checkDel.ExecuteScalar()) == 0)
            {
                Data.Inventory.Add(expiredSample);
                updatedItems.Add(expiredSample);
            }
        }
        if (updatedItems.Count == 0) return;

        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        foreach (var item in updatedItems)
        {
            var payload = JsonSerializer.Serialize(item, _jsonOptions);
            UpsertEntity(connection, transaction, "Inventory", item.Id, payload, 2, false);
        }
        SyncNormalizedTables(connection, transaction);
        transaction.Commit();
        _storedSnapshot.Remove("Inventory");
    }

    private void EnsureNormalizedTablesPopulated(SqlConnection connection)
    {
        if (VerifiedNormalizedBackfills.ContainsKey(_connectionString)) return;
        if (Data.Clients.Count == 0 && Data.Billing.Count == 0 && Data.Inventory.Count == 0) return;
        using var check = connection.CreateCommand();
        check.CommandText = "SELECT (SELECT COUNT(*) FROM dbo.ClientProfiles), (SELECT COUNT(*) FROM dbo.BillingTransactions);";
        int existingClients = 0, existingBills = 0;
        using (var reader = check.ExecuteReader())
        {
            if (reader.Read())
            {
                existingClients = reader.GetInt32(0);
                existingBills = reader.GetInt32(1);
            }
        }
        if (existingClients >= Data.Clients.Count && existingBills >= Data.Billing.Count)
        {
            VerifiedNormalizedBackfills[_connectionString] = true;
            return;
        }

        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        SyncNormalizedTables(connection, transaction);
        transaction.Commit();
        VerifiedNormalizedBackfills[_connectionString] = true;
    }
}

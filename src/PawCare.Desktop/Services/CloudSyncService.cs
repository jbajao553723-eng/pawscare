using System.Data;
using System.IO;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed record SyncResult(int EventCount, string Destination, DateTime CompletedUtc, string? CloudSqlTarget = null);
public sealed record CloudBackupResult(string LocalDestination, string CloudDestination, DateTime CompletedUtc, string? CloudSqlTarget = null);

public sealed class CloudSyncService
{
    private readonly DatabasePaths _paths;
    private readonly ClinicDataStore _store;
    private readonly CloudSqlSettings? _overrideCloudSettings;
    private readonly string _ownerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    public CloudSyncService(DatabasePaths paths, ClinicDataStore store, CloudSqlSettings? overrideCloudSettings = null)
    {
        _paths = paths;
        _store = store;
        _overrideCloudSettings = overrideCloudSettings;
    }

    private CloudSqlSettings ResolveCloudSettings()
    {
        if (_overrideCloudSettings is not null) return _overrideCloudSettings;
        if (_paths.DatabasePrefix.StartsWith("PawCareTest", StringComparison.OrdinalIgnoreCase))
            return new CloudSqlSettings { Enabled = false };
        return CloudSqlSettingsStore.Load();
    }

    public string LocalBackupTarget => Path.Combine(_paths.LocalBackupDirectory, _store.TenantId, _store.BranchId);
    public string CloudBackupTarget => Path.Combine(_paths.CloudMirrorDirectory, _store.TenantId, _store.BranchId, "full-backups");
    public string CloudSqlTarget
    {
        get
        {
            var settings = ResolveCloudSettings();
            return settings.IsConfigured
                ? $"{settings.ProviderName} · {settings.DisplayTarget}"
                : "Not configured (click Cloud SQL Settings to connect MonsterASP)";
        }
    }
    public bool IsCloudSqlConfigured => ResolveCloudSettings().IsConfigured;

    public SyncStatus GetStatus()
    {
        using var connection = Open();
        var incremental = ReadMetadata(connection, "LastIncrementalSyncUtc");
        var backup = ReadMetadata(connection, "LastFullBackupUtc");
        var cloudSettings = ResolveCloudSettings();
        return new SyncStatus(
            _store.PendingSyncEvents(),
            DateTime.TryParse(incremental, out var incrementalDate) ? incrementalDate.ToUniversalTime() : null,
            DateTime.TryParse(backup, out var backupDate) ? backupDate.ToUniversalTime() : null,
            cloudSettings.IsConfigured
                ? $"SQL Server local-first · Cloud SQL connected ({cloudSettings.DisplayTarget})"
                : "SQL Server local-first · local cloud mirror");
    }

    public SyncResult SyncIncremental()
    {
        _store.Save();
        AcquireLease();
        try
        {
            using var connection = Open();
            var events = new List<Dictionary<string, object?>>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Sequence,EventId,IdempotencyKey,EntityType,EntityId,Operation,Version,Payload,OccurredUtc FROM dbo.OutboxEvents WHERE SyncState='Pending' ORDER BY Sequence;";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    events.Add(new Dictionary<string, object?>
                    {
                        ["sequence"] = reader.GetInt64(0), ["eventId"] = reader.GetString(1), ["idempotencyKey"] = reader.GetString(2),
                        ["entityType"] = reader.GetString(3), ["entityId"] = reader.GetString(4), ["operation"] = reader.GetString(5),
                        ["version"] = reader.GetInt64(6), ["payload"] = JsonSerializer.Deserialize<JsonElement>(reader.GetString(7)),
                        ["occurredUtc"] = DateTime.SpecifyKind(reader.GetDateTime(8), DateTimeKind.Utc)
                    });
                }
            }

            var completed = DateTime.UtcNow;
            var directory = Path.Combine(_paths.CloudMirrorDirectory, _store.TenantId, _store.BranchId, "incremental");
            Directory.CreateDirectory(directory);
            var destination = Path.Combine(directory, $"{completed:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.json");
            var temporary = destination + ".tmp";
            var envelope = new
            {
                schemaVersion = 2,
                tenantId = _store.TenantId,
                branchId = _store.BranchId,
                sourceDatabase = _store.DatabaseName,
                sourceDevice = _store.DeviceId,
                createdUtc = completed,
                mode = "incremental",
                events
            };
            File.WriteAllText(temporary, JsonSerializer.Serialize(envelope, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, destination, true);

            string? pushedCloudTarget = null;
            var cloudSettings = ResolveCloudSettings();
            if (cloudSettings.IsConfigured)
            {
                PushIncrementalToCloudSql(cloudSettings, events, completed);
                pushedCloudTarget = $"{cloudSettings.ProviderName} ({cloudSettings.DisplayTarget})";
            }

            using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
            foreach (var item in events)
            {
                using var update = connection.CreateCommand();
                update.Transaction = transaction;
                update.CommandText = "UPDATE dbo.OutboxEvents SET SyncState='Synced',SyncedUtc=@time WHERE EventId=@id AND SyncState='Pending';";
                update.Parameters.AddWithValue("@time", completed);
                update.Parameters.AddWithValue("@id", Convert.ToString(item["eventId"])!);
                update.ExecuteNonQuery();
            }
            WriteMetadata(connection, transaction, "LastIncrementalSyncUtc", completed.ToString("O"));
            transaction.Commit();
            return new SyncResult(events.Count, destination, completed, pushedCloudTarget);
        }
        finally
        {
            ReleaseLease();
        }
    }

    public CloudBackupResult CreateCloudBackup()
    {
        _store.Save();
        AcquireLease();
        try
        {
            var completed = DateTime.UtcNow;
            Directory.CreateDirectory(LocalBackupTarget);
            Directory.CreateDirectory(CloudBackupTarget);
            var fileName = $"{_store.DatabaseName}-{completed:yyyyMMdd-HHmmssfff}.bak";
            var localDestination = Path.Combine(LocalBackupTarget, fileName);
            var cloudDestination = Path.Combine(CloudBackupTarget, fileName);

            using var connection = Open();
            if (!_store.DatabaseName.All(x => char.IsLetterOrDigit(x) || x == '_'))
                throw new InvalidOperationException("The tenant database name is not safe for backup.");
            using (var backup = connection.CreateCommand())
            {
                backup.CommandTimeout = 180;
                backup.CommandText = $"BACKUP DATABASE [{_store.DatabaseName}] TO DISK=@path WITH COPY_ONLY, INIT, CHECKSUM;";
                backup.Parameters.AddWithValue("@path", localDestination);
                backup.ExecuteNonQuery();
            }

            var temporaryCloudCopy = cloudDestination + ".uploading";
            try
            {
                File.Copy(localDestination, temporaryCloudCopy, true);
                File.Move(temporaryCloudCopy, cloudDestination, true);
            }
            finally
            {
                if (File.Exists(temporaryCloudCopy)) File.Delete(temporaryCloudCopy);
            }

            string? pushedCloudTarget = null;
            var cloudSettings = ResolveCloudSettings();
            if (cloudSettings.IsConfigured)
            {
                PushBackupSnapshotToCloudSql(cloudSettings, completed);
                pushedCloudTarget = $"{cloudSettings.ProviderName} ({cloudSettings.DisplayTarget})";
            }

            using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
            WriteMetadata(connection, transaction, "LastFullBackupUtc", completed.ToString("O"));
            PruneSyncedOutboxEvents(connection, transaction, completed.AddDays(-30));
            transaction.Commit();
            return new CloudBackupResult(localDestination, cloudDestination, completed, pushedCloudTarget);
        }
        finally
        {
            ReleaseLease();
        }
    }

    private static void PruneSyncedOutboxEvents(SqlConnection connection, SqlTransaction transaction, DateTime cutoffUtc)
    {
        using var prune = connection.CreateCommand();
        prune.Transaction = transaction;
        prune.CommandText = "DELETE FROM dbo.OutboxEvents WHERE SyncState='Synced' AND SyncedUtc IS NOT NULL AND SyncedUtc < @cutoff;";
        prune.Parameters.AddWithValue("@cutoff", cutoffUtc);
        prune.ExecuteNonQuery();
    }

    private void PushIncrementalToCloudSql(CloudSqlSettings settings, IReadOnlyList<Dictionary<string, object?>> events, DateTime completedUtc)
    {
        using var cloud = SqlConnectionHelper.Open(settings.BuildConnectionString());
        EnsureCloudSqlSchema(cloud);
        using var transaction = cloud.BeginTransaction(IsolationLevel.ReadCommitted);
        if (events.Count > 0)
        {
            var eventRows = events.Select(item => new
            {
                EventId = Convert.ToString(item["eventId"]) ?? Guid.NewGuid().ToString("N"),
                IdempotencyKey = Convert.ToString(item["idempotencyKey"]) ?? Guid.NewGuid().ToString("N"),
                EntityType = Convert.ToString(item["entityType"]) ?? string.Empty,
                EntityId = Convert.ToString(item["entityId"]) ?? string.Empty,
                Operation = Convert.ToString(item["operation"]) ?? "Upsert",
                Version = Convert.ToInt64(item["version"] ?? 1L),
                Payload = JsonSerializer.Serialize(item["payload"]),
                OccurredUtc = item["occurredUtc"] is DateTime dt ? dt : completedUtc
            }).ToArray();

            using var cmd = cloud.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                INSERT INTO dbo.CloudSyncEvents(EventId,IdempotencyKey,TenantId,BranchId,SourceDatabase,SourceDevice,EntityType,EntityId,Operation,Version,Payload,OccurredUtc,SyncedUtc)
                SELECT s.EventId, s.IdempotencyKey, @tenant, @branch, @srcDb, @device, s.EntityType, s.EntityId, s.Operation, s.Version, s.Payload, s.OccurredUtc, @synced
                FROM OPENJSON(@json) WITH (
                    EventId nvarchar(64),
                    IdempotencyKey nvarchar(300),
                    EntityType nvarchar(100),
                    EntityId nvarchar(100),
                    Operation nvarchar(30),
                    Version bigint,
                    Payload nvarchar(max),
                    OccurredUtc datetime2(7)
                ) AS s
                WHERE NOT EXISTS (SELECT 1 FROM dbo.CloudSyncEvents e WHERE e.IdempotencyKey = s.IdempotencyKey);
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(eventRows));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@srcDb", _store.DatabaseName);
            cmd.Parameters.AddWithValue("@device", _store.DeviceId);
            cmd.Parameters.AddWithValue("@synced", completedUtc);
            cmd.ExecuteNonQuery();
        }
        ReplicateNormalizedTablesToCloudSql(cloud, transaction, completedUtc);
        transaction.Commit();
    }

    private void PushBackupSnapshotToCloudSql(CloudSqlSettings settings, DateTime completedUtc)
    {
        using var cloud = SqlConnectionHelper.Open(settings.BuildConnectionString());
        EnsureCloudSqlSchema(cloud);
        using var transaction = cloud.BeginTransaction(IsolationLevel.ReadCommitted);
        var snapshotJson = JsonSerializer.Serialize(_store.Data);
        using (var cmd = cloud.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                INSERT INTO dbo.CloudBackups(BackupId,TenantId,BranchId,SourceDatabase,SourceDevice,ClientCount,AppointmentCount,BillingCount,InventoryCount,PromotionCount,SnapshotJson,CreatedUtc)
                VALUES(@id,@tenant,@branch,@srcDb,@device,@clients,@appts,@bills,@inv,@promos,@json,@created);
                """;
            cmd.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("N"));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@srcDb", _store.DatabaseName);
            cmd.Parameters.AddWithValue("@device", _store.DeviceId);
            cmd.Parameters.AddWithValue("@clients", _store.Data.Clients.Count);
            cmd.Parameters.AddWithValue("@appts", _store.Data.Appointments.Count);
            cmd.Parameters.AddWithValue("@bills", _store.Data.Billing.Count);
            cmd.Parameters.AddWithValue("@inv", _store.Data.Inventory.Count);
            cmd.Parameters.AddWithValue("@promos", _store.Data.Promotions.Count);
            cmd.Parameters.AddWithValue("@json", snapshotJson);
            cmd.Parameters.AddWithValue("@created", completedUtc);
            cmd.ExecuteNonQuery();
        }
        ReplicateNormalizedTablesToCloudSql(cloud, transaction, completedUtc);
        transaction.Commit();
    }

    private void ReplicateNormalizedTablesToCloudSql(SqlConnection cloud, SqlTransaction transaction, DateTime syncedUtc)
    {
        static string TrimLen(string? v, int max) { var t = (v ?? string.Empty).Trim(); return t.Length <= max ? t : t[..max]; }

        var clientRows = _store.Data.Clients
            .Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => TrimLen(x.Id, 100), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(c => new
            {
                ClientId = TrimLen(c.Id, 100),
                ClientName = TrimLen(c.ClientName, 200),
                PetName = TrimLen(c.PetName, 150),
                Species = TrimLen(c.Species, 60),
                Phone = TrimLen(c.Phone, 60),
                Email = TrimLen(c.Email, 200),
                c.MarketingConsent,
                LastVisitDate = c.LastVisit?.Date
            }).ToArray();

        if (clientRows.Length > 0)
        {
            using var cmd = cloud.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                MERGE dbo.CloudClients AS target
                USING (
                    SELECT ClientId, ClientName, PetName, Species, Phone, Email, MarketingConsent, LastVisitDate
                    FROM OPENJSON(@json) WITH (
                        ClientId nvarchar(100),
                        ClientName nvarchar(200),
                        PetName nvarchar(150),
                        Species nvarchar(60),
                        Phone nvarchar(60),
                        Email nvarchar(200),
                        MarketingConsent bit,
                        LastVisitDate date
                    )
                ) AS source
                ON target.TenantId=@tenant AND target.BranchId=@branch AND target.ClientId=source.ClientId
                WHEN MATCHED THEN
                    UPDATE SET ClientName=source.ClientName, PetName=source.PetName, Species=source.Species, Phone=source.Phone, Email=source.Email, MarketingConsent=source.MarketingConsent, LastVisitDate=source.LastVisitDate, SyncedUtc=@sync
                WHEN NOT MATCHED THEN
                    INSERT (TenantId,BranchId,ClientId,ClientName,PetName,Species,Phone,Email,MarketingConsent,LastVisitDate,SyncedUtc)
                    VALUES (@tenant,@branch,source.ClientId,source.ClientName,source.PetName,source.Species,source.Phone,source.Email,source.MarketingConsent,source.LastVisitDate,@sync);
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(clientRows));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@sync", syncedUtc);
            cmd.ExecuteNonQuery();
        }

        var appointmentRows = _store.Data.Appointments
            .Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => TrimLen(x.Id, 100), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(a => new
            {
                AppointmentId = TrimLen(a.Id, 100),
                ClientId = TrimLen(a.ClientId, 100),
                ClientName = TrimLen(a.ClientName, 200),
                PetName = TrimLen(a.PetName, 150),
                Service = TrimLen(a.Service, 150),
                AppointmentDate = a.Date.Date,
                AppointmentTime = TrimLen(a.Time, 20),
                Veterinarian = TrimLen(a.Veterinarian, 150),
                Status = TrimLen(a.Status, 40)
            }).ToArray();

        if (appointmentRows.Length > 0)
        {
            using var cmd = cloud.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                MERGE dbo.CloudAppointments AS target
                USING (
                    SELECT AppointmentId, ClientId, ClientName, PetName, Service, AppointmentDate, AppointmentTime, Veterinarian, Status
                    FROM OPENJSON(@json) WITH (
                        AppointmentId nvarchar(100),
                        ClientId nvarchar(100),
                        ClientName nvarchar(200),
                        PetName nvarchar(150),
                        Service nvarchar(150),
                        AppointmentDate date,
                        AppointmentTime nvarchar(20),
                        Veterinarian nvarchar(150),
                        Status nvarchar(40)
                    )
                ) AS source
                ON target.TenantId=@tenant AND target.BranchId=@branch AND target.AppointmentId=source.AppointmentId
                WHEN MATCHED THEN
                    UPDATE SET ClientId=source.ClientId, ClientName=source.ClientName, PetName=source.PetName, Service=source.Service, AppointmentDate=source.AppointmentDate, AppointmentTime=source.AppointmentTime, Veterinarian=source.Veterinarian, Status=source.Status, SyncedUtc=@sync
                WHEN NOT MATCHED THEN
                    INSERT (TenantId,BranchId,AppointmentId,ClientId,ClientName,PetName,Service,AppointmentDate,AppointmentTime,Veterinarian,Status,SyncedUtc)
                    VALUES (@tenant,@branch,source.AppointmentId,source.ClientId,source.ClientName,source.PetName,source.Service,source.AppointmentDate,source.AppointmentTime,source.Veterinarian,source.Status,@sync);
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(appointmentRows));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@sync", syncedUtc);
            cmd.ExecuteNonQuery();
        }

        var billingRows = _store.Data.Billing
            .Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => TrimLen(x.Id, 100), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(b => new
            {
                BillingId = TrimLen(b.Id, 100),
                ClientId = TrimLen(b.ClientId, 100),
                ClientName = TrimLen(b.ClientName, 200),
                PetName = TrimLen(b.PetName, 150),
                Service = TrimLen(b.Service, 150),
                BillingDate = b.Date.Date,
                b.SubtotalAmount,
                PromotionCode = TrimLen(b.PromotionCode, 60),
                b.DiscountAmount,
                b.FinalAmount,
                PaymentMethod = TrimLen(b.PaymentMethod, 40),
                PaymentStatus = TrimLen(b.PaymentStatus, 30)
            }).ToArray();

        if (billingRows.Length > 0)
        {
            using var cmd = cloud.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                MERGE dbo.CloudBillingTransactions AS target
                USING (
                    SELECT BillingId, ClientId, ClientName, PetName, Service, BillingDate, SubtotalAmount, PromotionCode, DiscountAmount, FinalAmount, PaymentMethod, PaymentStatus
                    FROM OPENJSON(@json) WITH (
                        BillingId nvarchar(100),
                        ClientId nvarchar(100),
                        ClientName nvarchar(200),
                        PetName nvarchar(150),
                        Service nvarchar(150),
                        BillingDate date,
                        SubtotalAmount decimal(12,2),
                        PromotionCode nvarchar(60),
                        DiscountAmount decimal(12,2),
                        FinalAmount decimal(12,2),
                        PaymentMethod nvarchar(40),
                        PaymentStatus nvarchar(30)
                    )
                ) AS source
                ON target.TenantId=@tenant AND target.BranchId=@branch AND target.BillingId=source.BillingId
                WHEN MATCHED THEN
                    UPDATE SET ClientId=source.ClientId, ClientName=source.ClientName, PetName=source.PetName, Service=source.Service, BillingDate=source.BillingDate, SubtotalAmount=source.SubtotalAmount, PromotionCode=source.PromotionCode, DiscountAmount=source.DiscountAmount, FinalAmount=source.FinalAmount, PaymentMethod=source.PaymentMethod, PaymentStatus=source.PaymentStatus, SyncedUtc=@sync
                WHEN NOT MATCHED THEN
                    INSERT (TenantId,BranchId,BillingId,ClientId,ClientName,PetName,Service,BillingDate,SubtotalAmount,PromotionCode,DiscountAmount,FinalAmount,PaymentMethod,PaymentStatus,SyncedUtc)
                    VALUES (@tenant,@branch,source.BillingId,source.ClientId,source.ClientName,source.PetName,source.Service,source.BillingDate,source.SubtotalAmount,source.PromotionCode,source.DiscountAmount,source.FinalAmount,source.PaymentMethod,source.PaymentStatus,@sync);
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(billingRows));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@sync", syncedUtc);
            cmd.ExecuteNonQuery();
        }

        var inventoryRows = _store.Data.Inventory
            .Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => TrimLen(x.Id, 100), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(i => new
            {
                ItemId = TrimLen(i.Id, 100),
                ItemName = TrimLen(i.ItemName, 200),
                Category = TrimLen(i.Category, 80),
                BatchNumber = TrimLen(i.BatchNumber, 100),
                ExpiryDate = i.ExpiryDate?.Date,
                i.Quantity,
                i.ReorderLevel,
                Unit = TrimLen(i.Unit, 40)
            }).ToArray();

        if (inventoryRows.Length > 0)
        {
            using var cmd = cloud.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                MERGE dbo.CloudInventoryItems AS target
                USING (
                    SELECT ItemId, ItemName, Category, BatchNumber, ExpiryDate, Quantity, ReorderLevel, Unit
                    FROM OPENJSON(@json) WITH (
                        ItemId nvarchar(100),
                        ItemName nvarchar(200),
                        Category nvarchar(80),
                        BatchNumber nvarchar(100),
                        ExpiryDate date,
                        Quantity int,
                        ReorderLevel int,
                        Unit nvarchar(40)
                    )
                ) AS source
                ON target.TenantId=@tenant AND target.BranchId=@branch AND target.ItemId=source.ItemId
                WHEN MATCHED THEN
                    UPDATE SET ItemName=source.ItemName, Category=source.Category, BatchNumber=source.BatchNumber, ExpiryDate=source.ExpiryDate, Quantity=source.Quantity, ReorderLevel=source.ReorderLevel, Unit=source.Unit, SyncedUtc=@sync
                WHEN NOT MATCHED THEN
                    INSERT (TenantId,BranchId,ItemId,ItemName,Category,BatchNumber,ExpiryDate,Quantity,ReorderLevel,Unit,SyncedUtc)
                    VALUES (@tenant,@branch,source.ItemId,source.ItemName,source.Category,source.BatchNumber,source.ExpiryDate,source.Quantity,source.ReorderLevel,source.Unit,@sync);
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(inventoryRows));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@sync", syncedUtc);
            cmd.ExecuteNonQuery();
        }

        var promotionRows = _store.Data.Promotions
            .Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => TrimLen(x.Id, 100), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(p => new
            {
                PromotionId = TrimLen(p.Id, 100),
                Code = TrimLen(p.Code, 60),
                Name = TrimLen(p.Name, 200),
                OfferValue = TrimLen(p.OfferValue, 100),
                Audience = TrimLen(p.Audience, 150),
                Approval = TrimLen(p.Approval, 40),
                Status = TrimLen(p.Status, 40),
                p.Reach,
                p.Claims
            }).ToArray();

        if (promotionRows.Length > 0)
        {
            using var cmd = cloud.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandTimeout = 90;
            cmd.CommandText = """
                MERGE dbo.CloudPromotions AS target
                USING (
                    SELECT PromotionId, Code, Name, OfferValue, Audience, Approval, Status, Reach, Claims
                    FROM OPENJSON(@json) WITH (
                        PromotionId nvarchar(100),
                        Code nvarchar(60),
                        Name nvarchar(200),
                        OfferValue nvarchar(100),
                        Audience nvarchar(150),
                        Approval nvarchar(40),
                        Status nvarchar(40),
                        Reach int,
                        Claims int
                    )
                ) AS source
                ON target.TenantId=@tenant AND target.BranchId=@branch AND target.PromotionId=source.PromotionId
                WHEN MATCHED THEN
                    UPDATE SET Code=source.Code, Name=source.Name, OfferValue=source.OfferValue, Audience=source.Audience, Approval=source.Approval, Status=source.Status, Reach=source.Reach, Claims=source.Claims, SyncedUtc=@sync
                WHEN NOT MATCHED THEN
                    INSERT (TenantId,BranchId,PromotionId,Code,Name,OfferValue,Audience,Approval,Status,Reach,Claims,SyncedUtc)
                    VALUES (@tenant,@branch,source.PromotionId,source.Code,source.Name,source.OfferValue,source.Audience,source.Approval,source.Status,source.Reach,source.Claims,@sync);
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(promotionRows));
            cmd.Parameters.AddWithValue("@tenant", _store.TenantId);
            cmd.Parameters.AddWithValue("@branch", _store.BranchId);
            cmd.Parameters.AddWithValue("@sync", syncedUtc);
            cmd.ExecuteNonQuery();
        }
    }

    private static void EnsureCloudSqlSchema(SqlConnection cloud)
    {
        using var cmd = cloud.CreateCommand();
        cmd.CommandTimeout = 90;
        cmd.CommandText = """
            IF OBJECT_ID(N'dbo.CloudSyncEvents', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.CloudSyncEvents (
                    EventId nvarchar(64) NOT NULL CONSTRAINT PK_CloudSyncEvents PRIMARY KEY,
                    IdempotencyKey nvarchar(300) NOT NULL CONSTRAINT UQ_CloudSyncEvents_Key UNIQUE,
                    TenantId nvarchar(50) NOT NULL,
                    BranchId nvarchar(50) NOT NULL,
                    SourceDatabase nvarchar(128) NOT NULL,
                    SourceDevice nvarchar(200) NOT NULL,
                    EntityType nvarchar(100) NOT NULL,
                    EntityId nvarchar(100) NOT NULL,
                    Operation nvarchar(30) NOT NULL,
                    Version bigint NOT NULL,
                    Payload nvarchar(max) NOT NULL,
                    OccurredUtc datetime2(7) NOT NULL,
                    SyncedUtc datetime2(7) NOT NULL
                );
                CREATE INDEX IX_CloudSyncEvents_TenantTime ON dbo.CloudSyncEvents(TenantId, BranchId, SyncedUtc DESC);
            END;
            IF OBJECT_ID(N'dbo.CloudBackups', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.CloudBackups (
                    BackupId nvarchar(64) NOT NULL CONSTRAINT PK_CloudBackups PRIMARY KEY,
                    TenantId nvarchar(50) NOT NULL,
                    BranchId nvarchar(50) NOT NULL,
                    SourceDatabase nvarchar(128) NOT NULL,
                    SourceDevice nvarchar(200) NOT NULL,
                    ClientCount int NOT NULL,
                    AppointmentCount int NOT NULL,
                    BillingCount int NOT NULL,
                    InventoryCount int NOT NULL,
                    PromotionCount int NOT NULL,
                    SnapshotJson nvarchar(max) NOT NULL,
                    CreatedUtc datetime2(7) NOT NULL
                );
                CREATE INDEX IX_CloudBackups_TenantTime ON dbo.CloudBackups(TenantId, BranchId, CreatedUtc DESC);
            END;
            IF OBJECT_ID(N'dbo.CloudClients', N'U') IS NULL
            CREATE TABLE dbo.CloudClients (
                TenantId nvarchar(50) NOT NULL,
                BranchId nvarchar(50) NOT NULL,
                ClientId nvarchar(100) NOT NULL,
                ClientName nvarchar(200) NOT NULL,
                PetName nvarchar(150) NOT NULL,
                Species nvarchar(60) NOT NULL,
                Phone nvarchar(60) NOT NULL,
                Email nvarchar(200) NOT NULL,
                MarketingConsent bit NOT NULL,
                LastVisitDate date NULL,
                SyncedUtc datetime2(7) NOT NULL,
                CONSTRAINT PK_CloudClients PRIMARY KEY (TenantId, BranchId, ClientId)
            );
            IF OBJECT_ID(N'dbo.CloudAppointments', N'U') IS NULL
            CREATE TABLE dbo.CloudAppointments (
                TenantId nvarchar(50) NOT NULL,
                BranchId nvarchar(50) NOT NULL,
                AppointmentId nvarchar(100) NOT NULL,
                ClientId nvarchar(100) NOT NULL,
                ClientName nvarchar(200) NOT NULL,
                PetName nvarchar(150) NOT NULL,
                Service nvarchar(150) NOT NULL,
                AppointmentDate date NOT NULL,
                AppointmentTime nvarchar(20) NOT NULL,
                Veterinarian nvarchar(150) NOT NULL,
                Status nvarchar(40) NOT NULL,
                SyncedUtc datetime2(7) NOT NULL,
                CONSTRAINT PK_CloudAppointments PRIMARY KEY (TenantId, BranchId, AppointmentId)
            );
            IF OBJECT_ID(N'dbo.CloudBillingTransactions', N'U') IS NULL
            CREATE TABLE dbo.CloudBillingTransactions (
                TenantId nvarchar(50) NOT NULL,
                BranchId nvarchar(50) NOT NULL,
                BillingId nvarchar(100) NOT NULL,
                ClientId nvarchar(100) NOT NULL,
                ClientName nvarchar(200) NOT NULL,
                PetName nvarchar(150) NOT NULL,
                Service nvarchar(150) NOT NULL,
                BillingDate date NOT NULL,
                SubtotalAmount decimal(12,2) NOT NULL,
                PromotionCode nvarchar(60) NOT NULL,
                DiscountAmount decimal(12,2) NOT NULL,
                FinalAmount decimal(12,2) NOT NULL,
                PaymentMethod nvarchar(40) NOT NULL,
                PaymentStatus nvarchar(30) NOT NULL,
                SyncedUtc datetime2(7) NOT NULL,
                CONSTRAINT PK_CloudBillingTransactions PRIMARY KEY (TenantId, BranchId, BillingId)
            );
            IF OBJECT_ID(N'dbo.CloudInventoryItems', N'U') IS NULL
            CREATE TABLE dbo.CloudInventoryItems (
                TenantId nvarchar(50) NOT NULL,
                BranchId nvarchar(50) NOT NULL,
                ItemId nvarchar(100) NOT NULL,
                ItemName nvarchar(200) NOT NULL,
                Category nvarchar(80) NOT NULL,
                BatchNumber nvarchar(100) NOT NULL,
                ExpiryDate date NULL,
                Quantity int NOT NULL,
                ReorderLevel int NOT NULL,
                Unit nvarchar(40) NOT NULL,
                SyncedUtc datetime2(7) NOT NULL,
                CONSTRAINT PK_CloudInventoryItems PRIMARY KEY (TenantId, BranchId, ItemId)
            );
            IF OBJECT_ID(N'dbo.CloudPromotions', N'U') IS NULL
            CREATE TABLE dbo.CloudPromotions (
                TenantId nvarchar(50) NOT NULL,
                BranchId nvarchar(50) NOT NULL,
                PromotionId nvarchar(100) NOT NULL,
                Code nvarchar(60) NOT NULL,
                Name nvarchar(200) NOT NULL,
                OfferValue nvarchar(100) NOT NULL,
                Audience nvarchar(150) NOT NULL,
                Approval nvarchar(40) NOT NULL,
                Status nvarchar(40) NOT NULL,
                Reach int NOT NULL,
                Claims int NOT NULL,
                SyncedUtc datetime2(7) NOT NULL,
                CONSTRAINT PK_CloudPromotions PRIMARY KEY (TenantId, BranchId, PromotionId)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public SyncResult CreateFullBackup()
    {
        var result = CreateCloudBackup();
        return new SyncResult(1, result.CloudDestination, result.CompletedUtc);
    }

    private void AcquireLease()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        string? owner = null;
        DateTime? expires = null;
        using (var read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT OwnerId,ExpiresUtc FROM dbo.SyncLease WITH (UPDLOCK,HOLDLOCK) WHERE Id=1;";
            using var reader = read.ExecuteReader();
            if (reader.Read())
            {
                owner = reader.GetString(0);
                expires = DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc);
            }
        }
        if (owner is not null && owner != _ownerId && expires > DateTime.UtcNow)
            throw new DataConcurrencyException("Another sync or backup is already running for this branch. Wait for it to finish and try again.");

        using var write = connection.CreateCommand();
        write.Transaction = transaction;
        write.CommandText = "UPDATE dbo.SyncLease SET OwnerId=@owner,ExpiresUtc=@expires WHERE Id=1; IF @@ROWCOUNT=0 INSERT INTO dbo.SyncLease(Id,OwnerId,ExpiresUtc) VALUES(1,@owner,@expires);";
        write.Parameters.AddWithValue("@owner", _ownerId);
        write.Parameters.AddWithValue("@expires", DateTime.UtcNow.AddMinutes(5));
        write.ExecuteNonQuery();
        transaction.Commit();
    }

    private void ReleaseLease()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.SyncLease WHERE Id=1 AND OwnerId=@owner;";
        command.Parameters.AddWithValue("@owner", _ownerId);
        command.ExecuteNonQuery();
    }

    private SqlConnection Open() => SqlConnectionHelper.Open(_store.ConnectionString);

    private static string? ReadMetadata(SqlConnection connection, string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM dbo.SyncMetadata WHERE [Key]=@key;";
        command.Parameters.AddWithValue("@key", key);
        return Convert.ToString(command.ExecuteScalar());
    }

    private static void WriteMetadata(SqlConnection connection, SqlTransaction transaction, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE dbo.SyncMetadata WITH (UPDLOCK) SET Value=@value WHERE [Key]=@key; IF @@ROWCOUNT=0 INSERT INTO dbo.SyncMetadata([Key],Value) VALUES(@key,@value);";
        command.Parameters.AddWithValue("@key", key);
        command.Parameters.AddWithValue("@value", value);
        command.ExecuteNonQuery();
    }
}

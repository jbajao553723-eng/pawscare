using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Data;
using System.IO;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed partial class ClinicDataStore
{
    private sealed record StoredEntity(string Payload, long Version, bool IsDeleted);
    private sealed record CollectionSaveDiff(bool Changed, HashSet<string> UpsertedIds, HashSet<string> DeletedIds);

    private static readonly ConcurrentDictionary<string, bool> InitializedSchemas = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, bool> VerifiedNormalizedBackfills = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] EntityTables =
    [
        "Clients", "Appointments", "Inquiries", "Complaints", "Feedback", "Reminders",
        "Promotions", "Consultations", "Inventory", "Billing", "Activities"
    ];

    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly string _connectionString;
    private readonly string _masterConnectionString;
    private Dictionary<string, Dictionary<string, StoredEntity>> _storedSnapshot = new(StringComparer.OrdinalIgnoreCase);
    private long _loadedRevision;
    private string _actorId;
    private string _actorName;
    private UserRole? _actorRole;
    private SubscriptionFeatures _subscriptionFeatures = SubscriptionFeatures.All;

    public ClinicData Data { get; private set; } = new();
    public string StoragePath { get; }
    public string DatabaseName { get; }
    public string ConnectionString => _connectionString;
    public string TenantId { get; }
    public string BranchId { get; }
    public string DeviceId { get; }

    public ClinicDataStore(string? databaseName = null, string tenantId = "tenant-a", string actorId = "system", string actorName = "System", DatabasePaths? paths = null, string? branchId = null)
    {
        paths ??= new DatabasePaths();
        TenantId = tenantId;
        BranchId = branchId ?? tenantId + "-main";
        DatabaseName = databaseName ?? paths.TenantDatabaseName(tenantId);
        StoragePath = $"{paths.ServerName} / {DatabaseName}";
        DeviceId = Environment.MachineName + "-" + Environment.UserName;
        _actorId = actorId;
        _actorName = actorName;
        _connectionString = paths.DatabaseConnectionString(DatabaseName);
        _masterConnectionString = paths.MasterConnectionString;
    }

    public void SetActor(UserSession session)
    {
        _actorId = session.UserId;
        _actorName = session.Name;
        _actorRole = session.Role;
    }

    public void Load()
    {
        using var connection = Open();
        InitializeSchema(connection);

        ObservableCollection<FeedbackRecord> complaints;
        ObservableCollection<FeedbackRecord> feedback;
        var loadedSnapshots = new Dictionary<string, Dictionary<string, StoredEntity>>(StringComparer.OrdinalIgnoreCase);
        using (var batch = connection.CreateCommand())
        {
            batch.CommandText = """
                SELECT Value FROM dbo.TenantMetadata WHERE [Key]='DataRevision';
                SELECT Id, Payload, Version FROM dbo.Clients WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Appointments WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Inquiries WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Reminders WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Promotions WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Consultations WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Inventory WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Billing WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Activities WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Complaints WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                SELECT Id, Payload, Version FROM dbo.Feedback WHERE IsDeleted=0 ORDER BY UpdatedUtc DESC;
                """;
            using var reader = batch.ExecuteReader();
            _loadedRevision = reader.Read() && long.TryParse(Convert.ToString(reader[0]), out var rev) ? rev : 0;

            reader.NextResult(); var clients = ReadCollectionWithSnapshot<ClientRecord>(reader, out var clientsSnap); loadedSnapshots["Clients"] = clientsSnap;
            reader.NextResult(); var appointments = ReadCollectionWithSnapshot<AppointmentRecord>(reader, out var apptsSnap); loadedSnapshots["Appointments"] = apptsSnap;
            reader.NextResult(); var inquiries = ReadCollectionWithSnapshot<InquiryRecord>(reader, out var inqSnap); loadedSnapshots["Inquiries"] = inqSnap;
            reader.NextResult(); var reminders = ReadCollectionWithSnapshot<ReminderRecord>(reader, out var remSnap); loadedSnapshots["Reminders"] = remSnap;
            reader.NextResult(); var promotions = ReadCollectionWithSnapshot<PromotionRecord>(reader, out var promoSnap); loadedSnapshots["Promotions"] = promoSnap;
            reader.NextResult(); var consultations = ReadCollectionWithSnapshot<ConsultationRecord>(reader, out var conSnap); loadedSnapshots["Consultations"] = conSnap;
            reader.NextResult(); var inventory = ReadCollectionWithSnapshot<InventoryRecord>(reader, out var invSnap); loadedSnapshots["Inventory"] = invSnap;
            reader.NextResult(); var billing = ReadCollectionWithSnapshot<BillingRecord>(reader, out var billSnap); loadedSnapshots["Billing"] = billSnap;
            reader.NextResult(); var activities = ReadCollectionWithSnapshot<ActivityRecord>(reader, out var actSnap); loadedSnapshots["Activities"] = actSnap;
            reader.NextResult(); complaints = ReadCollectionWithSnapshot<FeedbackRecord>(reader, out var compSnap); loadedSnapshots["Complaints"] = compSnap;
            reader.NextResult(); feedback = ReadCollectionWithSnapshot<FeedbackRecord>(reader, out var fbSnap); loadedSnapshots["Feedback"] = fbSnap;

            _storedSnapshot = loadedSnapshots;
            Data = new ClinicData
            {
                Clients = clients,
                Appointments = appointments,
                Inquiries = inquiries,
                Reminders = reminders,
                Promotions = promotions,
                Consultations = consultations,
                Inventory = inventory,
                Billing = billing,
                Activities = activities
            };
        }

        var cases = complaints
            .Concat(feedback)
            .OrderByDescending(x => x.Date)
            .ToArray();
        var normalizedLegacyComplaints = false;
        foreach (var record in cases.Where(x => x.CaseType != "Complaint" && !string.IsNullOrWhiteSpace(x.Escalation) && x.Escalation != "None"))
        {
            record.CaseType = "Complaint";
            normalizedLegacyComplaints = true;
        }
        Data.Feedback = new ObservableCollection<FeedbackRecord>(cases);

        var normalizedLegacyPromotions = false;
        foreach (var promotion in Data.Promotions)
        {
            if (PromotionWorkflowService.NormalizeLegacyRecord(promotion))
                normalizedLegacyPromotions = true;
        }
        foreach (var reminder in Data.Reminders.Where(x => !string.Equals(x.Channel?.Trim(), "Email", StringComparison.OrdinalIgnoreCase)))
            reminder.Channel = "Email";
        foreach (var inquiry in Data.Inquiries.Where(x => !string.Equals(x.PreferredChannel?.Trim(), "Email", StringComparison.OrdinalIgnoreCase)))
            inquiry.PreferredChannel = "Email";

        if (_loadedRevision != 0 || Data.Clients.Count != 0)
        {
            if (Data.Billing.Count == 0 && BranchId == TenantId + "-main" && TenantId is "tenant-a" or "tenant-b" or "tenant-c")
                BackfillInitialBillingIfNeverSeeded(connection);
            if (BranchId == TenantId + "-main" && TenantId is "tenant-b" or "tenant-c")
                BackfillLegacyInventoryExpiryMetadata(connection);
            if (normalizedLegacyComplaints || (normalizedLegacyPromotions && _actorRole is null or UserRole.Admin))
                Save();
            else
                EnsureNormalizedTablesPopulated(connection);
            return;
        }
        var isPrimaryDemoBranch = BranchId == TenantId + "-main" && TenantId is "tenant-a" or "tenant-b" or "tenant-c";
        Data = TryLoadLegacyData() ?? (isPrimaryDemoBranch ? Seed(TenantId) : new ClinicData());
        if (isPrimaryDemoBranch && (Data.Appointments.Count < 200 || Data.Billing.Count < 200))
            TransactionSeederService.PopulateTransactions(Data, TenantId, 200);
        SaveInternal(isBootstrapSeed: true);
    }

    public void Save() => SaveInternal(isBootstrapSeed: false);

    public void SeedDemoTransactionsToMinimum(int targetCount = 200)
    {
        TransactionSeederService.PopulateTransactions(Data, TenantId, targetCount);
        SaveInternal(isBootstrapSeed: true);
    }

    private void SaveInternal(bool isBootstrapSeed)
    {
        if (!isBootstrapSeed)
            EnsureActorActive();
        ValidatePromotionCodes();
        using var connection = Open();
        InitializeSchema(connection);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        var currentRevision = ReadRevision(connection, transaction, true);
        if (currentRevision != _loadedRevision)
            throw new DataConcurrencyException("This branch database changed in another session. PawCare reloaded the latest records to prevent lost updates.");

        var pendingSnapshots = new Dictionary<string, Dictionary<string, StoredEntity>>(StringComparer.OrdinalIgnoreCase);
        var diffs = new Dictionary<string, CollectionSaveDiff>(StringComparer.OrdinalIgnoreCase)
        {
            ["Clients"] = SaveCollection(connection, transaction, "Clients", Data.Clients, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Appointments"] = SaveCollection(connection, transaction, "Appointments", Data.Appointments, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Inquiries"] = SaveCollection(connection, transaction, "Inquiries", Data.Inquiries, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Complaints"] = SaveCollection(connection, transaction, "Complaints", Data.Feedback.Where(x => x.CaseType == "Complaint"), x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Feedback"] = SaveCollection(connection, transaction, "Feedback", Data.Feedback.Where(x => x.CaseType != "Complaint"), x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Reminders"] = SaveCollection(connection, transaction, "Reminders", Data.Reminders, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Promotions"] = SaveCollection(connection, transaction, "Promotions", Data.Promotions, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Consultations"] = SaveCollection(connection, transaction, "Consultations", Data.Consultations, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Inventory"] = SaveCollection(connection, transaction, "Inventory", Data.Inventory, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Billing"] = SaveCollection(connection, transaction, "Billing", Data.Billing, x => x.Id, isBootstrapSeed, pendingSnapshots),
            ["Activities"] = SaveCollection(connection, transaction, "Activities", Data.Activities, x => x.Id, isBootstrapSeed, pendingSnapshots)
        };

        var changed = diffs.Values.Any(x => x.Changed);
        if (changed)
        {
            SyncNormalizedTables(connection, transaction, isBootstrapSeed ? null : diffs);
            if (isBootstrapSeed)
            {
                using var audit = connection.CreateCommand();
                audit.Transaction = transaction;
                audit.CommandText = "INSERT INTO dbo.TenantAuditLog(OccurredUtc,ActorId,ActorName,Action,EntityType,EntityId,Details) VALUES(@time,@actor,@name,'Seed','Database',@entity,@details);";
                audit.Parameters.AddWithValue("@time", DateTime.UtcNow);
                audit.Parameters.AddWithValue("@actor", _actorId);
                audit.Parameters.AddWithValue("@name", _actorName);
                audit.Parameters.AddWithValue("@entity", TenantId);
                audit.Parameters.AddWithValue("@details", $"Seeded {Data.Appointments.Count} appointments and {Data.Billing.Count} billing transactions for {TenantId}.");
                audit.ExecuteNonQuery();
            }
            _loadedRevision = currentRevision + 1;
            WriteMetadata(connection, transaction, "DataRevision", _loadedRevision.ToString());
            WriteMetadata(connection, transaction, "LastLocalWriteUtc", DateTime.UtcNow.ToString("O"));
        }
        transaction.Commit();
        foreach (var pair in pendingSnapshots)
            _storedSnapshot[pair.Key] = pair.Value;
    }

    public void Reload() => Load();

    public void Reset()
    {
        if (_actorRole is not null and not UserRole.Admin)
            throw new UnauthorizedAccessException("Only the branch administrator can reset demo records.");
        Data = Seed(TenantId);
        Save();
    }

    private void EnsureActorActive()
    {
        if (_actorRole is null) return;
        using var connection = SqlConnectionHelper.Open(_masterConnectionString);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (1) COALESCE(p.Features,4095) FROM dbo.Users u
            JOIN dbo.UserTenantRoles r ON r.UserId=u.Id
            LEFT JOIN dbo.Tenants t ON t.Id=r.TenantId
            LEFT JOIN dbo.Branches b ON b.Id=@branch AND b.TenantId=t.Id
            LEFT JOIN dbo.SubscriptionPlans p ON p.Code=t.SubscriptionPlanCode
            WHERE u.Id=@id AND u.IsActive=1 AND r.Role=@role
              AND ((r.TenantId=@tenant AND t.IsActive=1 AND b.IsActive=1) OR (r.TenantId IS NULL AND r.Role='SuperAdmin'));
            """;
        command.Parameters.AddWithValue("@id", _actorId); command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@branch", BranchId);
        command.Parameters.AddWithValue("@role", _actorRole.ToString());
        var features = command.ExecuteScalar();
        if (features is null)
            throw new UnauthorizedAccessException("Your account or organization is no longer active. Sign in again.");
        _subscriptionFeatures = (SubscriptionFeatures)Convert.ToInt32(features);
    }

    public string NextId(string prefix, int start, int count)
    {
        _ = count; // Kept for source compatibility with existing callers.
        string[] tables = prefix switch
        {
            "CL" => ["Clients"],
            "AP" => ["Appointments"],
            "INQ" => ["Inquiries"],
            "REM" => ["Reminders"],
            "PRO" => ["Promotions"],
            "FB" => ["Complaints", "Feedback"],
            "CON" => ["Consultations"],
            "INV" => ["Inventory"],
            "BIL" => ["Billing"],
            _ => []
        };
        var existing = prefix switch
        {
            "CL" => Data.Clients.Select(x => x.Id),
            "AP" => Data.Appointments.Select(x => x.Id),
            "INQ" => Data.Inquiries.Select(x => x.Id),
            "REM" => Data.Reminders.Select(x => x.Id),
            "PRO" => Data.Promotions.Select(x => x.Id),
            "FB" => Data.Feedback.Select(x => x.Id),
            "CON" => Data.Consultations.Select(x => x.Id),
            "INV" => Data.Inventory.Select(x => x.Id),
            "BIL" => Data.Billing.Select(x => x.Id),
            _ => []
        };
        var ids = existing.ToList();
        if (tables.Length != 0)
        {
            using var connection = Open();
            InitializeSchema(connection);
            foreach (var table in tables)
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT Id FROM dbo.{table};";
                using var reader = command.ExecuteReader();
                while (reader.Read()) ids.Add(reader.GetString(0));
            }
        }
        var max = ids.Distinct(StringComparer.Ordinal)
            .Select(x => int.TryParse(x.Split('-').LastOrDefault(), out var value) ? value : start - 1)
            .DefaultIfEmpty(start - 1).Max();
        return $"{prefix}-{Math.Max(start, max + 1)}";
    }

    public IReadOnlyList<AppointmentRecord> GetArchivedAppointments()
    {
        using var connection = Open();
        InitializeSchema(connection);
        return LoadCollection<AppointmentRecord>(connection, "Appointments", isDeleted: true).ToArray();
    }

    public IReadOnlyList<PromotionRecord> GetArchivedPromotions()
    {
        using var connection = Open();
        InitializeSchema(connection);
        var archived = LoadCollection<PromotionRecord>(connection, "Promotions", isDeleted: true).ToArray();
        foreach (var promotion in archived) PromotionWorkflowService.NormalizeLegacyRecord(promotion);
        return archived;
    }

    public IReadOnlyList<ReminderRecord> GetArchivedReminders()
    {
        using var connection = Open();
        InitializeSchema(connection);
        return LoadCollection<ReminderRecord>(connection, "Reminders", isDeleted: true).ToArray();
    }

    public IReadOnlyList<BillingRecord> GetArchivedBilling()
    {
        using var connection = Open();
        InitializeSchema(connection);
        return LoadCollection<BillingRecord>(connection, "Billing", isDeleted: true).ToArray();
    }

    public void AddActivity(string icon, string title, string detail)
    {
        Data.Activities.Insert(0, new ActivityRecord { Id = Guid.NewGuid().ToString("N"), Icon = icon, Title = title, Detail = detail, Time = "Just now" });
        while (Data.Activities.Count > 12)
            Data.Activities.RemoveAt(Data.Activities.Count - 1);
    }

    public int PendingSyncEvents()
    {
        using var connection = Open();
        InitializeSchema(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM OutboxEvents WHERE SyncState='Pending';";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public IReadOnlyList<AuditLogRecord> GetAuditLogs(int limit = 250)
    {
        using var connection = Open();
        InitializeSchema(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TOP (@limit) Id,OccurredUtc,ActorName,Action,EntityType,EntityId,Details FROM dbo.TenantAuditLog ORDER BY Id DESC;";
        command.Parameters.AddWithValue("@limit", limit);
        using var reader = command.ExecuteReader();
        var records = new List<AuditLogRecord>();
        while (reader.Read())
        {
            records.Add(new AuditLogRecord
            {
                Id = reader.GetInt64(0), OccurredUtc = DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc), ActorUsername = reader.GetString(2),
                TenantId = TenantId, Action = reader.GetString(3), EntityType = reader.GetString(4), EntityId = reader.GetString(5), Details = reader.GetString(6)
            });
        }
        return records;
    }

    private string CanonicalPayload<T>(string payload)
    {
        var value = JsonSerializer.Deserialize<T>(payload, _jsonOptions);
        return value is null ? payload : JsonSerializer.Serialize(value, _jsonOptions);
    }

    private CollectionSaveDiff SaveCollection<T>(
        SqlConnection connection,
        SqlTransaction transaction,
        string table,
        IEnumerable<T> records,
        Func<T, string> idSelector,
        bool skipOutboxAndAudit,
        Dictionary<string, Dictionary<string, StoredEntity>> pendingSnapshots)
    {
        var hasCachedSnapshot = _storedSnapshot.TryGetValue(table, out var cached);
        var existing = hasCachedSnapshot
            ? new Dictionary<string, StoredEntity>(cached!, StringComparer.Ordinal)
            : ReadStoredEntities(connection, transaction, table);
        var activeIds = new HashSet<string>(StringComparer.Ordinal);
        var upsertedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deletedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var record in records)
        {
            var id = idSelector(record);
            if (string.IsNullOrWhiteSpace(id)) continue;
            activeIds.Add(id);
            var payload = JsonSerializer.Serialize(record, _jsonOptions);
            if (existing.TryGetValue(id, out var stored) && !stored.IsDeleted &&
                (string.Equals(stored.Payload, payload, StringComparison.Ordinal) ||
                 CanonicalPayload<T>(stored.Payload) == CanonicalPayload<T>(payload)))
                continue;

            // If using the active-row cache and this ID wasn't active, check SQL by PK in case we are restoring an archived row.
            if (stored is null && hasCachedSnapshot)
                stored = ReadSingleStoredEntity(connection, transaction, table, id);

            if (!skipOutboxAndAudit)
                AuthorizeChange(table, payload, stored?.Payload);
            var version = stored is not null ? stored.Version + 1 : 1;
            UpsertEntity(connection, transaction, table, id, payload, version, false);
            existing[id] = new StoredEntity(payload, version, false);
            if (!skipOutboxAndAudit)
            {
                AddOutboxAndAudit(connection, transaction, table, id, stored?.IsDeleted == true ? "Restore" : "Upsert", version, payload);
                if (table == "Promotions" && stored?.Payload is not null)
                {
                    var before = JsonSerializer.Deserialize<PromotionRecord>(stored.Payload, _jsonOptions);
                    var after = JsonSerializer.Deserialize<PromotionRecord>(payload, _jsonOptions);
                    if (after is not null)
                    {
                        if (before?.Approval != after.Approval)
                            AddBusinessAudit(connection, transaction, after.Approval switch
                            {
                                "Approved" => "Approve promotion",
                                "Rejected" => "Reject promotion",
                                "Needs review" => "Submit promotion",
                                _ => "Revise promotion"
                            }, id,
                                string.IsNullOrWhiteSpace(after.RejectionReason)
                                    ? $"{after.Name} · {after.Approval}"
                                    : $"{after.Name} · {after.Approval} · {after.RejectionReason}");
                        else if (before?.Status != after.Status && after.Status is "Active" or "Completed")
                            AddBusinessAudit(connection, transaction, after.Status == "Active" ? "Start promotion" : "Complete promotion", id,
                                $"{after.Name} · {after.Status} · {after.Performance}");
                    }
                }
            }
            upsertedIds.Add(id);
            changed = true;
        }

        foreach (var pair in existing.Where(x => !x.Value.IsDeleted && !activeIds.Contains(x.Key)).ToArray())
        {
            if (!skipOutboxAndAudit)
                AuthorizeChange(table, null, pair.Value.Payload);
            var version = pair.Value.Version + 1;
            UpsertEntity(connection, transaction, table, pair.Key, pair.Value.Payload, version, true);
            existing.Remove(pair.Key);
            if (!skipOutboxAndAudit)
            {
                AddOutboxAndAudit(connection, transaction, table, pair.Key, "Delete", version, "{}");
                if (table == "Promotions")
                {
                    var archived = JsonSerializer.Deserialize<PromotionRecord>(pair.Value.Payload, _jsonOptions);
                    AddBusinessAudit(connection, transaction, "Archive promotion", pair.Key, archived?.Name ?? pair.Key);
                }
            }
            deletedIds.Add(pair.Key);
            changed = true;
        }
        if (changed)
            pendingSnapshots[table] = existing;
        return new CollectionSaveDiff(changed, upsertedIds, deletedIds);
    }

    private void AuthorizeChange(string table, string? payload, string? previous)
    {
        if (_actorRole is null || table == "Activities") return; // Bootstrap and smoke-test stores have no signed-in actor.
        var feature = table switch
        {
            "Clients" => SubscriptionFeatures.Clients,
            "Appointments" => SubscriptionFeatures.Appointments,
            "Inquiries" or "Complaints" or "Feedback" => SubscriptionFeatures.Collection,
            "Reminders" => SubscriptionFeatures.Reminders,
            "Promotions" => SubscriptionFeatures.Promotions,
            "Consultations" => SubscriptionFeatures.Clinical,
            "Inventory" => SubscriptionFeatures.Inventory,
            "Billing" => SubscriptionFeatures.Appointments,
            _ => SubscriptionFeatures.None
        };
        if (feature != SubscriptionFeatures.None && !_subscriptionFeatures.HasFlag(feature))
            throw new UnauthorizedAccessException("This module is not included in the company's subscription.");
        var permitted = table switch
        {
            "Clients" => _actorRole is UserRole.Receptionist or UserRole.Manager or UserRole.Admin,
            "Appointments" => _actorRole is UserRole.Receptionist or UserRole.Manager or UserRole.Veterinarian or UserRole.Admin,
            "Inquiries" => _actorRole is UserRole.Receptionist or UserRole.Manager or UserRole.Admin,
            "Reminders" => _actorRole is UserRole.Receptionist or UserRole.Manager or UserRole.Admin
                || (_actorRole == UserRole.Veterinarian && payload is not null),
            "Complaints" or "Feedback" => _actorRole is UserRole.Receptionist or UserRole.Manager or UserRole.Admin,
            "Promotions" => _actorRole is UserRole.Receptionist or UserRole.Admin
                || (_actorRole == UserRole.Manager && IsPromotionBillingClaimOnlyUpdate(payload, previous)),
            "Consultations" => _actorRole == UserRole.Veterinarian,
            "Inventory" => _actorRole is UserRole.Veterinarian or UserRole.Manager or UserRole.Admin,
            "Billing" => _actorRole is UserRole.Receptionist or UserRole.Manager or UserRole.Admin,
            _ => false
        };
        if (!permitted) throw new UnauthorizedAccessException($"Your role cannot change {table.ToLowerInvariant()}.");
        if (table == "Billing" && payload is not null)
        {
            var bill = JsonSerializer.Deserialize<BillingRecord>(payload, _jsonOptions);
            if (bill is not null)
            {
                if (!_subscriptionFeatures.HasFlag(SubscriptionFeatures.Promotions) &&
                    (!string.IsNullOrWhiteSpace(bill.PromotionId) || !string.IsNullOrWhiteSpace(bill.PromotionCode)))
                    throw new UnauthorizedAccessException("Promotional discounts on billing require a Promotional or Full Clinic subscription.");

                var prevBill = previous is null ? null : JsonSerializer.Deserialize<BillingRecord>(previous, _jsonOptions);
                var transitioningPaidToRefundOrVoid = prevBill is not null
                    && prevBill.PaymentStatus is "Paid" or "Partial"
                    && bill.PaymentStatus is "Refunded" or "Voided";
                if (transitioningPaidToRefundOrVoid && _actorRole is not (UserRole.Manager or UserRole.Admin))
                    throw new UnauthorizedAccessException("Clinic refund policy: Only a Clinic Manager or Admin/Owner can refund or void a paid invoice.");
                if (bill.PaymentStatus == "Refunded" && string.IsNullOrWhiteSpace(bill.RefundReason))
                    throw new InvalidOperationException("A refund reason must be recorded before saving a refunded invoice.");
            }
        }
        if (table == "Appointments" && payload is not null && previous is not null)
        {
            var prevAppt = JsonSerializer.Deserialize<AppointmentRecord>(previous, _jsonOptions);
            var currAppt = JsonSerializer.Deserialize<AppointmentRecord>(payload, _jsonOptions);
            if (prevAppt is not null && currAppt is not null &&
                prevAppt.Status == "Completed" && currAppt.Status is "Cancelled" or "No-show")
                throw new InvalidOperationException("Completed visits cannot be cancelled. Process any payment adjustment via Billing -> Refund / Void.");
        }
        if (table != "Promotions") return;
        var old = previous is null ? null : JsonSerializer.Deserialize<PromotionRecord>(previous, _jsonOptions);
        if (payload is null)
        {
            if (old is not null && !PromotionWorkflowService.CanArchive(old, _actorRole.Value))
            {
                if (old.Status == "Active")
                    throw new InvalidOperationException("Complete an active campaign before archiving it.");
                throw new UnauthorizedAccessException("Only a branch administrator can archive an approved or completed campaign.");
            }
            return;
        }
        var current = JsonSerializer.Deserialize<PromotionRecord>(payload, _jsonOptions)!;
        var materialChanged = old is not null && PromotionWorkflowService.HasMaterialChanges(old, current);
        if (materialChanged && old?.Approval != "Draft" && current.Approval == old?.Approval)
            throw new InvalidOperationException("Revising campaign terms must return the campaign to draft for a new review.");
        var resetForRevision = old is not null && materialChanged && current.Approval == "Draft" && current.Status == "Draft" &&
            current.ApprovedBy == "" && current.ApprovedUtc is null && current.RejectionReason == "";
        var submitted = old?.Approval is "Draft" or "Rejected" && current.Approval == "Needs review" && current.Status == "Draft" &&
            current.SubmittedBy == _actorName && current.SubmittedUtc is not null && current.ApprovedBy == "" && current.ApprovedUtc is null && current.RejectionReason == "";
        var newDraft = old is null && current.Approval is "Draft" or "Needs review" && current.Status == "Draft" &&
            current.ApprovedBy == "" && current.ApprovedUtc is null && current.RejectionReason == "";
        var reviewStateChanged = current.Approval != (old?.Approval ?? current.Approval) || current.ApprovedBy != (old?.ApprovedBy ?? "") ||
            current.ApprovedUtc != old?.ApprovedUtc || current.RejectionReason != (old?.RejectionReason ?? "");
        if (_actorRole != UserRole.Admin && reviewStateChanged && !resetForRevision && !submitted && !newDraft)
            throw new UnauthorizedAccessException("Only a branch administrator can approve or reject an offer.");
        var validationError = PromotionWorkflowService.ValidateForPersistence(current);
        if (validationError is not null) throw new InvalidOperationException(validationError);
    }

    private bool IsClientLastVisitOnlyUpdate(string? payload, string? previous)
    {
        if (payload is null || previous is null) return false;
        var before = JsonSerializer.Deserialize<ClientRecord>(previous, _jsonOptions);
        var after = JsonSerializer.Deserialize<ClientRecord>(payload, _jsonOptions);
        if (before is null || after is null) return false;
        return before.Id == after.Id && before.ClientName == after.ClientName && before.Phone == after.Phone
            && before.Email == after.Email && before.Address == after.Address && before.MarketingConsent == after.MarketingConsent
            && before.PetName == after.PetName && before.Species == after.Species && before.Breed == after.Breed
            && before.Sex == after.Sex && before.Birthday == after.Birthday;
    }

    private bool IsPromotionBillingClaimOnlyUpdate(string? payload, string? previous)
    {
        if (payload is null || previous is null) return false;
        var before = JsonSerializer.Deserialize<PromotionRecord>(previous, _jsonOptions);
        var after = JsonSerializer.Deserialize<PromotionRecord>(payload, _jsonOptions);
        if (before is null || after is null) return false;
        return !PromotionWorkflowService.HasMaterialChanges(before, after)
            && before.Approval == after.Approval
            && before.Status == after.Status
            && before.ApprovedBy == after.ApprovedBy
            && before.ApprovedUtc == after.ApprovedUtc
            && before.RejectionReason == after.RejectionReason;
    }

    private void ValidatePromotionCodes()
    {
        var duplicate = Data.Promotions.Where(x => !string.IsNullOrWhiteSpace(x.Code))
            .GroupBy(x => x.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(x => x.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"Offer code {duplicate.Key} is used by more than one campaign. Choose a unique code.");
    }

    private StoredEntity? ReadSingleStoredEntity(SqlConnection connection, SqlTransaction transaction, string table, string id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT Payload,Version,IsDeleted FROM dbo.{table} WHERE Id=@id;";
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new StoredEntity(reader.GetString(0), reader.GetInt64(1), reader.GetBoolean(2)) : null;
    }

    private Dictionary<string, StoredEntity> ReadStoredEntities(SqlConnection connection, SqlTransaction transaction, string table)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT Id,Payload,Version,IsDeleted FROM dbo.{table};";
        using var reader = command.ExecuteReader();
        var records = new Dictionary<string, StoredEntity>(StringComparer.Ordinal);
        while (reader.Read()) records[reader.GetString(0)] = new StoredEntity(reader.GetString(1), reader.GetInt64(2), reader.GetBoolean(3));
        return records;
    }

    private void UpsertEntity(SqlConnection connection, SqlTransaction transaction, string table, string id, string payload, long version, bool deleted)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            UPDATE dbo.{table} WITH (UPDLOCK)
            SET Payload=@payload,Version=@version,UpdatedUtc=@updated,DeviceId=@device,IsDeleted=@deleted
            WHERE Id=@id;
            IF @@ROWCOUNT=0
                INSERT INTO dbo.{table}(Id,Payload,Version,UpdatedUtc,DeviceId,IsDeleted)
                VALUES(@id,@payload,@version,@updated,@device,@deleted);
            """;
        command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@payload", payload); command.Parameters.AddWithValue("@version", version);
        command.Parameters.AddWithValue("@updated", DateTime.UtcNow); command.Parameters.AddWithValue("@device", DeviceId);
        command.Parameters.AddWithValue("@deleted", deleted); command.ExecuteNonQuery();
    }

    private void AddOutboxAndAudit(SqlConnection connection, SqlTransaction transaction, string entityType, string entityId, string operation, long version, string payload)
    {
        using var outbox = connection.CreateCommand();
        outbox.Transaction = transaction;
        outbox.CommandText = """
            INSERT INTO dbo.OutboxEvents(EventId,IdempotencyKey,EntityType,EntityId,Operation,Version,Payload,OccurredUtc,SyncState)
            VALUES(@event,@key,@type,@entity,@operation,@version,@payload,@time,'Pending');
            """;
        outbox.Parameters.AddWithValue("@event", Guid.NewGuid().ToString("N")); outbox.Parameters.AddWithValue("@key", $"{TenantId}:{BranchId}:{entityType}:{entityId}:{version}");
        outbox.Parameters.AddWithValue("@type", entityType); outbox.Parameters.AddWithValue("@entity", entityId); outbox.Parameters.AddWithValue("@operation", operation);
        outbox.Parameters.AddWithValue("@version", version); outbox.Parameters.AddWithValue("@payload", payload); outbox.Parameters.AddWithValue("@time", DateTime.UtcNow);
        outbox.ExecuteNonQuery();

        using var audit = connection.CreateCommand();
        audit.Transaction = transaction;
        audit.CommandText = "INSERT INTO dbo.TenantAuditLog(OccurredUtc,ActorId,ActorName,Action,EntityType,EntityId,Details) VALUES(@time,@actor,@name,@action,@type,@entity,@details);";
        audit.Parameters.AddWithValue("@time", DateTime.UtcNow); audit.Parameters.AddWithValue("@actor", _actorId);
        audit.Parameters.AddWithValue("@name", _actorName); audit.Parameters.AddWithValue("@action", operation); audit.Parameters.AddWithValue("@type", entityType);
        audit.Parameters.AddWithValue("@entity", entityId); audit.Parameters.AddWithValue("@details", $"Local {operation.ToLowerInvariant()} queued for incremental sync.");
        audit.ExecuteNonQuery();
    }

    private void AddBusinessAudit(SqlConnection connection, SqlTransaction transaction, string action, string entityId, string details)
    {
        using var audit = connection.CreateCommand();
        audit.Transaction = transaction;
        audit.CommandText = "INSERT INTO dbo.TenantAuditLog(OccurredUtc,ActorId,ActorName,Action,EntityType,EntityId,Details) VALUES(@time,@actor,@name,@action,'Promotions',@entity,@details);";
        audit.Parameters.AddWithValue("@time", DateTime.UtcNow); audit.Parameters.AddWithValue("@actor", _actorId);
        audit.Parameters.AddWithValue("@name", _actorName); audit.Parameters.AddWithValue("@action", action);
        audit.Parameters.AddWithValue("@entity", entityId); audit.Parameters.AddWithValue("@details", details);
        audit.ExecuteNonQuery();
    }

    private ObservableCollection<T> ReadCollectionWithSnapshot<T>(SqlDataReader reader, out Dictionary<string, StoredEntity> snapshot)
    {
        var records = new ObservableCollection<T>();
        snapshot = new Dictionary<string, StoredEntity>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var id = reader.GetString(0);
            var payload = reader.GetString(1);
            var version = reader.GetInt64(2);
            snapshot[id] = new StoredEntity(payload, version, false);
            var item = JsonSerializer.Deserialize<T>(payload, _jsonOptions);
            if (item is not null) records.Add(item);
        }
        return records;
    }

    private ObservableCollection<T> ReadCollection<T>(SqlDataReader reader)
    {
        var records = new ObservableCollection<T>();
        while (reader.Read())
        {
            var item = JsonSerializer.Deserialize<T>(reader.GetString(0), _jsonOptions);
            if (item is not null) records.Add(item);
        }
        return records;
    }

    private ObservableCollection<T> LoadCollection<T>(SqlConnection connection, string table, bool isDeleted = false)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT Payload FROM dbo.{table} WHERE IsDeleted=@deleted ORDER BY UpdatedUtc DESC;";
        command.Parameters.AddWithValue("@deleted", isDeleted);
        using var reader = command.ExecuteReader();
        return ReadCollection<T>(reader);
    }

    private SqlConnection Open() => SqlConnectionHelper.Open(_connectionString);

    private static long ReadRevision(SqlConnection connection, SqlTransaction? transaction = null, bool lockForUpdate = false)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT Value FROM dbo.TenantMetadata{(lockForUpdate ? " WITH (UPDLOCK,HOLDLOCK)" : string.Empty)} WHERE [Key]='DataRevision';";
        return long.TryParse(Convert.ToString(command.ExecuteScalar()), out var revision) ? revision : 0;
    }

    private static void WriteMetadata(SqlConnection connection, SqlTransaction transaction, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE dbo.TenantMetadata WITH (UPDLOCK) SET Value=@value WHERE [Key]=@key; IF @@ROWCOUNT=0 INSERT INTO dbo.TenantMetadata([Key],Value) VALUES(@key,@value);";
        command.Parameters.AddWithValue("@key", key); command.Parameters.AddWithValue("@value", value); command.ExecuteNonQuery();
    }
}

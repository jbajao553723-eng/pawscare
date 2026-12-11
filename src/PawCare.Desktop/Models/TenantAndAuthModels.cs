namespace PawCare.Desktop.Models;

public enum UserRole
{
    Receptionist,
    Manager,
    Veterinarian,
    Admin,
    SuperAdmin
}

public static class RoleAccessPolicy
{
    public static bool CanViewBusinessIntelligence(UserRole role) =>
        role is UserRole.Manager or UserRole.Admin;
}

[Flags]
public enum SubscriptionFeatures
{
    None = 0,
    Collection = 1,
    Clients = 2,
    Appointments = 4,
    Reminders = 8,
    Promotions = 16,
    Clinical = 32,
    Inventory = 64,
    Reports = 128,
    Branching = 256,
    Backup = 512,
    Satisfaction = 1024,
    IncrementalSync = 2048,
    All = Collection | Clients | Appointments | Reminders | Promotions | Clinical | Inventory | Reports | Branching | Backup | Satisfaction | IncrementalSync
}

public sealed class SubscriptionPlanRecord
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public SubscriptionFeatures Features { get; set; }
    public int MaxBranches { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public string Modules => Features.ToString();
    public string Status => IsActive ? "Active" : "Inactive";
}

public sealed record UserSession(
    UserRole Role,
    string Name,
    string Initials,
    string Title,
    string UserId = "",
    string TenantId = "",
    string TenantName = "",
    string BranchId = "",
    string BranchName = "");

public sealed class DataConcurrencyException(string message) : Exception(message);

public sealed class TenantRecord
{
    public string Id { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DatabasePath { get; set; } = string.Empty;
    public string SyncEndpoint { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public string SubscriptionPlanCode { get; set; } = "FULL";
    public string SubscriptionPlanName { get; set; } = "Full";
    public SubscriptionFeatures SubscriptionFeatures { get; set; } = SubscriptionFeatures.All;
    public int MaxBranches { get; set; } = 1;
    public string Status => IsActive ? "Active" : "Inactive";
}

public sealed class BranchRecord
{
    public string Id { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DatabasePath { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; }
    public string Status => IsActive ? "Active" : "Inactive";
}

public sealed class BranchDirectoryRecord
{
    public required TenantRecord Tenant { get; init; }
    public required BranchRecord Branch { get; init; }
    public string TenantId => Tenant.Id;
    public string Organization => $"{Tenant.Code} · {Tenant.Name}";
    public string Plan => Tenant.SubscriptionPlanName;
    public string Code => Branch.Code;
    public string Name => Branch.Name;
    public string DatabasePath => Branch.DatabasePath;
    public string Type => Branch.IsPrimary ? "Primary" : "Additional";
    public string Status => Branch.Status;
}

public sealed class StaffAccountRecord
{
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Initials { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public string TenantId { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public long Version { get; set; }
    public string RoleLabel => Role == UserRole.SuperAdmin ? "Super Admin" : Role.ToString();
    public string Status => IsActive ? "Active" : "Inactive";
}

public sealed class AuditLogRecord
{
    public long Id { get; set; }
    public DateTime OccurredUtc { get; set; }
    public string ActorUsername { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Occurred => OccurredUtc.ToLocalTime().ToString("MMM d, yyyy h:mm tt");
}

public sealed record SyncStatus(int PendingEvents, DateTime? LastIncrementalSyncUtc, DateTime? LastFullBackupUtc, string State)
{
    public string LastIncremental => LastIncrementalSyncUtc?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "Never";
    public string LastBackup => LastFullBackupUtc?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "Never";
}

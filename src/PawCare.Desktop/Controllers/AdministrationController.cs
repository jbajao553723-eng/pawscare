using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Controllers;

public sealed class AdministrationController(Func<MasterDatabase> getMaster, ClinicDataStore store)
{
    private MasterDatabase Master => getMaster();

    public TenantRecord GetTenant(string tenantId) => Master.GetTenant(tenantId);
    public IReadOnlyList<TenantRecord> GetTenants() => Master.GetTenants();
    public IReadOnlyList<BranchRecord> GetBranches(string tenantId) => Master.GetBranches(tenantId);
    public IReadOnlyList<SubscriptionPlanRecord> GetSubscriptionPlans() => Master.GetSubscriptionPlans();

    public IReadOnlyList<StaffAccountRecord> GetBranchStaff(string tenantId) =>
        Master.GetStaff(tenantId).Where(x => x.Role != UserRole.Admin && x.Role != UserRole.SuperAdmin).ToArray();

    public IReadOnlyList<StaffAccountRecord> GetBranchAdmins() =>
        Master.GetStaff(role: UserRole.Admin).ToArray();

    public IReadOnlyList<AuditLogRecord> GetAuditLogs(UserSession session) =>
        session.Role == UserRole.SuperAdmin
            ? Master.GetAuditLogs(limit: 500).ToArray()
            : store.GetAuditLogs(500).Concat(Master.GetAuditLogs(session.TenantId, 200)).OrderByDescending(x => x.OccurredUtc).ToArray();

    public void SaveBranchStaff(UserSession actor, StaffAccountRecord? existing, string username, string fullName, UserRole role, string password) =>
        Master.SaveBranchStaff(actor, existing, username, fullName, role, password);

    public void SaveBranchAdmin(UserSession actor, StaffAccountRecord? existing, string tenantId, string username, string fullName, string password) =>
        Master.SaveBranchAdmin(actor, existing, tenantId, username, fullName, password);

    public void SetAccountActive(UserSession actor, StaffAccountRecord account, bool isActive) =>
        Master.SetAccountActive(actor, account, isActive);

    public void SaveBranch(UserSession actor, BranchRecord? existing, string tenantId, string code, string name, bool isActive) =>
        Master.SaveBranch(actor, existing, tenantId, code, name, isActive);

    public void SaveTenant(UserSession actor, TenantRecord? existing, string code, string name, bool isActive, string planCode) =>
        Master.SaveTenant(actor, existing, code, name, isActive, planCode);

    public void SaveSubscriptionPlan(UserSession actor, SubscriptionPlanRecord? existing, string code, string name, SubscriptionFeatures features, int maxBranches, bool isActive) =>
        Master.SaveSubscriptionPlan(actor, existing, code, name, features, maxBranches, isActive);
}

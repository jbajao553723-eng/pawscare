using PawCare.Desktop.Models;

namespace PawCare.Desktop.Controllers;

public sealed record NavigationEntry(string Page, string Label, string Icon, string? Section = null);

public sealed class NavigationController
{
    public IReadOnlyList<NavigationEntry> GetNavigationEntries(UserRole role, SubscriptionFeatures enabledFeatures)
    {
        IReadOnlyList<NavigationEntry> entries = role switch
        {
            UserRole.Receptionist =>
            [
                new("dashboard", "Dashboard", "dashboard", "OVERVIEW"),
                new("clients", "Client profiles", "clients", "CLIENT CARE"),
                new("appointments", "Appointments", "calendar", "CLIENT CARE"),
                new("billing", "Billing & payments", "billing", "CLIENT CARE"),
                new("inquiries", "Inquiries", "message", "COMMUNICATIONS"),
                new("feedback-intake", "Complaints & feedback", "feedback", "COMMUNICATIONS"),
                new("reminders", "Reminders & follow-ups", "reminder", "ENGAGEMENT"),
                new("promotions", "Promotional offers", "promotion", "ENGAGEMENT")
            ],
            UserRole.Manager =>
            [
                new("dashboard", "Dashboard", "dashboard", "OVERVIEW"),
                new("clients", "Client & patient directory", "clients", "OPERATIONS"),
                new("appointments", "Customer appointments", "calendar", "OPERATIONS"),
                new("billing", "Billing & payments", "billing", "OPERATIONS"),
                new("inventory", "Inventory & supplies", "inventory", "OPERATIONS"),
                new("inquiries", "Inquiry follow-ups", "message", "CLIENT EXPERIENCE"),
                new("reminders", "Reminders & follow-ups", "reminder", "CLIENT EXPERIENCE"),
                new("promotions", "Promotional oversight", "promotion", "CLIENT EXPERIENCE"),
                new("feedback", "Feedback & escalations", "feedback", "CLIENT EXPERIENCE"),
                new("satisfaction", "Client satisfaction", "heart", "CLIENT EXPERIENCE"),
                new("reports", "Business intelligence", "reports", "INSIGHTS"),
                new("audit", "Audit logs", "audit", "INSIGHTS")
            ],
            UserRole.Veterinarian =>
            [
                new("dashboard", "Clinical dashboard", "dashboard", "OVERVIEW"),
                new("clients", "Patient directory", "clients", "PATIENT CARE"),
                new("appointments", "Assigned visits", "calendar", "CLINICAL CARE"),
                new("consultations", "Consultations & treatment", "medical", "CLINICAL CARE"),
                new("medical-records", "Medical records", "records", "CLINICAL CARE"),
                new("inventory", "Stocks management", "inventory", "RESOURCES")
            ],
            UserRole.Admin =>
            [
                new("dashboard", "Branch dashboard", "dashboard", "OVERVIEW"),
                new("staff", "Staff & roles", "staff", "ACCESS CONTROL"),
                new("branches", "Branches", "organization", "ACCESS CONTROL"),
                new("clients", "Client profiles", "clients", "OPERATIONS"),
                new("appointments", "Appointments", "calendar", "OPERATIONS"),
                new("billing", "Billing & payments", "billing", "OPERATIONS"),
                new("inventory", "Inventory", "inventory", "OPERATIONS"),
                new("promotions", "Promotions", "promotion", "COMMUNICATIONS"),
                new("reminders", "Reminders & follow-ups", "reminder", "COMMUNICATIONS"),
                new("inquiries", "Inquiries", "message", "COMMUNICATIONS"),
                new("feedback", "Complaints & feedback", "feedback", "COMMUNICATIONS"),
                new("satisfaction", "Client satisfaction", "heart", "COMMUNICATIONS"),
                new("reports", "Business intelligence", "reports", "GOVERNANCE"),
                new("audit", "Audit logs", "audit", "GOVERNANCE"),
                new("sync", "Sync & backup", "sync", "GOVERNANCE")
            ],
            _ =>
            [
                new("dashboard", "Platform dashboard", "dashboard", "OVERVIEW"),
                new("organizations", "Organizations & branches", "organization", "TENANT MANAGEMENT"),
                new("subscriptions", "Subscriptions", "reports", "TENANT MANAGEMENT"),
                new("branch-admins", "Branch administrators", "staff", "ACCESS & GOVERNANCE"),
                new("audit", "Master audit logs", "audit", "ACCESS & GOVERNANCE"),
                new("sync", "Sync, backup & servers", "sync", "ACCESS & GOVERNANCE")
            ]
        };

        return entries.Where(x => IsPageIncluded(role, enabledFeatures, x.Page)).ToArray();
    }

    public bool IsPageIncluded(UserRole role, SubscriptionFeatures enabledFeatures, string page)
    {
        if (page == "reports" && !RoleAccessPolicy.CanViewBusinessIntelligence(role)) return false;
        var feature = role == UserRole.SuperAdmin ? SubscriptionFeatures.None : GetPageFeature(page);
        return feature == SubscriptionFeatures.None || enabledFeatures.HasFlag(feature);
    }

    public SubscriptionFeatures GetPageFeature(string page) => page switch
    {
        "clients" => SubscriptionFeatures.Clients,
        "appointments" or "billing" => SubscriptionFeatures.Appointments,
        "inquiries" or "feedback-intake" or "feedback" => SubscriptionFeatures.Collection,
        "satisfaction" => SubscriptionFeatures.Satisfaction,
        "reminders" => SubscriptionFeatures.Reminders,
        "promotions" => SubscriptionFeatures.Promotions,
        "consultations" or "medical-records" => SubscriptionFeatures.Clinical,
        "inventory" => SubscriptionFeatures.Inventory,
        "reports" => SubscriptionFeatures.Reports,
        "branches" => SubscriptionFeatures.Branching,
        "sync" => SubscriptionFeatures.Backup,
        "incremental-sync" => SubscriptionFeatures.IncrementalSync,
        _ => SubscriptionFeatures.None
    };

    public (string Section, string Title) GetPageMetadata(UserRole role, string page, string greeting, string firstName) => page switch
    {
        "dashboard" => ("OVERVIEW", $"{greeting}, {firstName}"),
        "clients" => ("CLIENT CARE", "Client profiles"),
        "appointments" => ("OPERATIONS", role == UserRole.Manager ? "Customer appointments" : "Appointments"),
        "billing" => ("OPERATIONS", "Billing & payments"),
        "inquiries" => ("CLIENT CARE", "Inquiries"),
        "feedback-intake" => ("CLIENT CARE", "Complaints & feedback"),
        "reminders" => ("CLIENT CARE", "Reminders & follow-ups"),
        "promotions" => role == UserRole.Admin ? ("COMMUNICATIONS", "Promotions & approvals") : ("ENGAGEMENT", "Promotional offers"),
        "satisfaction" => ("EXPERIENCE", "Client satisfaction"),
        "feedback" => ("EXPERIENCE", "Feedback & escalations"),
        "reports" => ("INSIGHTS", "Reports"),
        "consultations" => ("CLINICAL CARE", "Consultations & treatment"),
        "medical-records" => ("CLINICAL CARE", "Medical records"),
        "inventory" => ("RESOURCES", "Inventory"),
        "staff" => ("ACCESS CONTROL", "Staff & roles"),
        "branches" => ("ACCESS CONTROL", "Branches"),
        "organizations" => ("TENANT MANAGEMENT", "Organizations & branches"),
        "subscriptions" => ("TENANT MANAGEMENT", "Subscriptions"),
        "branch-admins" => ("ACCESS & GOVERNANCE", "Branch administrators"),
        "servers" => ("ACCESS & GOVERNANCE", "Sync, backup & servers"),
        "audit" => ("ACCESS & GOVERNANCE", role == UserRole.SuperAdmin ? "Master audit logs" : "Audit logs"),
        "sync" => ("ACCESS & GOVERNANCE", role == UserRole.SuperAdmin ? "Sync, backup & servers" : "Sync & backup"),
        _ => ("PAWCARE", "Dashboard")
    };
}

using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Controllers;

public sealed class BusinessIntelligenceController
{
    public bool CanAccess(UserRole role) => RoleAccessPolicy.CanViewBusinessIntelligence(role);

    public IReadOnlyList<BusinessIntelligenceChart> GetCharts(ClinicData data, SubscriptionFeatures enabledFeatures, DateTime asOfDate) =>
        BusinessIntelligenceService.Build(data, enabledFeatures.HasFlag(SubscriptionFeatures.Promotions), asOfDate);

    public IReadOnlyList<BusinessKpi> GetKpis(ClinicData data, SubscriptionFeatures enabledFeatures, DateTime asOfDate) =>
        BusinessIntelligenceService.BuildKpis(data, enabledFeatures.HasFlag(SubscriptionFeatures.Promotions), asOfDate);

    public ClientRetentionSummary GetClientRetention(ClinicData data, DateTime asOfDate) =>
        BusinessIntelligenceService.AnalyzeClientRetention(data, asOfDate);

    public BiDrillDownResult GetDrillDown(ClinicData data, string chartTitle, string sliceLabel, DateTime asOfDate) =>
        BusinessIntelligenceService.BuildDrillDown(data, chartTitle, sliceLabel, asOfDate);
}

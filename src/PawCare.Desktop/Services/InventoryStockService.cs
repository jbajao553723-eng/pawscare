using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public static class InventoryStockService
{
    public static string? ValidateConsultationStockUsage(
        InventoryRecord? selectedItem,
        int requestedQuantity,
        ConsultationRecord? existing = null,
        DateTime? today = null)
    {
        if (requestedQuantity < 0)
            return "Quantity used cannot be negative.";

        if (selectedItem is null)
            return requestedQuantity > 0
                ? "Choose an inventory item to deduct, or set Quantity used to 0."
                : null;

        if (requestedQuantity == 0)
            return null;

        var referenceDate = (today ?? DateTime.Today).Date;
        var sameAsPrior = existing is not null
            && !string.IsNullOrWhiteSpace(existing.UsedInventoryItemId)
            && string.Equals(existing.UsedInventoryItemId, selectedItem.Id, StringComparison.OrdinalIgnoreCase);
        var priorQuantity = sameAsPrior ? Math.Max(0, existing!.UsedInventoryQuantity) : 0;

        var isExpired = selectedItem.ExpiryDate.HasValue && selectedItem.ExpiryDate.Value.Date < referenceDate;
        if (isExpired && (!sameAsPrior || requestedQuantity > priorQuantity))
            return $"{selectedItem.ItemName} expired on {selectedItem.ExpiryDisplay} and cannot be deducted for patient use.";

        var available = selectedItem.Quantity + priorQuantity;
        if (requestedQuantity > available)
            return $"Only {available} {selectedItem.Unit} of {selectedItem.ItemName} available in stock.";

        return null;
    }

    public static void ApplyConsultationStockUsage(
        IList<InventoryRecord> inventory,
        ConsultationRecord consultation,
        InventoryRecord? selectedItem,
        int requestedQuantity,
        DateTime? utcNow = null)
    {
        var validationError = ValidateConsultationStockUsage(selectedItem, requestedQuantity, consultation);
        if (!string.IsNullOrWhiteSpace(validationError))
            throw new InvalidOperationException(validationError);

        var now = utcNow ?? DateTime.UtcNow;

        if (consultation.UsedInventoryQuantity > 0 && !string.IsNullOrWhiteSpace(consultation.UsedInventoryItemId))
        {
            var previousItem = inventory.FirstOrDefault(x =>
                string.Equals(x.Id, consultation.UsedInventoryItemId, StringComparison.OrdinalIgnoreCase));
            if (previousItem is not null)
            {
                previousItem.Quantity += consultation.UsedInventoryQuantity;
                previousItem.UpdatedUtc = now;
            }
        }

        if (selectedItem is not null && requestedQuantity > 0)
        {
            selectedItem.Quantity -= requestedQuantity;
            selectedItem.UpdatedUtc = now;
            consultation.UsedInventoryItemId = selectedItem.Id;
            consultation.UsedInventoryItemName = selectedItem.ItemName;
            consultation.UsedInventoryQuantity = requestedQuantity;
        }
        else
        {
            consultation.UsedInventoryItemId = string.Empty;
            consultation.UsedInventoryItemName = string.Empty;
            consultation.UsedInventoryQuantity = 0;
        }
    }
}

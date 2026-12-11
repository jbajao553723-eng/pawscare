using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Controllers;

public sealed record SaveOperationResult(bool Succeeded, string? ErrorTitle = null, string? ErrorMessage = null)
{
    public static SaveOperationResult Ok() => new(true);
    public static SaveOperationResult Fail(string title, string message) => new(false, title, message);
}

public sealed class ClinicRecordController(ClinicDataStore store)
{
    public ClinicData Data => store.Data;

    public string NextId(string prefix, int start, int count) => store.NextId(prefix, start, count);

    public SaveOperationResult PersistWithActivity(string activityIcon, string activityTitle, string activityDetail)
    {
        store.AddActivity(activityIcon, activityTitle, activityDetail);
        try
        {
            store.Save();
            return SaveOperationResult.Ok();
        }
        catch (DataConcurrencyException exception)
        {
            store.Reload();
            return SaveOperationResult.Fail("Concurrent update prevented", exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            store.Reload();
            return SaveOperationResult.Fail("Access denied", exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            store.Reload();
            return SaveOperationResult.Fail("Changes not saved", exception.Message);
        }
    }

    public void PropagateClientProfileChanges(ClientRecord updated, string? oldName, string? oldPet, string? oldPhone, string? oldEmail)
    {
        static bool SameText(string? left, string? right) =>
            string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

        foreach (var appointment in Data.Appointments.Where(x => x.ClientId == updated.Id || (SameText(x.ClientName, oldName) && SameText(x.PetName, oldPet))))
        {
            appointment.ClientId = updated.Id;
            appointment.ClientName = updated.ClientName;
            appointment.PetName = updated.PetName;
        }
        foreach (var inquiry in Data.Inquiries.Where(x => SameText(x.ClientName, oldName) && (string.IsNullOrWhiteSpace(x.PetName) || SameText(x.PetName, oldPet))))
        {
            inquiry.ClientName = updated.ClientName;
            if (!string.IsNullOrWhiteSpace(inquiry.PetName)) inquiry.PetName = updated.PetName;
            if (SameText(inquiry.Contact, oldEmail) && !string.IsNullOrWhiteSpace(updated.Email)) inquiry.Contact = updated.Email;
            else if (SameText(inquiry.Contact, oldPhone) && !string.IsNullOrWhiteSpace(updated.Phone)) inquiry.Contact = updated.Phone;
        }
        foreach (var reminder in Data.Reminders.Where(x => x.ClientId == updated.Id || (SameText(x.ClientName, oldName) && SameText(x.PetName, oldPet))))
        {
            reminder.ClientId = updated.Id;
            reminder.ClientName = updated.ClientName;
            reminder.PetName = updated.PetName;
        }
        foreach (var feedback in Data.Feedback.Where(x => SameText(x.ClientName, oldName) && SameText(x.PetName, oldPet)))
        {
            feedback.ClientName = updated.ClientName;
            feedback.PetName = updated.PetName;
            if (SameText(feedback.Contact, oldEmail) && !string.IsNullOrWhiteSpace(updated.Email)) feedback.Contact = updated.Email;
            else if (SameText(feedback.Contact, oldPhone) && !string.IsNullOrWhiteSpace(updated.Phone)) feedback.Contact = updated.Phone;
        }
        foreach (var consultation in Data.Consultations.Where(x => SameText(x.ClientName, oldName) && SameText(x.PetName, oldPet)))
        {
            consultation.ClientName = updated.ClientName;
            consultation.PetName = updated.PetName;
        }
        foreach (var bill in Data.Billing.Where(x => x.ClientId == updated.Id || (SameText(x.ClientName, oldName) && SameText(x.PetName, oldPet))))
        {
            bill.ClientId = updated.Id;
            bill.ClientName = updated.ClientName;
            bill.PetName = updated.PetName;
        }
    }

    public IReadOnlyList<AppointmentRecord> GetArchivedAppointments() => store.GetArchivedAppointments();
    public IReadOnlyList<PromotionRecord> GetArchivedPromotions() => store.GetArchivedPromotions();
    public IReadOnlyList<ReminderRecord> GetArchivedReminders() => store.GetArchivedReminders();
    public IReadOnlyList<BillingRecord> GetArchivedBilling() => store.GetArchivedBilling();

    public void ResetDemoData() => store.Reset();
}

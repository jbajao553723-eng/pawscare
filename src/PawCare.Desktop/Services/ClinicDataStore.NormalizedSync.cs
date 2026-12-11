using Microsoft.Data.SqlClient;

namespace PawCare.Desktop.Services;

public sealed partial class ClinicDataStore
{
    private void SyncNormalizedTables(SqlConnection connection, SqlTransaction transaction, Dictionary<string, CollectionSaveDiff>? diffs = null)
    {
        if (diffs is not null &&
            !diffs["Clients"].Changed &&
            !diffs["Inventory"].Changed &&
            !diffs["Promotions"].Changed &&
            !diffs["Appointments"].Changed &&
            !diffs["Consultations"].Changed &&
            !diffs["Billing"].Changed)
            return;

        static string TrimLen(string? value, int max)
        {
            var text = (value ?? string.Empty).Trim();
            return text.Length <= max ? text : text[..max];
        }

        static string MakeServiceId(string name)
        {
            var chars = name.Trim().ToUpperInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
            var slug = string.Join("-", new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
            if (string.IsNullOrWhiteSpace(slug)) slug = "GENERAL";
            return TrimLen("SVC-" + slug, 100);
        }

        bool ShouldUpsert(string table, string id) =>
            diffs is null || (diffs.TryGetValue(table, out var diff) && diff.UpsertedIds.Contains(id));

        IEnumerable<string> DeletedIdsFor(string table) =>
            diffs is not null && diffs.TryGetValue(table, out var diff) ? diff.DeletedIds : [];

        // 1. ClientProfiles & Patients (3NF split: Owner vs Pet)
        var clientIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clientByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var patientByClient = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var client in Data.Clients.Where(x => !string.IsNullOrWhiteSpace(x.Id)))
        {
            clientIds.Add(client.Id);
            if (!string.IsNullOrWhiteSpace(client.ClientName))
                clientByName.TryAdd(client.ClientName.Trim(), client.Id);
            var patientId = TrimLen(client.Id + "-PET", 120);
            patientByClient[client.Id] = patientId;

            if (!ShouldUpsert("Clients", client.Id)) continue;

            using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = """
                    UPDATE dbo.ClientProfiles SET ClientName=@name,Phone=@phone,Email=@email,Address=@addr,MarketingConsent=@consent,LastVisitDate=@last,IsDeleted=0 WHERE ClientId=@id;
                    IF @@ROWCOUNT=0 INSERT INTO dbo.ClientProfiles(ClientId,ClientName,Phone,Email,Address,MarketingConsent,LastVisitDate,IsDeleted) VALUES(@id,@name,@phone,@email,@addr,@consent,@last,0);
                    """;
                cmd.Parameters.AddWithValue("@id", TrimLen(client.Id, 100));
                cmd.Parameters.AddWithValue("@name", TrimLen(client.ClientName, 200));
                cmd.Parameters.AddWithValue("@phone", TrimLen(client.Phone, 60));
                cmd.Parameters.AddWithValue("@email", TrimLen(client.Email, 200));
                cmd.Parameters.AddWithValue("@addr", TrimLen(client.Address, 300));
                cmd.Parameters.AddWithValue("@consent", client.MarketingConsent);
                cmd.Parameters.AddWithValue("@last", (object?)client.LastVisit?.Date ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = """
                    UPDATE dbo.Patients SET ClientId=@cid,PetName=@pet,Species=@species,Breed=@breed,Sex=@sex,Birthday=@bday,IsDeleted=0 WHERE PatientId=@pid;
                    IF @@ROWCOUNT=0 INSERT INTO dbo.Patients(PatientId,ClientId,PetName,Species,Breed,Sex,Birthday,IsDeleted) VALUES(@pid,@cid,@pet,@species,@breed,@sex,@bday,0);
                    """;
                cmd.Parameters.AddWithValue("@pid", patientId);
                cmd.Parameters.AddWithValue("@cid", TrimLen(client.Id, 100));
                cmd.Parameters.AddWithValue("@pet", TrimLen(client.PetName, 150));
                cmd.Parameters.AddWithValue("@species", TrimLen(client.Species, 60));
                cmd.Parameters.AddWithValue("@breed", TrimLen(client.Breed, 120));
                cmd.Parameters.AddWithValue("@sex", TrimLen(client.Sex, 20));
                cmd.Parameters.AddWithValue("@bday", (object?)client.Birthday?.Date ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }
        foreach (var deletedId in DeletedIdsFor("Clients"))
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE dbo.Patients SET IsDeleted=1 WHERE ClientId=@id; UPDATE dbo.ClientProfiles SET IsDeleted=1 WHERE ClientId=@id;";
            cmd.Parameters.AddWithValue("@id", TrimLen(deletedId, 100));
            cmd.ExecuteNonQuery();
        }

        // 2. Services lookup table (3NF: eliminates repeated service names/prices)
        var serviceIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allServices = BillingWorkflowService.ServiceCatalog.Keys
            .Concat(Data.Appointments.Select(x => x.Service))
            .Concat(Data.Billing.Select(x => x.Service))
            .Select(x => (x ?? string.Empty).Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var syncServices = diffs is null || diffs["Appointments"].Changed || diffs["Billing"].Changed;
        foreach (var serviceName in allServices)
        {
            var serviceId = MakeServiceId(serviceName);
            serviceIds[serviceName] = serviceId;
            if (!syncServices) continue;
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                IF NOT EXISTS (SELECT 1 FROM dbo.Services WHERE ServiceId=@id OR ServiceName=@name)
                    INSERT INTO dbo.Services(ServiceId,ServiceName,DefaultPrice) VALUES(@id,@name,@price);
                """;
            cmd.Parameters.AddWithValue("@id", serviceId);
            cmd.Parameters.AddWithValue("@name", TrimLen(serviceName, 150));
            cmd.Parameters.AddWithValue("@price", BillingWorkflowService.DefaultPriceForService(serviceName));
            cmd.ExecuteNonQuery();
        }

        // 3. InventoryItems
        var inventoryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Data.Inventory.Where(x => !string.IsNullOrWhiteSpace(x.Id)))
        {
            inventoryIds.Add(item.Id);
            if (!ShouldUpsert("Inventory", item.Id)) continue;
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE dbo.InventoryItems SET ItemName=@name,Category=@cat,BatchNumber=@batch,ExpiryDate=@exp,Quantity=@qty,ReorderLevel=@reorder,Unit=@unit,UpdatedUtc=@upd,IsDeleted=0 WHERE ItemId=@id;
                IF @@ROWCOUNT=0 INSERT INTO dbo.InventoryItems(ItemId,ItemName,Category,BatchNumber,ExpiryDate,Quantity,ReorderLevel,Unit,UpdatedUtc,IsDeleted) VALUES(@id,@name,@cat,@batch,@exp,@qty,@reorder,@unit,@upd,0);
                """;
            cmd.Parameters.AddWithValue("@id", TrimLen(item.Id, 100));
            cmd.Parameters.AddWithValue("@name", TrimLen(item.ItemName, 200));
            cmd.Parameters.AddWithValue("@cat", TrimLen(item.Category, 80));
            cmd.Parameters.AddWithValue("@batch", TrimLen(item.BatchNumber, 100));
            cmd.Parameters.AddWithValue("@exp", (object?)item.ExpiryDate?.Date ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@qty", item.Quantity);
            cmd.Parameters.AddWithValue("@reorder", item.ReorderLevel);
            cmd.Parameters.AddWithValue("@unit", TrimLen(item.Unit, 40));
            cmd.Parameters.AddWithValue("@upd", item.UpdatedUtc);
            cmd.ExecuteNonQuery();
        }
        foreach (var deletedId in DeletedIdsFor("Inventory"))
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE dbo.InventoryItems SET IsDeleted=1 WHERE ItemId=@id;";
            cmd.Parameters.AddWithValue("@id", TrimLen(deletedId, 100));
            cmd.ExecuteNonQuery();
        }

        // 4. PromotionCampaigns
        var promoIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var promo in Data.Promotions.Where(x => !string.IsNullOrWhiteSpace(x.Id)))
        {
            promoIds.Add(promo.Id);
            if (!ShouldUpsert("Promotions", promo.Id)) continue;
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE dbo.PromotionCampaigns SET Code=@code,Name=@name,OfferValue=@offer,Audience=@aud,Channel=@ch,StartDate=@start,EndDate=@end,Approval=@app,Status=@st,Reach=@reach,Claims=@claims,IsDeleted=0 WHERE PromotionId=@id;
                IF @@ROWCOUNT=0 INSERT INTO dbo.PromotionCampaigns(PromotionId,Code,Name,OfferValue,Audience,Channel,StartDate,EndDate,Approval,Status,Reach,Claims,IsDeleted) VALUES(@id,@code,@name,@offer,@aud,@ch,@start,@end,@app,@st,@reach,@claims,0);
                """;
            cmd.Parameters.AddWithValue("@id", TrimLen(promo.Id, 100));
            cmd.Parameters.AddWithValue("@code", TrimLen(promo.Code, 60));
            cmd.Parameters.AddWithValue("@name", TrimLen(promo.Name, 200));
            cmd.Parameters.AddWithValue("@offer", TrimLen(promo.OfferValue, 100));
            cmd.Parameters.AddWithValue("@aud", TrimLen(promo.Audience, 150));
            cmd.Parameters.AddWithValue("@ch", TrimLen(promo.Channel, 60));
            cmd.Parameters.AddWithValue("@start", promo.StartDate.Date);
            cmd.Parameters.AddWithValue("@end", promo.EndDate.Date);
            cmd.Parameters.AddWithValue("@app", TrimLen(promo.Approval, 40));
            cmd.Parameters.AddWithValue("@st", TrimLen(promo.Status, 40));
            cmd.Parameters.AddWithValue("@reach", promo.Reach);
            cmd.Parameters.AddWithValue("@claims", promo.Claims);
            cmd.ExecuteNonQuery();
        }
        foreach (var deletedId in DeletedIdsFor("Promotions"))
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE dbo.PromotionCampaigns SET IsDeleted=1 WHERE PromotionId=@id;";
            cmd.Parameters.AddWithValue("@id", TrimLen(deletedId, 100));
            cmd.ExecuteNonQuery();
        }

        string? ResolveClientId(string? id, string? name)
        {
            if (!string.IsNullOrWhiteSpace(id) && clientIds.Contains(id.Trim())) return id.Trim();
            if (!string.IsNullOrWhiteSpace(name) && clientByName.TryGetValue(name.Trim(), out var resolved)) return resolved;
            return null;
        }

        // 5. AppointmentTransactions (with FKs -> ClientProfiles, Patients, Services)
        var appointmentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var appt in Data.Appointments.Where(x => !string.IsNullOrWhiteSpace(x.Id)))
        {
            appointmentIds.Add(appt.Id);
            if (!ShouldUpsert("Appointments", appt.Id)) continue;
            var cid = ResolveClientId(appt.ClientId, appt.ClientName);
            var pid = cid is not null && patientByClient.TryGetValue(cid, out var foundPid) ? foundPid : null;
            var sid = !string.IsNullOrWhiteSpace(appt.Service) && serviceIds.TryGetValue(appt.Service.Trim(), out var foundSid) ? foundSid : null;
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE dbo.AppointmentTransactions SET ClientId=@cid,PatientId=@pid,ServiceId=@sid,AppointmentDate=@dt,AppointmentTime=@tm,Veterinarian=@vet,Status=@st,Notes=@notes,IsDeleted=0 WHERE AppointmentId=@id;
                IF @@ROWCOUNT=0 INSERT INTO dbo.AppointmentTransactions(AppointmentId,ClientId,PatientId,ServiceId,AppointmentDate,AppointmentTime,Veterinarian,Status,Notes,IsDeleted) VALUES(@id,@cid,@pid,@sid,@dt,@tm,@vet,@st,@notes,0);
                """;
            cmd.Parameters.AddWithValue("@id", TrimLen(appt.Id, 100));
            cmd.Parameters.AddWithValue("@cid", (object?)cid ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@pid", (object?)pid ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@sid", (object?)sid ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@dt", appt.Date.Date);
            cmd.Parameters.AddWithValue("@tm", TrimLen(appt.Time, 20));
            cmd.Parameters.AddWithValue("@vet", TrimLen(appt.Veterinarian, 150));
            cmd.Parameters.AddWithValue("@st", TrimLen(appt.Status, 40));
            cmd.Parameters.AddWithValue("@notes", TrimLen(appt.Notes, 1000));
            cmd.ExecuteNonQuery();
        }
        foreach (var deletedId in DeletedIdsFor("Appointments"))
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE dbo.AppointmentTransactions SET IsDeleted=1 WHERE AppointmentId=@id;";
            cmd.Parameters.AddWithValue("@id", TrimLen(deletedId, 100));
            cmd.ExecuteNonQuery();
        }

        // 6. ConsultationRecords (with FKs -> AppointmentTransactions, InventoryItems)
        foreach (var consult in Data.Consultations.Where(x => !string.IsNullOrWhiteSpace(x.Id)))
        {
            if (!ShouldUpsert("Consultations", consult.Id)) continue;
            var aid = !string.IsNullOrWhiteSpace(consult.AppointmentId) && appointmentIds.Contains(consult.AppointmentId.Trim()) ? consult.AppointmentId.Trim() : null;
            var iid = !string.IsNullOrWhiteSpace(consult.UsedInventoryItemId) && inventoryIds.Contains(consult.UsedInventoryItemId.Trim()) ? consult.UsedInventoryItemId.Trim() : null;
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE dbo.ConsultationRecords SET AppointmentId=@aid,UsedInventoryItemId=@iid,ConsultationDate=@dt,Veterinarian=@vet,ChiefComplaint=@cc,Assessment=@assess,TreatmentPlan=@plan,UsedInventoryQuantity=@qty,Status=@st,IsDeleted=0 WHERE ConsultationId=@id;
                IF @@ROWCOUNT=0 INSERT INTO dbo.ConsultationRecords(ConsultationId,AppointmentId,UsedInventoryItemId,ConsultationDate,Veterinarian,ChiefComplaint,Assessment,TreatmentPlan,UsedInventoryQuantity,Status,IsDeleted) VALUES(@id,@aid,@iid,@dt,@vet,@cc,@assess,@plan,@qty,@st,0);
                """;
            cmd.Parameters.AddWithValue("@id", TrimLen(consult.Id, 100));
            cmd.Parameters.AddWithValue("@aid", (object?)aid ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@iid", (object?)iid ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@dt", consult.Date.Date);
            cmd.Parameters.AddWithValue("@vet", TrimLen(consult.Veterinarian, 150));
            cmd.Parameters.AddWithValue("@cc", TrimLen(consult.ChiefComplaint, 500));
            cmd.Parameters.AddWithValue("@assess", TrimLen(consult.Assessment, 1000));
            cmd.Parameters.AddWithValue("@plan", TrimLen(consult.TreatmentPlan, 1000));
            cmd.Parameters.AddWithValue("@qty", consult.UsedInventoryQuantity);
            cmd.Parameters.AddWithValue("@st", TrimLen(consult.Status, 40));
            cmd.ExecuteNonQuery();
        }
        foreach (var deletedId in DeletedIdsFor("Consultations"))
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE dbo.ConsultationRecords SET IsDeleted=1 WHERE ConsultationId=@id;";
            cmd.Parameters.AddWithValue("@id", TrimLen(deletedId, 100));
            cmd.ExecuteNonQuery();
        }

        // 7. BillingTransactions & PromotionRedemptions (with FKs -> Clients, Patients, Appointments, Services, Promotions)
        if (diffs is null || diffs["Billing"].Changed)
        {
            var activePromoBillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var bill in Data.Billing.Where(x => !string.IsNullOrWhiteSpace(x.Id)))
            {
                var prId = !string.IsNullOrWhiteSpace(bill.PromotionId) && promoIds.Contains(bill.PromotionId.Trim()) ? bill.PromotionId.Trim() : null;
                if (prId is not null && bill.PaymentStatus is "Paid" or "Partial")
                    activePromoBillIds.Add(bill.Id);

                if (!ShouldUpsert("Billing", bill.Id)) continue;

                var cid = ResolveClientId(bill.ClientId, bill.ClientName);
                var pid = cid is not null && patientByClient.TryGetValue(cid, out var foundPid) ? foundPid : null;
                var aid = !string.IsNullOrWhiteSpace(bill.AppointmentId) && appointmentIds.Contains(bill.AppointmentId.Trim()) ? bill.AppointmentId.Trim() : null;
                var sid = !string.IsNullOrWhiteSpace(bill.Service) && serviceIds.TryGetValue(bill.Service.Trim(), out var foundSid) ? foundSid : null;

                using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = """
                        UPDATE dbo.BillingTransactions SET ClientId=@cid,PatientId=@pid,AppointmentId=@aid,ServiceId=@sid,PromotionId=@prid,BillingDate=@dt,SubtotalAmount=@sub,DiscountAmount=@disc,FinalAmount=@fin,PaymentMethod=@meth,PaymentStatus=@st,HandledBy=@by,Notes=@notes,IsDeleted=0 WHERE BillingId=@id;
                        IF @@ROWCOUNT=0 INSERT INTO dbo.BillingTransactions(BillingId,ClientId,PatientId,AppointmentId,ServiceId,PromotionId,BillingDate,SubtotalAmount,DiscountAmount,FinalAmount,PaymentMethod,PaymentStatus,HandledBy,Notes,IsDeleted) VALUES(@id,@cid,@pid,@aid,@sid,@prid,@dt,@sub,@disc,@fin,@meth,@st,@by,@notes,0);
                        """;
                    cmd.Parameters.AddWithValue("@id", TrimLen(bill.Id, 100));
                    cmd.Parameters.AddWithValue("@cid", (object?)cid ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@pid", (object?)pid ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@aid", (object?)aid ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@sid", (object?)sid ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@prid", (object?)prId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@dt", bill.Date.Date);
                    cmd.Parameters.AddWithValue("@sub", bill.SubtotalAmount);
                    cmd.Parameters.AddWithValue("@disc", bill.DiscountAmount);
                    cmd.Parameters.AddWithValue("@fin", bill.FinalAmount);
                    cmd.Parameters.AddWithValue("@meth", TrimLen(bill.PaymentMethod, 40));
                    cmd.Parameters.AddWithValue("@st", TrimLen(bill.PaymentStatus, 30));
                    cmd.Parameters.AddWithValue("@by", TrimLen(bill.HandledBy, 150));
                    cmd.Parameters.AddWithValue("@notes", TrimLen(bill.Notes, 1000));
                    cmd.ExecuteNonQuery();
                }

                if (prId is not null && bill.PaymentStatus is "Paid" or "Partial")
                {
                    var redemptionId = TrimLen("RED-" + bill.Id, 120);
                    using var rcmd = connection.CreateCommand();
                    rcmd.Transaction = transaction;
                    rcmd.CommandText = """
                        UPDATE dbo.PromotionRedemptions SET PromotionId=@prid,ClientId=@cid,DiscountApplied=@disc,RedeemedUtc=@utc WHERE BillingId=@bid;
                        IF @@ROWCOUNT=0 INSERT INTO dbo.PromotionRedemptions(RedemptionId,PromotionId,ClientId,BillingId,DiscountApplied,RedeemedUtc) VALUES(@rid,@prid,@cid,@bid,@disc,@utc);
                        """;
                    rcmd.Parameters.AddWithValue("@rid", redemptionId);
                    rcmd.Parameters.AddWithValue("@prid", prId);
                    rcmd.Parameters.AddWithValue("@cid", (object?)cid ?? DBNull.Value);
                    rcmd.Parameters.AddWithValue("@bid", TrimLen(bill.Id, 100));
                    rcmd.Parameters.AddWithValue("@disc", bill.DiscountAmount);
                    rcmd.Parameters.AddWithValue("@utc", bill.CreatedUtc);
                    rcmd.ExecuteNonQuery();
                }
                else
                {
                    using var del = connection.CreateCommand();
                    del.Transaction = transaction;
                    del.CommandText = "DELETE FROM dbo.PromotionRedemptions WHERE BillingId=@bid;";
                    del.Parameters.AddWithValue("@bid", TrimLen(bill.Id, 100));
                    del.ExecuteNonQuery();
                }
            }

            foreach (var deletedId in DeletedIdsFor("Billing"))
            {
                using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "DELETE FROM dbo.PromotionRedemptions WHERE BillingId=@id; UPDATE dbo.BillingTransactions SET IsDeleted=1 WHERE BillingId=@id;";
                cmd.Parameters.AddWithValue("@id", TrimLen(deletedId, 100));
                cmd.ExecuteNonQuery();
            }

            // Full-sync cleanup of stale redemption rows for voided/unlinked bills
            if (diffs is null)
            {
                using var clean = connection.CreateCommand();
                clean.Transaction = transaction;
                clean.CommandText = "SELECT BillingId FROM dbo.PromotionRedemptions;";
                var staleBillIds = new List<string>();
                using (var reader = clean.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var bid = reader.GetString(0);
                        if (!activePromoBillIds.Contains(bid)) staleBillIds.Add(bid);
                    }
                }
                foreach (var stale in staleBillIds)
                {
                    using var del = connection.CreateCommand();
                    del.Transaction = transaction;
                    del.CommandText = "DELETE FROM dbo.PromotionRedemptions WHERE BillingId=@bid;";
                    del.Parameters.AddWithValue("@bid", stale);
                    del.ExecuteNonQuery();
                }
            }
        }
    }
}

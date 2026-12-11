using System.Data;
using Microsoft.Data.SqlClient;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed record LoginRouteRecord(string Username, string ServerName, string TenantId);

public sealed class LoginRouteDirectory(DatabasePaths paths)
{
    private readonly string _directoryDatabase = DatabasePaths.ConfiguredDirectoryDatabase();
    private readonly string _connectionString =
        paths.DatabaseConnectionString(DatabasePaths.ConfiguredDirectoryDatabase());

    public bool CanSyncDirectory() =>
        !paths.DatabasePrefix.StartsWith("PawCareTest", StringComparison.OrdinalIgnoreCase);

    public LoginRouteRecord? Resolve(string username)
    {
        var normalized = username.Trim().ToUpperInvariant();
        if (normalized.Length == 0) return null;
        using var connection = SqlConnectionHelper.Open(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (2) route.Username, databaseRegistration.ServerName, route.TenantId
            FROM dbo.LoginRoutes route
            JOIN dbo.Companies company ON company.CompanyId=route.CompanyId
            JOIN dbo.CompanyDatabases databaseRegistration ON databaseRegistration.CompanyId=company.CompanyId
            WHERE route.NormalizedUsername=@username AND route.IsActive=1
              AND company.IsActive=1 AND databaseRegistration.IsActive=1
            ORDER BY databaseRegistration.CompanyDatabaseId;
            """;
        command.Parameters.AddWithValue("@username", normalized);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var result = new LoginRouteRecord(reader.GetString(0), reader.GetString(1), reader.GetString(2));
        if (reader.Read())
            throw new InvalidOperationException("This account has multiple active database routes. Ask the Super Admin to correct its company registration.");
        return result;
    }

    public void UpsertUserRoute(TenantRecord tenant, string username, string? previousUsername = null, bool isActive = true)
    {
        if (!CanSyncDirectory()) return;
        username = username.Trim();
        var normalized = username.ToUpperInvariant();
        if (normalized.Length == 0) return;

        if (!DirectoryTablesExist()) return;

        using var connection = new SqlConnection(_connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);

        var companyId = EnsureCompanyRegistered(connection, transaction, tenant);
        var previousNormalized = previousUsername?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(previousNormalized) && previousNormalized != normalized)
        {
            using var removeOld = connection.CreateCommand();
            removeOld.Transaction = transaction;
            removeOld.CommandText = "DELETE FROM dbo.LoginRoutes WHERE NormalizedUsername=@old;";
            removeOld.Parameters.AddWithValue("@old", previousNormalized);
            removeOld.ExecuteNonQuery();
        }

        using var upsert = connection.CreateCommand();
        upsert.Transaction = transaction;
        upsert.CommandText = """
            UPDATE dbo.LoginRoutes WITH (UPDLOCK)
            SET CompanyId=@companyId, Username=@username, TenantId=@tenantId, IsActive=@active
            WHERE NormalizedUsername=@normalized;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.LoginRoutes(CompanyId, Username, NormalizedUsername, TenantId, IsActive, CreatedAt)
                VALUES(@companyId, @username, @normalized, @tenantId, @active, SYSUTCDATETIME());
            """;
        upsert.Parameters.AddWithValue("@companyId", companyId);
        upsert.Parameters.AddWithValue("@username", username);
        upsert.Parameters.AddWithValue("@normalized", normalized);
        upsert.Parameters.AddWithValue("@tenantId", tenant.Id);
        upsert.Parameters.AddWithValue("@active", isActive);
        upsert.ExecuteNonQuery();

        transaction.Commit();
    }

    public void SetUserRouteActive(string username, bool isActive)
    {
        if (!CanSyncDirectory()) return;
        var normalized = username.Trim().ToUpperInvariant();
        if (normalized.Length == 0 || !DirectoryTablesExist()) return;

        using var connection = new SqlConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE dbo.LoginRoutes SET IsActive=@active WHERE NormalizedUsername=@normalized;";
        command.Parameters.AddWithValue("@active", isActive);
        command.Parameters.AddWithValue("@normalized", normalized);
        command.ExecuteNonQuery();
    }

    public void SyncTenantCompany(TenantRecord tenant)
    {
        if (!CanSyncDirectory() || !DirectoryTablesExist()) return;
        using var connection = new SqlConnection(_connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        EnsureCompanyRegistered(connection, transaction, tenant);
        transaction.Commit();
    }

    private bool DirectoryTablesExist()
    {
        try
        {
            using var serverConnection = new SqlConnection(paths.ServerConnectionString);
            serverConnection.Open();
            using var dbCheck = serverConnection.CreateCommand();
            dbCheck.CommandText = "SELECT CASE WHEN DB_ID(@name) IS NOT NULL THEN 1 ELSE 0 END;";
            dbCheck.Parameters.AddWithValue("@name", _directoryDatabase);
            if (Convert.ToInt32(dbCheck.ExecuteScalar()) != 1) return false;

            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var tableCheck = connection.CreateCommand();
            tableCheck.CommandText = """
                SELECT CASE
                    WHEN OBJECT_ID(N'dbo.Companies', N'U') IS NOT NULL
                     AND OBJECT_ID(N'dbo.CompanyDatabases', N'U') IS NOT NULL
                     AND OBJECT_ID(N'dbo.LoginRoutes', N'U') IS NOT NULL
                    THEN 1 ELSE 0 END;
                """;
            return Convert.ToInt32(tableCheck.ExecuteScalar()) == 1;
        }
        catch (SqlException)
        {
            return false;
        }
    }

    private int EnsureCompanyRegistered(SqlConnection connection, SqlTransaction transaction, TenantRecord tenant)
    {
        int companyId;
        using (var find = connection.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = "SELECT TOP (1) CompanyId FROM dbo.Companies WITH (UPDLOCK, HOLDLOCK) WHERE CompanyCode=@code;";
            find.Parameters.AddWithValue("@code", tenant.Code);
            var existing = find.ExecuteScalar();
            if (existing is not null)
            {
                companyId = Convert.ToInt32(existing);
                using var updateCompany = connection.CreateCommand();
                updateCompany.Transaction = transaction;
                updateCompany.CommandText = "UPDATE dbo.Companies SET CompanyName=@name, IsActive=@active WHERE CompanyId=@id;";
                updateCompany.Parameters.AddWithValue("@name", tenant.Name);
                updateCompany.Parameters.AddWithValue("@active", tenant.IsActive);
                updateCompany.Parameters.AddWithValue("@id", companyId);
                updateCompany.ExecuteNonQuery();
            }
            else
            {
                using var insertCompany = connection.CreateCommand();
                insertCompany.Transaction = transaction;
                insertCompany.CommandText = """
                    INSERT INTO dbo.Companies(CompanyCode, CompanyName, IsActive, CreatedAt)
                    OUTPUT INSERTED.CompanyId
                    VALUES(@code, @name, @active, SYSUTCDATETIME());
                    """;
                insertCompany.Parameters.AddWithValue("@code", tenant.Code);
                insertCompany.Parameters.AddWithValue("@name", tenant.Name);
                insertCompany.Parameters.AddWithValue("@active", tenant.IsActive);
                companyId = Convert.ToInt32(insertCompany.ExecuteScalar());
            }
        }

        using var upsertDb = connection.CreateCommand();
        upsertDb.Transaction = transaction;
        upsertDb.CommandText = """
            IF EXISTS (SELECT 1 FROM dbo.CompanyDatabases WITH (UPDLOCK, HOLDLOCK) WHERE CompanyId=@companyId AND ServerName=@server AND IsActive=1)
            BEGIN
                UPDATE dbo.CompanyDatabases
                SET IsActive=@active
                WHERE CompanyId=@companyId AND ServerName=@server AND DatabaseName=@db;
            END
            ELSE
            BEGIN
                UPDATE dbo.CompanyDatabases WITH (UPDLOCK)
                SET IsActive=@active
                WHERE CompanyId=@companyId AND ServerName=@server AND DatabaseName=@db;
                IF @@ROWCOUNT = 0
                    INSERT INTO dbo.CompanyDatabases(CompanyId, ServerName, DatabaseName, CredentialKey, IsActive)
                    VALUES(@companyId, @server, @db, N'LocalWindows', @active);
            END
            """;
        upsertDb.Parameters.AddWithValue("@companyId", companyId);
        upsertDb.Parameters.AddWithValue("@server", paths.ServerName);
        upsertDb.Parameters.AddWithValue("@db", tenant.DatabasePath);
        upsertDb.Parameters.AddWithValue("@active", tenant.IsActive);
        upsertDb.ExecuteNonQuery();

        return companyId;
    }
}

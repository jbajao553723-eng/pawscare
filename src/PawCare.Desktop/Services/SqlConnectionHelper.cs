using Microsoft.Data.SqlClient;

namespace PawCare.Desktop.Services;

public static class SqlConnectionHelper
{
    public static bool IsLocalInstance(string? serverName)
    {
        if (string.IsNullOrWhiteSpace(serverName)) return true;
        var trimmed = serverName.Trim();
        return trimmed.Equals(".", StringComparison.Ordinal)
            || trimmed.StartsWith(@".\", StringComparison.Ordinal)
            || trimmed.Equals("(local)", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(@"(local)\", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(@"localhost\", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("localhost,", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("127.0.0.1", StringComparison.Ordinal)
            || trimmed.StartsWith(@"127.0.0.1\", StringComparison.Ordinal)
            || trimmed.StartsWith("127.0.0.1,", StringComparison.Ordinal);
    }

    public static SqlConnection Open(string connectionString)
    {
        for (var attempt = 1; ; attempt++)
        {
            var connection = new SqlConnection(connectionString);
            try
            {
                connection.Open();
                return connection;
            }
            catch (SqlException ex) when (attempt == 1 && IsTransientOpenError(ex))
            {
                try { SqlConnection.ClearPool(connection); } catch { }
                connection.Dispose();
                Thread.Sleep(250);
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }
    }

    private static bool IsTransientOpenError(SqlException ex) =>
        ex.Number is -2 or -1 or 64 or 233 or 258 or 10053 or 10054 or 10060;
}

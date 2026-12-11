using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;

namespace PawCare.Desktop.Services;

public sealed class CloudSqlSettings
{
    public bool Enabled { get; set; }
    public string ProviderName { get; set; } = "MonsterASP.NET SQL Server";
    public string ServerHost { get; set; } = string.Empty;
    public string DatabaseName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string ProtectedPassword { get; set; } = string.Empty;
    public bool UseWindowsAuth { get; set; }
    public bool Encrypt { get; set; } = true;
    public bool TrustServerCertificate { get; set; } = true;

    [JsonIgnore]
    public bool HasPassword => !string.IsNullOrWhiteSpace(ProtectedPassword);

    [JsonIgnore]
    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(ServerHost) &&
        !string.IsNullOrWhiteSpace(DatabaseName) &&
        (UseWindowsAuth || (!string.IsNullOrWhiteSpace(Username) && HasPassword));

    [JsonIgnore]
    public string DisplayTarget =>
        string.IsNullOrWhiteSpace(ServerHost) || string.IsNullOrWhiteSpace(DatabaseName)
            ? "Not configured"
            : $"{ServerHost} / {DatabaseName}";

    public string BuildConnectionString(string? overridePlainPassword = null)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = ServerHost.Trim(),
            InitialCatalog = DatabaseName.Trim(),
            Encrypt = Encrypt,
            TrustServerCertificate = TrustServerCertificate,
            ConnectTimeout = 20,
            ApplicationName = "PawCare Cloud Sync",
            Pooling = true
        };
        if (UseWindowsAuth)
        {
            builder.IntegratedSecurity = true;
        }
        else
        {
            builder.IntegratedSecurity = false;
            builder.UserID = Username.Trim();
            builder.Password = string.IsNullOrEmpty(overridePlainPassword)
                ? CloudSqlSettingsStore.GetDecryptedPassword(this)
                : overridePlainPassword;
        }
        return builder.ConnectionString;
    }
}

public sealed record CloudConnectionTestResult(bool Success, string Message);

public static class CloudSqlSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string DefaultSettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCare", "cloud-sql-settings.json");

    public static CloudSqlSettings Load(string? path = null)
    {
        var filePath = path ?? DefaultSettingsPath;
        if (!File.Exists(filePath)) return new CloudSqlSettings();
        try
        {
            return JsonSerializer.Deserialize<CloudSqlSettings>(File.ReadAllText(filePath), JsonOptions) ?? new CloudSqlSettings();
        }
        catch
        {
            return new CloudSqlSettings();
        }
    }

    public static void Save(CloudSqlSettings settings, string? newPlainPassword = null, string? path = null)
    {
        var filePath = path ?? DefaultSettingsPath;
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        settings.ProviderName = string.IsNullOrWhiteSpace(settings.ProviderName) ? "MonsterASP.NET SQL Server" : settings.ProviderName.Trim();
        settings.ServerHost = (settings.ServerHost ?? string.Empty).Trim();
        settings.DatabaseName = (settings.DatabaseName ?? string.Empty).Trim();
        settings.Username = (settings.Username ?? string.Empty).Trim();

        if (!string.IsNullOrWhiteSpace(newPlainPassword))
            settings.ProtectedPassword = ProtectSecret(newPlainPassword);

        var tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions), Encoding.UTF8);
        File.Move(tempPath, filePath, overwrite: true);
    }

    public static string GetDecryptedPassword(CloudSqlSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ProtectedPassword))
            return string.Empty;
        return UnprotectSecret(settings.ProtectedPassword);
    }

    public static CloudConnectionTestResult TestConnection(CloudSqlSettings settings, string? overridePlainPassword = null)
    {
        if (string.IsNullOrWhiteSpace(settings.ServerHost) || string.IsNullOrWhiteSpace(settings.DatabaseName))
            return new CloudConnectionTestResult(false, "Enter both the MonsterASP Server Hostname and Database Name first.");
        if (!settings.UseWindowsAuth && string.IsNullOrWhiteSpace(settings.Username))
            return new CloudConnectionTestResult(false, "Enter your MonsterASP SQL Username.");
        var effectivePassword = string.IsNullOrEmpty(overridePlainPassword) ? GetDecryptedPassword(settings) : overridePlainPassword;
        if (!settings.UseWindowsAuth && string.IsNullOrWhiteSpace(effectivePassword))
            return new CloudConnectionTestResult(false, "Enter your MonsterASP SQL Password.");

        try
        {
            using var connection = new SqlConnection(settings.BuildConnectionString(overridePlainPassword));
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandTimeout = 15;
            cmd.CommandText = "SELECT DB_NAME(), CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(100));";
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
                return new CloudConnectionTestResult(true, $"Connected to cloud database [{reader.GetString(0)}] on {settings.ServerHost} (SQL Server {reader.GetString(1)}).");
            return new CloudConnectionTestResult(true, $"Connected to {settings.ServerHost} / {settings.DatabaseName}.");
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            return new CloudConnectionTestResult(false, $"Connection failed: {ex.Message}");
        }
    }

    private static string ProtectSecret(string plainText)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var encrypted = Win32Dpapi.Protect(plainBytes);
        return Convert.ToBase64String(encrypted);
    }

    private static string UnprotectSecret(string base64Cipher)
    {
        var cipherBytes = Convert.FromBase64String(base64Cipher);
        var decrypted = Win32Dpapi.Unprotect(cipherBytes);
        return Encoding.UTF8.GetString(decrypted);
    }

    private static class Win32Dpapi
    {
        private const int CryptProtectUiForbidden = 0x1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DataBlob
        {
            public int CbData;
            public nint PbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(
            ref DataBlob pDataIn, string? szDataDescr, nint pOptionalEntropy,
            nint pvReserved, nint pPromptStruct, int dwFlags, out DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(
            ref DataBlob pDataIn, nint ppszDataDescr, nint pOptionalEntropy,
            nint pvReserved, nint pPromptStruct, int dwFlags, out DataBlob pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern nint LocalFree(nint hMem);

        public static byte[] Protect(byte[] plainBytes)
        {
            var input = new DataBlob { CbData = plainBytes.Length, PbData = Marshal.AllocHGlobal(plainBytes.Length) };
            try
            {
                Marshal.Copy(plainBytes, 0, input.PbData, plainBytes.Length);
                if (!CryptProtectData(ref input, "PawCare Cloud SQL", nint.Zero, nint.Zero, nint.Zero, CryptProtectUiForbidden, out var output))
                    throw new InvalidOperationException("Windows DPAPI could not encrypt the Cloud SQL password.");
                try
                {
                    var result = new byte[output.CbData];
                    Marshal.Copy(output.PbData, result, 0, output.CbData);
                    return result;
                }
                finally { LocalFree(output.PbData); }
            }
            finally { Marshal.FreeHGlobal(input.PbData); }
        }

        public static byte[] Unprotect(byte[] cipherBytes)
        {
            var input = new DataBlob { CbData = cipherBytes.Length, PbData = Marshal.AllocHGlobal(cipherBytes.Length) };
            try
            {
                Marshal.Copy(cipherBytes, 0, input.PbData, cipherBytes.Length);
                if (!CryptUnprotectData(ref input, nint.Zero, nint.Zero, nint.Zero, nint.Zero, CryptProtectUiForbidden, out var output))
                    throw new InvalidOperationException("Windows DPAPI could not decrypt the Cloud SQL password.");
                try
                {
                    var result = new byte[output.CbData];
                    Marshal.Copy(output.PbData, result, 0, output.CbData);
                    return result;
                }
                finally { LocalFree(output.PbData); }
            }
            finally { Marshal.FreeHGlobal(input.PbData); }
        }
    }
}

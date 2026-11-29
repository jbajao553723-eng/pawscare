using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Services;

public sealed class EmailSettings
{
    public bool Enabled { get; set; } = true;
    public string SmtpHost { get; set; } = "smtp.gmail.com";
    public int SmtpPort { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string SenderName { get; set; } = "PawCare Clinic";
    public string SenderEmail { get; set; } = string.Empty;
    public string ProtectedPassword { get; set; } = string.Empty;

    [JsonIgnore]
    public bool HasPassword => !string.IsNullOrWhiteSpace(ProtectedPassword);

    [JsonIgnore]
    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(SmtpHost) &&
        SmtpPort is > 0 and <= 65535 &&
        ClientEmailService.IsValidAddress(SenderEmail) &&
        HasPassword;
}

public sealed record EmailSendResult(bool Success, string Recipient, string? ErrorMessage = null);

public sealed record CampaignEmailFailure(string ClientName, string Email, string Error);

public sealed record CampaignEmailBatchResult(
    IReadOnlyList<string> SentClientIds,
    IReadOnlyList<CampaignEmailFailure> Failures);

public static class EmailSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string DefaultSettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCare", "email-settings.json");

    public static EmailSettings Load(string? path = null)
    {
        var filePath = path ?? DefaultSettingsPath;
        if (!File.Exists(filePath)) return new EmailSettings();
        try
        {
            return JsonSerializer.Deserialize<EmailSettings>(File.ReadAllText(filePath), JsonOptions) ?? new EmailSettings();
        }
        catch
        {
            return new EmailSettings();
        }
    }

    public static void Save(EmailSettings settings, string? newPlainPassword = null, string? path = null)
    {
        var filePath = path ?? DefaultSettingsPath;
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        settings.SmtpHost = (settings.SmtpHost ?? string.Empty).Trim();
        settings.SenderName = string.IsNullOrWhiteSpace(settings.SenderName) ? "PawCare Clinic" : settings.SenderName.Trim();
        settings.SenderEmail = (settings.SenderEmail ?? string.Empty).Trim();

        if (!string.IsNullOrWhiteSpace(newPlainPassword))
        {
            var normalized = NormalizeAppPassword(newPlainPassword);
            settings.ProtectedPassword = ProtectSecret(normalized);
        }

        var tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions), Encoding.UTF8);
        File.Move(tempPath, filePath, overwrite: true);
    }

    public static string GetDecryptedPassword(EmailSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ProtectedPassword))
            return string.Empty;
        return UnprotectSecret(settings.ProtectedPassword);
    }

    public static string NormalizeAppPassword(string password) =>
        new string((password ?? string.Empty).Where(ch => !char.IsWhiteSpace(ch)).ToArray());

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
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(
            ref DataBlob pDataIn,
            string? szDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(
            ref DataBlob pDataIn,
            IntPtr ppszDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DataBlob pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr hMem);

        public static byte[] Protect(byte[] data)
        {
            var input = ToBlob(data);
            var output = new DataBlob();
            try
            {
                if (!CryptProtectData(ref input, "PawCareEmailSecret", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
                    throw new InvalidOperationException($"Windows DPAPI encryption failed (error {Marshal.GetLastWin32Error()}).");
                return FromBlob(output);
            }
            finally
            {
                FreeHGlobal(input.pbData);
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }

        public static byte[] Unprotect(byte[] data)
        {
            var input = ToBlob(data);
            var output = new DataBlob();
            try
            {
                if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
                    throw new InvalidOperationException($"Windows DPAPI decryption failed (error {Marshal.GetLastWin32Error()}).");
                return FromBlob(output);
            }
            finally
            {
                FreeHGlobal(input.pbData);
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }

        private static DataBlob ToBlob(byte[] bytes)
        {
            var ptr = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            return new DataBlob { cbData = bytes.Length, pbData = ptr };
        }

        private static byte[] FromBlob(DataBlob blob)
        {
            var bytes = new byte[blob.cbData];
            Marshal.Copy(blob.pbData, bytes, 0, blob.cbData);
            return bytes;
        }

        private static void FreeHGlobal(IntPtr ptr)
        {
            if (ptr != IntPtr.Zero) Marshal.FreeHGlobal(ptr);
        }
    }
}

public static class EmailDeliveryService
{
    public static bool IsConfigured => EmailSettingsStore.Load().IsConfigured;

    public static async Task<EmailSendResult> SendAsync(
        ClientEmailDraft draft,
        EmailSettings? settings = null,
        string? plainPasswordOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (!ClientEmailService.IsValidAddress(draft.To))
            return new EmailSendResult(false, draft.To, "The recipient does not have a valid email address.");

        var active = settings ?? EmailSettingsStore.Load();
        var password = !string.IsNullOrWhiteSpace(plainPasswordOverride)
            ? EmailSettingsStore.NormalizeAppPassword(plainPasswordOverride)
            : EmailSettingsStore.GetDecryptedPassword(active);

        if (!active.Enabled)
            return new EmailSendResult(false, draft.To, "Automated SMTP email delivery is disabled in Email settings.");
        if (string.IsNullOrWhiteSpace(active.SmtpHost) || active.SmtpPort <= 0 || !ClientEmailService.IsValidAddress(active.SenderEmail) || string.IsNullOrWhiteSpace(password))
            return new EmailSendResult(false, draft.To, "SMTP sender settings or Gmail App Password are not configured.");

        try
        {
            using var client = CreateClient(active, password);
            using var message = BuildMessage(active, draft);
            await client.SendMailAsync(message, cancellationToken);
            return new EmailSendResult(true, draft.To.Trim());
        }
        catch (Exception exception) when (exception is SmtpException or InvalidOperationException or FormatException or OperationCanceledException)
        {
            return new EmailSendResult(false, draft.To.Trim(), FriendlyError(exception));
        }
    }

    public static async Task<CampaignEmailBatchResult> SendPromotionBatchAsync(
        PromotionRecord promotion,
        IReadOnlyList<ClientRecord> recipients,
        EmailSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        var active = settings ?? EmailSettingsStore.Load();
        var password = EmailSettingsStore.GetDecryptedPassword(active);
        if (!active.IsConfigured || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Automated SMTP email is not configured. Configure Gmail SMTP in Email settings first.");

        var sentIds = new List<string>();
        var failures = new List<CampaignEmailFailure>();

        using var client = CreateClient(active, password);
        for (var i = 0; i < recipients.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var recipient = recipients[i];
            try
            {
                var draft = ClientEmailService.PromotionOffer(recipient, promotion);
                using var message = BuildMessage(active, draft);
                await client.SendMailAsync(message, cancellationToken);
                sentIds.Add(recipient.Id);
            }
            catch (Exception exception) when (exception is SmtpException or InvalidOperationException or FormatException)
            {
                failures.Add(new CampaignEmailFailure(recipient.ClientName, recipient.Email, FriendlyError(exception)));
            }

            if (i + 1 < recipients.Count)
                await Task.Delay(250, cancellationToken);
        }

        return new CampaignEmailBatchResult(sentIds, failures);
    }

    public static Task<EmailSendResult> SendTestEmailAsync(
        string recipientEmail,
        EmailSettings settings,
        string? plainPasswordOverride = null,
        CancellationToken cancellationToken = default)
    {
        var draft = new ClientEmailDraft(
            recipientEmail.Trim(),
            "PawCare automated email test",
            $"""
            Hello,

            This is a test message confirming that PawCare Clinic's automated Gmail SMTP delivery is connected and working.

            Sender: {settings.SenderName} <{settings.SenderEmail}>
            Sent at: {DateTime.Now:MMMM d, yyyy h:mm tt}

            Warm regards,
            PawCare Clinic Management System
            """);
        return SendAsync(draft, settings, plainPasswordOverride, cancellationToken);
    }

    private static SmtpClient CreateClient(EmailSettings settings, string password) => new(settings.SmtpHost.Trim(), settings.SmtpPort)
    {
        EnableSsl = settings.UseSsl,
        DeliveryMethod = SmtpDeliveryMethod.Network,
        UseDefaultCredentials = false,
        Credentials = new NetworkCredential(settings.SenderEmail.Trim(), password),
        Timeout = 20_000
    };

    private static MailMessage BuildMessage(EmailSettings settings, ClientEmailDraft draft)
    {
        var senderName = string.IsNullOrWhiteSpace(settings.SenderName) ? "PawCare Clinic" : settings.SenderName.Trim();
        var message = new MailMessage
        {
            From = new MailAddress(settings.SenderEmail.Trim(), senderName, Encoding.UTF8),
            Subject = draft.Subject.Trim(),
            SubjectEncoding = Encoding.UTF8,
            Body = draft.Body.Trim(),
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        message.To.Add(new MailAddress(draft.To.Trim()));
        message.ReplyToList.Add(new MailAddress(settings.SenderEmail.Trim(), senderName, Encoding.UTF8));

        var htmlBody = BuildHtmlBody(senderName, draft.Subject.Trim(), draft.Body.Trim());
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(draft.Body.Trim(), Encoding.UTF8, MediaTypeNames.Text.Plain));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, MediaTypeNames.Text.Html));
        return message;
    }

    private static string BuildHtmlBody(string senderName, string subject, string plainBody)
    {
        var encodedTitle = WebUtility.HtmlEncode(subject);
        var encodedSender = WebUtility.HtmlEncode(senderName);
        var paragraphs = plainBody
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => $"<p style=\"margin:0 0 14px 0;line-height:1.6;color:#29302D;\">{WebUtility.HtmlEncode(p.Trim()).Replace("\n", "<br/>")}</p>");

        return $"""
            <!DOCTYPE html>
            <html>
            <body style="margin:0;padding:24px;background-color:#F6F7F4;font-family:'Segoe UI',Arial,sans-serif;">
              <div style="max-width:600px;margin:0 auto;background:#FFFFFF;border:1px solid #DFE6E2;border-radius:12px;overflow:hidden;">
                <div style="background:#31423B;padding:20px 24px;">
                  <div style="font-size:12px;letter-spacing:1px;text-transform:uppercase;color:#D4B87A;font-weight:600;">{encodedSender}</div>
                  <div style="font-size:18px;color:#FFFFFF;font-weight:600;margin-top:6px;">{encodedTitle}</div>
                </div>
                <div style="padding:24px;font-size:14px;">
                  {string.Join(Environment.NewLine, paragraphs)}
                </div>
                <div style="background:#FAFAF8;border-top:1px solid #EDF0ED;padding:14px 24px;font-size:11px;color:#6C776F;">
                  Sent automatically by {encodedSender} via PawCare Clinic Management System.
                </div>
              </div>
            </body>
            </html>
            """;
    }

    private static string FriendlyError(Exception exception)
    {
        if (exception is SmtpException smtp)
        {
            if (smtp.Message.Contains("5.7.8", StringComparison.OrdinalIgnoreCase) ||
                smtp.Message.Contains("Authentication", StringComparison.OrdinalIgnoreCase))
                return "Gmail rejected the email or App Password. Verify the Gmail address and 16-character App Password in Email settings.";
            return $"SMTP delivery failed ({smtp.StatusCode}): {smtp.Message}";
        }
        return exception.Message;
    }
}

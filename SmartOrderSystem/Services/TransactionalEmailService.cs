using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace SmartOrderSystem.Services;

public class TransactionalEmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<TransactionalEmailService> _logger;

    public TransactionalEmailService(IConfiguration config, ILogger<TransactionalEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task<bool> SendEmailAsync(string toEmail, string toName, string subject, string htmlContent, CancellationToken ct = default)
    {
        try
        {
            var host = _config["BrevoSmtp:Host"];
            var portStr = _config["BrevoSmtp:Port"];
            var username = _config["BrevoSmtp:Username"];
            var password = _config["BrevoSmtp:Password"];
            var senderEmail = _config["BrevoSmtp:SenderEmail"];
            var senderName = _config["BrevoSmtp:SenderName"] ?? "Capstone System";

            if (string.IsNullOrWhiteSpace(host) ||
                string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(senderEmail) ||
                !int.TryParse(portStr, out var port))
            {
                _logger.LogWarning("BrevoSmtp configuration is missing or invalid.");
                return false;
            }

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(string.IsNullOrWhiteSpace(toName) ? toEmail : toName, toEmail));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlContent }.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(host, port, SecureSocketOptions.StartTls, ct);
            await client.AuthenticateAsync(username, password, ct);
            await client.SendAsync(message, ct);
            await client.DisconnectAsync(true, ct);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send transactional email via Brevo to {ToEmail}", toEmail);
            return false;
        }
    }
}
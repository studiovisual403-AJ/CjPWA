namespace SmartOrderSystem.Services;

public interface IEmailService
{
    Task<bool> SendEmailAsync(string toEmail, string toName, string subject, string htmlContent, CancellationToken ct = default);
}
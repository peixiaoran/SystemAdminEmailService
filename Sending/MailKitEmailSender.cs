using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SystemAdminEmailService.Data;
using SystemAdminEmailService.Options;

namespace SystemAdminEmailService.Sending
{
    /// <summary>基于 MailKit 的 SMTP 发信实现</summary>
    public class MailKitEmailSender : IEmailSender
    {
        private readonly EmailSettings _settings;
        private readonly ILogger<MailKitEmailSender> _logger;

        public MailKitEmailSender(IOptions<EmailSettings> settings, ILogger<MailKitEmailSender> logger)
        {
            _settings = settings.Value;
            _logger = logger;
        }

        public async Task SendAsync(EmailOutboxRow row, CancellationToken cancellationToken)
        {
            var message = BuildMimeMessage(row);

            using var client = new SmtpClient { Timeout = _settings.Timeout };
            var secureSocketOptions = Enum.TryParse<SecureSocketOptions>(_settings.Security, true, out var parsed)
                ? parsed
                : SecureSocketOptions.Auto;

            await client.ConnectAsync(_settings.SmtpServer, _settings.Port, secureSocketOptions, cancellationToken);
            if (!string.IsNullOrWhiteSpace(_settings.UserName))
                await client.AuthenticateAsync(_settings.UserName, _settings.Password, cancellationToken);
            await client.SendAsync(new FormatOptions(), new SmtpSendRequest(message), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }

        private MimeMessage BuildMimeMessage(EmailOutboxRow row)
        {
            var to = SplitAddresses(row.ToAddress);
            if (to.Count == 0)
                throw new InvalidOperationException("收件人为空");

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_settings.DisplayName, _settings.From));
            foreach (var address in to)
                message.To.Add(MailboxAddress.Parse(address));
            foreach (var address in SplitAddresses(row.CcAddress))
                message.Cc.Add(MailboxAddress.Parse(address));
            foreach (var address in SplitAddresses(row.BccAddress))
                message.Bcc.Add(MailboxAddress.Parse(address));

            message.Subject = row.Subject ?? string.Empty;

            var bodyBuilder = new BodyBuilder
            {
                HtmlBody = row.IsHtml ? row.Body : null,
                TextBody = row.IsHtml ? null : row.Body
            };

            foreach (var path in SplitAddresses(row.Attachments))
            {
                if (File.Exists(path))
                    bodyBuilder.Attachments.Add(path);
                else
                    _logger.LogWarning("邮件 {EmailId} 的附件不存在，已跳过：{Path}", row.EmailId, path);
            }

            message.Body = bodyBuilder.ToMessageBody();
            return message;
        }

        private static List<string> SplitAddresses(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return [];

            return value
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        }
    }
}

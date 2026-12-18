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
        private readonly MinioAttachmentDownloader _attachmentDownloader;
        private readonly ILogger<MailKitEmailSender> _logger;

        public MailKitEmailSender(
            IOptions<EmailSettings> settings,
            MinioAttachmentDownloader attachmentDownloader,
            ILogger<MailKitEmailSender> logger)
        {
            _settings = settings.Value;
            _attachmentDownloader = attachmentDownloader;
            _logger = logger;
        }

        public async Task SendAsync(EmailOutboxRow row, CancellationToken cancellationToken)
        {
            var tempDir = Path.Combine(
                Path.GetTempPath(),
                "SystemAdminEmailService",
                $"{row.EmailId}_{Guid.NewGuid():N}");
            try
            {
                var message = await BuildMimeMessageAsync(row, tempDir, cancellationToken);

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
            finally
            {
                TryDeleteTempDir(tempDir, row.EmailId);
            }
        }

        private async Task<MimeMessage> BuildMimeMessageAsync(
            EmailOutboxRow row, string tempDir, CancellationToken cancellationToken)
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

            var attachments = SplitAddresses(row.Attachments);
            if (attachments.Count > 0)
            {
                Directory.CreateDirectory(tempDir);
                foreach (var attachmentPath in attachments)
                {
                    var objectName = attachmentPath.StartsWith("minio://", StringComparison.OrdinalIgnoreCase)
                        ? attachmentPath["minio://".Length..]
                        : attachmentPath;
                    objectName = objectName.TrimStart('/');
                    if (string.IsNullOrWhiteSpace(objectName))
                        continue;

                    var fileName = Path.GetFileName(objectName);
                    if (string.IsNullOrEmpty(fileName))
                        fileName = Guid.NewGuid().ToString("N");
                    var localFilePath = Path.Combine(tempDir, fileName);

                    try
                    {
                        await _attachmentDownloader.DownloadAsync(objectName, localFilePath, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException($"附件下载失败：{attachmentPath}", ex);
                    }

                    bodyBuilder.Attachments.Add(localFilePath);
                }
            }

            message.Body = bodyBuilder.ToMessageBody();
            return message;
        }

        private void TryDeleteTempDir(string tempDir, long emailId)
        {
            if (!Directory.Exists(tempDir))
                return;

            try
            {
                Directory.Delete(tempDir, true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "邮件 {EmailId} 临时附件目录清理失败：{TempDir}", emailId, tempDir);
            }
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

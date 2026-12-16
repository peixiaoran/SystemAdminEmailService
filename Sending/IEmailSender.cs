using SystemAdminEmailService.Data;

namespace SystemAdminEmailService.Sending
{
    /// <summary>邮件发送接口</summary>
    public interface IEmailSender
    {
        Task SendAsync(EmailOutboxRow row, CancellationToken cancellationToken);
    }
}

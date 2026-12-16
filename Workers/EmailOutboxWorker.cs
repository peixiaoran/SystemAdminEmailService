using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SystemAdminEmailService.Data;
using SystemAdminEmailService.Options;
using SystemAdminEmailService.Sending;

namespace SystemAdminEmailService.Workers
{
    /// <summary>轮询 EmailOutbox 并逐封发送的常驻后台服务</summary>
    public class EmailOutboxWorker : BackgroundService
    {
        private readonly EmailOutboxStore _store;
        private readonly IEmailSender _sender;
        private readonly EmailSenderOptions _options;
        private readonly ILogger<EmailOutboxWorker> _logger;

        public EmailOutboxWorker(
            EmailOutboxStore store,
            IEmailSender sender,
            IOptions<EmailSenderOptions> options,
            ILogger<EmailOutboxWorker> logger)
        {
            _store = store;
            _sender = sender;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("邮件发送服务已启动，轮询间隔 {Interval} 秒", _options.PollIntervalSeconds);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var now = DateTime.Now;
                    var recovered = await _store.RecoverExpiredAsync(now, stoppingToken);
                    if (recovered > 0)
                        _logger.LogWarning("回收超时未回写的发送中邮件 {Count} 封", recovered);

                    var minCreatedDate = DateTime.Today.AddDays(-_options.MaxSendAgeDays);
                    var leaseUntil = now.AddSeconds(_options.ProcessingTimeoutSeconds);
                    var rows = await _store.ClaimBatchAsync(_options.BatchSize, now, leaseUntil, minCreatedDate, stoppingToken);
                    if (rows.Count == 0)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(_options.PollIntervalSeconds), stoppingToken);
                        continue;
                    }

                    foreach (var row in rows)
                    {
                        if (stoppingToken.IsCancellationRequested)
                        {
                            await _store.ReleaseClaimAsync(row.EmailId, CancellationToken.None);
                            continue;
                        }
                        await ProcessOneAsync(row, stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "邮件发送轮询发生异常");
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(_options.PollIntervalSeconds), stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }

            _logger.LogInformation("邮件发送服务已停止");
        }

        private async Task ProcessOneAsync(EmailOutboxRow row, CancellationToken stoppingToken)
        {
            try
            {
                await _sender.SendAsync(row, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                await _store.ReleaseClaimAsync(row.EmailId, CancellationToken.None);
                return;
            }
            catch (Exception ex)
            {
                await HandleSendFailureAsync(row, ex);
                return;
            }

            try
            {
                await _store.MarkSentAsync(row.EmailId, DateTime.Now, CancellationToken.None);
                _logger.LogInformation("邮件 {EmailId} 发送成功，收件人 {To}", row.EmailId, row.ToAddress);
            }
            catch (Exception ex)
            {
                // 状态未回写时保持发送中，租约到期后会重新入队，按至少一次语义处理
                _logger.LogError(ex, "邮件 {EmailId} 已发送但状态回写失败", row.EmailId);
            }
        }

        private async Task HandleSendFailureAsync(EmailOutboxRow row, Exception exception)
        {
            var attempt = row.RetryCount + 1;
            DateTime? nextRetryDate = null;
            if (attempt <= _options.MaxRetryCount)
            {
                var delaySeconds = Math.Min(
                    _options.RetryBaseDelaySeconds * Math.Pow(2, Math.Min(attempt - 1, 30)),
                    _options.RetryMaxDelaySeconds);
                nextRetryDate = DateTime.Now.AddSeconds(delaySeconds);
            }

            try
            {
                await _store.MarkAttemptFailedAsync(
                    row.EmailId, exception.Message, nextRetryDate, CancellationToken.None);
            }
            catch (Exception updateException)
            {
                _logger.LogError(updateException, "邮件 {EmailId} 失败状态回写失败", row.EmailId);
            }

            if (nextRetryDate is null)
                _logger.LogError(exception, "邮件 {EmailId} 第 {Attempt} 次发送失败，已达重试上限", row.EmailId, attempt);
            else
                _logger.LogWarning(
                    exception,
                    "邮件 {EmailId} 第 {Attempt} 次发送失败，将于 {NextRetryDate:yyyy-MM-dd HH:mm:ss} 重试",
                    row.EmailId, attempt, nextRetryDate);
        }
    }
}

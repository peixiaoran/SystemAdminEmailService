namespace SystemAdminEmailService.Options
{
    /// <summary>邮件发送轮询与重试配置</summary>
    public class EmailSenderOptions
    {
        /// <summary>每轮抢占的最大邮件数</summary>
        public int BatchSize { get; set; } = 20;

        /// <summary>无待发送邮件时的轮询间隔（秒）</summary>
        public int PollIntervalSeconds { get; set; } = 5;

        /// <summary>发送失败后的最大重试次数，超过后置为终态失败</summary>
        public int MaxRetryCount { get; set; } = 5;

        /// <summary>首次重试等待时间（秒），之后按指数退避</summary>
        public int RetryBaseDelaySeconds { get; set; } = 60;

        /// <summary>重试等待时间上限（秒）</summary>
        public int RetryMaxDelaySeconds { get; set; } = 3600;

        /// <summary>
        /// 发送中租约时长（秒）。发送前占用 NextRetryDate 作为租约到期时间，
        /// 超时仍未回写视为进程异常退出并重新入队。
        /// </summary>
        public int ProcessingTimeoutSeconds { get; set; } = 300;

        /// <summary>只发送近 N 天内创建的邮件，起始时间从 N 天前当天的 0 点起算</summary>
        public int MaxSendAgeDays { get; set; } = 7;
    }
}

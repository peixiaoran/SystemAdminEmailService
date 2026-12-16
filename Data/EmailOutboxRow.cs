namespace SystemAdminEmailService.Data
{
    /// <summary>行状态为待发送/发送中的邮件数据</summary>
    public class EmailOutboxRow
    {
        public long EmailId { get; set; }

        public string ToAddress { get; set; } = string.Empty;

        public string? CcAddress { get; set; }

        public string? BccAddress { get; set; }

        public string Subject { get; set; } = string.Empty;

        public string? Body { get; set; }

        public bool IsHtml { get; set; }

        public string? Attachments { get; set; }

        public int RetryCount { get; set; }
    }
}

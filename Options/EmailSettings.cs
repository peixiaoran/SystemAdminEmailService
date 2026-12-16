namespace SystemAdminEmailService.Options
{
    /// <summary>SMTP 发信配置，节名与业务端保持一致</summary>
    public class EmailSettings
    {
        /// <summary>SMTP 服务器地址</summary>
        public string SmtpServer { get; set; } = string.Empty;

        /// <summary>SMTP 端口</summary>
        public int Port { get; set; } = 25;

        /// <summary>连接加密方式：None / Auto / StartTls / SslOnConnect</summary>
        public string Security { get; set; } = "Auto";

        /// <summary>发件账号；为空时匿名发送</summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>发件账号密码</summary>
        public string Password { get; set; } = string.Empty;

        /// <summary>发件人邮箱</summary>
        public string From { get; set; } = string.Empty;

        /// <summary>发件人显示名称；为空时只显示发件人地址</summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>发送超时（毫秒）</summary>
        public int Timeout { get; set; } = 10000;
    }
}

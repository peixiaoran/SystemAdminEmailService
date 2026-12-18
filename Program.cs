using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SystemAdminEmailService.Data;
using SystemAdminEmailService.Logging;
using SystemAdminEmailService.Options;
using SystemAdminEmailService.Sending;
using SystemAdminEmailService.Workers;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    // Windows 服务运行时当前目录是 System32，固定到程序目录以读取配置和写日志
    ContentRootPath = AppContext.BaseDirectory
});

builder.Services.AddWindowsService(options => options.ServiceName = "SystemAdminEmailService");

builder.Services.AddSerilogSetup(builder.Environment);

builder.Services.AddOptions<EmailSettings>()
    .Bind(builder.Configuration.GetSection("EmailSettings"))
    .Validate(s => !string.IsNullOrWhiteSpace(s.SmtpServer), "EmailSettings:SmtpServer 不能为空")
    .Validate(s => s.Port > 0 && s.Port <= 65535, "EmailSettings:Port 超出范围")
    .Validate(s => !string.IsNullOrWhiteSpace(s.From), "EmailSettings:From 不能为空")
    .Validate(s => s.Timeout > 0, "EmailSettings:Timeout 必须大于 0")
    .ValidateOnStart();

builder.Services.AddOptions<MinioSettings>()
    .Bind(builder.Configuration.GetSection("Minio"))
    .Validate(s => !string.IsNullOrWhiteSpace(s.Endpoint), "Minio:Endpoint 不能为空")
    .Validate(s => !string.IsNullOrWhiteSpace(s.AccessKey), "Minio:AccessKey 不能为空")
    .Validate(s => !string.IsNullOrWhiteSpace(s.SecretKey), "Minio:SecretKey 不能为空")
    .Validate(s => !string.IsNullOrWhiteSpace(s.DefaultBucket), "Minio:DefaultBucket 不能为空")
    .ValidateOnStart();

builder.Services.AddOptions<EmailSenderOptions>()
    .Bind(builder.Configuration.GetSection("EmailSender"))
    .Validate(o => o.BatchSize > 0, "EmailSender:BatchSize 必须大于 0")
    .Validate(o => o.PollIntervalSeconds > 0, "EmailSender:PollIntervalSeconds 必须大于 0")
    .Validate(o => o.MaxRetryCount >= 0, "EmailSender:MaxRetryCount 不能小于 0")
    .Validate(o => o.RetryBaseDelaySeconds > 0, "EmailSender:RetryBaseDelaySeconds 必须大于 0")
    .Validate(o => o.RetryMaxDelaySeconds >= o.RetryBaseDelaySeconds, "EmailSender:RetryMaxDelaySeconds 不能小于 RetryBaseDelaySeconds")
    .Validate(o => o.ProcessingTimeoutSeconds > 0, "EmailSender:ProcessingTimeoutSeconds 必须大于 0")
    .Validate(o => o.MaxSendAgeDays > 0, "EmailSender:MaxSendAgeDays 必须大于 0")
    .ValidateOnStart();

builder.Services.AddSingleton<EmailOutboxStore>();
builder.Services.AddSingleton<MinioAttachmentDownloader>();
builder.Services.AddSingleton<IEmailSender, MailKitEmailSender>();
builder.Services.AddHostedService<EmailOutboxWorker>();

var host = builder.Build();
await host.RunAsync();

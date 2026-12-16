using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Configuration;
using Serilog.Events;

namespace SystemAdminEmailService.Logging
{
    /// <summary>Serilog 日志注册扩展，日志目录结构与 WebApi 保持一致</summary>
    public static class SerilogSetup
    {
        /// <summary>Logs 目录下按日期分文件夹，文件夹内再按级别（info/warning/error）分文件</summary>
        public static IServiceCollection AddSerilogSetup(this IServiceCollection services, IHostEnvironment environment)
        {
            var logRoot = Path.Combine(environment.ContentRootPath, "Logs");

            services.AddSerilog((_, logger) => logger
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Map(_ => DateTime.Now.ToString("yyyyMMdd"), (dateFolder, wt) =>
                {
                    var dayRoot = Path.Combine(logRoot, dateFolder);
                    wt.LevelFile(dayRoot, "info", e => e.Level == LogEventLevel.Information);
                    wt.LevelFile(dayRoot, "warning", e => e.Level == LogEventLevel.Warning);
                    wt.LevelFile(dayRoot, "error", e => e.Level >= LogEventLevel.Error);
                }));

            return services;
        }

        private static void LevelFile(
            this LoggerSinkConfiguration sink,
            string dayRoot,
            string name,
            Func<LogEvent, bool> filter)
        {
            sink.Logger(lc => lc
                .Filter.ByIncludingOnly(filter)
                .WriteTo.File(Path.Combine(dayRoot, $"{name}.log")));
        }
    }
}

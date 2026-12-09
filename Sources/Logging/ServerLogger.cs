using System;
using System.IO;
using Serilog;
using Serilog.Events;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.DatabaseManager;

namespace TuTien2D_Server.Logging
{
    public class ServerLogger : IServerLogger
    {
        private readonly ILogger _logger;

        public ServerLogger()
        {
            var logDir = ServerUtils.ProjectDir("logging");
            Directory.CreateDirectory(logDir);
            _logger = new LoggerConfiguration()
                .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss}] {Message:lj}{NewLine}{Exception}")
                .WriteTo.File(Path.Combine(logDir, "log-.txt"), LogEventLevel.Warning, rollingInterval: RollingInterval.Day)
                .CreateLogger();
        }

        public void Debug(string message)
        {
            if (Manager.gI() != null && Manager.gI().IsDebug)
                _logger.Information($"DEBUG ==> {message}");
        }

        public void Print(string message)
        {
            _logger.Information($"==> {message}");
        }

        public void Info(string info)
        {
            _logger.Information(info);
        }

        public void Warning(string message, Exception exception = null)
        {
            _logger.Warning(exception, message);
        }

        public void Error(string message, Exception exception)
        {
            _logger.Error(exception, message);
        }

        public void Error(string message)
        {
            _logger.Error(message);
        }
    }
}

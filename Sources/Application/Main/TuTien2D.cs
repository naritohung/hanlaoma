using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.Logging;

namespace TuTien2D_Server.Application.Main
{
    public class TuTien2D
    {
        private static bool keepRunning = true;

        static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            IServerLogger logger = new ServerLogger();

            var configDir = ServerUtils.ProjectDir("");
            var configBuilder = new ConfigurationBuilder()
                .SetBasePath(configDir)
                .AddJsonFile("config.json", optional: false, reloadOnChange: true);
            var configurationRoot = configBuilder.Build();

            DatabaseManager.Manager.CreateManager(configurationRoot);
            Server.Gi().StartServer(true, logger, configurationRoot, false);

            bool noPanel = args != null && args.Any(a => a.Equals("--no-panel", StringComparison.OrdinalIgnoreCase));
            if (!noPanel)
            {
                LaunchAdminPanelIfNeeded(logger);
            }

            logger.Print("Admin Panel (WinForms Local Named Pipe ONLY — không mở web) đã tích hợp tự chạy cùng Server.");
            logger.Print("Lệnh Console: online | save | baotri <phút> | kickchar | panel | shutdown");

            Console.CancelKeyPress += delegate (object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                keepRunning = false;
                Server.Gi().StopServer();
            };

            while (keepRunning && Server.Gi().IsRunning)
            {
                var line = Console.ReadLine();
                if (line == null)
                {
                    System.Threading.Thread.Sleep(500);
                    continue;
                }

                var cmd = line.Trim();
                if (string.IsNullOrEmpty(cmd)) continue;

                if (cmd.StartsWith("baotri", StringComparison.OrdinalIgnoreCase))
                {
                    int mins = 5;
                    int.TryParse(cmd.Substring(6).Trim(), out mins);
                    if (mins <= 0) mins = 5;
                    if (Maintenance.Gi().IsStart)
                        logger.Print($"Server is Maintained, time Left: {Maintenance.Gi().TimeCount} minutes...");
                    else
                    {
                        Maintenance.Gi().Start(mins);
                        logger.Print($"Server will be under Maintenance Later: {mins} minutes...");
                    }
                }
                else if (cmd.Equals("online", StringComparison.OrdinalIgnoreCase))
                {
                    var names = ClientManager.Gi().Characters.Values.Select(c => $"{c.Name}({c.MapId}:K{c.ZoneId})").ToArray();
                    logger.Print($"Online: {ClientManager.Gi().CurrentPlayers} players / {ClientManager.Gi().Sessions.Count} sessions -> [{string.Join(", ", names)}]");
                }
                else if (cmd.Equals("save", StringComparison.OrdinalIgnoreCase))
                {
                    ClientManager.Gi().SaveAllCharacters(forceAll: true);
                    logger.Print("Saved all online characters to MySQL `tutien2d`!");
                }
                else if (cmd.Equals("panel", StringComparison.OrdinalIgnoreCase))
                {
                    LaunchAdminPanelIfNeeded(logger);
                }
                else if (cmd.Equals("kickchar", StringComparison.OrdinalIgnoreCase))
                {
                    ClientManager.Gi().ClearSessionNull();
                    logger.Print("Cleared all sessions.");
                }
                else if (cmd.Equals("shutdown", StringComparison.OrdinalIgnoreCase))
                {
                    logger.Print("Server stopping...");
                    Server.Gi().StopServer();
                    break;
                }
                else
                {
                    Console.WriteLine("Not Found Action... (online | save | baotri <phut> | panel | kickchar | shutdown)");
                }
            }

            if (Server.Gi().IsRunning)
            {
                logger.Print("Server stopping...");
                Server.Gi().StopServer();
            }
        }

        private static void LaunchAdminPanelIfNeeded(IServerLogger logger)
        {
            try
            {
                if (Process.GetProcessesByName("TuTien2D.Panel").Length > 0) return;

                var root = ServerUtils.ProjectDir("");
                var candidates = new[]
                {
                    Path.Combine(root, "TuTien2D.Panel", "bin", "Release", "net8.0-windows", "TuTien2D.Panel.exe"),
                    Path.Combine(root, "TuTien2D.Panel", "bin", "Debug", "net8.0-windows", "TuTien2D.Panel.exe")
                };
                var panelExe = candidates.FirstOrDefault(File.Exists);
                if (panelExe != null)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = panelExe,
                        WorkingDirectory = root,
                        UseShellExecute = true
                    });
                    logger.Print("Đã tự động mở MANAGER TUTIEN2D (WinForms Panel).");
                }
            }
            catch (Exception ex)
            {
                logger.Print($"[WARN] Không thể tự mở Admin Panel: {ex.Message}");
            }
        }
    }
}

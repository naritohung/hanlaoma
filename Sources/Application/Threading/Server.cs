using System;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TuTien2D_Server.Application.Handlers.Client;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Logging;

namespace TuTien2D_Server.Application.Threading
{
    /// <summary>
    /// Lõi máy chủ HTTP + WebSocket Gateway + World Tick + AutoSave (giống Server.cs trong KHACHHANGVIP).
    /// </summary>
    public class Server
    {
        private static Server Instance;
        public static Server Gi() => Instance ??= new Server();

        public bool IsRunning { get; set; }
        public bool IsSaving { get; set; }
        public long StartServerTime { get; set; }
        public IServerLogger Logger { get; set; }
        public IConfiguration Config { get; set; }
        public BXHRunTime BangXepHang { get; private set; }
        public BossRunTime BossRun { get; private set; }

        private DatabaseManager.InitData _initData;
        private AdminPipeEndpoint _adminPipe;
        private WebApplication _webApp;
        private CancellationTokenSource _cts;
        private Thread _worldThread;
        private Thread _autoSaveThread;

        public void StartServer(bool running, IServerLogger logger, IConfiguration config, bool isRestart)
        {
            Logger = logger;
            Config = config;
            IsRunning = running;
            StartServerTime = ServerUtils.CurrentTimeMillis();
            if (!IsRunning) return;

            _cts = new CancellationTokenSource();
            _initData = new DatabaseManager.InitData();
            UserDB.ResetAllOnline();
            MapManager.Gi().InitMaps();
            SectManager.Gi().LoadAll();
            Handlers.Character.ChienBangHandler.Init();
            BangXepHang = new BXHRunTime();
            BangXepHang.Start();
            BossRun = new BossRunTime();
            BossRun.StartBossRunTime();
            _adminPipe = new AdminPipeEndpoint();
            _adminPipe.Start();

            StartWebHost();
            StartRuntimeLoops();

            var cfg = DatabaseManager.Manager.gI();
            Logger.Print($"Loading Database Successful (`{cfg.MySqlDBAccount}` @ {cfg.MySqlHost}:{cfg.MySqlPort})");
            Logger.Print($"Server `{cfg.ServerName}` Started! Open Browser: http://127.0.0.1:{cfg.ServerPort}/");
            Logger.Print($"WebSocket Gateway PROTOCOL {cfg.ProtocolVersion} listening on ws://127.0.0.1:{cfg.ServerPort}/");
        }

        private void StartWebHost()
        {
            var cfg = DatabaseManager.Manager.gI();
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.Services.AddResponseCompression(opts =>
            {
                opts.EnableForHttps = true;
                opts.Providers.Add<BrotliCompressionProvider>();
                opts.Providers.Add<GzipCompressionProvider>();
                opts.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[]
                {
                    "application/javascript",
                    "application/javascript; charset=utf-8",
                    "text/javascript",
                    "application/json",
                    "application/manifest+json",
                    "image/svg+xml"
                });
            });
            builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
            builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

            builder.WebHost.ConfigureKestrel(opts =>
            {
                var ip = cfg.ServerHost == "0.0.0.0" ? IPAddress.Any : IPAddress.Parse(cfg.ServerHost);
                opts.Listen(ip, cfg.ServerPort);
            });

            _webApp = builder.Build();
            _webApp.UseResponseCompression();
            _webApp.UseWebSockets(new WebSocketOptions
            {
                KeepAliveInterval = TimeSpan.FromSeconds(25)
            });

            _webApp.Run(async ctx =>
            {
                if (ctx.WebSockets.IsWebSocketRequest)
                {
                    var ip = AuthHttpController.GetClientIp(ctx);
                    if (!cfg.WhitelistedIps.Contains(ip) && ClientManager.Gi().GetSessionCountByIp(ip) >= cfg.MaxSessionPerIp)
                    {
                        ctx.Response.StatusCode = 429;
                        return;
                    }
                    var ws = await ctx.WebSockets.AcceptWebSocketAsync();
                    var session = new Session_ME(ws, ip);
                    ClientManager.Gi().AddSession(session);
                    await session.ReceiveLoopAsync(_cts.Token);
                    return;
                }

                await AuthHttpController.HandleHttpAsync(ctx);
            });

            _webApp.StartAsync(_cts.Token).GetAwaiter().GetResult();
        }

        private void StartRuntimeLoops()
        {
            // World & Mob 20Hz High-Smooth Tick Loop (50ms -> di chuyển quái & Boss mượt gấp đôi!)
            _worldThread = new Thread(() =>
            {
                long prev = ServerUtils.CurrentTimeMillis();
                while (IsRunning)
                {
                    long now = ServerUtils.CurrentTimeMillis();
                    double dt = Math.Clamp((now - prev) / 1000.0, 0.005, 0.25);
                    prev = now;
                    try
                    {
                        foreach (var map in MapManager.Gi().Maps.Values)
                        {
                            map.Tick(now, dt);
                        }
                        DuelManager.Gi().Tick(now);
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("WorldTick error", ex);
                    }
                    int elapsed = (int)(ServerUtils.CurrentTimeMillis() - now);
                    int sleep = Math.Max(8, 50 - elapsed);
                    Thread.Sleep(sleep);
                }
            })
            { IsBackground = true, Name = "WorldTickLoop" };
            _worldThread.Start();

            // Periodic MySQL AutoSave Loop
            _autoSaveThread = new Thread(() =>
            {
                int sec = DatabaseManager.Manager.gI().AutoSaveSec;
                while (IsRunning)
                {
                    Thread.Sleep(sec * 1000);
                    if (!IsRunning) break;
                    try
                    {
                        IsSaving = true;
                        ClientManager.Gi().SaveAllCharacters(forceAll: false);
                    }
                    finally
                    {
                        IsSaving = false;
                    }
                }
            })
            { IsBackground = true, Name = "AutoSaveLoop" };
            _autoSaveThread.Start();
        }

        public void StopServer()
        {
            if (!IsRunning) return;
            IsRunning = false;
            try
            {
                IsSaving = true;
                // Thông báo & đá toàn bộ client trước khi ngắt WebSocket để game không bị trôi sang chế độ offline
                try
                {
                    ClientManager.Gi().SendMessage(Service.Err("kicked", "Máy chủ đang bảo trì hoặc khởi động lại. Dữ liệu của đạo hữu đã được lưu an toàn!"));
                    Thread.Sleep(300);
                }
                catch { }
                ClientManager.Gi().SaveAllCharacters(forceAll: true);
                ClientManager.Gi().ClearSessionNull();
                UserDB.ResetAllOnline();
            }
            finally
            {
                IsSaving = false;
            }
            try { _adminPipe?.Stop(); } catch { }
            try { _cts?.Cancel(); } catch { }
            try
            {
                using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                _webApp?.StopAsync(stopCts.Token).GetAwaiter().GetResult();
            }
            catch { }
            Logger?.Print("Server stopped cleanly.");
        }
    }
}

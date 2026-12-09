using System.Threading;
using System.Threading.Tasks;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;

namespace TuTien2D_Server.Application.Threading
{
    public class Maintenance
    {
        private static Maintenance Instance;
        public static Maintenance Gi() => Instance ??= new Maintenance();

        public bool IsStart { get; private set; }
        public bool IsShuttingDown { get; private set; }
        public int TimeCount { get; private set; }
        private CancellationTokenSource _cts;

        public void Start(int minutes)
        {
            if (IsStart) return;
            IsStart = true;
            IsShuttingDown = false;
            TimeCount = minutes > 0 ? minutes : 1;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            Task.Run(async () =>
            {
                try
                {
                    while (TimeCount > 0 && Server.Gi().IsRunning && !token.IsCancellationRequested)
                    {
                        var msg = $"Máy chủ sẽ bảo trì sau {TimeCount} phút nữa. Đạo hữu vui lòng dừng giao dịch và chuẩn bị thoát game.";
                        ClientManager.Gi().SendMessageCharacter(Service.Toast("[Hệ Thống] " + msg));
                        ClientManager.Gi().SendMessageCharacter(Service.WorldChat("system", "HỆ THỐNG", msg));
                        Server.Gi().Logger.Print("[Bảo Trì] " + msg);
                        if (TimeCount == 1)
                        {
                            await Task.Delay(50_000, token);
                            if (Server.Gi().IsRunning && !token.IsCancellationRequested)
                            {
                                var warn10 = "Máy chủ sẽ đóng bảo trì sau 10 giây nữa!";
                                ClientManager.Gi().SendMessageCharacter(Service.Toast("[Hệ Thống] " + warn10));
                                ClientManager.Gi().SendMessageCharacter(Service.WorldChat("system", "HỆ THỐNG", warn10));
                            }
                            await Task.Delay(10_000, token);
                        }
                        else
                        {
                            await Task.Delay(60_000, token);
                        }
                        TimeCount--;
                    }
                    if (Server.Gi().IsRunning && !token.IsCancellationRequested)
                    {
                        IsShuttingDown = true;
                        Server.Gi().Logger.Print("Bắt đầu bảo trì: đẩy toàn bộ người chơi ra, lưu dữ liệu và dừng server...");
                        ClientManager.Gi().SendMessage(Service.Err("kicked", "Máy chủ đang bảo trì. Dữ liệu đã được lưu an toàn, đạo hữu vui lòng quay lại sau ít phút!"));
                        await Task.Delay(350);
                        Server.Gi().StopServer();
                    }
                }
                catch (TaskCanceledException) { }
                finally
                {
                    IsStart = false;
                    TimeCount = 0;
                }
            });
        }

        public void Cancel()
        {
            if (!IsStart) return;
            try { _cts?.Cancel(); } catch { }
            IsStart = false;
            IsShuttingDown = false;
            TimeCount = 0;
            ClientManager.Gi().SendMessageCharacter(Service.Toast("[Hệ Thống] Lịch bảo trì máy chủ đã được hủy."));
            ClientManager.Gi().SendMessageCharacter(Service.WorldChat("system", "HỆ THỐNG", "Lịch bảo trì máy chủ đã được hủy."));
            Server.Gi().Logger.Print("Đã hủy đếm ngược bảo trì.");
        }
    }
}

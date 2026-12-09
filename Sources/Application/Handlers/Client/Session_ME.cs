using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.Model.Character;

namespace TuTien2D_Server.Application.Handlers.Client
{
    /// <summary>
    /// Phiên kết nối WebSocket của người chơi (tương đương Session_ME.cs trong KHACHHANGVIP).
    /// </summary>
    public class Session_ME
    {
        private static int _nextId;
        private readonly WebSocket _socket;
        private readonly SemaphoreSlim _sendLock = new(1, 1);

        public int Id { get; }
        public string IpAddress { get; }
        public Player Player { get; set; }
        public bool IsConnected => _socket != null && _socket.State == WebSocketState.Open;
        public long ConnectedAtMs { get; }
        public long LastPingMs { get; set; }
        public bool Handshaked { get; set; }

        public Session_ME(WebSocket socket, string ipAddress)
        {
            Id = Interlocked.Increment(ref _nextId);
            _socket = socket;
            IpAddress = ipAddress ?? "127.0.0.1";
            ConnectedAtMs = ServerUtils.CurrentTimeMillis();
            LastPingMs = ConnectedAtMs;
        }

        public void SendMessage(Message message)
        {
            if (message == null || !IsConnected) return;
            _ = SendRawAsync(message.RawJson);
        }

        public void SendOp(string op, object body = null)
        {
            SendMessage(new Message(op, body));
        }

        public async Task SendRawAsync(string json)
        {
            if (!IsConnected || string.IsNullOrEmpty(json)) return;
            var bytes = Encoding.UTF8.GetBytes(json);
            await _sendLock.WaitAsync();
            try
            {
                if (_socket.State == WebSocketState.Open)
                {
                    await _socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
                }
            }
            catch
            {
                // Socket đóng đột ngột sẽ được xử lý ở vòng receive
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public async Task ReceiveLoopAsync(CancellationToken ct)
        {
            var buffer = new byte[64 * 1024];
            var sb = new StringBuilder();
            try
            {
                while (_socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    sb.Clear();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            return;
                        }
                        if (result.MessageType == WebSocketMessageType.Text && result.Count > 0)
                        {
                            sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                            if (sb.Length > 256 * 1024) return;
                        }
                    } while (!result.EndOfMessage);

                    if (sb.Length > 0)
                    {
                        try
                        {
                            var msg = Message.FromRawJson(sb.ToString());
                            Main.Controller.OnMessage(this, msg);
                        }
                        catch (Exception ex)
                        {
                            Server.Gi().Logger.Debug($"Session#{Id} parse error: {ex.Message}");
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            catch (Exception ex)
            {
                Server.Gi().Logger.Debug($"Session#{Id} loop error: {ex.Message}");
            }
            finally
            {
                ClientManager.Gi().KickSession(this);
            }
        }

        public void CloseMessage()
        {
            try
            {
                if (_socket != null && (_socket.State == WebSocketState.Open || _socket.State == WebSocketState.CloseReceived))
                {
                    _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server closed", CancellationToken.None)
                        .Wait(TimeSpan.FromMilliseconds(300));
                }
            }
            catch { }
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TuTien2D.Panel
{
    public sealed class MainForm : Form
    {
        private const string PipeName = "TuTien2D_AdminPipe_v1";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
        private readonly string _rootDir;
        private readonly string _panelDir;
        private readonly string _assetsDir;

        public MainForm()
        {
            _rootDir = FindRootDir();
            _panelDir = Path.Combine(_rootDir, "AdminPanel");
            _assetsDir = Path.Combine(_rootDir, ReadClientDir(_rootDir), "assets");

            Text = "MANAGER TUTIEN2D — Quản Trị Máy Chủ (Local IPC)";
            Width = 1440;
            Height = 860;
            MinimumSize = new Size(1024, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 17, 23);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Segoe UI", 9.5f);

            var icoPath = Path.Combine(AppContext.BaseDirectory, "bearlogo.ico");
            if (File.Exists(icoPath))
            {
                try { Icon = new Icon(icoPath); } catch { }
            }

            Controls.Add(_web);

            HandleCreated += (_, _) =>
            {
                try
                {
                    int dark = 1;
                    _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                }
                catch { }
            };

            Shown += async (_, _) => await InitWebViewAsync();
        }

        private async Task InitWebViewAsync()
        {
            try
            {
                var userDataDir = Path.Combine(_rootDir, "TuTien2D.Panel", "webview2-data");
                Directory.CreateDirectory(userDataDir);
                var fixedBrowserDir = FindFixedWebView2Dir();
                var env = await CoreWebView2Environment.CreateAsync(fixedBrowserDir, userDataDir);
                await _web.EnsureCoreWebView2Async(env);

                _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                _web.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _web.DefaultBackgroundColor = Color.FromArgb(15, 17, 23);

                Directory.CreateDirectory(_panelDir);
                _web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "panel.local",
                    _panelDir,
                    CoreWebView2HostResourceAccessKind.Allow);

                if (Directory.Exists(_assetsDir))
                {
                    _web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                        "art.local",
                        _assetsDir,
                        CoreWebView2HostResourceAccessKind.Allow);
                }

                _web.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                _web.CoreWebView2.Navigate("https://panel.local/index.html");
            }
            catch (Exception ex)
            {
                var res = MessageBox.Show(
                    "Không khởi tạo được WebView2 Runtime (thường gặp trên Windows Server 2012 chưa cài WebView2 v109):\n\n" +
                    ex.Message +
                    "\n\nBạn có muốn mở công cụ Cài Môi Trường VPS (.NET 8 & WebView2) ngay bây giờ không?",
                    "MANAGER TUTIEN2D",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (res == DialogResult.Yes)
                {
                    LaunchEnvSetupTool();
                }
            }
        }

        private string FindFixedWebView2Dir()
        {
            try
            {
                var baseDir = Path.Combine(_rootDir, "TuTien2D.Panel", "webview2-fixed");
                if (!Directory.Exists(baseDir)) return null;
                var files = Directory.GetFiles(baseDir, "msedgewebview2.exe", SearchOption.AllDirectories);
                if (files.Length > 0) return Path.GetDirectoryName(files[0]);
            }
            catch { }
            return null;
        }

        private bool LaunchEnvSetupTool()
        {
            try
            {
                var bat = Path.Combine(_rootDir, "cai-moi-truong-vps.bat");
                if (File.Exists(bat))
                {
                    Process.Start(new ProcessStartInfo { FileName = bat, WorkingDirectory = _rootDir, UseShellExecute = true });
                    return true;
                }
            }
            catch { }
            return false;
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string raw;
            try { raw = e.WebMessageAsJson; }
            catch { return; }

            _ = Task.Run(async () =>
            {
                string reqId = "";
                try
                {
                    var msg = JObject.Parse(raw);
                    reqId = msg.Value<string>("reqId") ?? "";
                    var type = msg.Value<string>("type") ?? "api";

                    if (type == "start-server")
                    {
                        var ok = StartGameServerProcess();
                        PostReply(reqId, ok ? 200 : 500, new { ok, message = ok ? "Đang khởi động TuTien2D_Server..." : "Không tìm thấy TuTien2D_Server.exe hoặc run-server.bat." });
                        return;
                    }

                    if (type == "open-env-setup")
                    {
                        var ok = LaunchEnvSetupTool();
                        PostReply(reqId, ok ? 200 : 500, new { ok, message = ok ? "Đã mở công cụ Cài Môi Trường VPS (.NET 8 & WebView2)." : "Không tìm thấy file cai-moi-truong-vps.bat." });
                        return;
                    }

                    if (type == "open-url")
                    {
                        var url = msg.Value<string>("url") ?? "";
                        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                            PostReply(reqId, 200, new { ok = true });
                            return;
                        }
                        PostReply(reqId, 400, new { ok = false, error = "URL không hợp lệ." });
                        return;
                    }

                    var method = msg.Value<string>("method") ?? "GET";
                    var path = msg.Value<string>("path") ?? "/";
                    var body = msg["body"] as JObject ?? new JObject();

                    var reply = await SendPipeRequestAsync(method, path, body);
                    PostReplyRaw(reqId, reply);
                }
                catch (Exception ex)
                {
                    PostReply(reqId, 503, new { ok = false, offline = true, error = ex.Message });
                }
            });
        }

        private async Task<JObject> SendPipeRequestAsync(string method, string path, JObject body)
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(2500).ConfigureAwait(false);

            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 8192, leaveOpen: true);

            var payload = JsonConvert.SerializeObject(new { method, path, body });
            await writer.WriteLineAsync(payload).ConfigureAwait(false);
            var line = await reader.ReadLineAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(line))
                return JObject.FromObject(new { status = 502, data = new { ok = false, offline = true, error = "Phản hồi IPC rỗng." } });

            return JObject.Parse(line);
        }

        private void PostReplyRaw(string reqId, JObject pipeReply)
        {
            pipeReply["reqId"] = reqId;
            var json = pipeReply.ToString(Formatting.None);
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && _web.CoreWebView2 != null)
                        _web.CoreWebView2.PostWebMessageAsJson(json);
                }));
            }
            catch { }
        }

        private void PostReply(string reqId, int status, object data)
        {
            var json = JsonConvert.SerializeObject(new { reqId, status, data });
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && _web.CoreWebView2 != null)
                        _web.CoreWebView2.PostWebMessageAsJson(json);
                }));
            }
            catch { }
        }

        private bool StartGameServerProcess()
        {
            var runBat = Path.Combine(_rootDir, "run-server.bat");
            var serverExe = Path.Combine(_rootDir, "bin", "Release", "net8.0", "TuTien2D_Server.exe");
            try
            {
                if (File.Exists(runBat))
                {
                    Process.Start(new ProcessStartInfo { FileName = runBat, WorkingDirectory = _rootDir, UseShellExecute = true });
                    return true;
                }
                if (File.Exists(serverExe))
                {
                    Process.Start(new ProcessStartInfo { FileName = serverExe, WorkingDirectory = _rootDir, UseShellExecute = true });
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static string FindRootDir()
        {
            var cur = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 6 && cur != null; i++)
            {
                if (File.Exists(Path.Combine(cur.FullName, "config.json"))) return cur.FullName;
                cur = cur.Parent;
            }
            return Directory.GetCurrentDirectory();
        }

        private static string ReadClientDir(string rootDir)
        {
            try
            {
                var cfgPath = Path.Combine(rootDir, "config.json");
                if (File.Exists(cfgPath))
                {
                    var jo = JObject.Parse(File.ReadAllText(cfgPath));
                    var dir = jo["server"]?["client-dir"]?.Value<string>();
                    if (!string.IsNullOrWhiteSpace(dir)) return dir;
                }
            }
            catch { }
            return "wwwroot";
        }
    }
}

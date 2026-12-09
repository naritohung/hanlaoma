using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager.Player;

namespace TuTien2D_Server.Application.Main
{
    /// <summary>
    /// Xử lý toàn bộ HTTP REST Auth (tương thích Supabase GoTrue + /api/account/* của client)
    /// và phát file tĩnh full-source client cùng trên 1 cổng với WebSocket Gateway.
    /// </summary>
    public static class AuthHttpController
    {
        private static readonly Dictionary<string, string> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".html"] = "text/html; charset=utf-8",
            [".js"] = "application/javascript; charset=utf-8",
            [".mjs"] = "application/javascript; charset=utf-8",
            [".css"] = "text/css; charset=utf-8",
            [".json"] = "application/json; charset=utf-8",
            [".webmanifest"] = "application/manifest+json; charset=utf-8",
            [".png"] = "image/png",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".webp"] = "image/webp",
            [".gif"] = "image/gif",
            [".svg"] = "image/svg+xml",
            [".ico"] = "image/x-icon",
            [".mp3"] = "audio/mpeg",
            [".ogg"] = "audio/ogg",
            [".wav"] = "audio/wav",
            [".mp4"] = "video/mp4",
            [".webm"] = "video/webm",
            [".woff"] = "font/woff",
            [".woff2"] = "font/woff2",
            [".ttf"] = "font/ttf",
            [".wasm"] = "application/wasm",
            [".txt"] = "text/plain; charset=utf-8"
        };

        public static async Task HandleHttpAsync(HttpContext ctx)
        {
            var req = ctx.Request;
            var res = ctx.Response;
            var path = req.Path.Value ?? "/";
            var method = req.Method.ToUpperInvariant();

            // Security headers chống MIME sniffing & clickjacking
            res.Headers["X-Content-Type-Options"] = "nosniff";
            res.Headers["X-Frame-Options"] = "SAMEORIGIN";
            res.Headers["Referrer-Policy"] = "no-referrer";

            // CORS headers cho phép client mở từ localhost/IP bất kỳ gọi API
            res.Headers["Access-Control-Allow-Origin"] = "*";
            res.Headers["Access-Control-Allow-Headers"] = "authorization, apikey, content-type, x-client-info, x-supabase-api-version";
            res.Headers["Access-Control-Allow-Methods"] = "GET, POST, PUT, PATCH, DELETE, OPTIONS";
            if (method == "OPTIONS")
            {
                res.StatusCode = 204;
                return;
            }

            // 1. Dynamic runtime-config.js trỏ thẳng client về C# Server hiện tại (chế độ production, khóa các cờ dev)
            if (method == "GET" && (path.Equals("/runtime-config.js", StringComparison.OrdinalIgnoreCase) ||
                                    path.Equals("/src/runtime-config.js", StringComparison.OrdinalIgnoreCase)))
            {
                var js = @"window.PNTT_RUNTIME_CONFIG = {
  supabaseUrl: window.location.origin,
  supabaseAnonKey: 'tutien2d-csharp-server-key',
  serverUrl: 'auto',
  serverUrlTrongNuoc: '',
  saveIntervalSec: 15,
  netTickHz: 20,
  eventBudgetHz: 45,
  environment: 'production'
};
";
                res.ContentType = "application/javascript; charset=utf-8";
                res.Headers["Cache-Control"] = "no-store";
                await res.WriteAsync(js);
                return;
            }

            // 2. Endpoint kiểm tra nhanh trạng thái server & cấu hình website (link cộng đồng/Zalo/Fanpage)
            if (method == "GET" && path.Equals("/api/site-config", StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(res, 200, new
                {
                    ok = true,
                    website = DatabaseManager.SiteConfigStore.ReadWebsite()
                });
                return;
            }

            if (method == "GET" && path.Equals("/api/server/status", StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(res, 200, new
                {
                    ok = true,
                    server = DatabaseManager.Manager.gI().ServerName,
                    online = ClientManager.Gi().CurrentPlayers,
                    sessions = ClientManager.Gi().Sessions.Count,
                    maps = MapManager.Gi().Maps.Count,
                    database = DatabaseManager.Manager.gI().MySqlDBAccount,
                    protocol = DatabaseManager.Manager.gI().ProtocolVersion
                });
                return;
            }

            // 3. Supabase GoTrue Auth compatible endpoints (/auth/v1/*)
            if (path.StartsWith("/auth/v1/", StringComparison.OrdinalIgnoreCase))
            {
                await HandleSupabaseAuthAsync(ctx, path, method);
                return;
            }

            // 3b. Supabase PostgREST compatible endpoint (/rest/v1/characters) cho CloudSave.pull()
            // Ngăn CloudSave.pull() bị 404 rồi rơi về localStorage cũ (gây trộn/mất nhiệm vụ giữa các tài khoản!)
            if (path.StartsWith("/rest/v1/characters", StringComparison.OrdinalIgnoreCase))
            {
                await HandleSupabaseCharactersRestAsync(ctx, method);
                return;
            }

            // 4. Custom Tu Tiên 2D Account & Moderation REST APIs (/api/*)
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                await HandleGameApiAsync(ctx, path, method);
                return;
            }

            // 5. Static client files from full-source
            await ServeStaticClientAsync(ctx, path);
        }

        public static string GetClientIp(HttpContext ctx)
        {
            var cf = ctx.Request.Headers["CF-Connecting-IP"].ToString().Trim();
            if (!string.IsNullOrEmpty(cf)) return cf;
            var xff = ctx.Request.Headers["X-Forwarded-For"].ToString();
            if (!string.IsNullOrEmpty(xff))
            {
                var first = xff.Split(',')[0].Trim();
                if (!string.IsNullOrEmpty(first)) return first;
            }
            return ctx.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        }

        private static readonly ConcurrentDictionary<string, Queue<long>> _rateBuckets = new(StringComparer.OrdinalIgnoreCase);
        private static readonly System.Net.Http.HttpClient _turnstileHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

        private static bool CheckIpRateLimit(string bucket, string ip, int maxHits, long windowMs)
        {
            if (string.IsNullOrEmpty(ip) || ip == "127.0.0.1" || ip == "::1") return true;
            var key = bucket + "|" + ip;
            long now = ServerUtils.CurrentTimeMillis();
            var q = _rateBuckets.GetOrAdd(key, _ => new Queue<long>());
            lock (q)
            {
                while (q.Count > 0 && now - q.Peek() > windowMs)
                    q.Dequeue();
                if (q.Count >= maxHits)
                    return false;
                q.Enqueue(now);
                return true;
            }
        }

        /// <summary>
        /// Sẵn sàng kích hoạt Cloudflare Turnstile: chỉ cần đặt biến môi trường `TURNSTILE_SECRET_KEY`,
        /// server sẽ tự động xác thực `cf_turnstile_response` / `turnstileToken` khi đăng ký.
        /// </summary>
        private static async Task<bool> VerifyTurnstileIfConfiguredAsync(JObject body, string ip)
        {
            var secret = (Environment.GetEnvironmentVariable("TURNSTILE_SECRET_KEY") ?? "").Trim();
            if (string.IsNullOrEmpty(secret)) return true;

            var token = (body?.Value<string>("cf_turnstile_response")
                      ?? body?.Value<string>("turnstileToken")
                      ?? body?.Value<string>("captchaToken")
                      ?? "").Trim();
            if (string.IsNullOrEmpty(token)) return false;

            try
            {
                using var form = new System.Net.Http.FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("secret", secret),
                    new KeyValuePair<string, string>("response", token),
                    new KeyValuePair<string, string>("remoteip", ip ?? "")
                });
                using var resp = await _turnstileHttp.PostAsync("https://challenges.cloudflare.com/turnstile/v0/siteverify", form);
                var json = await resp.Content.ReadAsStringAsync();
                var parsed = JObject.Parse(json);
                return parsed.Value<bool?>("success") == true;
            }
            catch
            {
                return false;
            }
        }

        private static async Task HandleSupabaseAuthAsync(HttpContext ctx, string path, string method)
        {
            var ip = GetClientIp(ctx);
            var res = ctx.Response;

            if (method == "POST" && path.Equals("/auth/v1/signup", StringComparison.OrdinalIgnoreCase))
            {
                if (!CheckIpRateLimit("signup", ip, maxHits: 6, windowMs: 15 * 60 * 1000L))
                {
                    await WriteAuthErrorAsync(res, 429, "Thao tác quá nhanh, vui lòng thử lại sau ít phút.");
                    return;
                }
                var body = await ReadJsonBodyAsync(ctx.Request);
                var email = body.Value<string>("email") ?? "";
                var password = body.Value<string>("password") ?? "";
                var dataObj = body["data"] as JObject;
                var preferredUser = dataObj?.Value<string>("username") ?? "";

                bool isAnonymous = string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(password);
                if (!isAnonymous && !await VerifyTurnstileIfConfiguredAsync(body, ip))
                {
                    await WriteAuthErrorAsync(res, 400, "Xác thực bảo mật thất bại, vui lòng thử lại.");
                    return;
                }
                if (isAnonymous)
                {
                    if (!DatabaseManager.Manager.gI().AllowGuest)
                    {
                        await WriteAuthErrorAsync(res, 422, "Anonymous sign-ins are disabled");
                        return;
                    }
                    var guestUser = "khach_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    var (guest, gerr) = UserDB.Register(guestUser, Guid.NewGuid().ToString("N"), ip, isGuest: true);
                    if (guest == null)
                    {
                        await WriteAuthErrorAsync(res, 400, gerr ?? "Không tạo được tài khoản khách.");
                        return;
                    }
                    await WriteJsonAsync(res, 200, BuildSupabaseSession(guest));
                    return;
                }

                var registerKey = !string.IsNullOrWhiteSpace(preferredUser) && email.EndsWith("@" + UserDB.PlayerEmailDomain, StringComparison.OrdinalIgnoreCase)
                    ? preferredUser : email;
                var (player, err) = UserDB.Register(registerKey, password, ip, isGuest: false);
                if (player == null)
                {
                    await WriteAuthErrorAsync(res, 400, err ?? "User already registered");
                    return;
                }
                Server.Gi().Logger.Print($"[Auth] Registered new user `{player.Username}` in MySQL `tutien2d.users`.");
                await WriteJsonAsync(res, 200, BuildSupabaseSession(player));
                return;
            }

            if (method == "POST" && path.Equals("/auth/v1/token", StringComparison.OrdinalIgnoreCase))
            {
                var grantType = (ctx.Request.Query["grant_type"].ToString() ?? "password").ToLowerInvariant();
                if (grantType != "refresh_token" && !CheckIpRateLimit("login", ip, maxHits: 20, windowMs: 5 * 60 * 1000L))
                {
                    await WriteAuthErrorAsync(res, 429, "Thử đăng nhập quá nhiều lần, vui lòng chờ ít phút.");
                    return;
                }
                var body = await ReadJsonBodyAsync(ctx.Request);

                if (grantType == "refresh_token")
                {
                    var rt = body.Value<string>("refresh_token") ?? "";
                    var refreshed = UserDB.RefreshByToken(rt, ip);
                    if (refreshed == null)
                    {
                        await WriteAuthErrorAsync(res, 400, "Invalid Refresh Token");
                        return;
                    }
                    await WriteJsonAsync(res, 200, BuildSupabaseSession(refreshed));
                    return;
                }

                var email = body.Value<string>("email") ?? body.Value<string>("username") ?? "";
                var password = body.Value<string>("password") ?? "";
                var (player, err) = UserDB.Login(email, password, ip);
                if (player == null)
                {
                    await WriteAuthErrorAsync(res, 400, err ?? "Invalid login credentials");
                    return;
                }
                await WriteJsonAsync(res, 200, BuildSupabaseSession(player));
                return;
            }

            if (method == "GET" && path.Equals("/auth/v1/user", StringComparison.OrdinalIgnoreCase))
            {
                var token = ExtractBearerToken(ctx.Request);
                var player = UserDB.GetByAccessToken(token);
                if (player == null)
                {
                    await WriteAuthErrorAsync(res, 401, "Invalid JWT");
                    return;
                }
                await WriteJsonAsync(res, 200, BuildSupabaseUser(player));
                return;
            }

            if (method == "POST" && path.Equals("/auth/v1/logout", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                return;
            }

            await WriteAuthErrorAsync(res, 404, "Auth endpoint not found");
        }

        private static async Task HandleSupabaseCharactersRestAsync(HttpContext ctx, string method)
        {
            var res = ctx.Response;
            var token = ExtractBearerToken(ctx.Request);
            var player = UserDB.GetByAccessToken(token);
            if (player == null)
            {
                await WriteJsonAsync(res, 401, new { message = "Invalid JWT" });
                return;
            }

            if (method == "GET")
            {
                var liveCh = ClientManager.Gi().GetCharacter(player.Uid);
                var ch = liveCh ?? CharacterDB.GetByUserId(player.Id);
                if (ch == null)
                {
                    await WriteJsonAsync(res, 200, Array.Empty<object>());
                    return;
                }
                if ((ch.SaveData.Value<int?>("stage") ?? 0) <= 0)
                {
                    ch.SaveData["stage"] = 1;
                }
                ch.SyncFieldsToSaveData();
                await WriteJsonAsync(res, 200, new[]
                {
                    new
                    {
                        name = ch.Name,
                        appearance = ch.Appearance,
                        map_id = ch.MapId,
                        x = ch.X,
                        y = ch.Y,
                        dir = ch.Dir,
                        realm_id = ch.RealmId,
                        exp = ch.Exp,
                        save = ch.SaveData
                    }
                });
                return;
            }

            await WriteJsonAsync(res, 200, Array.Empty<object>());
        }

        private static async Task HandleGameApiAsync(HttpContext ctx, string path, string method)
        {
            var ip = GetClientIp(ctx);
            var res = ctx.Response;

            if (method == "GET" && path.Equals("/api/version", StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(res, 200, new { ok = true, v = Server.Gi().StartServerTime });
                return;
            }

            if (method == "POST" && path.Equals("/api/account/captcha", StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(res, 200, new { ok = true, bat = false });
                return;
            }

            if (method == "POST" && path.Equals("/api/account/dang-ky", StringComparison.OrdinalIgnoreCase))
            {
                if (!CheckIpRateLimit("signup", ip, maxHits: 6, windowMs: 15 * 60 * 1000L))
                {
                    await WriteJsonAsync(res, 429, new { ok = false, error = "Thao tác quá nhanh, vui lòng thử lại sau ít phút." });
                    return;
                }
                var body = await ReadJsonBodyAsync(ctx.Request);
                if (!await VerifyTurnstileIfConfiguredAsync(body, ip))
                {
                    await WriteJsonAsync(res, 400, new { ok = false, error = "Xác thực bảo mật thất bại, vui lòng thử lại." });
                    return;
                }
                var ten = body.Value<string>("ten") ?? "";
                var matKhau = body.Value<string>("matKhau") ?? "";
                var (player, err) = UserDB.Register(ten, matKhau, ip, isGuest: false);
                if (player == null)
                {
                    await WriteJsonAsync(res, 400, new { ok = false, error = err ?? "Không tạo được tài khoản." });
                    return;
                }
                await WriteJsonAsync(res, 200, new { ok = true, uid = player.Uid, username = player.Username });
                return;
            }

            if (method == "POST" && path.Equals("/api/account/tim-dang-nhap", StringComparison.OrdinalIgnoreCase))
            {
                var body = await ReadJsonBodyAsync(ctx.Request);
                var email = body.Value<string>("email") ?? "";
                await WriteJsonAsync(res, 200, new { ok = true, found = UserDB.EmailExists(email) });
                return;
            }

            if (method == "GET" && path.Equals("/api/account/profile", StringComparison.OrdinalIgnoreCase))
            {
                var token = ExtractBearerToken(ctx.Request);
                var player = UserDB.GetByAccessToken(token);
                if (player == null)
                {
                    await WriteJsonAsync(res, 401, new { ok = false, error = "Chưa đăng nhập hoặc phiên đã hết hạn." });
                    return;
                }

                var liveCh = ClientManager.Gi().GetCharacter(player.Uid);
                var ch = liveCh ?? CharacterDB.GetByUserId(player.Id);
                object charInfo = null;
                if (ch != null)
                {
                    var realm = DatabaseManager.Cache.Gi().GetRealm(ch.RealmId);
                    var map = DatabaseManager.Cache.Gi().GetMap(ch.MapId);
                    var bag = ch.SaveData["bag"] as JObject;
                    int bagUsed = 0;
                    if (bag != null)
                    {
                        foreach (var pr in bag.Properties())
                            if ((pr.Value?.Value<int?>() ?? 0) > 0) bagUsed++;
                    }
                    charInfo = new
                    {
                        name = ch.Name,
                        realmId = ch.RealmId,
                        realmName = realm?.Name ?? ch.RealmId,
                        exp = ch.Exp,
                        expMax = realm?.ExpMax ?? 100,
                        stones = ch.Stones,
                        kills = ch.Kills,
                        hpMax = ch.HpMax,
                        mpMax = ch.MpMax,
                        spMax = ch.SpMax > 0 ? ch.SpMax : (realm?.SpMax ?? 30),
                        bpMax = ch.BpMax,
                        mapId = ch.MapId,
                        mapName = map?.Name ?? ch.MapId,
                        stage = ch.SaveData.Value<int?>("stage") ?? 0,
                        bagUsed,
                        bagCap = Handlers.Item.ItemHandler.GetCapacity(ch),
                        online = liveCh != null
                    };
                }

                await WriteJsonAsync(res, 200, new
                {
                    ok = true,
                    account = new
                    {
                        id = player.Id,
                        uid = player.Uid,
                        username = player.Username,
                        role = player.Role,
                        isGuest = player.IsGuest
                    },
                    character = charInfo
                });
                return;
            }

            if (method == "POST" && path.Equals("/api/account/change-password", StringComparison.OrdinalIgnoreCase))
            {
                var token = ExtractBearerToken(ctx.Request);
                var player = UserDB.GetByAccessToken(token);
                if (player == null)
                {
                    await WriteJsonAsync(res, 401, new { ok = false, error = "Chưa đăng nhập." });
                    return;
                }
                var body = await ReadJsonBodyAsync(ctx.Request);
                var oldPass = body.Value<string>("oldPassword") ?? "";
                var newPass = body.Value<string>("newPassword") ?? "";
                var (ok, msg) = UserDB.ChangePassword(player.Id, oldPass, newPass);
                await WriteJsonAsync(res, ok ? 200 : 400, new { ok, message = msg, error = ok ? null : msg });
                return;
            }

            if (method == "POST" && path.Equals("/api/account/giftcode", StringComparison.OrdinalIgnoreCase))
            {
                var token = ExtractBearerToken(ctx.Request);
                var player = UserDB.GetByAccessToken(token);
                if (player == null)
                {
                    await WriteJsonAsync(res, 401, new { ok = false, error = "Chưa đăng nhập." });
                    return;
                }
                var body = await ReadJsonBodyAsync(ctx.Request);
                var code = (body.Value<string>("code") ?? "").Trim();
                var liveCh = ClientManager.Gi().GetCharacter(player.Uid);
                var ch = liveCh ?? CharacterDB.GetByUserId(player.Id);
                if (ch == null)
                {
                    await WriteJsonAsync(res, 400, new { ok = false, error = "Bạn cần vào game tạo nhân vật trước khi nhập Giftcode." });
                    return;
                }
                var claim = GiftcodeDB.Claim(player.Id, code);
                if (!claim.ok)
                {
                    await WriteJsonAsync(res, 400, new { ok = false, error = claim.message });
                    return;
                }
                ch.Stones += claim.stones;
                ch.Exp += claim.exp;
                if (claim.items != null)
                {
                    foreach (var pr in claim.items.Properties())
                        Handlers.Item.ItemHandler.AddBagItem(ch, pr.Name, Math.Max(1, pr.Value.Value<int>()));
                }
                ch.Dirty = true;
                CharacterDB.Update(ch);
                if (liveCh != null)
                {
                    liveCh.CharacterHandler.PushState("giftcode");
                    liveCh.CharacterHandler.SendMessage(Service.Toast($"Nhận Giftcode từ web: {claim.message}"));
                }
                await WriteJsonAsync(res, 200, new { ok = true, message = claim.message, stones = ch.Stones, exp = ch.Exp });
                return;
            }

            if (method == "DELETE" && path.Equals("/api/account/delete", StringComparison.OrdinalIgnoreCase))
            {
                var token = ExtractBearerToken(ctx.Request);
                var player = UserDB.GetByAccessToken(token);
                if (player == null)
                {
                    await WriteJsonAsync(res, 401, new { ok = false, error = "Chưa đăng nhập." });
                    return;
                }
                UserDB.DeleteUser(player.Id);
                await WriteJsonAsync(res, 200, new { ok = true });
                return;
            }

            if (method == "POST" && path.Equals("/api/moderation/report", StringComparison.OrdinalIgnoreCase))
            {
                var token = ExtractBearerToken(ctx.Request);
                var player = UserDB.GetByAccessToken(token);
                var body = await ReadJsonBodyAsync(ctx.Request);
                UserDB.InsertReport(player?.Id, body.Value<string>("target") ?? body.Value<string>("name"), body.Value<string>("reason") ?? body.ToString(Formatting.None));
                await WriteJsonAsync(res, 200, new { ok = true });
                return;
            }

            await WriteJsonAsync(res, 404, new { ok = false, error = "API not found: " + path });
        }

        private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".csproj", ".sln", ".sql", ".map", ".bak", ".log", ".bat", ".exe", ".dll", ".pdb", ".env", ".config"
        };

        private static readonly HashSet<string> ImmutableCacheExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp", ".gif", ".svg", ".ico", ".mp3", ".ogg", ".wav", ".woff", ".woff2", ".ttf", ".wasm", ".js", ".mjs", ".css"
        };

        private static readonly HashSet<string> CompressibleExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".js", ".mjs", ".css", ".html", ".json", ".svg", ".webmanifest", ".txt"
        };

        private sealed class CompressedAssetEntry
        {
            public string ETag;
            public byte[] Br;
            public byte[] Gz;
        }

        private static readonly ConcurrentDictionary<string, CompressedAssetEntry> _compressedCache = new(StringComparer.OrdinalIgnoreCase);

        private static CompressedAssetEntry GetOrBuildCompressed(string fullPath, string etag)
        {
            if (_compressedCache.TryGetValue(fullPath, out var existing) && existing.ETag == etag)
                return existing;

            var raw = File.ReadAllBytes(fullPath);
            byte[] brBytes;
            using (var ms = new MemoryStream())
            {
                using (var br = new BrotliStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                    br.Write(raw, 0, raw.Length);
                brBytes = ms.ToArray();
            }

            byte[] gzBytes;
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                    gz.Write(raw, 0, raw.Length);
                gzBytes = ms.ToArray();
            }

            var entry = new CompressedAssetEntry { ETag = etag, Br = brBytes, Gz = gzBytes };
            _compressedCache[fullPath] = entry;
            return entry;
        }

        private static async Task ServeStaticClientAsync(HttpContext ctx, string urlPath)
        {
            var res = ctx.Response;
            var rawDir = DatabaseManager.Manager.gI().ClientDir;
            var resolvedDir = Path.IsPathRooted(rawDir) ? rawDir : ServerUtils.ProjectDir(rawDir);
            var clientDir = Path.GetFullPath(resolvedDir);
            var clientDirPrefix = clientDir.EndsWith(Path.DirectorySeparatorChar) ? clientDir : clientDir + Path.DirectorySeparatorChar;

            var rawQuery = ctx.Request.QueryString.Value ?? "";
            bool hasChoiQuery = ctx.Request.Query.ContainsKey("choi") ||
                                rawQuery.IndexOf("choi", StringComparison.OrdinalIgnoreCase) >= 0;
            string rel;
            if (urlPath == "/" || string.IsNullOrEmpty(urlPath))
            {
                rel = hasChoiQuery ? "index.html" : (File.Exists(Path.Combine(clientDir, "trang-chu.html")) ? "trang-chu.html" : "index.html");
            }
            else if (urlPath.Equals("/trang-chu", StringComparison.OrdinalIgnoreCase) ||
                     urlPath.Equals("/trang-chu/", StringComparison.OrdinalIgnoreCase))
            {
                rel = "trang-chu.html";
            }
            else if (urlPath.Equals("/choi", StringComparison.OrdinalIgnoreCase) ||
                     urlPath.Equals("/choi/", StringComparison.OrdinalIgnoreCase))
            {
                rel = "index.html";
            }
            else if (urlPath.Equals("/tai-game", StringComparison.OrdinalIgnoreCase) ||
                     urlPath.Equals("/tai-game/", StringComparison.OrdinalIgnoreCase))
            {
                rel = "tai-game.html";
            }
            else
            {
                rel = urlPath.TrimStart('/');
            }
            rel = Uri.UnescapeDataString(rel);

            // Chặn tuyệt đối path traversal, file ẩn (.git/.env) và đuôi nhạy cảm
            if (rel.Contains("..") || rel.Contains("\\") || rel.StartsWith("."))
            {
                res.StatusCode = 403;
                await res.WriteAsync("Forbidden");
                return;
            }

            rel = rel.Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(clientDir, rel));
            var ext = Path.GetExtension(fullPath);

            bool isOfficialDownload = urlPath.StartsWith("/downloads/", StringComparison.OrdinalIgnoreCase) &&
                                      (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                                       ext.Equals(".apk", StringComparison.OrdinalIgnoreCase));

            if (!fullPath.StartsWith(clientDirPrefix, StringComparison.OrdinalIgnoreCase) ||
                (!isOfficialDownload && BlockedExtensions.Contains(ext)) ||
                !File.Exists(fullPath))
            {
                res.StatusCode = 404;
                await res.WriteAsync("Not found");
                return;
            }

            var fi = new FileInfo(fullPath);
            var etag = $"\"{fi.Length:x}-{fi.LastWriteTimeUtc.Ticks:x}\"";
            res.Headers["ETag"] = etag;
            res.Headers["Last-Modified"] = fi.LastWriteTimeUtc.ToString("R");

            bool isHtml = ext.Equals(".html", StringComparison.OrdinalIgnoreCase);
            bool isCustomWebAsset = urlPath.StartsWith("/src/website/", StringComparison.OrdinalIgnoreCase) ||
                                    urlPath.Equals("/trang-chu.css", StringComparison.OrdinalIgnoreCase) ||
                                    urlPath.Equals("/tai-game.css", StringComparison.OrdinalIgnoreCase) ||
                                    urlPath.EndsWith("runtime-config.js", StringComparison.OrdinalIgnoreCase);

            // File HTML & script/CSS tùy chỉnh trong /src/website/ KHÔNG cache immutable để mọi cập nhật tự ăn ngay không cần Ctrl+F5
            if (isHtml)
            {
                res.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                res.Headers["Pragma"] = "no-cache";
            }
            else if (isOfficialDownload)
            {
                res.Headers["Cache-Control"] = "public, max-age=300";
                res.Headers["Content-Disposition"] = $"attachment; filename=\"{fi.Name}\"";
            }
            else if (isCustomWebAsset)
            {
                res.Headers["Cache-Control"] = "no-cache, must-revalidate";
            }
            else
            {
                bool isImmutable = ImmutableCacheExtensions.Contains(ext);
                res.Headers["Cache-Control"] = isImmutable
                    ? "public, max-age=31536000, immutable"
                    : "public, max-age=60";
            }

            if (!isHtml)
            {
                var ifNoneMatch = ctx.Request.Headers["If-None-Match"].ToString();
                if (!string.IsNullOrEmpty(ifNoneMatch) && ifNoneMatch.Contains(etag, StringComparison.Ordinal))
                {
                    res.StatusCode = 304;
                    return;
                }
            }

            if (isOfficialDownload && ext.Equals(".apk", StringComparison.OrdinalIgnoreCase))
                res.ContentType = "application/vnd.android.package-archive";
            else
                res.ContentType = MimeTypes.TryGetValue(ext, out var mime) ? mime : "application/octet-stream";
            res.Headers["Accept-Ranges"] = "bytes";

            // Tự gắn phiên bản theo thời điểm khởi chạy server cho các file /src/website/*.css|js và trang-chu/tai-game.css trong HTML -> vượt cache trình duyệt & Cloudflare tự động
            if (isHtml && (rel.Equals("index.html", StringComparison.OrdinalIgnoreCase) ||
                           rel.Equals("trang-chu.html", StringComparison.OrdinalIgnoreCase) ||
                           rel.Equals("tai-game.html", StringComparison.OrdinalIgnoreCase)))
            {
                var htmlText = await File.ReadAllTextAsync(fullPath, Encoding.UTF8);
                var ver = Server.Gi().StartServerTime.ToString();
                htmlText = System.Text.RegularExpressions.Regex.Replace(
                    htmlText,
                    @"((?:src/website/[a-zA-Z0-9._-]+|trang-chu|tai-game)\.(?:css|js))(\?v=[^""']*)?",
                    "$1?v=" + ver);
                var htmlBytes = Encoding.UTF8.GetBytes(htmlText);
                res.ContentLength = htmlBytes.Length;
                await res.Body.WriteAsync(htmlBytes, 0, htmlBytes.Length);
                return;
            }

            var rangeHeader = ctx.Request.Headers["Range"].ToString();
            if (string.IsNullOrEmpty(rangeHeader) && CompressibleExtensions.Contains(ext) && fi.Length >= 1024)
            {
                var acceptEnc = ctx.Request.Headers["Accept-Encoding"].ToString();
                bool wantsBr = acceptEnc.Contains("br", StringComparison.OrdinalIgnoreCase);
                bool wantsGz = acceptEnc.Contains("gzip", StringComparison.OrdinalIgnoreCase);
                if (wantsBr || wantsGz)
                {
                    var cached = GetOrBuildCompressed(fullPath, etag);
                    var payload = wantsBr ? cached.Br : cached.Gz;
                    res.Headers["Content-Encoding"] = wantsBr ? "br" : "gzip";
                    res.Headers["Vary"] = "Accept-Encoding";
                    res.ContentLength = payload.Length;
                    await res.Body.WriteAsync(payload, 0, payload.Length);
                    return;
                }
            }

            if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes="))
            {
                var parts = rangeHeader.Substring(6).Split('-');
                long start = long.TryParse(parts[0], out var s) ? s : 0;
                long end = (parts.Length > 1 && long.TryParse(parts[1], out var e)) ? Math.Min(e, fi.Length - 1) : fi.Length - 1;
                if (start <= end && start < fi.Length)
                {
                    long len = end - start + 1;
                    res.StatusCode = 206;
                    res.Headers["Content-Range"] = $"bytes {start}-{end}/{fi.Length}";
                    res.ContentLength = len;
                    await using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    fs.Seek(start, SeekOrigin.Begin);
                    var buf = new byte[64 * 1024];
                    long remaining = len;
                    while (remaining > 0)
                    {
                        int read = await fs.ReadAsync(buf, 0, (int)Math.Min(buf.Length, remaining));
                        if (read <= 0) break;
                        await res.Body.WriteAsync(buf, 0, read);
                        remaining -= read;
                    }
                    return;
                }
            }

            res.ContentLength = fi.Length;
            await res.SendFileAsync(fullPath);
        }

        private static object BuildSupabaseUser(Model.Character.Player p)
        {
            return new
            {
                id = p.Uid,
                aud = "authenticated",
                role = "authenticated",
                email = p.Email,
                is_anonymous = p.IsGuest,
                email_confirmed_at = DateTime.UtcNow.ToString("O"),
                user_metadata = new { username = p.Username },
                app_metadata = new { provider = p.IsGuest ? "anonymous" : "email", providers = new[] { p.IsGuest ? "anonymous" : "email" } },
                created_at = DateTime.UtcNow.ToString("O")
            };
        }

        private static object BuildSupabaseSession(Model.Character.Player p)
        {
            long expiresAt = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
            return new
            {
                access_token = p.AccessToken,
                token_type = "bearer",
                expires_in = 30 * 24 * 3600,
                expires_at = expiresAt,
                refresh_token = p.RefreshToken,
                user = BuildSupabaseUser(p)
            };
        }

        private static string ExtractBearerToken(HttpRequest req)
        {
            var auth = req.Headers["Authorization"].ToString();
            if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return auth.Substring(7).Trim();
            return "";
        }

        private static async Task<JObject> ReadJsonBodyAsync(HttpRequest req)
        {
            using var reader = new StreamReader(req.Body, Encoding.UTF8);
            var raw = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(raw)) return new JObject();
            try { return JObject.Parse(raw); }
            catch { return new JObject(); }
        }

        private static async Task WriteJsonAsync(HttpResponse res, int status, object obj)
        {
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            res.Headers["Cache-Control"] = "no-store";
            await res.WriteAsync(JsonConvert.SerializeObject(obj));
        }

        private static Task WriteAuthErrorAsync(HttpResponse res, int status, string message)
        {
            return WriteJsonAsync(res, status, new
            {
                error = "auth_error",
                error_description = message,
                msg = message,
                message = message
            });
        }
    }
}

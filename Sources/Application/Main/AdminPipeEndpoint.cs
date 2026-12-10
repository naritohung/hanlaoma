using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;

namespace TuTien2D_Server.Application.Main
{
    public sealed class ArtSpec
    {
        [JsonProperty("p")] public string P { get; set; } = "";
        [JsonProperty("fw")] public int Fw { get; set; }
        [JsonProperty("fh")] public int Fh { get; set; }
    }

    public sealed class MapThemeSpec
    {
        [JsonProperty("bg")] public string Bg { get; set; } = "#1b3a2b";
        [JsonProperty("grid")] public string Grid { get; set; } = "#254d39";
        [JsonProperty("accent")] public string Accent { get; set; } = "#34d399";
        [JsonProperty("label")] public string Label { get; set; } = "Linh Sơn";
    }

    /// <summary>
    /// Đầu cuối quản trị CHỈ CHẠY CỤC BỘ qua Windows Named Pipe (y hệt Nro.Host/AdminEndpoint.cs bên 7VNR).
    /// KHÔNG mở bất kỳ cổng HTTP/Web nào ra ngoài mạng — tuyệt đối không thể bị quét hay hack từ Internet.
    /// </summary>
    public sealed class AdminPipeEndpoint
    {
        public const string PipeName = "TuTien2D_AdminPipe_v1";
        private CancellationTokenSource _cts;
        private Task _loopTask;

        private static Dictionary<string, ArtSpec> _itemIcons;
        private static Dictionary<string, ArtSpec> _enemyIcons;
        private static Dictionary<string, ArtSpec> _skillIcons;
        private static Dictionary<string, ArtSpec> _costumeIcons;
        private static Dictionary<string, MapThemeSpec> _mapThemes;
        private static List<object> _cachedResEntries;
        private static readonly object _resLock = new();

        public void Start()
        {
            if (_loopTask != null) return;
            EnsureAssetMapLoaded();
            _cts = new CancellationTokenSource();
            _loopTask = Task.Run(() => ListenLoopAsync(_cts.Token));
        }

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            _loopTask = null;
        }

        private static void EnsureAssetMapLoaded()
        {
            lock (_resLock)
            {
                if (_itemIcons != null) return;
                _itemIcons = new Dictionary<string, ArtSpec>(StringComparer.OrdinalIgnoreCase);
                _enemyIcons = new Dictionary<string, ArtSpec>(StringComparer.OrdinalIgnoreCase);
                _skillIcons = new Dictionary<string, ArtSpec>(StringComparer.OrdinalIgnoreCase);
                _costumeIcons = new Dictionary<string, ArtSpec>(StringComparer.OrdinalIgnoreCase);
                _mapThemes = new Dictionary<string, MapThemeSpec>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var mapPath = ServerUtils.ProjectDir(Path.Combine("RES", "asset-map.json"));
                    if (File.Exists(mapPath))
                    {
                        var jo = JObject.Parse(File.ReadAllText(mapPath, Encoding.UTF8));
                        LoadArtDict(jo["items"] as JObject, _itemIcons);
                        LoadArtDict(jo["enemies"] as JObject, _enemyIcons);
                        LoadArtDict(jo["skills"] as JObject, _skillIcons);
                        LoadArtDict(jo["costumes"] as JObject, _costumeIcons);
                        if (jo["mapsTheme"] is JObject mt)
                        {
                            foreach (var p in mt.Properties())
                            {
                                var spec = p.Value.ToObject<MapThemeSpec>();
                                if (spec != null) _mapThemes[p.Name] = spec;
                            }
                        }
                    }
                }
                catch { }
            }
        }

        private static void LoadArtDict(JObject src, Dictionary<string, ArtSpec> dst)
        {
            if (src == null) return;
            foreach (var p in src.Properties())
            {
                if (p.Value.Type == JTokenType.String)
                    dst[p.Name] = new ArtSpec { P = p.Value.ToString() };
                else if (p.Value is JObject o)
                    dst[p.Name] = new ArtSpec { P = o.Value<string>("p") ?? "", Fw = o.Value<int?>("fw") ?? 0, Fh = o.Value<int?>("fh") ?? 0 };
            }
        }

        private static ArtSpec GetItemArt(string id)
        {
            EnsureAssetMapLoaded();
            if (!string.IsNullOrEmpty(id) && _itemIcons.TryGetValue(id, out var a)) return a;
            return null;
        }

        private static ArtSpec GetEnemyArt(string id)
        {
            EnsureAssetMapLoaded();
            if (!string.IsNullOrEmpty(id) && _enemyIcons.TryGetValue(id, out var a)) return a;
            return null;
        }

        private static ArtSpec GetSkillArt(string id)
        {
            EnsureAssetMapLoaded();
            if (!string.IsNullOrEmpty(id) && _skillIcons.TryGetValue(id, out var a)) return a;
            return null;
        }

        private static ArtSpec ResolveCharacterAvatar(JObject saveData)
        {
            EnsureAssetMapLoaded();
            if (_costumeIcons.Count == 0) return null;
            string outfit = "";
            string gender = "male";
            try
            {
                if (saveData != null)
                {
                    var eq = saveData["equip"] as JObject;
                    var look = saveData["appearance"] as JObject ?? saveData["char"] as JObject ?? saveData["profile"] as JObject;
                    outfit = eq?.Value<string>("ao")
                        ?? eq?.Value<string>("skin")
                        ?? look?.Value<string>("outfit")
                        ?? saveData.Value<string>("outfit")
                        ?? "";
                    gender = (look?.Value<string>("gender") ?? saveData.Value<string>("gender") ?? "male").ToLowerInvariant();
                }
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(outfit))
            {
                var key = outfit.Trim().ToLowerInvariant().Replace('-', '_');
                if (_costumeIcons.TryGetValue(key, out var exact)) return exact;
                var partial = _costumeIcons.FirstOrDefault(kv => !kv.Key.StartsWith("_") && (kv.Key.Contains(key) || key.Contains(kv.Key)));
                if (partial.Value != null) return partial.Value;
            }

            if (gender == "female" && _costumeIcons.TryGetValue("_default_female", out var fem)) return fem;
            if (_costumeIcons.TryGetValue("_default_male", out var mal)) return mal;
            return _costumeIcons.Values.FirstOrDefault();
        }

        private static MapThemeSpec GetMapTheme(string mapId)
        {
            EnsureAssetMapLoaded();
            if (!string.IsNullOrEmpty(mapId) && _mapThemes.TryGetValue(mapId, out var t)) return t;
            return new MapThemeSpec();
        }

        private async Task ListenLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);

                    using var reader = new StreamReader(pipe, Encoding.UTF8, false, 8192, leaveOpen: true);
                    using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true };

                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    string replyJson;
                    try
                    {
                        var req = JObject.Parse(line);
                        var method = (req.Value<string>("method") ?? "GET").ToUpperInvariant();
                        var rawPath = req.Value<string>("path") ?? "/";
                        var body = req["body"] as JObject ?? new JObject();
                        var (status, data) = Dispatch(method, rawPath, body);
                        replyJson = JsonConvert.SerializeObject(new { status, data });
                    }
                    catch (Exception ex)
                    {
                        replyJson = JsonConvert.SerializeObject(new { status = 500, data = new { ok = false, error = ex.Message } });
                    }

                    await writer.WriteLineAsync(replyJson).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
                catch
                {
                    try { await Task.Delay(150, ct).ConfigureAwait(false); } catch { return; }
                }
            }
        }

        private static (int status, object data) Dispatch(string method, string rawPath, JObject body)
        {
            string path = rawPath;
            string queryQ = "";
            string queryCat = "";
            int qIdx = rawPath.IndexOf('?');
            if (qIdx >= 0)
            {
                path = rawPath.Substring(0, qIdx);
                var qs = rawPath.Substring(qIdx + 1);
                foreach (var part in qs.Split('&'))
                {
                    var kv = part.Split('=', 2);
                    if (kv.Length == 2)
                    {
                        if (kv[0].Equals("q", StringComparison.OrdinalIgnoreCase))
                            queryQ = Uri.UnescapeDataString(kv[1]).Trim();
                        else if (kv[0].Equals("cat", StringComparison.OrdinalIgnoreCase))
                            queryCat = Uri.UnescapeDataString(kv[1]).Trim();
                    }
                }
            }

            if (method == "GET" && path.Equals("/api/admin/ping", StringComparison.OrdinalIgnoreCase))
                return (200, new { ok = true, server = DatabaseManager.Manager.gI().ServerName });

            if (method == "GET" && path.Equals("/api/admin/site-config", StringComparison.OrdinalIgnoreCase))
                return (200, new { ok = true, website = SiteConfigStore.ReadWebsite() });

            if (method == "POST" && path.Equals("/api/admin/site-config", StringComparison.OrdinalIgnoreCase))
            {
                var webObj = body["website"] as JObject ?? body;
                var (ok, err, saved) = SiteConfigStore.SaveWebsite(webObj);
                if (!ok) return (400, new { ok = false, error = err });
                return (200, new { ok = true, website = saved, message = "Đã lưu cấu hình Website & Link Cộng Đồng vào config.json!" });
            }

            if (method == "GET" && path.Equals("/api/admin/rates-config", StringComparison.OrdinalIgnoreCase))
            {
                var cfg = RatesConfigStore.Get();
                var forgeRecipes = Cache.Gi().ForgeRecipes.Values
                    .OrderBy(r => r.Stones)
                    .Select(r => new
                    {
                        id = r.Id,
                        name = !string.IsNullOrWhiteSpace(r.Name) ? r.Name : (Cache.Gi().Items.TryGetValue(r.Id, out var it) ? it.Name : r.Id),
                        stones = r.Stones,
                        ore = r.Ore,
                        requireRealm = r.RequireRealm ?? "",
                        icon = GetItemArt(r.Id)
                    })
                    .ToList();
                return (200, new { ok = true, config = cfg, forgeRecipes });
            }

            if (method == "POST" && path.Equals("/api/admin/rates-config/save", StringComparison.OrdinalIgnoreCase))
            {
                var cfgObj = body["config"] as JObject ?? body;
                var (ok, err, saved) = RatesConfigStore.Save(cfgObj);
                if (!ok) return (400, new { ok = false, error = err });
                ClientManager.Gi().SendMessageCharacter(Service.RatesConfig(RatesConfigStore.BuildClientPayload()));
                Server.Gi().Logger.Print("[Panel] Updated RatesConfigStore (Gacha / ThanBinh / Boxes / Upgrade) and pushed to online players.");
                return (200, new { ok = true, config = saved, message = "Đã lưu & áp dụng ngay cấu hình Vòng Quay / Đập Đồ tới toàn bộ người chơi!" });
            }

            if (method == "POST" && path.Equals("/api/admin/rates-config/reset", StringComparison.OrdinalIgnoreCase))
            {
                var def = RatesConfigStore.ResetToDefaults();
                ClientManager.Gi().SendMessageCharacter(Service.RatesConfig(RatesConfigStore.BuildClientPayload()));
                Server.Gi().Logger.Print("[Panel] Reset RatesConfigStore to defaults.");
                return (200, new { ok = true, config = def, message = "Đã khôi phục cấu hình Vòng Quay & Đập Đồ về mặc định!" });
            }

            if (method == "POST" && path.Equals("/api/admin/characters/unstuck", StringComparison.OrdinalIgnoreCase))
            {
                int userId = body.Value<int?>("userId") ?? 0;
                var live = ClientManager.Gi().GetCharacter(userId.ToString());
                var ch = live ?? CharacterDB.GetByUserId(userId);
                if (ch == null) return (404, new { ok = false, error = "Không tìm thấy nhân vật." });
                var tv = Cache.Gi().GetMap("tan_vien");
                int tile = Cache.Gi().TileSize;
                int sx = (tv?.Spawn?.Tx ?? 8) * tile + tile / 2;
                int sy = (tv?.Spawn?.Ty ?? 26) * tile + tile - 4;
                ch.Fly = 0;
                ch.LastMoveAtMs = 0;
                if (live != null)
                {
                    MapManager.Gi().JoinMap(live, "tan_vien", 1, sx, sy, 0);
                    live.CharacterHandler.SendMessage(Service.Toast("[Quản Trị] Đã đưa ngươi thoát kẹt về Chân Núi Tản Viên!"));
                }
                else
                {
                    ch.MapId = "tan_vien";
                    ch.ZoneId = 1;
                    ch.X = sx;
                    ch.Y = sy;
                }
                CharacterDB.Update(ch);
                return (200, new { ok = true, message = $"Đã đưa `{ch.Name}` thoát kẹt về Chân Núi Tản Viên!" });
            }

            if (method == "GET" && path.Equals("/api/admin/snapshot", StringComparison.OrdinalIgnoreCase))
                return (200, BuildSnapshot());

            if (method == "POST" && path.Equals("/api/admin/broadcast", StringComparison.OrdinalIgnoreCase))
            {
                var text = (body.Value<string>("text") ?? "").Trim();
                if (string.IsNullOrEmpty(text)) return (400, new { ok = false, error = "Nội dung thông báo rỗng." });
                ClientManager.Gi().SendMessageCharacter(Service.Toast($"[HỆ THỐNG] {text}"));
                ClientManager.Gi().SendMessageCharacter(Service.WorldChat("0", "[HỆ THỐNG]", text));
                Server.Gi().Logger.Print($"[Panel] Broadcast: {text}");
                return (200, new { ok = true, message = "Đã phát thông báo tới toàn bộ người chơi online." });
            }

            if (method == "POST" && path.Equals("/api/admin/rates", StringComparison.OrdinalIgnoreCase))
            {
                int expUp = Math.Clamp(body.Value<int?>("expUp") ?? 1, 1, 100);
                int stoneUp = Math.Clamp(body.Value<int?>("stoneUp") ?? 1, 1, 100);
                DatabaseManager.Manager.gI().ExpUp = expUp;
                DatabaseManager.Manager.gI().StoneUp = stoneUp;
                foreach (var ch in ClientManager.Gi().Characters.Values) ch.CharacterHandler.SendMessage(Service.Cs(ch));
                ClientManager.Gi().SendMessageCharacter(Service.Toast($"[Sự Kiện] Hệ số máy chủ cập nhật: EXP x{expUp} · Linh Thạch x{stoneUp}!"));
                return (200, new { ok = true, expUp, stoneUp });
            }

            if (method == "POST" && path.Equals("/api/admin/save-all", StringComparison.OrdinalIgnoreCase))
            {
                ClientManager.Gi().SaveAllCharacters(forceAll: true);
                if (body.Value<bool?>("gc") == true) { GC.Collect(); GC.WaitForPendingFinalizers(); }
                return (200, new { ok = true, message = "Đã lưu toàn bộ nhân vật xuống MySQL!" });
            }

            if (method == "POST" && path.Equals("/api/admin/maintenance", StringComparison.OrdinalIgnoreCase))
            {
                if (body.Value<bool?>("cancel") == true)
                {
                    Maintenance.Gi().Cancel();
                    return (200, new { ok = true, message = "Đã hủy lịch bảo trì." });
                }
                int mins = Math.Clamp(body.Value<int?>("minutes") ?? 5, 1, 120);
                Maintenance.Gi().Start(mins);
                return (200, new { ok = true, message = $"Đã bật đếm ngược bảo trì {mins} phút." });
            }

            if (method == "POST" && path.Equals("/api/admin/kick-all", StringComparison.OrdinalIgnoreCase))
            {
                ClientManager.Gi().ClearSessionNull();
                return (200, new { ok = true, message = "Đã ngắt toàn bộ phiên đang kết nối." });
            }

            if (method == "GET" && path.Equals("/api/admin/users", StringComparison.OrdinalIgnoreCase))
                return (200, new { ok = true, rows = QueryUsers(queryQ) });

            if (method == "POST" && path.Equals("/api/admin/users/create", StringComparison.OrdinalIgnoreCase))
            {
                var u = (body.Value<string>("username") ?? "").Trim();
                var p = body.Value<string>("password") ?? "";
                int role = (body.Value<int?>("role") ?? 0) == 1 ? 1 : 0;
                var (created, err) = UserDB.Register(u, p, "127.0.0.1", isGuest: false);
                if (created == null) return (400, new { ok = false, error = err ?? "Không tạo được tài khoản." });
                if (role == 1) UserDB.SetRole(created.Id, 1);
                return (200, new { ok = true, id = created.Id, message = $"Đã tạo tài khoản `{created.Username}`." });
            }

            if (method == "POST" && path.Equals("/api/admin/users/update", StringComparison.OrdinalIgnoreCase))
            {
                int id = body.Value<int?>("id") ?? 0;
                if (id <= 0) return (400, new { ok = false, error = "Thiếu ID tài khoản." });
                var newPass = body.Value<string>("password");
                int? newRole = body.Value<int?>("role");
                int? newBan = body.Value<int?>("ban");
                var banReason = body.Value<string>("banReason");

                using (var conn = DbContext.gI().OpenAccount())
                using (var cmd = conn.CreateCommand())
                {
                    var sets = new List<string>();
                    if (!string.IsNullOrEmpty(newPass)) { sets.Add("`password`=@pass"); cmd.Parameters.AddWithValue("@pass", newPass); }
                    if (newRole.HasValue) { sets.Add("`role`=@role"); cmd.Parameters.AddWithValue("@role", newRole.Value == 1 ? 1 : 0); }
                    if (newBan.HasValue)
                    {
                        sets.Add("`ban`=@ban"); cmd.Parameters.AddWithValue("@ban", newBan.Value == 1 ? 1 : 0);
                        sets.Add("`ban_reason`=@br"); cmd.Parameters.AddWithValue("@br", string.IsNullOrWhiteSpace(banReason) ? (object)DBNull.Value : banReason.Trim());
                    }
                    if (sets.Count > 0)
                    {
                        cmd.CommandText = $"UPDATE `users` SET {string.Join(", ", sets)} WHERE `id`=@id;";
                        cmd.Parameters.AddWithValue("@id", id);
                        cmd.ExecuteNonQuery();
                    }
                }
                if (newBan == 1 && ClientManager.Gi().Players.TryGetValue(id.ToString(), out var onlineP) && onlineP.Session != null)
                {
                    onlineP.Session.SendMessage(Service.Err("kicked", string.IsNullOrWhiteSpace(banReason) ? "Tài khoản đã bị khóa." : banReason));
                    ClientManager.Gi().KickSession(onlineP.Session);
                }
                if (newRole.HasValue && ClientManager.Gi().Players.TryGetValue(id.ToString(), out var op2))
                    op2.Role = newRole.Value == 1 ? 1 : 0;
                return (200, new { ok = true, message = $"Đã cập nhật tài khoản #{id}." });
            }

            if (method == "POST" && path.Equals("/api/admin/users/delete", StringComparison.OrdinalIgnoreCase))
            {
                int id = body.Value<int?>("id") ?? 0;
                if (id <= 0) return (400, new { ok = false, error = "Thiếu ID tài khoản hợp lệ." });
                if (ClientManager.Gi().Players.TryGetValue(id.ToString(), out var onlineP) && onlineP.Session != null)
                {
                    onlineP.Session.SendMessage(Service.Err("kicked", "Tài khoản đã bị xóa."));
                    ClientManager.Gi().KickSession(onlineP.Session);
                }
                UserDB.DeleteUser(id);
                return (200, new { ok = true, message = $"Đã xóa tài khoản #{id}." });
            }

            if (method == "GET" && path.Equals("/api/admin/characters", StringComparison.OrdinalIgnoreCase))
                return (200, new { ok = true, rows = QueryCharacters(queryQ) });

            if (method == "POST" && path.Equals("/api/admin/characters/update", StringComparison.OrdinalIgnoreCase))
            {
                int userId = body.Value<int?>("userId") ?? 0;
                var live = ClientManager.Gi().GetCharacter(userId.ToString());
                var ch = live ?? CharacterDB.GetByUserId(userId);
                if (ch == null) return (404, new { ok = false, error = "Không tìm thấy nhân vật." });

                string targetRealmId = body.Value<string>("realmId");
                if (string.IsNullOrWhiteSpace(targetRealmId) && body["realmIndex"] != null && int.TryParse(body["realmIndex"].ToString(), out var rIdxReq))
                {
                    var realms = Cache.Gi().Realms;
                    if (realms != null && realms.Count > 0)
                        targetRealmId = realms[Math.Clamp(rIdxReq, 0, realms.Count - 1)].Id;
                }

                int parsedStage = 0;
                bool hasStage = body["stage"] != null && int.TryParse(body["stage"].ToString(), out parsedStage);
                int newStage = hasStage ? Math.Clamp(parsedStage, 0, 42) : (ch.SaveData.Value<int?>("stage") ?? 0);
                bool syncQuestFlags = body.Value<bool?>("syncQuestFlags") == true;
                bool autoRealmForStage = body.Value<bool?>("autoRealmForStage") == true;

                if (hasStage && autoRealmForStage && string.IsNullOrWhiteSpace(targetRealmId))
                {
                    targetRealmId = RecommendedRealmForStage(newStage);
                }

                if (!string.IsNullOrWhiteSpace(targetRealmId) && Cache.Gi().RealmsById.ContainsKey(targetRealmId))
                {
                    ch.RealmId = targetRealmId;
                    var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                    int newIdx = Cache.Gi().GetRealmIndex(targetRealmId);
                    if (newIdx <= Cache.Gi().GetRealmIndex("truc_co_1"))
                    {
                        flags.Remove("thang_tam_kiep");
                    }
                    if (newIdx <= Cache.Gi().GetRealmIndex("truc_co_2"))
                    {
                        flags.Remove("thang_tam_kiep_hau_ky");
                        flags.Remove("tam_kiep_hau_ky_thua");
                    }
                    if (newIdx <= Cache.Gi().GetRealmIndex("gia_dan"))
                    {
                        flags.Remove("thang_tam_kiep_ket_dan");
                        flags.Remove("tam_kiep_ket_dan_thua");
                    }
                }
                if (body["exp"] != null && long.TryParse(body["exp"].ToString(), out var exp)) ch.Exp = Math.Max(0, exp);
                if (body["stones"] != null && long.TryParse(body["stones"].ToString(), out var stones)) ch.Stones = Math.Max(0, stones);
                if (hasStage)
                {
                    ApplyAdminQuestStage(ch, newStage, syncQuestFlags);
                }
                ch.RecalculateStats(refill: body.Value<bool?>("refillHp") == true);

                var targetMap = body.Value<string>("mapId");
                if (!string.IsNullOrWhiteSpace(targetMap) && Cache.Gi().Maps.ContainsKey(targetMap) && targetMap != ch.MapId)
                {
                    if (live != null) MapManager.Gi().JoinMap(live, targetMap);
                    else
                    {
                        var m = Cache.Gi().GetMap(targetMap);
                        int tile = Cache.Gi().TileSize;
                        ch.MapId = targetMap;
                        ch.X = (m?.Spawn?.Tx ?? 8) * tile + tile / 2;
                        ch.Y = (m?.Spawn?.Ty ?? 26) * tile + tile - 4;
                    }
                }
                ch.Dirty = true;
                CharacterDB.Update(ch);
                var realmObj = Cache.Gi().GetRealm(ch.RealmId);
                if (live != null)
                {
                    live.CharacterHandler.SendMessage(Service.Cs(live));
                    live.CharacterHandler.PushState("admin_edit");
                    string toastMsg = hasStage
                        ? $"[Quản Trị] Đã chỉnh Nhiệm vụ về GĐ {newStage} · Lv.{realmObj.Index} ({realmObj.Name})."
                        : "[Quản Trị] Chỉ số nhân vật của ngươi vừa được cập nhật.";
                    live.CharacterHandler.SendMessage(Service.Toast(toastMsg));
                }
                return (200, new
                {
                    ok = true,
                    message = $"Đã cập nhật `{ch.Name}` (GĐ {ch.SaveData.Value<int?>("stage") ?? 0} · Lv.{realmObj.Index} {realmObj.Name})."
                });
            }

            if (method == "POST" && path.Equals("/api/admin/characters/give-item", StringComparison.OrdinalIgnoreCase))
            {
                int userId = body.Value<int?>("userId") ?? 0;
                var itemId = (body.Value<string>("itemId") ?? "").Trim();
                int qty = Math.Clamp(body.Value<int?>("qty") ?? 1, 1, 9999);
                if (userId <= 0 || !Cache.Gi().Items.TryGetValue(itemId, out var tpl))
                    return (400, new { ok = false, error = "Thiếu userId hoặc mã vật phẩm không hợp lệ." });

                var live = ClientManager.Gi().GetCharacter(userId.ToString());
                var ch = live ?? CharacterDB.GetByUserId(userId);
                if (ch == null) return (404, new { ok = false, error = "Không tìm thấy nhân vật." });
                ItemHandler.AddBagItem(ch, itemId, qty);
                CharacterDB.Update(ch);
                if (live != null)
                {
                    live.CharacterHandler.PushState("admin_gift");
                    live.CharacterHandler.SendMessage(Service.Toast($"[Quản Trị] Ngươi nhận được {tpl.Name} x{qty}!"));
                }
                return (200, new { ok = true, message = $"Đã gửi {tpl.Name} x{qty} cho `{ch.Name}`." });
            }

            if (method == "POST" && path.Equals("/api/admin/characters/kick", StringComparison.OrdinalIgnoreCase))
            {
                int sessionId = body.Value<int?>("sessionId") ?? 0;
                int userId = body.Value<int?>("userId") ?? 0;
                if (sessionId > 0 && ClientManager.Gi().Sessions.TryGetValue(sessionId, out var s))
                {
                    s.SendMessage(Service.Err("kicked", "Bạn đã bị ngắt kết nối bởi Quản trị viên."));
                    ClientManager.Gi().KickSession(s);
                }
                else if (userId > 0 && ClientManager.Gi().Players.TryGetValue(userId.ToString(), out var p) && p.Session != null)
                {
                    p.Session.SendMessage(Service.Err("kicked", "Bạn đã bị ngắt kết nối bởi Quản trị viên."));
                    ClientManager.Gi().KickSession(p.Session);
                }
                return (200, new { ok = true, message = "Đã kick phiên người chơi." });
            }

            if (method == "GET" && path.Equals("/api/admin/bosses", StringComparison.OrdinalIgnoreCase))
            {
                var raw = Server.Gi().BossRun?.GetBossBoards() ?? new List<object>();
                var enriched = new List<object>(raw.Count);
                foreach (var b in raw)
                {
                    var jo = JObject.FromObject(b);
                    var defId = jo.Value<string>("type") ?? jo.Value<string>("defId") ?? jo.Value<string>("id") ?? "";
                    var shortId = defId.Contains(':') ? defId.Split(':').Last() : defId;
                    var art = GetEnemyArt(shortId);
                    jo["icon"] = art != null ? JToken.FromObject(art) : null;
                    enriched.Add(jo);
                }
                return (200, new { ok = true, rows = enriched });
            }

            if (method == "POST" && path.Equals("/api/admin/bosses/respawn", StringComparison.OrdinalIgnoreCase))
            {
                bool all = body.Value<bool?>("all") == true;
                var id = body.Value<string>("id") ?? "";
                int count = Server.Gi().BossRun?.RespawnBoss(id, all) ?? 0;
                return (200, new { ok = true, count, message = $"Đã triệu hồi {count} Boss." });
            }

            if (method == "GET" && path.Equals("/api/admin/giftcodes", StringComparison.OrdinalIgnoreCase))
                return (200, new { ok = true, rows = QueryGiftcodes() });

            if (method == "POST" && path.Equals("/api/admin/giftcodes/save", StringComparison.OrdinalIgnoreCase))
            {
                int id = body.Value<int?>("id") ?? 0;
                var code = (body.Value<string>("code") ?? "").Trim().ToUpperInvariant();
                int stones = Math.Max(0, body.Value<int?>("stones") ?? 0);
                int exp = Math.Max(0, body.Value<int?>("exp") ?? 0);
                int maxUses = Math.Max(1, body.Value<int?>("maxUses") ?? 1000);
                int active = (body.Value<int?>("active") ?? 1) == 1 ? 1 : 0;
                var itemsJson = string.IsNullOrWhiteSpace(body.Value<string>("itemsJson")) ? "{}" : body.Value<string>("itemsJson").Trim();
                if (string.IsNullOrEmpty(code)) return (400, new { ok = false, error = "Mã Giftcode không được rỗng." });
                try { JObject.Parse(itemsJson); } catch { return (400, new { ok = false, error = "itemsJson không đúng định dạng JSON." }); }

                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                if (id > 0)
                {
                    cmd.CommandText = "UPDATE `giftcodes` SET `code`=@c, `stones`=@s, `exp`=@e, `items_json`=@ij, `max_uses`=@m, `active`=@a WHERE `id`=@id;";
                    cmd.Parameters.AddWithValue("@id", id);
                }
                else
                {
                    cmd.CommandText = "INSERT INTO `giftcodes` (`code`, `stones`, `exp`, `items_json`, `max_uses`, `active`) VALUES (@c, @s, @e, @ij, @m, @a);";
                }
                cmd.Parameters.AddWithValue("@c", code);
                cmd.Parameters.AddWithValue("@s", stones);
                cmd.Parameters.AddWithValue("@e", exp);
                cmd.Parameters.AddWithValue("@ij", itemsJson);
                cmd.Parameters.AddWithValue("@m", maxUses);
                cmd.Parameters.AddWithValue("@a", active);
                cmd.ExecuteNonQuery();
                return (200, new { ok = true, message = $"Đã lưu Giftcode `{code}`." });
            }

            if (method == "POST" && path.Equals("/api/admin/giftcodes/delete", StringComparison.OrdinalIgnoreCase))
            {
                int id = body.Value<int?>("id") ?? 0;
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM `giftcodes` WHERE `id`=@id;";
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
                return (200, new { ok = true, message = $"Đã xóa Giftcode #{id}." });
            }

            if (method == "GET" && path.Equals("/api/admin/sects", StringComparison.OrdinalIgnoreCase))
            {
                var rows = SectManager.Gi().Sects.Values.Select(s => new
                {
                    id = s.Id, name = s.Name, phe = s.Phe, leaderId = s.LeaderUid,
                    level = s.Level, exp = s.Exp, slogan = s.Slogan, memberCount = s.Members.Count
                }).ToList();
                return (200, new { ok = true, rows });
            }

            if (method == "POST" && path.Equals("/api/admin/sects/delete", StringComparison.OrdinalIgnoreCase))
            {
                int id = body.Value<int?>("id") ?? 0;
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE `characters` SET `sect_id`=NULL, `sect_role`=NULL WHERE `sect_id`=@id; DELETE FROM `sects` WHERE `id`=@id;";
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
                SectManager.Gi().Sects.TryRemove(id, out _);
                return (200, new { ok = true, message = $"Đã giải tán Tông Môn #{id}." });
            }

            if (method == "GET" && path.Equals("/api/admin/gamedata", StringComparison.OrdinalIgnoreCase))
            {
                var c = Cache.Gi();
                int tile = Math.Max(16, c.TileSize);
                return (200, new
                {
                    ok = true,
                    realms = c.Realms.Select(r => new
                    {
                        index = r.Index, id = r.Id, name = r.Name,
                        hpMax = r.HpMax, mpMax = r.MpMax, spMax = r.SpMax, bpMax = r.BpMax,
                        expMax = r.ExpMax, canMeditate = r.CanMeditate
                    }).ToList(),
                    maps = c.Maps.Values.Select(m =>
                    {
                        var liveMap = MapManager.Gi().GetMap(m.Id);
                        var livePlayers = liveMap != null
                            ? liveMap.Zones.SelectMany(z => z.Characters.Values).Select(ch => new { tx = ch.X / tile, ty = ch.Y / tile, name = ch.Name }).ToList()
                            : new List<object>().Select(_ => new { tx = 0, ty = 0, name = "" }).ToList();
                        return new
                        {
                            id = m.Id, name = m.Name, cols = m.Cols, rows = m.Rows,
                            zones = m.Zones, safe = m.Safe,
                            portals = m.Portals.Count, mobs = m.Enemies.Count,
                            players = livePlayers.Count,
                            theme = GetMapTheme(m.Id),
                            spawn = new { tx = m.Spawn?.Tx ?? (m.Cols / 2), ty = m.Spawn?.Ty ?? (m.Rows / 2) },
                            portalPts = m.Portals.Select(p => new { tx = p.Tx, ty = p.Ty, to = p.To ?? "" }).ToList(),
                            mobPts = m.Enemies.Select(sp => new
                            {
                                tx = sp.Tx, ty = sp.Ty,
                                type = sp.Type ?? "",
                                boss = c.Enemies.TryGetValue(sp.Type ?? "", out var def) && def.IsBoss
                            }).ToList(),
                            playerPts = livePlayers
                        };
                    }).ToList(),
                    enemies = c.Enemies.Values.Select(e => new
                    {
                        id = e.Id, name = e.Name, level = e.Level, hp = e.Hp, exp = e.Exp,
                        speed = e.Speed, contactDmg = e.ContactDmg, isBoss = e.IsBoss,
                        respawnSec = e.RespawnSec, icon = GetEnemyArt(e.Id)
                    }).ToList(),
                    items = c.Items.Values.Select(i =>
                    {
                        var soD = (c.SoStats?["d"] as JObject)?[i.Id] as JObject;
                        JObject opts = new JObject();
                        if (soD != null) opts = (JObject)soD.DeepClone();
                        if (!string.IsNullOrWhiteSpace(i.OptionsJson))
                        {
                            try { opts = JObject.Parse(i.OptionsJson); } catch { }
                        }
                        int spBonus = opts.Value<int?>("spBonus") ?? 0;
                        double mpRegen = opts.Value<double?>("mpRegen") ?? 0;
                        double spRegen = opts.Value<double?>("spRegen") ?? 0;
                        return new
                        {
                            id = i.Id, name = i.Name, slot = i.Slot ?? "", type = i.Type ?? "",
                            price = i.Price, sell = i.Sell,
                            atkBonus = i.AtkBonus, hpBonus = i.HpBonus, mpBonus = i.MpBonus, bpBonus = i.BpBonus,
                            healHp = i.HealHp, healMp = i.HealMp,
                            spBonus, mpRegen, spRegen,
                            options = opts,
                            requireRealm = i.RequireRealm ?? "", icon = GetItemArt(i.Id)
                        };
                    }).ToList(),
                    skills = c.Skills.Values.Select(sk => new
                    {
                        id = sk.Id, name = sk.Name, mpCost = sk.MpCost,
                        cooldownSec = sk.Cd, dmgMul = sk.Power, range = sk.Range,
                        icon = GetSkillArt(sk.Id)
                    }).ToList()
                });
            }

            if (method == "GET" && path.Equals("/api/admin/res", StringComparison.OrdinalIgnoreCase))
                return (200, QueryResources(queryCat, queryQ));

            if (method == "POST" && path.Equals("/api/admin/gamedata/reload", StringComparison.OrdinalIgnoreCase))
            {
                GameTemplateDB.LoadAllIntoCache();
                foreach (var ch in ClientManager.Gi().Characters.Values) { ch.RecalculateStats(); ch.CharacterHandler.SendMessage(Service.Cs(ch)); }
                return (200, new { ok = true, message = "Đã nạp lại toàn bộ dữ liệu game từ MySQL `tutien2d`!" });
            }

            if (method == "POST" && path.Equals("/api/admin/gamedata/update-item", StringComparison.OrdinalIgnoreCase))
            {
                var id = (body.Value<string>("id") ?? "").Trim();
                if (!Cache.Gi().Items.TryGetValue(id, out var it)) return (404, new { ok = false, error = "Không tìm thấy vật phẩm." });
                it.Name = (body.Value<string>("name") ?? it.Name).Trim();
                if (body["slot"] != null) it.Slot = (body.Value<string>("slot") ?? "").Trim();
                if (body["type"] != null) it.Type = (body.Value<string>("type") ?? "").Trim();
                if (body["requireRealm"] != null) it.RequireRealm = (body.Value<string>("requireRealm") ?? "").Trim();
                it.Price = Math.Max(0, body.Value<int?>("price") ?? it.Price);
                it.Sell = Math.Max(0, body.Value<int?>("sell") ?? it.Sell);
                it.AtkBonus = body.Value<int?>("atkBonus") ?? it.AtkBonus;
                it.HpBonus = body.Value<int?>("hpBonus") ?? it.HpBonus;
                it.MpBonus = body.Value<int?>("mpBonus") ?? it.MpBonus;
                it.BpBonus = body.Value<int?>("bpBonus") ?? it.BpBonus;
                it.HealHp = Math.Max(0, body.Value<int?>("healHp") ?? it.HealHp);
                it.HealMp = Math.Max(0, body.Value<int?>("healMp") ?? it.HealMp);
                if (body["options"] is JObject optObj)
                {
                    it.OptionsJson = optObj.Count > 0 ? optObj.ToString(Formatting.None) : "";
                }
                GameTemplateDB.UpdateItem(it);
                var soMsg = Service.SoAll();
                foreach (var ch in ClientManager.Gi().Characters.Values)
                {
                    ch.RecalculateStats(refill: false);
                    ch.CharacterHandler.SendMessage(soMsg);
                    ch.CharacterHandler.SendMessage(Service.Cs(ch));
                }
                return (200, new { ok = true, message = $"Đã lưu `{it.Name}` vào MySQL & đồng bộ chỉ số trực tiếp!" });
            }

            if (method == "POST" && path.Equals("/api/admin/gamedata/create-item", StringComparison.OrdinalIgnoreCase))
            {
                var id = (body.Value<string>("id") ?? "").Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(id) || id.Length > 60 || !System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z0-9_]+$"))
                    return (400, new { ok = false, error = "Mã ID chỉ gồm chữ thường a-z, số 0-9 và dấu gạch dưới (_)." });
                if (Cache.Gi().Items.ContainsKey(id))
                    return (400, new { ok = false, error = $"Mã vật phẩm `{id}` đã tồn tại." });

                var name = (body.Value<string>("name") ?? "").Trim();
                if (string.IsNullOrWhiteSpace(name))
                    return (400, new { ok = false, error = "Tên vật phẩm không được để trống." });

                var optObj = body["options"] as JObject;
                var newItem = new Model.Data.ItemTemplate
                {
                    Id = id,
                    Name = name,
                    Slot = (body.Value<string>("slot") ?? "").Trim(),
                    Type = (body.Value<string>("type") ?? "vat_pham").Trim(),
                    RequireRealm = (body.Value<string>("requireRealm") ?? "").Trim(),
                    Price = Math.Max(0, body.Value<int?>("price") ?? 0),
                    Sell = Math.Max(0, body.Value<int?>("sell") ?? 0),
                    AtkBonus = body.Value<int?>("atkBonus") ?? 0,
                    HpBonus = body.Value<int?>("hpBonus") ?? 0,
                    MpBonus = body.Value<int?>("mpBonus") ?? 0,
                    BpBonus = body.Value<int?>("bpBonus") ?? 0,
                    HealHp = Math.Max(0, body.Value<int?>("healHp") ?? 0),
                    HealMp = Math.Max(0, body.Value<int?>("healMp") ?? 0),
                    OptionsJson = (optObj != null && optObj.Count > 0) ? optObj.ToString(Formatting.None) : ""
                };
                GameTemplateDB.CreateItem(newItem);
                var soMsg = Service.SoAll();
                foreach (var ch in ClientManager.Gi().Characters.Values)
                    ch.CharacterHandler.SendMessage(soMsg);
                return (200, new { ok = true, message = $"Đã thêm mới `{newItem.Name}` ({newItem.Id}) vào MySQL `game_items`!" });
            }

            if (method == "POST" && path.Equals("/api/admin/gamedata/delete-item", StringComparison.OrdinalIgnoreCase))
            {
                var id = (body.Value<string>("id") ?? "").Trim();
                if (!Cache.Gi().Items.TryGetValue(id, out var it))
                    return (404, new { ok = false, error = "Không tìm thấy vật phẩm." });
                GameTemplateDB.DeleteItem(id);
                return (200, new { ok = true, message = $"Đã xóa vật phẩm `{it.Name}` ({id}) khỏi MySQL!" });
            }

            if (method == "POST" && path.Equals("/api/admin/gamedata/update-monster", StringComparison.OrdinalIgnoreCase))
            {
                var id = (body.Value<string>("id") ?? "").Trim();
                if (!Cache.Gi().Enemies.TryGetValue(id, out var m)) return (404, new { ok = false, error = "Không tìm thấy quái." });
                m.Name = body.Value<string>("name") ?? m.Name;
                m.Level = Math.Max(1, body.Value<int?>("level") ?? m.Level);
                m.Hp = Math.Max(1, body.Value<int?>("hp") ?? m.Hp);
                m.Exp = Math.Max(0, body.Value<int?>("exp") ?? m.Exp);
                m.ContactDmg = Math.Max(0, body.Value<int?>("contactDmg") ?? m.ContactDmg);
                m.RespawnSec = Math.Max(2, body.Value<int?>("respawnSec") ?? m.RespawnSec);
                m.IsBoss = body.Value<bool?>("isBoss") ?? m.IsBoss;
                GameTemplateDB.UpdateMonster(m);
                return (200, new { ok = true, message = $"Đã lưu `{m.Name}` vào MySQL `game_monsters`!" });
            }

            if (method == "POST" && path.Equals("/api/admin/gamedata/update-realm", StringComparison.OrdinalIgnoreCase))
            {
                var id = (body.Value<string>("id") ?? "").Trim();
                if (!Cache.Gi().RealmsById.TryGetValue(id, out var r)) return (404, new { ok = false, error = "Không tìm thấy cảnh giới." });
                r.Name = body.Value<string>("name") ?? r.Name;
                r.HpMax = Math.Max(50, body.Value<int?>("hpMax") ?? r.HpMax);
                r.MpMax = Math.Max(50, body.Value<int?>("mpMax") ?? r.MpMax);
                r.ExpMax = Math.Max(10, body.Value<long?>("expMax") ?? r.ExpMax);
                GameTemplateDB.UpdateRealm(r);
                foreach (var ch in ClientManager.Gi().Characters.Values) { ch.RecalculateStats(); ch.CharacterHandler.SendMessage(Service.Cs(ch)); }
                return (200, new { ok = true, message = $"Đã lưu `{r.Name}` vào MySQL `game_realms`!" });
            }

            if (method == "POST" && path.Equals("/api/admin/gamedata/update-map", StringComparison.OrdinalIgnoreCase))
            {
                var id = (body.Value<string>("id") ?? "").Trim();
                if (!Cache.Gi().Maps.TryGetValue(id, out var map)) return (404, new { ok = false, error = "Không tìm thấy bản đồ." });
                GameTemplateDB.UpdateMap(id, body.Value<string>("name") ?? map.Name, body.Value<int?>("zones") ?? map.Zones, body.Value<bool?>("safe") ?? map.Safe);
                return (200, new { ok = true, message = $"Đã lưu `{id}` vào MySQL `game_maps`!" });
            }

            if (method == "GET" && path.Equals("/api/admin/sessions", StringComparison.OrdinalIgnoreCase))
            {
                var rows = ClientManager.Gi().Sessions.Values.Select(s => new
                {
                    sessionId = s.Id, ip = s.IpAddress, userId = s.Player?.Id ?? 0,
                    username = s.Player?.Username ?? "(chưa login)", role = s.Player?.Role ?? 0,
                    charName = s.Player?.Character?.Name ?? "—", mapId = s.Player?.Character?.MapId ?? "—",
                    zoneId = s.Player?.Character?.ZoneId ?? 0, strikes = s.Player?.Character?.AntiCheatStrikes ?? 0,
                    connectedSec = Math.Max(0, (ServerUtils.CurrentTimeMillis() - s.ConnectedAtMs) / 1000)
                }).ToList();
                return (200, new { ok = true, rows });
            }

            if (method == "GET" && path.Equals("/api/admin/anticheat", StringComparison.OrdinalIgnoreCase))
                return (200, new { ok = true, enabled = AntiCheatDB.Enabled, logs = QueryAntiCheatLogs(100), reports = QueryReports(50) });

            if (method == "POST" && path.Equals("/api/admin/anticheat/toggle", StringComparison.OrdinalIgnoreCase))
            {
                bool next = body.Value<bool?>("enabled") ?? !AntiCheatDB.Enabled;
                AntiCheatDB.SetEnabled(next);
                var (savedOk, saveErr) = SiteConfigStore.SaveServerBool("anti-cheat", next);
                Server.Gi().Logger.Print($"[Panel] Anti-Cheat -> {(next ? "BẬT" : "TẮT")}" + (savedOk ? " (đã lưu config.json)" : $" (chỉ áp dụng RAM: {saveErr})"));
                return (200, new
                {
                    ok = true,
                    enabled = next,
                    savedToConfig = savedOk,
                    message = next
                        ? "Đã BẬT hệ thống Anti-Cheat!"
                        : "Đã TẮT hệ thống Anti-Cheat (đã gỡ toàn bộ điểm cảnh báo & khóa tạm)."
                });
            }

            if (method == "POST" && path.Equals("/api/admin/anticheat/clear", StringComparison.OrdinalIgnoreCase))
            {
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM `anticheat_logs`;";
                cmd.ExecuteNonQuery();
                return (200, new { ok = true, message = "Đã xóa sạch nhật ký Anti-Cheat." });
            }

            return (404, new { ok = false, error = "Unknown Admin IPC route: " + path });
        }

        private static object QueryResources(string cat, string q)
        {
            EnsureAssetMapLoaded();
            List<object> all;
            lock (_resLock)
            {
                if (_cachedResEntries == null)
                {
                    _cachedResEntries = new List<object>();
                    var knownCropByPath = new Dictionary<string, ArtSpec>(StringComparer.OrdinalIgnoreCase);
                    foreach (var a in _costumeIcons.Values.Concat(_enemyIcons.Values))
                        if (a != null && !string.IsNullOrEmpty(a.P) && a.Fw > 0 && !knownCropByPath.ContainsKey(a.P))
                            knownCropByPath[a.P] = a;

                    var assetsDir = ServerUtils.ProjectDir(Path.Combine(DatabaseManager.Manager.gI().ClientDir ?? "wwwroot", "assets"));
                    if (Directory.Exists(assetsDir))
                    {
                        foreach (var full in Directory.EnumerateFiles(assetsDir, "*.*", SearchOption.AllDirectories))
                        {
                            var ext = Path.GetExtension(full).ToLowerInvariant();
                            if (ext != ".png" && ext != ".jpg" && ext != ".webp" && ext != ".gif" && ext != ".mp3" && ext != ".ogg" && ext != ".wav")
                                continue;
                            var rel = Path.GetRelativePath(assetsDir, full).Replace('\\', '/');
                            if (rel.Contains("contact_sheet", StringComparison.OrdinalIgnoreCase) || rel.Contains("_TEMPLATE", StringComparison.OrdinalIgnoreCase))
                                continue;
                            var category = ClassifyAsset(rel);
                            var fi = new FileInfo(full);
                            int fw = 0, fh = 0;
                            if (knownCropByPath.TryGetValue(rel, out var spec)) { fw = spec.Fw; fh = spec.Fh; }
                            else if (rel.EndsWith("full-sheet.png", StringComparison.OrdinalIgnoreCase)) { fw = 64; fh = 128; }

                            _cachedResEntries.Add(new
                            {
                                path = rel,
                                name = Path.GetFileNameWithoutExtension(full),
                                file = Path.GetFileName(full),
                                cat = category,
                                ext = ext.TrimStart('.'),
                                sizeKb = Math.Round(fi.Length / 1024.0, 1),
                                isAudio = ext == ".mp3" || ext == ".ogg" || ext == ".wav",
                                fw,
                                fh
                            });
                        }
                    }
                }
                all = _cachedResEntries;
            }

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (dynamic item in all)
            {
                string c = item.cat;
                counts[c] = counts.TryGetValue(c, out var v) ? v + 1 : 1;
            }

            var qLow = (q ?? "").ToLowerInvariant();
            var filtered = new List<object>();
            foreach (dynamic item in all)
            {
                if (!string.IsNullOrEmpty(cat) && cat != "all" && !string.Equals((string)item.cat, cat, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrEmpty(qLow) && !((string)item.path).ToLowerInvariant().Contains(qLow))
                    continue;
                filtered.Add(item);
                if (filtered.Count >= 240) break;
            }

            return new { ok = true, total = all.Count, counts, rows = filtered };
        }

        private static string ClassifyAsset(string rel)
        {
            if (rel.StartsWith("items/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("ui/item-icons/", StringComparison.OrdinalIgnoreCase)) return "items";
            if (rel.StartsWith("sprites/mob/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("sprites/npc/", StringComparison.OrdinalIgnoreCase)) return "mobs";
            if (rel.StartsWith("sprites/costumes/", StringComparison.OrdinalIgnoreCase)) return "costumes";
            if (rel.StartsWith("sprites/fx/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("sprites/aura/", StringComparison.OrdinalIgnoreCase)) return "fx";
            if (rel.StartsWith("sprites/linh_sung/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("sprites/mount/", StringComparison.OrdinalIgnoreCase)) return "pets";
            if (rel.StartsWith("weapons/", StringComparison.OrdinalIgnoreCase)) return "weapons";
            if (rel.StartsWith("ui/skill-icons/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("ui/", StringComparison.OrdinalIgnoreCase)) return "ui";
            if (rel.StartsWith("objects/", StringComparison.OrdinalIgnoreCase)) return "objects";
            if (rel.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) return "audio";
            return "other";
        }

        private static object BuildSnapshot()
        {
            var proc = Process.GetCurrentProcess();
            var cfg = DatabaseManager.Manager.gI();
            long uptimeSec = Math.Max(0, (ServerUtils.CurrentTimeMillis() - Server.Gi().StartServerTime) / 1000);
            int usersCount = 0, charsCount = 0, giftCount = 0, acCount = 0;
            try
            {
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"SELECT (SELECT COUNT(*) FROM users), (SELECT COUNT(*) FROM characters), (SELECT COUNT(*) FROM giftcodes WHERE active=1), (SELECT COUNT(*) FROM anticheat_logs);";
                using var r = cmd.ExecuteReader();
                if (r.Read()) { usersCount = r.GetInt32(0); charsCount = r.GetInt32(1); giftCount = r.GetInt32(2); acCount = r.GetInt32(3); }
            }
            catch { }

            var bosses = Server.Gi().BossRun?.GetBossBoards() ?? new List<object>();
            int aliveBosses = bosses.Count(b => Convert.ToBoolean(b.GetType().GetProperty("alive")?.GetValue(b) ?? false));
            var topRaw = CharacterDB.GetTopLeaderboard(10);

            return new
            {
                ok = true, serverName = cfg.ServerName, port = cfg.ServerPort, protocol = cfg.ProtocolVersion,
                database = cfg.MySqlDBAccount, clientDir = cfg.ClientDir, uptimeSec,
                ramMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1), threads = proc.Threads.Count,
                onlinePlayers = ClientManager.Gi().CurrentPlayers, sessions = ClientManager.Gi().Sessions.Count,
                mapsCount = MapManager.Gi().Maps.Count, usersCount, charsCount,
                sectsCount = SectManager.Gi().Sects.Count, giftCount, anticheatCount = acCount,
                antiCheatEnabled = AntiCheatDB.Enabled,
                bossTotal = bosses.Count, bossAlive = aliveBosses, expUp = cfg.ExpUp, stoneUp = cfg.StoneUp,
                maintActive = Maintenance.Gi().IsStart, maintMinutes = Maintenance.Gi().TimeCount,
                topPower = topRaw.Select(t => new { name = t.Name, realmId = t.RealmId, exp = t.Exp, stones = t.Stones }).ToList(),
                recentAntiCheat = QueryAntiCheatLogs(10)
            };
        }

        private static string RecommendedRealmForStage(int stage)
        {
            if (stage <= 4) return "pham_nhan";
            if (stage <= 10) return "luyen_khi_1";
            if (stage <= 13) return "luyen_khi_2";
            if (stage == 14) return "luyen_khi_3";
            if (stage <= 18) return "luyen_khi_4";
            if (stage == 19) return "luyen_khi_6";
            if (stage <= 21) return "luyen_khi_7";
            if (stage == 22) return "luyen_khi_9";
            if (stage == 23) return "luyen_khi_10";
            if (stage == 24) return "luyen_khi_13";
            if (stage <= 35) return "truc_co_1";
            if (stage <= 38) return "truc_co_2";
            if (stage <= 41) return "truc_co_3";
            return "ket_dan_1";
        }

        private static void ApplyAdminQuestStage(Model.Character.Character ch, int targetStage, bool syncFlags)
        {
            targetStage = Math.Clamp(targetStage, 0, 42);
            ch.SaveData["stage"] = targetStage;
            ch.SaveData["questVersion"] = 12;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            flags["so_v8"] = true;
            flags["so_v9"] = true;
            flags["so_v10"] = true;
            flags["so_v11"] = true;
            flags["so_v12"] = true;

            if (!syncFlags) return;

            var harvested = ItemHandler.EnsureObj(ch.SaveData, "harvested");

            // 1. Xóa các cờ của giai đoạn >= targetStage để tránh tự nhảy lại phía trước
            if (targetStage <= 1) { flags.Remove("doc_bia_da"); flags.Remove("hoi_dao_dong"); }
            if (targetStage <= 4) { flags.Remove("tay_tuy_xong"); flags.Remove("tay_tuy_that_bai"); }
            if (targetStage <= 5) { flags.Remove("nhan_viec_ly_thanh"); ch.SaveData["kills"] = 0; }
            if (targetStage <= 6)
            {
                ch.SaveData["patrolKills"] = 0;
                flags.Remove("bao_cong_3"); flags.Remove("bao_cong_2");
                for (int ci = 1; ci <= 7; ci++) harvested.Remove("clue_" + ci);
            }
            if (targetStage <= 7) { flags.Remove("bai_kien_dai_phu"); flags.Remove("rw_hat_gd8"); }
            if (targetStage <= 10) { flags.Remove("dung_tu_khi_duoc"); }
            if (targetStage <= 11) { flags.Remove("du_linh_thuy"); }
            if (targetStage <= 12) { flags.Remove("luyen_tu_khi_dan"); }
            if (targetStage <= 13) { flags.Remove("bao_cong_4"); }
            if (targetStage <= 14)
            {
                flags.Remove("dai_phu_binh_khi"); flags.Remove("binh_khi_da_nhan");
                flags.Remove("bi_tich_hoan_thanh"); flags.Remove("bi_tich_done");
                harvested.Remove("manh_bi_tich_thuong");
            }
            if (targetStage <= 15) { flags.Remove("bao_cong_yeu_cot"); }
            if (targetStage <= 16) { flags.Remove("bao_cong_doc_dang"); flags.Remove("linh_ngu_cau_duoc"); }
            if (targetStage <= 17) { flags.Remove("bach_khoa_17_1_progress"); flags.Remove("bao_cong_bach_khoa"); flags.Remove("rut_bi_tich_17_2"); }
            if (targetStage <= 18) { flags.Remove("qua_hat_gd18"); }
            if (targetStage <= 19) { flags.Remove("tan_tu_chien_bang_xong"); }
            if (targetStage <= 20) { flags.Remove("qua_hang_dong"); flags.Remove("hang_dong_da_lay_ruong"); flags.Remove("ren_vu_khi_chinh"); }
            if (targetStage <= 21) { flags.Remove("huyet_sac_boss"); flags.Remove("dai_hoi_thang"); flags.Remove("dai_hoi_tham_gia"); }
            if (targetStage <= 22) { flags.Remove("thang_dai_phu"); flags.Remove("dai_phu_dau_xong"); }
            if (targetStage <= 23) { flags.Remove("ha_xich_long"); flags.Remove("bao_cong_xich_long"); }
            if (targetStage <= 24)
            {
                flags.Remove("luyen_dan_ngu_hanh");
                flags.Remove("dung_dan_ngu_hanh");
                if (ch.SaveData["food"] is JObject foodObj) foodObj.Remove("dan_ngu_hanh");
            }
            if (targetStage <= 25) { flags.Remove("van_tieu_giao"); }
            if (targetStage <= 26) { flags.Remove("co_tong_mon"); }
            if (targetStage <= 27) { flags.Remove("dot_pha_chieu_1"); }
            if (targetStage <= 28) { flags.Remove("ha_xsg_bien_di"); flags.Remove("xsg_bien_di"); flags.Remove("bao_cong_xuyen_son"); }
            if (targetStage <= 29) { flags.Remove("ca_van_can"); flags.Remove("bao_cong_tay_tam"); }
            if (targetStage <= 30) { flags.Remove("ha_toc_truong"); }
            if (targetStage <= 31) { flags.Remove("ha_hoang_cuu_bao"); }
            if (targetStage <= 32) { flags.Remove("hoi_trung_ky"); flags.Remove("gap_an_may"); flags.Remove("gap_an_may_gu"); flags.Remove("doc_am_hieu"); }
            if (targetStage <= 33) { flags.Remove("giao_chuyen_dau"); flags.Remove("hac_phuc_kich"); }
            if (targetStage <= 34) { flags.Remove("doi_huyet_ngoc_chi"); flags.Remove("ha_linh_ho"); flags.Remove("ha_ma_bao"); }
            if (targetStage <= 36) { flags.Remove("tieu_do_giao"); flags.Remove("ha_tq_bien_di"); flags.Remove("bao_cong_lap_cong_hau_ky"); }
            if (targetStage <= 39) { flags.Remove("bao_cong_nop_le_ket_dan"); }

            // 2. Bật các cờ tiên quyết của giai đoạn < targetStage để không bị kẹt NPC / bí cảnh
            if (targetStage > 1) flags["doc_bia_da"] = true;
            if (targetStage > 4) flags["tay_tuy_xong"] = true;
            if (targetStage > 5) { flags["nhan_viec_ly_thanh"] = true; if ((ch.SaveData.Value<int?>("kills") ?? 0) < 5) ch.SaveData["kills"] = 5; }
            if (targetStage > 6) flags["bao_cong_3"] = true;
            if (targetStage > 7) flags["bai_kien_dai_phu"] = true;
            if (targetStage > 8) flags["ho_bich_thuy_da_muc"] = true;
            if (targetStage > 10) flags["dung_tu_khi_duoc"] = true;
            if (targetStage > 11) flags["du_linh_thuy"] = true;
            if (targetStage > 12) flags["luyen_tu_khi_dan"] = true;
            if (targetStage > 13) flags["bao_cong_4"] = true;
            if (targetStage > 14)
            {
                if (string.IsNullOrWhiteSpace(flags.Value<string>("dai_phu_binh_khi")))
                    flags["dai_phu_binh_khi"] = "thiet_kiem";
                flags["binh_khi_da_nhan"] = true;
                flags["bi_tich_hoan_thanh"] = true;
            }
            if (targetStage > 15) flags["bao_cong_yeu_cot"] = true;
            if (targetStage > 16) flags["bao_cong_doc_dang"] = true;
            if (targetStage > 17)
            {
                flags["bach_khoa_17_1_progress"] = 5;
                flags["bao_cong_bach_khoa"] = true;
                flags["rut_bi_tich_17_2"] = true;
            }
            if (targetStage > 19) flags["tan_tu_chien_bang_xong"] = true;
            if (targetStage > 20) { flags["qua_hang_dong"] = true; flags["ren_vu_khi_chinh"] = true; }
            if (targetStage > 21) { flags["huyet_sac_boss"] = true; flags["dai_hoi_thang"] = true; }
            if (targetStage > 22) flags["thang_dai_phu"] = true;
            if (targetStage > 23) { flags["ha_xich_long"] = true; flags["bao_cong_xich_long"] = true; }
            if (targetStage > 24) flags["dung_dan_ngu_hanh"] = true;
            if (targetStage > 28) flags["bao_cong_xuyen_son"] = true;
            if (targetStage > 29) flags["bao_cong_tay_tam"] = true;
            if (targetStage > 30) flags["ha_toc_truong"] = true;
            if (targetStage > 31) flags["ha_hoang_cuu_bao"] = true;
            if (targetStage > 32) flags["doc_am_hieu"] = true;
            if (targetStage > 33) { flags["giao_chuyen_dau"] = true; flags["hac_phuc_kich"] = 3; }
            if (targetStage > 34) { flags["doi_huyet_ngoc_chi"] = true; flags["ha_linh_ho"] = true; }
            if (targetStage > 36) flags["bao_cong_lap_cong_hau_ky"] = true;
            if (targetStage > 39) flags["bao_cong_nop_le_ket_dan"] = true;
        }

        private static List<object> QueryUsers(string q)
        {
            var list = new List<object>();
            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            if (!string.IsNullOrEmpty(q))
            {
                cmd.CommandText = @"SELECT u.`id`, u.`username`, u.`password`, u.`email`, u.`role`, u.`is_guest`, u.`ban`, u.`ban_reason`, u.`online`, u.`last_ip`, u.`last_login_at`, u.`created_at`,
                                           c.`name` AS `char_name`, c.`realm_id` AS `char_realm`, c.`map_id` AS `char_map`, c.`exp` AS `char_exp`, c.`stones` AS `char_stones`, c.`save_data` AS `char_save`
                                    FROM `users` u
                                    LEFT JOIN `characters` c ON c.`user_id` = u.`id`
                                    WHERE u.`username` LIKE @q OR u.`email` LIKE @q OR c.`name` LIKE @q OR CAST(u.`id` AS CHAR)=@exact
                                    ORDER BY u.`id` DESC LIMIT 200;";
                cmd.Parameters.AddWithValue("@q", "%" + q + "%");
                cmd.Parameters.AddWithValue("@exact", q);
            }
            else
            {
                cmd.CommandText = @"SELECT u.`id`, u.`username`, u.`password`, u.`email`, u.`role`, u.`is_guest`, u.`ban`, u.`ban_reason`, u.`online`, u.`last_ip`, u.`last_login_at`, u.`created_at`,
                                           c.`name` AS `char_name`, c.`realm_id` AS `char_realm`, c.`map_id` AS `char_map`, c.`exp` AS `char_exp`, c.`stones` AS `char_stones`, c.`save_data` AS `char_save`
                                    FROM `users` u
                                    LEFT JOIN `characters` c ON c.`user_id` = u.`id`
                                    ORDER BY u.`id` DESC LIMIT 200;";
            }
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int uid = r.GetInt32("id");
                var live = ClientManager.Gi().GetCharacter(uid.ToString());
                bool hasChar = live != null || !r.IsDBNull(r.GetOrdinal("char_name"));
                string charName = live?.Name ?? (!r.IsDBNull(r.GetOrdinal("char_name")) ? r.GetString("char_name") : "");
                string charRealmId = live?.RealmId ?? (!r.IsDBNull(r.GetOrdinal("char_realm")) ? r.GetString("char_realm") : "");
                var realmObj = hasChar && !string.IsNullOrEmpty(charRealmId) ? Cache.Gi().GetRealm(charRealmId) : null;
                string charRealm = realmObj?.Name ?? "";
                int charRealmIndex = realmObj?.Index ?? 0;
                string charMapId = live?.MapId ?? (!r.IsDBNull(r.GetOrdinal("char_map")) ? r.GetString("char_map") : "");
                long charExp = live?.Exp ?? (!r.IsDBNull(r.GetOrdinal("char_exp")) ? r.GetInt64("char_exp") : 0);
                long charStones = live?.Stones ?? (!r.IsDBNull(r.GetOrdinal("char_stones")) ? r.GetInt64("char_stones") : 0);
                int charStage = 0;
                ArtSpec charAvatar = null;
                if (hasChar)
                {
                    JObject sd = live?.SaveData;
                    if (sd == null)
                    {
                        try { if (!r.IsDBNull(r.GetOrdinal("char_save"))) sd = JObject.Parse(r.GetString("char_save")); } catch { }
                    }
                    charStage = sd?.Value<int?>("stage") ?? 0;
                    charAvatar = ResolveCharacterAvatar(sd);
                }

                list.Add(new
                {
                    id = uid, username = r.GetString("username"), password = r.GetString("password"),
                    email = r.GetString("email"), role = r.GetInt32("role"), isGuest = r.GetInt32("is_guest") == 1,
                    ban = r.GetInt32("ban") == 1, banReason = r.IsDBNull(r.GetOrdinal("ban_reason")) ? "" : r.GetString("ban_reason"),
                    online = live != null || r.GetInt32("online") == 1, lastIp = r.IsDBNull(r.GetOrdinal("last_ip")) ? "" : r.GetString("last_ip"),
                    lastLoginAt = r.IsDBNull(r.GetOrdinal("last_login_at")) ? "" : r.GetDateTime("last_login_at").ToString("yyyy-MM-dd HH:mm:ss"),
                    createdAt = r.GetDateTime("created_at").ToString("yyyy-MM-dd HH:mm:ss"),
                    hasChar, charName, charRealm, charRealmId, charRealmIndex, charStage, charMapId, charExp, charStones, charAvatar
                });
            }
            return list;
        }

        private static List<object> QueryCharacters(string q)
        {
            var list = new List<object>();
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            if (!string.IsNullOrEmpty(q))
            {
                cmd.CommandText = "SELECT `id`, `user_id`, `name`, `map_id`, `zone_id`, `x`, `y`, `realm_id`, `exp`, `stones`, `kills`, `sect_id`, `save_data`, `updated_at` FROM `characters` WHERE `name` LIKE @q OR `map_id` LIKE @q OR CAST(`user_id` AS CHAR)=@exact ORDER BY `exp` DESC LIMIT 200;";
                cmd.Parameters.AddWithValue("@q", "%" + q + "%");
                cmd.Parameters.AddWithValue("@exact", q);
            }
            else
                cmd.CommandText = "SELECT `id`, `user_id`, `name`, `map_id`, `zone_id`, `x`, `y`, `realm_id`, `exp`, `stones`, `kills`, `sect_id`, `save_data`, `updated_at` FROM `characters` ORDER BY `exp` DESC LIMIT 200;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int userId = r.GetInt32("user_id");
                var live = ClientManager.Gi().GetCharacter(userId.ToString());
                JObject sd = live?.SaveData;
                if (sd == null) { try { sd = JObject.Parse(r.GetString("save_data")); } catch { sd = new JObject(); } }
                int stage = sd.Value<int?>("stage") ?? 0;
                string realmId = live?.RealmId ?? r.GetString("realm_id");
                var realmObj = Cache.Gi().GetRealm(realmId);
                list.Add(new
                {
                    id = r.GetInt32("id"), userId, name = r.GetString("name"), online = live != null,
                    mapId = live?.MapId ?? r.GetString("map_id"), zoneId = live?.ZoneId ?? r.GetInt32("zone_id"),
                    x = live?.X ?? r.GetInt32("x"), y = live?.Y ?? r.GetInt32("y"),
                    realmId,
                    realmName = realmObj.Name,
                    realmIndex = realmObj.Index,
                    exp = live?.Exp ?? r.GetInt64("exp"), stones = live?.Stones ?? r.GetInt64("stones"),
                    kills = live?.Kills ?? r.GetInt32("kills"), stage,
                    avatar = ResolveCharacterAvatar(sd),
                    updatedAt = r.GetDateTime("updated_at").ToString("yyyy-MM-dd HH:mm:ss")
                });
            }
            return list;
        }

        private static List<object> QueryGiftcodes()
        {
            var list = new List<object>();
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT `id`, `code`, `stones`, `exp`, `items_json`, `max_uses`, `used_count`, `active`, `created_at` FROM `giftcodes` ORDER BY `id` DESC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new
                {
                    id = r.GetInt32("id"), code = r.GetString("code"), stones = r.GetInt32("stones"), exp = r.GetInt32("exp"),
                    itemsJson = r.IsDBNull(r.GetOrdinal("items_json")) ? "{}" : r.GetString("items_json"),
                    maxUses = r.GetInt32("max_uses"), usedCount = r.GetInt32("used_count"), active = r.GetInt32("active") == 1,
                    createdAt = r.GetDateTime("created_at").ToString("yyyy-MM-dd HH:mm:ss")
                });
            }
            return list;
        }

        private static List<object> QueryAntiCheatLogs(int limit)
        {
            var list = new List<object>();
            try
            {
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT `id`, `user_id`, `char_name`, `violation`, `detail`, `ip`, `created_at` FROM `anticheat_logs` ORDER BY `id` DESC LIMIT @lim;";
                cmd.Parameters.AddWithValue("@lim", limit);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    list.Add(new
                    {
                        id = r.GetInt32("id"), userId = r.IsDBNull(r.GetOrdinal("user_id")) ? 0 : r.GetInt32("user_id"),
                        charName = r.IsDBNull(r.GetOrdinal("char_name")) ? "" : r.GetString("char_name"),
                        violation = r.GetString("violation"), detail = r.GetString("detail"),
                        ip = r.IsDBNull(r.GetOrdinal("ip")) ? "" : r.GetString("ip"),
                        createdAt = r.GetDateTime("created_at").ToString("yyyy-MM-dd HH:mm:ss")
                    });
                }
            }
            catch { }
            return list;
        }

        private static List<object> QueryReports(int limit)
        {
            var list = new List<object>();
            try
            {
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT `id`, `reporter_id`, `target_name`, `reason`, `created_at` FROM `moderation_reports` ORDER BY `id` DESC LIMIT @lim;";
                cmd.Parameters.AddWithValue("@lim", limit);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    list.Add(new
                    {
                        id = r.GetInt32("id"), reporterId = r.IsDBNull(r.GetOrdinal("reporter_id")) ? 0 : r.GetInt32("reporter_id"),
                        targetName = r.IsDBNull(r.GetOrdinal("target_name")) ? "" : r.GetString("target_name"),
                        reason = r.GetString("reason"), createdAt = r.GetDateTime("created_at").ToString("yyyy-MM-dd HH:mm:ss")
                    });
                }
            }
            catch { }
            return list;
        }
    }
}

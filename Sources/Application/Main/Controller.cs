using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Client;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Character;

namespace TuTien2D_Server.Application.Main
{
    /// <summary>
    /// Bộ định tuyến mọi gói tin WebSocket Client -> Server (giống Controller.cs trong KHACHHANGVIP).
    /// </summary>
    public static class Controller
    {
        public static void OnMessage(Session_ME session, Message msg)
        {
            if (session == null || msg == null) return;
            var p = msg.Payload;

            switch (msg.Op)
            {
                case CMD.OP_HELLO:
                    HandleHello(session, p);
                    return;

                case CMD.OP_PING:
                    session.LastPingMs = ServerUtils.CurrentTimeMillis();
                    session.SendMessage(Service.Pong(p.Value<long?>("t") ?? session.LastPingMs));
                    return;
            }

            if (!session.Handshaked || session.Player == null)
            {
                session.SendMessage(Service.Err("bad_token", "Phiên đăng nhập chưa hợp lệ."));
                return;
            }

            switch (msg.Op)
            {
                case CMD.OP_CREATE_CHAR:
                    HandleCreateChar(session, p);
                    return;
            }

            var ch = session.Player.Character;
            if (ch == null)
            {
                session.SendMessage(Service.Err("no_char", "Chưa tạo nhân vật."));
                return;
            }

            // Chống spam/flood gói tin (tối đa 45 gói/giây mỗi nhân vật)
            if (AntiCheatDB.Enabled)
            {
                long nowMs = ServerUtils.CurrentTimeMillis();
                if (nowMs - ch.PacketWindowStartMs >= 1000)
                {
                    ch.PacketWindowStartMs = nowMs;
                    ch.PacketCountInWindow = 1;
                }
                else
                {
                    ch.PacketCountInWindow++;
                    if (ch.PacketCountInWindow > 45)
                    {
                        if (ch.PacketCountInWindow == 46)
                            AntiCheatDB.Log(ch, "packet_flood", $"Exceeded 45 packets/sec (op={msg.Op})");
                        return;
                    }
                }
            }

            switch (msg.Op)
            {
                case CMD.OP_MOVE:
                    Handlers.Character.PositionHandler.ValidateAndApplyMove(
                        ch,
                        p.Value<int?>("seq") ?? 0,
                        p.Value<int?>("x") ?? ch.X,
                        p.Value<int?>("y") ?? ch.Y,
                        p.Value<int?>("dir") ?? ch.Dir,
                        p.Value<string>("st") ?? "idle",
                        p.Value<string>("ps") ?? "",
                        p.Value<int?>("fly") ?? 0,
                        (p.Value<int?>("fs") ?? 0) == 1,
                        p.Value<int?>("fx") ?? 0,
                        p.Value<int?>("fy") ?? 0,
                        p.Value<int?>("ep")
                    );
                    return;

                case CMD.OP_ENTER:
                    Handlers.Character.PositionHandler.ValidateAndEnterMap(
                        ch,
                        (p.Value<string>("mapId") ?? "").Trim(),
                        p.Value<int?>("khu") ?? 0
                    );
                    return;

                case CMD.OP_RESYNC:
                    if (ch.Zone != null) ch.Zone.ZoneHandler.JoinZone(ch);
                    return;

                case CMD.OP_ATTACK:
                    ch.CharacterHandler.HandleAttack(p.Value<string>("targetId"));
                    return;

                case CMD.OP_SKILL:
                    ch.CharacterHandler.HandleSkill(
                        p.Value<string>("skillId"),
                        p.Value<string>("targetId"),
                        p.Value<double?>("hx"),
                        p.Value<double?>("hy")
                    );
                    return;

                case CMD.OP_ACT:
                    {
                        var actK = (p.Value<string>("k") ?? "").Trim();
                        if (!string.IsNullOrEmpty(actK))
                        {
                            // Chỉ phát hiệu ứng hành động (ascend/meditate/...) tới người chơi khác trong khu.
                            // Đột phá thực tế chỉ đi qua RPC cmd("breakthrough") — tránh gọi HandleBreakthrough 2 lần làm nhảy cảnh giới/mất đan!
                            ch.Zone?.ZoneHandler.BroadcastExcept(ch.Uid, Service.Act(new
                            {
                                id = ch.Uid,
                                k = actK,
                                r = ch.RealmId
                            }));
                        }
                        return;
                    }

                case CMD.OP_CHAT:
                    HandleChat(ch, p);
                    return;

                case CMD.OP_WHISPER:
                    HandleWhisper(ch, p);
                    return;

                case CMD.OP_PARTY:
                    PartyManager.Gi().HandleParty(ch, p);
                    return;

                case CMD.OP_DUEL:
                    DuelManager.Gi().HandleDuel(
                        ch,
                        p.Value<string>("act"),
                        p.Value<string>("id")
                    );
                    return;

                case CMD.OP_DOSAT:
                    HandleDoSat(ch, p);
                    return;

                case CMD.OP_KHU:
                    HandleKhu(ch, p);
                    return;

                case CMD.OP_DAIHOI:
                    HandleDaiHoi(ch, p);
                    return;

                case CMD.OP_SO:
                    session.SendMessage(Service.SoQuery(p["x"] as JArray));
                    return;

                case CMD.OP_CMD:
                    int rid = p.Value<int?>("rid") ?? 0;
                    string cmd = p.Value<string>("cmd") ?? "";
                    ch.CharacterHandler.HandleRpcCommand(rid, cmd, p);
                    return;
            }
        }

        private static void HandleHello(Session_ME session, JObject p)
        {
            if (!Server.Gi().IsRunning || Maintenance.Gi().IsShuttingDown)
            {
                session.SendMessage(Service.Err("kicked", "Máy chủ đang bảo trì. Vui lòng quay lại sau ít phút!"));
                session.CloseMessage();
                return;
            }

            var token = (p.Value<string>("token") ?? "").Trim();
            var proto = p.Value<int?>("proto") ?? 0;
            if (proto > 0 && proto < 20)
            {
                session.SendMessage(Service.Err("outdated", "Phiên bản client đã cũ, hãy tải lại trang (F5)."));
                return;
            }

            Player player = null;
            if (!string.IsNullOrEmpty(token) && !string.Equals(token, "guest", StringComparison.OrdinalIgnoreCase))
            {
                player = UserDB.GetByAccessToken(token);
            }

            if (player == null)
            {
                if (string.Equals(token, "guest", StringComparison.OrdinalIgnoreCase) && DatabaseManager.Manager.gI().AllowGuest)
                {
                    var guestName = "khach_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    var reg = UserDB.Register(guestName, Guid.NewGuid().ToString("N"), session.IpAddress, isGuest: true);
                    player = reg.player;
                }
                if (player == null)
                {
                    session.SendMessage(Service.Err("bad_token", "Phiên đăng nhập không hợp lệ hoặc đã hết hạn. Hãy đăng nhập lại."));
                    return;
                }
            }

            if (player.IsBan)
            {
                session.SendMessage(Service.Err("kicked", string.IsNullOrWhiteSpace(player.BanReason) ? "Tài khoản đang bị khóa." : player.BanReason));
                return;
            }

            if (!player.IsAdmin && AntiCheatDB.IsUserLockedOut(player.Id))
            {
                session.SendMessage(Service.Err("kicked", "Tài khoản đang tạm khóa kiểm tra an toàn. Vui lòng thử lại sau ít phút."));
                return;
            }

            // Chặn treo nhiều clone/bot từ 1 IP (tối đa 3 phiên hoạt động song song mỗi IP; admin miễn trừ)
            if (AntiCheatDB.Enabled && !player.IsAdmin && !string.IsNullOrEmpty(session.IpAddress) &&
                !session.IpAddress.StartsWith("127.") && session.IpAddress != "::1" &&
                ClientManager.Gi().GetSessionCountByIp(session.IpAddress) > 3)
            {
                Server.Gi().Logger.Warning($"[ANTI-CHEAT] ip_multi_limit | ip={session.IpAddress} user={player.Username}");
                session.SendMessage(Service.Err("kicked", "Vượt quá số kết nối cho phép từ thiết bị/mạng hiện tại."));
                return;
            }

            session.Handshaked = true;
            ClientManager.Gi().RegisterPlayer(session, player);

            var ch = CharacterDB.GetByUserId(player.Id);
            if (ch != null)
            {
                // Tự giải cứu nếu nhân vật bị lưu kẹt ở vùng cấm/ngoài bản đồ (vách núi Tản Viên, dung nham Ma Động, hoặc vượt biên map)
                var curMap = DatabaseManager.Cache.Gi().GetMap(ch.MapId);
                int tile = DatabaseManager.Cache.Gi().TileSize;
                bool needRescue =
                    (ch.MapId == "tan_vien" && ch.Y < 192) ||
                    (ch.MapId == "u_uynh_vuc" && ch.Y > 14 * tile) ||
                    curMap == null ||
                    ch.X < 0 || ch.Y < 0 ||
                    ch.X > curMap.Cols * tile || ch.Y > curMap.Rows * tile;
                if (needRescue)
                {
                    if (curMap == null)
                    {
                        ch.MapId = "tan_vien";
                        curMap = DatabaseManager.Cache.Gi().GetMap("tan_vien");
                    }
                    ch.X = (curMap?.Spawn?.Tx ?? 8) * tile + tile / 2;
                    ch.Y = (curMap?.Spawn?.Ty ?? 26) * tile + tile - 4;
                    CharacterDB.Update(ch);
                }
                // Đồng bộ lại chỉ số theo bảng cảnh giới mới nhất từ MySQL (nếu HP đang lệch quá thấp <= 105 hoặc vượt trần cũ > HpMax -> cân chỉnh về đầy)
                bool needStatRefill = (ch.HpMax <= 105 && ch.RealmId != "pham_nhan") || ch.HpMax > 2500;
                ch.RecalculateStats(refill: needStatRefill);
                ch.Player = player;
                player.Character = ch;
                ClientManager.Gi().RegisterCharacter(ch);

                // Đồng bộ các giai đoạn nhiệm vụ tự chuyển nếu nhân vật bị kẹt giai đoạn từ phiên trước
                bool autoUpdated = false;
                if ((ch.SaveData.Value<int?>("stage") ?? 0) <= 0)
                {
                    ch.SaveData["stage"] = 1;
                    ch.Dirty = true;
                    autoUpdated = true;
                }
                if (Handlers.Character.QuestHandler.TryAutoAdvance(ch) > 0)
                    autoUpdated = true;
                if (Handlers.Character.LinhCanHandler.EnsureInitialized(ch))
                    autoUpdated = true;
                if (autoUpdated)
                    CharacterDB.Update(ch);

                session.SendMessage(Service.Welcome(player.Uid, hasChar: true, ch.Appearance, ch.MapEpoch));
                session.SendMessage(Service.SoAll());
                session.SendMessage(Service.Cs(ch));
                ch.CharacterHandler.PushState("login");
                Handlers.Character.ClanHandler.PushSectState(ch, "login");
                PushDaiHoiState(ch);
                Handlers.Character.FeatureHandler.PushHonState(ch);
                session.SendMessage(Service.RatesConfig(DatabaseManager.RatesConfigStore.BuildClientPayload()));
                MapManager.Gi().JoinMap(ch, ch.MapId, ch.ZoneId, ch.X, ch.Y, ch.Dir);
                Handlers.Character.ChienBangHandler.DeliverPendingRewards(ch);
                Server.Gi().Logger.Print($"[Login] {player.Username} -> character `{ch.Name}` joined {ch.MapId} (Khu {ch.ZoneId})");
            }
            else
            {
                session.SendMessage(Service.Welcome(player.Uid, hasChar: false, appearance: null, mapEpoch: 1));
                Server.Gi().Logger.Print($"[Login] {player.Username} connected (chưa tạo nhân vật).");
            }
        }

        private static void HandleCreateChar(Session_ME session, JObject p)
        {
            var player = session.Player;
            if (player.Character != null)
            {
                player.Character.CharacterHandler.PushState("exists");
                MapManager.Gi().JoinMap(player.Character, player.Character.MapId, player.Character.ZoneId, player.Character.X, player.Character.Y, player.Character.Dir);
                return;
            }

            var appearance = p["appearance"] as JObject ?? new JObject();
            var (ch, err) = CharacterDB.Create(player, appearance);
            if (ch == null)
            {
                session.SendMessage(Service.Err("name_taken", err ?? "Không tạo được nhân vật."));
                return;
            }

            player.Character = ch;
            ClientManager.Gi().RegisterCharacter(ch);
            session.SendMessage(Service.SoAll());
            session.SendMessage(Service.Cs(ch));
            ch.CharacterHandler.PushState("create");
            PushDaiHoiState(ch);
            Handlers.Character.FeatureHandler.PushHonState(ch);
            session.SendMessage(Service.RatesConfig(DatabaseManager.RatesConfigStore.BuildClientPayload()));
            MapManager.Gi().JoinMap(ch, ch.MapId, ch.ZoneId, ch.X, ch.Y, ch.Dir);
            Server.Gi().Logger.Print($"[CreateChar] {player.Username} created `{ch.Name}` in MySQL `tutien2d.characters`!");
        }

        private static void HandleChat(Character ch, JObject p)
        {
            var text = (p.Value<string>("text") ?? "").Trim();
            if (string.IsNullOrEmpty(text)) return;
            if (text.Length > 240) text = text.Substring(0, 240);

            if (ch.Player?.IsAdmin == true && text.Equals("/conbang", StringComparison.OrdinalIgnoreCase))
            {
                Handlers.Character.VanCanHandler.TriggerConBangNow(ch.Zone);
                ch.Player?.Session?.SendMessage(Service.Toast("Đã gọi Boss Côn Bằng tại Hồ Tây (trồi lên sau 10 giây)!"));
                return;
            }
            if (ch.Player?.IsAdmin == true && text.Equals("/tamlo", StringComparison.OrdinalIgnoreCase))
            {
                Handlers.Character.TamLoHandler.AdminStartNow(ch);
                return;
            }
            if (ch.Player?.IsAdmin == true && text.Equals("/chientruong", StringComparison.OrdinalIgnoreCase))
            {
                Handlers.Character.ChienTruongHandler.AdminStartNow(ch);
                return;
            }
            if (ch.Player?.IsAdmin == true && text.Equals("/resettamkiep", StringComparison.OrdinalIgnoreCase))
            {
                lock (ch.InventoryLock)
                {
                    var fl = Handlers.Item.ItemHandler.EnsureObj(ch.SaveData, "flags");
                    fl.Remove("thang_tam_kiep");
                    fl.Remove("thang_tam_kiep_hau_ky");
                    fl.Remove("thang_tam_kiep_ket_dan");
                    fl.Remove("tam_kiep_hau_ky_thua");
                    fl.Remove("tam_kiep_ket_dan_thua");
                    ch.Dirty = true;
                }
                DatabaseManager.Player.CharacterDB.Update(ch);
                ch.CharacterHandler.PushState("reset_tam_kiep");
                ch.Player?.Session?.SendMessage(Service.Toast("Đã reset sạch cờ Tâm Kiếp & cooldown! Ra Đài Đá test đánh Tâm Ma ngay."));
                return;
            }

            var channel = (p.Value<string>("channel") ?? "map").Trim().ToLowerInvariant();

            if (channel == "world")
            {
                ClientManager.Gi().SendMessageCharacter(Service.WorldChat(ch.Uid, ch.Name, text));
            }
            else if (channel == "party")
            {
                PartyManager.Gi().BroadcastPartyChat(ch, text);
            }
            else
            {
                ch.Zone?.ZoneHandler.Broadcast(Service.Chat(ch.Uid, ch.Name, text));
            }
        }

        private static void HandleWhisper(Character ch, JObject p)
        {
            var toName = (p.Value<string>("to") ?? "").Trim();
            var text = (p.Value<string>("text") ?? "").Trim();
            if (string.IsNullOrEmpty(toName) || string.IsNullOrEmpty(text)) return;
            if (text.Length > 240) text = text.Substring(0, 240);

            var target = ClientManager.Gi().GetCharacterByName(toName) ?? ClientManager.Gi().GetCharacter(toName);
            if (target == null)
            {
                ch.Player?.Session?.SendMessage(Service.Whisper(new { err = "Đạo hữu không trực tuyến.", toName }));
                return;
            }
            var wire = new { fromId = ch.Uid, fromName = ch.Name, toId = target.Uid, toName = target.Name, text };
            ch.Player?.Session?.SendMessage(Service.Whisper(wire));
            if (target.Uid != ch.Uid) target.Player?.Session?.SendMessage(Service.Whisper(wire));
        }

        private static void HandleKhu(Character ch, JObject p)
        {
            if (ch == null || ch.Zone == null) return;
            var act = (p.Value<string>("act") ?? "xem").Trim().ToLowerInvariant();
            if (act == "chon")
            {
                var map = MapManager.Gi().GetMap(ch.MapId);
                if (map != null && map.IsPrivateSolo)
                {
                    ch.Player?.Session?.SendMessage(Service.Toast("Đây là Vườn Cá Nhân của riêng ngươi, không cần đổi khu."));
                    return;
                }
                int targetKhu = p.Value<int?>("khu") ?? 0;
                if (map == null || targetKhu < 1 || targetKhu > map.Zones.Count)
                {
                    ch.Player?.Session?.SendMessage(Service.Toast("Khu không hợp lệ."));
                    return;
                }
                if (targetKhu == ch.ZoneId) return;

                long now = ServerUtils.CurrentTimeMillis();
                if (now - ch.LastZoneChangeMs < 1200)
                {
                    ch.Player?.Session?.SendMessage(Service.Toast("Chờ giây lát trước khi đổi khu."));
                    return;
                }
                var targetZone = map.GetZone(targetKhu);
                int maxP = DatabaseManager.Manager.gI().MaxPlayersPerZone;
                if (targetZone != null && targetZone.Characters.Count >= maxP)
                {
                    ch.Player?.Session?.SendMessage(Service.Toast($"Khu {targetKhu} đã đầy ({maxP}/{maxP})."));
                    return;
                }

                ch.LastZoneChangeMs = now;
                DuelManager.Gi().OnLeaveMapOrDisconnect(ch, "đổi khu");
                MapManager.Gi().JoinMap(ch, ch.MapId, targetKhu, ch.X, ch.Y, ch.Dir);
                ch.Player?.Session?.SendMessage(Service.Toast($"Đã chuyển sang Khu {targetKhu}!"));
            }

            var (dem, tran, toiDa) = MapManager.Gi().GetZoneCounts(ch.MapId);
            ch.Player?.Session?.SendMessage(Service.KhuList(ch.MapId, ch.ZoneId, dem, tran, toiDa));
        }

        private static void HandleDoSat(Character ch, JObject p)
        {
            var act = p.Value<string>("act");
            if (act == "start")
            {
                if (ch.Zone?.Map?.Safe == true)
                {
                    ch.Player?.Session?.SendMessage(Service.DoSat(new { act = "deny", why = "Không thể bật đồ sát ở vùng an toàn." }));
                    return;
                }
                long now = ServerUtils.CurrentTimeMillis();
                ch.DoSatUntilMs = now + 120_000;
                ch.Player?.Session?.SendMessage(Service.DoSat(new { act = "start", until = ch.DoSatUntilMs, remain = 120, gia = 0 }));
            }
        }

        // === Đại Hội Tu Tiên (ghi danh / rút tên / xem trạng thái theo kỳ) ===
        private static readonly ConcurrentDictionary<string, string> DaiHoiEntries = new(StringComparer.Ordinal);
        private static long _daiHoiCycleHour = -1;

        private static void EnsureDaiHoiCycle()
        {
            long curHour = (ServerUtils.CurrentTimeMillis() + 25200000L) / 3600000L;
            if (_daiHoiCycleHour != curHour)
            {
                _daiHoiCycleHour = curHour;
                DaiHoiEntries.Clear();
            }
        }

        private static string ResolveDaiHoiBang(Character ch)
        {
            var r = DatabaseManager.Cache.Gi().GetRealm(ch.RealmId);
            if (r.Index < DatabaseManager.Cache.Gi().GetRealm("luyen_khi_4").Index)
                return null;
            if (r.Index >= DatabaseManager.Cache.Gi().GetRealm("truc_co_1").Index)
                return "truc_co";
            return "luyen_khi";
        }

        private static void PushDaiHoiState(Character ch, string why = "")
        {
            if (ch?.Player?.Session == null) return;
            EnsureDaiHoiCycle();

            int cntLk = 0, cntTc = 0;
            foreach (var kv in DaiHoiEntries)
            {
                if (kv.Value == "truc_co") cntTc++;
                else cntLk++;
            }

            bool daGhi = DaiHoiEntries.TryGetValue(ch.Uid, out var regBang);
            string bang = daGhi ? regBang : (ResolveDaiHoiBang(ch) ?? "luyen_khi");
            string tenBang = bang == "truc_co" ? "Trúc Cơ" : "Luyện Khí";

            long nowMs = ServerUtils.CurrentTimeMillis();
            var vnNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7));
            var cycleStart = new DateTimeOffset(vnNow.Year, vnNow.Month, vnNow.Day, vnNow.Hour, 0, 0, TimeSpan.FromHours(7));
            long moDangKyLuc = cycleStart.ToUnixTimeMilliseconds();
            long moPhongChoLuc = cycleStart.AddMinutes(45).ToUnixTimeMilliseconds();
            long batDauLuc = cycleStart.AddMinutes(50).ToUnixTimeMilliseconds();
            long ketThucLuc = cycleStart.AddMinutes(60).ToUnixTimeMilliseconds();
            string giaiDoan = nowMs < moPhongChoLuc ? "DANG_KY"
                            : nowMs < batDauLuc ? "PHONG_CHO"
                            : "DANG_DAU";

            var payload = new
            {
                serverNow = nowMs,
                lich = new
                {
                    bayGio = nowMs,
                    giaiDoan,
                    moDangKyLuc,
                    moPhongChoLuc,
                    batDauLuc,
                    ketThucLuc,
                    gio = vnNow.Hour
                },
                soNguoi = cntLk + cntTc,
                soNguoiBang = new { luyen_khi = cntLk, truc_co = cntTc },
                toiDa = 128,
                toiDaBang = new { luyen_khi = 128, truc_co = 64 },
                tangToiThieu = 4,
                tangToiDa = 13,
                daGhiDanh = daGhi,
                bang,
                tenBang,
                trangThai = daGhi ? "GHI_DANH" : "CHUA_GHI_DANH",
                thangMayVong = 0,
                dangDau = false,
                trongDai = false,
                kyXong = false,
                nhanhDau = new
                {
                    luyen_khi = new { soNguoi = cntLk, vong = 0, xong = false },
                    truc_co = new { soNguoi = cntTc, vong = 0, xong = false }
                },
                why = why ?? ""
            };

            ch.Player.Session.SendMessage(new Message(CMD.OP_DAIHOI, payload));
        }

        private static void HandleDaiHoi(Character ch, JObject p)
        {
            if (ch == null) return;
            EnsureDaiHoiCycle();
            var act = (p.Value<string>("act") ?? "xem").Trim().ToLowerInvariant();
            string why = "";

            if (act == "ghi_danh" || act == "ghidanh")
            {
                var bang = ResolveDaiHoiBang(ch);
                if (bang == null)
                {
                    why = "Cần đạt tối thiểu Luyện Khí Tầng 4 để ghi danh Đại Hội Tu Tiên.";
                }
                else
                {
                    int curCount = 0;
                    foreach (var kv in DaiHoiEntries)
                        if (kv.Value == bang) curCount++;
                    int cap = bang == "truc_co" ? 64 : 128;
                    if (!DaiHoiEntries.ContainsKey(ch.Uid) && curCount >= cap)
                    {
                        why = "Bảng đấu kỳ này đã đủ người ghi danh.";
                    }
                    else
                    {
                        DaiHoiEntries[ch.Uid] = bang;
                        ch.Player?.Session?.SendMessage(Service.Toast($"Đã ghi danh Đại Hội Tu Tiên (Bảng {(bang == "truc_co" ? "Trúc Cơ" : "Luyện Khí")})!"));
                    }
                }
            }
            else if (act == "vao")
            {
                MapManager.Gi().JoinMap(ch, "dai_hoi_cho", 1);
                ch.Player?.Session?.SendMessage(Service.Toast("Đã vào Phòng Chờ Đại Hội Tu Tiên!"));
            }
            else if (act == "xem_tran" || act == "xemtran")
            {
                MapManager.Gi().JoinMap(ch, "dai_hoi_dau", 1);
                ch.Player?.Session?.SendMessage(Service.Toast("Đang quan chiến Lôi Đài Đại Hội Tu Tiên!"));
            }
            else if (act == "huy")
            {
                if (DaiHoiEntries.TryRemove(ch.Uid, out _))
                    ch.Player?.Session?.SendMessage(Service.Toast("Đã rút tên khỏi sổ Đại Hội Tu Tiên."));
            }
            else if (act == "roi")
            {
                var tv = DatabaseManager.Cache.Gi().GetMap("tan_vien");
                int tile = DatabaseManager.Cache.Gi().TileSize;
                MapManager.Gi().JoinMap(ch, "tan_vien", 1, (tv?.Spawn?.Tx ?? 8) * tile + tile / 2, (tv?.Spawn?.Ty ?? 26) * tile + tile - 4, 0);
            }

            PushDaiHoiState(ch, why);
        }
    }
}

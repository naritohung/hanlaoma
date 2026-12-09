using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Tam Lộ Tranh Phong — 5v5 MOBA 3 đường (map `tam_lo` 112x112).
    /// Bám sát protocol TamLo + TamLoVe + TamLoUI của client gốc:
    /// - Đội 0: Thanh Long (Nhà 10.5, 101.5 | Suối 6.5, 105.5)
    /// - Đội 1: Xích Phụng (Nhà 101.5, 10.5 | Suối 105.5, 6.5)
    /// - 11 Trụ + 1 Nhà Chính mỗi đội, lính 3 đường (Cận/Xa/Pháo/Siêu Cấp), Cổ Long, Baron, 6 bãi rừng/bên
    /// - Lệnh: tamlo.xem, ghiDanh, huy, chapNhan, vao, xemDs, xemTran, roi, bang, hoiThanh, dauHang, doi, bxh
    /// </summary>
    public static class TamLoHandler
    {
        private const string MAP_ID = "tam_lo";
        private const double TILE = 32.0;
        private const int MATCH_MAX_SEC = 1800; // 30 phút tối đa
        private const int WAVE_INTERVAL_MS = 30000;
        private const int DRAGON_RESPAWN_MS = 240000;
        private const int BARON_RESPAWN_MS = 360000;
        private const int RECALL_MS = 6000;
        private const double TOWER_RANGE = 330.0;
        private const double MINION_DETECT = 260.0;

        // Tọa độ gốc (đơn vị tile) khớp 100% TamLo của client
        private static readonly (double x, double y)[] NHA = { (10.5, 101.5), (101.5, 10.5) };
        private static readonly (double x, double y)[] SUOI = { (6.5, 105.5), (105.5, 6.5) };
        private static readonly (double x, double y) HO_RONG = (84.5, 84.5);
        private static readonly (double x, double y) HO_BARON = (27.5, 27.5);
        private static readonly double[] TRU_F = { 0.38, 0.23, 0.11 };

        private static readonly (double x, double y)[][] DUONG =
        {
            new[] { (11.5, 88.0), (11.5, 15.5), (15.5, 11.5), (88.0, 11.5) },    // Top
            new[] { (20.0, 92.0), (92.0, 20.0) },                                // Mid
            new[] { (24.0, 100.5), (96.5, 100.5), (100.5, 96.5), (100.5, 24.0) } // Bot
        };

        private static readonly (double x, double y)[][] TRU_NHA =
        {
            new[] { (14.5, 95.5), (16.5, 97.5) },
            new[] { (95.5, 14.5), (97.5, 16.5) }
        };

        private static readonly (string id, double x, double y, string boss, string sub, int subCount)[] BAI_RUNG =
        {
            ("lam",   24.0, 62.0, "tl_lam_tuong",  "tl_lam_nho",   2),
            ("soi",   26.0, 78.0, "tl_soi_lon",    "tl_soi_nho",   2),
            ("nhen",  17.0, 68.0, "tl_nhen",       null,           0),
            ("xich",  62.0, 88.0, "tl_xich_tuong", "tl_xich_nho",  2),
            ("dieu",  48.0, 82.0, "tl_dieu_lon",   "tl_dieu_nho",  2),
            ("thach", 76.0, 95.0, "tl_thach_lon",  "tl_thach_nho", 2),
        };

        private sealed record ShopItem(string Id, int Cost, int MonthlyLimit);
        private static readonly ShopItem[] QUAY_DOI =
        {
            new("phu_thanh_tam",       3,   0),
            new("phu_kim_o",           10,  0),
            new("phu_kim_long",        10,  0),
            new("pha_canh_dan",        10,  0),
            new("yeu_dan_cap_1",       20,  0),
            new("manh_yeu_dan_cap_3",  20,  0),
            new("dinh_co_dan_phuong",  20,  2),
            new("manh_yeu_dan_cap_4",  50,  0),
            new("manh_yeu_dan_cap_5",  120, 0),
        };

        private sealed class PlayerStat
        {
            public string Uid;
            public string Name;
            public int Team;
            public int Kills;
            public int Deaths;
            public int Assists { get; set; }
            public int Towers { get; set; }
            public int Minions { get; set; }
            public long RecallEndMs;
            public bool SurrenderVoted;
        }

        private sealed class TamLoMatch
        {
            public string MatchId;
            public int ZoneId;
            public string RealmName = "Trúc Cơ";
            public long StartedAtMs;
            public long EndedAtMs;
            public bool Finished;
            public int WinnerTeam = -1;
            public int WaveCount;
            public long NextWaveAtMs;
            public long NextNhipAtMs;
            public int[] TeamKills = new int[2];
            public int[] TowersAlive = { 11, 11 };
            public int[] DragonKills = new int[2];
            public int DragonTotalSpawned;
            public bool DragonAlive;
            public long DragonRespawnAtMs;
            public bool BaronAlive;
            public long BaronRespawnAtMs;
            public long[] BaronBuffUntilMs = new long[2];
            public ConcurrentDictionary<string, PlayerStat> Players = new();
            public ConcurrentDictionary<string, byte> Spectators = new();
            public ConcurrentDictionary<string, (double x, double y, string mapId)> ReturnPos = new();
            public int UnitSeq;
        }

        private static readonly object _queueLock = new();
        private static readonly List<(string uid, string name)> _queue = new();
        private static readonly ConcurrentDictionary<int, TamLoMatch> _matchesByZone = new();
        private static readonly ConcurrentDictionary<string, int> _playerMatchZone = new();
        private static readonly ConcurrentDictionary<string, int> _spectatorZone = new();
        private static readonly ConcurrentDictionary<string, int> _leaderboard = new();
        private static int _matchSeq = 0;

        public static bool IsTamLoMap(string mapId) => string.Equals(mapId, MAP_ID, StringComparison.OrdinalIgnoreCase);

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == null || !cmd.StartsWith("tamlo.", StringComparison.Ordinal)) return false;
            string act = cmd.Substring(6);

            switch (act)
            {
                case "xem":
                    HandleXem(ch, rid);
                    return true;
                case "ghiDanh":
                    HandleGhiDanh(ch, rid);
                    return true;
                case "huy":
                    HandleHuy(ch, rid);
                    return true;
                case "chapNhan":
                case "vao":
                    HandleVao(ch, rid);
                    return true;
                case "xemDs":
                    HandleXemDs(ch, rid);
                    return true;
                case "xemTran":
                    HandleXemTran(ch, args, rid);
                    return true;
                case "roi":
                    HandleRoi(ch, rid);
                    return true;
                case "bang":
                    HandleBang(ch, rid);
                    return true;
                case "hoiThanh":
                    HandleHoiThanh(ch, rid);
                    return true;
                case "dauHang":
                    HandleDauHang(ch, args, rid);
                    return true;
                case "doi":
                    HandleDoi(ch, args, rid);
                    return true;
                case "bxh":
                    HandleBxh(ch, rid);
                    return true;
                default:
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "lenh_khong_hop_le", toast: "Lệnh Tam Lộ không hợp lệ: " + act));
                    return true;
            }
        }

        private static void HandleXem(CharModel ch, int rid)
        {
            var st = BuildPlayerStatus(ch);
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "st", st }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["st"] = st }));
        }

        private static void HandleGhiDanh(CharModel ch, int rid)
        {
            if (_playerMatchZone.TryGetValue(ch.Uid, out var existingZone)
                && _matchesByZone.TryGetValue(existingZone, out var em) && !em.Finished)
            {
                EnterMatchZone(ch, em, em.Players.TryGetValue(ch.Uid, out var ps) ? ps.Team : 0);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Quay lại trận Tam Lộ Tranh Phong!"));
                return;
            }

            // Nếu có trận đang mở chưa đủ 10 người -> ghép vào luôn
            var openMatch = _matchesByZone.Values.FirstOrDefault(m => !m.Finished && m.Players.Count < 10);
            if (openMatch != null)
            {
                int team0 = openMatch.Players.Values.Count(x => x.Team == 0);
                int team1 = openMatch.Players.Values.Count(x => x.Team == 1);
                int team = team0 <= team1 ? 0 : 1;
                JoinMatch(ch, openMatch, team);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã vào trận Tam Lộ ({(team == 0 ? "Thanh Long" : "Xích Phụng")})!"));
                return;
            }

            lock (_queueLock)
            {
                _queue.RemoveAll(q => q.uid == ch.Uid);
                _queue.Add((ch.Uid, ch.Name));
            }
            var match = CreateMatchAndStart(ch);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Khai chiến Tam Lộ Tranh Phong! Đồng đội & đối thủ có thể ghi danh vào tiếp."));
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "st", st = BuildPlayerStatus(ch) }));
            BroadcastBanner(match, "Tam Lộ Tranh Phong khai chiến! 3 đường xuất binh!");
        }

        private static void HandleHuy(CharModel ch, int rid)
        {
            lock (_queueLock) { _queue.RemoveAll(q => q.uid == ch.Uid); }
            var st = BuildPlayerStatus(ch);
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "st", st }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã hủy ghi danh Tam Lộ."));
        }

        private static void HandleVao(CharModel ch, int rid)
        {
            if (_playerMatchZone.TryGetValue(ch.Uid, out var z) && _matchesByZone.TryGetValue(z, out var m) && !m.Finished)
            {
                int team = m.Players.TryGetValue(ch.Uid, out var ps) ? ps.Team : 0;
                EnterMatchZone(ch, m, team);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                return;
            }
            HandleGhiDanh(ch, rid);
        }

        private static void HandleXemDs(CharModel ch, int rid)
        {
            long now = ServerUtils.CurrentTimeMillis();
            var list = _matchesByZone.Values
                .Where(m => !m.Finished)
                .OrderByDescending(m => m.Players.Count)
                .Take(10)
                .Select(m => new
                {
                    id = m.MatchId,
                    zone = m.ZoneId,
                    bang = m.RealmName,
                    so = m.ZoneId,
                    t = Math.Max(0, (int)((now - m.StartedAtMs) / 1000)),
                    ha = new[] { m.TeamKills[0], m.TeamKills[1] },
                    tru = new[] { m.TowersAlive[0], m.TowersAlive[1] },
                    xem = m.Spectators.Count,
                    doi = new[]
                    {
                        m.Players.Values.Where(x => x.Team == 0).Select(x => x.Name).ToArray(),
                        m.Players.Values.Where(x => x.Team == 1).Select(x => x.Name).ToArray()
                    }
                }).ToArray();

            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "xem", ds = list }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["ds"] = list }));
        }

        private static void HandleXemTran(CharModel ch, JObject args, int rid)
        {
            string matchId = args?.Value<string>("id") ?? "";
            var match = _matchesByZone.Values.FirstOrDefault(m => !m.Finished && (string.IsNullOrEmpty(matchId) || m.MatchId == matchId));
            if (match == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "khong_co_tran", toast: "Hiện không có trận Tam Lộ nào đang diễn ra."));
                return;
            }

            if (!IsTamLoMap(ch.MapId))
                match.ReturnPos[ch.Uid] = (ch.X, ch.Y, ch.MapId);
            match.Spectators[ch.Uid] = 1;
            _spectatorZone[ch.Uid] = match.ZoneId;

            MapManager.Gi().JoinMap(ch, MAP_ID, match.ZoneId, (int)(56 * TILE), (int)(56 * TILE), 0);
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "xemMoi", id = match.MatchId, doi = -1, xem = true }));
            SendNhipTo(ch, match, ServerUtils.CurrentTimeMillis());
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đang quan chiến Tam Lộ Tranh Phong."));
        }

        private static void HandleRoi(CharModel ch, int rid)
        {
            TamLoMatch match = null;
            if (_spectatorZone.TryRemove(ch.Uid, out var sz) && _matchesByZone.TryGetValue(sz, out var sm))
            {
                sm.Spectators.TryRemove(ch.Uid, out _);
                match = sm;
            }
            else if (_playerMatchZone.TryRemove(ch.Uid, out var pz) && _matchesByZone.TryGetValue(pz, out var pm))
            {
                pm.Players.TryRemove(ch.Uid, out _);
                match = pm;
            }

            string backMap = "tan_vien";
            int bx = 640, by = 520;
            if (match != null && match.ReturnPos.TryGetValue(ch.Uid, out var rp) && !IsTamLoMap(rp.mapId))
            {
                backMap = rp.mapId;
                bx = (int)rp.x;
                by = (int)rp.y;
            }
            MapManager.Gi().JoinMap(ch, backMap, 1, bx, by, 0);
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "st", st = BuildPlayerStatus(ch) }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã rời Tam Lộ Tranh Phong."));
        }

        private static void HandleBang(CharModel ch, int rid)
        {
            var match = FindMatchFor(ch);
            if (match == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "khong_trong_tran", toast: "Không ở trong trận Tam Lộ."));
                return;
            }
            var bang = BuildScoreboard(match);
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "bang", bang }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["bang"] = bang }));
        }

        private static void HandleHoiThanh(CharModel ch, int rid)
        {
            var match = FindMatchFor(ch);
            if (match == null || !match.Players.TryGetValue(ch.Uid, out var ps))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "khong_trong_tran", toast: "Chỉ dùng Hồi Thành trong trận Tam Lộ."));
                return;
            }
            long now = ServerUtils.CurrentTimeMillis();
            ps.RecallEndMs = now + RECALL_MS;
            ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "hoiThanh", den = ps.RecallEndMs, ms = RECALL_MS }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đang vận công Hồi Thành (6 giây)..."));
        }

        private static void HandleDauHang(CharModel ch, JObject args, int rid)
        {
            var match = FindMatchFor(ch);
            if (match == null || match.Finished || !match.Players.TryGetValue(ch.Uid, out var ps))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "khong_trong_tran"));
                return;
            }
            bool yes = args?.Value<bool?>("dongY") ?? true;
            ps.SurrenderVoted = yes;
            var teamMembers = match.Players.Values.Where(x => x.Team == ps.Team).ToList();
            int votedYes = teamMembers.Count(x => x.SurrenderVoted);
            int needed = Math.Max(1, (int)Math.Ceiling(teamMembers.Count * 0.7));

            BroadcastToMatch(match, new Message("tamlo", new { act = "dh", doi = ps.Team, dongY = votedYes, can = needed, tong = teamMembers.Count }));
            if (votedYes >= needed)
            {
                FinishMatch(match, 1 - ps.Team, "Đội đối phương đầu hàng!");
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        private static void HandleDoi(CharModel ch, JObject args, int rid)
        {
            string itemId = args?.Value<string>("id") ?? "";
            int qty = Math.Clamp(args?.Value<int?>("n") ?? 1, 1, 99);
            var entry = QUAY_DOI.FirstOrDefault(x => x.Id == itemId);
            if (entry == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "khong_co_mon", toast: "Vật phẩm không có trong quầy đổi Tam Lộ."));
                return;
            }

            int cost = entry.Cost * qty;
            int curPts = GetTamLoPoints(ch);
            if (curPts < cost)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "thieu_diem", toast: $"Cần {cost} Điểm Tam Lộ (đang có {curPts})."));
                return;
            }

            SetTamLoPoints(ch, curPts - cost);
            AddBagItem(ch, entry.Id, qty, bound: true);
            ch.Dirty = true;
            ch.CharacterHandler.PushState("tamlo_doi");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã đổi x{qty} {entry.Id} (-{cost} Điểm Tam Lộ).",
                extra: new Dictionary<string, object> { ["diem"] = GetTamLoPoints(ch) }));
        }

        private static void HandleBxh(CharModel ch, int rid)
        {
            var top = _leaderboard.OrderByDescending(kv => kv.Value).Take(20).Select((kv, idx) =>
            {
                var online = ClientManager.Gi().GetCharacter(kv.Key);
                return new { hang = idx + 1, uid = kv.Key, ten = online?.Name ?? kv.Key, diem = kv.Value };
            }).ToArray();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["bxh"] = top,
                ["diem"] = GetTamLoPoints(ch)
            }));
        }

        public static void AdminStartNow(CharModel ch)
        {
            var match = CreateMatchAndStart(ch);
            ch.CharacterHandler.SendMessage(Service.Chat(ch.Uid, "Hệ Thống", $"[Admin] Đã khởi tạo trận Tam Lộ #{match.ZoneId}!"));
        }

        private static TamLoMatch CreateMatchAndStart(CharModel host)
        {
            var map = MapManager.Gi().GetMap(MAP_ID);
            int maxZones = Math.Max(1, map?.Zones.Count ?? 1);
            int zoneId = 1 + (System.Threading.Interlocked.Increment(ref _matchSeq) % maxZones);
            long now = ServerUtils.CurrentTimeMillis();
            var realm = Cache.Gi().GetRealm(host.RealmId);

            var match = new TamLoMatch
            {
                MatchId = $"tl_{zoneId}_{now % 100000}",
                ZoneId = zoneId,
                RealmName = realm?.Name ?? "Trúc Cơ",
                StartedAtMs = now,
                NextWaveAtMs = now + 5000,
                NextNhipAtMs = now + 1000,
                DragonAlive = false,
                DragonRespawnAtMs = now + 45000,
                BaronAlive = false,
                BaronRespawnAtMs = now + 120000,
            };

            _matchesByZone[zoneId] = match;

            var zone = MapManager.Gi().GetZone(MAP_ID, zoneId);
            if (zone != null)
            {
                lock (zone.Monsters)
                {
                    zone.Monsters.Clear();
                }
                SpawnStructures(zone, match);
                SpawnAllJungleCamps(zone, match);
            }

            List<string> pendingUids;
            lock (_queueLock)
            {
                pendingUids = _queue.Select(q => q.uid).Distinct().Take(10).ToList();
                _queue.RemoveAll(q => pendingUids.Contains(q.uid));
            }
            if (!pendingUids.Contains(host.Uid)) pendingUids.Insert(0, host.Uid);

            for (int i = 0; i < pendingUids.Count; i++)
            {
                var c = ClientManager.Gi().GetCharacter(pendingUids[i]);
                if (c != null) JoinMatch(c, match, i % 2);
            }
            return match;
        }

        private static void JoinMatch(CharModel ch, TamLoMatch match, int team)
        {
            if (!IsTamLoMap(ch.MapId))
                match.ReturnPos[ch.Uid] = (ch.X, ch.Y, ch.MapId);

            match.Players[ch.Uid] = new PlayerStat
            {
                Uid = ch.Uid,
                Name = ch.Name,
                Team = team
            };
            _playerMatchZone[ch.Uid] = match.ZoneId;
            EnterMatchZone(ch, match, team);
        }

        private static void EnterMatchZone(CharModel ch, TamLoMatch match, int team)
        {
            var sp = SUOI[team == 1 ? 1 : 0];
            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Downed = false;
            MapManager.Gi().JoinMap(ch, MAP_ID, match.ZoneId, (int)(sp.x * TILE), (int)(sp.y * TILE), team == 0 ? 1 : -1);

            ch.CharacterHandler.SendMessage(new Message("tamlo", new
            {
                act = "khoi",
                id = match.MatchId,
                doi = team,
                tenDoi = team == 0 ? "Thanh Long" : "Xích Phụng",
                t = 0
            }));
            SendNhipTo(ch, match, ServerUtils.CurrentTimeMillis());
        }

        // ==================== WORLD SPAWNING ====================

        private static void SpawnStructures(Zone zone, TamLoMatch match)
        {
            for (int team = 0; team < 2; team++)
            {
                var nha = MakeTamLoUnit($"nha_{team}", "tl_nha", NHA[team].x * TILE, NHA[team].y * TILE,
                    hp: 18000, team: team, role: "nha", lane: -1);
                nha.TamLoInvuln = true;
                AddUnit(zone, nha);

                for (int i = 0; i < 2; i++)
                {
                    var p = TRU_NHA[team][i];
                    var t = MakeTamLoUnit($"tru_nha_{team}_{i}", "tl_tru", p.x * TILE, p.y * TILE,
                        hp: 9000, team: team, role: "tru", lane: -1);
                    AddUnit(zone, t);
                }

                for (int lane = 0; lane < 3; lane++)
                {
                    var pts = DUONG[lane];
                    for (int tier = 0; tier < 3; tier++)
                    {
                        double frac = team == 0 ? TRU_F[tier] : (1.0 - TRU_F[tier]);
                        var pos = SamplePath(pts, frac);
                        int hp = tier == 0 ? 5500 : tier == 1 ? 7000 : 8500;
                        var t = MakeTamLoUnit($"tru_{team}_{lane}_{tier}", "tl_tru", pos.x * TILE, pos.y * TILE,
                            hp: hp, team: team, role: "tru", lane: lane);
                        AddUnit(zone, t);
                    }
                }
            }
        }

        private static void SpawnAllJungleCamps(Zone zone, TamLoMatch match)
        {
            for (int side = 0; side < 2; side++)
            {
                foreach (var camp in BAI_RUNG)
                {
                    double x = (side == 0 ? camp.x : 112.0 - camp.x) * TILE;
                    double y = (side == 0 ? camp.y : 112.0 - camp.y) * TILE;
                    string key = $"rung_{side}_{camp.id}";
                    AddUnit(zone, MakeTamLoUnit($"{key}_b", camp.boss, x, y, hp: 2400, team: 2, role: "rung", lane: -1));
                    if (!string.IsNullOrEmpty(camp.sub))
                    {
                        for (int i = 0; i < camp.subCount; i++)
                        {
                            double ox = i == 0 ? -28 : 28;
                            AddUnit(zone, MakeTamLoUnit($"{key}_s{i}", camp.sub, x + ox, y + 20, hp: 900, team: 2, role: "rung", lane: -1));
                        }
                    }
                }
            }
        }

        private static void SpawnMinionWave(Zone zone, TamLoMatch match)
        {
            match.WaveCount++;
            bool hasCannon = (match.WaveCount % 3) == 0;
            bool team0Super = match.TowersAlive[1] <= 3;
            bool team1Super = match.TowersAlive[0] <= 3;

            for (int team = 0; team < 2; team++)
            {
                bool isSuper = (team == 0 && team0Super) || (team == 1 && team1Super);
                for (int lane = 0; lane < 3; lane++)
                {
                    var pts = DUONG[lane];
                    var start = team == 0 ? pts[0] : pts[pts.Length - 1];
                    int startWp = team == 0 ? 1 : pts.Length - 2;
                    double sx = start.x * TILE, sy = start.y * TILE;

                    for (int i = 0; i < 3; i++)
                    {
                        var u = MakeTamLoUnit($"lm_{++match.UnitSeq}", "tl_linh_can",
                            sx + (i - 1) * 18, sy + (team == 0 ? -12 : 12), hp: 460 + match.WaveCount * 15, team: team, role: "linh", lane: lane);
                        u.TamLoWaypoint = startWp;
                        AddUnit(zone, u);
                    }
                    for (int i = 0; i < 2; i++)
                    {
                        var u = MakeTamLoUnit($"lx_{++match.UnitSeq}", "tl_linh_xa",
                            sx + (i == 0 ? -14 : 14), sy + (team == 0 ? 14 : -14), hp: 320 + match.WaveCount * 10, team: team, role: "linh", lane: lane);
                        u.TamLoWaypoint = startWp;
                        AddUnit(zone, u);
                    }
                    if (isSuper)
                    {
                        var u = MakeTamLoUnit($"ls_{++match.UnitSeq}", "tl_linh_sieu", sx, sy, hp: 1600 + match.WaveCount * 40, team: team, role: "linh", lane: lane);
                        u.TamLoWaypoint = startWp;
                        AddUnit(zone, u);
                    }
                    else if (hasCannon)
                    {
                        var u = MakeTamLoUnit($"lp_{++match.UnitSeq}", "tl_linh_phao", sx, sy, hp: 900 + match.WaveCount * 25, team: team, role: "linh", lane: lane);
                        u.TamLoWaypoint = startWp;
                        AddUnit(zone, u);
                    }
                }
            }
        }

        // ==================== ZONE TICK (MOBA ENGINE) ====================

        public static void TickZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || !IsTamLoMap(zone.Map.Id)) return;
            if (!_matchesByZone.TryGetValue(zone.Id, out var match) || match.Finished) return;

            var players = zone.Characters.Values.ToList();

            // 1. Fountain healing & Recall completion
            foreach (var ch in players)
            {
                if (!match.Players.TryGetValue(ch.Uid, out var ps)) continue;
                var sp = SUOI[ps.Team];
                double distSuoi = Hypot(ch.X - sp.x * TILE, ch.Y - sp.y * TILE);
                if (distSuoi <= 210 && ch.Hp > 0)
                {
                    ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(40, (int)(ch.HpMax * 0.14 * dtSec)));
                    ch.Mp = Math.Min(ch.MpMax, ch.Mp + Math.Max(30, (int)(ch.MpMax * 0.18 * dtSec)));
                }

                if (ps.RecallEndMs > 0 && nowMs >= ps.RecallEndMs)
                {
                    ps.RecallEndMs = 0;
                    ch.X = (int)(sp.x * TILE);
                    ch.Y = (int)(sp.y * TILE);
                    ch.Hp = ch.HpMax;
                    ch.Mp = ch.MpMax;
                    ch.CharacterHandler.SendMessage(new Message("tamlo", new { act = "hoiThanhXong", x = (int)ch.X, y = (int)ch.Y }));
                }
            }

            // 2. Minion waves every 30s
            if (nowMs >= match.NextWaveAtMs)
            {
                match.NextWaveAtMs = nowMs + WAVE_INTERVAL_MS;
                SpawnMinionWave(zone, match);
            }

            // 3. Cổ Long & Baron Spawns
            if (!match.DragonAlive && match.DragonTotalSpawned < 4 && nowMs >= match.DragonRespawnAtMs)
            {
                match.DragonAlive = true;
                match.DragonTotalSpawned++;
                AddUnit(zone, MakeTamLoUnit($"co_long_{match.DragonTotalSpawned}", "tl_rong",
                    HO_RONG.x * TILE, HO_RONG.y * TILE, hp: 11000 + match.DragonTotalSpawned * 2000, team: 2, role: "rong", lane: -1));
                BroadcastBanner(match, $"Cổ Long (con thứ {match.DragonTotalSpawned}) đã hiện thân tại Hồ Long!");
            }
            if (!match.BaronAlive && nowMs >= match.BaronRespawnAtMs)
            {
                match.BaronAlive = true;
                AddUnit(zone, MakeTamLoUnit($"baron_{++match.UnitSeq}", "tl_baron",
                    HO_BARON.x * TILE, HO_BARON.y * TILE, hp: 19000, team: 2, role: "baron", lane: -1));
                BroadcastBanner(match, "Ma Mãng Baron đã xuất hiện tại Hồ Baron!");
            }

            // 4. Snapshot units & check structures / objectives
            List<MonsterMap> units;
            lock (zone.Monsters)
            {
                zone.Monsters.RemoveAll(m => m.Dead && m.TamLoRole == "linh" && nowMs - m.LastHitAtMs > 2000);
                units = zone.Monsters.ToList();
            }

            int[] towersAlive = { 0, 0 };
            int[] nexusTowersAlive = { 0, 0 };
            MonsterMap[] nexus = new MonsterMap[2];

            foreach (var u in units)
            {
                if (u.TamLoRole == "nha" && u.TamLoTeam is 0 or 1)
                {
                    nexus[u.TamLoTeam.Value] = u;
                    if (u.Dead || u.Hp <= 0)
                    {
                        FinishMatch(match, 1 - u.TamLoTeam.Value, $"Nhà Chính {(u.TamLoTeam.Value == 0 ? "Thanh Long" : "Xích Phụng")} đã sụp đổ!");
                        return;
                    }
                }
                else if (u.TamLoRole == "tru" && !u.Dead && u.TamLoTeam is 0 or 1)
                {
                    towersAlive[u.TamLoTeam.Value]++;
                    if (u.Id.StartsWith("tru_nha_", StringComparison.Ordinal))
                        nexusTowersAlive[u.TamLoTeam.Value]++;
                }
                else if (u.TamLoRole == "rong" && u.Dead && match.DragonAlive)
                {
                    match.DragonAlive = false;
                    match.DragonRespawnAtMs = nowMs + DRAGON_RESPAWN_MS;
                    int killerTeam = FindTeamByUid(match, u.AggroUid);
                    match.DragonKills[killerTeam]++;
                    BroadcastBanner(match, $"Đội {(killerTeam == 1 ? "Xích Phụng" : "Thanh Long")} đã hạ gục Cổ Long! (+10% Công Toàn Đội)");
                }
                else if (u.TamLoRole == "baron" && u.Dead && match.BaronAlive)
                {
                    match.BaronAlive = false;
                    match.BaronRespawnAtMs = nowMs + BARON_RESPAWN_MS;
                    int killerTeam = FindTeamByUid(match, u.AggroUid);
                    match.BaronBuffUntilMs[killerTeam] = nowMs + 180000;
                    BroadcastBanner(match, $"Đội {(killerTeam == 1 ? "Xích Phụng" : "Thanh Long")} đoạt Ấn Baron! (Cường hóa lính 3 phút)");
                }
            }

            match.TowersAlive[0] = towersAlive[0];
            match.TowersAlive[1] = towersAlive[1];
            for (int tm = 0; tm < 2; tm++)
            {
                if (nexus[tm] != null)
                    nexus[tm].TamLoInvuln = nexusTowersAlive[tm] > 0;
            }

            // 5. AI cho Trụ & Lính 3 đường
            foreach (var u in units)
            {
                if (u.Dead || u.Hp <= 0) continue;
                if (u.TamLoRole == "tru" && u.TamLoTeam is 0 or 1)
                    TickTower(u, units, players, match, nowMs);
                else if (u.TamLoRole == "linh" && u.TamLoTeam is 0 or 1)
                    TickMinion(u, units, players, match, nowMs, dtSec);
            }

            // 6. Hết 30 phút
            if ((nowMs - match.StartedAtMs) / 1000 >= MATCH_MAX_SEC)
            {
                int win = match.TowersAlive[0] != match.TowersAlive[1]
                    ? (match.TowersAlive[0] > match.TowersAlive[1] ? 0 : 1)
                    : (match.TeamKills[0] >= match.TeamKills[1] ? 0 : 1);
                FinishMatch(match, win, "Hết 30 phút thi đấu — phân định theo Trụ & Hạ Gục!");
                return;
            }

            // 7. Phát nhịp mỗi giây
            if (nowMs >= match.NextNhipAtMs)
            {
                match.NextNhipAtMs = nowMs + 1000;
                BroadcastToMatch(match, BuildNhipMessage(match, nowMs, nexus));
            }
        }

        private static void TickTower(MonsterMap tower, List<MonsterMap> units, List<CharModel> players, TamLoMatch match, long nowMs)
        {
            if (nowMs - tower.LastHitAtMs < 1150) return;
            int enemyTeam = 1 - tower.TamLoTeam.Value;

            MonsterMap targetMob = null;
            double bestD = TOWER_RANGE;
            foreach (var m in units)
            {
                if (m.Dead || m.TamLoTeam != enemyTeam || m.TamLoRole != "linh") continue;
                double d = Hypot(m.X - tower.X, m.Y - tower.Y);
                if (d < bestD) { bestD = d; targetMob = m; }
            }

            if (targetMob != null)
            {
                tower.LastHitAtMs = nowMs;
                tower.TamLoAttackSeq++;
                tower.TamLoAttackX = (int)targetMob.X;
                tower.TamLoAttackY = (int)targetMob.Y;
                targetMob.Hp = Math.Max(0, targetMob.Hp - 260);
                if (targetMob.Hp <= 0) { targetMob.Dead = true; targetMob.LastHitAtMs = nowMs; }
                return;
            }

            CharModel targetPl = null;
            bestD = TOWER_RANGE;
            foreach (var pl in players)
            {
                if (pl.Hp <= 0 || !match.Players.TryGetValue(pl.Uid, out var ps) || ps.Team != enemyTeam) continue;
                double d = Hypot(pl.X - tower.X, pl.Y - tower.Y);
                if (d < bestD) { bestD = d; targetPl = pl; }
            }
            if (targetPl != null)
            {
                tower.LastHitAtMs = nowMs;
                tower.TamLoAttackSeq++;
                tower.TamLoAttackX = (int)targetPl.X;
                tower.TamLoAttackY = (int)targetPl.Y;
                int dmg = Math.Max(120, (int)(targetPl.HpMax * 0.14));
                targetPl.Hp = Math.Max(0, targetPl.Hp - dmg);
                if (targetPl.Hp <= 0) HandlePlayerKilledInMatch(targetPl, null, match);
            }
        }

        private static void TickMinion(MonsterMap u, List<MonsterMap> units, List<CharModel> players, TamLoMatch match, long nowMs, double dtSec)
        {
            int myTeam = u.TamLoTeam.Value;
            int enemyTeam = 1 - myTeam;
            bool isRanged = u.Type == "tl_linh_xa" || u.Type == "tl_linh_phao";
            double atkRange = isRanged ? 175.0 : 52.0;
            bool baronBuff = match.BaronBuffUntilMs[myTeam] > nowMs;

            MonsterMap target = null;
            double bestD = MINION_DETECT;
            foreach (var m in units)
            {
                if (m.Dead || m.TamLoTeam != enemyTeam || m.TamLoInvuln) continue;
                double d = Hypot(m.X - u.X, m.Y - u.Y);
                if (d < bestD) { bestD = d; target = m; }
            }

            if (target != null)
            {
                u.Dir = target.X < u.X ? -1 : 1;
                if (bestD <= atkRange)
                {
                    u.State = "idle";
                    if (nowMs - u.LastHitAtMs >= 1100)
                    {
                        u.LastHitAtMs = nowMs;
                        u.TamLoAttackSeq++;
                        u.TamLoAttackX = (int)target.X;
                        u.TamLoAttackY = (int)target.Y;
                        int dmg = u.Type switch
                        {
                            "tl_linh_sieu" => 150,
                            "tl_linh_phao" => 95,
                            "tl_linh_xa" => 55,
                            _ => 42
                        };
                        if (baronBuff) dmg = (int)(dmg * 1.45);
                        target.Hp = Math.Max(0, target.Hp - dmg);
                        if (target.Hp <= 0) { target.Dead = true; target.LastHitAtMs = nowMs; }
                    }
                    return;
                }
                MoveTowards(u, target.X, target.Y, 92.0, dtSec);
                return;
            }

            int lane = Math.Clamp(u.TamLoLane, 0, 2);
            var pts = DUONG[lane];
            int wp = Math.Clamp(u.TamLoWaypoint, 0, pts.Length - 1);
            double wx = pts[wp].x * TILE;
            double wy = pts[wp].y * TILE;

            if (Hypot(wx - u.X, wy - u.Y) < 42.0)
            {
                if (myTeam == 0 && wp < pts.Length - 1) u.TamLoWaypoint = wp + 1;
                else if (myTeam == 1 && wp > 0) u.TamLoWaypoint = wp - 1;
                else
                {
                    wx = NHA[enemyTeam].x * TILE;
                    wy = NHA[enemyTeam].y * TILE;
                }
            }
            MoveTowards(u, wx, wy, 90.0, dtSec);
        }

        private static void MoveTowards(MonsterMap u, double tx, double ty, double speed, double dtSec)
        {
            double dx = tx - u.X, dy = ty - u.Y;
            double dist = Hypot(dx, dy);
            if (dist < 1) { u.State = "idle"; return; }
            double step = Math.Min(dist, speed * dtSec);
            u.X += dx / dist * step;
            u.Y += dy / dist * step;
            u.Dir = dx < 0 ? -1 : 1;
            u.State = "wander";
        }

        private static void HandlePlayerKilledInMatch(CharModel victim, CharModel killer, TamLoMatch match)
        {
            if (!match.Players.TryGetValue(victim.Uid, out var vps)) return;
            vps.Deaths++;
            vps.RecallEndMs = 0;
            match.TeamKills[1 - vps.Team]++;
            if (killer != null && match.Players.TryGetValue(killer.Uid, out var kps))
                kps.Kills++;

            var sp = SUOI[vps.Team];
            victim.X = (int)(sp.x * TILE);
            victim.Y = (int)(sp.y * TILE);
            victim.Hp = victim.HpMax;
            victim.Mp = victim.MpMax;
            BroadcastToMatch(match, new Message("tamlo", new { act = "guc", uid = victim.Uid, ten = victim.Name, boi = killer?.Name ?? "Trụ" }));
            victim.CharacterHandler.SendMessage(new Message("tamlo", new { act = "hoiSinh", x = (int)victim.X, y = (int)victim.Y }));
        }

        private static void FinishMatch(TamLoMatch match, int winnerTeam, string reason)
        {
            if (match.Finished) return;
            match.Finished = true;
            match.WinnerTeam = winnerTeam;
            match.EndedAtMs = ServerUtils.CurrentTimeMillis();

            string winName = winnerTeam == 0 ? "Thanh Long" : "Xích Phụng";
            var bang = BuildScoreboard(match);

            foreach (var ps in match.Players.Values)
            {
                var ch = ClientManager.Gi().GetCharacter(ps.Uid);
                if (ch == null) continue;
                bool won = ps.Team == winnerTeam;
                int diem = won ? 12 : 4;
                int lt = won ? 3000 : 1000;
                SetTamLoPoints(ch, GetTamLoPoints(ch) + diem);
                ch.Stones += lt;
                ch.Dirty = true;
                ch.CharacterHandler.PushState("tamlo_ketqua");
                _leaderboard.AddOrUpdate(ch.Uid, diem, (_, old) => old + diem);

                ch.CharacterHandler.SendMessage(new Message("tamlo", new
                {
                    act = "ketqua",
                    thang = winnerTeam,
                    tenThang = winName,
                    lyDo = reason,
                    diem,
                    linhThach = lt,
                    bang
                }));
                ch.CharacterHandler.SendMessage(Service.Chat(ch.Uid, "Tam Lộ Tranh Phong",
                    $"{(won ? "CHIẾN THẮNG" : "THẤT BẠI")}! Đội {winName} thắng ({reason}). Nhận +{diem} Điểm Tam Lộ & +{lt} Linh Thạch."));
            }
        }

        // ==================== PACKETS & HELPERS ====================

        private static void SendNhipTo(CharModel ch, TamLoMatch match, long nowMs)
        {
            ch.CharacterHandler.SendMessage(BuildNhipMessage(match, nowMs, null));
        }

        private static Message BuildNhipMessage(TamLoMatch match, long nowMs, MonsterMap[] nexus)
        {
            int elapsed = Math.Max(0, (int)((nowMs - match.StartedAtMs) / 1000));
            int p0 = nexus?[0] != null && nexus[0].HpMax > 0 ? (int)Math.Round(100.0 * nexus[0].Hp / nexus[0].HpMax) : 100;
            int p1 = nexus?[1] != null && nexus[1].HpMax > 0 ? (int)Math.Round(100.0 * nexus[1].Hp / nexus[1].HpMax) : 100;
            return new Message("tamlo", new
            {
                act = "nhip",
                t = elapsed,
                serverNow = nowMs,
                cd = Math.Max(0, MATCH_MAX_SEC - elapsed),
                ha = new[] { match.TeamKills[0], match.TeamKills[1] },
                tru = new[] { match.TowersAlive[0], match.TowersAlive[1] },
                nha = new[] { p0, p1 },
                rong = new
                {
                    song = match.DragonAlive,
                    luc = match.DragonRespawnAtMs,
                    so = match.DragonTotalSpawned,
                    tran = 4,
                    dd = new[] { match.DragonKills[0], match.DragonKills[1] }
                },
                baron = new
                {
                    song = match.BaronAlive,
                    luc = match.BaronRespawnAtMs,
                    den = new[] { match.BaronBuffUntilMs[0], match.BaronBuffUntilMs[1] }
                }
            });
        }

        private static object BuildScoreboard(TamLoMatch match)
        {
            return new
            {
                ha = new[] { match.TeamKills[0], match.TeamKills[1] },
                tru = new[] { match.TowersAlive[0], match.TowersAlive[1] },
                rong = new[] { match.DragonKills[0], match.DragonKills[1] },
                doi = new[]
                {
                    match.Players.Values.Where(x => x.Team == 0).Select(x => new { uid = x.Uid, ten = x.Name, ha = x.Kills, chet = x.Deaths, phu = x.Assists, tru = x.Towers, linh = x.Minions }).ToArray(),
                    match.Players.Values.Where(x => x.Team == 1).Select(x => new { uid = x.Uid, ten = x.Name, ha = x.Kills, chet = x.Deaths, phu = x.Assists, tru = x.Towers, linh = x.Minions }).ToArray()
                }
            };
        }

        private static object BuildPlayerStatus(CharModel ch)
        {
            bool inQueue;
            int qCount;
            lock (_queueLock)
            {
                inQueue = _queue.Any(x => x.uid == ch.Uid);
                qCount = _queue.Count;
            }
            var m = FindMatchFor(ch);
            return new
            {
                mo = true,
                trangThai = m != null && !m.Finished ? "dang_dau" : (inQueue ? "cho" : "mo"),
                daGhiDanh = inQueue || (m != null && !m.Finished),
                soCho = qCount,
                soTran = _matchesByZone.Values.Count(x => !x.Finished),
                diem = GetTamLoPoints(ch),
                doi = m != null && m.Players.TryGetValue(ch.Uid, out var ps) ? ps.Team : -1
            };
        }

        private static TamLoMatch FindMatchFor(CharModel ch)
        {
            if (_playerMatchZone.TryGetValue(ch.Uid, out var z) && _matchesByZone.TryGetValue(z, out var m)) return m;
            if (_spectatorZone.TryGetValue(ch.Uid, out var sz) && _matchesByZone.TryGetValue(sz, out var sm)) return sm;
            return null;
        }

        private static int FindTeamByUid(TamLoMatch match, string uid)
        {
            if (string.IsNullOrEmpty(uid)) return 0;
            return match.Players.TryGetValue(uid, out var ps) ? ps.Team : 0;
        }

        private static void BroadcastBanner(TamLoMatch match, string text) =>
            BroadcastToMatch(match, new Message("tamlo", new { act = "banner", text }));

        private static void BroadcastToMatch(TamLoMatch match, Message msg)
        {
            foreach (var uid in match.Players.Keys)
                ClientManager.Gi().GetCharacter(uid)?.CharacterHandler.SendMessage(msg);
            foreach (var uid in match.Spectators.Keys)
                ClientManager.Gi().GetCharacter(uid)?.CharacterHandler.SendMessage(msg);
        }

        private static MonsterMap MakeTamLoUnit(string id, string type, double x, double y, int hp, int team, string role, int lane)
        {
            Cache.Gi().Enemies.TryGetValue(type, out var tpl);
            return new MonsterMap
            {
                Id = id,
                Type = type,
                Template = tpl,
                HomeX = x,
                HomeY = y,
                X = x,
                Y = y,
                TargetX = x,
                TargetY = y,
                Hp = hp,
                HpMax = hp,
                Dir = team == 0 ? 1 : -1,
                State = "idle",
                TamLoTeam = team,
                TamLoRole = role,
                TamLoLane = lane
            };
        }

        private static void AddUnit(Zone zone, MonsterMap m)
        {
            lock (zone.Monsters)
            {
                zone.Monsters.RemoveAll(x => x.Id == m.Id);
                zone.Monsters.Add(m);
            }
        }

        private static (double x, double y) SamplePath((double x, double y)[] pts, double frac)
        {
            double total = 0;
            var segs = new double[pts.Length - 1];
            for (int i = 0; i < segs.Length; i++)
            {
                segs[i] = Hypot(pts[i + 1].x - pts[i].x, pts[i + 1].y - pts[i].y);
                total += segs[i];
            }
            double target = Math.Clamp(frac, 0, 1) * total;
            for (int i = 0; i < segs.Length; i++)
            {
                if (target <= segs[i] || i == segs.Length - 1)
                {
                    double t = segs[i] > 0 ? Math.Clamp(target / segs[i], 0, 1) : 0;
                    return (pts[i].x + (pts[i + 1].x - pts[i].x) * t, pts[i].y + (pts[i + 1].y - pts[i].y) * t);
                }
                target -= segs[i];
            }
            return pts[0];
        }

        private static double Hypot(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);

        private static int GetTamLoPoints(CharModel ch)
        {
            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                return Math.Max(0, flags.Value<int?>("tam_lo_diem") ?? 0);
            }
        }

        private static void SetTamLoPoints(CharModel ch, int val)
        {
            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                flags["tam_lo_diem"] = Math.Max(0, val);
            }
        }

        private static void AddBagItem(CharModel ch, string itemId, int qty, bool bound)
        {
            lock (ch.InventoryLock)
            {
                string key = ItemHandler.NormalizeItemId(itemId);
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                bag[key] = ItemHandler.GetBagCount(bag, key) + qty;
                if (bound)
                {
                    var bnd = ItemHandler.EnsureObj(ch.SaveData, "bound");
                    bnd[key] = ItemHandler.GetBoundCount(bnd, key) + qty;
                }
            }
        }
    }
}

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
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Vạn Hoang Chiến Trường — Battle Royale sinh tồn trên map `chien_truong` (128x128) & phòng chờ `chien_truong_cho`.
    /// Bám sát protocol `chientruong.*`:
    /// - 3 mạng (`MANG = 3`), 6 giai đoạn bo thu hẹp (`BO_GD`, tâm 2048,2048, bán kính 1920 -> 0)
    /// - Rương bảo vật (`r`), bụi cỏ ẩn thân (`b`), Huyết Lan (`lan`), 5 loại Buff (`cong`, `giap`, `hoi`, `toc`, `mau`)
    /// - Lệnh: chientruong.xem, ghiDanh, huy, vao, roi, mo, bxh
    /// </summary>
    public static class ChienTruongHandler
    {
        private const string MAP_FIGHT = "chien_truong";
        private const string MAP_LOBBY = "chien_truong_cho";
        private const double CENTER = 2048.0;
        private const double R_MAX = 1920.0;
        private const int MAX_LIVES = 3;

        private sealed record StormStage(int WaitSec, int ShrinkSec, double EndRadius, double DpsPct);
        private static readonly StormStage[] BO_GD =
        {
            new(45, 35, 1450, 0.025),
            new(35, 35, 1050, 0.04),
            new(30, 30, 700,  0.06),
            new(25, 25, 380,  0.085),
            new(20, 20, 140,  0.11),
            new(15, 20, 0,    0.15),
        };

        private static readonly string[] BUFF_TYPES = { "cong", "giap", "hoi", "toc", "mau" };
        private static readonly string[] CHEST_REWARDS =
        {
            "phu_thanh_tam", "phu_kim_giap", "phu_toc_hanh", "pha_canh_dan",
            "yeu_dan_cap_1", "manh_yeu_dan_cap_3", "linh_dan_trung"
        };

        private sealed class CtChest
        {
            public string Id;
            public string Kind; // "r" (rương) | "lan" (Huyết Lan)
            public int X;
            public int Y;
            public int Tier; // 1..3
            public bool Opened;
        }

        private sealed class CtBush
        {
            public int X;
            public int Y;
            public int R;
        }

        private sealed class CtPlayer
        {
            public string Uid;
            public string Name;
            public int Lives = MAX_LIVES;
            public int Kills { get; set; }
            public int ChestsOpened;
            public bool Eliminated;
            public int Rank;
            public string ActiveBuff;
            public long BuffUntilMs;
            public (double x, double y, string mapId) ReturnPos;
        }

        private sealed class CtMatch
        {
            public string Id;
            public int ZoneId = 1;
            public bool Active;
            public bool Finished;
            public long StartedAtMs;
            public int StageIdx;
            public long StageStartedAtMs;
            public double CurrentRadius = R_MAX;
            public double TargetX = CENTER;
            public double TargetY = CENTER;
            public long NextNhipAtMs;
            public long NextStormDmgAtMs;
            public readonly ConcurrentDictionary<string, CtPlayer> Players = new();
            public readonly ConcurrentDictionary<string, CtChest> Chests = new();
            public readonly List<CtBush> Bushes = new();
        }

        private static readonly object _lock = new();
        private static CtMatch _match = new CtMatch { Id = "ct_idle", Active = false };
        private static readonly ConcurrentDictionary<string, int> _bxh = new(); // uid -> score

        public static bool IsChienTruongMap(string mapId) =>
            string.Equals(mapId, MAP_FIGHT, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, MAP_LOBBY, StringComparison.OrdinalIgnoreCase);

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == null || !cmd.StartsWith("chientruong.", StringComparison.Ordinal)) return false;
            string act = cmd.Substring(12);
            long now = ServerUtils.CurrentTimeMillis();

            switch (act)
            {
                case "xem":
                    var st = BuildStatus(ch, now);
                    ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "st", st }));
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["st"] = st }));
                    return true;

                case "ghiDanh":
                case "vao":
                    HandleEnter(ch, rid, now);
                    return true;

                case "huy":
                case "roi":
                    HandleLeave(ch, rid, now);
                    return true;

                case "mo":
                    HandleOpenChest(ch, args, rid, now);
                    return true;

                case "bxh":
                    var top = _bxh.OrderByDescending(kv => kv.Value).Take(20).Select((kv, idx) =>
                    {
                        var online = ClientManager.Gi().GetCharacter(kv.Key);
                        return new { hang = idx + 1, uid = kv.Key, ten = online?.Name ?? kv.Key, diem = kv.Value };
                    }).ToArray();
                    ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "bxh", bxh = top }));
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["bxh"] = top }));
                    return true;

                default:
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "lenh_khong_hop_le"));
                    return true;
            }
        }

        public static void AdminStartNow(CharModel ch)
        {
            long now = ServerUtils.CurrentTimeMillis();
            EnsureActiveMatch(now, forceReset: true);
            HandleEnter(ch, 0, now);
            ch.CharacterHandler.SendMessage(Service.Chat(ch.Uid, "Hệ Thống", "[Admin] Đã khai mở Vạn Hoang Chiến Trường!"));
        }

        private static void EnsureActiveMatch(long now, bool forceReset = false)
        {
            lock (_lock)
            {
                if (!forceReset && _match.Active && !_match.Finished) return;
                var m = new CtMatch
                {
                    Id = "ct_" + (now % 1000000),
                    ZoneId = 1,
                    Active = true,
                    Finished = false,
                    StartedAtMs = now,
                    StageIdx = 0,
                    StageStartedAtMs = now,
                    CurrentRadius = R_MAX,
                    TargetX = CENTER + ServerUtils.RandomNumber(-320, 321),
                    TargetY = CENTER + ServerUtils.RandomNumber(-320, 321),
                    NextNhipAtMs = now + 1000,
                    NextStormDmgAtMs = now + 1000
                };

                // Sinh 28 bụi cỏ ẩn thân + 36 rương bảo vật + 6 Huyết Lan quanh đảo
                for (int i = 0; i < 28; i++)
                {
                    double ang = ServerUtils.RandomNumber(0, 360) * Math.PI / 180.0;
                    double rad = ServerUtils.RandomNumber(220, 1650);
                    m.Bushes.Add(new CtBush
                    {
                        X = (int)(CENTER + Math.Cos(ang) * rad),
                        Y = (int)(CENTER + Math.Sin(ang) * rad),
                        R = 76
                    });
                }
                for (int i = 0; i < 36; i++)
                {
                    double ang = ServerUtils.RandomNumber(0, 360) * Math.PI / 180.0;
                    double rad = ServerUtils.RandomNumber(180, 1720);
                    string id = $"r_{i + 1}";
                    m.Chests[id] = new CtChest
                    {
                        Id = id,
                        Kind = "r",
                        X = (int)(CENTER + Math.Cos(ang) * rad),
                        Y = (int)(CENTER + Math.Sin(ang) * rad),
                        Tier = i < 6 ? 3 : (i < 18 ? 2 : 1)
                    };
                }
                for (int i = 0; i < 6; i++)
                {
                    double ang = i * (Math.PI / 3.0) + 0.4;
                    double rad = ServerUtils.RandomNumber(300, 950);
                    string id = $"lan_{i + 1}";
                    m.Chests[id] = new CtChest
                    {
                        Id = id,
                        Kind = "lan",
                        X = (int)(CENTER + Math.Cos(ang) * rad),
                        Y = (int)(CENTER + Math.Sin(ang) * rad),
                        Tier = 3
                    };
                }
                _match = m;
            }
        }

        private static void HandleEnter(CharModel ch, int rid, long now)
        {
            EnsureActiveMatch(now);
            var m = _match;
            var ret = IsChienTruongMap(ch.MapId) ? (640.0, 520.0, "tan_vien") : (ch.X, ch.Y, ch.MapId);
            var p = m.Players.GetOrAdd(ch.Uid, _ => new CtPlayer
            {
                Uid = ch.Uid,
                Name = ch.Name,
                Lives = MAX_LIVES,
                ReturnPos = ret
            });

            // Thả người chơi xuống tọa độ ngẫu nhiên bên trong vòng bo hiện tại
            double ang = ServerUtils.RandomNumber(0, 360) * Math.PI / 180.0;
            double rad = ServerUtils.RandomNumber(160, Math.Max(200, (int)(m.CurrentRadius * 0.72)));
            int sx = (int)Math.Clamp(m.TargetX + Math.Cos(ang) * rad, 160, 3920);
            int sy = (int)Math.Clamp(m.TargetY + Math.Sin(ang) * rad, 160, 3920);

            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Downed = false;
            MapManager.Gi().JoinMap(ch, MAP_FIGHT, m.ZoneId, sx, sy, 0);

            ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "tha", x = sx, y = sy, mang = p.Lives }));
            SendVatPayload(ch, m);
            SendBoPayload(ch, m, now);
            if (rid > 0)
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã giáng lâm Vạn Hoang Chiến Trường! Hãy nhặt rương, né bo và sinh tồn!"));
        }

        private static void HandleLeave(CharModel ch, int rid, long now)
        {
            var m = _match;
            string backMap = "tan_vien";
            int bx = 640, by = 520;
            if (m.Players.TryRemove(ch.Uid, out var p) && !IsChienTruongMap(p.ReturnPos.mapId))
            {
                backMap = p.ReturnPos.mapId;
                bx = (int)p.ReturnPos.x;
                by = (int)p.ReturnPos.y;
            }
            MapManager.Gi().JoinMap(ch, backMap, 1, bx, by, 0);
            ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "st", st = BuildStatus(ch, now) }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã rời Vạn Hoang Chiến Trường."));
        }

        private static void HandleOpenChest(CharModel ch, JObject args, int rid, long now)
        {
            var m = _match;
            if (!m.Active || !string.Equals(ch.MapId, MAP_FIGHT, StringComparison.OrdinalIgnoreCase))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "khong_trong"));
                return;
            }
            string id = args?.Value<string>("id") ?? "";
            CtChest chest = null;
            if (!string.IsNullOrEmpty(id)) m.Chests.TryGetValue(id, out chest);
            if (chest == null)
            {
                chest = m.Chests.Values
                    .Where(c => !c.Opened && Hypot(c.X - ch.X, c.Y - ch.Y) <= 130)
                    .OrderBy(c => Hypot(c.X - ch.X, c.Y - ch.Y))
                    .FirstOrDefault();
            }
            if (chest == null || chest.Opened)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "da_mo", toast: "Rương đã bị mở hoặc ở quá xa."));
                return;
            }

            chest.Opened = true;
            if (m.Players.TryGetValue(ch.Uid, out var cp))
            {
                cp.ChestsOpened++;
                string buff = BUFF_TYPES[ServerUtils.RandomNumber(0, BUFF_TYPES.Length)];
                cp.ActiveBuff = buff;
                cp.BuffUntilMs = now + 45_000;
                if (buff == "mau" || buff == "hoi")
                {
                    ch.Hp = Math.Min(ch.HpMax, ch.Hp + ch.HpMax / 2);
                    ch.Mp = Math.Min(ch.MpMax, ch.Mp + ch.MpMax / 2);
                }
                ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "buff", loai = buff, den = cp.BuffUntilMs }));
            }

            string rewardItem = chest.Kind == "lan"
                ? "van_hoang_huyet_lan"
                : CHEST_REWARDS[ServerUtils.RandomNumber(0, CHEST_REWARDS.Length)];
            int lt = chest.Kind == "lan" ? 800 : chest.Tier * 200;
            ch.Stones += lt;
            AddBagItem(ch, rewardItem, 1);
            QuestHandler.TryAutoAdvance(ch);
            ch.Dirty = true;
            ch.CharacterHandler.PushState("ct_mo");

            _bxh.AddOrUpdate(ch.Uid, chest.Kind == "lan" ? 15 : 5, (_, old) => old + (chest.Kind == "lan" ? 15 : 5));

            var zone = MapManager.Gi().GetZone(MAP_FIGHT, m.ZoneId);
            zone?.ZoneHandler.Broadcast(new Message("chientruong", new { act = "moXong", id = chest.Id, uid = ch.Uid, qua = rewardItem, lt }));
            string itemDisplay = Cache.Gi().Items.TryGetValue(rewardItem, out var rTpl) ? rTpl.Name : rewardItem;
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Mở {(chest.Kind == "lan" ? "Huyết Lan" : "Bảo Rương")} nhận {itemDisplay} & +{lt} Linh Thạch!"));
        }

        public static void TickZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || !string.Equals(zone.Map.Id, MAP_FIGHT, StringComparison.OrdinalIgnoreCase)) return;
            var m = _match;
            if (!m.Active || m.Finished) return;
            if (zone.Characters.IsEmpty) return;

            // 1. Cập nhật vòng bo thu hẹp theo 6 giai đoạn BO_GD
            var stage = BO_GD[Math.Clamp(m.StageIdx, 0, BO_GD.Length - 1)];
            double stageElapsed = (nowMs - m.StageStartedAtMs) / 1000.0;
            double startR = m.StageIdx == 0 ? R_MAX : BO_GD[m.StageIdx - 1].EndRadius;

            if (stageElapsed > stage.WaitSec)
            {
                double shrinkElapsed = stageElapsed - stage.WaitSec;
                double frac = stage.ShrinkSec > 0 ? Math.Clamp(shrinkElapsed / stage.ShrinkSec, 0, 1) : 1;
                m.CurrentRadius = startR + (stage.EndRadius - startR) * frac;
                if (frac >= 1.0 && m.StageIdx < BO_GD.Length - 1)
                {
                    m.StageIdx++;
                    m.StageStartedAtMs = nowMs;
                    zone.ZoneHandler.Broadcast(new Message("chientruong", new
                    {
                        act = "banner",
                        text = $"Vòng độc Vạn Hoang thu hẹp đợt {m.StageIdx + 1}! Mau tiến về trung tâm!"
                    }));
                }
            }

            // 2. Sát thương ngoài vòng bo mỗi 1 giây
            if (nowMs >= m.NextStormDmgAtMs)
            {
                m.NextStormDmgAtMs = nowMs + 1000;
                foreach (var ch in zone.Characters.Values)
                {
                    if (ch.Hp <= 0) continue;
                    double dist = Hypot(ch.X - m.TargetX, ch.Y - m.TargetY);
                    if (dist > m.CurrentRadius)
                    {
                        int dmg = Math.Max(18, (int)(ch.HpMax * stage.DpsPct));
                        ch.Hp = Math.Max(0, ch.Hp - dmg);
                        if (ch.Hp <= 0) HandlePlayerDeath(ch, m, zone, nowMs);
                    }
                }
            }

            // 3. Nhịp đồng bộ vòng bo + số người sống mỗi 1 giây
            if (nowMs >= m.NextNhipAtMs)
            {
                m.NextNhipAtMs = nowMs + 1000;
                int alive = m.Players.Values.Count(p => !p.Eliminated);
                zone.ZoneHandler.Broadcast(new Message("chientruong", new
                {
                    act = "nhip",
                    serverNow = nowMs,
                    gd = m.StageIdx + 1,
                    cx = (int)m.TargetX,
                    cy = (int)m.TargetY,
                    r = (int)m.CurrentRadius,
                    con = alive,
                    tong = m.Players.Count
                }));
            }
        }

        private static void HandlePlayerDeath(CharModel ch, CtMatch m, Zone zone, long nowMs)
        {
            if (!m.Players.TryGetValue(ch.Uid, out var p)) return;
            p.Lives--;
            if (p.Lives > 0)
            {
                double ang = ServerUtils.RandomNumber(0, 360) * Math.PI / 180.0;
                double rad = ServerUtils.RandomNumber(80, Math.Max(120, (int)(m.CurrentRadius * 0.6)));
                ch.X = (int)Math.Clamp(m.TargetX + Math.Cos(ang) * rad, 160, 3920);
                ch.Y = (int)Math.Clamp(m.TargetY + Math.Sin(ang) * rad, 160, 3920);
                ch.Hp = ch.HpMax;
                ch.Mp = ch.MpMax;
                ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "hoiSinh", x = (int)ch.X, y = (int)ch.Y, mang = p.Lives }));
                return;
            }

            p.Eliminated = true;
            int aliveCount = m.Players.Values.Count(x => !x.Eliminated);
            p.Rank = aliveCount + 1;
            int lt = p.Rank == 1 ? 5000 : p.Rank <= 3 ? 2500 : 800;
            ch.Stones += lt;
            if (p.Rank == 1) AddBagItem(ch, "ruong_phi_hanh", 1);
            if (p.Rank <= 3) AddBagItem(ch, "van_hoang_huyet_lan", 1);
            QuestHandler.TryAutoAdvance(ch);
            ch.Dirty = true;
            ch.CharacterHandler.PushState("ct_ket");
            _bxh.AddOrUpdate(ch.Uid, Math.Max(10, 60 - p.Rank * 5), (_, old) => old + Math.Max(10, 60 - p.Rank * 5));

            ch.CharacterHandler.SendMessage(new Message("chientruong", new
            {
                act = "ketqua",
                hang = p.Rank,
                ha = p.Kills,
                ruong = p.ChestsOpened,
                lt
            }));
            ch.Hp = ch.HpMax;
            MapManager.Gi().JoinMap(ch, "tan_vien", 1, 640, 520, 0);
        }

        private static void SendVatPayload(CharModel ch, CtMatch m)
        {
            var r = m.Chests.Values.Where(c => !c.Opened && c.Kind == "r").Select(c => new { id = c.Id, x = c.X, y = c.Y, c = c.Tier }).ToArray();
            var lan = m.Chests.Values.Where(c => !c.Opened && c.Kind == "lan").Select(c => new { id = c.Id, x = c.X, y = c.Y }).ToArray();
            var b = m.Bushes.Select(x => new { x = x.X, y = x.Y, r = x.R }).ToArray();
            ch.CharacterHandler.SendMessage(new Message("chientruong", new { act = "vat", r, b, lan }));
        }

        private static void SendBoPayload(CharModel ch, CtMatch m, long now)
        {
            ch.CharacterHandler.SendMessage(new Message("chientruong", new
            {
                act = "bo",
                gd = m.StageIdx + 1,
                cx = (int)m.TargetX,
                cy = (int)m.TargetY,
                r = (int)m.CurrentRadius,
                serverNow = now
            }));
        }

        private static object BuildStatus(CharModel ch, long now)
        {
            var m = _match;
            return new
            {
                mo = true,
                gd = m.Active && !m.Finished ? "DANG_DAU" : "MO",
                dangTrong = IsChienTruongMap(ch.MapId),
                con = m.Players.Values.Count(x => !x.Eliminated),
                tong = m.Players.Count,
                serverNow = now
            };
        }

        private static double Hypot(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);

        private static void AddBagItem(CharModel ch, string itemId, int qty)
        {
            lock (ch.InventoryLock)
            {
                string key = ItemHandler.NormalizeItemId(itemId);
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                bag[key] = ItemHandler.GetBagCount(bag, key) + qty;
            }
        }
    }
}

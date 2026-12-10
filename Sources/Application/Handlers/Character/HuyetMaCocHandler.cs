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
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Data;
using TuTien2D_Server.Model.Map;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Phó bản bí cảnh HUYẾT MA CỐC — CHIA THÀNH 4 MÀN (4 BẢN ĐỒ ĐỘC LẬP), MỞ TẠI NỮ TU TRÔNG MIẾU (MIẾU HOANG):
    /// - Màn 1 (`huyet_ma_coc_1` · Huyết Vụ Lâm): 6 quái nhỏ + 2 Ấn Trụ giữ cửa (2 giây/người, tính tiến độ riêng từng người,
    ///   không yêu cầu giữ cùng lúc; rời vị trí trước 2 giây bị hủy tiến độ) -> Mở Cửa qua Màn 2.
    /// - Màn 2 (`huyet_ma_coc_2` · Huyết Trì): 2 Huyết Thú -> Rương Huyết Trì CHỈ xuất hiện sau khi CẢ HAI Huyết Thú bị tiêu diệt,
    ///   đồng thời mở Cửa qua Màn 3.
    /// - Màn 3 (`huyet_ma_coc_3` · Phong Ma Điện): Cấm chế + 2 Hộ Pháp -> Trận pháp truyền tống CHỈ kích hoạt sau khi CẢ HAI Hộ Pháp đã chết
    ///   -> Truyền tống sang Màn 4.
    /// - Màn 4 (`huyet_ma_coc_4` · Huyết Ma Địa Uyên): Boss cuối HUYẾT CỔ MA CHỈ xuất hiện và có thể bị tấn công SAU KHI
    ///   người chơi truyền tống thành công sang Màn 4; hạ Boss rơi ngẫu nhiên 1 trong 5 viên Huyết Ngưng Ngũ Hành.
    /// </summary>
    public static class HuyetMaCocHandler
    {
        public const string MapStage1 = "huyet_ma_coc_1";
        public const string MapStage2 = "huyet_ma_coc_2";
        public const string MapStage3 = "huyet_ma_coc_3";
        public const string MapStage4 = "huyet_ma_coc_4";
        public static readonly string[] AllStageMaps = { MapStage1, MapStage2, MapStage3, MapStage4 };

        public const int MapCols = 36;
        public const int MapRows = 26;
        private const int Tile = 32;

        private const long TotalDurationMs = 15 * 60_000L; // 15 phút
        private const long VictoryExitMs = 60_000L;        // 60 giây nhặt thưởng rồi đưa về Miếu Hoang
        private const long DoorHoldReqMs = 2_000L;         // Giữ 2 giây / người

        private const double PillarRadiusPx = 62.0;
        private const double GateTriggerRadiusPx = 56.0;
        private const double ChestRadiusPx = 92.0;
        private const double TeleportRadiusPx = 92.0;

        // Tọa độ chuẩn trên mỗi màn 36x26
        public const int EntryTx = 18, EntryTy = 21;
        public const int ExitGateTx = 18, ExitGateTy = 4;

        // Màn 1: 2 Ấn Trụ Giữ Cửa
        public const int Pillar1Tx = 11, Pillar1Ty = 11;
        public const int Pillar2Tx = 25, Pillar2Ty = 11;

        // Màn 2: Rương Huyết Trì giữa đảo máu
        public const int BloodChestTx = 18, BloodChestTy = 12;

        // Màn 3: Trận Pháp Truyền Tống Phong Ma Điện
        public const int TeleportTx = 18, TeleportTy = 9;

        // Màn 4: Huyết Ma Địa Uyên (Điểm đáp + Boss cuối)
        public const int AbyssLandTx = 18, AbyssLandTy = 20;
        public const int BossTx = 18, BossTy = 9;

        private static readonly string[] FiveElementOrbs =
        {
            "huyet_ngung_kim",
            "huyet_ngung_moc",
            "huyet_ngung_thuy",
            "huyet_ngung_hoa",
            "huyet_ngung_tho"
        };

        private static readonly (string Id, string Type, int Tx, int Ty)[] Stage1Spawns =
        {
            ("hmc1_m1", "hmc_huyet_binh", 11, 17),
            ("hmc1_m2", "hmc_huyet_binh", 25, 17),
            ("hmc1_m3", "hmc_huyet_cot",  14, 14),
            ("hmc1_m4", "hmc_huyet_cot",  22, 14),
            ("hmc1_m5", "hmc_huyet_binh", 9,  12),
            ("hmc1_m6", "hmc_huyet_binh", 27, 12)
        };

        private static readonly (string Id, string Type, int Tx, int Ty)[] Stage2Spawns =
        {
            ("hmc2_ht1", "hmc_huyet_thu_1", 11, 13),
            ("hmc2_ht2", "hmc_huyet_thu_2", 25, 13)
        };

        private static readonly (string Id, string Type, int Tx, int Ty)[] Stage3Spawns =
        {
            ("hmc3_hp1", "hmc_ho_phap_1", 11, 12),
            ("hmc3_hp2", "hmc_ho_phap_2", 25, 12)
        };

        private sealed class PlayerHoldProgress
        {
            public string Uid;
            public string Name;
            public int PillarIndex; // 1 hoặc 2
            public long StartedAtMs;
            public int ElapsedMs;
        }

        private sealed class PendingBossSkill
        {
            public string Key;
            public string Name;
            public long HitAtMs;
            public int Radius;
            public int Damage;
            public List<(int X, int Y)> Points = new();
        }

        private sealed class HuyetMaRun
        {
            public string RunId;
            public int ZoneId; // Dùng chung 1 ZoneId trên cả 4 map huyet_ma_coc_1..4!
            public string PartyId;
            public long CreatedAtMs;
            public long ExpiresAtMs;
            public long VictoryExitAtMs;
            public bool Finished;
            public bool Victory;
            public long LastPushMs;
            public long NextBossSkillMs;

            // Màn 1 — Huyết Vụ Lâm
            public bool DoorUnlocked;
            public int DoorRequiredCount = 2;
            public readonly HashSet<string> DoorCompletedKeys = new(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, PlayerHoldProgress> ActiveHolds = new(StringComparer.OrdinalIgnoreCase);

            // Màn 2 — Huyết Trì
            public int HuyetThuDeadCount;
            public bool BloodChestSpawned;
            public readonly HashSet<string> ChestClaimedUids = new(StringComparer.OrdinalIgnoreCase);

            // Màn 3 — Phong Ma Điện
            public int HoPhapDeadCount;
            public bool TeleportActivated;

            // Màn 4 — Huyết Ma Địa Uyên
            public bool BossAwakened;
            public bool BossDefeated;
            public readonly HashSet<string> TeleportedUids = new(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> MemberUids = new(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, long> LastPortalAtMs = new(StringComparer.OrdinalIgnoreCase);
            public readonly List<PendingBossSkill> PendingSkills = new();
            public readonly object Sync = new();
        }

        private static readonly ConcurrentDictionary<int, HuyetMaRun> _runsByZone = new();
        private static readonly ConcurrentDictionary<string, HuyetMaRun> _runsByUid = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, HuyetMaRun> _runsByParty = new(StringComparer.OrdinalIgnoreCase);

        public static bool IsHuyetMaCocMap(string mapId) =>
            string.Equals(mapId, MapStage1, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, MapStage2, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, MapStage3, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, MapStage4, StringComparison.OrdinalIgnoreCase);

        public static int StageNumberOf(string mapId)
        {
            if (string.Equals(mapId, MapStage1, StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(mapId, MapStage2, StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(mapId, MapStage3, StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(mapId, MapStage4, StringComparison.OrdinalIgnoreCase)) return 4;
            return 0;
        }

        private static double Dist(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);

        /// <summary>
        /// Đăng ký 4 bản đồ độc lập (huyet_ma_coc_1..4) & 7 loại quái/boss vào Cache ngay lúc khởi động server.
        /// </summary>
        public static void RegisterTemplates()
        {
            var cache = Cache.Gi();
            var stageDefs = new (string Id, string Name, int SpawnTx, int SpawnTy)[]
            {
                (MapStage1, "Huyết Ma Cốc · Màn 1: Huyết Vụ Lâm",   EntryTx, EntryTy),
                (MapStage2, "Huyết Ma Cốc · Màn 2: Huyết Trì",       EntryTx, EntryTy),
                (MapStage3, "Huyết Ma Cốc · Màn 3: Phong Ma Điện",   EntryTx, EntryTy),
                (MapStage4, "Huyết Ma Cốc · Màn 4: Huyết Ma Địa Uyên", AbyssLandTx, AbyssLandTy)
            };

            foreach (var sd in stageDefs)
            {
                cache.Maps[sd.Id] = new MapTemplate
                {
                    Id = sd.Id,
                    Name = sd.Name,
                    Cols = MapCols,
                    Rows = MapRows,
                    TileSize = Tile,
                    Zones = 6,
                    Spawn = new SpawnPoint { Tx = sd.SpawnTx, Ty = sd.SpawnTy },
                    Safe = false,
                    Portals = new List<PortalTemplate>(),
                    Enemies = new List<MapEnemySpawn>()
                };
            }

            cache.Enemies["hmc_huyet_binh"] = new EnemyTemplate
            {
                Id = "hmc_huyet_binh", Name = "Huyết Ma Binh", Level = 14,
                Hp = 950, Exp = 65, Speed = 58, Aggro = 180, WanderRadius = 40,
                ContactDmg = 28, RespawnSec = 0, IsBoss = false
            };
            cache.Enemies["hmc_huyet_cot"] = new EnemyTemplate
            {
                Id = "hmc_huyet_cot", Name = "Huyết Vụ Độc Cốt", Level = 15,
                Hp = 1150, Exp = 80, Speed = 64, Aggro = 190, WanderRadius = 42,
                ContactDmg = 34, RespawnSec = 0, IsBoss = false
            };
            cache.Enemies["hmc_huyet_thu_1"] = new EnemyTemplate
            {
                Id = "hmc_huyet_thu_1", Name = "Huyết Sát Cuồng Thú", Level = 17,
                Hp = 3200, Exp = 220, Speed = 68, Aggro = 220, WanderRadius = 52,
                ContactDmg = 52, RespawnSec = 0, IsBoss = true
            };
            cache.Enemies["hmc_huyet_thu_2"] = new EnemyTemplate
            {
                Id = "hmc_huyet_thu_2", Name = "Xích Huyết Yêu Giao", Level = 17,
                Hp = 3200, Exp = 220, Speed = 72, Aggro = 220, WanderRadius = 52,
                ContactDmg = 54, RespawnSec = 0, IsBoss = true
            };
            cache.Enemies["hmc_ho_phap_1"] = new EnemyTemplate
            {
                Id = "hmc_ho_phap_1", Name = "Tả Huyết Hộ Pháp", Level = 18,
                Hp = 4200, Exp = 280, Speed = 66, Aggro = 230, WanderRadius = 48,
                ContactDmg = 60, RespawnSec = 0, IsBoss = true
            };
            cache.Enemies["hmc_ho_phap_2"] = new EnemyTemplate
            {
                Id = "hmc_ho_phap_2", Name = "Hữu Ma Hộ Pháp", Level = 18,
                Hp = 4200, Exp = 280, Speed = 66, Aggro = 230, WanderRadius = 48,
                ContactDmg = 60, RespawnSec = 0, IsBoss = true
            };
            cache.Enemies["hmc_huyet_co_ma"] = new EnemyTemplate
            {
                Id = "hmc_huyet_co_ma", Name = "Huyết Cổ Ma", Level = 20,
                Hp = 12000, Exp = 900, Speed = 74, Aggro = 280, WanderRadius = 64,
                ContactDmg = 78, RespawnSec = 0, IsBoss = true
            };
        }

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            if (ch == null) return false;
            var h = ch.CharacterHandler;
            switch (cmd.ToLowerInvariant())
            {
                case "hmc.vao":
                case "hmc.enter":
                    HandleEnter(ch, rid);
                    return true;

                case "hmc.roi":
                case "hmc.leave":
                    HandleLeave(ch, rid);
                    return true;

                case "hmc.qua_man_2":
                    HandleEnterStage2(ch, rid);
                    return true;

                case "hmc.qua_man_3":
                    HandleEnterStage3(ch, rid);
                    return true;

                case "hmc.mo_ruong":
                case "hmc.moruong":
                    HandleOpenBloodChest(ch, rid);
                    return true;

                case "hmc.truyen_tong":
                case "hmc.truyentong":
                    HandleTeleportToStage4(ch, rid);
                    return true;

                case "hmc.xem":
                case "hmc.status":
                    if (ch.Zone != null && IsHuyetMaCocMap(ch.MapId) && _runsByZone.TryGetValue(ch.Zone.Id, out var run))
                        PushRunState(run, ServerUtils.CurrentTimeMillis(), ch);
                    h.SendMessage(Service.Ack(rid, true));
                    return true;

                default:
                    return false;
            }
        }

        private static IEnumerable<Zone> GetRunZones(HuyetMaRun run)
        {
            foreach (var mid in AllStageMaps)
            {
                var z = MapManager.Gi().GetZone(mid, run.ZoneId);
                if (z != null) yield return z;
            }
        }

        private static List<CharModel> GetAllPlayersInRun(HuyetMaRun run)
        {
            var list = new List<CharModel>();
            foreach (var z in GetRunZones(run))
            {
                foreach (var c in z.Characters.Values)
                {
                    if (c != null) list.Add(c);
                }
            }
            return list;
        }

        private static void BroadcastRun(HuyetMaRun run, Message msg)
        {
            foreach (var z in GetRunZones(run))
            {
                z.ZoneHandler.Broadcast(msg);
            }
        }

        private static void HandleEnter(CharModel ch, int rid)
        {
            var h = ch.CharacterHandler;
            if (ch.Downed)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Đang trọng thương, chưa thể tiến vào Huyết Ma Cốc."));
                return;
            }

            var map1 = MapManager.Gi().GetMap(MapStage1);
            if (map1 == null)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Bản đồ Huyết Ma Cốc chưa sẵn sàng."));
                return;
            }

            long nowMs = ServerUtils.CurrentTimeMillis();
            var party = PartyManager.Gi().GetPartyOf(ch.Uid);
            string partyKey = party != null ? party.Id : null;

            HuyetMaRun existing = null;
            if (!string.IsNullOrEmpty(partyKey) && _runsByParty.TryGetValue(partyKey, out var pr) && !pr.Finished && nowMs < pr.ExpiresAtMs)
                existing = pr;
            else if (_runsByUid.TryGetValue(ch.Uid, out var ur) && !ur.Finished && nowMs < ur.ExpiresAtMs)
                existing = ur;

            if (existing != null)
            {
                lock (existing.Sync) existing.MemberUids.Add(ch.Uid);
                _runsByUid[ch.Uid] = existing;
                WarpPlayerToStage(ch, existing, 1, nowMs);
                h.SendMessage(Service.Ack(rid, true, toast: "Đã quay lại Màn 1 · Huyết Vụ Lâm!"));
                return;
            }

            int pickedZoneId = PickFreeZoneId(map1);
            var run = new HuyetMaRun
            {
                RunId = "hmc_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                ZoneId = pickedZoneId,
                PartyId = partyKey,
                CreatedAtMs = nowMs,
                ExpiresAtMs = nowMs + TotalDurationMs,
                LastPushMs = 0
            };

            var membersToBring = new List<CharModel> { ch };
            if (party != null)
            {
                string[] mems;
                lock (party.MemberUids) mems = party.MemberUids.ToArray();
                foreach (var mUid in mems)
                {
                    if (string.Equals(mUid, ch.Uid, StringComparison.OrdinalIgnoreCase)) continue;
                    var member = ClientManager.Gi().GetCharacter(mUid);
                    if (member != null && !member.Downed && string.Equals(member.MapId, "mieu_hoang", StringComparison.OrdinalIgnoreCase))
                        membersToBring.Add(member);
                }
            }

            foreach (var m in membersToBring)
            {
                run.MemberUids.Add(m.Uid);
                _runsByUid[m.Uid] = run;
            }
            if (!string.IsNullOrEmpty(partyKey)) _runsByParty[partyKey] = run;
            _runsByZone[pickedZoneId] = run;

            // Khởi tạo quái cho Màn 1, Màn 2, Màn 3 — Màn 4 ĐỂ TRỐNG (chỉ gọi Boss khi truyền tống thành công!)
            InitStageMonsters(run);

            foreach (var m in membersToBring)
            {
                WarpPlayerToStage(m, run, 1, nowMs);
            }

            BroadcastRun(run, Service.Toast("Đã tiến vào Màn 1 · Huyết Vụ Lâm! Giữ 2 Ấn Trụ (2s/người) để mở Cửa qua Màn 2."));
            PushRunState(run, nowMs);
            h.SendMessage(Service.Ack(rid, true));
        }

        private static void WarpPlayerToStage(CharModel ch, HuyetMaRun run, int stageNum, long nowMs)
        {
            string targetMap = stageNum switch
            {
                1 => MapStage1,
                2 => MapStage2,
                3 => MapStage3,
                _ => MapStage4
            };
            int tx = stageNum == 4 ? AbyssLandTx : EntryTx;
            int ty = stageNum == 4 ? AbyssLandTy : EntryTy;
            int sx = tx * Tile + Tile / 2 + ServerUtils.RandomNumber(-18, 19);
            int sy = ty * Tile + Tile - 4 + ServerUtils.RandomNumber(-8, 9);
            MapManager.Gi().JoinMap(ch, targetMap, run.ZoneId, sx, sy, 3);
            PushRunState(run, nowMs, ch);
        }

        private static void HandleEnterStage2(CharModel ch, int rid)
        {
            var h = ch.CharacterHandler;
            if (!string.Equals(ch.MapId, MapStage1, StringComparison.OrdinalIgnoreCase) || ch.Zone == null || !_runsByZone.TryGetValue(ch.Zone.Id, out var run))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Không ở tại Cửa Màn 1."));
                return;
            }
            if (!run.DoorUnlocked)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Cửa Phong Ấn chưa mở — cần giữ đủ 2/2 Ấn Trụ (2 giây/người)!"));
                return;
            }
            long nowMs = ServerUtils.CurrentTimeMillis();
            WarpPlayerToStage(ch, run, 2, nowMs);
            h.SendMessage(Service.Ack(rid, true, toast: "Đã bước vào Màn 2 · Huyết Trì! Tiêu diệt cả hai Huyết Thú để hiện Rương Huyết Trì."));
        }

        private static void HandleEnterStage3(CharModel ch, int rid)
        {
            var h = ch.CharacterHandler;
            if (!string.Equals(ch.MapId, MapStage2, StringComparison.OrdinalIgnoreCase) || ch.Zone == null || !_runsByZone.TryGetValue(ch.Zone.Id, out var run))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Không ở tại Cửa Màn 2."));
                return;
            }
            if (!run.BloodChestSpawned || run.HuyetThuDeadCount < 2)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Phải tiêu diệt cả hai Huyết Thú mới mở được cửa sang Phong Ma Điện!"));
                return;
            }
            long nowMs = ServerUtils.CurrentTimeMillis();
            WarpPlayerToStage(ch, run, 3, nowMs);
            h.SendMessage(Service.Ack(rid, true, toast: "Đã tiến vào Màn 3 · Phong Ma Điện! Hạ cả hai Hộ Pháp để phá Cấm Chế & kích hoạt Truyền Tống."));
        }

        private static void HandleLeave(CharModel ch, int rid)
        {
            if (IsHuyetMaCocMap(ch.MapId))
            {
                MapManager.Gi().JoinMap(ch, "mieu_hoang", 1, 14 * Tile + 16, 12 * Tile + 24, 0);
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã rời khỏi Huyết Ma Cốc."));
        }

        public static void OnLeaveZone(CharModel ch, Zone zone)
        {
            if (ch == null || zone == null || !IsHuyetMaCocMap(zone.Map?.Id)) return;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return;

            lock (run.Sync)
            {
                run.ActiveHolds.Remove(ch.Uid);
            }
            if (run.Finished && GetAllPlayersInRun(run).Count <= 1)
            {
                CleanupRun(run);
            }
        }

        private static int PickFreeZoneId(TuTien2D_Server.Application.Threading.Map map1)
        {
            foreach (var z in map1.Zones.OrderBy(z => z.Id))
            {
                if (!_runsByZone.TryGetValue(z.Id, out var r) || r.Finished || GetAllPlayersInRun(r).Count == 0)
                    return z.Id;
            }
            return map1.Zones.OrderBy(z => z.Characters.Count).First().Id;
        }

        private static void InitStageMonsters(HuyetMaRun run)
        {
            var z1 = MapManager.Gi().GetZone(MapStage1, run.ZoneId);
            var z2 = MapManager.Gi().GetZone(MapStage2, run.ZoneId);
            var z3 = MapManager.Gi().GetZone(MapStage3, run.ZoneId);
            var z4 = MapManager.Gi().GetZone(MapStage4, run.ZoneId);

            if (z1 != null)
            {
                lock (z1.Monsters)
                {
                    z1.Monsters.Clear();
                    foreach (var sp in Stage1Spawns) AddDungeonMonsterLocked(z1, sp.Id, sp.Type, sp.Tx, sp.Ty);
                }
            }
            if (z2 != null)
            {
                lock (z2.Monsters)
                {
                    z2.Monsters.Clear();
                    foreach (var sp in Stage2Spawns) AddDungeonMonsterLocked(z2, sp.Id, sp.Type, sp.Tx, sp.Ty);
                }
            }
            if (z3 != null)
            {
                lock (z3.Monsters)
                {
                    z3.Monsters.Clear();
                    foreach (var sp in Stage3Spawns) AddDungeonMonsterLocked(z3, sp.Id, sp.Type, sp.Tx, sp.Ty);
                }
            }
            if (z4 != null)
            {
                // Màn 4: Boss cuối CHỈ xuất hiện sau khi người chơi truyền tống thành công!
                lock (z4.Monsters) z4.Monsters.Clear();
            }
        }

        private static MonsterMap AddDungeonMonsterLocked(Zone zone, string id, string type, int tx, int ty)
        {
            if (!Cache.Gi().Enemies.TryGetValue(type, out var tpl)) return null;
            double x = tx * Tile + Tile / 2.0;
            double y = ty * Tile + Tile - 4.0;
            var mob = new MonsterMap
            {
                Id = id,
                Type = tpl.Id,
                Template = tpl,
                HomeX = x,
                HomeY = y,
                X = x,
                Y = y,
                TargetX = x,
                TargetY = y,
                Dir = 1,
                State = "idle",
                Hp = Math.Max(50, tpl.Hp),
                HpMax = Math.Max(50, tpl.Hp),
                Dead = false,
                NextMoveAtMs = ServerUtils.CurrentTimeMillis() + 900
            };
            zone.Monsters.Add(mob);
            return mob;
        }

        public static bool IsMonsterLocked(Zone zone, MonsterMap mob)
        {
            if (zone == null || mob == null || !IsHuyetMaCocMap(zone.Map?.Id)) return false;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return false;

            if (string.Equals(mob.Type, "hmc_huyet_co_ma", StringComparison.OrdinalIgnoreCase))
                return !run.BossAwakened;
            return false;
        }

        public static int ModifyDamage(Zone zone, CharModel attacker, MonsterMap mob, int dmg)
        {
            if (zone == null || attacker == null || mob == null || !IsHuyetMaCocMap(zone.Map?.Id)) return dmg;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return dmg;

            if (string.Equals(mob.Type, "hmc_huyet_co_ma", StringComparison.OrdinalIgnoreCase))
            {
                if (!run.BossAwakened || !run.TeleportedUids.Contains(attacker.Uid))
                    return 0;
            }
            return dmg;
        }

        public static void OnMonsterKilled(Zone zone, CharModel killer, MonsterMap mob)
        {
            if (zone == null || mob == null || !IsHuyetMaCocMap(zone.Map?.Id)) return;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return;

            long nowMs = ServerUtils.CurrentTimeMillis();
            bool needPush = false;
            string toastMsg = null;

            lock (run.Sync)
            {
                if (mob.Type == "hmc_huyet_thu_1" || mob.Type == "hmc_huyet_thu_2")
                {
                    run.HuyetThuDeadCount++;
                    needPush = true;
                    if (run.HuyetThuDeadCount >= 2 && !run.BloodChestSpawned)
                    {
                        run.BloodChestSpawned = true;
                        toastMsg = "Cả hai Huyết Thú đã bị tiêu diệt! Rương Huyết Trì đã xuất hiện và Cửa qua Màn 3 (Phong Ma Điện) đã mở!";
                    }
                    else
                    {
                        toastMsg = $"Đã hạ {mob.Template.Name} ({run.HuyetThuDeadCount}/2 Huyết Thú) — tiêu diệt nốt con còn lại để hiện Rương Huyết Trì!";
                    }
                }
                else if (mob.Type == "hmc_ho_phap_1" || mob.Type == "hmc_ho_phap_2")
                {
                    run.HoPhapDeadCount++;
                    needPush = true;
                    if (run.HoPhapDeadCount >= 2 && !run.TeleportActivated)
                    {
                        run.TeleportActivated = true;
                        toastMsg = "Cả hai Hộ Pháp đã chết! Trận pháp Phong Ma Điện đã kích hoạt — bước vào trận pháp để truyền tống sang Màn 4!";
                    }
                    else
                    {
                        toastMsg = $"Đã hạ {mob.Template.Name} ({run.HoPhapDeadCount}/2 Hộ Pháp) — hạ cả hai để kích hoạt Trận Pháp Truyền Tống!";
                    }
                }
                else if (mob.Type == "hmc_huyet_co_ma" && !run.BossDefeated)
                {
                    run.BossDefeated = true;
                    run.Victory = true;
                    run.Finished = true;
                    run.VictoryExitAtMs = nowMs + VictoryExitMs;
                    needPush = true;
                    GrantFinalBossRewards(run);
                    toastMsg = "HUYẾT CỔ MA đã bị trấn áp! Huyết Ma Kiếm chìm vào trầm mặc — toàn đội nhận thưởng Huyết Ngưng Ngũ Hành!";
                }
            }

            if (!string.IsNullOrEmpty(toastMsg))
                BroadcastRun(run, Service.Toast(toastMsg));
            if (needPush)
                PushRunState(run, nowMs);
        }

        private static void GrantFinalBossRewards(HuyetMaRun run)
        {
            foreach (var ch in GetAllPlayersInRun(run))
            {
                string orbId = FiveElementOrbs[ServerUtils.RandomNumber(0, FiveElementOrbs.Length)];
                string orbName = Cache.Gi().Items.TryGetValue(orbId, out var orbTpl) ? orbTpl.Name : orbId;

                lock (ch.InventoryLock)
                {
                    ch.Stones += 300;
                    ItemHandler.AddBagItem(ch, orbId, 1, isBound: true);
                    ItemHandler.AddBagItem(ch, "yeu_dan_cap_4", 1);
                }
                ch.Exp += 450 * DatabaseManager.Manager.gI().ExpUp;
                ch.Dirty = true;
                QuestHandler.TryAutoAdvance(ch);
                CharacterDB.Update(ch);
                ch.CharacterHandler.PushState("hmc_boss_reward");
                ch.CharacterHandler.SendMessage(Service.Toast(
                    $"Nhận thưởng Huyết Cổ Ma: {orbName} ×1, Yêu Đan Cấp 4 ×1, +300 Linh Thạch!"));
            }
        }

        private static void HandleOpenBloodChest(CharModel ch, int rid)
        {
            var h = ch.CharacterHandler;
            if (!string.Equals(ch.MapId, MapStage2, StringComparison.OrdinalIgnoreCase) || ch.Zone == null || !_runsByZone.TryGetValue(ch.Zone.Id, out var run))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Không ở trong Màn 2 · Huyết Trì."));
                return;
            }

            double cx = BloodChestTx * Tile + Tile / 2.0;
            double cy = BloodChestTy * Tile + Tile / 2.0;
            if (Dist(ch.X - cx, ch.Y - cy) > ChestRadiusPx + 40)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Hãy đứng gần Rương Huyết Trì hơn để mở."));
                return;
            }

            lock (run.Sync)
            {
                if (!run.BloodChestSpawned || run.HuyetThuDeadCount < 2)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "Rương Huyết Trì chỉ xuất hiện sau khi cả hai Huyết Thú bị tiêu diệt!"));
                    return;
                }
                if (run.ChestClaimedUids.Contains(ch.Uid))
                {
                    h.SendMessage(Service.Ack(rid, false, why: "Ngươi đã mở Rương Huyết Trì lượt này rồi."));
                    return;
                }
                run.ChestClaimedUids.Add(ch.Uid);
            }

            lock (ch.InventoryLock)
            {
                ch.Stones += 150;
                ItemHandler.AddBagItem(ch, "yeu_dan_cap_3", 2);
                ItemHandler.AddBagItem(ch, "bao_menh_phu", 2);
                ItemHandler.AddBagItem(ch, "long_huyet_thao", 3);
            }
            ch.Dirty = true;
            CharacterDB.Update(ch);
            h.PushState("hmc_chest");
            PushRunState(run, ServerUtils.CurrentTimeMillis(), ch);
            h.SendMessage(Service.Ack(rid, true, toast: "Mở Rương Huyết Trì thành công: +150 Linh Thạch, Yêu Đan Cấp 3 ×2, Bảo Mệnh Phù ×2, Long Huyết Thảo ×3!"));
        }

        private static void HandleTeleportToStage4(CharModel ch, int rid)
        {
            var h = ch.CharacterHandler;
            if (!string.Equals(ch.MapId, MapStage3, StringComparison.OrdinalIgnoreCase) || ch.Zone == null || !_runsByZone.TryGetValue(ch.Zone.Id, out var run))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Không ở trong Màn 3 · Phong Ma Điện."));
                return;
            }

            double tx = TeleportTx * Tile + Tile / 2.0;
            double ty = TeleportTy * Tile + Tile / 2.0;
            if (Dist(ch.X - tx, ch.Y - ty) > TeleportRadiusPx + 50)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Hãy đứng gần Trận Pháp Phong Ma Điện để truyền tống."));
                return;
            }

            bool awakenedNow = false;
            long nowMs = ServerUtils.CurrentTimeMillis();
            lock (run.Sync)
            {
                if (!run.TeleportActivated || run.HoPhapDeadCount < 2)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "Trận pháp Phong Ma Điện chỉ kích hoạt khi cả hai Hộ Pháp đã chết!"));
                    return;
                }

                run.TeleportedUids.Add(ch.Uid);
                if (!run.BossAwakened && !run.BossDefeated)
                {
                    run.BossAwakened = true;
                    run.NextBossSkillMs = nowMs + 4_500L;
                    awakenedNow = true;
                }
            }

            // Dịch chuyển người chơi sang Màn 4 · Huyết Ma Địa Uyên!
            WarpPlayerToStage(ch, run, 4, nowMs);

            if (awakenedNow)
            {
                var z4 = MapManager.Gi().GetZone(MapStage4, run.ZoneId);
                if (z4 != null)
                {
                    lock (z4.Monsters)
                    {
                        if (!z4.Monsters.Any(m => string.Equals(m.Type, "hmc_huyet_co_ma", StringComparison.OrdinalIgnoreCase)))
                        {
                            AddDungeonMonsterLocked(z4, "hmc4_boss", "hmc_huyet_co_ma", BossTx, BossTy);
                        }
                    }
                }
                BroadcastRun(run, Service.Toast(
                    "⚔ Huyết Ma Kiếm chấn động! Cửu U Huyết Phong Trận rạn nứt — BOSS CUỐI HUYẾT CỔ MA đã thức tỉnh tại Màn 4!"));
            }

            PushRunState(run, nowMs);
            h.SendMessage(Service.Ack(rid, true, toast: "Truyền tống thành công sang Màn 4 · Huyết Ma Địa Uyên!"));
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || !IsHuyetMaCocMap(zone.Map?.Id)) return;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return;

            int stage = StageNumberOf(zone.Map.Id);
            bool shouldPush = false;
            var toasts = new List<(string Uid, string Msg)>();
            var autoWarps = new List<(CharModel Ch, int NextStage)>();

            lock (run.Sync)
            {
                // 1. Hết giờ toàn bí cảnh hoặc hết 60s chờ thoát sau thắng
                if ((run.Victory && run.VictoryExitAtMs > 0 && nowMs >= run.VictoryExitAtMs)
                    || (!run.Finished && nowMs >= run.ExpiresAtMs))
                {
                    bool wasTimeout = !run.Finished;
                    run.Finished = true;
                    var all = GetAllPlayersInRun(run);
                    foreach (var ch in all)
                    {
                        if (wasTimeout)
                            ch.CharacterHandler.SendMessage(Service.Toast("Hết thời gian Huyết Ma Cốc — Cửu U Huyết Phong Trận khép lại!"));
                        MapManager.Gi().JoinMap(ch, "mieu_hoang", 1, 14 * Tile + 16, 12 * Tile + 24, 0);
                    }
                    CleanupRun(run);
                    return;
                }

                double gx = ExitGateTx * Tile + Tile / 2.0;
                double gy = ExitGateTy * Tile + Tile / 2.0;

                // 2. MÀN 1 (HUYẾT VỤ LÂM): Giữ 2 Ấn Trụ (2 giây/người, riêng từng người, rời trước 2s -> hủy!) + Cửa qua Màn 2
                if (stage == 1)
                {
                    if (!run.DoorUnlocked)
                    {
                        double p1x = Pillar1Tx * Tile + Tile / 2.0, p1y = Pillar1Ty * Tile + Tile / 2.0;
                        double p2x = Pillar2Tx * Tile + Tile / 2.0, p2y = Pillar2Ty * Tile + Tile / 2.0;
                        bool soloMode = GetAllPlayersInRun(run).Count <= 1;

                        foreach (var ch in zone.Characters.Values)
                        {
                            if (ch == null || ch.Downed) continue;

                            int onPillar = 0;
                            if (Dist(ch.X - p1x, ch.Y - p1y) <= PillarRadiusPx) onPillar = 1;
                            else if (Dist(ch.X - p2x, ch.Y - p2y) <= PillarRadiusPx) onPillar = 2;

                            string doneKey = soloMode ? $"solo_p{onPillar}" : $"uid:{ch.Uid}";
                            bool alreadyDone = onPillar > 0 && run.DoorCompletedKeys.Contains(doneKey);

                            run.ActiveHolds.TryGetValue(ch.Uid, out var cur);

                            if (onPillar > 0 && !alreadyDone)
                            {
                                if (cur == null || cur.PillarIndex != onPillar)
                                {
                                    if (cur != null && cur.ElapsedMs > 200 && cur.ElapsedMs < DoorHoldReqMs)
                                        toasts.Add((ch.Uid, "Rời Ấn Trụ trước 2 giây — tiến độ giữ cửa đã bị hủy!"));

                                    run.ActiveHolds[ch.Uid] = new PlayerHoldProgress
                                    {
                                        Uid = ch.Uid,
                                        Name = ch.Name,
                                        PillarIndex = onPillar,
                                        StartedAtMs = nowMs,
                                        ElapsedMs = 0
                                    };
                                    shouldPush = true;
                                }
                                else
                                {
                                    cur.ElapsedMs = (int)Math.Min(DoorHoldReqMs, nowMs - cur.StartedAtMs);
                                    shouldPush = true;
                                    if (cur.ElapsedMs >= DoorHoldReqMs)
                                    {
                                        run.DoorCompletedKeys.Add(doneKey);
                                        run.ActiveHolds.Remove(ch.Uid);
                                        if (run.DoorCompletedKeys.Count >= run.DoorRequiredCount)
                                        {
                                            run.DoorUnlocked = true;
                                            run.ActiveHolds.Clear();
                                            toasts.Add((null, "Cửa Phong Ấn Màn 1 đã mở (2/2)! Bước vào Cổng phía Bắc để sang Màn 2 · Huyết Trì!"));
                                        }
                                        else
                                        {
                                            string nextHint = soloMode
                                                ? "Hãy sang Ấn Trụ còn lại giữ thêm 2 giây!"
                                                : "Cần thêm 1 đồng đội giữ Ấn Trụ đủ 2 giây (không cần cùng lúc)!";
                                            toasts.Add((null, $"{ch.Name} đã hoàn tất giữ cửa 2 giây (1/2)! {nextHint}"));
                                        }
                                    }
                                }
                            }
                            else if (cur != null)
                            {
                                if (cur.ElapsedMs > 150 && cur.ElapsedMs < DoorHoldReqMs)
                                    toasts.Add((ch.Uid, "Đã rời vị trí trước 2 giây — tiến độ giữ cửa bị hủy!"));
                                run.ActiveHolds.Remove(ch.Uid);
                                shouldPush = true;
                            }
                        }
                    }
                    else
                    {
                        // Cửa Màn 1 -> Màn 2 đã mở: bước vào cổng phía Bắc là tự động sang Màn 2!
                        foreach (var ch in zone.Characters.Values)
                        {
                            if (ch == null || ch.Downed) continue;
                            if (Dist(ch.X - gx, ch.Y - gy) <= GateTriggerRadiusPx && CanAutoWarp(run, ch.Uid, nowMs))
                            {
                                run.LastPortalAtMs[ch.Uid] = nowMs;
                                autoWarps.Add((ch, 2));
                            }
                        }
                    }
                }
                // 3. MÀN 2 (HUYẾT TRÌ): Khi cả 2 Huyết Thú đã chết -> bước vào Cổng phía Bắc tự sang Màn 3!
                else if (stage == 2 && run.BloodChestSpawned)
                {
                    foreach (var ch in zone.Characters.Values)
                    {
                        if (ch == null || ch.Downed) continue;
                        if (Dist(ch.X - gx, ch.Y - gy) <= GateTriggerRadiusPx && CanAutoWarp(run, ch.Uid, nowMs))
                        {
                            run.LastPortalAtMs[ch.Uid] = nowMs;
                            autoWarps.Add((ch, 3));
                        }
                    }
                }
                // 4. MÀN 4 (HUYẾT MA ĐỊA UYÊN): Tick kỹ năng Boss cuối HUYẾT CỔ MA
                else if (stage == 4 && run.BossAwakened && !run.BossDefeated)
                {
                    TickFinalBossSkillsLocked(zone, run, nowMs);
                }

                if (shouldPush || (nowMs - run.LastPushMs) >= 450)
                {
                    run.LastPushMs = nowMs;
                    shouldPush = true;
                }
            }

            foreach (var t in toasts)
            {
                if (string.IsNullOrEmpty(t.Uid)) BroadcastRun(run, Service.Toast(t.Msg));
                else
                {
                    var target = ClientManager.Gi().GetCharacter(t.Uid);
                    target?.CharacterHandler.SendMessage(Service.Toast(t.Msg));
                }
            }

            foreach (var w in autoWarps)
            {
                WarpPlayerToStage(w.Ch, run, w.NextStage, nowMs);
                string msg = w.NextStage == 2
                    ? "Đã bước vào Màn 2 · Huyết Trì! Tiêu diệt cả hai Huyết Thú để hiện Rương Huyết Trì."
                    : "Đã bước vào Màn 3 · Phong Ma Điện! Hạ cả hai Hộ Pháp để kích hoạt Trận Pháp Truyền Tống.";
                w.Ch.CharacterHandler.SendMessage(Service.Toast(msg));
            }

            if (shouldPush) PushRunState(run, nowMs);
        }

        private static bool CanAutoWarp(HuyetMaRun run, string uid, long nowMs)
        {
            return !run.LastPortalAtMs.TryGetValue(uid, out var last) || (nowMs - last) >= 2_000L;
        }

        private static void TickFinalBossSkillsLocked(Zone zone, HuyetMaRun run, long nowMs)
        {
            MonsterMap boss = null;
            lock (zone.Monsters)
            {
                boss = zone.Monsters.FirstOrDefault(m => !m.Dead && string.Equals(m.Type, "hmc_huyet_co_ma", StringComparison.OrdinalIgnoreCase));
            }
            if (boss == null) return;

            for (int i = run.PendingSkills.Count - 1; i >= 0; i--)
            {
                var sk = run.PendingSkills[i];
                if (nowMs < sk.HitAtMs) continue;
                run.PendingSkills.RemoveAt(i);

                foreach (var ch in zone.Characters.Values)
                {
                    if (ch == null || ch.Downed || !run.TeleportedUids.Contains(ch.Uid)) continue;
                    bool hit = sk.Points.Any(pt => Dist(ch.X - pt.X, ch.Y - pt.Y) <= sk.Radius);
                    if (hit) ch.CharacterHandler.TakeDamage(sk.Damage, boss.Id);
                }
            }

            if (nowMs < run.NextBossSkillMs) return;

            var targets = zone.Characters.Values
                .Where(c => c != null && !c.Downed && run.TeleportedUids.Contains(c.Uid))
                .ToList();
            if (targets.Count == 0) return;

            bool enraged = boss.HpMax > 0 && (double)boss.Hp / boss.HpMax <= 0.50;
            int pick = ServerUtils.RandomNumber(0, enraged ? 3 : 2);
            var focus = targets[ServerUtils.RandomNumber(0, targets.Count)];

            PendingBossSkill nextSkill;
            if (pick == 0)
            {
                double ang = Math.Atan2(focus.Y - boss.Y, focus.X - boss.X);
                var pts = new List<(int, int)>
                {
                    ((int)(boss.X + Math.Cos(ang) * 75),  (int)(boss.Y + Math.Sin(ang) * 75)),
                    ((int)(boss.X + Math.Cos(ang) * 145), (int)(boss.Y + Math.Sin(ang) * 145)),
                    ((int)(boss.X + Math.Cos(ang) * 215), (int)(boss.Y + Math.Sin(ang) * 215))
                };
                nextSkill = new PendingBossSkill
                {
                    Key = "huyet_ma_kiem_tram",
                    Name = "Huyết Ma Kiếm Trảm",
                    HitAtMs = nowMs + 1_350L,
                    Radius = 56,
                    Damage = enraged ? 135 : 105,
                    Points = pts
                };
            }
            else if (pick == 1)
            {
                var pts = targets.Take(4).Select(t => (t.X, t.Y)).ToList();
                nextSkill = new PendingBossSkill
                {
                    Key = "cuu_u_huyet_phong",
                    Name = "Cửu U Huyết Phong Trận",
                    HitAtMs = nowMs + 1_550L,
                    Radius = 64,
                    Damage = enraged ? 145 : 115,
                    Points = pts
                };
            }
            else
            {
                nextSkill = new PendingBossSkill
                {
                    Key = "huyet_hai_phe_hon",
                    Name = "Huyết Hải Phệ Hồn",
                    HitAtMs = nowMs + 1_850L,
                    Radius = 152,
                    Damage = 175,
                    Points = new List<(int, int)> { ((int)boss.X, (int)boss.Y) }
                };
            }

            run.PendingSkills.Add(nextSkill);
            run.NextBossSkillMs = nowMs + (enraged ? 5_200L : 6_800L);

            zone.ZoneHandler.Broadcast(new Message("hmc", new
            {
                op = "skill",
                bossId = boss.Id,
                key = nextSkill.Key,
                name = nextSkill.Name,
                r = nextSkill.Radius,
                delayMs = (int)(nextSkill.HitAtMs - nowMs),
                pts = nextSkill.Points.Select(p => new { x = p.X, y = p.Y }).ToArray()
            }));
        }

        private static void PushRunState(HuyetMaRun run, long nowMs, CharModel onlyTarget = null)
        {
            object payload;
            lock (run.Sync)
            {
                var holds = run.ActiveHolds.Values.Select(v => new
                {
                    uid = v.Uid,
                    name = v.Name,
                    pillar = v.PillarIndex,
                    ms = v.ElapsedMs,
                    req = (int)DoorHoldReqMs
                }).ToArray();

                payload = new
                {
                    op = "state",
                    runId = run.RunId,
                    remSec = Math.Max(0, (int)((run.ExpiresAtMs - nowMs) / 1000)),
                    exitSec = run.Victory && run.VictoryExitAtMs > nowMs ? (int)((run.VictoryExitAtMs - nowMs) / 1000) : 0,
                    doorOpen = run.DoorUnlocked,
                    doorDone = run.DoorCompletedKeys.Count,
                    doorReq = run.DoorRequiredCount,
                    doorKeys = run.DoorCompletedKeys.ToArray(),
                    holds,
                    htDead = run.HuyetThuDeadCount,
                    chestOpen = run.BloodChestSpawned,
                    chestClaimed = run.ChestClaimedUids.ToArray(),
                    hpDead = run.HoPhapDeadCount,
                    tpReady = run.TeleportActivated,
                    bossAwake = run.BossAwakened,
                    bossDead = run.BossDefeated,
                    tpUids = run.TeleportedUids.ToArray(),
                    victory = run.Victory
                };
            }

            var msg = new Message("hmc", payload);
            if (onlyTarget != null) onlyTarget.CharacterHandler.SendMessage(msg);
            else BroadcastRun(run, msg);
        }

        private static void CleanupRun(HuyetMaRun run)
        {
            _runsByZone.TryRemove(run.ZoneId, out _);
            if (!string.IsNullOrEmpty(run.PartyId)) _runsByParty.TryRemove(run.PartyId, out _);
            foreach (var u in run.MemberUids) _runsByUid.TryRemove(u, out _);
            foreach (var z in GetRunZones(run))
            {
                lock (z.Monsters) z.Monsters.Clear();
            }
        }
    }
}

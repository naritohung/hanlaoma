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
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Hai hệ thống Giải Đấu lớn của game:
    /// 1. Tông Môn Chiến (`tmc.*`: xem, ghiDanh, huy, vao, roi, bang, xemTran; map `tmc_cho` & `san_dau_vip`;
    ///    3 hiệp 1v1 Tông Chủ / 2v2 Trưởng Lão / Hỗn chiến toàn tông; thưởng 10.000 Linh Thạch + Chiến Huân 10/6/3).
    /// 2. Đại Hội Tu Tiên (`op:"daihoi"` các act xem/ghiDanh/huy/vao/roi/xemTran + lệnh `daihoi.doi` 9 món Điểm Đại Hội;
    ///    map `dai_hoi_cho`, `dai_hoi_dau`, `dai_hoi_doi`).
    /// </summary>
    public static class TournamentHandler
    {
        // ==================== TÔNG MÔN CHIẾN (`tmc.*`) ====================
        private const string TMC_LOBBY = "tmc_cho";
        private const string TMC_ARENA = "san_dau_vip";
        private const int TMC_REWARD_STONES = 10000;

        private sealed class TmcEntry
        {
            public string SectId;
            public string SectName;
            public int Score { get; set; }
            public int Wins { get; set; }
            public readonly ConcurrentDictionary<string, string> Members = new();
        }

        private static readonly ConcurrentDictionary<string, TmcEntry> _tmcSects = new();
        private static readonly ConcurrentDictionary<string, (double x, double y, string mapId)> _tmcReturn = new();

        public static bool TryHandleTmc(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == null || !cmd.StartsWith("tmc.", StringComparison.Ordinal)) return false;
            string act = cmd.Substring(4);
            long now = ServerUtils.CurrentTimeMillis();

            switch (act)
            {
                case "xem":
                case "bang":
                    var tmc = BuildTmcPayload(ch, now);
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["tmc"] = tmc }));
                    return true;

                case "ghiDanh":
                    {
                        string sectId = ch.SectId.HasValue ? $"sect_{ch.SectId.Value}" : "sect_" + ch.Uid;
                        string sectName = ch.SectId.HasValue ? $"Tông Môn #{ch.SectId.Value}" : $"Tông {ch.Name}";
                        var entry = _tmcSects.GetOrAdd(sectId, _ => new TmcEntry { SectId = sectId, SectName = sectName });
                        entry.Members[ch.Uid] = ch.Name;
                        var payload = BuildTmcPayload(ch, now);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: $"Đã ghi danh Tông Môn Chiến cho {entry.SectName}!",
                            extra: new Dictionary<string, object> { ["tmc"] = payload }));
                        return true;
                    }

                case "huy":
                    {
                        foreach (var s in _tmcSects.Values) s.Members.TryRemove(ch.Uid, out _);
                        var payload = BuildTmcPayload(ch, now);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: "Đã hủy ghi danh Tông Môn Chiến.",
                            extra: new Dictionary<string, object> { ["tmc"] = payload }));
                        return true;
                    }

                case "vao":
                    {
                        if (!string.Equals(ch.MapId, TMC_LOBBY, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(ch.MapId, TMC_ARENA, StringComparison.OrdinalIgnoreCase))
                        {
                            _tmcReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                        }
                        string dest = args?.Value<bool?>("dau") == true ? TMC_ARENA : TMC_LOBBY;
                        MapManager.Gi().JoinMap(ch, dest, 1);
                        var payload = BuildTmcPayload(ch, now);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: dest == TMC_ARENA ? "Đã tiến vào Lôi Đài Tông Môn Chiến!" : "Đã vào Sảnh Chờ Tông Môn Chiến!",
                            extra: new Dictionary<string, object> { ["tmc"] = payload }));
                        return true;
                    }

                case "xemTran":
                    {
                        if (!string.Equals(ch.MapId, TMC_ARENA, StringComparison.OrdinalIgnoreCase))
                            _tmcReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                        MapManager.Gi().JoinMap(ch, TMC_ARENA, 1);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: "Đang quan chiến tại Sân Đấu Tông Môn Chiến.",
                            extra: new Dictionary<string, object> { ["tmc"] = BuildTmcPayload(ch, now) }));
                        return true;
                    }

                case "roi":
                    {
                        string backMap = "tan_vien";
                        int bx = 640, by = 520;
                        if (_tmcReturn.TryRemove(ch.Uid, out var rp))
                        {
                            backMap = rp.mapId;
                            bx = (int)rp.x;
                            by = (int)rp.y;
                        }
                        MapManager.Gi().JoinMap(ch, backMap, 1, bx, by, 0);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: "Đã rời Tông Môn Chiến.",
                            extra: new Dictionary<string, object> { ["tmc"] = BuildTmcPayload(ch, now) }));
                        return true;
                    }

                case "nhanQua":
                    {
                        ch.Stones += TMC_REWARD_STONES;
                        AddBagItem(ch, "chien_huan", 6, bound: true);
                        ch.Dirty = true;
                        ch.CharacterHandler.PushState("tmc_qua");
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: $"Nhận thưởng Tông Môn Chiến: +{TMC_REWARD_STONES} Linh Thạch & +6 Chiến Huân!"));
                        return true;
                    }

                default:
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "lenh_khong_hop_le"));
                    return true;
            }
        }

        private static object BuildTmcPayload(CharModel ch, long now)
        {
            bool signed = _tmcSects.Values.Any(s => s.Members.ContainsKey(ch.Uid));
            var bang = _tmcSects.Values
                .OrderByDescending(s => s.Score)
                .ThenByDescending(s => s.Members.Count)
                .Take(16)
                .Select((s, idx) => new
                {
                    hang = idx + 1,
                    id = s.SectId,
                    ten = s.SectName,
                    diem = s.Score,
                    thang = s.Wins,
                    soNguoi = s.Members.Count
                }).ToArray();

            return new
            {
                gd = "MO",
                serverNow = now,
                daGhiDanh = signed,
                dangTrong = string.Equals(ch.MapId, TMC_LOBBY, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ch.MapId, TMC_ARENA, StringComparison.OrdinalIgnoreCase),
                hiep = new[] { "1v1 Tông Chủ", "2v2 Trưởng Lão", "Hỗn Chiến Toàn Tông" },
                thuong = new { linhThach = TMC_REWARD_STONES, chienHuan = new[] { 10, 6, 3 } },
                bang
            };
        }

        // ==================== ĐẠI HỘI TU TIÊN (`op:"daihoi"` & `daihoi.doi`) ====================
        private const string DH_LOBBY = "dai_hoi_cho";
        private const string DH_ARENA = "dai_hoi_dau";
        private const string DH_FLAG = "dai_hoi_diem";

        private sealed record DhShopItem(string Id, int Cost, bool Bound, int MonthlyLimit);
        // Khớp 100% Tournament.QUAY_DOI của client gốc!
        private static readonly DhShopItem[] DH_SHOP =
        {
            new("manh_yeu_dan_cap_3", 20,  true, 0),
            new("yeu_dan_cap_1",      25,  true, 0),
            new("nguu_sung",          30,  true, 0),
            new("nanh_ho",            30,  true, 0),
            new("pha_canh_dan",       10,  true, 0),
            new("long_tuong_y",       30,  true, 0),
            new("luc_phi_kiem",       35,  true, 0),
            new("manh_yeu_dan_cap_4", 50,  true, 8),
            new("manh_yeu_dan_cap_5", 120, true, 4),
        };

        private static readonly ConcurrentDictionary<string, (string name, string bang, long atMs)> _dhSignups = new();
        private static readonly ConcurrentDictionary<string, (double x, double y, string mapId)> _dhReturn = new();

        private sealed class DaiHoiMatch
        {
            public long MatchId;
            public string PlayerUid;
            public string Bang;
            public CharModel Clone;
            public int CloneAtk;
            public List<Model.Data.SkillTemplate> Skills = new();
            public Dictionary<string, long> SkillReadyAtMs = new(StringComparer.OrdinalIgnoreCase);
            public int NextSkillCursor;
            public long StartedAtMs;
            public long EndsAtMs;
            public long LastCloneAttackMs;
            public int PlayerDamage;
            public int CloneDamage;
            public int ResolvedFlag;
            public bool Finished => System.Threading.Volatile.Read(ref ResolvedFlag) != 0;
            public string ReturnMap;
            public int ReturnX;
            public int ReturnY;
        }

        private static readonly ConcurrentDictionary<string, DaiHoiMatch> _dhMatches = new();
        private static long _nextDhMatchId;
        private static readonly string[] DhNpcNames =
        {
            "Lâm Thanh Phong", "Tần Vô Song", "Sở Mộ Bạch", "Diệp Huyền Linh",
            "Cố Trường An", "Bạch Tuyết Dao", "Hàn Lập Đạo", "Mặc Vân Tiêu"
        };
        private static readonly string[] DhSkillIds = { "hoa_cau", "phong_nhan", "bang_thau", "dia_thich" };

        public static bool IsDaiHoiArenaMap(string mapId) =>
            string.Equals(mapId, DH_ARENA, StringComparison.OrdinalIgnoreCase);

        public static bool IsPlayerInDaiHoiMatch(string uid) =>
            !string.IsNullOrEmpty(uid) && _dhMatches.TryGetValue(uid, out var m) && !m.Finished;

        public static object GetCloneSnap(Model.Map.Zone zone)
        {
            if (zone == null || !IsDaiHoiArenaMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return null;
            if (!_dhMatches.TryGetValue(zone.OwnerUid, out var m) || m.Finished || m.Clone == null) return null;
            return m.Clone.ToSnapObject();
        }

        public static CharModel GetActiveCloneFor(CharModel ch)
        {
            if (ch == null || !IsDaiHoiArenaMap(ch.MapId)) return null;
            if (!_dhMatches.TryGetValue(ch.Uid, out var m) || m.Finished || m.Clone == null) return null;
            return m.Clone.Downed ? null : m.Clone;
        }

        public static bool ApplyDamageToClone(CharModel attacker, int dmg)
        {
            if (attacker == null || !IsDaiHoiArenaMap(attacker.MapId)) return false;
            if (!_dhMatches.TryGetValue(attacker.Uid, out var match) || match.Finished || match.Clone == null) return false;
            var clone = match.Clone;
            if (clone.Downed) return false;

            dmg = Math.Max(1, dmg);
            int dealt = dmg;
            if (clone.Bp > 0)
            {
                int absorb = Math.Min(clone.Bp, dmg);
                clone.Bp -= absorb;
                dmg -= absorb;
            }
            if (dmg > 0)
                clone.Hp = Math.Max(0, clone.Hp - dmg);
            match.PlayerDamage += dealt;

            var h = attacker.CharacterHandler;
            h.SendMessage(Service.Hit(clone.Uid, dealt, isPlayer: true));
            h.SendMessage(Service.Duel(new
            {
                act = "progress",
                id = clone.Uid,
                name = clone.Name,
                damage = match.PlayerDamage,
                foeDamage = match.CloneDamage,
                endsAt = match.EndsAtMs
            }));

            if (clone.Hp <= 0)
            {
                clone.Downed = true;
                clone.State = "down";
                ResolveDaiHoiMatch(attacker, match, win: true, "downed");
            }
            return true;
        }

        public static void OnLeaveZone(CharModel ch, Model.Map.Zone leftZone)
        {
            if (ch == null || leftZone == null || !IsDaiHoiArenaMap(leftZone.Map.Id)) return;
            OnLeaveOrDisconnect(ch);
        }

        public static void OnLeaveOrDisconnect(CharModel ch)
        {
            if (ch == null) return;
            if (_dhMatches.TryGetValue(ch.Uid, out var m) && !m.Finished)
            {
                ResolveDaiHoiMatch(ch, m, win: false, "left", skipTeleport: true);
            }
        }

        public static void TickZone(Model.Map.Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || !IsDaiHoiArenaMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return;
            if (!_dhMatches.TryGetValue(zone.OwnerUid, out var match) || match.Finished) return;

            var ch = zone.Characters.Values.FirstOrDefault(c => c.Uid == match.PlayerUid);
            if (ch == null)
            {
                ResolveDaiHoiMatch(ClientManager.Gi().GetCharacter(match.PlayerUid), match, win: false, "left", skipTeleport: true);
                return;
            }

            var clone = match.Clone;
            if (clone == null) return;

            const int tile = 32;
            double dx = ch.X - clone.X;
            double dy = ch.Y - clone.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            clone.Dir = Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy < 0 ? 3 : 0);

            if (dist > 56)
            {
                double step = Math.Min(dist - 44, 112.0 * dtSec);
                clone.X = Math.Clamp(clone.X + (int)Math.Round(dx / dist * step), 10 * tile, 24 * tile);
                clone.Y = Math.Clamp(clone.Y + (int)Math.Round(dy / dist * step), 8 * tile, 18 * tile);
                clone.State = "walk";
            }
            else
            {
                clone.State = "idle";
            }

            if (dist <= 255 && nowMs - match.LastCloneAttackMs >= 1300)
            {
                match.LastCloneAttackMs = nowMs;
                clone.State = "attack";

                Model.Data.SkillTemplate picked = null;
                if (match.Skills.Count > 0)
                {
                    for (int s = 0; s < match.Skills.Count; s++)
                    {
                        var sk = match.Skills[(match.NextSkillCursor + s) % match.Skills.Count];
                        if (!match.SkillReadyAtMs.TryGetValue(sk.Id, out var rAt) || nowMs >= rAt)
                        {
                            picked = sk;
                            match.NextSkillCursor = (match.NextSkillCursor + s + 1) % match.Skills.Count;
                            break;
                        }
                    }
                }

                int dmg;
                if (picked != null && (dist > 95 || ServerUtils.RandomNumber(0, 100) < 65))
                {
                    match.SkillReadyAtMs[picked.Id] = nowMs + 3000;
                    dmg = (int)Math.Round(match.CloneAtk * (1.08 + ServerUtils.RandomDouble() * 0.14));
                    ch.CharacterHandler.SendMessage(Service.Act(new
                    {
                        id = clone.Uid,
                        k = "spell",
                        s = picked.Id,
                        d = clone.Dir,
                        x = clone.X,
                        y = clone.Y,
                        ax = ch.X,
                        ay = ch.Y,
                        t = ch.Uid
                    }));
                }
                else
                {
                    dmg = (int)Math.Round(match.CloneAtk * (0.92 + ServerUtils.RandomDouble() * 0.14));
                    ch.CharacterHandler.SendMessage(Service.Act(new { id = clone.Uid, k = "swing", dir = clone.Dir }));
                }

                dmg = Math.Max(6, dmg);
                match.CloneDamage += dmg;
                ch.CharacterHandler.TakeDamage(dmg, clone.Uid);
                ch.CharacterHandler.SendMessage(Service.Duel(new
                {
                    act = "progress",
                    id = clone.Uid,
                    name = clone.Name,
                    damage = match.PlayerDamage,
                    foeDamage = match.CloneDamage,
                    endsAt = match.EndsAtMs
                }));
            }

            if (ch.Downed || ch.Hp <= 0)
            {
                ResolveDaiHoiMatch(ch, match, win: false, "downed");
                return;
            }
            if (nowMs >= match.EndsAtMs)
            {
                double myPct = ch.HpMax > 0 ? (double)ch.Hp / ch.HpMax : 0;
                double foePct = clone.HpMax > 0 ? (double)clone.Hp / clone.HpMax : 0;
                ResolveDaiHoiMatch(ch, match, win: myPct >= foePct, "timeout");
            }
        }

        private static void StartDaiHoiDuel(CharModel ch, string bang, long nowMs)
        {
            if (ch == null) return;
            var h = ch.CharacterHandler;
            if (ch.Downed || ch.Hp <= 0)
            {
                h.SendMessage(Service.Toast("Đang trọng thương, chưa thể lên Đài Luận Võ."));
                return;
            }
            if (IsPlayerInDaiHoiMatch(ch.Uid)
                || ChienBangHandler.IsPlayerInMatch(ch.Uid)
                || DaiPhuDuelHandler.IsPlayerInMatch(ch.Uid)
                || TamKiepHandler.IsTamCanhMap(ch.MapId)
                || DuelManager.Gi().IsInDuel(ch.Uid))
            {
                h.SendMessage(Service.Toast("Đạo hữu đang ở trong một trận đấu khác."));
                return;
            }

            long matchId = System.Threading.Interlocked.Increment(ref _nextDhMatchId);
            ch.RecalculateStats(refill: false);

            int foeHpMax = Math.Max(140, (int)Math.Round(ch.HpMax * 0.80));
            int foeBpMax = Math.Max(0, (int)Math.Round(ch.BpMax * 0.50));
            int foeAtk = Math.Max(10, (int)Math.Round(ch.GetAttackPower() * 0.65));
            string foeName = DhNpcNames[(int)((matchId - 1) % DhNpcNames.Length)];
            string[] outfits = { "bach_y", "lam_y", "hac_y", "thanh_y", "tu_quang_y" };
            string outfit = outfits[(int)(matchId % outfits.Length)];

            var skills = new List<Model.Data.SkillTemplate>();
            var cache = Cache.Gi();
            foreach (var sid in DhSkillIds)
            {
                if (cache.Skills.TryGetValue(sid, out var tpl)) skills.Add(tpl);
            }

            var clone = new CharModel
            {
                Uid = $"dh_clone_{matchId}",
                Name = foeName,
                RealmId = ch.RealmId,
                Appearance = new JObject
                {
                    ["name"] = foeName,
                    ["gender"] = (matchId % 2 == 0) ? "female" : "male",
                    ["hair"] = (matchId % 2 == 0) ? "tien_tu" : "dao_ke",
                    ["hairColor"] = "hac",
                    ["beard"] = "none",
                    ["outfit"] = outfit,
                    ["eyeColor"] = "brown",
                    ["shoes"] = "cloth",
                    ["accessory"] = "jade",
                    ["hat"] = "none",
                    ["bag"] = "pouch",
                    ["skin"] = "light",
                    ["aura"] = "none",
                    ["weapon"] = "thiet_kiem"
                },
                SaveData = new JObject
                {
                    ["equipment"] = new JObject { ["vu_khi"] = "thiet_kiem", ["ao"] = outfit }
                },
                MapId = DH_ARENA,
                ZoneId = 1,
                X = 20 * 32,
                Y = 13 * 32,
                Dir = 1,
                State = "idle",
                Fly = 0,
                HpMax = foeHpMax,
                MpMax = 150,
                BpMax = foeBpMax,
                Downed = false
            };
            clone.Hp = clone.HpMax;
            clone.Mp = clone.MpMax;
            clone.Bp = clone.BpMax;

            string retMap = IsDaiHoiMap(ch.MapId) ? "tan_vien" : ch.MapId;
            int retX = IsDaiHoiMap(ch.MapId) ? 14 * 32 : ch.X;
            int retY = IsDaiHoiMap(ch.MapId) ? 18 * 32 : ch.Y;

            var match = new DaiHoiMatch
            {
                MatchId = matchId,
                PlayerUid = ch.Uid,
                Bang = bang,
                Clone = clone,
                CloneAtk = foeAtk,
                Skills = skills,
                StartedAtMs = nowMs,
                EndsAtMs = nowMs + 90_000L,
                LastCloneAttackMs = nowMs + 700,
                ResolvedFlag = 0,
                ReturnMap = retMap,
                ReturnX = retX,
                ReturnY = retY
            };

            _dhSignups[ch.Uid] = (ch.Name, bang, nowMs);
            _dhMatches[ch.Uid] = match;

            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Bp = ch.BpMax;
            ch.Sp = ch.SpMax;
            ch.Downed = false;
            ch.Fly = 0;

            MapManager.Gi().JoinMap(ch, DH_ARENA, 1, 14 * 32, 13 * 32, 2, forcePrivateSolo: true);
            if (ch.Zone != null)
            {
                lock (ch.Zone.Monsters) { ch.Zone.Monsters.Clear(); }
            }

            h.SendMessage(Service.Join(clone));
            h.SendMessage(Service.Duel(new
            {
                act = "start",
                id = clone.Uid,
                name = clone.Name,
                damage = 0,
                foeDamage = 0,
                endsAt = match.EndsAtMs,
                tournament = true
            }));
            PushDaiHoiState(ch, nowMs);
            h.PushState("daihoi_start");
            h.SendMessage(Service.Toast($"Đại Hội Tu Tiên khai chiến! Đối thủ: [{foeName}] — Thắng 1 trận hoặc tham gia 2 trận để xong GĐ 21!"));
        }

        private static void ResolveDaiHoiMatch(CharModel ch, DaiHoiMatch match, bool win, string why, bool skipTeleport = false)
        {
            if (System.Threading.Interlocked.Exchange(ref match.ResolvedFlag, 1) != 0) return;
            _dhMatches.TryRemove(match.PlayerUid, out _);
            _dhSignups.TryRemove(match.PlayerUid, out _);

            if (ch == null) return;
            var h = ch.CharacterHandler;

            if (match.Clone != null)
            {
                h.SendMessage(Service.Leave(match.Clone.Uid));
                h.SendMessage(Service.Duel(new
                {
                    act = "end",
                    id = match.Clone.Uid,
                    name = match.Clone.Name,
                    win,
                    why
                }));
            }

            bool wasDowned = ch.Downed;
            ch.Downed = false;
            ch.DownedUntilMs = 0;
            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Bp = ch.BpMax;
            ch.Sp = ch.SpMax;

            int newJoinCount = 0;
            int ptsGain = win ? 10 : (why == "left" ? 0 : 3);
            int stonesGain = win ? 100 * DatabaseManager.Manager.gI().StoneUp : 0;

            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                // Ghi nhận tham gia Đại Hội Tu Tiên (thắng 1 trận HOẶC tham gia 2 trận không cần thắng đều đạt GĐ 21!)
                if (why != "left" || match.PlayerDamage > 0 || match.CloneDamage > 0)
                {
                    newJoinCount = Math.Max(0, flags.Value<int?>("dai_hoi_tham_gia") ?? 0) + 1;
                    flags["dai_hoi_tham_gia"] = newJoinCount;
                }
                else
                {
                    newJoinCount = Math.Max(0, flags.Value<int?>("dai_hoi_tham_gia") ?? 0);
                }

                if (win)
                {
                    flags["dai_hoi_thang"] = true;
                    ch.Stones += stonesGain;
                    QuestHandler.TryCompleteAutoSeedQuest(ch, "dai_hoi");
                }
                if (ptsGain > 0)
                {
                    flags[DH_FLAG] = Math.Max(0, flags.Value<int?>(DH_FLAG) ?? 0) + ptsGain;
                }

                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            DatabaseManager.Player.CharacterDB.Update(ch);

            if (!skipTeleport && IsDaiHoiMap(ch.MapId))
            {
                MapManager.Gi().JoinMap(ch, match.ReturnMap, 1, match.ReturnX, match.ReturnY, 0);
            }
            if (wasDowned)
            {
                h.SendMessage(Service.Revived(ch.X, ch.Y, ch.Hp, ch.Mp, ch.Bp, ch.MapEpoch));
            }

            PushDaiHoiState(ch, ServerUtils.CurrentTimeMillis());
            h.PushState(win ? "daihoi_win" : "daihoi_lose");

            if (win)
            {
                h.SendMessage(Service.Toast($"Đại Hội Tu Tiên: Chiến thắng [{match.Clone?.Name}]! (+{ptsGain} Điểm Đại Hội, +{stonesGain} Linh Thạch)"));
            }
            else if (why == "left" && match.PlayerDamage == 0 && match.CloneDamage == 0)
            {
                h.SendMessage(Service.Toast("Đã rời Đài Luận Võ sớm (chưa tính lượt tham gia)."));
            }
            else
            {
                h.SendMessage(Service.Toast($"Đại Hội Tu Tiên: Đã hoàn tất trận đấu (tham gia {Math.Min(newJoinCount, 2)}/2 lượt, +{ptsGain} Điểm Đại Hội)."));
            }
        }

        public static bool TryHandleDaiHoiCmd(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == null || !cmd.StartsWith("daihoi.", StringComparison.Ordinal)) return false;
            string act = cmd.Substring(7);

            if (act == "doi")
            {
                string itemId = args?.Value<string>("id") ?? "";
                int qty = Math.Clamp(args?.Value<int?>("n") ?? 1, 1, 99);
                var entry = DH_SHOP.FirstOrDefault(x => x.Id == itemId);
                if (entry == null)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "không có món ấy ở quầy"));
                    return true;
                }
                int cost = entry.Cost * qty;
                int cur = GetDaiHoiPoints(ch);
                if (cur < cost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: $"cần {cost} Điểm Đại Hội (đang có {cur})"));
                    return true;
                }

                SetDaiHoiPoints(ch, cur - cost);
                AddBagItem(ch, entry.Id, qty, entry.Bound);
                ch.Dirty = true;
                ch.CharacterHandler.PushState("daihoi_doi");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                    toast: $"Đã đổi x{qty} {entry.Id} (-{cost} Điểm Đại Hội)!",
                    extra: new Dictionary<string, object> { ["diem"] = GetDaiHoiPoints(ch) }));
                return true;
            }

            // Các lệnh khác cũng có thể gọi qua cmd `daihoi.*`
            HandleDaiHoiOp(ch, new JObject { ["act"] = act });
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
            return true;
        }

        /// <summary>
        /// Xử lý gói tin top-level `op: "daihoi"` gửi trực tiếp từ Gateway (`act`: xem, ghi_danh/ghiDanh, huy, vao, roi, xemTran).
        /// </summary>
        public static void HandleDaiHoiOp(CharModel ch, JObject msg)
        {
            string act = msg?.Value<string>("act") ?? "xem";
            long now = ServerUtils.CurrentTimeMillis();
            var realm = Cache.Gi().GetRealm(ch.RealmId);
            string bang = realm != null && realm.Index >= 13 ? "truc_co" : "luyen_khi";

            switch (act)
            {
                case "ghi_danh":
                case "ghiDanh":
                case "vao":
                    StartDaiHoiDuel(ch, bang, now);
                    break;

                case "huy":
                    _dhSignups.TryRemove(ch.Uid, out _);
                    PushDaiHoiState(ch, now);
                    break;

                case "xemTran":
                case "xem_tran":
                    if (!IsDaiHoiMap(ch.MapId)) _dhReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                    MapManager.Gi().JoinMap(ch, DH_ARENA, 1);
                    PushDaiHoiState(ch, now);
                    break;

                case "roi":
                    {
                        if (IsPlayerInDaiHoiMatch(ch.Uid))
                        {
                            OnLeaveOrDisconnect(ch);
                        }
                        string backMap = "tan_vien";
                        int bx = 14 * 32, by = 18 * 32;
                        if (_dhReturn.TryRemove(ch.Uid, out var rp) && !IsDaiHoiMap(rp.mapId))
                        {
                            backMap = rp.mapId;
                            bx = (int)rp.x;
                            by = (int)rp.y;
                        }
                        if (IsDaiHoiMap(ch.MapId))
                            MapManager.Gi().JoinMap(ch, backMap, 1, bx, by, 0);
                        PushDaiHoiState(ch, now);
                        break;
                    }

                case "xem":
                default:
                    PushDaiHoiState(ch, now);
                    break;
            }
        }

        private static void PushDaiHoiState(CharModel ch, long now)
        {
            bool inMatch = _dhMatches.TryGetValue(ch.Uid, out var activeMatch) && !activeMatch.Finished;
            bool signed = inMatch || _dhSignups.ContainsKey(ch.Uid);
            var realm = Cache.Gi().GetRealm(ch.RealmId);
            string myBang = realm != null && realm.Index >= 13 ? "truc_co" : "luyen_khi";
            int lkCount = Math.Max(1, _dhSignups.Values.Count(x => x.bang == "luyen_khi"));
            int tcCount = _dhSignups.Values.Count(x => x.bang == "truc_co");

            ch.CharacterHandler.SendMessage(new Message("daihoi", new
            {
                act = "st",
                serverNow = now,
                lich = new
                {
                    id = "dh_live",
                    giaiDoan = inMatch ? "DANG_DAU" : "DANG_KY",
                    moDangKyLuc = now - 60_000,
                    moPhongChoLuc = now + 600_000,
                    batDauLuc = now + 660_000,
                    ketThucLuc = now + 1800_000
                },
                toiDa = 256,
                toiDaBang = new { luyen_khi = 256, truc_co = 384 },
                tangToiThieu = 7,
                tangToiDa = 13,
                bang = myBang,
                tenBang = myBang == "truc_co" ? "Trúc Cơ" : "Luyện Khí",
                daGhiDanh = signed,
                trongDai = IsDaiHoiMap(ch.MapId),
                dangDau = inMatch,
                doiThu = inMatch ? activeMatch.Clone?.Name : null,
                trangThai = inMatch ? "DANG_DAU" : (signed ? "CHO_DAU" : ""),
                thangMayVong = 0,
                soNguoi = lkCount + tcCount,
                soNguoiBang = new { luyen_khi = lkCount, truc_co = tcCount },
                diem = GetDaiHoiPoints(ch)
            }));
        }

        private static bool IsDaiHoiMap(string mapId) =>
            string.Equals(mapId, DH_LOBBY, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, DH_ARENA, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, "dai_hoi_doi", StringComparison.OrdinalIgnoreCase);

        private static int GetDaiHoiPoints(CharModel ch)
        {
            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                return Math.Max(0, flags.Value<int?>(DH_FLAG) ?? 0);
            }
        }

        private static void SetDaiHoiPoints(CharModel ch, int val)
        {
            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                flags[DH_FLAG] = Math.Max(0, val);
            }
        }

        private static void AddBagItem(CharModel ch, string itemId, int qty, bool bound = false)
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

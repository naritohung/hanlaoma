using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Data;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Nhiệm vụ Giai đoạn 22 — Thỉnh Giáo Đại Phu trên Sân Đấu (`san_dau_vip`):
    /// - Bước vào võ đài riêng (private solo zone), đánh trực tiếp với Đại Phu dùng Lục Độc Châm & pháp thuật.
    /// - Đại Phu được thiết lập LUÔN YẾU HƠN nhân vật chính (tính động theo chỉ số thực tế của nhân vật:
    ///   ~62% Khí Huyết, ~30% Giáp, ~42% Công) để trận đấu kịch tính nhưng nhân vật chính luôn chiếm ưu thế và thắng được.
    /// - Thắng trận → bật cờ `thang_dai_phu` & `dai_phu_dau_xong`, tự động chuyển sang Giai đoạn 23 nếu đã đạt Luyện Khí Tầng 10.
    /// </summary>
    public static class DaiPhuDuelHandler
    {
        public const string MAP_SAN_DAU = "san_dau_vip";
        private const int TILE = 32;
        private const int SPAWN_LEFT_X = 14 * TILE;
        private const int SPAWN_RIGHT_X = 24 * TILE;
        private const int SPAWN_Y = 15 * TILE;
        private const long TRAN_KEO_DAI_MS = 90_000L;

        private static readonly string[] DaiPhuSkillIds = { "phong_nhan", "dia_thich", "hoa_cau" };

        private sealed class DaiPhuMatch
        {
            public long MatchId;
            public string PlayerUid;
            public CharModel Clone;
            public int CloneAtk;
            public List<SkillTemplate> Skills = new();
            public Dictionary<string, long> SkillReadyAtMs = new(StringComparer.OrdinalIgnoreCase);
            public int NextSkillCursor;
            public long EndsAtMs;
            public long LastCloneAttackMs;
            public int CloneAttackCount;
            public int PlayerDamage;
            public int CloneDamage;
            public int ResolvedFlag;
            public bool Finished => Volatile.Read(ref ResolvedFlag) != 0;
            public string ReturnMap;
            public int ReturnX;
            public int ReturnY;
        }

        private static readonly ConcurrentDictionary<string, DaiPhuMatch> _matches = new();
        private static long _nextMatchId;

        public static bool IsSanDauMap(string mapId) =>
            string.Equals(mapId, MAP_SAN_DAU, StringComparison.OrdinalIgnoreCase);

        public static bool IsPlayerInMatch(string uid) =>
            !string.IsNullOrEmpty(uid) && _matches.TryGetValue(uid, out var m) && !m.Finished;

        public static void HandleStartBattle(CharModel ch, int rid)
        {
            if (ch == null) return;
            var h = ch.CharacterHandler;
            bool isAdmin = ch.Player?.IsAdmin == true;

            if (!isAdmin && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, "luyen_khi_10"))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Cần đạt Luyện Khí Tầng 10 mới có thể thỉnh giáo Đại Phu."));
                return;
            }
            if (ch.Downed || ch.Hp <= 0)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Đang trọng thương, chưa thể lên Sân Đấu."));
                return;
            }
            if (IsPlayerInMatch(ch.Uid)
                || ChienBangHandler.IsPlayerInMatch(ch.Uid)
                || TournamentHandler.IsPlayerInDaiHoiMatch(ch.Uid)
                || TamKiepHandler.IsTamCanhMap(ch.MapId)
                || DuelManager.Gi().IsInDuel(ch.Uid))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu đang ở trong một trận đấu khác."));
                return;
            }

            long nowMs = ServerUtils.CurrentTimeMillis();
            long matchId = Interlocked.Increment(ref _nextMatchId);

            // Tính chỉ số thực tế của nhân vật chính để đảm bảo Đại Phu LUÔN YẾU HƠN nhân vật chính!
            ch.RecalculateStats(refill: false);
            int playerHpMax = Math.Max(200, ch.HpMax);
            int playerBpMax = Math.Max(0, ch.BpMax);
            int playerAtk = Math.Max(20, ch.GetAttackPower());

            int daiPhuHpMax = Math.Max(100, (int)Math.Round(playerHpMax * 0.62));
            int daiPhuBpMax = Math.Max(0, (int)Math.Round(playerBpMax * 0.30));
            int daiPhuAtk = Math.Max(6, (int)Math.Round(playerAtk * 0.42));

            var skills = new List<SkillTemplate>();
            var cache = Cache.Gi();
            foreach (var sid in DaiPhuSkillIds)
            {
                if (cache.Skills.TryGetValue(sid, out var tpl))
                    skills.Add(tpl);
            }

            var cloneApp = new JObject
            {
                ["name"] = "Đại Phu",
                ["gender"] = "male",
                ["hair"] = "dai_phu_toc",
                ["hairColor"] = "bach",
                ["beard"] = "dai_phu_rau",
                ["outfit"] = "bach_y",
                ["eyeColor"] = "brown",
                ["shoes"] = "cloth",
                ["accessory"] = "jade",
                ["hat"] = "none",
                ["bag"] = "pouch",
                ["skin"] = "light",
                ["aura"] = "none",
                ["weapon"] = "luc_doc_cham"
            };
            var cloneSave = new JObject
            {
                ["equipment"] = new JObject
                {
                    ["vu_khi"] = "luc_doc_cham",
                    ["ao"] = "bach_y",
                    ["giap"] = "giap_moc_tam",
                    ["phap_boi"] = "ngung_than_boi",
                    ["giay"] = "giay_van_bo"
                },
                ["bag"] = new JObject
                {
                    ["bi_tich_phong_nhan"] = 1,
                    ["bi_tich_dia_thich"] = 1
                }
            };

            var clone = new CharModel
            {
                Uid = $"daiphu_boss_{matchId}",
                Name = "Đại Phu",
                RealmId = "luyen_khi_9",
                Appearance = cloneApp,
                SaveData = cloneSave,
                MapId = MAP_SAN_DAU,
                ZoneId = 1,
                X = SPAWN_RIGHT_X,
                Y = SPAWN_Y,
                Dir = 1,
                State = "idle",
                Fly = 0,
                HpMax = daiPhuHpMax,
                MpMax = 150,
                BpMax = daiPhuBpMax,
                Downed = false
            };
            clone.Hp = clone.HpMax;
            clone.Mp = clone.MpMax;
            clone.Bp = clone.BpMax;

            string retMap = IsSanDauMap(ch.MapId) ? "duoc_vien" : ch.MapId;
            int retX = IsSanDauMap(ch.MapId) ? 16 * TILE : ch.X;
            int retY = IsSanDauMap(ch.MapId) ? 14 * TILE : ch.Y;

            var match = new DaiPhuMatch
            {
                MatchId = matchId,
                PlayerUid = ch.Uid,
                Clone = clone,
                CloneAtk = daiPhuAtk,
                Skills = skills,
                EndsAtMs = nowMs + TRAN_KEO_DAI_MS,
                LastCloneAttackMs = nowMs + 800,
                ResolvedFlag = 0,
                ReturnMap = retMap,
                ReturnX = retX,
                ReturnY = retY
            };

            _matches[ch.Uid] = match;

            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Bp = ch.BpMax;
            ch.Sp = ch.SpMax;
            ch.Downed = false;
            ch.Fly = 0;

            MapManager.Gi().JoinMap(ch, MAP_SAN_DAU, 1, SPAWN_LEFT_X, SPAWN_Y, 2, forcePrivateSolo: true);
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
            h.PushState("daiphu_start");
            h.SendMessage(Service.Ack(rid, true, toast: "Đã bước vào Sân Đấu! Đánh bại Đại Phu trong 90 giây để vượt Giai đoạn 22!"));
            h.SendMessage(Service.Chat(ch.Uid, "Đại Phu",
                "Lục Độc Châm đã ra tay — cứ xem lão phu là kẻ địch mà đánh, đừng nương tay!"));
        }

        public static object GetCloneSnap(Zone zone)
        {
            if (zone == null || !IsSanDauMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return null;
            if (!_matches.TryGetValue(zone.OwnerUid, out var match) || match.Finished || match.Clone == null) return null;
            return match.Clone.ToSnapObject();
        }

        public static CharModel GetActiveCloneFor(CharModel ch)
        {
            if (ch == null || !IsSanDauMap(ch.MapId)) return null;
            if (!_matches.TryGetValue(ch.Uid, out var match) || match.Finished || match.Clone == null) return null;
            return match.Clone.Downed ? null : match.Clone;
        }

        public static bool ApplyDamageToClone(CharModel attacker, int dmg)
        {
            if (attacker == null || !IsSanDauMap(attacker.MapId)) return false;
            if (!_matches.TryGetValue(attacker.Uid, out var match) || match.Finished || match.Clone == null) return false;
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
                ResolveMatch(attacker, match, win: true, "downed");
            }
            return true;
        }

        public static void OnLeaveZone(CharModel ch, Zone leftZone)
        {
            if (ch == null || leftZone == null || !IsSanDauMap(leftZone.Map.Id)) return;
            OnLeaveOrDisconnect(ch);
        }

        public static void OnLeaveOrDisconnect(CharModel ch)
        {
            if (ch == null) return;
            if (_matches.TryGetValue(ch.Uid, out var match) && !match.Finished)
            {
                ResolveMatch(ch, match, win: false, "left", skipTeleport: true);
            }
        }

        public static void TickZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || !IsSanDauMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return;
            if (!_matches.TryGetValue(zone.OwnerUid, out var match) || match.Finished) return;

            var ch = zone.Characters.Values.FirstOrDefault(c => c.Uid == match.PlayerUid);
            if (ch == null)
            {
                ResolveMatch(ClientManager.Gi().GetCharacter(match.PlayerUid), match, win: false, "left", skipTeleport: true);
                return;
            }

            var clone = match.Clone;
            if (clone == null) return;

            double dx = ch.X - clone.X;
            double dy = ch.Y - clone.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            clone.Dir = Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy < 0 ? 3 : 0);

            // Đại Phu giữ khoảng cách tầm trung ~125px để phóng Lục Độc Châm & pháp thuật
            if (dist > 165)
            {
                double step = Math.Min(dist - 125, 96.0 * dtSec);
                clone.X = Math.Clamp(clone.X + (int)Math.Round(dx / dist * step), 6 * TILE, 33 * TILE);
                clone.Y = Math.Clamp(clone.Y + (int)Math.Round(dy / dist * step), 8 * TILE, 21 * TILE);
                clone.State = "walk";
            }
            else if (dist < 64 && dist > 1)
            {
                double step = Math.Min(64 - dist, 72.0 * dtSec);
                clone.X = Math.Clamp(clone.X - (int)Math.Round(dx / dist * step), 6 * TILE, 33 * TILE);
                clone.Y = Math.Clamp(clone.Y - (int)Math.Round(dy / dist * step), 8 * TILE, 21 * TILE);
                clone.State = "walk";
            }
            else
            {
                clone.State = "idle";
            }

            if (dist <= 270 && nowMs - match.LastCloneAttackMs >= 1550)
            {
                match.LastCloneAttackMs = nowMs;
                match.CloneAttackCount++;
                clone.State = "attack";

                SkillTemplate picked = null;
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
                if (picked != null)
                {
                    match.SkillReadyAtMs[picked.Id] = nowMs + 3400;
                    dmg = (int)Math.Round(match.CloneAtk * (1.05 + ServerUtils.RandomDouble() * 0.12));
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
                    dmg = (int)Math.Round(match.CloneAtk * (0.90 + ServerUtils.RandomDouble() * 0.14));
                    ch.CharacterHandler.SendMessage(Service.Act(new { id = clone.Uid, k = "swing", dir = clone.Dir }));
                }

                dmg = Math.Max(4, dmg);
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
                ResolveMatch(ch, match, win: false, "downed");
                return;
            }
            if (nowMs >= match.EndsAtMs)
            {
                double myPct = ch.HpMax > 0 ? (double)ch.Hp / ch.HpMax : 0;
                double foePct = clone.HpMax > 0 ? (double)clone.Hp / clone.HpMax : 0;
                bool winByTimeout = myPct >= foePct;
                ResolveMatch(ch, match, win: winByTimeout, "timeout");
            }
        }

        private static void ResolveMatch(CharModel ch, DaiPhuMatch match, bool win, string why, bool skipTeleport = false)
        {
            if (Interlocked.Exchange(ref match.ResolvedFlag, 1) != 0) return;
            _matches.TryRemove(match.PlayerUid, out _);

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

            if (win)
            {
                lock (ch.InventoryLock)
                {
                    var fl = ItemHandler.EnsureObj(ch.SaveData, "flags");
                    if ((ch.SaveData.Value<int?>("stage") ?? 0) == 22 || fl.Value<bool?>("thang_dai_phu") != true)
                    {
                        fl["thang_dai_phu"] = true;
                        fl["dai_phu_dau_xong"] = true;
                    }
                    ch.Stones += 80 * DatabaseManager.Manager.gI().StoneUp;
                    ch.Exp += 120 * DatabaseManager.Manager.gI().ExpUp;
                    QuestHandler.TryAutoAdvance(ch);
                    ch.Dirty = true;
                }
            }

            CharacterDB.Update(ch);

            if (!skipTeleport && IsSanDauMap(ch.MapId))
            {
                MapManager.Gi().JoinMap(ch, match.ReturnMap, 1, match.ReturnX, match.ReturnY, 0);
            }
            if (wasDowned)
            {
                h.SendMessage(Service.Revived(ch.X, ch.Y, ch.Hp, ch.Mp, ch.Bp, ch.MapEpoch));
            }

            h.PushState(win ? "daiphu_win" : "daiphu_lose");

            if (win)
            {
                h.SendMessage(Service.Toast("Chúc mừng! Ngươi đã đánh bại Đại Phu trên Sân Đấu (+80 Linh Thạch)!"));
                h.SendMessage(Service.Chat(ch.Uid, "Đại Phu",
                    "Khá lắm! Đạo tâm vững vàng, chiêu thức gọn gàng — lão phu nhận thua!"));
            }
            else
            {
                string whyTxt = why == "left" ? "Đã rời Sân Đấu trước khi phân thắng bại." : "Chưa thắng được Đại Phu — hãy hồi sức rồi xin chỉ giáo lại!";
                h.SendMessage(Service.Toast(whyTxt));
            }
        }
    }
}

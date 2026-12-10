using System;
using System.Collections.Concurrent;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Hệ thống Phá Quan Tâm Kiếp tại Tâm Cảnh (`tam_canh`, private 1v1 solo instance):
    /// - Phân thân Tâm Ma ("Bóng Quỷ Diện") là bản sao 100% ngoại hình, y phục, vũ khí, cánh, hào quang & chỉ số của chính nhân vật!
    /// - GĐ 35: Phá Quan Trúc Cơ Trung Kỳ (`truc_co_1` -> `truc_co_2`)
    /// - GĐ 38: Phá Quan Trúc Cơ Hậu Kỳ (`truc_co_2` -> `truc_co_3`, kèm 10 Bảo Mệnh Phù = 100%, không phù = 70%)
    /// - GĐ 41: Phá Quan Kết Đan (`truc_co_3` / `gia_dan` -> thắng Tâm Ma rồi gieo: thành công lên `ket_dan_1`,
    ///   hỏng ở `truc_co_3` thì rơi vào `gia_dan` Giả Đan; thua Tâm Ma thì giữ nguyên đan & Linh Chi, chờ 30 phút).
    /// </summary>
    public static class TamKiepHandler
    {
        public const string MAP_TAM = "tam_canh";
        private const int TILE = 32;
        private const long COUNTDOWN_MS = 8_000L;
        private const long MATCH_LIMIT_MS = 90_000L;
        private const long LOSE_COOLDOWN_MS = 1_800_000L; // 30 phút

        private sealed class TrialSession
        {
            public string Uid;
            public string Tier; // "trung" | "hau" | "ket"
            public bool UsePhu;
            public CharModel Clone;
            public int CloneAtk;
            public System.Collections.Generic.List<Model.Data.SkillTemplate> CopiedSkills = new();
            public System.Collections.Generic.Dictionary<string, long> SkillReadyAtMs = new(StringComparer.OrdinalIgnoreCase);
            public int NextSkillCursor;
            public long LastCloneAttackMs;
            public int CloneAttackCount;
            public int PlayerDamage;
            public int CloneDamage;
            public long EnteredAtMs;
            public long FightStartAtMs;
            public long EndsAtMs;
            public bool FightStarted;
            public bool Finished;
            public string ReturnMap;
            public int ReturnX;
            public int ReturnY;
        }

        private static readonly ConcurrentDictionary<string, TrialSession> _trials = new();

        public static bool IsTamCanhMap(string mapId) =>
            string.Equals(mapId, MAP_TAM, StringComparison.OrdinalIgnoreCase);

        public static void HandleStartTamKiep(CharModel ch, int rid, JObject args)
        {
            var h = ch.CharacterHandler;
            long now = ServerUtils.CurrentTimeMillis();
            bool usePhu = args?.Value<bool?>("phu") == true;
            bool isAdmin = ch.Player?.IsAdmin == true;

            string realmId = ch.RealmId ?? "";
            string tier = realmId switch
            {
                "truc_co_1" => "trung",
                "truc_co_2" => "hau",
                "truc_co_3" or "gia_dan" => "ket",
                _ => null
            };

            if (tier == null)
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_can_tam_kiep",
                    toast: "Cảnh giới hiện tại không cần độ Tâm Kiếp."));
                return;
            }

            var curRealm = Cache.Gi().GetRealm(realmId);
            if (!isAdmin && ch.Exp < curRealm.ExpMax)
            {
                h.SendMessage(Service.Ack(rid, false, why: "chua_du_dao_hanh",
                    toast: $"Cần đầy Đạo Hạnh ({curRealm.ExpMax}) mới có thể vào Tâm Kiếp."));
                return;
            }

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            string loseFlag = tier == "ket" ? "tam_kiep_ket_dan_thua" : tier == "hau" ? "tam_kiep_hau_ky_thua" : "";
            if (!isAdmin && !string.IsNullOrEmpty(loseFlag))
            {
                long lastLose = flags.Value<long?>(loseFlag) ?? 0;
                if (lastLose > 0 && now < lastLose + LOSE_COOLDOWN_MS)
                {
                    int mins = Math.Max(1, (int)Math.Ceiling((lastLose + LOSE_COOLDOWN_MS - now) / 60_000.0));
                    h.SendMessage(Service.Ack(rid, false, why: "dang_hoi",
                        toast: $"Tâm thần còn chấn động sau lần thua trước — cần chờ thêm {mins} phút."));
                    return;
                }
            }

            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                if (tier == "trung")
                {
                    if (!isAdmin && ItemHandler.GetBagCount(bag, "ngung_nguyen_dan") < 1)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_dan", toast: "Cần có Ngưng Nguyên Đan trong túi."));
                        return;
                    }
                    if (!isAdmin && QuestHandler.GetMaxSkillBreakthroughTier(ch) < 3)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_chieu", toast: "Cần đột phá ít nhất 1 chiêu lên Tầng 3 trước khi độ Tâm Kiếp Trung Kỳ."));
                        return;
                    }
                }
                else if (tier == "hau")
                {
                    if (!isAdmin && ItemHandler.GetBagCount(bag, "dinh_co_dan") < 1)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_dan", toast: "Cần có Định Cơ Đan trong túi."));
                        return;
                    }
                    if (usePhu && !isAdmin && ItemHandler.GetBagCount(bag, "bao_menh_phu") < 10)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_phu", toast: "Cần đủ 10 Bảo Mệnh Phù."));
                        return;
                    }
                }
                else if (tier == "ket")
                {
                    if (!isAdmin && ItemHandler.GetBagCount(bag, "hang_tran_dan") < 1)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_dan", toast: "Cần có Hàng Trần Đan trong túi."));
                        return;
                    }
                    if (!isAdmin && ItemHandler.GetBagCount(bag, "van_nien_linh_chi") < 1)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_linh_chi", toast: "Cần có Vạn Niên Linh Chi trong túi."));
                        return;
                    }
                    if (usePhu && !isAdmin && ItemHandler.GetBagCount(bag, "bao_menh_phu") < 10)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_phu", toast: "Cần đủ 10 Bảo Mệnh Phù."));
                        return;
                    }
                }
            }

            string retMap = IsTamCanhMap(ch.MapId) ? "tan_vien" : ch.MapId;
            int retX = IsTamCanhMap(ch.MapId) ? 14 * TILE : ch.X;
            int retY = IsTamCanhMap(ch.MapId) ? 18 * TILE : ch.Y;

            double scale = tier switch
            {
                "trung" => 0.80,
                "hau" => 0.90,
                _ => 1.00 // Kết Đan: bóng mang trọn sức
            };

            // Tạo phân thân Tâm Ma ("Bóng Quỷ Diện") sao chép 100% ngoại hình, y phục, vũ khí, cánh, hào quang & TOÀN BỘ bộ kỹ năng của chính nhân vật!
            var copiedSkills = CollectPlayerSkills(ch);
            var clone = new CharModel
            {
                Uid = "tam_ma_" + ch.Uid,
                Name = "Bóng Quỷ Diện",
                RealmId = ch.RealmId,
                Appearance = ch.Appearance != null ? (JObject)ch.Appearance.DeepClone() : new JObject(),
                SaveData = (JObject)ch.SaveData.DeepClone(),
                SectId = ch.SectId,
                MapId = MAP_TAM,
                ZoneId = 1,
                X = 16 * TILE,
                Y = 9 * TILE,
                Dir = 1, // quay trái nhìn thẳng vào nhân vật
                State = "idle",
                Fly = ch.Fly,
                HpMax = Math.Max(450, (int)Math.Round(ch.HpMax * 1.25 * scale)),
                MpMax = ch.MpMax,
                BpMax = Math.Max(0, (int)Math.Round(ch.BpMax * 0.45 * scale)),
                Downed = false
            };
            clone.Hp = clone.HpMax;
            clone.Mp = clone.MpMax;
            clone.Bp = clone.BpMax;

            // Cân bằng sát thương Tâm Ma: đau có lực ép nhưng vẫn đánh thắng được, tránh 1-2 chiêu bay màu
            double rawCloneAtk = Math.Max(ch.GetAttackPower() * 0.62, ch.HpMax * 0.048);
            double cappedCloneAtk = Math.Min(rawCloneAtk, Math.Max(42.0, ch.HpMax * 0.068));
            int baseCloneAtk = (int)Math.Round(cappedCloneAtk * scale);

            var trial = new TrialSession
            {
                Uid = ch.Uid,
                Tier = tier,
                UsePhu = usePhu,
                Clone = clone,
                CloneAtk = Math.Max(26, baseCloneAtk),
                CopiedSkills = copiedSkills,
                EnteredAtMs = now,
                FightStartAtMs = now + COUNTDOWN_MS,
                EndsAtMs = now + COUNTDOWN_MS + MATCH_LIMIT_MS,
                FightStarted = false,
                Finished = false,
                ReturnMap = retMap,
                ReturnX = retX,
                ReturnY = retY
            };
            _trials[ch.Uid] = trial;

            // Hồi đầy thể trạng và dịch chuyển vào Tâm Cảnh solo riêng biệt
            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Bp = ch.BpMax;
            ch.Sp = ch.SpMax;
            ch.Downed = false;
            MapManager.Gi().JoinMap(ch, MAP_TAM, 1, 8 * TILE, 9 * TILE, 2);

            if (ch.Zone != null)
            {
                lock (ch.Zone.Monsters) { ch.Zone.Monsters.Clear(); }
            }

            // Gửi gói `join` để client hiển thị Phân Thân Bóng Quỷ Diện y hệt nhân vật + bóng gương đỏ rực!
            h.SendMessage(Service.Join(clone));

            string tierLabel = tier == "ket" ? "Phá Quan Kết Đan" : tier == "hau" ? "Phá Quan Hậu Kỳ" : "Phá Quan Trung Kỳ";
            h.SendMessage(Service.Ack(rid, true,
                toast: $"Bước vào Tâm Cảnh ({tierLabel})! Bóng Quỷ Diện đã sao chép toàn bộ {copiedSkills.Count} tuyệt học của ngươi."));
            h.SendMessage(Service.Chat(ch.Uid, "Tâm Cảnh",
                $"Phân thân Tâm Ma [Bóng Quỷ Diện] đã sao chép {copiedSkills.Count} bộ kỹ năng của ngươi! Sau 8 giây khai chiến — cẩn thận từng chiêu thức của chính mình!"));
        }

        /// <summary>
        /// Cung cấp snapshot của Phân Thân Bóng Quỷ Diện cho `ZoneHandler.BroadcastSnap`.
        /// </summary>
        public static object GetCloneSnap(Zone zone)
        {
            if (zone == null || !IsTamCanhMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return null;
            if (!_trials.TryGetValue(zone.OwnerUid, out var trial) || trial.Finished || trial.Clone == null) return null;
            return trial.Clone.ToSnapObject();
        }

        /// <summary>
        /// Kiểm tra xem nhân vật có đang đấu với Phân Thân Bóng Quỷ Diện trong Tâm Cảnh không, trả về Clone để SkillHandler target.
        /// </summary>
        public static CharModel GetActiveCloneFor(CharModel ch)
        {
            if (ch == null || !IsTamCanhMap(ch.MapId)) return null;
            if (!_trials.TryGetValue(ch.Uid, out var trial) || trial.Finished || !trial.FightStarted || trial.Clone == null) return null;
            return trial.Clone.Downed ? null : trial.Clone;
        }

        /// <summary>
        /// Gây sát thương từ người chơi (đánh thường hoặc skill) lên Phân Thân Bóng Quỷ Diện và cập nhật thanh Duel.
        /// </summary>
        public static bool ApplyDamageToClone(CharModel attacker, int dmg)
        {
            if (attacker == null || !IsTamCanhMap(attacker.MapId)) return false;
            if (!_trials.TryGetValue(attacker.Uid, out var trial) || trial.Finished || !trial.FightStarted || trial.Clone == null) return false;
            var clone = trial.Clone;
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
            {
                clone.Hp = Math.Max(0, clone.Hp - dmg);
            }
            trial.PlayerDamage += dealt;

            var h = attacker.CharacterHandler;
            h.SendMessage(Service.Hit(clone.Uid, dealt, isPlayer: true));
            h.SendMessage(Service.Duel(new
            {
                act = "progress",
                id = clone.Uid,
                name = clone.Name,
                damage = trial.PlayerDamage,
                foeDamage = trial.CloneDamage,
                endsAt = trial.EndsAtMs
            }));

            if (clone.Hp <= 0)
            {
                clone.Downed = true;
                clone.State = "down";
                ResolveWinAndBreakthrough(attacker, trial, ServerUtils.CurrentTimeMillis());
            }
            return true;
        }

        public static void TickZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || !IsTamCanhMap(zone.Map.Id)) return;
            if (string.IsNullOrEmpty(zone.OwnerUid)) return;
            if (!_trials.TryGetValue(zone.OwnerUid, out var trial) || trial.Finished) return;

            var ch = zone.Characters.Values.FirstOrDefault(c => c.Uid == trial.Uid);
            if (ch == null)
            {
                ResolveLose(ClientManager.Gi().GetCharacter(trial.Uid), trial, nowMs, "Đã rời khỏi Tâm Cảnh trước khi độ kiếp xong.");
                return;
            }

            var clone = trial.Clone;
            if (clone == null) return;

            // 1. Sau 8 giây đếm ngược -> Khai chiến ("ĐẤU!")
            if (!trial.FightStarted && nowMs >= trial.FightStartAtMs)
            {
                trial.FightStarted = true;
                trial.LastCloneAttackMs = nowMs;
                ch.CharacterHandler.SendMessage(Service.Duel(new
                {
                    act = "start",
                    id = clone.Uid,
                    name = clone.Name,
                    damage = 0,
                    foeDamage = 0,
                    endsAt = trial.EndsAtMs
                }));
            }

            if (!trial.FightStarted) return;

            // 2. AI Phân Thân Bóng Quỷ Diện di chuyển linh hoạt & thi triển TOÀN BỘ bộ skill đã sao chép từ người chơi!
            double dx = ch.X - clone.X;
            double dy = ch.Y - clone.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            clone.Dir = Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy < 0 ? 3 : 0);

            if (dist > 56)
            {
                double step = Math.Min(dist - 42, 115.0 * dtSec);
                clone.X = Math.Clamp(clone.X + (int)Math.Round(dx / dist * step), 3 * TILE, 21 * TILE);
                clone.Y = Math.Clamp(clone.Y + (int)Math.Round(dy / dist * step), 3 * TILE, 13 * TILE);
                clone.State = "walk";
            }
            else
            {
                clone.State = "idle";
            }

            if (dist <= 260 && nowMs - trial.LastCloneAttackMs >= 1180)
            {
                // Tìm kỹ năng đã hồi chiêu trong toàn bộ bộ skill copy của người chơi
                Model.Data.SkillTemplate pickedSkill = PickReadyCopiedSkill(trial, dist, nowMs);
                bool useSpell = pickedSkill != null && (dist > 115 || (trial.CloneAttackCount % 3) != 2);

                if (useSpell || dist <= 135)
                {
                    trial.LastCloneAttackMs = nowMs;
                    trial.CloneAttackCount++;
                    clone.State = "attack";

                    int dmg;
                    if (useSpell)
                    {
                        long cdMs = (long)Math.Clamp(pickedSkill.Cd * 850.0, 2200.0, 7500.0);
                        trial.SkillReadyAtMs[pickedSkill.Id] = nowMs + cdMs;
                        double skMul = Math.Clamp(pickedSkill.Power > 0 ? pickedSkill.Power : 1.20, 1.05, 1.38);
                        dmg = (int)Math.Round(trial.CloneAtk * skMul * (0.94 + ServerUtils.RandomDouble() * 0.14));
                        if (ServerUtils.RandomNumber(0, 100) < 12)
                            dmg = (int)Math.Round(dmg * 1.25);

                        ch.CharacterHandler.SendMessage(Service.Act(new
                        {
                            id = clone.Uid,
                            k = "spell",
                            s = pickedSkill.Id,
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
                        dmg = (int)Math.Round(trial.CloneAtk * (0.94 + ServerUtils.RandomDouble() * 0.12));
                        if (ServerUtils.RandomNumber(0, 100) < 10)
                            dmg = (int)Math.Round(dmg * 1.22);
                        ch.CharacterHandler.SendMessage(Service.Act(new { id = clone.Uid, k = "swing", dir = clone.Dir }));
                    }

                    dmg = Math.Max(12, dmg);
                    trial.CloneDamage += dmg;
                    ch.CharacterHandler.TakeDamage(dmg, clone.Uid);
                    ch.CharacterHandler.SendMessage(Service.Duel(new
                    {
                        act = "progress",
                        id = clone.Uid,
                        name = clone.Name,
                        damage = trial.PlayerDamage,
                        foeDamage = trial.CloneDamage,
                        endsAt = trial.EndsAtMs
                    }));
                }
            }

            // 3. Kiểm tra THUA (gục) hoặc HẾT 90 GIÂY (so sánh tổng sát thương Duel!)
            if (ch.Downed || ch.Hp <= 0)
            {
                ResolveLose(ch, trial, nowMs, "Phân thân Tâm Ma quá mạnh! Ngươi đã bại trận trong Tâm Cảnh.");
                return;
            }
            if (nowMs >= trial.EndsAtMs)
            {
                if (trial.PlayerDamage > trial.CloneDamage)
                    ResolveWinAndBreakthrough(ch, trial, nowMs);
                else
                    ResolveLose(ch, trial, nowMs, "Hết thời gian độ Tâm Kiếp! Đan và Linh Chi vẫn được giữ nguyên.");
            }
        }

        private static void ResolveWinAndBreakthrough(CharModel ch, TrialSession trial, long nowMs)
        {
            if (trial.Finished) return;
            trial.Finished = true;
            _trials.TryRemove(trial.Uid, out _);

            var h = ch.CharacterHandler;
            if (trial.Clone != null)
            {
                h.SendMessage(Service.Leave(trial.Clone.Uid));
                h.SendMessage(Service.Duel(new
                {
                    act = "end",
                    id = trial.Clone.Uid,
                    name = trial.Clone.Name,
                    win = true,
                    why = "downed"
                }));
            }

            MapManager.Gi().JoinMap(ch, trial.ReturnMap, 1, trial.ReturnX, trial.ReturnY, 0);

            bool isAdmin = ch.Player?.IsAdmin == true;
            string resultToast;
            string actTag = "tam_kiep_len";

            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                var cur = Cache.Gi().GetRealm(ch.RealmId);

                if (trial.Tier == "trung")
                {
                    if (!isAdmin)
                        ItemHandler.ConsumeBagItem(ch, "ngung_nguyen_dan", 1, consumeBoundFirst: true);
                    ch.Exp = Math.Max(0, ch.Exp - cur.ExpMax);
                    ch.RealmId = "truc_co_2";
                    ch.SaveData["lenCanhLuc"] = nowMs;
                    flags.Remove("thang_tam_kiep");
                    ch.RecalculateStats(refill: true);
                    resultToast = "Thắng Tâm Kiếp! Đột phá thành công lên Trúc Cơ Trung Kỳ!";
                }
                else if (trial.Tier == "hau")
                {
                    if (!isAdmin)
                    {
                        ItemHandler.ConsumeBagItem(ch, "dinh_co_dan", 1, consumeBoundFirst: true);
                        if (trial.UsePhu) ItemHandler.ConsumeBagItem(ch, "bao_menh_phu", 10, consumeBoundFirst: true);
                    }
                    int chance = trial.UsePhu ? 100 : 70;
                    bool ok = isAdmin || ServerUtils.RandomNumber(0, 100) < chance;
                    flags.Remove("thang_tam_kiep_hau_ky");
                    if (ok)
                    {
                        ch.Exp = Math.Max(0, ch.Exp - cur.ExpMax);
                        ch.RealmId = "truc_co_3";
                        ch.SaveData["lenCanhLuc"] = nowMs;
                        ch.RecalculateStats(refill: true);
                        resultToast = "Thắng Tâm Kiếp & gieo phá quan thành công lên Trúc Cơ Hậu Kỳ!";
                    }
                    else
                    {
                        actTag = "tam_kiep_hong";
                        resultToast = "Thắng Tâm Kiếp nhưng gieo phá quan Hậu Kỳ thất bại — Định Cơ Đan đã tan!";
                    }
                }
                else // Kết Đan (truc_co_3 / gia_dan -> ket_dan_1 hoặc rơi xuống gia_dan)
                {
                    bool fromGiaDan = string.Equals(ch.RealmId, "gia_dan", StringComparison.OrdinalIgnoreCase);
                    int failCount = Math.Max(0, flags.Value<int?>("ket_dan_hong") ?? 0);

                    if (!isAdmin)
                    {
                        ItemHandler.ConsumeBagItem(ch, "hang_tran_dan", 1, consumeBoundFirst: true);
                        ItemHandler.ConsumeBagItem(ch, "van_nien_linh_chi", 1, consumeBoundFirst: true);
                        if (trial.UsePhu) ItemHandler.ConsumeBagItem(ch, "bao_menh_phu", 10, consumeBoundFirst: true);
                    }

                    int chance = fromGiaDan
                        ? (trial.UsePhu ? 95 : 70)
                        : (trial.UsePhu ? 80 : 45);
                    chance = Math.Min(98, chance + failCount * 10);

                    flags.Remove("thang_tam_kiep_ket_dan");
                    bool ok = isAdmin || ServerUtils.RandomNumber(0, 100) < chance;
                    if (ok)
                    {
                        ch.Exp = Math.Max(0, ch.Exp - cur.ExpMax);
                        ch.RealmId = "ket_dan_1";
                        ch.SaveData["lenCanhLuc"] = nowMs;
                        ch.RecalculateStats(refill: true);
                        resultToast = "KIM ĐAN ĐẠI THÀNH! Chúc mừng đạo hữu vượt qua phân thân Tâm Ma, đột phá lên Kết Đan Sơ Kỳ!";
                        ClientManager.Gi().SendMessageCharacter(Service.WorldChat("SYSTEM", "Thiên Đạo",
                            $"★ Thiên kiếp tan mây! Đạo hữu {ch.Name} đã đánh bại Tâm Ma, ngưng tụ Kim Đan tiến vào Kết Đan Sơ Kỳ!"));
                    }
                    else
                    {
                        flags["ket_dan_hong"] = failCount + 1;
                        actTag = "ket_dan_gia_dan";
                        if (!fromGiaDan)
                        {
                            ch.RealmId = "gia_dan";
                            ch.SaveData["lenCanhLuc"] = nowMs;
                            ch.RecalculateStats(refill: true);
                            resultToast = "Thắng Tâm Kiếp nhưng ngưng đan chưa thành — rơi vào cảnh giới Giả Đan! Phá lại từ Giả Đan sẽ dễ thành hơn.";
                        }
                        else
                        {
                            ch.RecalculateStats(refill: true);
                            resultToast = "Ngưng đan lần này chưa thành — Hàng Trần Đan & Linh Chi đã tan (+10% tỷ lệ thành công lần sau)!";
                        }
                    }
                }

                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            h.SendMessage(Service.Cs(ch));
            h.PushState("breakthrough", actTag);
            ch.BroadcastVisualUpdate();
            h.SendMessage(Service.Toast(resultToast));
            h.SendMessage(Service.Chat(ch.Uid, "Tâm Kiếp", resultToast));
        }

        private static void ResolveLose(CharModel ch, TrialSession trial, long nowMs, string reason)
        {
            if (trial.Finished) return;
            trial.Finished = true;
            _trials.TryRemove(trial.Uid, out _);
            if (ch == null) return;

            var h = ch.CharacterHandler;
            if (trial.Clone != null)
            {
                h.SendMessage(Service.Leave(trial.Clone.Uid));
                h.SendMessage(Service.Duel(new
                {
                    act = "end",
                    id = trial.Clone.Uid,
                    name = trial.Clone.Name,
                    win = false,
                    why = "downed"
                }));
            }

            if (ch.Player?.IsAdmin != true)
            {
                lock (ch.InventoryLock)
                {
                    var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                    if (trial.Tier == "ket") flags["tam_kiep_ket_dan_thua"] = nowMs;
                    else if (trial.Tier == "hau") flags["tam_kiep_hau_ky_thua"] = nowMs;
                    ch.Dirty = true;
                }
                CharacterDB.Update(ch);
            }

            ch.Downed = false;
            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            if (IsTamCanhMap(ch.MapId))
                MapManager.Gi().JoinMap(ch, trial.ReturnMap, 1, trial.ReturnX, trial.ReturnY, 0);

            h.PushState("tam_kiep_thua");
            h.SendMessage(Service.Toast(reason + " (Giữ nguyên đan & Linh Chi, chờ 30 phút)."));
            h.SendMessage(Service.Chat(ch.Uid, "Tâm Kiếp", reason + " Đan và Linh Chi vẫn còn nguyên trong túi."));
        }

        private static readonly string[] FallbackHighSkills =
        {
            "bich_nguc_giang_dao", "anh_dao_phong_tran", "tieu_canh_kiem_tran",
            "van_kiem_quy_tong", "loi_thuong_quan_dia", "kim_quang_cu_kiem",
            "huyet_nguyet_luan_liem", "cuu_u_hoa_tran", "ngu_loi_thuong_vu",
            "hoa_cau", "phong_nhan", "bang_thau", "dia_thich", "loi_chuong"
        };

        /// <summary>
        /// Sao chép TOÀN BỘ bộ kỹ năng chủ động mà người chơi sở hữu (túi bí tịch, đã Lĩnh Ngộ, thanh chiêu & mảng skills).
        /// </summary>
        private static System.Collections.Generic.List<Model.Data.SkillTemplate> CollectPlayerSkills(CharModel ch)
        {
            var result = new System.Collections.Generic.List<Model.Data.SkillTemplate>();
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bag = ch.SaveData?["bag"] as JObject;
            var flags = ch.SaveData?["flags"] as JObject;
            var linhNgo = flags?["linhNgo"] as JObject;

            bool OwnsBook(string id)
            {
                if (string.IsNullOrEmpty(id)) return false;
                if (bag != null && (bag.Value<int?>(id) ?? 0) > 0) return true;
                if (linhNgo != null && (linhNgo.Value<int?>(id) ?? 0) > 0) return true;
                return false;
            }

            void TryAdd(string skillId)
            {
                if (string.IsNullOrWhiteSpace(skillId) || seen.Contains(skillId)) return;
                if (!Cache.Gi().Skills.TryGetValue(skillId, out var tpl)) return;
                // Loại trừ các chiêu tự buff/thuần phòng ngự không gây sát thương (Power <= 0)
                if (tpl.Power <= 0.05) return;
                seen.Add(tpl.Id);
                result.Add(tpl);
            }

            // 1. Ưu tiên đọc chiêu đang gắn trên thanh chiêu / chiêu đang chọn
            string activeSkill = flags?.Value<string>("phap_thuat_dung");
            TryAdd(activeSkill);
            foreach (var barKey in new[] { "bar", "skillBar", "quickSlots", "slots" })
            {
                if (flags?[barKey] is JArray arr)
                {
                    foreach (var tok in arr) TryAdd(tok?.ToString());
                }
                else if (ch.SaveData?[barKey] is JArray arr2)
                {
                    foreach (var tok in arr2) TryAdd(tok?.ToString());
                }
            }
            if (ch.SaveData?["skills"] is JArray skArr)
            {
                foreach (var tok in skArr) TryAdd(tok?.ToString());
            }

            // 2. Quét toàn bộ bảng kỹ năng — nhân vật có sách trong túi hoặc đã Lĩnh Ngộ đều sao chép hết!
            foreach (var tpl in Cache.Gi().Skills.Values)
            {
                if (tpl.Power <= 0.05) continue;
                string sid = tpl.Id;
                bool learned = OwnsBook("bi_tich_" + sid) || OwnsBook(sid)
                    || (sid == "xich_chan" && OwnsBook("bi_tich_so_xich_chan"))
                    || (sid == "cuu_huyet_kiem_tran" && OwnsBook("bi_tich_cuu_huyet_tran"))
                    || (sid == "kim_thuong_giang_the" && OwnsBook("hoa_kim_thuong"))
                    || ((sid == "ngu_kiem" || sid == "ngu_kiem_thuat") &&
                        (OwnsBook("bi_tich_ngu_kiem_thuat") || OwnsBook("bi_tich_ngu_kiem") || OwnsBook("ngu_kiem")))
                    || (sid == "loi_chuong" && (OwnsBook("bi_tich_loi_chuong") || OwnsBook("bi_tich_loi")));
                if (learned) TryAdd(sid);
            }

            // 3. Nếu nhân vật (hoặc admin) chưa có đủ sách, nạp bộ tuyệt học tương xứng cảnh giới
            if (result.Count < 3)
            {
                foreach (var sid in FallbackHighSkills)
                {
                    TryAdd(sid);
                    if (result.Count >= (ch.Player?.IsAdmin == true ? 10 : 5)) break;
                }
            }

            // Sắp xếp ưu tiên chiêu mạnh xen kẽ để trận chiến kịch tính hơn
            result.Sort((a, b) => b.Power.CompareTo(a.Power));
            return result;
        }

        private static Model.Data.SkillTemplate PickReadyCopiedSkill(TrialSession trial, double dist, long nowMs)
        {
            var list = trial.CopiedSkills;
            if (list == null || list.Count == 0) return null;

            int count = list.Count;
            for (int i = 0; i < count; i++)
            {
                int idx = (trial.NextSkillCursor + i) % count;
                var sk = list[idx];
                if (trial.SkillReadyAtMs.TryGetValue(sk.Id, out var readyAt) && nowMs < readyAt) continue;
                double maxRange = Math.Max(180, Math.Min(300, sk.Range > 0 ? sk.Range + 40 : 220));
                if (dist <= maxRange)
                {
                    trial.NextSkillCursor = (idx + 1) % count;
                    return sk;
                }
            }
            return null;
        }
    }
}

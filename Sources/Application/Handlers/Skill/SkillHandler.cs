using System;
using System.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Skill
{
    /// <summary>
    /// Toàn bộ tính toán chiến đấu, sát thương, chí mạng, hồi chiêu, tầm đánh, phù chú & PvP/Duel phía Server
    /// — đúng chuẩn SkillHandler.cs của KHACHHANGVIP.
    /// </summary>
    public static class SkillHandler
    {
        public static void HandleBasicAttack(CharModel ch, string targetId)
        {
            if (ch == null || ch.Downed || ch.Zone == null) return;
            long now = ServerUtils.CurrentTimeMillis();

            // Anti-attack-speed hack: tối thiểu 380ms giữa 2 đòn đánh thường
            if (now - ch.LastAttackMs < 380)
            {
                if (now - ch.LastAttackMs < 120)
                    AntiCheatDB.Log(ch, "attack_speed_hack", $"dt={now - ch.LastAttackMs}ms on basic attack");
                return;
            }
            ch.LastAttackMs = now;

            ch.Zone.ZoneHandler.BroadcastExcept(ch.Uid, Service.Act(new { id = ch.Uid, k = "swing", dir = ch.Dir }));

            // 0. Ưu tiên kiểm tra đánh Phân Thân Tâm Ma ("Bóng Quỷ Diện") trong Tâm Cảnh
            var tamMaClone = Character.TamKiepHandler.GetActiveCloneFor(ch);
            if (tamMaClone != null && (string.IsNullOrEmpty(targetId) || targetId == tamMaClone.Uid || Character.TamKiepHandler.IsTamCanhMap(ch.MapId)))
            {
                double cDist = Dist(ch.X, ch.Y, tamMaClone.X, tamMaClone.Y);
                if (cDist <= 220)
                {
                    int dmgClone = ComputeDamage(ch, 1.0);
                    Character.TamKiepHandler.ApplyDamageToClone(ch, dmgClone);
                }
                return;
            }

            // 1. Ưu tiên kiểm tra đánh PvP nếu mục tiêu là người chơi (trong Duel hoặc đang Đồ Sát)
            if (!string.IsNullOrEmpty(targetId))
            {
                var foe = ClientManager.Gi().GetCharacter(targetId);
                if (foe != null && foe.Uid != ch.Uid && foe.Zone == ch.Zone && !foe.Downed)
                {
                    if (CanAttackPlayer(ch, foe, now))
                    {
                        double pDist = Dist(ch.X, ch.Y, foe.X, foe.Y);
                        if (pDist <= 210)
                        {
                            int dmg = ComputeDamage(ch, 1.0);
                            ApplyPvpDamage(ch, foe, dmg);
                        }
                    }
                    return;
                }
            }

            // 2. Đánh quái PvE
            MonsterMap mob = !string.IsNullOrEmpty(targetId) ? ch.Zone.MonsterHandler.GetMonster(targetId) : null;
            if (mob == null || mob.Dead)
            {
                mob = ch.Zone.MonsterHandler.FindMonstersInRange(ch.X, ch.Y, 150)
                    .OrderBy(m => DistSq(ch.X, ch.Y, m.X, m.Y))
                    .FirstOrDefault();
            }
            if (mob == null || mob.Dead) return;

            double dist = Dist(ch.X, ch.Y, mob.X, mob.Y);
            if (dist > 220)
            {
                AntiCheatDB.Log(ch, "attack_range_hack", $"Attacked mob `{mob.Id}` from dist={dist:F1}px");
                return;
            }

            int dmgMob = ComputeDamage(ch, 1.0);
            ch.Zone.MonsterHandler.DamageMonster(ch, mob, dmgMob);
        }

        private static bool HasLearnedSkill(CharModel ch, string skillId)
        {
            if (ch == null || string.IsNullOrWhiteSpace(skillId)) return false;
            if (ch.Player?.IsAdmin == true) return true;

            var bag = ch.SaveData?["bag"] as Newtonsoft.Json.Linq.JObject;
            var flags = ch.SaveData?["flags"] as Newtonsoft.Json.Linq.JObject;
            var linhNgo = flags?["linhNgo"] as Newtonsoft.Json.Linq.JObject;

            // Đúng chuẩn client Inventory.owns(): có sách trong túi HOẶC đã Lĩnh Ngộ (flags.linhNgo[book] == 1)
            bool OwnsBook(string id)
            {
                if (string.IsNullOrEmpty(id)) return false;
                if (bag != null && (bag.Value<int?>(id) ?? 0) > 0) return true;
                if (linhNgo != null && (linhNgo.Value<int?>(id) ?? 0) > 0) return true;
                return false;
            }

            if (OwnsBook("bi_tich_" + skillId) || OwnsBook(skillId))
                return true;

            // Các bí tịch có tên vật phẩm / legacyBook khác quy tắc mặc định
            if (skillId == "xich_chan" && OwnsBook("bi_tich_so_xich_chan")) return true;
            if (skillId == "cuu_huyet_kiem_tran" && OwnsBook("bi_tich_cuu_huyet_tran")) return true;
            if (skillId == "kim_thuong_giang_the" && OwnsBook("hoa_kim_thuong")) return true;
            if ((skillId == "ngu_kiem" || skillId == "ngu_kiem_thuat") &&
                (OwnsBook("bi_tich_ngu_kiem_thuat") || OwnsBook("bi_tich_ngu_kiem") || OwnsBook("ngu_kiem")))
                return true;

            // Lôi Chưởng: cho phép nếu đã sở hữu sách / lĩnh ngộ hoặc đã hoàn thành chuỗi nhiệm vụ bí tịch
            if (skillId == "loi_chuong")
            {
                if (OwnsBook("bi_tich_loi_chuong") || OwnsBook("bi_tich_loi")) return true;
                if (flags != null && (flags.Value<bool?>("bi_tich_hoan_thanh") == true || flags.Value<bool?>("bi_tich_done") == true))
                    return true;
            }

            // Kiểm tra danh sách skills đã học (nếu nhân vật lưu mảng skills)
            if (ch.SaveData?["skills"] is Newtonsoft.Json.Linq.JArray skArr)
            {
                foreach (var t in skArr)
                    if (string.Equals(t?.ToString(), skillId, StringComparison.OrdinalIgnoreCase))
                        return true;
            }
            return false;
        }

        public static void HandleCastSkill(CharModel ch, string skillId, string targetId, double? hx, double? hy)
        {
            if (ch == null || ch.Downed || ch.Zone == null || string.IsNullOrWhiteSpace(skillId)) return;
            long now = ServerUtils.CurrentTimeMillis();

            if (!Cache.Gi().Skills.TryGetValue(skillId, out var sk))
            {
                AntiCheatDB.Log(ch, "unknown_skill", $"Tried casting unknown skill `{skillId}`", 2);
                ch.Player?.Session?.SendMessage(Service.SkillRes(skillId, ok: 0, hits: 0));
                return;
            }

            if (!HasLearnedSkill(ch, skillId))
            {
                AntiCheatDB.Log(ch, "unowned_skill", $"Tried casting unlearned skill `{skillId}`", 2);
                ch.Player?.Session?.SendMessage(Service.SkillRes(skillId, ok: 0, hits: 0));
                return;
            }

            int mpCost = Math.Max(0, sk.MpCost);
            long cdMs = Math.Max(500, (long)(sk.Cd * 1000));
            // Tầm trúng đòn bám sát tầm bay hình ảnh của chiêu (chỉ cộng 16px bán kính hitbox quái để không bị trúng khi đạn chưa bay tới!)
            double visualRange = Math.Clamp(sk.Range > 0 ? sk.Range : 120, 72, 460);
            double hitRange = visualRange + 16.0;
            double mult = Math.Clamp(sk.Power, 1.0, 6.0);
            string shape = (sk.Shape ?? "bolt").Trim().ToLowerInvariant();
            bool isDirectional = shape == "bolt" || shape == "line" || shape == "cone" || shape == "single";

            if (ch.SkillCooldowns.TryGetValue(skillId, out var readyAt) && now < readyAt)
            {
                ch.Player?.Session?.SendMessage(Service.SkillRes(skillId, ok: 0, hits: 0));
                return;
            }

            if (ch.Mp < mpCost)
            {
                ch.Player?.Session?.SendMessage(Service.SkillRes(skillId, ok: 0, hits: 0));
                return;
            }

            ch.Mp = Math.Max(0, ch.Mp - mpCost);
            ch.SkillCooldowns[skillId] = now + cdMs;

            // Tự buff / hồi phục nếu là chiêu `self`
            if (shape == "self")
            {
                ch.Zone.ZoneHandler.BroadcastExcept(ch.Uid, Service.Act(new
                {
                    id = ch.Uid,
                    k = "spell",
                    s = skillId,
                    d = ch.Dir,
                    x = ch.X,
                    y = ch.Y,
                    ax = ch.X,
                    ay = ch.Y
                }));
                ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(10, ch.HpMax / 8));
                ch.Player?.Session?.SendMessage(Service.SkillRes(skillId, ok: 1, hits: 1));
                return;
            }

            // Xác định hướng bắn thật của nhân vật (từ vector (hx, hy) hoặc hướng mặt ch.Dir)
            bool hasAimVec = hx.HasValue && hy.HasValue && (hx.Value * hx.Value + hy.Value * hy.Value) > 0.001;
            double ux, uy;
            if (hasAimVec)
            {
                double len = Math.Sqrt(hx.Value * hx.Value + hy.Value * hy.Value);
                ux = hx.Value / len;
                uy = hy.Value / len;
            }
            else
            {
                (ux, uy) = ch.Dir switch
                {
                    1 => (-1.0, 0.0),
                    2 => (1.0, 0.0),
                    3 => (0.0, -1.0),
                    _ => (0.0, 1.0)
                };
            }

            bool InAimPath(double tx, double ty, double minDot)
            {
                double dx = tx - ch.X;
                double dy = ty - ch.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d <= 34.0) return true; // Quái áp sát ngay cạnh người luôn trúng
                if (d > hitRange) return false;
                double dot = (dx * ux + dy * uy) / d;
                return dot >= minDot;
            }

            var hitMobs = new System.Collections.Generic.List<MonsterMap>();
            CharModel hitClone = null;
            CharModel hitFoe = null;
            int aimX = (int)Math.Round(ch.X + ux * visualRange);
            int aimY = (int)Math.Round(ch.Y + uy * visualRange);
            string resolvedTargetId = targetId;

            // 0. Phân Thân Tâm Ma ("Bóng Quỷ Diện") trong Tâm Cảnh
            var tamMaClone = Character.TamKiepHandler.GetActiveCloneFor(ch);
            if (tamMaClone != null && Dist(ch.X, ch.Y, tamMaClone.X, tamMaClone.Y) <= hitRange &&
                (!isDirectional || !hasAimVec || InAimPath(tamMaClone.X, tamMaClone.Y, 0.15)))
            {
                hitClone = tamMaClone;
                aimX = tamMaClone.X;
                aimY = tamMaClone.Y;
                resolvedTargetId = tamMaClone.Uid;
            }

            // 1. PvP Duel / DoSat target
            if (hitClone == null && !string.IsNullOrEmpty(targetId))
            {
                var foe = ClientManager.Gi().GetCharacter(targetId);
                if (foe != null && foe.Uid != ch.Uid && foe.Zone == ch.Zone && !foe.Downed && CanAttackPlayer(ch, foe, now))
                {
                    if (Dist(ch.X, ch.Y, foe.X, foe.Y) <= hitRange && (!isDirectional || !hasAimVec || InAimPath(foe.X, foe.Y, 0.25)))
                    {
                        hitFoe = foe;
                        aimX = foe.X;
                        aimY = foe.Y;
                        resolvedTargetId = foe.Uid;
                    }
                }
            }

            // 2. PvE target(s) — tôn trọng đúng tầm bay & hướng bắn (không trúng ngược sau lưng hoặc vượt quá tầm bay đạn!)
            if (hitClone == null && hitFoe == null && !string.IsNullOrEmpty(targetId))
            {
                var mob = ch.Zone.MonsterHandler.GetMonster(targetId);
                if (mob != null && !mob.Dead && Dist(ch.X, ch.Y, mob.X, mob.Y) <= hitRange &&
                    (!isDirectional || !hasAimVec || InAimPath(mob.X, mob.Y, 0.25)))
                {
                    hitMobs.Add(mob);
                    aimX = (int)Math.Round(mob.X);
                    aimY = (int)Math.Round(mob.Y);
                    resolvedTargetId = mob.Id;
                }
            }
            if (hitClone == null && hitFoe == null && hitMobs.Count == 0)
            {
                var mobs = ch.Zone.MonsterHandler.FindMonstersInRange(ch.X, ch.Y, hitRange);
                double minDot = shape == "bolt" || shape == "line" ? 0.55 : (shape == "cone" ? 0.2 : -1.0);
                int maxTargets = (shape == "single" || shape == "bolt") ? 1 : 6;
                foreach (var mob in mobs
                    .Where(m => !isDirectional || InAimPath(m.X, m.Y, minDot))
                    .OrderBy(m => DistSq(ch.X, ch.Y, m.X, m.Y))
                    .Take(maxTargets))
                {
                    hitMobs.Add(mob);
                }
                if (hitMobs.Count > 0)
                {
                    aimX = (int)Math.Round(hitMobs[0].X);
                    aimY = (int)Math.Round(hitMobs[0].Y);
                    resolvedTargetId = hitMobs[0].Id;
                }
            }

            // Phát hoạt ảnh chuẩn cho người chơi khác: truyền đúng `ax, ay` (tọa độ đích thật) + `d` + `t` (client RemotePlayer đọc n.ax, n.ay!)
            ch.Zone.ZoneHandler.BroadcastExcept(ch.Uid, Service.Act(new
            {
                id = ch.Uid,
                k = "spell",
                s = skillId,
                d = ch.Dir,
                x = ch.X,
                y = ch.Y,
                ax = aimX,
                ay = aimY,
                t = resolvedTargetId
            }));

            int hits = (hitClone != null ? 1 : 0) + (hitFoe != null ? 1 : 0) + hitMobs.Count;

            // Đồng bộ thời điểm trừ máu khớp với lúc đạn bay tới quái đối với chiêu bắn đạn (bolt)
            double impactDist = hitClone != null
                ? Dist(ch.X, ch.Y, hitClone.X, hitClone.Y)
                : (hitFoe != null
                    ? Dist(ch.X, ch.Y, hitFoe.X, hitFoe.Y)
                    : (hitMobs.Count > 0 ? Dist(ch.X, ch.Y, hitMobs[0].X, hitMobs[0].Y) : 0));
            int delayMs = (shape == "bolt" && impactDist > 36)
                ? Math.Clamp((int)Math.Round(impactDist / 260.0 * 1000.0), 70, 340)
                : 0;

            var castZone = ch.Zone;
            void ApplyHits()
            {
                if (ch.Downed || ch.Zone != castZone) return;
                if (hitClone != null && !hitClone.Downed)
                {
                    Character.TamKiepHandler.ApplyDamageToClone(ch, ComputeDamage(ch, mult));
                }
                if (hitFoe != null && !hitFoe.Downed && hitFoe.Zone == castZone)
                {
                    ApplyPvpDamage(ch, hitFoe, ComputeDamage(ch, mult));
                }
                foreach (var mob in hitMobs)
                {
                    if (!mob.Dead && ch.Zone == castZone)
                        castZone.MonsterHandler.DamageMonster(ch, mob, ComputeDamage(ch, mult));
                }
            }

            if (delayMs > 0 && hits > 0)
            {
                System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        await System.Threading.Tasks.Task.Delay(delayMs).ConfigureAwait(false);
                        ApplyHits();
                    }
                    catch { }
                });
            }
            else if (hits > 0)
            {
                ApplyHits();
            }

            ch.Player?.Session?.SendMessage(Service.SkillRes(skillId, ok: 1, hits: hits));
        }

        public static bool UseTalisman(CharModel ch, string itemId, out string error)
        {
            error = null;
            if (ch == null || ch.Zone == null || ch.Downed)
            {
                error = "Không thể dùng phù lúc này.";
                return false;
            }
            if (!Cache.Gi().Talismans.TryGetValue(itemId, out var tal))
            {
                error = "Phù chú không hợp lệ.";
                return false;
            }
            long now = ServerUtils.CurrentTimeMillis();
            if (ch.TalismanCooldowns.TryGetValue(itemId, out var readyAt) && now < readyAt)
            {
                error = "Phù chú đang hồi chiêu.";
                return false;
            }

            ch.TalismanCooldowns[itemId] = now + (long)(Math.Max(2, tal.Cooldown) * 1000);
            if (tal.RestoreMp > 0) ch.Mp = Math.Min(ch.MpMax, ch.Mp + tal.RestoreMp);
            if (tal.Shield > 0)
            {
                ch.ShieldHp = tal.Shield;
                ch.ShieldUntilMs = now + (long)(Math.Max(3, tal.Duration) * 1000);
            }
            if (tal.SpeedMult > 1.0 && tal.Duration > 0)
            {
                ch.SpeedBuffMult = tal.SpeedMult;
                ch.SpeedBuffUntilMs = now + (long)(tal.Duration * 1000);
            }

            ch.Zone.ZoneHandler.Broadcast(Service.Act(new { id = ch.Uid, k = itemId, x = ch.X, y = ch.Y }));
            return true;
        }

        private static int ComputeDamage(CharModel ch, double mult)
        {
            int baseAtk = ch.GetAttackPower();
            // Bonus Linh Căn (+10%)
            if (ch.SaveData["linhCan"] != null && ch.SaveData["linhCan"].Type != Newtonsoft.Json.Linq.JTokenType.Null)
                baseAtk = (int)Math.Round(baseAtk * 1.10);

            double raw = baseAtk * mult;
            // Dao động ±10% + 12% Chí Mạng (x1.5)
            double variance = 0.90 + ServerUtils.RandomDouble() * 0.20;
            bool crit = ServerUtils.RandomNumber(0, 100) < 12;
            int finalDmg = (int)Math.Round(raw * variance * (crit ? 1.5 : 1.0));
            return Math.Max(1, finalDmg);
        }

        private static bool CanAttackPlayer(CharModel attacker, CharModel victim, long now)
        {
            if (DuelManager.Gi().AreInSameDuel(attacker.Uid, victim.Uid)) return true;
            if (attacker.Zone?.Map?.Safe == true) return false;
            return attacker.DoSatUntilMs > now || victim.DoSatUntilMs > now;
        }

        private static void ApplyPvpDamage(CharModel attacker, CharModel victim, int dmg)
        {
            // Kiểm tra hộ thuẫn phù chú trước
            long now = ServerUtils.CurrentTimeMillis();
            if (victim.ShieldHp > 0 && victim.ShieldUntilMs > now)
            {
                int absorb = Math.Min(victim.ShieldHp, dmg);
                victim.ShieldHp -= absorb;
                dmg -= absorb;
            }
            if (dmg > 0)
            {
                DuelManager.Gi().RecordDuelDamage(attacker, victim, dmg);
                victim.CharacterHandler.TakeDamage(dmg, attacker.Uid);
            }
            attacker.Zone?.ZoneHandler.Broadcast(Service.Hit(victim.Uid, dmg, isPlayer: true));
        }

        private static double DistSq(double x1, double y1, double x2, double y2) => (x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2);
        private static double Dist(double x1, double y1, double x2, double y2) => Math.Sqrt(DistSq(x1, y1, x2, y2));
    }
}

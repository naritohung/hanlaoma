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

            // 0. Ưu tiên kiểm tra đánh Phân Thân Tâm Ma ("Bóng Quỷ Diện") hoặc Nhân Bản Chiến Bảng Đài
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
            var cbClone = Character.ChienBangHandler.GetActiveCloneFor(ch);
            if (cbClone != null && (string.IsNullOrEmpty(targetId) || targetId == cbClone.Uid || Character.ChienBangHandler.IsChienBangMap(ch.MapId)))
            {
                double cDist = Dist(ch.X, ch.Y, cbClone.X, cbClone.Y);
                if (cDist <= 220)
                {
                    int dmgClone = ComputeDamage(ch, 1.0);
                    Character.ChienBangHandler.ApplyDamageToClone(ch, dmgClone);
                }
                return;
            }
            var dpClone = Character.DaiPhuDuelHandler.GetActiveCloneFor(ch);
            if (dpClone != null && (string.IsNullOrEmpty(targetId) || targetId == dpClone.Uid || Character.DaiPhuDuelHandler.IsSanDauMap(ch.MapId)))
            {
                double cDist = Dist(ch.X, ch.Y, dpClone.X, dpClone.Y);
                if (cDist <= 220)
                {
                    int dmgClone = ComputeDamage(ch, 1.0);
                    Character.DaiPhuDuelHandler.ApplyDamageToClone(ch, dmgClone);
                }
                return;
            }
            var dhClone = Character.TournamentHandler.GetActiveCloneFor(ch);
            if (dhClone != null && (string.IsNullOrEmpty(targetId) || targetId == dhClone.Uid || Character.TournamentHandler.IsDaiHoiArenaMap(ch.MapId)))
            {
                double cDist = Dist(ch.X, ch.Y, dhClone.X, dhClone.Y);
                if (cDist <= 220)
                {
                    int dmgClone = ComputeDamage(ch, 1.0);
                    Character.TournamentHandler.ApplyDamageToClone(ch, dmgClone);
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

            // 0. Phân Thân Tâm Ma / Nhân Bản Chiến Bảng / Đại Phu Sân Đấu / Thí Sinh Đại Hội Tu Tiên
            var tamMaClone = Character.TamKiepHandler.GetActiveCloneFor(ch);
            var cbSkillClone = tamMaClone == null ? Character.ChienBangHandler.GetActiveCloneFor(ch) : null;
            var dpSkillClone = (tamMaClone == null && cbSkillClone == null) ? Character.DaiPhuDuelHandler.GetActiveCloneFor(ch) : null;
            var dhSkillClone = (tamMaClone == null && cbSkillClone == null && dpSkillClone == null) ? Character.TournamentHandler.GetActiveCloneFor(ch) : null;
            var activeClone = tamMaClone ?? cbSkillClone ?? dpSkillClone ?? dhSkillClone;
            int cloneKind = tamMaClone != null ? 0 : cbSkillClone != null ? 1 : dpSkillClone != null ? 2 : dhSkillClone != null ? 3 : -1;
            if (activeClone != null && Dist(ch.X, ch.Y, activeClone.X, activeClone.Y) <= hitRange &&
                (!isDirectional || !hasAimVec || InAimPath(activeClone.X, activeClone.Y, 0.15)))
            {
                hitClone = activeClone;
                aimX = activeClone.X;
                aimY = activeClone.Y;
                resolvedTargetId = activeClone.Uid;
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
            string casterDao = Character.FeatureHandler.DetectCurrentDao(ch);
            double skillDaoMul = casterDao switch
            {
                "chinh" => 1.10, // Kiếm Tâm: sát thương chiêu +10%
                "doc"   => 1.05, // Hủ Kim: sát thương chiêu độc +5%
                "hop"   => 1.05, // Mị Tâm: sát thương chiêu mê hoặc +5%
                _       => 1.00
            };
            void ApplySkillLifesteal(int dealtDmg, bool isPvp)
            {
                if (dealtDmg <= 0 || ch.Downed) return;
                double ls = casterDao switch
                {
                    "huyet" => 0.08,                  // Huyết Ma: hút 8% sát thương chiêu thành Khí Huyết
                    "ma"    => isPvp ? 0.15 : 0.03,   // Phệ Hồn: hút 3% (PvP 15%)
                    _       => 0.0
                };
                if (ls > 0 && ch.Hp < ch.HpMax)
                    ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(1, (int)Math.Round(dealtDmg * ls)));
            }
            void ApplyHits()
            {
                if (ch.Downed || ch.Zone != castZone) return;
                if (hitClone != null && !hitClone.Downed)
                {
                    int cloneDmg = ComputeDamage(ch, mult * skillDaoMul);
                    if (cloneKind == 1)
                        Character.ChienBangHandler.ApplyDamageToClone(ch, cloneDmg);
                    else if (cloneKind == 2)
                        Character.DaiPhuDuelHandler.ApplyDamageToClone(ch, cloneDmg);
                    else if (cloneKind == 3)
                        Character.TournamentHandler.ApplyDamageToClone(ch, cloneDmg);
                    else
                        Character.TamKiepHandler.ApplyDamageToClone(ch, cloneDmg);
                    ApplySkillLifesteal(cloneDmg, isPvp: false);
                }
                if (hitFoe != null && !hitFoe.Downed && hitFoe.Zone == castZone)
                {
                    double pvpDaoMul = casterDao == "ma" ? 1.35 : skillDaoMul;
                    int pvpDmg = ComputeDamage(ch, mult * pvpDaoMul);
                    ApplyPvpDamage(ch, hitFoe, pvpDmg);
                    ApplySkillLifesteal(pvpDmg, isPvp: true);
                }
                foreach (var mob in hitMobs)
                {
                    if (!mob.Dead && ch.Zone == castZone)
                    {
                        int mobDmg = ComputeDamage(ch, mult * skillDaoMul);
                        castZone.MonsterHandler.DamageMonster(ch, mob, mobDmg);
                        ApplySkillLifesteal(mobDmg, isPvp: false);
                    }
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

        public static bool UseTalisman(
            CharModel ch,
            Item.ItemHandler.TalismanShopDef tdef,
            double? aimX, double? aimY,
            double? dirX, double? dirY,
            out object fxObj,
            out object warpObj,
            out string toast,
            out string error)
        {
            fxObj = null;
            warpObj = null;
            toast = null;
            error = null;

            if (ch == null || ch.Zone == null || ch.Downed)
            {
                error = "Không thể dùng phù lúc này.";
                return false;
            }
            if (tdef == null)
            {
                error = "Phù chú không hợp lệ.";
                return false;
            }
            if (!string.IsNullOrEmpty(tdef.MinRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, tdef.MinRealm))
            {
                string reqName = Cache.Gi().GetRealm(tdef.MinRealm)?.Name ?? tdef.MinRealm;
                error = $"Cần đạt {reqName} mới dùng được {tdef.Name}.";
                return false;
            }

            long now = ServerUtils.CurrentTimeMillis();
            if (ch.TalismanCooldowns.TryGetValue(tdef.ItemId, out var readyAt) && now < readyAt)
            {
                int secLeft = Math.Max(1, (int)Math.Ceiling((readyAt - now) / 1000.0));
                error = $"{tdef.Name} đang hồi chiêu ({secLeft}s).";
                return false;
            }
            if (tdef.SpCost > 0 && ch.Sp < tdef.SpCost)
            {
                error = $"Thần Thức không đủ (cần {tdef.SpCost}).";
                return false;
            }

            // Kiểm tra điều kiện đặc thù trước khi tiêu phù
            if (tdef.ItemId == "phu_thanh_tam" && ch.Mp >= ch.MpMax)
            {
                error = "Linh Lực đang đầy.";
                return false;
            }
            if (tdef.ItemId == "phu_toc_hanh" && ch.SpeedBuffUntilMs > now && ch.SpeedBuffMult > 1.0)
            {
                error = "Tốc Hành đang còn hiệu lực.";
                return false;
            }

            // Chuẩn hóa hướng
            double ux = dirX ?? 0.0;
            double uy = dirY ?? 0.0;
            double uLen = Math.Sqrt(ux * ux + uy * uy);
            if (uLen > 1e-4)
            {
                ux /= uLen;
                uy /= uLen;
            }
            else
            {
                // Fallback theo hướng mặt hiện tại
                ux = ch.Dir == 3 ? -1 : ch.Dir == 2 ? 1 : 0;
                uy = ch.Dir == 1 ? -1 : ch.Dir == 0 ? 1 : 0;
                if (ux == 0 && uy == 0) uy = 1;
            }

            if (tdef.SpCost > 0) ch.Sp = Math.Max(0, ch.Sp - tdef.SpCost);
            ch.TalismanCooldowns[tdef.ItemId] = now + (long)(Math.Max(2, tdef.CooldownSec) * 1000);

            int baseAtk = Math.Max(3, ch.GetAttackPower());
            var zone = ch.Zone;

            void DamageTargetsInCircle(double cx, double cy, double radius, int dmg, bool singleNearest = false)
            {
                var mobs = zone.Monsters
                    .Where(m => !m.Dead && Dist(cx, cy, m.X, m.Y) <= radius)
                    .OrderBy(m => Dist(cx, cy, m.X, m.Y))
                    .ToList();
                if (singleNearest && mobs.Count > 1) mobs = mobs.Take(1).ToList();
                foreach (var mob in mobs)
                    zone.MonsterHandler.DamageMonster(ch, mob, Math.Max(1, dmg));

                foreach (var foe in zone.Characters.Values)
                {
                    if (foe.Uid == ch.Uid || foe.Downed) continue;
                    if (!CanAttackPlayer(ch, foe, now)) continue;
                    if (Dist(cx, cy, foe.X, foe.Y) <= radius)
                    {
                        ApplyPvpDamage(ch, foe, Math.Max(1, dmg));
                        if (singleNearest) break;
                    }
                }
            }

            switch (tdef.ItemId)
            {
                case "phu_thanh_tam":
                    ch.Mp = Math.Min(ch.MpMax, ch.Mp + 50);
                    fxObj = new { k = "phu_thanh_tam", x = ch.X, y = ch.Y };
                    toast = "Thanh Tâm Phù · hồi 50 Linh Lực";
                    break;

                case "phu_kim_giap":
                    ch.ShieldHp = Math.Max(ch.ShieldHp, 20);
                    ch.ShieldUntilMs = now + 10_000;
                    fxObj = new { k = "phu_kim_giap", x = ch.X, y = ch.Y };
                    toast = "Kim Giáp Phù · 20 hộ thuẫn trong 10 giây";
                    break;

                case "phu_toc_hanh":
                    ch.SpeedBuffMult = 1.3;
                    ch.SpeedBuffUntilMs = now + 8_000;
                    fxObj = new { k = "phu_toc_hanh", x = ch.X, y = ch.Y };
                    toast = "Tốc Hành Phù · chạy nhanh thêm 30% trong 8 giây";
                    break;

                case "phu_kim_long":
                    {
                        int shieldAmt = Math.Max(60, baseAtk * 6);
                        ch.ShieldHp = Math.Max(ch.ShieldHp, shieldAmt);
                        ch.ShieldUntilMs = now + 12_000;
                        fxObj = new { k = "phu_kim_long", x = ch.X, y = ch.Y };
                        toast = $"Kim Long Phù · {shieldAmt} hộ thuẫn trong 12 giây";
                        break;
                    }

                case "phu_han_bang":
                    {
                        double tx = aimX ?? (ch.X + ux * 80);
                        double ty = aimY ?? (ch.Y + uy * 80);
                        double d = Dist(ch.X, ch.Y, tx, ty);
                        if (d > 128 && d > 1e-4)
                        {
                            tx = ch.X + (tx - ch.X) / d * 128;
                            ty = ch.Y + (ty - ch.Y) / d * 128;
                        }
                        int dmg = Math.Max(2, (int)Math.Round(baseAtk * 0.8));
                        DamageTargetsInCircle(tx, ty, 44, dmg, singleNearest: true);
                        fxObj = new { k = "phu_han_bang", ox = ch.X, oy = ch.Y, x = (int)Math.Round(tx), y = (int)Math.Round(ty) };
                        toast = "Hàn Băng Phù · đóng băng mục tiêu!";
                        break;
                    }

                case "phu_loi_dong":
                    {
                        double tx = aimX ?? (ch.X + ux * 120);
                        double ty = aimY ?? (ch.Y + uy * 120);
                        double d = Dist(ch.X, ch.Y, tx, ty);
                        if (d > 296 && d > 1e-4)
                        {
                            tx = ch.X + (tx - ch.X) / d * 296;
                            ty = ch.Y + (ty - ch.Y) / d * 296;
                        }
                        int dmg = Math.Max(5, (int)Math.Round(baseAtk * 1.4));
                        DamageTargetsInCircle(tx, ty, 48, dmg, singleNearest: false);
                        fxObj = new { k = "phu_loi_bao", ox = ch.X, oy = ch.Y, x = (int)Math.Round(tx), y = (int)Math.Round(ty), r = 24, t = 0.15 };
                        toast = "Lôi Động Phù · thiên lôi giáng xuống!";
                        break;
                    }

                case "phu_hoa":
                    {
                        double tx = ch.X + ux * 112;
                        double ty = ch.Y + uy * 112;
                        // Nếu có quái gần trên đường bay thì nổ tại vị trí quái đầu tiên
                        var hitMob = zone.Monsters
                            .Where(m => !m.Dead)
                            .Select(m =>
                            {
                                double mx = m.X - ch.X, my = m.Y - ch.Y;
                                double proj = mx * ux + my * uy;
                                double perp = Math.Abs(mx * (-uy) + my * ux);
                                return (mob: m, proj, perp);
                            })
                            .Where(x => x.proj >= 0 && x.proj <= 136 && x.perp <= 28)
                            .OrderBy(x => x.proj)
                            .FirstOrDefault();
                        if (hitMob.mob != null) { tx = hitMob.mob.X; ty = hitMob.mob.Y; }

                        int dmg = Math.Max(4, (int)Math.Round(baseAtk * 1.2));
                        DamageTargetsInCircle(tx, ty, 44, dmg, singleNearest: false);
                        fxObj = new { k = "phu_hoa_no", x = (int)Math.Round(tx), y = (int)Math.Round(ty), r = 24 };
                        toast = "Hoả Phù · bùng nổ liệt diễm!";
                        break;
                    }

                case "phu_tho_don":
                    {
                        int oldX = ch.X, oldY = ch.Y;
                        int tile = Cache.Gi().TileSize;
                        int maxW = Math.Max(tile * 4, zone.Map.Cols * tile - 12);
                        int maxH = Math.Max(tile * 4, zone.Map.Rows * tile - 12);
                        int newX = Math.Clamp((int)Math.Round(oldX + ux * 128), 12, maxW);
                        int newY = Math.Clamp((int)Math.Round(oldY + uy * 128), 12, maxH);
                        ch.X = newX;
                        ch.Y = newY;
                        ch.LastMoveAtMs = now;
                        warpObj = new { x = newX, y = newY, ep = ch.MapEpoch };
                        fxObj = new { k = "phu_tho_don", x0 = oldX, y0 = oldY, x = newX, y = newY };
                        toast = "Thổ Độn Phù · độn thổ tức thì!";
                        break;
                    }

                case "phu_kim_o":
                    {
                        int dmg = Math.Max(18, baseAtk * 6);
                        foreach (var mob in zone.Monsters)
                        {
                            if (mob.Dead) continue;
                            double mx = mob.X - ch.X, my = mob.Y - ch.Y;
                            double proj = mx * ux + my * uy;
                            double perp = Math.Abs(mx * (-uy) + my * ux);
                            if (proj >= -16 && proj <= 316 && perp <= 40)
                                zone.MonsterHandler.DamageMonster(ch, mob, dmg);
                        }
                        foreach (var foe in zone.Characters.Values)
                        {
                            if (foe.Uid == ch.Uid || foe.Downed || !CanAttackPlayer(ch, foe, now)) continue;
                            double fx = foe.X - ch.X, fy = foe.Y - ch.Y;
                            double proj = fx * ux + fy * uy;
                            double perp = Math.Abs(fx * (-uy) + fy * ux);
                            if (proj >= -16 && proj <= 316 && perp <= 40)
                                ApplyPvpDamage(ch, foe, dmg);
                        }
                        fxObj = new { k = "phu_kim_o", x = ch.X, y = ch.Y, dx = (int)Math.Round(ux * 1000), dy = (int)Math.Round(uy * 1000), d = 300 };
                        toast = "Kim Ô Phù · Kim Ô liệt diễm xuyên phá!";
                        break;
                    }

                default:
                    fxObj = new { k = tdef.ItemId, x = ch.X, y = ch.Y };
                    toast = $"Đã dùng {tdef.Name}!";
                    break;
            }

            zone.ZoneHandler.Broadcast(Service.Act(new { id = ch.Uid, k = tdef.ItemId, x = ch.X, y = ch.Y }));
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

        internal static bool CanAttackPlayer(CharModel attacker, CharModel victim, long now)
        {
            if (DuelManager.Gi().AreInSameDuel(attacker.Uid, victim.Uid)) return true;
            if (attacker.Zone?.Map?.Safe == true) return false;
            return attacker.DoSatUntilMs > now || victim.DoSatUntilMs > now;
        }

        internal static void ApplyPvpDamage(CharModel attacker, CharModel victim, int dmg)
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

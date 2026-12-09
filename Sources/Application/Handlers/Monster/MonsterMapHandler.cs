using System;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Monster
{
    /// <summary>
    /// Xử lý AI quái, nhận sát thương, rơi đồ, cộng EXP và hồi sinh quái (giống MonsterMapHanlder.cs trong KHACHHANGVIP).
    /// </summary>
    public class MonsterMapHandler
    {
        private readonly Zone _zone;

        public MonsterMapHandler(Zone zone)
        {
            _zone = zone;
        }

        public void InitMonsters()
        {
            lock (_zone.Monsters)
            {
                _zone.Monsters.Clear();
                // Hồ Tây (van_can) Khu 1 là khu câu cá an toàn, không spawn quái (quái từ khu 2 trở đi)
                if (string.Equals(_zone.Map.Id, "van_can", StringComparison.OrdinalIgnoreCase) && _zone.Id == 1)
                    return;
                // Tam Lộ Tranh Phong tự quản lý trụ, nhà chính, wave lính & bãi rừng
                if (string.Equals(_zone.Map.Id, "tam_lo", StringComparison.OrdinalIgnoreCase))
                    return;

                int tile = Cache.Gi().TileSize;
                int seq = 0;
                foreach (var sp in _zone.Map.Enemies)
                {
                    if (!Cache.Gi().Enemies.TryGetValue(sp.Type, out var tpl)) continue;
                    int count = Math.Max(1, sp.Count);
                    for (int i = 0; i < count; i++)
                    {
                        seq++;
                        double hx = sp.Tx * tile + tile / 2.0 + (i > 0 ? ServerUtils.RandomNumber(-32, 33) : 0);
                        double hy = sp.Ty * tile + tile / 2.0 + (i > 0 ? ServerUtils.RandomNumber(-32, 33) : 0);
                        int hp = Math.Max(5, tpl.Hp);
                        _zone.Monsters.Add(new MonsterMap
                        {
                            Id = $"{_zone.Map.Id}_z{_zone.Id}_m{seq}",
                            Type = tpl.Id,
                            Template = tpl,
                            HomeX = hx,
                            HomeY = hy,
                            X = hx,
                            Y = hy,
                            TargetX = hx,
                            TargetY = hy,
                            Dir = ServerUtils.RandomNumber(0, 2) == 0 ? -1 : 1,
                            State = "idle",
                            Hp = hp,
                            HpMax = hp,
                            Dead = false,
                            NextMoveAtMs = ServerUtils.CurrentTimeMillis() + ServerUtils.RandomNumber(500, 2500)
                        });
                    }
                }
            }
        }

        public MonsterMap GetMonster(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_zone.Monsters)
            {
                return _zone.Monsters.FirstOrDefault(m => m.Id == id);
            }
        }

        public bool IsMonsterLockedForZone(MonsterMap mob)
        {
            if (mob == null) return false;
            // Dược Linh Thú trong Vườn Cá Nhân chỉ mở từ GĐ 11 trở đi (khớp client requireStage: 11)
            if (string.Equals(_zone.Map.Id, "vuon_ca_nhan", StringComparison.OrdinalIgnoreCase)
                && string.Equals(mob.Type, "duoc_linh_thu", StringComparison.OrdinalIgnoreCase))
            {
                CharModel owner = null;
                if (!string.IsNullOrEmpty(_zone.OwnerUid) && _zone.Characters.TryGetValue(_zone.OwnerUid, out var found))
                    owner = found;
                else
                    owner = _zone.Characters.Values.FirstOrDefault();

                if (owner != null && (owner.SaveData.Value<int?>("stage") ?? 0) < 11)
                    return true;
            }
            return false;
        }

        public List<MonsterMap> FindMonstersInRange(double x, double y, double range)
        {
            double r2 = range * range;
            lock (_zone.Monsters)
            {
                return _zone.Monsters.Where(m => !m.Dead && !IsMonsterLockedForZone(m) && DistSq(x, y, m.X, m.Y) <= r2).ToList();
            }
        }

        public void Update(long nowMs, double dtSec)
        {
            var players = _zone.Characters.Values.Where(p => !p.Downed).ToArray();
            BossSkillEngine.TickZonePendingImpacts(_zone, players, nowMs);
            lock (_zone.Monsters)
            {
                foreach (var mob in _zone.Monsters)
                {
                    if (mob.TamLoTeam.HasValue) continue;
                    if (IsMonsterLockedForZone(mob)) continue;
                    if (mob.Dead)
                    {
                        if (mob.RespawnAtMs > 0 && nowMs >= mob.RespawnAtMs)
                        {
                            mob.Dead = false;
                            mob.Hp = mob.HpMax;
                            mob.X = mob.HomeX;
                            mob.Y = mob.HomeY;
                            mob.TargetX = mob.HomeX;
                            mob.TargetY = mob.HomeY;
                            mob.State = "idle";
                            mob.ResetSkillState();
                            mob.AggroUid = null;
                            _zone.ZoneHandler.Broadcast(Service.Spawn(mob));
                        }
                        continue;
                    }

                    // Tìm mục tiêu đuổi đánh nếu bị đánh hoặc có aggro
                    bool isTrueBoss = BossSkillEngine.IsTrueBoss(mob.Type);
                    double leashR = isTrueBoss ? 640.0 : 360.0;
                    CharModel chase = null;
                    if (!string.IsNullOrEmpty(mob.AggroUid))
                    {
                        chase = players.FirstOrDefault(p => p.Uid == mob.AggroUid);
                        if (chase == null || DistSq(mob.HomeX, mob.HomeY, chase.X, chase.Y) > leashR * leashR)
                        {
                            mob.AggroUid = null;
                            chase = null;
                        }
                    }
                    else if (mob.Template.Aggro > 0 && players.Length > 0)
                    {
                        double aggroR2 = Math.Pow(Math.Max(isTrueBoss ? 140 : 64, mob.Template.Aggro), 2);
                        chase = players.FirstOrDefault(p => DistSq(mob.X, mob.Y, p.X, p.Y) <= aggroR2);
                        if (chase != null) mob.AggroUid = chase.Uid;
                    }

                    if (chase != null)
                    {
                        // Ưu tiên chạy động cơ kỹ năng đặc biệt (CHỈ 18 Boss thực thụ có skill mới; quái thường chỉ đánh thường / đòn gốc)
                        if (BossSkillEngine.TryTickSkills(_zone, mob, players, chase, nowMs))
                            continue;

                        double dx = chase.X - mob.X;
                        double dy = chase.Y - mob.Y;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        double hitRange = isTrueBoss ? 72.0 : 42.0;
                        long hitCdMs = isTrueBoss ? 1350L : 1250L;

                        if (mob.AttackTelegraph)
                        {
                            if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;
                            mob.State = "idle";
                            if (nowMs >= mob.AttackTelegraphUntilMs)
                            {
                                mob.AttackTelegraph = false;
                                mob.LastHitAtMs = nowMs;
                                BossSkillEngine.OnBasicAttackStrike(_zone, mob, chase);
                                if (dist <= hitRange + 28.0)
                                {
                                    int dmg = Math.Max(1, mob.Template.ContactDmg);
                                    chase.CharacterHandler.TakeDamage(dmg, mob.Id);
                                }
                            }
                        }
                        else if (dist <= hitRange)
                        {
                            if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;
                            mob.State = "idle";
                            if (nowMs - mob.LastHitAtMs >= hitCdMs)
                            {
                                mob.AttackTelegraph = true;
                                mob.AttackTelegraphUntilMs = nowMs + (isTrueBoss ? 360 : 300);
                            }
                        }
                        else
                        {
                            // Tuyệt đối KHÔNG bật nhảy trên Boss (Boss chỉ nhảy khi thi triển kỹ năng thật!); chỉ quái thú nhỏ nhanh nhẹn mới bước nhảy ngắn 14–22px.
                            if (!isTrueBoss && mob.Template.Speed >= 36 && BossSkillEngine.CanAgileHop(mob.Type) && dist >= 64 && dist <= 104 && nowMs >= mob.NextHopAtMs && nowMs >= mob.ActiveSkillEndMs)
                            {
                                mob.NextHopAtMs = nowMs + ServerUtils.RandomNumber(7500, 12000);
                                double hopDist = Math.Min(dist - hitRange * 0.80, 20.0);
                                if (hopDist >= 12.0)
                                {
                                    double ox = mob.X, oy = mob.Y;
                                    mob.X += dx / dist * hopDist;
                                    mob.Y += dy / dist * hopDist;
                                    if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;
                                    mob.State = "chase";
                                    BossSkillEngine.OnMobChaseHop(_zone, mob, ox, oy, mob.X, mob.Y);
                                    continue;
                                }
                            }

                            double step = Math.Min(dist, Math.Max(24, mob.Template.Speed) * dtSec);
                            mob.X += dx / dist * step;
                            mob.Y += dy / dist * step;
                            if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;
                            // Client Enemy.draw dùng "chase" để chạy animation run!
                            mob.State = "chase";
                        }
                    }
                    else
                    {
                        mob.AttackTelegraph = false;
                        // Đi tuần quanh điểm Home (hoặc chạy về nhà nếu cách quá xa)
                        double homeDistSq = DistSq(mob.HomeX, mob.HomeY, mob.X, mob.Y);
                        double wanderMax = Math.Max(24, mob.Template.WanderRadius);
                        if (homeDistSq > (wanderMax + 48) * (wanderMax + 48))
                        {
                            mob.TargetX = mob.HomeX;
                            mob.TargetY = mob.HomeY;
                        }

                        double dx = mob.TargetX - mob.X;
                        double dy = mob.TargetY - mob.Y;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist > 4)
                        {
                            bool returning = homeDistSq > (wanderMax + 24) * (wanderMax + 24);
                            double step = Math.Min(dist, Math.Max(16, mob.Template.Speed * (returning ? 0.8 : 0.55)) * dtSec);
                            mob.X += dx / dist * step;
                            mob.Y += dy / dist * step;
                            if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;
                            // Client Enemy.draw dùng "wander" / "return" để chạy animation walk/run!
                            mob.State = returning ? "return" : "wander";
                        }
                        else
                        {
                            mob.State = "idle";
                            if (nowMs >= mob.NextMoveAtMs)
                            {
                                double r = Math.Max(20, mob.Template.WanderRadius);
                                double angle = ServerUtils.RandomDouble() * Math.PI * 2;
                                double d = ServerUtils.RandomDouble() * r;
                                mob.TargetX = mob.HomeX + Math.Cos(angle) * d;
                                mob.TargetY = mob.HomeY + Math.Sin(angle) * d;
                                mob.NextMoveAtMs = nowMs + ServerUtils.RandomNumber(1600, 4200);
                            }
                        }
                    }
                }
            }
        }

        public void DamageMonster(CharModel attacker, MonsterMap mob, int dmg)
        {
            if (attacker == null || mob == null || mob.Dead || IsMonsterLockedForZone(mob)) return;
            dmg = Math.Max(1, dmg);

            bool killed = false;
            System.Collections.Generic.List<string> contributorUids = null;
            lock (_zone.Monsters)
            {
                if (mob.Dead) return;
                // BossTactics: khi Boss đang SƠ HỞ sau khi trượt chiêu lớn -> nhận +25% sát thương!
                if (mob.CtRecoverEndMs > ServerUtils.CurrentTimeMillis())
                    dmg = (int)Math.Round(dmg * 1.25);
                mob.Hp -= dmg;
                mob.AggroUid = attacker.Uid;
                mob.Damagers.Add(attacker.Uid);
                if (mob.Hp <= 0)
                {
                    mob.Hp = 0;
                    mob.Dead = true;
                    mob.State = "dead";
                    contributorUids = new System.Collections.Generic.List<string>(mob.Damagers);
                    mob.ResetSkillState();
                    mob.AggroUid = null;
                    int respawnSec = Math.Clamp(mob.Template.RespawnSec, 5, 120);
                    mob.RespawnAtMs = ServerUtils.CurrentTimeMillis() + respawnSec * 1000L;
                    killed = true;
                }
            }

            _zone.ZoneHandler.Broadcast(Service.Hit(mob.Id, dmg, isPlayer: false));

            // Ghi nhận nhiệm vụ "gây sát thương không cần hạ" (GĐ 21 Huyết Xích Cấm Địa, Mảnh Xích Long...)
            Character.QuestHandler.OnMonsterDamaged(attacker, mob);

            if (killed)
            {
                int expGain = Math.Max(1, mob.Template.Exp) * DatabaseManager.Manager.gI().ExpUp;
                int stoneGain = Math.Max(1, mob.Template.Level) * DatabaseManager.Manager.gI().StoneUp;
                attacker.CharacterHandler.OnKillMonster(mob, expGain, stoneGain);

                // Chia công nhiệm vụ & chìa khóa hang động cho tất cả người chơi cùng góp sức đánh Boss/Quái đặc biệt!
                if (contributorUids != null && contributorUids.Count > 1)
                {
                    foreach (var uid in contributorUids)
                    {
                        if (string.Equals(uid, attacker.Uid, StringComparison.Ordinal)) continue;
                        if (_zone.Characters.TryGetValue(uid, out var contrib) && contrib != null)
                        {
                            Character.QuestHandler.OnBossAssistKilled(contrib, mob);
                        }
                    }
                }

                _zone.ZoneHandler.Broadcast(Service.Kill(mob.Id, attacker.Uid, expGain));

                // Tỉ lệ rơi vật phẩm mặt đất
                if (ServerUtils.RandomNumber(0, 100) < 35)
                {
                    var loot = new GroundLoot
                    {
                        Id = "lt_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                        ItemId = "linh_thach",
                        Qty = stoneGain,
                        X = (int)Math.Round(mob.X),
                        Y = (int)Math.Round(mob.Y),
                        OwnerUid = attacker.Uid,
                        ExpireAtMs = ServerUtils.CurrentTimeMillis() + 60000
                    };
                    _zone.Loots[loot.Id] = loot;
                    _zone.ZoneHandler.Broadcast(Service.Loot(new[] { loot.ToWireObject() }));
                }
            }
        }

        private static double DistSq(double x1, double y1, double x2, double y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return dx * dx + dy * dy;
        }

        private static int CalcDir(double dx, double dy)
        {
            return dx < 0 ? -1 : 1;
        }
    }
}

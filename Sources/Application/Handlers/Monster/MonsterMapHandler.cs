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
        private int _xsgNormalKills;
        private int _tqNormalKills;

        public MonsterMapHandler(Zone zone)
        {
            _zone = zone;
        }

        private static bool SupportsBienDi(string type) =>
            string.Equals(type, "xuyen_son_giap", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "thach_quy", StringComparison.OrdinalIgnoreCase);

        private static void ApplyBienDiStats(MonsterMap mob, bool isBienDi)
        {
            mob.BienDi = isBienDi && SupportsBienDi(mob.Type);
            int baseHp = Math.Max(5, mob.Template?.Hp ?? 50);
            mob.HpMax = mob.BienDi ? Math.Max(50, baseHp * 20) : baseHp;
            mob.Hp = mob.HpMax;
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
                // Yên Lãng Sơn tự quản lý 24 quái theo từng lượt phó bản
                if (Character.YenLangHandler.IsYenLangMap(_zone.Map.Id))
                    return;
                // Bí Cảnh Lãm Làng tự quản lý quái Song Tuyến & Tà Soái Hoàng Cửu Bảo
                if (Character.LamLangHandler.IsLamLangMap(_zone.Map.Id))
                    return;
                // Bí Cảnh Huyết Ma Cốc tự quản lý 4 khu vực & Boss Huyết Cổ Ma
                if (Character.HuyetMaCocHandler.IsHuyetMaCocMap(_zone.Map.Id))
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
            if (Character.YenLangHandler.IsMonsterLocked(_zone, mob))
                return true;
            if (Character.HuyetMaCocHandler.IsMonsterLocked(_zone, mob))
                return true;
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
                    if (mob.TamLoTeam.HasValue || mob.IsEscortCart) continue;
                    if (IsMonsterLockedForZone(mob)) continue;
                    if (mob.Dead)
                    {
                        if (mob.RespawnAtMs > 0 && mob.RespawnAtMs < long.MaxValue && nowMs >= mob.RespawnAtMs)
                        {
                            bool spawnBienDi = mob.PendingBienDi && SupportsBienDi(mob.Type);
                            mob.PendingBienDi = false;
                            mob.Dead = false;
                            ApplyBienDiStats(mob, spawnBienDi);
                            mob.X = mob.HomeX;
                            mob.Y = mob.HomeY;
                            mob.TargetX = mob.HomeX;
                            mob.TargetY = mob.HomeY;
                            mob.State = "idle";
                            mob.ResetSkillState();
                            mob.AggroUid = null;
                            _zone.ZoneHandler.Broadcast(Service.Spawn(mob));
                            if (mob.BienDi)
                            {
                                string notice = string.Equals(mob.Type, "xuyen_son_giap", StringComparison.OrdinalIgnoreCase)
                                    ? "⚠ Xuyên Sơn Giáp · Biến Dị (vảy đỏ tía) vừa xuất hiện tại Bãi Đá Hang Gió!"
                                    : $"⚠ Thạch Quy · Biến Dị vừa xuất hiện tại Miếu Ông Trường Con ( khu {_zone.Id} )!";
                                _zone.ZoneHandler.Broadcast(Service.Toast(notice));
                            }
                        }
                        continue;
                    }

                    // Quái bất động (Trấn Sơn Bia, trụ...) không di chuyển hay rượt đuổi
                    if (mob.Template.Speed <= 0)
                    {
                        mob.State = "idle";
                        continue;
                    }

                    // Tìm mục tiêu đuổi đánh nếu bị đánh hoặc có aggro
                    bool isTrueBoss = BossSkillEngine.IsTrueBoss(mob.Type);
                    bool isXichLong = string.Equals(mob.Type, "than_thu_xich_long", StringComparison.OrdinalIgnoreCase);
                    // Thần Thú Xích Long chỉ bảo vệ và tấn công quanh khu vực đài Long Uyên (không đuổi hay đánh lan ra cả bản đồ!)
                    double leashR = isXichLong ? 245.0 : (isTrueBoss ? 640.0 : 360.0);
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
                        if (isXichLong)
                        {
                            const double xlAggroR2 = 215.0 * 215.0;
                            chase = players.FirstOrDefault(p => DistSq(mob.HomeX, mob.HomeY, p.X, p.Y) <= xlAggroR2);
                        }
                        else
                        {
                            double aggroR2 = Math.Pow(Math.Max(isTrueBoss ? 140 : 64, mob.Template.Aggro), 2);
                            chase = players.FirstOrDefault(p => DistSq(mob.X, mob.Y, p.X, p.Y) <= aggroR2);
                        }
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
                                    int dmg = Math.Max(1, mob.Template.ContactDmg * (mob.BienDi ? 5 : 1));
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
                            double nextX = mob.X + dx / dist * step;
                            double nextY = mob.Y + dy / dist * step;
                            if (isXichLong)
                            {
                                // Giữ Thần Thú Xích Long luôn bám trên đài đá Long Uyên (<= 155px tính từ tâm đài)
                                double hdx = nextX - mob.HomeX;
                                double hdy = nextY - mob.HomeY;
                                double hdist = Math.Sqrt(hdx * hdx + hdy * hdy);
                                if (hdist > 155.0)
                                {
                                    nextX = mob.HomeX + hdx / hdist * 155.0;
                                    nextY = mob.HomeY + hdy / hdist * 155.0;
                                }
                            }
                            mob.X = nextX;
                            mob.Y = nextY;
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
            if (mob.IsEscortCart)
            {
                if (string.Equals(mob.EscortOwnerUid, attacker.Uid, StringComparison.Ordinal)) return;
                if (Character.WorldActivityHandler.IsEscortSafeMap(_zone.Map.Id)) return;
            }
            dmg = Math.Max(1, dmg);
            dmg = Character.YenLangHandler.ModifyDamage(_zone, attacker, mob, dmg);
            dmg = Character.LamLangHandler.ModifyDamage(_zone, attacker, mob, dmg);
            dmg = Character.HuyetMaCocHandler.ModifyDamage(_zone, attacker, mob, dmg);

            bool killed = false;
            System.Collections.Generic.List<string> contributorUids = null;
            lock (_zone.Monsters)
            {
                if (mob.Dead) return;
                long nowMs = ServerUtils.CurrentTimeMillis();
                // BossTactics: khi Boss đang SƠ HỞ sau khi trượt chiêu lớn -> nhận +25% sát thương!
                if (mob.CtRecoverEndMs > nowMs)
                    dmg = (int)Math.Round(dmg * 1.25);
                // Tà Soái Hoàng Cửu Bảo: khóa mốc máu chuyển 3 giai đoạn (70% -> GĐ 2, 30% -> GĐ 3 Cuồng Nộ) không bị burst xuyên pha!
                dmg = BossSkillEngine.ClampHoangCuuBaoPhaseDamage(_zone, mob, dmg, nowMs);
                if (dmg <= 0)
                {
                    mob.AggroUid = attacker.Uid;
                    mob.Damagers.Add(attacker.Uid);
                    return;
                }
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
                    bool noRespawn = mob.Template.RespawnSec <= 0
                        && (Character.YenLangHandler.IsYenLangMap(_zone.Map?.Id) || Character.LamLangHandler.IsLamLangMap(_zone.Map?.Id) || Character.HuyetMaCocHandler.IsHuyetMaCocMap(_zone.Map?.Id));
                    int respawnSec = Math.Clamp(mob.Template.RespawnSec, 5, 120);
                    mob.RespawnAtMs = noRespawn ? long.MaxValue : nowMs + respawnSec * 1000L;

                    string thienDaoAnnounce = null;
                    string zoneProgressToast = null;

                    // Logic xuất hiện Quái Biến Dị:
                    // - Xuyên Sơn Giáp (GĐ 28): đánh nhiều con thường tăng dần tỉ lệ xuất hiện Biến Dị (sau 3s)
                    // - Thạch Quy (GĐ 36): giết đủ 150 con thường trong khu -> Thiên Đạo báo trước 20 giây rồi xuất hiện 1 con Thạch Quy Biến Dị!
                    if (!noRespawn && SupportsBienDi(mob.Type))
                    {
                        if (mob.BienDi)
                        {
                            mob.PendingBienDi = false;
                        }
                        else if (string.Equals(mob.Type, "xuyen_son_giap", StringComparison.OrdinalIgnoreCase))
                        {
                            int aliveOrPending = _zone.Monsters.Count(m =>
                                string.Equals(m.Type, mob.Type, StringComparison.OrdinalIgnoreCase)
                                && ((!m.Dead && m.BienDi) || m.PendingBienDi));
                            int streak = ++_xsgNormalKills;
                            int chancePct = Math.Min(100, 10 + streak * 12);
                            if (aliveOrPending < 2 && ServerUtils.RandomNumber(0, 100) < chancePct)
                            {
                                mob.PendingBienDi = true;
                                mob.RespawnAtMs = nowMs + 3000L;
                                _xsgNormalKills = 0;
                            }
                        }
                        else if (string.Equals(mob.Type, "thach_quy", StringComparison.OrdinalIgnoreCase))
                        {
                            _tqNormalKills++;
                            if (_tqNormalKills >= 150)
                            {
                                _tqNormalKills = 0;
                                mob.PendingBienDi = true;
                                mob.RespawnAtMs = nowMs + 20_000L; // Xuất hiện sau đúng 20 giây!
                                thienDaoAnnounce = $"Một Con Thạch Quy Biến Dị Sẽ Xuất Hiện tại Miếu Ông Trường Con ( khu {_zone.Id} ) sau 20 giây nữa";
                            }
                            else if (_tqNormalKills == 50 || _tqNormalKills == 100 || _tqNormalKills == 140)
                            {
                                zoneProgressToast = $"Yêu khí Thạch Quy tại khu {_zone.Id} đang tụ lại ({_tqNormalKills}/150)...";
                            }
                        }
                    }

                    killed = true;
                    if (!string.IsNullOrEmpty(thienDaoAnnounce))
                    {
                        string msg = thienDaoAnnounce;
                        System.Threading.Tasks.Task.Run(() =>
                        {
                            Manager.ClientManager.Gi().SendMessageCharacter(Service.WorldChat("SYSTEM", "Thiên Đạo", msg));
                            Manager.ClientManager.Gi().SendMessageCharacter(Service.Toast($"[Thiên Đạo] {msg}"));
                        });
                    }
                    else if (!string.IsNullOrEmpty(zoneProgressToast))
                    {
                        string zmsg = zoneProgressToast;
                        System.Threading.Tasks.Task.Run(() => _zone.ZoneHandler.Broadcast(Service.Toast(zmsg)));
                    }
                }
            }

            _zone.ZoneHandler.Broadcast(Service.Hit(mob.Id, dmg, isPlayer: false));

            // Ghi nhận nhiệm vụ "gây sát thương không cần hạ" (GĐ 21 Huyết Xích Cấm Địa, Mảnh Xích Long...)
            Character.QuestHandler.OnMonsterDamaged(attacker, mob);

            if (killed)
            {
                if (mob.IsEscortCart)
                {
                    Character.WorldActivityHandler.OnEscortCartDestroyed(mob, attacker);
                    return;
                }
                int expMul = mob.BienDi ? 5 : 1;
                int stoneMul = mob.BienDi
                    ? (string.Equals(mob.Type, "thach_quy", StringComparison.OrdinalIgnoreCase) ? 8 : 5)
                    : 1;
                int expGain = Math.Max(1, mob.Template.Exp * expMul) * DatabaseManager.Manager.gI().ExpUp;
                int stoneGain = Math.Max(1, mob.Template.Level * stoneMul) * DatabaseManager.Manager.gI().StoneUp;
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
                Character.YenLangHandler.OnMonsterKilled(_zone, attacker, mob);
                Character.LamLangHandler.OnMonsterKilled(_zone, attacker, mob);
                Character.HuyetMaCocHandler.OnMonsterKilled(_zone, attacker, mob);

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

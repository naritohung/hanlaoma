using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Hệ thống Khôi Lỗi / Thi Khôi chuẩn theo module `KhoiLoi` & `KhoiLoiFX` trong client gốc:
    /// - 6 loại: Bích Mộc, Huyền Thiết, Yêu Cốt (Chính Đạo) & Thanh Thi, Đồng Thi, Bạch Mao Thi (Ma Đạo)
    /// - Tối đa 2 con cùng lúc, tồn tại 120 giây, tốn Thần Thức (24/36/30)
    /// - AI tự bám chủ, tự rượt đánh quái xung quanh và phát gói `op:"khoiloi"` (`act:"bay"` / `act:"vo"`).
    /// </summary>
    public static class KhoiLoiHandler
    {
        private const int MaxActivePerPlayer = 2;
        private const long LifetimeMs = 120_000;

        private sealed class PuppetDef
        {
            public string Id;
            public int Ky;
            public string Dao; // "chinh" or "ma"
            public string Name;
            public int Hp;
            public int Dmg;
            public int Sp;
        }

        private static readonly Dictionary<string, PuppetDef> Defs = new Dictionary<string, PuppetDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["khoi_loi_bich_moc"] = new PuppetDef { Id = "khoi_loi_bich_moc", Ky = 0, Dao = "chinh", Name = "Bích Mộc Khôi Lỗi", Hp = 300, Dmg = 4, Sp = 24 },
            ["khoi_loi_huyen_thiet"] = new PuppetDef { Id = "khoi_loi_huyen_thiet", Ky = 1, Dao = "chinh", Name = "Huyền Thiết Khôi Lỗi", Hp = 700, Dmg = 3, Sp = 36 },
            ["khoi_loi_yeu_cot"] = new PuppetDef { Id = "khoi_loi_yeu_cot", Ky = 2, Dao = "chinh", Name = "Yêu Cốt Khôi Lỗi", Hp = 240, Dmg = 7, Sp = 30 },
            ["thi_khoi_thanh"] = new PuppetDef { Id = "thi_khoi_thanh", Ky = 3, Dao = "ma", Name = "Thanh Thi Khôi", Hp = 300, Dmg = 4, Sp = 24 },
            ["thi_khoi_dong"] = new PuppetDef { Id = "thi_khoi_dong", Ky = 4, Dao = "ma", Name = "Đồng Thi Khôi", Hp = 700, Dmg = 3, Sp = 36 },
            ["thi_khoi_bach"] = new PuppetDef { Id = "thi_khoi_bach", Ky = 5, Dao = "ma", Name = "Bạch Mao Thi Khôi", Hp = 240, Dmg = 7, Sp = 30 }
        };

        private sealed class ActivePuppet
        {
            public string InstanceId;
            public string OwnerUid;
            public CharModel Owner;
            public PuppetDef Def;
            public double X;
            public double Y;
            public int Dir; // 0=down,1=left,2=right,3=up
            public int Moving; // 1=walk, 0=idle
            public int Hp;
            public int HpMax;
            public int AttackSeq;
            public long LastAttackMs;
            public long ExpireAtMs;
        }

        private static readonly ConcurrentDictionary<string, List<ActivePuppet>> ZonePuppets = new ConcurrentDictionary<string, List<ActivePuppet>>();
        private static readonly ConcurrentDictionary<string, long> ZoneLastSyncMs = new ConcurrentDictionary<string, long>();
        private static int _seq = 1;

        private static string ZoneKey(Zone zone) => $"{zone.Map.Id}:{zone.Id}";

        public static void OnLeaveOrDisconnect(CharModel ch, Zone oldZone)
        {
            if (ch == null || oldZone == null) return;
            string zk = ZoneKey(oldZone);
            if (!ZonePuppets.TryGetValue(zk, out var list)) return;
            bool removed;
            lock (list)
            {
                removed = list.RemoveAll(p => p.OwnerUid == ch.Uid) > 0;
            }
            if (removed) BroadcastZonePuppets(oldZone);
        }

        public static void SendZonePuppetsTo(CharModel ch, Zone zone)
        {
            if (ch == null || zone == null) return;
            string zk = ZoneKey(zone);
            if (!ZonePuppets.TryGetValue(zk, out var list)) return;
            object[] payload;
            lock (list)
            {
                if (list.Count == 0) return;
                payload = list.Select(ToWire).ToArray();
            }
            ch.CharacterHandler.SendMessage(new Message("khoiloi", new { act = "bay", l = payload }));
        }

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == "khoiloi.goi")
            {
                HandleSummon(ch, rid, args.Value<string>("id"));
                return true;
            }
            if (cmd == "khoiloi.thu")
            {
                HandleRecall(ch, rid, args.Value<string>("id"));
                return true;
            }
            return false;
        }

        private static void HandleSummon(CharModel ch, int rid, string puppetId)
        {
            var h = ch.CharacterHandler;
            if (string.IsNullOrWhiteSpace(puppetId) || !Defs.TryGetValue(puppetId.Trim(), out var def))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Không có khôi lỗi ấy"));
                return;
            }
            if (ch.Zone == null)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Chưa vào bản đồ"));
                return;
            }

            var realm = Cache.Gi().GetRealm(ch.RealmId);
            var minRealm = Cache.Gi().GetRealm("truc_co_1");
            if (realm.Index < minRealm.Index && ch.Player?.IsAdmin != true)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Cần Trúc Cơ mới điều khiển được khôi lỗi"));
                return;
            }

            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                if (ItemHandler.GetBagCount(bag, def.Id) < 1)
                {
                    h.SendMessage(Service.Ack(rid, false, why: $"Không có {def.Name} trong túi"));
                    return;
                }
            }

            if (ch.Sp < def.Sp && ch.Player?.IsAdmin != true)
            {
                h.SendMessage(Service.Ack(rid, false, why: $"Thiếu Thần Thức (cần {def.Sp})"));
                return;
            }

            string zk = ZoneKey(ch.Zone);
            var list = ZonePuppets.GetOrAdd(zk, _ => new List<ActivePuppet>());
            long nowMs = ServerUtils.CurrentTimeMillis();

            lock (list)
            {
                var mine = list.Where(p => p.OwnerUid == ch.Uid).ToList();
                if (mine.Any(p => p.Def.Id == def.Id))
                {
                    h.SendMessage(Service.Ack(rid, false, why: $"{def.Name} đã ở ngoài rồi"));
                    return;
                }
                if (mine.Count >= MaxActivePerPlayer)
                {
                    h.SendMessage(Service.Ack(rid, false, why: $"Chỉ điều khiển được {MaxActivePerPlayer} khôi lỗi cùng lúc"));
                    return;
                }

                ch.Sp = Math.Max(0, ch.Sp - def.Sp);
                int offset = mine.Count == 0 ? -24 : 24;
                var inst = new ActivePuppet
                {
                    InstanceId = "kl_" + System.Threading.Interlocked.Increment(ref _seq),
                    OwnerUid = ch.Uid,
                    Owner = ch,
                    Def = def,
                    X = ch.X + offset,
                    Y = ch.Y + 8,
                    Dir = ch.Dir,
                    Moving = 0,
                    Hp = def.Hp,
                    HpMax = def.Hp,
                    AttackSeq = 0,
                    LastAttackMs = 0,
                    ExpireAtMs = nowMs + LifetimeMs
                };
                list.Add(inst);
            }

            h.SendMessage(Service.Ack(rid, true, toast: $"Triệu hồi {def.Name}!", extra: new Dictionary<string, object>
            {
                ["kl"] = new { sp = ch.Sp }
            }));
            BroadcastZonePuppets(ch.Zone);
        }

        private static void HandleRecall(CharModel ch, int rid, string puppetId)
        {
            var h = ch.CharacterHandler;
            if (ch.Zone == null)
            {
                h.SendMessage(Service.Ack(rid, true));
                return;
            }

            string zk = ZoneKey(ch.Zone);
            if (ZonePuppets.TryGetValue(zk, out var list))
            {
                lock (list)
                {
                    if (string.IsNullOrWhiteSpace(puppetId))
                        list.RemoveAll(p => p.OwnerUid == ch.Uid);
                    else
                        list.RemoveAll(p => p.OwnerUid == ch.Uid && string.Equals(p.Def.Id, puppetId, StringComparison.OrdinalIgnoreCase));
                }
            }

            h.SendMessage(Service.Ack(rid, true, toast: "Đã thu hồi Khôi Lỗi.", extra: new Dictionary<string, object>
            {
                ["kl"] = new { sp = ch.Sp }
            }));
            BroadcastZonePuppets(ch.Zone);
        }

        public static void TickZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null) return;
            string zk = ZoneKey(zone);
            if (!ZonePuppets.TryGetValue(zk, out var list)) return;

            var shattered = new List<ActivePuppet>();
            bool hasAny;
            lock (list)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var p = list[i];
                    if (p.Owner == null || p.Owner.Zone != zone || p.Owner.Downed || p.Hp <= 0 || nowMs >= p.ExpireAtMs)
                    {
                        shattered.Add(p);
                        list.RemoveAt(i);
                        continue;
                    }

                    // Tìm quái gần chủ nhất trong phạm vi 220px
                    var targetMob = zone.MonsterHandler.FindMonstersInRange(p.Owner.X, p.Owner.Y, 220.0)
                        .OrderBy(m => (m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y))
                        .FirstOrDefault();

                    if (targetMob != null)
                    {
                        double dx = targetMob.X - p.X;
                        double dy = targetMob.Y - p.Y;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist <= 36.0)
                        {
                            p.Moving = 0;
                            p.Dir = CalcDir4(dx, dy);
                            if (nowMs - p.LastAttackMs >= 1000)
                            {
                                p.LastAttackMs = nowMs;
                                p.AttackSeq++;
                                int realmIdx = Cache.Gi().GetRealm(p.Owner.RealmId).Index;
                                int dmg = Math.Max(4, p.Def.Dmg * (2 + realmIdx));
                                zone.MonsterHandler.DamageMonster(p.Owner, targetMob, dmg);
                            }
                        }
                        else
                        {
                            double step = Math.Min(dist, 210.0 * dtSec);
                            p.X += dx / dist * step;
                            p.Y += dy / dist * step;
                            p.Dir = CalcDir4(dx, dy);
                            p.Moving = 1;
                        }
                    }
                    else
                    {
                        // Bám theo sau lưng chủ
                        double goalX = p.Owner.X + (p.Def.Ky % 2 == 0 ? -26 : 26);
                        double goalY = p.Owner.Y + 10;
                        double dx = goalX - p.X;
                        double dy = goalY - p.Y;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist > 480.0)
                        {
                            p.X = goalX;
                            p.Y = goalY;
                            p.Moving = 0;
                        }
                        else if (dist > 10.0)
                        {
                            double speed = dist > 80 ? 220.0 : 120.0;
                            double step = Math.Min(dist, speed * dtSec);
                            p.X += dx / dist * step;
                            p.Y += dy / dist * step;
                            p.Dir = CalcDir4(dx, dy);
                            p.Moving = 1;
                        }
                        else
                        {
                            p.Moving = 0;
                        }
                    }
                }
                hasAny = list.Count > 0;
            }

            foreach (var v in shattered)
            {
                zone.ZoneHandler.Broadcast(new Message("khoiloi", new
                {
                    act = "vo",
                    i = v.InstanceId,
                    k = v.Def.Ky,
                    x = (int)Math.Round(v.X),
                    y = (int)Math.Round(v.Y)
                }));
            }

            long lastSync = ZoneLastSyncMs.GetOrAdd(zk, 0);
            if ((hasAny || shattered.Count > 0) && nowMs - lastSync >= 150)
            {
                ZoneLastSyncMs[zk] = nowMs;
                BroadcastZonePuppets(zone);
            }
        }

        private static void BroadcastZonePuppets(Zone zone)
        {
            string zk = ZoneKey(zone);
            object[] payload = Array.Empty<object>();
            if (ZonePuppets.TryGetValue(zk, out var list))
            {
                lock (list)
                {
                    payload = list.Select(ToWire).ToArray();
                }
            }
            zone.ZoneHandler.Broadcast(new Message("khoiloi", new { act = "bay", l = payload }));
        }

        private static object ToWire(ActivePuppet p) => new
        {
            i = p.InstanceId,
            o = p.OwnerUid,
            k = p.Def.Ky,
            x = (int)Math.Round(p.X),
            y = (int)Math.Round(p.Y),
            d = p.Dir,
            s = p.Moving,
            h = Math.Clamp((int)Math.Round(p.Hp * 100.0 / Math.Max(1, p.HpMax)), 0, 100),
            a = p.AttackSeq
        };

        private static int CalcDir4(double dx, double dy)
        {
            if (Math.Abs(dx) > Math.Abs(dy)) return dx >= 0 ? 2 : 1;
            return dy >= 0 ? 0 : 3;
        }
    }
}

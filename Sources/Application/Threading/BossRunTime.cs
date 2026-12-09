using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;

namespace TuTien2D_Server.Application.Threading
{
    public class BossRunTime
    {
        private Thread _thread;

        public void StartBossRunTime()
        {
            _thread = new Thread(() =>
            {
                while (Server.Gi().IsRunning)
                {
                    Thread.Sleep(60_000);
                    if (!Server.Gi().IsRunning) break;
                    try
                    {
                        BroadcastBossBoard();
                    }
                    catch (Exception ex)
                    {
                        Server.Gi().Logger.Debug("BossRunTime tick error: " + ex.Message);
                    }
                }
            })
            { IsBackground = true, Name = "BossRunTime" };
            _thread.Start();
        }

        public List<object> GetBossBoards()
        {
            var boards = new List<object>();
            long now = ServerUtils.CurrentTimeMillis();
            foreach (var map in MapManager.Gi().Maps.Values)
            {
                var z1 = map.GetZone(1);
                if (z1 == null) continue;
                lock (z1.Monsters)
                {
                    foreach (var m in z1.Monsters.Where(x => TuTien2D_Server.Application.Handlers.Monster.BossSkillEngine.IsTrueBoss(x.Type)))
                    {
                        boards.Add(new
                        {
                            id = m.Id,
                            type = m.Type,
                            name = m.Template.Name,
                            level = m.Template.Level,
                            mapId = map.Template.Id,
                            mapName = map.Template.Name,
                            alive = !m.Dead,
                            hp = m.Hp,
                            hpMax = m.HpMax,
                            respawnInSec = m.Dead ? Math.Max(0, (m.RespawnAtMs - now) / 1000) : 0
                        });
                    }
                }
            }
            return boards;
        }

        public int RespawnBoss(string bossId, bool all = false)
        {
            int count = 0;
            foreach (var map in MapManager.Gi().Maps.Values)
            {
                var z1 = map.GetZone(1);
                if (z1 == null) continue;
                lock (z1.Monsters)
                {
                    foreach (var m in z1.Monsters.Where(x => TuTien2D_Server.Application.Handlers.Monster.BossSkillEngine.IsTrueBoss(x.Type)))
                    {
                        if (!all && !string.Equals(m.Id, bossId, StringComparison.OrdinalIgnoreCase)) continue;
                        m.Dead = false;
                        m.Hp = m.HpMax;
                        m.X = m.HomeX;
                        m.Y = m.HomeY;
                        m.TargetX = m.HomeX;
                        m.TargetY = m.HomeY;
                        m.State = "idle";
                        m.AggroUid = null;
                        m.RespawnAtMs = 0;
                        z1.ZoneHandler.Broadcast(Service.Spawn(m));
                        count++;
                        if (!all)
                        {
                            ClientManager.Gi().SendMessageCharacter(
                                Service.Toast($"[Boss Thế Giới] {m.Template.Name} vừa xuất hiện tại {map.Template.Name} (Khu 1)!"));
                        }
                    }
                }
            }
            if (all && count > 0)
            {
                ClientManager.Gi().SendMessageCharacter(
                    Service.Toast($"[Boss Thế Giới] Quản trị viên vừa triệu hồi toàn bộ {count} Boss trên thế giới!"));
            }
            if (count > 0) BroadcastBossBoard();
            return count;
        }

        public void BroadcastBossBoard()
        {
            var boards = GetBossBoards();
            if (boards.Count > 0)
            {
                ClientManager.Gi().SendMessageCharacter(Service.Bosses(boards));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using TuTien2D_Server.DatabaseManager.Player;

namespace TuTien2D_Server.Application.Threading
{
    /// <summary>
    /// Luồng cập nhật Bảng Xếp Hạng từ MySQL mỗi 30 giây (giống BXHRunTime.cs trong KHACHHANGVIP).
    /// </summary>
    public class BXHRunTime
    {
        private List<TopRankRow> _cachedTop = new();
        private readonly object _lock = new();
        private Thread _thread;

        public void Start()
        {
            RefreshNow();
            _thread = new Thread(() =>
            {
                while (Server.Gi().IsRunning)
                {
                    Thread.Sleep(30000);
                    if (!Server.Gi().IsRunning) break;
                    RefreshNow();
                }
            })
            { IsBackground = true, Name = "BXHRunTime" };
            _thread.Start();
        }

        public void RefreshNow()
        {
            try
            {
                var rows = CharacterDB.GetTopLeaderboard(20);
                lock (_lock) _cachedTop = rows;
                Handlers.Character.ChienBangHandler.TickSettlement();
            }
            catch (Exception ex)
            {
                Server.Gi().Logger.Debug("BXH refresh error: " + ex.Message);
            }
        }

        public List<TopRankRow> GetCachedTop()
        {
            lock (_lock) return new List<TopRankRow>(_cachedTop);
        }
    }
}

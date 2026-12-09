using System.Collections.Concurrent;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Clan;

namespace TuTien2D_Server.Application.Manager
{
    /// <summary>
    /// Quản lý Tông Môn (tương đương ClanManager.cs trong KHACHHANGVIP).
    /// </summary>
    public class SectManager
    {
        private static SectManager Instance;
        public static SectManager Gi() => Instance ??= new SectManager();

        public ConcurrentDictionary<int, Sect> Sects { get; } = new();

        public void LoadAll()
        {
            Sects.Clear();
            try
            {
                foreach (var s in SectDB.LoadAll())
                {
                    Sects[s.Id] = s;
                }
                Server.Gi().Logger.Print($"SectManager loaded {Sects.Count} sects.");
            }
            catch (System.Exception ex)
            {
                Server.Gi().Logger.Error("SectManager.LoadAll failed", ex);
            }
        }

        public Sect GetSect(int? sectId)
        {
            if (!sectId.HasValue) return null;
            return Sects.TryGetValue(sectId.Value, out var s) ? s : null;
        }
    }
}

using System.Collections.Generic;

namespace TuTien2D_Server.Model.Clan
{
    public class SectMember
    {
        public string Uid { get; set; }
        public string Name { get; set; }
        public string Role { get; set; } = "truyen_nhan";
        public string Realm { get; set; } = "pham_nhan";
        public long Contribution { get; set; }
    }

    /// <summary>
    /// Tông môn (tương đương Clan.cs trong KHACHHANGVIP).
    /// </summary>
    public class Sect
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Phe { get; set; } = "chinh_dao";
        public string LeaderUid { get; set; }
        public int Level { get; set; } = 1;
        public long Exp { get; set; }
        public string Slogan { get; set; } = "";
        public string Emblem { get; set; } = "kiem";
        public long CreatedAtMs { get; set; } = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public List<SectMember> Members { get; set; } = new();
    }
}

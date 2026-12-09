using System.Collections.Generic;

namespace TuTien2D_Server.Model.Clan
{
    public class SectMember
    {
        public string Uid { get; set; }
        public string Name { get; set; }
        public string Role { get; set; } = "de_tu";
        public string Realm { get; set; } = "pham_nhan";
    }

    /// <summary>
    /// Tông môn (tương đương Clan.cs trong KHACHHANGVIP).
    /// </summary>
    public class Sect
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Phe { get; set; } = "chinh";
        public string LeaderUid { get; set; }
        public int Level { get; set; } = 1;
        public long Exp { get; set; }
        public string Slogan { get; set; } = "";
        public List<SectMember> Members { get; set; } = new();
    }
}

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using TuTien2D_Server.Model.Clan;

namespace TuTien2D_Server.DatabaseManager.Player
{
    /// <summary>
    /// Truy vấn MySQL bảng `sects` (tương đương ClanDB.cs trong KHACHHANGVIP).
    /// </summary>
    public static class SectDB
    {
        public static List<Sect> LoadAll()
        {
            var list = new List<Sect>();
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT `id`, `name`, `phe`, `leader_id`, `level`, `exp`, `slogan`, `members_json` FROM `sects`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var membersRaw = r.GetString("members_json");
                list.Add(new Sect
                {
                    Id = r.GetInt32("id"),
                    Name = r.GetString("name"),
                    Phe = r.GetString("phe"),
                    LeaderUid = r.GetInt32("leader_id").ToString(),
                    Level = r.GetInt32("level"),
                    Exp = r.GetInt64("exp"),
                    Slogan = r.GetString("slogan"),
                    Members = JsonConvert.DeserializeObject<List<SectMember>>(membersRaw) ?? new()
                });
            }
            return list;
        }

        public static Sect Create(string name, string phe, string leaderUid, string leaderName, string leaderRealm)
        {
            var sect = new Sect
            {
                Name = name,
                Phe = string.IsNullOrEmpty(phe) ? "chinh" : phe,
                LeaderUid = leaderUid,
                Level = 1,
                Exp = 0,
                Slogan = "Tu tiên vấn đạo",
                Members = new List<SectMember>
                {
                    new SectMember { Uid = leaderUid, Name = leaderName, Role = "tong_chu", Realm = leaderRealm }
                }
            };
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO `sects` (`name`, `phe`, `leader_id`, `level`, `exp`, `slogan`, `members_json`)
                VALUES (@n, @p, @l, 1, 0, @s, @m);
                SELECT LAST_INSERT_ID();";
            cmd.Parameters.AddWithValue("@n", sect.Name);
            cmd.Parameters.AddWithValue("@p", sect.Phe);
            cmd.Parameters.AddWithValue("@l", int.TryParse(sect.LeaderUid, out var lid) ? lid : 0);
            cmd.Parameters.AddWithValue("@s", sect.Slogan);
            cmd.Parameters.AddWithValue("@m", JsonConvert.SerializeObject(sect.Members));
            sect.Id = Convert.ToInt32(cmd.ExecuteScalar());
            return sect;
        }

        public static void Update(Sect sect)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE `sects` SET `level`=@lv, `exp`=@exp, `slogan`=@s, `members_json`=@m WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@lv", sect.Level);
            cmd.Parameters.AddWithValue("@exp", sect.Exp);
            cmd.Parameters.AddWithValue("@s", sect.Slogan ?? "");
            cmd.Parameters.AddWithValue("@m", JsonConvert.SerializeObject(sect.Members));
            cmd.Parameters.AddWithValue("@id", sect.Id);
            cmd.ExecuteNonQuery();
        }
    }
}

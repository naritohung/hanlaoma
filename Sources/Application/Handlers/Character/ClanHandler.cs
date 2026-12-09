using System;
using System.Linq;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager.Player;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Quản lý Tông Môn (Sect/Clan) phía Server (giống ClanHandler.cs trong KHACHHANGVIP).
    /// </summary>
    public static class ClanHandler
    {
        public static void PushSectState(CharModel ch, string why = "sync")
        {
            if (ch == null) return;
            var sect = SectManager.Gi().GetSect(ch.SectId);
            if (sect == null)
            {
                ch.Player?.Session?.SendMessage(Service.Sect(new { act = "state", tong = (object)null, why }));
                return;
            }
            ch.Player?.Session?.SendMessage(Service.Sect(new
            {
                act = "state",
                why,
                tong = new
                {
                    id = sect.Id,
                    name = sect.Name,
                    phe = sect.Phe,
                    level = sect.Level,
                    exp = sect.Exp,
                    slogan = sect.Slogan,
                    leaderId = sect.LeaderUid,
                    members = sect.Members.Select(m => new
                    {
                        id = m.Uid,
                        name = m.Name,
                        role = m.Role,
                        realm = m.Realm,
                        online = ClientManager.Gi().GetCharacter(m.Uid) != null
                    }).ToList()
                }
            }));
        }

        public static void HandleSectChat(CharModel ch, int rid, string text)
        {
            text = (text ?? "").Trim();
            if (string.IsNullOrEmpty(text))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tin nhắn trống."));
                return;
            }
            if (text.Length > 240) text = text.Substring(0, 240);
            var sect = SectManager.Gi().GetSect(ch.SectId);
            if (sect == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi chưa gia nhập tông môn."));
                return;
            }

            var msg = Service.Sect(new { act = "chat", id = ch.Uid, name = ch.Name, role = ch.SectRole ?? "de_tu", text });
            foreach (var m in sect.Members)
            {
                ClientManager.Gi().GetCharacter(m.Uid)?.Player?.Session?.SendMessage(msg);
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleCreateSect(CharModel ch, int rid, string name, string phe)
        {
            name = (name ?? "").Trim();
            if (ch.SectId.HasValue)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi đã ở trong tông môn rồi."));
                return;
            }
            if (name.Length < 3 || name.Length > 24)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tên tông môn từ 3 đến 24 ký tự."));
                return;
            }
            const int createCost = 500;
            if (ch.Stones < createCost)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {createCost} Linh Thạch để lập tông môn."));
                return;
            }
            try
            {
                var sect = SectDB.Create(name, phe, ch.Uid, ch.Name, ch.RealmId);
                ch.Stones -= createCost;
                ch.SectId = sect.Id;
                ch.SectRole = "tong_chu";
                SectManager.Gi().Sects[sect.Id] = sect;
                Item.ItemHandler.EnsureObj(ch.SaveData, "flags")["co_tong_mon"] = true;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
                CharacterDB.Update(ch);
                PushSectState(ch, "create");
                ch.CharacterHandler.PushState("sect_create");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã sáng lập tông môn {sect.Name}!"));
            }
            catch (Exception ex)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tên tông môn đã tồn tại hoặc lỗi DB: " + ex.Message));
            }
        }
    }
}

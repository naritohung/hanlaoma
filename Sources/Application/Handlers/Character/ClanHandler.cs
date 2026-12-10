using System;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Clan;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Quản lý Tông Môn (Sect/Clan) phía Server:
    /// - Mua Tông Môn Lệnh tại Tông Môn Quản Sự (10.000 Linh Thạch -> +1 `tong_mon_lenh`).
    /// - Lập Tông Môn yêu cầu: Đạt Trúc Cơ Sơ Kỳ (`truc_co_1`) + 1 Tông Môn Lệnh (trừ khỏi túi đồ khi lập).
    /// - Đồng bộ đầy đủ dữ liệu SectUI (`tong`, `lap`, `phe`, `quy`, `nangCap`, `thanhVien`).
    /// </summary>
    public static class ClanHandler
    {
        public const string RequiredRealmId = "truc_co_1";
        public const string TokenItemId = "tong_mon_lenh";
        public const int RequiredTokenCount = 1;
        public const int TokenBuyPriceStones = 10_000;

        public static string NormalizeRole(string role)
        {
            var low = (role ?? "").Trim().ToLowerInvariant();
            if (low == "tong_chu" || low == "leader") return "tong_chu";
            if (low == "truong_lao" || low == "elder") return "truong_lao";
            return "truyen_nhan";
        }

        public static string GetCapName(int level) => level switch
        {
            >= 3 => "Đại Tông Môn",
            2 => "Trung Lưu Tông Môn",
            _ => "Tiểu Tông Phái"
        };

        public static int GetCapMaxMembers(int level) => level switch
        {
            >= 3 => 50,
            2 => 30,
            _ => 15
        };

        public static string GetPheName(string phe)
        {
            return SectDB.NormalizePhe(phe) == "ma_dao" ? "Ma Đạo" : "Chính Đạo";
        }

        public static object[] BuildPheList() => new object[]
        {
            new
            {
                id = "chinh_dao",
                ten = "Chính Đạo",
                cham = "Ngự khí trừ ma, lấy chúng sinh làm gốc",
                mo = "Tu theo chính pháp: thân thể vững vàng, chịu đòn bền hơn người. Đệ tử xưng Truyền Nhân, tông chủ xưng Tông Chủ.",
                chuc = new { tong_chu = "Tông Chủ", truong_lao = "Trưởng Lão", truyen_nhan = "Truyền Nhân" },
                buff = new[] { "+2% Khí Huyết tối đa" }
            },
            new
            {
                id = "ma_dao",
                ten = "Ma Đạo",
                cham = "Nghịch thiên đoạt mệnh, mạnh được yếu thua",
                mo = "Tu theo ma công: ra tay nặng hơn người, đổi lại thân pháp không lấy gì làm dày. Đệ tử xưng Ma Đồ, tông chủ xưng Ma Chủ.",
                chuc = new { tong_chu = "Ma Chủ", truong_lao = "Hộ Pháp", truyen_nhan = "Ma Đồ" },
                buff = new[] { "+2% Công" }
            }
        };

        public static int GetTokenCount(CharModel ch)
        {
            if (ch == null) return 0;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                return ItemHandler.GetBagCount(bag, TokenItemId);
            }
        }

        public static object BuildCreateConditions(CharModel ch)
        {
            var cache = Cache.Gi();
            bool hasRealm = cache.MeetsRealmRequirement(ch.RealmId, RequiredRealmId);
            string curRealmName = cache.GetRealm(ch.RealmId)?.Name ?? ch.RealmId ?? "Phàm Nhân";
            string reqRealmName = cache.GetRealm(RequiredRealmId)?.Name ?? "Trúc Cơ Sơ Kỳ";
            int tokenCount = GetTokenCount(ch);
            bool hasToken = tokenCount >= RequiredTokenCount;

            var dauDaDung = SectManager.Gi().Sects.Values
                .Select(s => string.IsNullOrWhiteSpace(s.Emblem) ? "kiem" : s.Emblem)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return new
            {
                du = hasRealm && hasToken,
                dong = new object[]
                {
                    new
                    {
                        ten = "Cảnh giới",
                        coText = curRealmName,
                        canText = reqRealmName,
                        du = hasRealm
                    },
                    new
                    {
                        ten = "Tông Môn Lệnh",
                        co = tokenCount,
                        can = RequiredTokenCount,
                        du = hasToken
                    }
                },
                gia = new
                {
                    linhThach = 0,
                    lenh = RequiredTokenCount
                },
                dauDaDung
            };
        }

        public static object BuildSectPayload(Sect sect, CharModel viewer)
        {
            if (sect == null) return null;
            string phe = SectDB.NormalizePhe(sect.Phe);
            int cap = Math.Clamp(sect.Level, 1, 3);
            int tran = GetCapMaxMembers(cap);
            string chucCuaToi = "truyen_nhan";
            if (viewer != null)
            {
                if (sect.LeaderUid == viewer.Uid) chucCuaToi = "tong_chu";
                else
                {
                    var mem = sect.Members.FirstOrDefault(m => m.Uid == viewer.Uid);
                    chucCuaToi = NormalizeRole(mem?.Role ?? viewer.SectRole);
                }
            }

            long myContrib = 0;
            if (viewer != null)
            {
                var mem = sect.Members.FirstOrDefault(m => m.Uid == viewer.Uid);
                if (mem != null) myContrib = mem.Contribution;
            }

            var thanhVien = sect.Members.Select(m => new
            {
                id = m.Uid,
                ten = m.Name,
                name = m.Name,
                chuc = NormalizeRole(m.Role),
                role = NormalizeRole(m.Role),
                canhGioi = m.Realm,
                realm = m.Realm,
                congHien = m.Contribution,
                online = ClientManager.Gi().GetCharacter(m.Uid) != null
            }).ToList();

            bool isMaxCap = cap >= 3;
            int nextCap = Math.Min(3, cap + 1);
            long needExp = cap == 1 ? 5000 : 20000;
            bool canUpgrade = !isMaxCap && sect.Exp >= needExp;

            return new
            {
                id = sect.Id,
                ten = sect.Name,
                name = sect.Name,
                phe,
                pheTen = GetPheName(phe),
                cap,
                level = cap,
                capTen = GetCapName(cap),
                exp = sect.Exp,
                slogan = sect.Slogan ?? "",
                khauHieu = sect.Slogan ?? "",
                bieuTuong = string.IsNullOrWhiteSpace(sect.Emblem) ? "kiem" : sect.Emblem,
                taoLuc = sect.CreatedAtMs,
                tongChu = sect.LeaderUid,
                leaderId = sect.LeaderUid,
                chucCuaToi,
                tranThanhVien = tran,
                thanhVien,
                members = thanhVien,
                quy = new
                {
                    linhThach = sect.Exp,
                    kinhNghiem = sect.Exp,
                    congHien = myContrib
                },
                nangCap = new
                {
                    het = isMaxCap,
                    du = canUpgrade,
                    capMoi = nextCap,
                    dong = isMaxCap
                        ? Array.Empty<object>()
                        : new object[]
                        {
                            new { ten = "Quỹ Tông Môn", co = sect.Exp, can = needExp, du = sect.Exp >= needExp }
                        }
                },
                don = Array.Empty<object>(),
                moTaBuff = Array.Empty<string>()
            };
        }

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
                tong = BuildSectPayload(sect, ch)
            }));
        }

        public static void HandleBuySectToken(CharModel ch, int rid)
        {
            if (ch == null) return;
            if (ch.Stones < TokenBuyPriceStones)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false,
                    $"Không đủ Linh Thạch! Cần {TokenBuyPriceStones:N0} Linh Thạch để mua Tông Môn Lệnh."));
                return;
            }

            lock (ch.InventoryLock)
            {
                if (!ItemHandler.CanAddItem(ch, TokenItemId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy, không thể chứa thêm Tông Môn Lệnh."));
                    return;
                }
                ch.Stones -= TokenBuyPriceStones;
                ItemHandler.AddBagItem(ch, TokenItemId, 1, isBound: true);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("sect_buy_token");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã mua 1 Tông Môn Lệnh (-{TokenBuyPriceStones:N0} Linh Thạch)!"));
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

            var msg = Service.Sect(new { act = "chat", id = ch.Uid, name = ch.Name, role = NormalizeRole(ch.SectRole), text });
            foreach (var m in sect.Members)
            {
                ClientManager.Gi().GetCharacter(m.Uid)?.Player?.Session?.SendMessage(msg);
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleCreateSect(CharModel ch, int rid, string name, string phe, string slogan = "", string emblem = "kiem")
        {
            name = (name ?? "").Trim();
            if (ch.SectId.HasValue)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi đã ở trong tông môn rồi."));
                return;
            }
            if (name.Length < 2 || name.Length > 20)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tên tông môn phải từ 2 đến 20 ký tự."));
                return;
            }

            // 1. Kiểm tra điều kiện cảnh giới: đạt Trúc Cơ Sơ Kỳ trở lên
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, RequiredRealmId))
            {
                string reqName = Cache.Gi().GetRealm(RequiredRealmId)?.Name ?? "Trúc Cơ Sơ Kỳ";
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false,
                    $"Cần đạt cảnh giới {reqName} trở lên mới có thể lập tông môn."));
                return;
            }

            // 2. Kiểm tra trùng tên tông môn
            if (SectManager.Gi().Sects.Values.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Tên tông môn \"{name}\" đã tồn tại."));
                return;
            }

            // 3. Kiểm tra và trừ 1 Tông Môn Lệnh trong túi đồ
            bool consumed = false;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                if (ItemHandler.GetBagCount(bag, TokenItemId) < RequiredTokenCount)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false,
                        "Cần có 1 Tông Môn Lệnh trong túi đồ để lập tông môn (có thể mua tại Tông Môn Quản Sự)."));
                    return;
                }
                consumed = ItemHandler.ConsumeBagItem(ch, TokenItemId, RequiredTokenCount, consumeBoundFirst: true);
            }

            if (!consumed)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không thể trừ Tông Môn Lệnh trong túi đồ."));
                return;
            }

            try
            {
                var sect = SectDB.Create(name, phe, ch.Uid, ch.Name, ch.RealmId, slogan, emblem);
                ch.SectId = sect.Id;
                ch.SectRole = "tong_chu";
                SectManager.Gi().Sects[sect.Id] = sect;
                ItemHandler.EnsureObj(ch.SaveData, "flags")["co_tong_mon"] = true;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
                CharacterDB.Update(ch);

                var tongPayload = BuildSectPayload(sect, ch);
                PushSectState(ch, "create");
                ch.CharacterHandler.PushState("sect_create");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                    toast: $"Đã sáng lập tông môn {sect.Name}! (-1 Tông Môn Lệnh)",
                    extra: new Dictionary<string, object>
                    {
                        ["tong"] = tongPayload
                    }));
            }
            catch (Exception ex)
            {
                // Hoàn trả Tông Môn Lệnh nếu lỗi DB
                ItemHandler.AddBagItem(ch, TokenItemId, RequiredTokenCount, isBound: true);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tên tông môn đã tồn tại hoặc lỗi DB: " + ex.Message));
            }
        }
    }
}

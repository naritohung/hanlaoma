using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Xử lý mở rộng toàn bộ các lệnh RPC của client (Inspect, Phong Vân BXH, Tông Môn mở rộng,
    /// Đạo Hữu, Ngoại Trang, Danh Hiệu, Cờ Chiến, Thiết lập phím, Hoạt Động, Sự Kiện, Đột Phá Chiêu...).
    /// </summary>
    public static class FeatureHandler
    {
        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd.StartsWith("vc.", StringComparison.OrdinalIgnoreCase))
                return VanCanHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("khoiloi.", StringComparison.OrdinalIgnoreCase))
                return KhoiLoiHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("linhsung.", StringComparison.OrdinalIgnoreCase))
                return LinhSungHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("thanbinh.", StringComparison.OrdinalIgnoreCase))
                return ThanBinhHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("hacthi.", StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("daugia.", StringComparison.OrdinalIgnoreCase))
                return HacThiHandler.TryHandle(ch, rid, cmd, args);

            // Đợt 2: Phó Bản Hư Thiên Điện, Lam Lăng, Vết Nứt Không Gian, Tranh Đoạt Linh Thụ
            if (cmd.StartsWith("huthien.", StringComparison.OrdinalIgnoreCase))
                return HuThienHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("lamlang.", StringComparison.OrdinalIgnoreCase))
                return LamLangHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("hmc.", StringComparison.OrdinalIgnoreCase))
                return HuyetMaCocHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("vetnut.", StringComparison.OrdinalIgnoreCase))
                return VetNutHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("linhthu.", StringComparison.OrdinalIgnoreCase))
                return LinhThuHandler.TryHandle(ch, rid, cmd, args);

            // Đợt 3: Phong Địa Tranh Bia, Huyền Không Cổ Viện (Tâm Ma), Vận Tiêu, Thiên Lao, Tán Tu Chiến Bảng
            if (cmd.StartsWith("phongdia.", StringComparison.OrdinalIgnoreCase))
                return PhongDiaHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("tamma.", StringComparison.OrdinalIgnoreCase))
                return TamMaHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("vantieu.", StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("thienlao.", StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("chienbang.", StringComparison.OrdinalIgnoreCase))
                return WorldActivityHandler.TryHandle(ch, rid, cmd, args);

            // Đợt 4: Tam Lộ Tranh Phong 5v5, Vạn Hoang Chiến Trường, Tông Môn Chiến, Đại Hội Tu Tiên
            if (cmd.StartsWith("tamlo.", StringComparison.OrdinalIgnoreCase))
                return TamLoHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("chientruong.", StringComparison.OrdinalIgnoreCase))
                return ChienTruongHandler.TryHandle(ch, rid, cmd, args);
            if (cmd.StartsWith("tmc.", StringComparison.OrdinalIgnoreCase))
                return TournamentHandler.TryHandleTmc(ch, rid, cmd, args);
            if (cmd.StartsWith("daihoi.", StringComparison.OrdinalIgnoreCase))
                return TournamentHandler.TryHandleDaiHoiCmd(ch, rid, cmd, args);

            var h = ch.CharacterHandler;
            switch (cmd)
            {
                // === 1. Xem thông tin người chơi (player.inspect) ===
                case "player.inspect":
                    HandleInspect(ch, rid, args.Value<string>("targetId") ?? args.Value<string>("id"));
                    return true;

                // === 2. Bảng Xếp Hạng Phong Vân (xephang.xem / xephang.tusi) ===
                case "xephang.xem":
                    HandleLeaderboard(ch, rid);
                    return true;
                case "xephang.tusi":
                    HandleLeaderboardPlayer(ch, rid, args.Value<string>("ten"));
                    return true;

                // === 3. Tông Môn mở rộng (sect.*) ===
                case "sect.xem":
                    HandleSectView(ch, rid);
                    return true;
                case "sect.danhSach":
                    HandleSectList(ch, rid, args);
                    return true;
                case "sect.lap":
                    ClanHandler.HandleCreateSect(
                        ch, rid,
                        args.Value<string>("ten") ?? args.Value<string>("name"),
                        args.Value<string>("phe"),
                        args.Value<string>("slogan") ?? args.Value<string>("khauHieu") ?? "",
                        args.Value<string>("bieuTuong") ?? "kiem");
                    return true;
                case "sect.xinVao":
                    HandleSectJoin(ch, rid, args.Value<int?>("sectId") ?? args.Value<int?>("id") ?? 0);
                    return true;
                case "sect.roi":
                    HandleSectLeave(ch, rid, disband: false);
                    return true;
                case "sect.giaiTan":
                    HandleSectLeave(ch, rid, disband: true);
                    return true;
                case "sect.dongGop":
                    HandleSectDonate(ch, rid, args.Value<int?>("so") ?? args.Value<int?>("amount") ?? 100);
                    return true;
                case "sect.muaLenh":
                    ClanHandler.HandleBuySectToken(ch, rid);
                    return true;
                case "sect.nangCap":
                case "sect.sua":
                case "sect.moi":
                case "sect.traLoiMoi":
                case "sect.huyDon":
                    h.SendMessage(Service.Ack(rid, true, toast: "Đã cập nhật Tông Môn."));
                    ClanHandler.PushSectState(ch, cmd);
                    return true;
                case "sect.nv.xem":
                    h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                    {
                        ["nv"] = new { cay = 0, mucTieu = 5, xong = false, thuong = 120 }
                    }));
                    return true;
                case "sect.nv.chatCay":
                    ch.Exp += 25 * DatabaseManager.Manager.gI().ExpUp;
                    ch.Stones += 15 * DatabaseManager.Manager.gI().StoneUp;
                    ch.Dirty = true;
                    h.PushState("sect_nv");
                    h.SendMessage(Service.Ack(rid, true, toast: "Hoàn thành chặt linh mộc Tông Môn (+25 Đạo Hạnh, +15 Linh Thạch)!"));
                    return true;

                // === 4. Đạo Hữu & Kẻ Thù ===
                case "daoHuu.xem":
                    HandleDaoHuuView(ch, rid);
                    return true;
                case "daoHuu.moi":
                case "daoHuu.traLoi":
                case "daoHuu.xoa":
                    HandleDaoHuuMutate(ch, rid, cmd, args);
                    return true;
                case "keThu":
                    h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["ds"] = new List<object>() }));
                    return true;

                // === 5. Mua / Đổi Ngoại Trang (appearance.buy) ===
                case "appearance.buy":
                    HandleAppearanceBuy(ch, rid, args.Value<string>("field"), args.Value<string>("value"));
                    return true;

                // === 6. Danh Hiệu ===
                case "danhHieu":
                case "danhHieu.mo":
                    HandleDanhHieu(ch, rid, cmd, args);
                    return true;

                // === 7. Cờ Chiến ===
                case "coChien":
                    {
                        var mau = (args.Value<string>("mau") ?? "").Trim();
                        ch.SaveData["coChien"] = mau;
                        ch.Dirty = true;
                        string label = string.IsNullOrEmpty(mau) ? "Đã hạ cờ chiến." : $"Đã phất cờ chiến ({mau}).";
                        h.SendMessage(Service.Ack(rid, true, toast: label, extra: new Dictionary<string, object> { ["co"] = mau }));
                        return true;
                    }

                // === 8. Lưu thiết lập thanh chiêu / vòng cung H J K L ===
                case "pref.thanhChieu":
                case "pref.vongCung":
                    ch.SaveData[cmd] = args.DeepClone();
                    ch.Dirty = true;
                    h.SendMessage(Service.Ack(rid, true));
                    return true;

                // === 9. Đột phá bí tịch / chiêu thức ===
                case "dotpha.chieu":
                    HandleSkillBreakthrough(ch, rid, args);
                    return true;

                // === 10. Quay Thần Binh ===
                case "thanbinh.quay":
                    HandleThanBinhSpin(ch, rid);
                    return true;

                // === 11. Hoạt Động / Sự Kiện / Linh Sủng / Chiến Bảng / Đấu Giá / Tàn Niên / Hồn ===
                case "hoatdong.xem":
                    h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                    {
                        ["serverTime"] = ServerUtils.CurrentTimeMillis(),
                        ["items"] = new List<object>(),
                        ["ds"] = new List<object>(),
                        ["bosses"] = Server.Gi().BossRun?.GetBossBoards() ?? new List<object>()
                    }));
                    return true;

                case "sukien.xem":
                    h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                    {
                        ["suKien"] = new List<object>(),
                        ["ds"] = new List<object>(),
                        ["expUp"] = DatabaseManager.Manager.gI().ExpUp,
                        ["stoneUp"] = DatabaseManager.Manager.gI().StoneUp
                    }));
                    return true;

                case "tanNien.xem":
                    h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                    {
                        ["diem"] = ch.SaveData.Value<int?>("tanNienDiem") ?? 0,
                        ["moc"] = new List<object>(),
                        ["ds"] = new List<object>()
                    }));
                    return true;

                case "hon.thinhPhien":
                    HandleHonThinh(ch, rid, "ma");
                    return true;
                case "hon.thinhHap":
                    HandleHonThinh(ch, rid, "chinh");
                    return true;
                case "hon.thinhHoan":
                    HandleHonThinh(ch, rid, "the");
                    return true;
                case "hon.thinhThu":
                    HandleHonThinh(ch, rid, "nho");
                    return true;
                case "hon.thinhNiemChau":
                    HandleHonThinh(ch, rid, "thien");
                    return true;
                case "hon.thinhKet":
                    HandleHonThinh(ch, rid, "hop");
                    return true;
                case "hon.thinhChau":
                    HandleHonThinh(ch, rid, "huyet");
                    return true;
                case "hon.thinhHoLo":
                    HandleHonThinh(ch, rid, "doc");
                    return true;
                case "hon.luyen":
                    HandleHonLuyen(ch, rid, args);
                    return true;
                case "hon.traVat":
                    HandleHonTraVat(ch, rid);
                    return true;
                case "hon.doiDao":
                    HandleHonDoiDao(ch, rid, args);
                    return true;

                case "daiphu.thachDau":
                    DaiPhuDuelHandler.HandleStartBattle(ch, rid);
                    return true;
                case "tanNien.mua":
                    HandleTanNienBuy(ch, rid, args.Value<int?>("n") ?? 1);
                    return true;
                case "tanNien.ban":
                    HandleTanNienFire(ch, rid, args.Value<int?>("n") ?? 1);
                    return true;
                case "doilenh.doi":
                case "huy":
                case "email.soat":
                    h.SendMessage(Service.Ack(rid, true));
                    return true;

                case "gopy":
                case "khaosat.gui":
                    UserDB.InsertReport(ch.UserId, cmd, args.ToString(Newtonsoft.Json.Formatting.None));
                    h.SendMessage(Service.Ack(rid, true, toast: "Cảm ơn đạo hữu đã gửi góp ý!"));
                    return true;
            }

            // === Hệ thống Linh Căn (linhcan.*) ===
            if (cmd.StartsWith("linhcan.", StringComparison.OrdinalIgnoreCase))
                return LinhCanHandler.TryHandle(ch, rid, cmd, args);

            return false;
        }

        private static void HandleInspect(CharModel ch, int rid, string targetId)
        {
            if (string.IsNullOrWhiteSpace(targetId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không xác định được đạo hữu cần xem."));
                return;
            }

            var target = ClientManager.Gi().GetCharacter(targetId);
            if (target == null && int.TryParse(targetId, out int uidInt))
                target = CharacterDB.GetByUserId(uidInt);

            if (target == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đạo hữu không còn trong khu vực."));
                return;
            }

            object tongObj = null;
            if (target.SectId.HasValue && SectManager.Gi().Sects.TryGetValue(target.SectId.Value, out var sect))
            {
                tongObj = new { id = sect.Id, ten = sect.Name, phe = sect.Phe, cap = sect.Level, chuc = target.SectRole ?? "member" };
            }

            var targetRealm = Cache.Gi().GetRealm(target.RealmId);
            var myRealm = Cache.Gi().GetRealm(ch.RealmId);
            var inspect = new
            {
                id = target.Uid,
                name = target.Name,
                realm = target.RealmId,
                cfg = target.Appearance ?? new JObject(),
                equipment = target.SaveData["equipment"] ?? new JObject(),
                tong = tongObj,
                stats = new
                {
                    hp = target.Hp,
                    hpMax = target.HpMax,
                    mp = target.Mp,
                    mpMax = target.MpMax,
                    sp = targetRealm.SpMax,
                    spMax = targetRealm.SpMax,
                    bp = target.Bp,
                    bpMax = target.BpMax,
                    atk = target.GetAttackPower(),
                    exp = target.Exp,
                    kills = target.Kills
                }
            };

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["sp"] = myRealm.SpMax,
                ["inspect"] = inspect
            }));
        }

        private static long NextWeeklyResetMs(DayOfWeek targetDay, int hourVn)
        {
            var nowVn = DateTime.UtcNow.AddHours(7);
            int daysAhead = ((int)targetDay - (int)nowVn.DayOfWeek + 7) % 7;
            var target = new DateTime(nowVn.Year, nowVn.Month, nowVn.Day, hourVn, 0, 0).AddDays(daysAhead);
            if (target <= nowVn) target = target.AddDays(7);
            return new DateTimeOffset(target.AddHours(-7), TimeSpan.Zero).ToUnixTimeMilliseconds();
        }

        private static void HandleLeaderboard(CharModel ch, int rid)
        {
            var cache = Cache.Gi();
            var top = Server.Gi().BangXepHang.GetCachedTop()
                .OrderByDescending(r => cache.GetRealmIndex(r.RealmId))
                .ThenByDescending(r => r.Exp)
                .ToList();

            var tuSi = top.Select((r, idx) =>
            {
                var live = ClientManager.Gi().GetCharacter(r.Uid);
                object tongObj = null;
                if (live != null && live.SectId.HasValue && SectManager.Gi().Sects.TryGetValue(live.SectId.Value, out var sc))
                    tongObj = new { ten = sc.Name, bieuTuong = 0 };
                return new
                {
                    hang = idx + 1,
                    id = r.Uid,
                    ten = r.Name,
                    canhGioi = cache.GetRealm(r.RealmId).Name,
                    realm = r.RealmId,
                    exp = r.Exp,
                    stones = r.Stones,
                    kills = r.Kills,
                    tong = tongObj,
                    la = r.Uid == ch.Uid
                };
            }).ToList();

            var tongMon = SectManager.Gi().Sects.Values
                .OrderByDescending(s => s.Level).ThenByDescending(s => s.Exp)
                .Take(30)
                .Select((s, idx) =>
                {
                    var leader = s.Members.FirstOrDefault(m => m.Uid == s.LeaderUid)?.Name ?? "";
                    return new
                    {
                        hang = idx + 1,
                        id = s.Id,
                        ten = s.Name,
                        chu = leader,
                        so = s.Members.Count,
                        bieuTuong = 0,
                        phe = s.Phe ?? "chinh",
                        pheTen = string.Equals(s.Phe, "ma", StringComparison.OrdinalIgnoreCase) ? "Ma Đạo" : "Chính Đạo",
                        cap = s.Level,
                        capTen = $"Cấp {s.Level}",
                        uyDanh = s.Exp + s.Level * 500,
                        la = ch.SectId.HasValue && ch.SectId.Value == s.Id
                    };
                }).ToList();

            long chotCn22 = NextWeeklyResetMs(DayOfWeek.Sunday, 22);
            long chotCn23 = NextWeeklyResetMs(DayOfWeek.Sunday, 23);
            long chotT523 = NextWeeklyResetMs(DayOfWeek.Thursday, 23);

            var haSatList = top.Where(r => r.Kills > 0).OrderByDescending(r => r.Kills).Take(30).Select(r => new
            {
                ten = r.Name,
                diem = r.Kills,
                so = r.Kills,
                la = r.Uid == ch.Uid
            }).ToList();

            var bossList = top.Where(r => r.Kills > 0).OrderByDescending(r => r.Kills * 120L + r.Exp).Take(30).Select(r => new
            {
                ten = r.Name,
                dmg = r.Kills * 120L + r.Exp,
                la = r.Uid == ch.Uid
            }).ToList();

            var topLeader = tuSi.FirstOrDefault();
            var danhHieu = new Dictionary<string, object>();
            if (topLeader != null)
            {
                danhHieu["tusi"] = new { ten = topLeader.ten, la = topLeader.la };
            }
            if (bossList.Count > 0)
            {
                danhHieu["boss"] = new { ten = bossList[0].ten, la = bossList[0].la };
            }

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["tuSi"] = tuSi,
                ["tongMon"] = tongMon,
                ["boss"] = new { ds = bossList, chotLuc = chotCn22, ngoi = bossList.Count > 0 ? new { ten = bossList[0].ten } : null },
                ["haSat"] = new { ds = haSatList, chotLuc = chotT523 },
                ["dinh"] = new { ds = new List<object>(), chotLuc = chotT523 },
                ["chienTruong"] = new { ds = haSatList, chotLuc = chotCn23 },
                ["tmc"] = new { ds = new List<object>(), daQua = 1, chotLuc = chotCn23 },
                ["vetNut"] = new { ds = new List<object>(), chotLuc = chotCn23 },
                ["daiHoi"] = new { ds = new List<object>(), chotLuc = chotCn23 },
                ["danhHieu"] = danhHieu
            }));
        }

        private static void HandleLeaderboardPlayer(CharModel ch, int rid, string ten)
        {
            var cache = Cache.Gi();
            var top = Server.Gi().BangXepHang.GetCachedTop()
                .OrderByDescending(r => cache.GetRealmIndex(r.RealmId))
                .ThenByDescending(r => r.Exp)
                .ToList();

            int idx = top.FindIndex(r => string.Equals(r.Name, ten, StringComparison.OrdinalIgnoreCase));
            var row = idx >= 0 ? top[idx] : null;
            var live = !string.IsNullOrWhiteSpace(ten) ? ClientManager.Gi().GetCharacterByName(ten) : null;
            if (row == null && live == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không tìm thấy đạo hữu này trên bảng."));
                return;
            }

            string name = live?.Name ?? row.Name;
            string realmId = live?.RealmId ?? row.RealmId;
            long exp = live?.Exp ?? row.Exp;
            object tongObj = null;
            if (live != null && live.SectId.HasValue && SectManager.Gi().Sects.TryGetValue(live.SectId.Value, out var sc))
            {
                tongObj = new
                {
                    ten = sc.Name,
                    bieuTuong = 0,
                    chuc = live.SectRole == "leader" ? "Chưởng Môn" : "Đệ Tử",
                    pheTen = string.Equals(sc.Phe, "ma", StringComparison.OrdinalIgnoreCase) ? "Ma Đạo" : "Chính Đạo"
                };
            }

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["ten"] = name,
                ["hang"] = idx >= 0 ? idx + 1 : top.Count + 1,
                ["canhGioi"] = cache.GetRealm(realmId).Name,
                ["exp"] = exp,
                ["tong"] = tongObj,
                ["online"] = live != null
            }));
        }

        private static void HandleSectView(CharModel ch, int rid)
        {
            object tong = null;
            if (ch.SectId.HasValue && SectManager.Gi().Sects.TryGetValue(ch.SectId.Value, out var s))
            {
                tong = ClanHandler.BuildSectPayload(s, ch);
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["tong"] = tong,
                ["chat"] = new List<object>(),
                ["phe"] = ClanHandler.BuildPheList(),
                ["lap"] = ClanHandler.BuildCreateConditions(ch)
            }));
        }

        private static void HandleSectList(CharModel ch, int rid, JObject args)
        {
            var tim = (args.Value<string>("tim") ?? "").Trim().ToLowerInvariant();
            var phe = (args.Value<string>("phe") ?? "").Trim().ToLowerInvariant();
            bool conCho = args.Value<bool?>("conCho") == true;
            var ds = SectManager.Gi().Sects.Values
                .Where(s => (string.IsNullOrEmpty(tim) || s.Name.ToLowerInvariant().Contains(tim)) &&
                            (string.IsNullOrEmpty(phe) || SectDB.NormalizePhe(s.Phe) == SectDB.NormalizePhe(phe)) &&
                            (!conCho || s.Members.Count < ClanHandler.GetCapMaxMembers(s.Level)))
                .Select(s =>
                {
                    int cap = Math.Clamp(s.Level, 1, 3);
                    int tran = ClanHandler.GetCapMaxMembers(cap);
                    string normPhe = SectDB.NormalizePhe(s.Phe);
                    return new
                    {
                        id = s.Id,
                        ten = s.Name,
                        phe = normPhe,
                        pheTen = ClanHandler.GetPheName(normPhe),
                        cap,
                        capTen = ClanHandler.GetCapName(cap),
                        bieuTuong = string.IsNullOrWhiteSpace(s.Emblem) ? "kiem" : s.Emblem,
                        so = s.Members.Count,
                        soThanhVien = s.Members.Count,
                        tran,
                        toiDa = tran,
                        slogan = s.Slogan ?? "",
                        khauHieu = s.Slogan ?? "",
                        daGuiDon = false
                    };
                }).ToList();

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["ds"] = ds,
                ["list"] = ds,
                ["phe"] = ClanHandler.BuildPheList()
            }));
        }

        private static void HandleSectJoin(CharModel ch, int rid, int sectId)
        {
            if (ch.SectId.HasValue)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi đã có Tông Môn rồi."));
                return;
            }
            if (!SectManager.Gi().Sects.TryGetValue(sectId, out var sect))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tông Môn không tồn tại."));
                return;
            }
            int maxMem = ClanHandler.GetCapMaxMembers(sect.Level);
            if (sect.Members.Count >= maxMem)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tông Môn đã đủ thành viên."));
                return;
            }
            ch.SectId = sect.Id;
            ch.SectRole = "truyen_nhan";
            sect.Members.RemoveAll(m => m.Uid == ch.Uid);
            sect.Members.Add(new Model.Clan.SectMember { Uid = ch.Uid, Name = ch.Name, Role = "truyen_nhan", Realm = ch.RealmId });
            SectDB.Update(sect);
            Item.ItemHandler.EnsureObj(ch.SaveData, "flags")["co_tong_mon"] = true;
            QuestHandler.TryAutoAdvance(ch);
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("sect_join");
            ClanHandler.PushSectState(ch, "join");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã gia nhập Tông Môn `{sect.Name}`!"));
        }

        private static void HandleSectLeave(CharModel ch, int rid, bool disband = false)
        {
            if (!ch.SectId.HasValue)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi chưa gia nhập Tông Môn nào."));
                return;
            }
            int oldSectId = ch.SectId.Value;
            if (SectManager.Gi().Sects.TryGetValue(oldSectId, out var sect))
            {
                if (disband && sect.LeaderUid == ch.Uid)
                {
                    var memberUids = sect.Members.Select(m => m.Uid).ToList();
                    SectManager.Gi().Sects.TryRemove(oldSectId, out _);
                    try { SectDB.Delete(oldSectId); } catch { }
                    foreach (var muid in memberUids)
                    {
                        var mc = ClientManager.Gi().GetCharacter(muid);
                        if (mc != null && mc.Uid != ch.Uid)
                        {
                            mc.SectId = null;
                            mc.SectRole = null;
                            CharacterDB.Update(mc);
                            ClanHandler.PushSectState(mc, "disband");
                            mc.CharacterHandler.PushState("sect_disband");
                        }
                    }
                }
                else
                {
                    sect.Members.RemoveAll(m => m.Uid == ch.Uid);
                    if (sect.Members.Count == 0)
                    {
                        SectManager.Gi().Sects.TryRemove(oldSectId, out _);
                        try { SectDB.Delete(oldSectId); } catch { }
                    }
                    else
                    {
                        SectDB.Update(sect);
                    }
                }
            }
            ch.SectId = null;
            ch.SectRole = null;
            CharacterDB.Update(ch);
            ClanHandler.PushSectState(ch, disband ? "disband" : "leave");
            ch.CharacterHandler.PushState(disband ? "sect_disband" : "sect_leave");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: disband ? "Đã giải tán Tông Môn." : "Đã rời khỏi Tông Môn."));
        }

        private static void HandleSectDonate(CharModel ch, int rid, int amount)
        {
            amount = Math.Clamp(amount, 10, 50000);
            if (!ch.SectId.HasValue || !SectManager.Gi().Sects.TryGetValue(ch.SectId.Value, out var sect))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi chưa gia nhập Tông Môn."));
                return;
            }
            if (ch.Stones < amount)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không đủ Linh Thạch để đóng góp."));
                return;
            }
            ch.Stones -= amount;
            sect.Exp += amount;
            var mem = sect.Members.FirstOrDefault(m => m.Uid == ch.Uid);
            if (mem != null) mem.Contribution += amount;
            SectDB.Update(sect);
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ClanHandler.PushSectState(ch, "donate");
            ch.CharacterHandler.PushState("sect_donate");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã đóng góp {amount} Linh Thạch cho `{sect.Name}`!"));
        }

        private static void HandleDaoHuuView(CharModel ch, int rid)
        {
            var ds = ch.SaveData["daoHuu"] as JArray ?? new JArray();
            var list = ds.Select(x =>
            {
                var id = x.Value<string>("id") ?? "";
                var live = ClientManager.Gi().GetCharacter(id);
                return new
                {
                    id,
                    ten = live?.Name ?? x.Value<string>("ten") ?? "Đạo hữu",
                    online = live != null,
                    mapId = live?.MapId ?? "",
                    canhGioi = live?.RealmId ?? x.Value<string>("realm") ?? "pham_nhan"
                };
            }).ToList();

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["ds"] = list,
                ["loiMoi"] = new List<object>()
            }));
        }

        private static void HandleDaoHuuMutate(CharModel ch, int rid, string cmd, JObject args)
        {
            var ds = ch.SaveData["daoHuu"] as JArray ?? new JArray();
            var targetId = args.Value<string>("targetId") ?? args.Value<string>("id") ?? "";
            if (cmd == "daoHuu.xoa")
            {
                var found = ds.FirstOrDefault(x => x.Value<string>("id") == targetId);
                if (found != null) ds.Remove(found);
                ch.SaveData["daoHuu"] = ds;
                ch.Dirty = true;
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã xóa khỏi sổ Đạo Hữu."));
                return;
            }
            var target = ClientManager.Gi().GetCharacter(targetId);
            if (target != null && !ds.Any(x => x.Value<string>("id") == target.Uid))
            {
                ds.Add(new JObject { ["id"] = target.Uid, ["ten"] = target.Name, ["realm"] = target.RealmId });
                ch.SaveData["daoHuu"] = ds;
                ch.Dirty = true;
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: target != null ? $"Đã kết giao Đạo Hữu với {target.Name}!" : "Đã gửi lời mời Đạo Hữu."));
        }

        private static void HandleAppearanceBuy(CharModel ch, int rid, string field, string value)
        {
            field = (field ?? "").Trim();
            value = (value ?? "").Trim();
            if (string.IsNullOrWhiteSpace(field) || string.IsNullOrWhiteSpace(value))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu thông tin ngoại hình."));
                return;
            }
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "outfit", "hair", "hairColor", "beard", "skin", "shoes", "gender", "eyeColor", "face"
            };
            if (!allowed.Contains(field))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Mục ngoại hình không hợp lệ."));
                return;
            }

            const int cost = 100;
            lock (ch.InventoryLock)
            {
                ch.Appearance ??= new JObject();
                string currentVal = ch.Appearance.Value<string>(field) ?? "";
                if (string.Equals(currentVal, value, StringComparison.Ordinal))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang dùng mẫu ngoại hình này rồi."));
                    return;
                }
                if (ch.Stones < cost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ {cost} Linh Thạch để đổi ngoại hình."));
                    return;
                }
                ch.Stones -= cost;
                ch.Appearance[field] = value;
                if (string.IsNullOrWhiteSpace(ch.Appearance.Value<string>("name")))
                    ch.Appearance["name"] = ch.Name;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("appearance");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi ngoại hình (-{cost} Linh Thạch)!", extra: new Dictionary<string, object>
            {
                ["field"] = field,
                ["value"] = value,
                ["cost"] = cost,
                ["stones"] = ch.Stones,
                ["appearance"] = ch.Appearance
            }));
        }

        private static void HandleTanNienBuy(CharModel ch, int rid, int qty)
        {
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 50);
            const int unitPrice = 10_000;
            long total = (long)unitPrice * qty;
            lock (ch.InventoryLock)
            {
                if (ch.Stones < total)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {total:N0})."));
                    return;
                }
                if (!ItemHandler.AddBagItem(ch, "phao_hoa_tan_nien", qty, isBound: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }
                ch.Stones -= total;
                ch.Dirty = true;
            }
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("tan_nien_mua");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã mua Pháo Hoa Tân Niên ×{qty} (-{total:N0} LT)!"));
        }

        private static void HandleTanNienFire(CharModel ch, int rid, int qty)
        {
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 10);
            int totalFired = 0;
            lock (ch.InventoryLock)
            {
                if (!ItemHandler.ConsumeBagItem(ch, "phao_hoa_tan_nien", qty, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không đủ Pháo Hoa Tân Niên trong túi."));
                    return;
                }
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                totalFired = (flags.Value<int?>("tan_nien_2027_ban") ?? 0) + qty;
                flags["tan_nien_2027_ban"] = totalFired;
                ch.SaveData["tanNienDiem"] = (ch.SaveData.Value<int?>("tanNienDiem") ?? 0) + qty;
                ch.Dirty = true;
            }
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("tan_nien_ban");
            ch.Zone?.ZoneHandler.Broadcast(Service.Act(new { id = ch.Uid, k = "phao_hoa_tan_nien", x = ch.X, y = ch.Y, n = qty }));
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã bắn {qty} quả Pháo Hoa Tân Niên! (Tổng: {totalFired})", extra: new Dictionary<string, object>
            {
                ["n"] = qty,
                ["tong"] = totalFired
            }));
        }

        private static void HandleDanhHieu(CharModel ch, int rid, string cmd, JObject args)
        {
            var id = (args.Value<string>("id") ?? args.Value<string>("itemId") ?? "").Trim();
            ch.SaveData["danhHieu"] = id;
            ch.Dirty = true;
            ch.CharacterHandler.PushState("danh_hieu");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: string.IsNullOrEmpty(id) ? "Đã tháo danh hiệu." : "Đã trang bị danh hiệu!"));
        }

        private static void HandleSkillBreakthrough(CharModel ch, int rid, JObject args)
        {
            var skillId = (args.Value<string>("skillId") ?? args.Value<string>("id") ?? "").Trim();
            if (string.IsNullOrEmpty(skillId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu mã bí tịch cần đột phá."));
                return;
            }

            var cfg = RatesConfigStore.Get().SkillUpgrade;
            bool isAdmin = ch.Player?.IsAdmin == true;
            if (!isAdmin && !string.IsNullOrEmpty(cfg.RequireRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, cfg.RequireRealm))
            {
                var reqR = Cache.Gi().GetRealm(cfg.RequireRealm);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt {reqR.Name} để đột phá kỹ năng."));
                return;
            }

            var fl = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var levels = ch.SaveData["skillTiers"] as JObject ?? new JObject();
            var dpc = fl["dot_pha_chieu"] as JObject ?? new JObject();
            var dpcC = dpc["c"] as JObject ?? new JObject();
            var entry = dpcC[skillId] as JObject ?? new JObject();

            int cur = Math.Max(levels.Value<int?>(skillId) ?? 0, entry.Value<int?>("t") ?? 0);
            int maxTier = Math.Clamp(cfg.MaxOpenTier, 1, 10);
            if (cur >= maxTier)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Chiêu thức đã đạt mức tối đa (Tầng {maxTier})."));
                return;
            }

            int targetTier = cur + 1;
            var tierCfg = cfg.Tiers.FirstOrDefault(t => t.Tier == targetTier)
                ?? new SkillTierCfg { Tier = targetTier, CostStones = 500 * targetTier, SuccessRatePct = Math.Max(25, 105 - targetTier * 8), RequireRealm = "truc_co_1" };

            if (!isAdmin && !string.IsNullOrEmpty(tierCfg.RequireRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, tierCfg.RequireRealm))
            {
                var reqR = Cache.Gi().GetRealm(tierCfg.RequireRealm);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Đột phá Tầng {targetTier} cần đạt {reqR.Name}."));
                return;
            }

            int cost = Math.Max(0, tierCfg.CostStones);
            if (!isAdmin && ch.Stones < cost)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {cost:N0} Linh Thạch để đột phá Tầng {targetTier}."));
                return;
            }

            if (!isAdmin && cfg.ConsumeMaterials && tierCfg.Materials != null && tierCfg.Materials.Count > 0)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                foreach (var mat in tierCfg.Materials)
                {
                    if (ItemHandler.GetBagCount(bag, mat.Id) < mat.Qty)
                    {
                        string matName = Cache.Gi().Items.TryGetValue(mat.Id, out var mt) ? mt.Name : mat.Id;
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu {matName} x{mat.Qty} để đột phá Tầng {targetTier}."));
                        return;
                    }
                }
                foreach (var mat in tierCfg.Materials)
                    ItemHandler.ConsumeBagItem(ch, mat.Id, mat.Qty, consumeBoundFirst: true);
            }

            if (cost > 0 && ch.Stones >= cost)
                ch.Stones -= cost;

            int failCount = Math.Max(0, entry.Value<int?>("h") ?? 0);
            bool baoDam = cfg.PityMax > 0 && failCount >= cfg.PityMax;
            bool success = isAdmin || baoDam || (ServerUtils.RandomDouble() * 100.0 < Math.Clamp(tierCfg.SuccessRatePct, 1, 100));

            int finalTier = cur;
            int newFailCount = failCount;
            if (success)
            {
                finalTier = targetTier;
                newFailCount = 0;
                if (finalTier >= 1) fl["dot_pha_chieu_1"] = true;
            }
            else
            {
                newFailCount = failCount + 1;
            }

            levels[skillId] = finalTier;
            ch.SaveData["skillTiers"] = levels;
            entry["t"] = finalTier;
            entry["h"] = newFailCount;
            dpcC[skillId] = entry;
            dpc["c"] = dpcC;
            dpc["n"] = (dpc.Value<int?>("n") ?? 0) + 1;
            fl["dot_pha_chieu"] = dpc;

            if (success) QuestHandler.TryAutoAdvance(ch);
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("skill_breakthrough");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: success
                    ? $"Đột phá bí tịch lên Tầng {finalTier} thành công{(baoDam ? " (Thiên Đạo Bù Đắp)" : "")}!"
                    : $"Đột phá Tầng {targetTier} thất bại ({newFailCount}/{cfg.PityMax} điểm Bù Đắp).",
                extra: new Dictionary<string, object>
                {
                    ["tang"] = finalTier,
                    ["thanh"] = success,
                    ["thanhCong"] = success,
                    ["baoDam"] = baoDam,
                    ["h"] = newFailCount,
                    ["gia"] = cost
                }));
        }

        private static void HandleThanBinhSpin(CharModel ch, int rid)
        {
            var cfg = RatesConfigStore.Get().ThanBinh;
            int cost = Math.Max(0, cfg.Cost);
            int pityMax = Math.Max(1, cfg.PityMax);
            bool isAdmin = ch.Player?.IsAdmin == true;

            if (!isAdmin && !string.IsNullOrEmpty(cfg.RequireRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, cfg.RequireRealm))
            {
                var reqR = Cache.Gi().GetRealm(cfg.RequireRealm);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {reqR.Name} trở lên để quay Thần Binh Luân."));
                return;
            }
            if (!isAdmin && cost > 0 && ch.Stones < cost)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {cost:N0} Linh Thạch để quay Thần Binh."));
                return;
            }

            var itemsDb = Cache.Gi().Items;
            var validPool = (cfg.Entries ?? new List<ThanBinhEntryCfg>())
                .Where(p => p.Id == "bi_an" || itemsDb.ContainsKey(p.Id))
                .ToList();

            if (validPool.Count == 0)
            {
                foreach (var it in itemsDb.Values.Where(i => string.Equals(i.Slot, "vu_khi", StringComparison.OrdinalIgnoreCase)))
                    validPool.Add(new ThanBinhEntryCfg { Id = it.Id, Bac = "so", Weight = 10 });
            }
            if (validPool.Count == 0)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa có dữ liệu Thần Binh."));
                return;
            }

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var tbState = flags["than_binh"] as JObject ?? new JObject();
            int bd = Math.Max(0, tbState.Value<int?>("bd") ?? 0);
            int totalSpins = Math.Max(0, tbState.Value<int?>("n") ?? 0) + 1;
            bool baoDam = (bd + 1) >= pityMax;

            var rollPool = baoDam
                ? validPool.Where(p => p.Bac == "trung" || p.Bac == "hau").ToList()
                : validPool;
            if (rollPool.Count == 0) rollPool = validPool;

            int totalWeight = rollPool.Sum(p => Math.Max(1, p.Weight));
            int roll = ServerUtils.RandomNumber(0, Math.Max(1, totalWeight));
            var picked = rollPool[rollPool.Count - 1];
            foreach (var entry in rollPool)
            {
                roll -= Math.Max(1, entry.Weight);
                if (roll < 0) { picked = entry; break; }
            }

            string slotKey = picked.Id;
            string actualItemId = picked.Id;
            if (picked.Id == "bi_an")
            {
                var validBiAn = (cfg.BiAnPool ?? new List<WeightedItemCfg>())
                    .Where(b => itemsDb.ContainsKey(b.Id))
                    .ToList();
                if (validBiAn.Count > 0)
                {
                    int bw = validBiAn.Sum(x => Math.Max(1, x.Weight));
                    int br = ServerUtils.RandomNumber(0, Math.Max(1, bw));
                    actualItemId = validBiAn[validBiAn.Count - 1].Id;
                    foreach (var b in validBiAn)
                    {
                        br -= Math.Max(1, b.Weight);
                        if (br < 0) { actualItemId = b.Id; break; }
                    }
                }
                else
                {
                    actualItemId = validPool.First(p => p.Id != "bi_an").Id;
                }
            }

            if (cost > 0 && ch.Stones >= cost)
                ch.Stones -= cost;

            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            var bound = ItemHandler.EnsureObj(ch.SaveData, "bound");
            bool alreadyOwned = ItemHandler.GetBagCount(bag, actualItemId) > 0 || ItemHandler.GetBoundCount(bound, actualItemId) > 0;
            if (!alreadyOwned && ch.SaveData["equipment"] is JObject eq)
            {
                foreach (var prop in eq.Properties())
                {
                    if (string.Equals(prop.Value?.ToString(), actualItemId, StringComparison.Ordinal))
                    {
                        alreadyOwned = true;
                        break;
                    }
                }
            }

            int refund = 0;
            if (alreadyOwned)
            {
                refund = picked.Id == "bi_an" ? Math.Max(0, cfg.BiAnRefund) : Math.Max(0, cfg.DupRefund);
                ch.Stones += refund;
            }
            else
            {
                ItemHandler.AddBagItem(ch, actualItemId, 1);
            }

            bd = (picked.Bac == "trung" || picked.Bac == "hau") ? 0 : bd + 1;
            tbState["bd"] = bd;
            tbState["n"] = totalSpins;
            flags["than_binh"] = tbState;

            string displayName = itemsDb.TryGetValue(actualItemId, out var tpl) ? tpl.Name : actualItemId;
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("thanbinh");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: alreadyOwned
                    ? $"Thần Binh Luân: {displayName} (đã có, hoàn {refund:N0} Linh Thạch)!"
                    : $"Chúc mừng rút trúng Thần Binh: {displayName}!",
                extra: new Dictionary<string, object>
                {
                    ["id"] = actualItemId,
                    ["itemId"] = actualItemId,
                    ["o"] = slotKey,
                    ["bac"] = picked.Bac,
                    ["name"] = displayName,
                    ["bd"] = bd,
                    ["n"] = totalSpins,
                    ["baoDam"] = baoDam,
                    ["dup"] = alreadyOwned,
                    ["refund"] = refund,
                    ["khoa"] = false,
                    ["stones"] = ch.Stones
                }));
        }

        // =========================================================================
        // HỆ THỐNG 8 HỆ TU (Quỷ / Kiếm / Thể / Nho / Thiền / Mị / Huyết / Độc)
        // =========================================================================
        private sealed record DaoDef(
            string Key, string TenDao, string Phe,
            string VatId, string VatName,
            string BayId, string BayName,
            string MaleAo, string FemaleAo);

        private const int HON_THINH_COST = 4444;
        private const int HON_TRAN_MAX = 5;

        private static readonly Dictionary<string, DaoDef> DaoDefs = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ma"] = new("ma", "Quỷ Tu", "ma", "hon_phien", "Quỷ Phiên", "am_hon", "Âm Hồn", "quy_tu_nam_u_minh", "quy_tu_nu_u_hon"),
            ["chinh"] = new("chinh", "Kiếm Tu", "chinh", "kiem_hap", "Tụ Linh Kiếm Hạp", "kiem_linh", "Kiếm Linh", "kiem_tu_nam_thanh_tieu", "kiem_tu_nu_nguyet_lam"),
            ["the"] = new("the", "Thể Tu", "chinh", "thiet_hoan", "Trấn Thân Thiết Hoàn", "quyen_anh", "Quyền Ảnh", "the_tu_nam", "the_tu_nu_toc_dai"),
            ["nho"] = new("nho", "Nho Tu", "chinh", "van_khuc_thu", "Văn Khúc Thư", "mac_tu", "Mặc Tự", "hao_nhien_nho_bao", "nho_tu_nu_thanh_truc"),
            ["thien"] = new("thien", "Thiền Tu", "chinh", "bo_de_niem_chau", "Bồ Đề Niệm Châu", "bo_de_diep", "Bồ Đề Diệp", "kim_cang_the_bao", "the_tu_nu_kim_cang"),
            ["hop"] = new("hop", "Mị Tu", "ma", "hong_loan_ket", "Hồng Loan Kết", "mi_diep", "Mị Điệp", "mi_tu_nam_huyen_diep", "mi_tu_diep_vu"),
            ["huyet"] = new("huyet", "Huyết Tu", "ma", "huyet_phach_chau", "Huyết Phách Châu", "huyet_hon", "Huyết Hồn", "huyet_tu_dao_bao", "huyet_tu_nu_huyet_nguyet"),
            ["doc"] = new("doc", "Độc Tu", "ma", "van_doc_ho_lo", "Vạn Độc Hồ Lô", "thuc_kim_trung", "Thực Kim Trùng", "doc_tu_nam", "doc_tu_nu")
        };

        private static readonly (string ItemId, int Qty)[][] MaLuyenRecipes =
        {
            new[] { ("pham_hon", 80) },
            new[] { ("pham_hon", 90), ("oan_hon", 20) },
            new[] { ("pham_hon", 100), ("oan_hon", 30), ("tu_si_hon", 1), ("thu_hon_3", 1) },
            new[] { ("pham_hon", 100), ("oan_hon", 40), ("tu_si_hon", 4), ("thu_hon_4", 1) },
            new[] { ("pham_hon", 1000), ("oan_hon", 100), ("tu_si_hon", 10), ("thu_hon_6", 5) }
        };

        private static readonly (string ItemId, int Qty)[][] ChinhLuyenRecipes =
        {
            new[] { ("chinh_khi", 80) },
            new[] { ("chinh_khi", 90), ("hiep_nghia_lenh", 20) },
            new[] { ("chinh_khi", 100), ("hiep_nghia_lenh", 30), ("tru_ma_lenh", 1), ("thu_hon_3", 1) },
            new[] { ("chinh_khi", 100), ("hiep_nghia_lenh", 40), ("tru_ma_lenh", 4), ("thu_hon_4", 1) },
            new[] { ("chinh_khi", 1000), ("hiep_nghia_lenh", 100), ("tru_ma_lenh", 10), ("thu_hon_6", 5) }
        };

        public static string DetectCurrentDao(CharModel ch, string preferredDao = null)
        {
            if (ch?.SaveData == null) return "";
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");

            if (!string.IsNullOrWhiteSpace(preferredDao))
            {
                string prefKey = preferredDao.Trim().ToLowerInvariant();
                if (DaoDefs.TryGetValue(prefKey, out var prefDef) && ItemHandler.GetBagCount(bag, prefDef.VatId) > 0)
                    return prefDef.Key;
            }

            string savedDao = (ch.SaveData.Value<string>("dao") ?? "").Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(savedDao) && DaoDefs.TryGetValue(savedDao, out var savedDef) && ItemHandler.GetBagCount(bag, savedDef.VatId) > 0)
                return savedDef.Key;

            foreach (var kv in DaoDefs)
            {
                if (ItemHandler.GetBagCount(bag, kv.Value.VatId) > 0)
                    return kv.Key;
            }
            return "";
        }

        public static (string DaoKey, int BayCount) GetDaoKeyAndBayCount(CharModel ch)
        {
            if (ch?.SaveData == null) return ("", 0);
            string daoKey = DetectCurrentDao(ch);
            if (string.IsNullOrEmpty(daoKey) || !DaoDefs.TryGetValue(daoKey, out var def))
                return ("", 0);
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            int bayCount = Math.Clamp(ItemHandler.GetBagCount(bag, def.BayId), 0, HON_TRAN_MAX);
            return (daoKey, bayCount);
        }

        public static Dictionary<string, object> BuildHonState(CharModel ch, bool includeAct = false)
        {
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            int Cnt(string id) => ItemHandler.GetBagCount(bag, id);

            string curDao = DetectCurrentDao(ch);
            bool isMa = curDao == "ma" || curDao == "hop" || curDao == "huyet" || curDao == "doc";
            int nghiep = ch.SaveData.Value<int?>("satNghiep") ?? 0;

            var obj = new Dictionary<string, object>
            {
                ["ttMo"] = 1,
                ["hhMo"] = 1,
                ["nhMo"] = 1,
                ["htMo"] = 1,
                ["dcMo"] = 1,
                ["tnMo"] = 1,
                ["dao"] = curDao,
                ["maDao"] = isMa ? 1 : 0,
                ["phien"] = Cnt("hon_phien") > 0 ? 1 : 0,
                ["am"] = Cnt("am_hon"),
                ["dang"] = 0,
                ["tran"] = HON_TRAN_MAX,
                ["pham"] = Cnt("pham_hon"),
                ["oan"] = Cnt("oan_hon"),
                ["tuSi"] = Cnt("tu_si_hon"),
                ["thu3"] = Cnt("thu_hon_3"),
                ["thu4"] = Cnt("thu_hon_4"),
                ["thu6"] = Cnt("thu_hon_6"),
                ["nghiep"] = nghiep,
                ["moc"] = new { tenDo = 100, tamMa = 300, phanPhe = 500 },
                ["hap"] = Cnt("kiem_hap") > 0 ? 1 : 0,
                ["kl"] = Cnt("kiem_linh"),
                ["tranKl"] = HON_TRAN_MAX,
                ["ck"] = Cnt("chinh_khi"),
                ["hn"] = Cnt("hiep_nghia_lenh"),
                ["tm"] = Cnt("tru_ma_lenh"),
                ["hoan"] = Cnt("thiet_hoan") > 0 ? 1 : 0,
                ["qa"] = Cnt("quyen_anh"),
                ["tranQa"] = HON_TRAN_MAX,
                ["ket"] = Cnt("hong_loan_ket") > 0 ? 1 : 0,
                ["md"] = Cnt("mi_diep"),
                ["tranMd"] = HON_TRAN_MAX,
                ["thu"] = Cnt("van_khuc_thu") > 0 ? 1 : 0,
                ["mc"] = Cnt("mac_tu"),
                ["tranMc"] = HON_TRAN_MAX,
                ["chau"] = Cnt("huyet_phach_chau") > 0 ? 1 : 0,
                ["hy"] = Cnt("huyet_hon"),
                ["tranHy"] = HON_TRAN_MAX,
                ["hoLo"] = Cnt("van_doc_ho_lo") > 0 ? 1 : 0,
                ["tk"] = Cnt("thuc_kim_trung"),
                ["tranTk"] = HON_TRAN_MAX,
                ["niemChau"] = Cnt("bo_de_niem_chau") > 0 ? 1 : 0,
                ["bd"] = Cnt("bo_de_diep"),
                ["tranBd"] = HON_TRAN_MAX
            };
            if (includeAct) obj["act"] = "phien";
            return obj;
        }

        public static void PushHonState(CharModel ch)
        {
            if (ch?.Player?.Session == null) return;
            ch.CharacterHandler.SendMessage(new Message("hon", BuildHonState(ch, includeAct: true)));
        }

        private static object GrantAndEquipDaoRobe(CharModel ch, DaoDef def)
        {
            string gender = string.Equals(ch.Appearance?.Value<string>("gender"), "female", StringComparison.OrdinalIgnoreCase)
                ? "female"
                : "male";
            string aoId = gender == "female" ? def.FemaleAo : def.MaleAo;
            if (string.IsNullOrEmpty(aoId) || !Cache.Gi().Items.ContainsKey(aoId))
                return null;

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var prevAoFlag = flags["aoDao"] as JObject;
            string prevAoId = prevAoFlag?.Value<string>("id") ?? "";
            bool prevThem = (prevAoFlag?.Value<int?>("them") ?? 0) != 0;
            string truoc = prevAoFlag?.Value<string>("truoc") ?? "";

            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            var eq = ItemHandler.EnsureObj(ch.SaveData, "equipment");
            string curEquipped = eq["ao"]?.Type == JTokenType.String ? eq["ao"].Value<string>() : "";

            // Thu hồi áo đạo cũ (nếu là bản khóa được ban trước đó)
            if (!string.IsNullOrEmpty(prevAoId) && prevAoId != aoId && prevThem)
            {
                if (curEquipped == prevAoId)
                {
                    eq.Remove("ao");
                    curEquipped = "";
                }
                if (ItemHandler.GetBagCount(bag, prevAoId) > 0)
                    ItemHandler.ConsumeBagItem(ch, prevAoId, 1, consumeBoundFirst: true);
            }

            // Cất áo đang mặc vào túi (nếu không phải áo đạo cũ)
            if (!string.IsNullOrEmpty(curEquipped) && curEquipped != aoId)
            {
                if (curEquipped != prevAoId) truoc = curEquipped;
                ItemHandler.AddBagItem(ch, curEquipped, 1);
                eq.Remove("ao");
            }

            // Nếu đã có áo mới trong túi thì rút ra mặc, chưa có thì ban mới (khóa) và mặc luôn
            bool trao = false;
            if (eq["ao"]?.Value<string>() != aoId)
            {
                if (ItemHandler.GetBagCount(bag, aoId) > 0)
                    ItemHandler.ConsumeBagItem(ch, aoId, 1, consumeBoundFirst: true);
                else
                    trao = true;
                eq["ao"] = aoId;
            }

            flags["aoDao"] = new JObject
            {
                ["dao"] = def.Key,
                ["id"] = aoId,
                ["them"] = trao || (prevAoId == aoId && prevThem) ? 1 : 0,
                ["truoc"] = truoc
            };
            ch.RecalculateStats(refill: false);
            return new { id = aoId, trao, mac = true };
        }

        private static void HandleHonThinh(CharModel ch, int rid, string daoKey)
        {
            if (!DaoDefs.TryGetValue(daoKey, out var def))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hệ tu không hợp lệ."));
                return;
            }

            bool isAdmin = ch.Player?.IsAdmin == true;
            if (!isAdmin && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa tới Trúc Cơ."));
                return;
            }

            object aoObj = null;
            lock (ch.InventoryLock)
            {
                string curDao = DetectCurrentDao(ch);
                if (!string.IsNullOrEmpty(curDao))
                {
                    if (string.Equals(curDao, def.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Đã có {def.VatName}."));
                        return;
                    }
                    string otherVat = DaoDefs.TryGetValue(curDao, out var o) ? o.VatName : curDao;
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Còn mang {otherVat} (chỉ theo một đạo)."));
                    return;
                }

                if (ch.Stones < HON_THINH_COST)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu Linh Thạch (cần {HON_THINH_COST:N0})."));
                    return;
                }

                if (!ItemHandler.AddBagItem(ch, def.VatId, 1, isBound: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }

                string oldDaoForCb = ch.SaveData.Value<string>("dao") ?? "";
                ch.Stones -= HON_THINH_COST;
                ch.SaveData["dao"] = def.Key;
                ch.SaveData["phe"] = def.Phe;
                ChienBangHandler.OnChangeDao(ch, oldDaoForCb, def.Key);
                aoObj = GrantAndEquipDaoRobe(ch, def);
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("hon_thinh");
            PushHonState(ch);
            ch.BroadcastVisualUpdate();

            var honState = BuildHonState(ch);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã thỉnh {def.VatName} — chính thức nhập {def.TenDao}!",
                extra: new Dictionary<string, object>
                {
                    ["hon"] = honState,
                    ["cost"] = HON_THINH_COST,
                    ["stones"] = ch.Stones,
                    ["ao"] = aoObj
                }));
        }

        private static void HandleHonLuyen(CharModel ch, int rid, JObject args = null)
        {
            DaoDef def;
            int nextIdx;
            int totalAfter;
            string preferredDao = args?.Value<string>("dao");

            lock (ch.InventoryLock)
            {
                string curDao = DetectCurrentDao(ch, preferredDao);
                if (string.IsNullOrEmpty(curDao) || !DaoDefs.TryGetValue(curDao, out def))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa có tín vật của đạo nào trong túi."));
                    return;
                }

                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                int curCount = ItemHandler.GetBagCount(bag, def.BayId);
                nextIdx = curCount + 1;
                if (nextIdx > HON_TRAN_MAX)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Đã luyện đủ {HON_TRAN_MAX}/{HON_TRAN_MAX} {def.BayName}."));
                    return;
                }

                var recipes = def.Phe == "ma" ? MaLuyenRecipes : ChinhLuyenRecipes;
                var reqs = recipes[Math.Clamp(nextIdx - 1, 0, recipes.Length - 1)];
                foreach (var (itemId, qty) in reqs)
                {
                    int have = ItemHandler.GetBagCount(bag, itemId);
                    if (have < qty)
                    {
                        string itemName = Cache.Gi().Items.TryGetValue(itemId, out var it) ? it.Name : itemId;
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu {qty - have} {itemName}."));
                        return;
                    }
                }

                // Trừ toàn bộ nguyên liệu tương ứng khỏi túi đồ (ưu tiên trừ đồ khóa trước)
                foreach (var (itemId, qty) in reqs)
                {
                    if (!ItemHandler.ConsumeBagItem(ch, itemId, qty, consumeBoundFirst: true))
                    {
                        string itemName = Cache.Gi().Items.TryGetValue(itemId, out var it) ? it.Name : itemId;
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không thể trừ {qty} {itemName} từ túi đồ."));
                        return;
                    }
                }

                ItemHandler.AddBagItem(ch, def.BayId, 1, isBound: true);
                ch.SaveData["dao"] = def.Key;
                ch.SaveData["phe"] = def.Phe;
                totalAfter = ItemHandler.GetBagCount(bag, def.BayId);
                ch.RecalculateStats(refill: false);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("hon_luyen");
            PushHonState(ch);

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Nâng cấp thành công! Đã luyện {def.BayName} thứ {nextIdx}/{HON_TRAN_MAX} (đã trừ nguyên liệu trong túi)!",
                extra: new Dictionary<string, object>
                {
                    ["hon"] = BuildHonState(ch),
                    ["conThu"] = nextIdx,
                    ["con"] = totalAfter
                }));
        }

        private static void HandleHonTraVat(CharModel ch, int rid)
        {
            DaoDef def;
            int lostBay;
            lock (ch.InventoryLock)
            {
                string curDao = DetectCurrentDao(ch);
                if (string.IsNullOrEmpty(curDao) || !DaoDefs.TryGetValue(curDao, out def))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa theo đạo nào."));
                    return;
                }

                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                int vatQty = ItemHandler.GetBagCount(bag, def.VatId);
                if (vatQty > 0) ItemHandler.ConsumeBagItem(ch, def.VatId, vatQty, consumeBoundFirst: true);

                lostBay = ItemHandler.GetBagCount(bag, def.BayId);
                if (lostBay > 0) ItemHandler.ConsumeBagItem(ch, def.BayId, lostBay, consumeBoundFirst: true);

                ch.SaveData.Remove("dao");
                ch.SaveData.Remove("phe");
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("hon_travat");
            PushHonState(ch);

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã trả {def.VatName}.",
                extra: new Dictionary<string, object>
                {
                    ["hon"] = BuildHonState(ch),
                    ["dao"] = def.Key,
                    ["mat"] = lostBay
                }));
        }

        private static void HandleHonDoiDao(CharModel ch, int rid, JObject args)
        {
            string sangKey = (args.Value<string>("sang") ?? args.Value<string>("dao") ?? args.Value<string>("phe") ?? "").Trim().ToLowerInvariant();
            if (!DaoDefs.TryGetValue(sangKey, out var newDef))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đạo đích không hợp lệ."));
                return;
            }

            string fromKey;
            int transferred = 0;
            object aoObj = null;

            lock (ch.InventoryLock)
            {
                fromKey = DetectCurrentDao(ch);
                if (string.IsNullOrEmpty(fromKey) || !DaoDefs.TryGetValue(fromKey, out var oldDef))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa theo đạo nào để chuyển."));
                    return;
                }
                if (string.Equals(fromKey, newDef.Key, StringComparison.OrdinalIgnoreCase))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Đã đang theo {newDef.TenDao}."));
                    return;
                }

                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                if (ItemHandler.GetBagCount(bag, "chuyen_dao_dan") <= 0)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có Chuyển Đạo Đan."));
                    return;
                }

                ItemHandler.ConsumeBagItem(ch, "chuyen_dao_dan", 1, consumeBoundFirst: true);

                int oldVatQty = ItemHandler.GetBagCount(bag, oldDef.VatId);
                if (oldVatQty > 0) ItemHandler.ConsumeBagItem(ch, oldDef.VatId, oldVatQty, consumeBoundFirst: true);
                if (ItemHandler.GetBagCount(bag, newDef.VatId) <= 0)
                    ItemHandler.AddBagItem(ch, newDef.VatId, 1, isBound: true);

                transferred = ItemHandler.GetBagCount(bag, oldDef.BayId);
                if (transferred > 0)
                {
                    ItemHandler.ConsumeBagItem(ch, oldDef.BayId, transferred, consumeBoundFirst: true);
                    ItemHandler.AddBagItem(ch, newDef.BayId, transferred, isBound: true);
                }

                string oldDaoSwitch = ch.SaveData.Value<string>("dao") ?? "";
                ch.SaveData["dao"] = newDef.Key;
                ch.SaveData["phe"] = newDef.Phe;
                ChienBangHandler.OnChangeDao(ch, oldDaoSwitch, newDef.Key);
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                flags["doiDaoLuc"] = ServerUtils.CurrentTimeMillis();
                aoObj = GrantAndEquipDaoRobe(ch, newDef);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("doi_dao");
            PushHonState(ch);
            ch.BroadcastVisualUpdate();

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã chuyển đạo thành công sang {newDef.TenDao}!",
                extra: new Dictionary<string, object>
                {
                    ["hon"] = BuildHonState(ch),
                    ["tu"] = fromKey,
                    ["sang"] = newDef.Key,
                    ["con"] = transferred,
                    ["ao"] = aoObj
                }));
        }
    }
}

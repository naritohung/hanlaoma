using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.Handlers.Skill;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Điều phối toàn bộ hành vi nhân vật sang các Handler chuyên trách phía Server
    /// (SkillHandler, ItemHandler, QuestHandler, FarmHandler, ClanHandler, PositionHandler).
    /// </summary>
    public class CharacterHandler
    {
        private readonly CharModel _ch;

        public CharacterHandler(CharModel ch)
        {
            _ch = ch;
        }

        public void SendMessage(Message msg) => _ch.Player?.Session?.SendMessage(msg);

        public void PushState(string reason = "sync", string act = null)
        {
            if (QuestHandler.TryAutoAdvance(_ch) > 0)
                _ch.Dirty = true;
            _ch.SyncFieldsToSaveData();
            SendMessage(Service.State(_ch.SaveData, reason, act));
            if (reason != "integrity" && reason != "hon_thinh" && reason != "hon_luyen" && reason != "hon_travat" && reason != "doi_dao")
            {
                if (!string.IsNullOrEmpty(FeatureHandler.DetectCurrentDao(_ch)))
                    FeatureHandler.PushHonState(_ch);
            }
        }

        public void HandleAttack(string targetId) => SkillHandler.HandleBasicAttack(_ch, targetId);

        public void HandleSkill(string skillId, string targetId, double? hx, double? hy) =>
            SkillHandler.HandleCastSkill(_ch, skillId, targetId, hx, hy);

        public void OnKillMonster(MonsterMap mob, int expGain, int stoneGain)
        {
            _ch.Kills++;
            _ch.Exp += expGain;
            _ch.Stones += stoneGain;
            QuestHandler.OnMonsterKilled(_ch, mob);
            _ch.Dirty = true;
            PushState("kill");

            if (TuTien2D_Server.Application.Handlers.Monster.BossSkillEngine.IsTrueBoss(mob.Type))
            {
                ClientManager.Gi().SendMessageCharacter(
                    Service.Toast($"[Thế Giới] Đạo hữu {_ch.Name} đã hạ gục {mob.Template.Name} tại {_ch.Zone?.Map?.Name}!")
                );
                Server.Gi().BossRun?.BroadcastBossBoard();
            }
        }

        public void TakeDamage(int dmg, string attackerId)
        {
            if (_ch.Downed) return;
            dmg = Math.Max(1, dmg);

            // Đạo Tính phòng thủ: Thiền Tu (Từ Bi) kháng 15% sát thương; Thể Tu (Kim Thân) phản 2% sát thương
            string curDao = FeatureHandler.DetectCurrentDao(_ch);
            if (curDao == "thien")
            {
                dmg = Math.Max(1, (int)Math.Round(dmg * 0.85));
            }
            else if (curDao == "the" && !string.IsNullOrEmpty(attackerId) && _ch.Zone != null)
            {
                int reflect = Math.Max(1, (int)Math.Round(dmg * 0.02));
                var atkMob = _ch.Zone.MonsterHandler.GetMonster(attackerId);
                if (atkMob != null && !atkMob.Dead)
                    _ch.Zone.MonsterHandler.DamageMonster(_ch, atkMob, reflect);
            }

            // 1. Hấp thụ bằng Hộ Thuẫn Phù trước
            long now = ServerUtils.CurrentTimeMillis();
            if (_ch.ShieldHp > 0 && _ch.ShieldUntilMs > now)
            {
                int sh = Math.Min(_ch.ShieldHp, dmg);
                _ch.ShieldHp -= sh;
                dmg -= sh;
            }

            // 2. Hấp thụ bằng Giáp (BP)
            if (dmg > 0 && _ch.Bp > 0)
            {
                int absorb = Math.Min(_ch.Bp, dmg);
                _ch.Bp -= absorb;
                dmg -= absorb;
            }

            _ch.Hp = Math.Max(0, _ch.Hp - dmg);
            SendMessage(Service.Hurt(_ch.Hp, _ch.Mp, _ch.Bp, dmg, attackerId));

            if (_ch.Hp <= 0)
            {
                _ch.Downed = true;
                _ch.DownedUntilMs = now + 30_000;
                if (_ch.DoSatUntilMs > now)
                {
                    _ch.DoSatUntilMs = 0;
                    SendMessage(Service.DoSat(new { act = "end", why = "downed" }));
                }
                DuelManager.Gi().OnKnockDown(_ch);
                if (!ChienBangHandler.IsChienBangMap(_ch.MapId)
                    && !DaiPhuDuelHandler.IsPlayerInMatch(_ch.Uid)
                    && !TournamentHandler.IsPlayerInDaiHoiMatch(_ch.Uid))
                {
                    SendMessage(Service.Down(leftSec: 30, lostExp: 0));
                }
            }
        }

        public void Revive(bool onSpot = false)
        {
            _ch.Downed = false;
            _ch.DownedUntilMs = 0;
            _ch.RecalculateStats(refill: true);

            if (onSpot)
            {
                // Hồi sinh tại chỗ: giữ nguyên tọa độ hiện tại của nhân vật, hồi 75% Khí Huyết / Linh Lực / Giáp
                _ch.Hp = Math.Max(1, (int)Math.Round(_ch.HpMax * 0.75));
                _ch.Mp = Math.Max(0, (int)Math.Round(_ch.MpMax * 0.75));
                _ch.Bp = Math.Max(0, (int)Math.Round(_ch.BpMax * 0.75));
                _ch.LastMoveAtMs = 0;
                _ch.Dirty = true;
                SendMessage(Service.Revived(_ch.X, _ch.Y, _ch.Hp, _ch.Mp, _ch.Bp, _ch.MapEpoch));
            }
            else
            {
                // Về làng (Chân Núi Tản Viên — đúng chuẩn HOME_MAP: "tan_vien")
                var homeMap = Cache.Gi().GetMap("tan_vien");
                int tile = Cache.Gi().TileSize;
                int spawnX = (homeMap?.Spawn?.Tx ?? 8) * tile + tile / 2;
                int spawnY = (homeMap?.Spawn?.Ty ?? 26) * tile + tile - 4;
                _ch.Fly = 0;
                _ch.IsMeditating = false;
                _ch.LastMoveAtMs = 0;
                _ch.Dirty = true;

                if (!string.Equals(_ch.MapId, "tan_vien", StringComparison.OrdinalIgnoreCase))
                {
                    MapManager.Gi().JoinMap(_ch, "tan_vien", 1, spawnX, spawnY, 0);
                }
                else
                {
                    _ch.X = spawnX;
                    _ch.Y = spawnY;
                }
                CharacterDB.Update(_ch);
                SendMessage(Service.Revived(_ch.X, _ch.Y, _ch.Hp, _ch.Mp, _ch.Bp, _ch.MapEpoch));
            }
        }

        private static readonly Dictionary<string, (string ItemId, int Qty)> BreakthroughPills =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["luyen_khi_2"]  = ("tu_khi_dan", 1),
                ["luyen_khi_3"]  = ("tu_khi_dan", 1),
                ["luyen_khi_4"]  = ("luyen_khi_dan", 1),
                ["luyen_khi_5"]  = ("luyen_khi_dan", 1),
                ["luyen_khi_6"]  = ("luyen_khi_dan", 1),
                ["luyen_khi_7"]  = ("pha_canh_dan", 1),
                ["luyen_khi_8"]  = ("pha_canh_dan", 1),
                ["luyen_khi_9"]  = ("pha_canh_dan", 1),
                ["luyen_khi_10"] = ("pha_canh_dan", 2),
                ["luyen_khi_11"] = ("pha_canh_dan", 2),
                ["luyen_khi_12"] = ("pha_canh_dan", 3),
                ["luyen_khi_13"] = ("truc_co_dan", 1),
                ["truc_co_1"]    = ("ngung_nguyen_dan", 1),
                ["truc_co_2"]    = ("dinh_co_dan", 1),
                ["truc_co_3"]    = ("hang_tran_dan", 1),
                ["gia_dan"]      = ("hang_tran_dan", 1)
            };

        // Khớp chính xác questStage trong bảng BREAKTHROUGH của client (ngăn nhảy cóc giai đoạn nhiệm vụ!)
        private static readonly Dictionary<string, int> BreakthroughMinQuestStage =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["luyen_khi_2"] = 12,
                ["luyen_khi_5"] = 14,
                ["truc_co_1"]   = 35,
                ["truc_co_2"]   = 38,
                ["truc_co_3"]   = 41,
                ["gia_dan"]     = 41
            };

        public void HandleBreakthrough(int rid = 0, bool useBaoMenh = false)
        {
            var cur = Cache.Gi().GetRealm(_ch.RealmId);
            bool isAdmin = _ch.Player?.IsAdmin == true;
            var flags = ItemHandler.EnsureObj(_ch.SaveData, "flags");

            // Phàm Nhân bắt buộc phải hoàn tất nghi thức Tẩy Tuỷ Phạt Mao (GĐ 4) trước khi phá quan
            if (string.Equals(_ch.RealmId, "pham_nhan", StringComparison.OrdinalIgnoreCase) && !isAdmin)
            {
                if (rid > 0) SendMessage(Service.Ack(rid, false, "Thân còn trọc khí, phải hoàn tất nghi thức Tẩy Tuỷ Phạt Mao trước đã."));
                return;
            }

            // Kiểm tra điều kiện giai đoạn nhiệm vụ tối thiểu của cửa quan (khớp client BREAKTHROUGH.questStage)
            if (!isAdmin && BreakthroughMinQuestStage.TryGetValue(_ch.RealmId ?? "", out int minStage))
            {
                int curStage = _ch.SaveData.Value<int?>("stage") ?? 0;
                if (curStage < minStage)
                {
                    if (rid > 0) SendMessage(Service.Ack(rid, false, $"Cần hoàn thành nhiệm vụ chính tuyến tới Giai đoạn {minStage} trước khi phá quan cửa này."));
                    return;
                }
            }

            // Các mốc cảnh giới bắt buộc phải qua Tâm Kiếp tại Tâm Cảnh (áp dụng cho cả người chơi lẫn Admin để test chuẩn!)
            bool needTrung = _ch.RealmId == "truc_co_1" && flags.Value<bool?>("thang_tam_kiep") != true;
            bool needHau = _ch.RealmId == "truc_co_2" && flags.Value<bool?>("thang_tam_kiep_hau_ky") != true;
            bool needKet = (_ch.RealmId == "truc_co_3" || _ch.RealmId == "gia_dan") && flags.Value<bool?>("thang_tam_kiep_ket_dan") != true;
            if (needTrung || needHau || needKet)
            {
                // Nếu bấm thẳng nút "Bắt Đầu Phá Quan" -> tự động đưa vào Tâm Cảnh đánh Bóng Quỷ Diện luôn!
                TamKiepHandler.HandleStartTamKiep(_ch, rid, new JObject { ["phu"] = false });
                return;
            }

            // Đột phá thành công từ Trúc Cơ Hậu Kỳ (truc_co_3) lên thẳng Kết Đan Sơ Kỳ (ket_dan_1), chỉ khi gieo hỏng mới rơi vào Giả Đan (gia_dan)!
            var next = string.Equals(_ch.RealmId, "truc_co_3", StringComparison.OrdinalIgnoreCase)
                ? Cache.Gi().GetRealm("ket_dan_1")
                : Cache.Gi().GetNextRealm(_ch.RealmId);
            if (next == null || string.Equals(next.Id, _ch.RealmId, StringComparison.OrdinalIgnoreCase))
            {
                if (rid > 0) SendMessage(Service.Ack(rid, false, "Đã đạt cảnh giới tối đa hiện tại."));
                return;
            }
            if (!isAdmin && _ch.Exp < cur.ExpMax)
            {
                if (rid > 0) SendMessage(Service.Ack(rid, false, $"Cần đủ {cur.ExpMax} Đạo Hạnh để đột phá."));
                return;
            }

            // Kiểm tra và tiêu thụ đan dược phá quan khớp 100% bảng BREAKTHROUGH của client & hướng dẫn bản gốc
            if (BreakthroughPills.TryGetValue(_ch.RealmId ?? "", out var pill))
            {
                bool needLinhChi = string.Equals(_ch.RealmId, "truc_co_3", StringComparison.OrdinalIgnoreCase)
                                   || string.Equals(_ch.RealmId, "gia_dan", StringComparison.OrdinalIgnoreCase);
                lock (_ch.InventoryLock)
                {
                    var bag = ItemHandler.EnsureObj(_ch.SaveData, "bag");
                    int have = ItemHandler.GetBagCount(bag, pill.ItemId);
                    if (have < pill.Qty)
                    {
                        if (!isAdmin)
                        {
                            string pillName = Cache.Gi().Items.TryGetValue(pill.ItemId, out var pt) ? pt.Name : pill.ItemId;
                            if (rid > 0) SendMessage(Service.Ack(rid, false, $"Cần {pill.Qty} {pillName} để phá quan lên {next.Name}."));
                            return;
                        }
                    }
                    if (needLinhChi && ItemHandler.GetBagCount(bag, "van_nien_linh_chi") < 1 && !isAdmin)
                    {
                        if (rid > 0) SendMessage(Service.Ack(rid, false, "Cần 1 Vạn Niên Linh Chi để phá quan Kết Đan."));
                        return;
                    }
                    if (have >= pill.Qty)
                        ItemHandler.ConsumeBagItem(_ch, pill.ItemId, pill.Qty, consumeBoundFirst: true);
                    if (needLinhChi && ItemHandler.GetBagCount(bag, "van_nien_linh_chi") >= 1)
                        ItemHandler.ConsumeBagItem(_ch, "van_nien_linh_chi", 1, consumeBoundFirst: true);
                }
            }

            // Tỉ lệ phá quan đại cảnh giới (Trúc Cơ / Hậu Kỳ / Kết Đan) có thể chỉnh trực tiếp trong Admin Panel!
            var btCfg = RatesConfigStore.Get().Breakthrough;
            double btRatePct = 100.0;
            int needPhu = 0;
            if (string.Equals(_ch.RealmId, "luyen_khi_13", StringComparison.OrdinalIgnoreCase))
            {
                needPhu = btCfg.TrucCoPhuQty;
                btRatePct = useBaoMenh ? btCfg.TrucCoPhuPct : btCfg.TrucCoNormalPct;
            }
            else if (string.Equals(_ch.RealmId, "truc_co_2", StringComparison.OrdinalIgnoreCase))
            {
                needPhu = btCfg.HauKyPhuQty;
                btRatePct = useBaoMenh ? btCfg.HauKyPhuPct : btCfg.HauKyNormalPct;
            }
            else if (string.Equals(_ch.RealmId, "truc_co_3", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(_ch.RealmId, "gia_dan", StringComparison.OrdinalIgnoreCase))
            {
                needPhu = btCfg.KetDanPhuQty;
                btRatePct = useBaoMenh ? btCfg.KetDanPhuPct : btCfg.KetDanNormalPct;
            }

            if (useBaoMenh && needPhu > 0 && !isAdmin)
            {
                lock (_ch.InventoryLock)
                {
                    if (!ItemHandler.ConsumeBagItem(_ch, "bao_menh_phu", needPhu, consumeBoundFirst: true))
                    {
                        if (rid > 0) SendMessage(Service.Ack(rid, false, $"Cần {needPhu} Bảo Mệnh Phù để gia tăng tỉ lệ phá quan."));
                        return;
                    }
                }
            }

            bool btSuccess = isAdmin || btRatePct >= 100.0 || (ServerUtils.RandomDouble() * 100.0 < Math.Clamp(btRatePct, 1, 100));
            if (!btSuccess)
            {
                bool fellToGiaDan = string.Equals(_ch.RealmId, "truc_co_3", StringComparison.OrdinalIgnoreCase);
                if (fellToGiaDan)
                {
                    _ch.RealmId = "gia_dan";
                    _ch.RecalculateStats(refill: true);
                }
                else
                {
                    _ch.Exp = Math.Max(0, (long)Math.Round(_ch.Exp * 0.7));
                }
                _ch.Dirty = true;
                CharacterDB.Update(_ch);
                SendMessage(Service.Cs(_ch));
                PushState("breakthrough_fail");
                if (rid > 0)
                {
                    SendMessage(Service.Ack(rid, true,
                        toast: fellToGiaDan ? "Kết Đan bất thành — ngưng thành Giả Đan!" : "Đột phá thất bại, đan khí tiêu tan!",
                        extra: new Dictionary<string, object>
                        {
                            ["success"] = false,
                            ["why"] = fellToGiaDan ? "Kết Đan bất thành — rơi vào Giả Đan." : "Đột phá thất bại.",
                            ["realm"] = _ch.RealmId,
                            ["linhCan"] = _ch.SaveData["linhCan"]?.ToString() ?? ""
                        }));
                }
                return;
            }

            _ch.Exp = Math.Max(0, _ch.Exp - cur.ExpMax);
            _ch.RealmId = next.Id;
            _ch.SaveData["lenCanhLuc"] = ServerUtils.CurrentTimeMillis();
            _ch.RecalculateStats(refill: true);
            QuestHandler.TryAutoAdvance(_ch);
            _ch.Dirty = true;
            CharacterDB.Update(_ch);

            SendMessage(Service.Cs(_ch));
            PushState("breakthrough", "tam_kiep_len");
            _ch.BroadcastVisualUpdate();
            if (rid > 0)
            {
                SendMessage(Service.Ack(rid, true,
                    toast: $"Đột phá thành công lên {next.Name}!",
                    extra: new Dictionary<string, object>
                    {
                        ["success"] = true,
                        ["realm"] = next.Id,
                        ["linhCan"] = _ch.SaveData["linhCan"]?.ToString() ?? ""
                    }));
            }
        }

        /// <summary>
        /// Định tuyến toàn bộ lệnh RPC `Gateway.cmd(cmd, args)` qua kiểm duyệt Server 100%.
        /// </summary>
        public void HandleRpcCommand(int rid, string cmd, JObject args)
        {
            if (string.IsNullOrWhiteSpace(cmd))
            {
                SendMessage(Service.Ack(rid, false, "Lệnh rỗng."));
                return;
            }

            switch (cmd)
            {
                case "breakthrough":
                    HandleBreakthrough(rid, args.Value<bool?>("useBaoMenh") == true || args.Value<bool?>("phu") == true);
                    return;
                case "meditate":
                    QuestHandler.HandleMeditate(_ch, rid, args.Value<int?>("on"));
                    return;

                case "talk":
                    QuestHandler.HandleTalk(_ch, rid, args.Value<string>("flag"));
                    return;
                case "quest.turnIn":
                    QuestHandler.HandleTurnIn(_ch, rid);
                    return;
                case "quest.binhKhi":
                    QuestHandler.HandleChooseBinhKhi(_ch, rid, args.Value<string>("itemId"));
                    return;
                case "quest.bachKhoaAnswer":
                    QuestHandler.HandleBachKhoaAnswer(_ch, rid, args.Value<bool?>("correct") == true);
                    return;
                case "ritual.tayTuy":
                    QuestHandler.HandleRitualTayTuy(_ch, rid);
                    return;
                case "qi.surge":
                    QuestHandler.HandleQiSurge(_ch, rid);
                    return;
                case "lake.scoop":
                    QuestHandler.HandleLakeScoop(_ch, rid);
                    return;
                case "revive":
                    {
                        var mode = (args.Value<string>("mode") ?? "home").Trim().ToLowerInvariant();
                        Revive(onSpot: mode == "spot");
                        SendMessage(Service.Ack(rid, true));
                        return;
                    }
                case "gather":
                case "resource.harvest":
                    QuestHandler.HandleGather(_ch, rid, args.Value<string>("propId"));
                    return;
                case "seed.buyPack":
                    QuestHandler.HandleBuySeedPack(_ch, rid, args.Value<string>("packId"));
                    return;
                case "seed.start":
                case "seed.collect":
                case "seed.complete":
                case "seed.escortComplete":
                case "seed.cancel":
                    QuestHandler.HandleSeedQuest(_ch, rid, cmd, args);
                    return;
                case "cave.start":
                case "cave.chest":
                    QuestHandler.HandleCave(_ch, rid, cmd);
                    return;
                case "bitich.point":
                case "bitich.equipTask":
                case "bitich.start":
                case "bitich.finish":
                case "bitich.linhNgo":
                case "bitich.gacha":
                    QuestHandler.HandleBiTich(_ch, rid, cmd, args);
                    return;
                case "fishing.catch":
                    QuestHandler.HandleFishingCatch(_ch, rid);
                    return;
                case "nghiep.cung":
                case "nghiep.uongDan":
                    QuestHandler.HandleNghiep(_ch, rid, cmd);
                    return;
                case "phucloi.diemdanh":
                    QuestHandler.HandleDailyCheckIn(_ch, rid);
                    return;
                case "linhcan.xem":
                case "linhcan.tay":
                    LinhCanHandler.TryHandle(_ch, rid, cmd, args);
                    return;

                case "loot.pick":
                    HandleLootPick(rid, args.Value<string>("id") ?? args.Value<string>("lootId"));
                    return;

                case "item.equip":
                    ItemHandler.HandleEquip(_ch, rid, args.Value<string>("itemId"));
                    return;
                case "item.unequip":
                    ItemHandler.HandleUnequip(_ch, rid, args.Value<string>("slotId"));
                    return;
                case "item.sell":
                    ItemHandler.HandleSell(_ch, rid, args.Value<string>("itemId"), args.Value<int?>("n") ?? 1);
                    return;
                case "item.discard":
                    ItemHandler.HandleDiscard(_ch, rid, args.Value<string>("itemId"), args.Value<int?>("qty") ?? 1);
                    return;
                case "item.tayNiem":
                    ItemHandler.HandleTayNiem(_ch, rid, args.Value<string>("itemId"));
                    return;
                case "bag.expand":
                    ItemHandler.HandleExpandBag(_ch, rid);
                    return;
                case "bag.useItem":
                    ItemHandler.HandleUseBagItem(_ch, rid, args.Value<string>("itemId"));
                    return;
                case "food.buy":
                    ItemHandler.HandleFoodBuy(_ch, rid, args.Value<string>("itemId"), args.Value<int?>("n") ?? 1);
                    return;
                case "food.eat":
                    ItemHandler.HandleFoodEat(_ch, rid, args.Value<string>("itemId"));
                    return;
                case "talisman.buy":
                    ItemHandler.HandleTalismanBuy(_ch, rid, args.Value<string>("id") ?? args.Value<string>("itemId"), args.Value<int?>("n") ?? 1);
                    return;
                case "talisman.use":
                    ItemHandler.HandleTalismanUse(_ch, rid, args);
                    return;
                case "dao.muaDan":
                    ItemHandler.HandleBuyFixedItem(_ch, rid, "chuyen_dao_dan", 30_000, args.Value<int?>("n") ?? 1, "Chuyển Đạo Đan", isBound: false);
                    return;
                case "vetnut.muaVe":
                    ItemHandler.HandleBuyFixedItem(_ch, rid, "hu_khong_lenh", 300, args.Value<int?>("n") ?? 1, "Hư Không Lệnh", isBound: true);
                    return;
                case "brew":
                    ItemHandler.HandleBrew(_ch, rid, args.Value<string>("recipeId") ?? args.Value<string>("id"));
                    return;
                case "forge":
                    ItemHandler.HandleForge(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("recipeId") ?? args.Value<string>("id"));
                    return;
                case "hop.mo":
                    ItemHandler.HandleOpenBox(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id"));
                    return;
                case "cuuu.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_cuu_u_hoa_tran", 1);
                    return;
                case "daogia.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "tran_ban_dao_gia", 1);
                    return;
                case "kimcuong.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_kim_cuong_hoa_than", 1);
                    return;
                case "kimquang.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_kim_quang_cu_kiem", 1);
                    return;
                case "mabaoan.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_ma_bao_an", 1);
                    return;
                case "mahonphe.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_ma_hon_phe", 1);
                    return;
                case "vankiem.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_van_kiem_quy_tong", 1);
                    return;
                case "xichma.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id") ?? "bi_tich_xich_ma_hoa_than", 1);
                    return;
                case "formation.buy":
                    ItemHandler.HandleFormationBuy(_ch, rid, args.Value<string>("id") ?? args.Value<string>("formationId") ?? args.Value<string>("itemId"));
                    return;
                case "doctu.mua":
                case "hophoan.mua":
                case "huyettu.mua":
                case "nhotu.mua":
                case "thetu.mua":
                case "thientu.mua":
                case "sectskill.buy":
                    ItemHandler.HandleShopBuyGeneric(_ch, rid, args.Value<string>("itemId") ?? args.Value<string>("id"), args.Value<int?>("n") ?? 1);
                    return;

                case "farm.sow":
                    FarmHandler.HandleSow(_ch, rid, args.Value<string>("plot") ?? args.Value<string>("plotId"), args.Value<string>("seed") ?? args.Value<string>("seedId"));
                    return;
                case "farm.water":
                    FarmHandler.HandleWater(_ch, rid, args.Value<string>("plot") ?? args.Value<string>("plotId"));
                    return;
                case "farm.harvest":
                    FarmHandler.HandleHarvest(_ch, rid, args.Value<string>("plot") ?? args.Value<string>("plotId"));
                    return;
                case "farm.sowAll":
                    FarmHandler.HandleSowAll(_ch, rid, args.Value<string>("seed") ?? args.Value<string>("seedId"));
                    return;
                case "farm.waterAll":
                    FarmHandler.HandleWaterAll(_ch, rid);
                    return;
                case "farm.harvestAll":
                    FarmHandler.HandleHarvestAll(_ch, rid);
                    return;

                // === Tông Môn ===
                case "sect.chat":
                    ClanHandler.HandleSectChat(_ch, rid, args.Value<string>("text"));
                    return;
                case "sect.create":
                    ClanHandler.HandleCreateSect(_ch, rid, args.Value<string>("name"), args.Value<string>("phe"));
                    return;

                // === Giftcode ===
                case "giftcode":
                    HandleGiftcode(rid, args.Value<string>("code") ?? args.Value<string>("ma"));
                    return;

                // === Thoát kẹt (đưa nhân vật về điểm hồi sinh an toàn trên bản đồ) ===
                case "thoatKet":
                    HandleThoatKet(rid);
                    return;

                // === Truyền Tống Trận (client gửi args rỗng {} -> tự xác định đài truyền tống theo map hiện tại) ===
                case "truyentong.di":
                    {
                        HandleTruyenTong(rid, args);
                        return;
                    }

                // === Bảng Xếp Hạng ===
                case "vinhdanh.xem":
                    {
                        var top = Server.Gi().BangXepHang.GetCachedTop()
                            .Select((r, idx) => new { rank = idx + 1, id = r.Uid, name = r.Name, realm = r.RealmId, exp = r.Exp, kills = r.Kills })
                            .ToList();
                        SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["rows"] = top, ["list"] = top }));
                        return;
                    }

                // === Bật/tắt chế độ Tự Động (Auto) kích hoạt bầy 8 Tín Vật Phái ===
                case "hon.tuDong":
                    _ch.AutoOn = (args.Value<int?>("bat") ?? 0) != 0;
                    HonBayHandler.OnToggleAuto(_ch);
                    SendMessage(Service.Ack(rid, true));
                    return;

                // === Trạng thái UI an toàn ===
                case "ui.mo":
                case "skill.select":
                case "skill.biDong":
                    SendMessage(Service.Ack(rid, true));
                    return;

                default:
                    if (FeatureHandler.TryHandle(_ch, rid, cmd, args))
                        return;
                    Server.Gi().Logger.Debug($"Unhandled RPC cmd `{cmd}` from {_ch.Name}");
                    SendMessage(Service.Ack(rid, false, $"Tính năng `{cmd}` chưa mở trên máy chủ."));
                    return;
            }
        }

        private long _lastThoatKetMs;

        private void HandleTruyenTong(int rid, JObject args)
        {
            const int cost = 10;
            int tile = Cache.Gi().TileSize;
            string destMap = (args.Value<string>("mapId") ?? args.Value<string>("to") ?? "").Trim();
            int? destX = null;
            int? destY = null;
            string label = destMap;

            // Khớp chính xác TruyenTong.PADS của client và kiểm tra nhân vật đang đứng gần đài thật:
            // tan_vien (31,12) <-> bat_quai_thach_phan (33,23) [Thành Thăng Long]
            int padX = 0, padY = 0;
            bool hasPad = false;
            if (string.IsNullOrEmpty(destMap))
            {
                if (string.Equals(_ch.MapId, "tan_vien", StringComparison.OrdinalIgnoreCase))
                {
                    padX = 31 * tile + tile / 2;
                    padY = 12 * tile + tile / 2;
                    hasPad = true;
                    destMap = "bat_quai_thach_phan";
                    destX = 33 * tile + tile / 2;
                    destY = 23 * tile + tile / 2;
                    label = "Thành Thăng Long";
                }
                else if (string.Equals(_ch.MapId, "bat_quai_thach_phan", StringComparison.OrdinalIgnoreCase))
                {
                    padX = 33 * tile + tile / 2;
                    padY = 23 * tile + tile / 2;
                    hasPad = true;
                    destMap = "tan_vien";
                    destX = 31 * tile + tile / 2;
                    destY = 12 * tile + tile / 2;
                    label = "Chân Núi Tản Viên";
                }
            }

            if (!hasPad || string.IsNullOrEmpty(destMap) || !Cache.Gi().Maps.ContainsKey(destMap))
            {
                SendMessage(Service.Ack(rid, false, "Không tìm thấy đài truyền tống hợp lệ tại đây."));
                return;
            }
            if (_ch.Player?.IsAdmin != true)
            {
                double padDist = Math.Sqrt(Math.Pow(_ch.X - padX, 2) + Math.Pow(_ch.Y - padY, 2));
                if (padDist > 120)
                {
                    AntiCheatDB.Log(_ch, "truyentong_range_hack", $"map={_ch.MapId} pos=({_ch.X},{_ch.Y}) pad=({padX},{padY}) dist={padDist:F1}", 2);
                    SendMessage(Service.Ack(rid, false, "Hãy đứng vào giữa Truyền Tống Trận."));
                    return;
                }
            }
            if (_ch.Stones < cost)
            {
                SendMessage(Service.Ack(rid, false, $"Không đủ {cost} Linh Thạch để truyền tống."));
                return;
            }

            _ch.Stones -= cost;
            _ch.Dirty = true;
            DuelManager.Gi().OnLeaveMapOrDisconnect(_ch, "truyền tống");
            MapManager.Gi().JoinMap(_ch, destMap, 0, destX, destY, 0);
            CharacterDB.Update(_ch);
            PushState("truyentong");
            SendMessage(Service.Ack(rid, true, toast: $"Truyền tống tới {label} · trừ {cost} Linh Thạch"));
        }

        private void HandleThoatKet(int rid)
        {
            long now = ServerUtils.CurrentTimeMillis();
            if (_ch.Downed)
            {
                SendMessage(Service.Ack(rid, false, "Đang trọng thương, không thể thoát kẹt."));
                return;
            }
            if (now - _lastThoatKetMs < 5000)
            {
                SendMessage(Service.Ack(rid, false, "Vừa sử dụng thoát kẹt, hãy chờ vài giây."));
                return;
            }
            _lastThoatKetMs = now;

            const int delaySec = 3;
            int startX = _ch.X;
            int startY = _ch.Y;
            int startHp = _ch.Hp;
            string startMap = _ch.MapId;

            SendMessage(Service.Ack(rid, true,
                toast: $"Đang vận công thoát kẹt ({delaySec} giây) — đứng yên...",
                extra: new Dictionary<string, object> { ["giay"] = delaySec }));

            System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await System.Threading.Tasks.Task.Delay(delaySec * 1000).ConfigureAwait(false);
                    if (_ch.Player == null || _ch.Player.Session == null || _ch.Downed) return;
                    if (_ch.Hp < startHp)
                    {
                        SendMessage(Service.Toast("Bị tấn công — đã hủy thoát kẹt."));
                        return;
                    }
                    if (Math.Abs(_ch.X - startX) > 48 || Math.Abs(_ch.Y - startY) > 48 || _ch.MapId != startMap)
                        return;

                    // Luôn đưa thẳng về Chân Núi Tản Viên (điểm an toàn tuyệt đối, đảm bảo thoát kẹt 100% khỏi mọi bản đồ / vách đá / dung nham)
                    var tv = Cache.Gi().GetMap("tan_vien");
                    int tile = Cache.Gi().TileSize;
                    int spawnX = (tv?.Spawn?.Tx ?? 8) * tile + tile / 2;
                    int spawnY = (tv?.Spawn?.Ty ?? 26) * tile + tile - 4;

                    _ch.Fly = 0;
                    _ch.IsMeditating = false;
                    _ch.LastMoveAtMs = 0;
                    MapManager.Gi().JoinMap(_ch, "tan_vien", 1, spawnX, spawnY, 0);
                    CharacterDB.Update(_ch);
                    SendMessage(Service.Toast("Đã thoát kẹt về Chân Núi Tản Viên!"));
                }
                catch { }
            });
        }

        private void HandleLootPick(int rid, string lootId)
        {
            if (string.IsNullOrEmpty(lootId) || _ch.Zone == null || !_ch.Zone.Loots.TryGetValue(lootId, out var loot))
            {
                SendMessage(Service.Ack(rid, false, "Vật phẩm không còn."));
                return;
            }
            double dist = Math.Sqrt(Math.Pow(loot.X - _ch.X, 2) + Math.Pow(loot.Y - _ch.Y, 2));
            if (dist > 160)
            {
                AntiCheatDB.Log(_ch, "loot_range_hack", $"Tried picking `{lootId}` from dist={dist:F1}px");
                SendMessage(Service.Ack(rid, false, "Đứng lại gần hơn để nhặt."));
                return;
            }
            if (loot.ItemId == "thach_giap_tinh_hach"
                && !string.IsNullOrEmpty(loot.OwnerUid)
                && !string.Equals(loot.OwnerUid, _ch.Uid, StringComparison.Ordinal))
            {
                SendMessage(Service.Ack(rid, false, "Đây là Chìa Khoá Hang Động của đạo hữu khác."));
                return;
            }
            if (!_ch.Zone.Loots.TryRemove(lootId, out loot))
            {
                SendMessage(Service.Ack(rid, false, "Đã có người khác nhặt trước."));
                return;
            }

            if (loot.ItemId == "linh_thach")
            {
                _ch.Stones += loot.Qty;
            }
            else if (!ItemHandler.AddBagItem(_ch, loot.ItemId, loot.Qty))
            {
                _ch.Zone.Loots[lootId] = loot;
                SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                return;
            }
            if (loot.ItemId == "thach_giap_tinh_hach")
            {
                SendMessage(Service.Toast("Đã nhặt Chìa Khoá Hang Động (Thạch Giáp Tinh Hạch)! Tới mở Linh Dược Rương cuối hang."));
            }
            QuestHandler.TryAutoAdvance(_ch);
            _ch.Dirty = true;
            _ch.Zone.ZoneHandler.Broadcast(Service.LootGone(lootId, _ch.Uid));
            PushState("loot");
            SendMessage(Service.Ack(rid, true));
        }

        private void HandleGiftcode(int rid, string code)
        {
            var res = GiftcodeDB.Claim(_ch.UserId, code);
            if (!res.ok)
            {
                SendMessage(Service.Ack(rid, false, res.message));
                return;
            }
            _ch.Stones += res.stones;
            _ch.Exp += res.exp;
            if (res.items != null)
            {
                foreach (var p in res.items.Properties())
                {
                    ItemHandler.AddBagItem(_ch, p.Name, Math.Max(1, p.Value.Value<int>()));
                }
            }
            _ch.Dirty = true;
            CharacterDB.Update(_ch);
            PushState("giftcode");
            SendMessage(Service.Ack(rid, true, toast: res.message));
        }
    }
}

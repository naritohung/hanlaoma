using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Toàn bộ hệ thống Câu Cá Vạn Cân (Hồ Tây - map `van_can`):
    /// - Quăng câu (`vc.quang`) đúng hình học mặt nước Hồ Tây (`56x36` tiles)
    /// - Luồng cá tự động trồi lên mặt hồ (`Luồng Yêu Ngư`, `Luồng Linh Ngư`, `Luồng Giao Ngư`, `Chim bói cá lượn`)
    /// - Nhịp cá rỉa (`ria`), cá cắn (`can` -> "Giật!"), giật cần (`vc.giat`), mini-game kéo giữ/thả (`vc.giu`, `keo`), kết quả (`ket`), cá nhảy cho người xung quanh (`nguoi`)
    /// - Bảng Top Câu ngày/tuần (`vc.bang`), Quầy Lão Ngư Ông (`vc.doi` gồm trả rượu & đổi đồ câu/cần/phù/đan/vũ khí), Ngư Quyết (`vc.hop`, `vc.hoc`, `vc.lap`), vào/ra hồ (`vc.vao`, `vc.ra`).
    /// </summary>
    public static class VanCanHandler
    {
        private const int MapW = 56;
        private const int MapH = 36;
        private const int TileSize = 32;
        private const int DailyNguLanCap = 300;
        private const int DailyFishCap = 120;
        private const long VnOffsetMs = 7L * 3600L * 1000L;
        private const long DayMs = 24L * 3600L * 1000L;

        // Lưới địa hình chuẩn của map `van_can` (56x36), 'w' và 'L' là mặt nước Hồ Tây
        private static readonly string[] VanCanGround =
        {
            "XXXXXXXXXXXXX######b#####b######www#b###b##bb#XXXXXXXXXX",
            "XXXXXXXXXXXXX########b####b#####www##b#####b####XXXXXXXX",
            "XXXXXXXXXXbX...b####.,.,####.s,.wwwwk,,.######bb..XXXXXX",
            "XXXXXXXXX.......,,#..b,.b...,s.kwwww.,......b..b....####",
            "##...eddde,....b.......,..,..s..wwwwk...ss,b..,,,.,.b###",
            "b#,..edDdeb..##.b..sssssssssY,..wwwkkg....ss.....,.#bb##",
            "###..eeeee......ssx,.Y...,.....wwwwww.,..k,,s,....#.####",
            "##.....s.,l..,.s.xRxkkg.k.....wwwwwwwww.wg.k.s..,..b.###",
            "b#.,...sxxx...s.kkxkLwwwwwwwwwwwwwwwwwwwwwwkk,s.....##b#",
            "##.#...xxRxx.s.kkwwLwLwwwwwwwwwwwwwwwwwwwxxw.g.sb.#b####",
            "b#......xxx.s,kkwwLwLLLwwwwwwwwwwwwwwwwwwxRww.,s.,.#####",
            "##.......s.s.g.wwwwwLwwwwwwwwwwwwwwwwwwwwwwww..s.n..##b#",
            "##b.....Y.s.gkwwwwwwLwwwwwwwwwwwwwwwwwwwwwwwwg.s,.....#b",
            "##...n....s..wwwwwwwwwwwwwwwwwwwwwwwwwwwwwww.kls.ss.ssss",
            "##......sskkkkkkkkkwwwwwwwwwwwwwwwwwww========s.b.......",
            "##.....s..kkkkkkkkkwwwwwwwwwwwwwwwwwww======o=ss...b#.b#",
            "##..,,s...kkkkkkkwwwwwwwwwwwwwwwwwwwwwwwww.,s,.s....b###",
            "##...sx..wwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwk..x...b..,.##b",
            "##.,sxRxwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwkxRx.,.b#bb###",
            "##..s,xwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwww..x,.b..b.,##b",
            "b#..s.kwwwwwwwwwwwwwwwwwwwwwwwLwwwwwwwwwww.g.s.....b.###",
            "##b.s,kwwwwLwwwwwwwwwwwwwwwwwwLwwwwwwwwwwww..s.Y,...,###",
            "###.s.kkwwLLLwwwwwwwwwwwwwwwwwLwwwwwwwwwwwwk.s.......###",
            "###.s,kwwwLLLwwwwwwwwwwwwwwwwwwwwwwwwwLwwwwk,s,..,..,###",
            "#b##s.kkwwwwwwwwwwwwwwwwwwwwwwwwwwwwwLwwwkkk.s...b...###",
            "####.s,kkwwwwwwwkk,k.xxxxxwwwwwwwwwwwLwLkk..s,,....#,b#b",
            "bb##..s,kkkkkkkkk...xxxxxxxw..k...wwwwwkk.sY....,.b..##b",
            "####.,.s..,.Y.,..sssxxxRxxx....x.g...kkk.s....b.b....###",
            "####....sssssssss..,.xxxxxx.,sxRx.s,,...s............###",
            "####..b,........n.,.,xxxx.sss.qqqqqqqlqs,.....,bb....##b",
            "####.....,.b.......bb.....b.,,qqqqqqtqqb...,...,..b..###",
            "####b..#......,........b..n...qqqqqqqqq.#..b#.#..b...###",
            "#####....,#.................b.qqqqqqqqq......b#...#.b###",
            "######....b.#b##....#.b####b...b###b#.b.,.#.b###....####",
            "#####b###b#b####b#b#########b#b#######b############b##b#",
            "#b###################bb##b##b######b#b######b######b####"
        };

        private sealed class FishDef
        {
            public string Id;
            public string Name;
            public string Tier; // pham, linh, yeu, giao, la
            public int MinWeight;
            public int MaxWeight;
            public int BaseNl;
            public int BaseExp;
            public double PullDifficulty;
        }

        private static readonly FishDef[] FishTable =
        {
            new FishDef { Id = "thanh_lan_ngu", Name = "Thanh Lân Ngư", Tier = "pham", MinWeight = 12, MaxWeight = 480, BaseNl = 2, BaseExp = 18, PullDifficulty = 0.85 },
            new FishDef { Id = "bach_dieu", Name = "Bạch Điều", Tier = "pham", MinWeight = 8, MaxWeight = 360, BaseNl = 2, BaseExp = 15, PullDifficulty = 0.80 },
            new FishDef { Id = "hoang_thich", Name = "Hoàng Thích", Tier = "pham", MinWeight = 20, MaxWeight = 620, BaseNl = 2, BaseExp = 20, PullDifficulty = 0.90 },
            new FishDef { Id = "hac_ly", Name = "Hắc Lý", Tier = "pham", MinWeight = 35, MaxWeight = 850, BaseNl = 3, BaseExp = 24, PullDifficulty = 0.95 },

            new FishDef { Id = "ngan_tuyen", Name = "Ngân Tuyến Linh Ngư", Tier = "linh", MinWeight = 600, MaxWeight = 4800, BaseNl = 5, BaseExp = 48, PullDifficulty = 1.05 },
            new FishDef { Id = "hong_vi_ly", Name = "Hồng Vĩ Linh Lý", Tier = "linh", MinWeight = 900, MaxWeight = 6500, BaseNl = 6, BaseExp = 55, PullDifficulty = 1.10 },
            new FishDef { Id = "ngoc_boi_quy", Name = "Ngọc Bối Quy", Tier = "linh", MinWeight = 1200, MaxWeight = 7800, BaseNl = 6, BaseExp = 60, PullDifficulty = 1.12 },
            new FishDef { Id = "thanh_phong_ngu", Name = "Thanh Phong Ngư", Tier = "linh", MinWeight = 800, MaxWeight = 5900, BaseNl = 5, BaseExp = 52, PullDifficulty = 1.08 },

            new FishDef { Id = "thiet_tu_niem", Name = "Thiết Tu Niêm Vương", Tier = "yeu", MinWeight = 6000, MaxWeight = 28000, BaseNl = 12, BaseExp = 110, PullDifficulty = 1.25 },
            new FishDef { Id = "huyet_nha_ngu", Name = "Huyết Nha Ngư", Tier = "yeu", MinWeight = 7500, MaxWeight = 35000, BaseNl = 14, BaseExp = 125, PullDifficulty = 1.30 },
            new FishDef { Id = "hac_giap_yeu_ngu", Name = "Hắc Giáp Yêu Ngư", Tier = "yeu", MinWeight = 9500, MaxWeight = 46000, BaseNl = 16, BaseExp = 140, PullDifficulty = 1.35 },

            new FishDef { Id = "xich_giao_ngu", Name = "Xích Giao Ngư", Tier = "giao", MinWeight = 28000, MaxWeight = 135000, BaseNl = 28, BaseExp = 260, PullDifficulty = 1.50 },
            new FishDef { Id = "bich_lan_giao", Name = "Bích Lân Giao", Tier = "giao", MinWeight = 35000, MaxWeight = 168000, BaseNl = 32, BaseExp = 300, PullDifficulty = 1.55 },

            new FishDef { Id = "ung_rach", Name = "Ủng Rách Của Tiên Nhân", Tier = "la", MinWeight = 5, MaxWeight = 25, BaseNl = 1, BaseExp = 10, PullDifficulty = 0.60 },
            new FishDef { Id = "kiem_gay", Name = "Kiếm Gãy Ai Đánh Rơi", Tier = "la", MinWeight = 12, MaxWeight = 45, BaseNl = 2, BaseExp = 14, PullDifficulty = 0.65 },
            new FishDef { Id = "tui_thung", Name = "Túi Trữ Vật Thủng", Tier = "la", MinWeight = 3, MaxWeight = 18, BaseNl = 2, BaseExp = 12, PullDifficulty = 0.60 },
            new FishDef { Id = "binh_ruou", Name = "Bình Rượu Lão Ngư", Tier = "la", MinWeight = 8, MaxWeight = 24, BaseNl = 4, BaseExp = 20, PullDifficulty = 0.65 },
            new FishDef { Id = "thu_tinh", Name = "Thư Tình Trôi Sông", Tier = "la", MinWeight = 1, MaxWeight = 5, BaseNl = 2, BaseExp = 15, PullDifficulty = 0.55 }
        };

        private static readonly string[] LuatIds = { "nang_gat", "mua_bui", "gio_nom", "nuoc_duc", "linh_trieu", "lang_song" };

        private sealed class QuayItemDef
        {
            public string Ma;
            public string ItemId;
            public int Qty;
            public int Gia; // ngu_lan cost
            public bool OneTime;
            public Dictionary<string, int> CraftMats;
        }

        private static readonly Dictionary<string, QuayItemDef> QuayItems = new Dictionary<string, QuayItemDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["ngoc_ha_5"] = new QuayItemDef { Ma = "ngoc_ha_5", ItemId = "vc_moi_ngoc_ha", Qty = 5, Gia = 4 },
            ["linh_nhi_3"] = new QuayItemDef { Ma = "linh_nhi_3", ItemId = "vc_moi_linh_nhi", Qty = 3, Gia = 6 },
            ["can_ngoc"] = new QuayItemDef { Ma = "can_ngoc", ItemId = "vc_can_ngoc", Qty = 1, Gia = 60, OneTime = true },
            ["can_long_cot"] = new QuayItemDef { Ma = "can_long_cot", ItemId = "vc_can_long_cot", Qty = 1, Gia = 160, OneTime = true },
            ["can_bich_hai"] = new QuayItemDef { Ma = "can_bich_hai", ItemId = "vc_can_bich_hai", Qty = 1, Gia = 400, OneTime = true },
            ["luyen_con_tu"] = new QuayItemDef
            {
                Ma = "luyen_con_tu", ItemId = "vc_can_con_tu", Qty = 1, Gia = 0, OneTime = true,
                CraftMats = new Dictionary<string, int> { ["vc_can_bich_hai"] = 1, ["vc_vay_con_bang"] = 6, ["vc_rau_con_bang"] = 1 }
            },
            ["luyen_bang_vu"] = new QuayItemDef
            {
                Ma = "luyen_bang_vu", ItemId = "vc_can_bang_vu", Qty = 1, Gia = 0, OneTime = true,
                CraftMats = new Dictionary<string, int> { ["vc_can_con_tu"] = 1, ["vc_rau_con_bang"] = 3, ["yeu_dan_cap_5"] = 1 }
            },
            ["hop_ngu_quyet"] = new QuayItemDef { Ma = "hop_ngu_quyet", ItemId = "vc_hop_ngu_quyet", Qty = 1, Gia = 80 },
            ["com_linh_me"] = new QuayItemDef { Ma = "com_linh_me", ItemId = "bat_com_linh_me", Qty = 1, Gia = 8 },
            ["hu_khong_lenh"] = new QuayItemDef { Ma = "hu_khong_lenh", ItemId = "hu_khong_lenh", Qty = 1, Gia = 40 },
            ["phu_thanh_tam"] = new QuayItemDef { Ma = "phu_thanh_tam", ItemId = "phu_thanh_tam", Qty = 1, Gia = 12 },
            ["phu_kim_giap"] = new QuayItemDef { Ma = "phu_kim_giap", ItemId = "phu_kim_giap", Qty = 1, Gia = 20 },
            ["phu_toc_hanh"] = new QuayItemDef { Ma = "phu_toc_hanh", ItemId = "phu_toc_hanh", Qty = 1, Gia = 20 },
            ["phu_han_bang"] = new QuayItemDef { Ma = "phu_han_bang", ItemId = "phu_han_bang", Qty = 1, Gia = 20 },
            ["phu_loi_dong"] = new QuayItemDef { Ma = "phu_loi_dong", ItemId = "phu_loi_dong", Qty = 1, Gia = 20 },
            ["phu_hoa"] = new QuayItemDef { Ma = "phu_hoa", ItemId = "phu_hoa", Qty = 1, Gia = 20 },
            ["phu_tho_don"] = new QuayItemDef { Ma = "phu_tho_don", ItemId = "phu_tho_don", Qty = 1, Gia = 20 },
            ["phu_kim_o"] = new QuayItemDef { Ma = "phu_kim_o", ItemId = "phu_kim_o", Qty = 1, Gia = 100 },
            ["phu_kim_long"] = new QuayItemDef { Ma = "phu_kim_long", ItemId = "phu_kim_long", Qty = 1, Gia = 100 },
            ["pha_canh_dan"] = new QuayItemDef { Ma = "pha_canh_dan", ItemId = "pha_canh_dan", Qty = 1, Gia = 50 },
            ["manh_yeu_dan_3"] = new QuayItemDef { Ma = "manh_yeu_dan_3", ItemId = "manh_yeu_dan_cap_3", Qty = 1, Gia = 200 },
            ["tay_niem_phu"] = new QuayItemDef { Ma = "tay_niem_phu", ItemId = "tay_niem_phu", Qty = 1, Gia = 300 },
            ["tuyet_linh_thuy"] = new QuayItemDef { Ma = "tuyet_linh_thuy", ItemId = "tuyet_linh_thuy", Qty = 1, Gia = 300 },
            ["vk_quat_phong"] = new QuayItemDef { Ma = "vk_quat_phong", ItemId = "quat_phong", Qty = 1, Gia = 200, OneTime = true },
            ["vk_nha_no"] = new QuayItemDef { Ma = "vk_nha_no", ItemId = "thiet_cot_nha_no", Qty = 1, Gia = 200, OneTime = true },
            ["vk_luc_doc_cham"] = new QuayItemDef { Ma = "vk_luc_doc_cham", ItemId = "luc_doc_cham", Qty = 1, Gia = 200, OneTime = true },
            ["vk_truc_tieu"] = new QuayItemDef { Ma = "vk_truc_tieu", ItemId = "truc_tieu", Qty = 1, Gia = 200, OneTime = true },
            ["vk_song_kich"] = new QuayItemDef { Ma = "vk_song_kich", ItemId = "xich_viem_song_kich", Qty = 1, Gia = 200, OneTime = true },
            ["vk_nhuyen_tien"] = new QuayItemDef { Ma = "vk_nhuyen_tien", ItemId = "nhuyen_tien", Qty = 1, Gia = 200, OneTime = true }
        };

        private static readonly Dictionary<string, int> NguQuyetSlots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["thu_tuyen"] = 1,
            ["hai_trieu"] = 1,
            ["loi_dan"] = 1,
            ["pha_lang"] = 2,
            ["kinh_ba"] = 2,
            ["kim_tu"] = 2,
            ["cuu_van"] = 2
        };

        private sealed class WaterSpot
        {
            public string Tier; // pham, linh, yeu, giao
            public int X;
            public int Y;
        }

        private sealed class FishingSession
        {
            public string Uid;
            public CharModel Char;
            public string Phase; // "cho", "can", "keo"
            public int Px;
            public int Py;
            public double Power;
            public string BaitId;
            public int RodTier; // 0..5
            public long StartedAtMs;
            public long NibbleAtMs;
            public bool NibbleSent;
            public long BiteAtMs;
            public long EscapeAtMs;
            public long LastTickMs;

            // Trạng thái kéo cá (phase == "keo")
            public FishDef Fish;
            public int Weight;
            public double Distance; // 0..100 (<=0 câu được, >=100 sổng)
            public double Tension;  // 0..100 (>=100 đứt dây)
            public int Rhythm;      // 0=boi, 1=giay, 2=lan, 3=moi
            public int Telegraph;   // 1 sắp giãy
            public long NextRhythmAtMs;
            public bool Holding;
        }

        private sealed class TopEntry
        {
            public string Uid;
            public string Name;
            public string FishId;
            public string Tier;
            public int Weight;
            public long AtMs;
        }

        private static readonly ConcurrentDictionary<string, FishingSession> ActiveSessions = new ConcurrentDictionary<string, FishingSession>();
        private static readonly object SpotsLock = new object();
        private static List<WaterSpot> _waterSpots = new List<WaterSpot>();
        private static long _nextSpotsRefreshMs = 0;

        private static readonly object BoardLock = new object();
        private static readonly List<TopEntry> DailyBoard = new List<TopEntry>();
        private static readonly List<TopEntry> WeeklyBoard = new List<TopEntry>();
        private static string _boardDayKey = "";

        private static readonly List<(int tx, int ty)> DeepWaterTiles = BuildDeepWaterTiles();

        private static List<(int tx, int ty)> BuildDeepWaterTiles()
        {
            var list = new List<(int tx, int ty)>();
            for (int y = 7; y < MapH - 7; y++)
            {
                for (int x = 10; x < MapW - 10; x++)
                {
                    if (!IsWaterTile(x, y)) continue;
                    // Chỉ chọn ô nước thoáng (4 ô xung quanh đều là nước) để vẽ luồng cá đẹp trên mặt hồ
                    if (IsWaterTile(x - 1, y) && IsWaterTile(x + 1, y) && IsWaterTile(x, y - 1) && IsWaterTile(x, y + 1))
                        list.Add((x, y));
                }
            }
            return list;
        }

        private static bool IsWaterTile(int tx, int ty)
        {
            if (ty < 0 || ty >= VanCanGround.Length) return false;
            var row = VanCanGround[ty];
            if (tx < 0 || tx >= row.Length) return false;
            char c = row[tx];
            return c == 'w' || c == 'L';
        }

        private static bool IsNearWater(double px, double py, double radiusPx = 64.0)
        {
            int minTx = Math.Max(0, (int)Math.Floor((px - radiusPx) / TileSize));
            int maxTx = Math.Min(MapW - 1, (int)Math.Floor((px + radiusPx) / TileSize));
            int minTy = Math.Max(0, (int)Math.Floor((py - radiusPx) / TileSize));
            int maxTy = Math.Min(MapH - 1, (int)Math.Floor((py + radiusPx) / TileSize));
            for (int ty = minTy; ty <= maxTy; ty++)
            {
                for (int tx = minTx; tx <= maxTx; tx++)
                {
                    if (!IsWaterTile(tx, ty)) continue;
                    double cx = Math.Clamp(px, tx * TileSize, (tx + 1) * TileSize);
                    double cy = Math.Clamp(py, ty * TileSize, (ty + 1) * TileSize);
                    double dx = cx - px, dy = cy - py;
                    if (dx * dx + dy * dy <= radiusPx * radiusPx) return true;
                }
            }
            return false;
        }

        private static (int px, int py)? ComputeBobberPoint(double playerX, double playerY, double luc)
        {
            int otx = (int)Math.Floor(playerX / TileSize);
            int oty = (int)Math.Floor(playerY / TileSize);
            double sumX = 0, sumY = 0;

            for (int ty = oty - 5; ty <= oty + 5; ty++)
            {
                for (int tx = otx - 5; tx <= otx + 5; tx++)
                {
                    if (!IsWaterTile(tx, ty)) continue;
                    double dx = (tx + 0.5) * TileSize - playerX;
                    double dy = (ty + 0.5) * TileSize - playerY;
                    double d2 = dx * dx + dy * dy;
                    if (d2 < 1 || d2 > 28000) continue;
                    double weight = 1.0 / d2;
                    sumX += dx * weight;
                    sumY += dy * weight;
                }
            }

            double len = Math.Sqrt(sumX * sumX + sumY * sumY);
            if (len < 1e-6) return null;
            double ux = sumX / len, uy = sumY / len;

            double targetDist = 56.0 + (250.0 - 56.0) * Math.Clamp(luc, 0.0, 1.0);
            int? bestX = null, bestY = null;
            double firstWaterDist = -1;

            for (double d = 8.0; d <= targetDist + 140.0; d += 4.0)
            {
                double x = playerX + ux * d;
                double y = playerY + uy * d;
                int tx = (int)Math.Floor(x / TileSize);
                int ty = (int)Math.Floor(y / TileSize);
                if (IsWaterTile(tx, ty))
                {
                    if (firstWaterDist < 0) firstWaterDist = d;
                    bestX = (int)Math.Round(x);
                    bestY = (int)Math.Round(y);
                    if (d >= Math.Max(targetDist, firstWaterDist + 20.0)) break;
                }
                else if (firstWaterDist >= 0 || d > 120.0)
                {
                    break;
                }
            }

            if (!bestX.HasValue || !bestY.HasValue) return null;
            return (bestX.Value, bestY.Value);
        }

        private static string GetVnDayKey(long nowMs)
        {
            var dt = DateTimeOffset.FromUnixTimeMilliseconds(nowMs + VnOffsetMs).UtcDateTime;
            return $"{dt.Year:D4}-{dt.Month:D2}-{dt.Day:D2}";
        }

        private static long GetVnMidnightMs(long nowMs)
        {
            return ((nowMs + VnOffsetMs) / DayMs) * DayMs - VnOffsetMs;
        }

        private static string GetTodayLaw(long nowMs)
        {
            string key = GetVnDayKey(nowMs);
            uint hash = 7;
            foreach (char ch in key) hash = unchecked(hash * 31 + ch);
            return LuatIds[hash % LuatIds.Length];
        }

        private static object BuildKyObject(long nowMs)
        {
            long start = GetVnMidnightMs(nowMs);
            long end = start + DayMs;
            return new
            {
                mo = start,
                vaoToi = end,
                het = end
            };
        }

        private static object BuildNuocObject(long nowMs)
        {
            EnsureWaterSpots(nowMs, broadcast: false);
            bool mo = GetTodayLaw(nowMs) == "nuoc_duc";
            lock (SpotsLock)
            {
                return new
                {
                    l = _waterSpots.Select(s => new { t = s.Tier, x = s.X, y = s.Y }).ToArray(),
                    mo
                };
            }
        }

        private static void EnsureWaterSpots(long nowMs, bool broadcast)
        {
            bool changed = false;
            lock (SpotsLock)
            {
                if (_waterSpots.Count == 0 || nowMs >= _nextSpotsRefreshMs)
                {
                    _nextSpotsRefreshMs = nowMs + 90_000;
                    _waterSpots = GenerateWaterSpots();
                    changed = true;
                }
            }

            if (changed && broadcast)
            {
                var map = MapManager.Gi().GetMap("van_can");
                var zone1 = map?.Zones?.FirstOrDefault(z => z.Id == 1);
                if (zone1 != null && !zone1.Characters.IsEmpty)
                {
                    bool mo = GetTodayLaw(nowMs) == "nuoc_duc";
                    object[] spots;
                    lock (SpotsLock)
                    {
                        spots = _waterSpots.Select(s => (object)new { t = s.Tier, x = s.X, y = s.Y }).ToArray();
                    }
                    zone1.ZoneHandler.Broadcast(new Message("vancan", new { act = "nuoc", l = spots, mo }));
                }
            }
        }

        private static List<WaterSpot> GenerateWaterSpots()
        {
            var result = new List<WaterSpot>();
            if (DeepWaterTiles.Count == 0) return result;

            // Luôn ưu tiên 1-2 luồng cá đẹp gần cầu gỗ (x ~ 25..36, y ~ 11..19) để người chơi đứng cầu thấy ngay!
            var nearDock = DeepWaterTiles.Where(t => t.tx >= 22 && t.tx <= 38 && t.ty >= 10 && t.ty <= 21).ToList();
            string[] tiers = { "yeu", "linh", "giao", "linh", "pham", "yeu" };

            for (int i = 0; i < tiers.Length; i++)
            {
                var pool = (i < 3 && nearDock.Count > 0) ? nearDock : DeepWaterTiles;
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    var pick = pool[ServerUtils.RandomNumber(0, pool.Count)];
                    int px = pick.tx * TileSize + TileSize / 2;
                    int py = pick.ty * TileSize + TileSize / 2;
                    if (result.All(r => (r.X - px) * (r.X - px) + (r.Y - py) * (r.Y - py) >= 130 * 130))
                    {
                        result.Add(new WaterSpot { Tier = tiers[i], X = px, Y = py });
                        break;
                    }
                }
            }
            return result;
        }

        private static int CountItem(CharModel ch, string itemId)
        {
            if (ch == null || string.IsNullOrWhiteSpace(itemId)) return 0;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                return ItemHandler.GetBagCount(bag, itemId);
            }
        }

        private static void AddItem(CharModel ch, string itemId, int qty)
        {
            if (ch == null || string.IsNullOrWhiteSpace(itemId) || qty <= 0) return;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                string key = ItemHandler.NormalizeItemId(itemId);
                bag[key] = ItemHandler.GetBagCount(bag, key) + qty;
                ch.Dirty = true;
            }
        }

        private static bool RemoveItem(CharModel ch, string itemId, int qty)
        {
            if (ch == null || string.IsNullOrWhiteSpace(itemId) || qty <= 0) return false;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                string key = ItemHandler.NormalizeItemId(itemId);
                int cur = ItemHandler.GetBagCount(bag, key);
                if (cur < qty) return false;
                if (cur == qty) bag.Remove(key);
                else bag[key] = cur - qty;
                ch.Dirty = true;
                return true;
            }
        }

        private static int GetPlayerRodTier(CharModel ch)
        {
            if (CountItem(ch, "vc_can_bang_vu") > 0) return 5;
            if (CountItem(ch, "vc_can_con_tu") > 0) return 4;
            if (CountItem(ch, "vc_can_bich_hai") > 0) return 3;
            if (CountItem(ch, "vc_can_long_cot") > 0) return 2;
            if (CountItem(ch, "vc_can_ngoc") > 0) return 1;
            return 0;
        }

        private static int GetRodSkillSlots(int rodTier) => rodTier switch
        {
            >= 3 => 2,
            >= 1 => 1,
            _ => 0
        };

        private static JObject EnsureDailyStats(CharModel ch, long nowMs)
        {
            var flags = ch.SaveData["flags"] as JObject;
            if (flags == null)
            {
                flags = new JObject();
                ch.SaveData["flags"] = flags;
            }
            var vc = flags["vcNgay"] as JObject;
            string today = GetVnDayKey(nowMs);
            if (vc == null || vc.Value<string>("d") != today)
            {
                vc = new JObject { ["d"] = today, ["nl"] = 0, ["ca"] = 0 };
                flags["vcNgay"] = vc;
            }
            return vc;
        }

        private sealed class ConParticipant
        {
            public string Uid;
            public CharModel Char;
            public string Name;
            public int Team; // 0=Đông Hải, 1=Tây Hải, 2=Nam Hải, 3=Bắc Hải
            public bool Attached;
            public bool Holding;
            public double Tension;
            public double TotalDamage;
            public long ReconnectAllowedAtMs;
            public long[] SkillCdUntilMs = new long[2];
            public long[] SkillBuffUntilMs = new long[2];
            public string[] SkillBuffId = new string[2];
        }

        private sealed class ConBangState
        {
            public string Phase = "none"; // "none", "bao", "con"
            public int X = 960;
            public int Y = 520;
            public double HpPct = 100.0; // K: 100 -> 0
            public double MaxHp = 25000.0;
            public double CurHp = 25000.0;
            public int Rhythm = 0; // 0=Thở, 1=Quẫy, 2=Lặn hồi sức, 3=Kiệt
            public int Telegraph = 0; // 1 sắp quẫy
            public long StartedAtMs;
            public long SurfaceAtMs;
            public long EndsAtMs;
            public long NextRhythmAtMs;
            public long NextAttackAtMs;
            public long LastBroadcastMs;
            public long LastTopBroadcastMs;
            public string TriggeredSlotKey = "";
            public readonly ConcurrentDictionary<string, ConParticipant> Players = new ConcurrentDictionary<string, ConParticipant>();
        }

        private static readonly object ConLock = new object();
        private static readonly ConBangState ConBoss = new ConBangState();
        private static int _conWinCount = 0;

        private static readonly Dictionary<string, (int slot, int cdMs, int durMs, double dmgMult, int hits)> NguQuyetDefs =
            new Dictionary<string, (int, int, int, double, int)>(StringComparer.OrdinalIgnoreCase)
            {
                ["thu_tuyen"] = (1, 12000, 4500, 1.4, 1),
                ["hai_trieu"] = (1, 15000, 5000, 1.8, 1),
                ["loi_dan"] = (1, 14000, 1500, 2.5, 1),
                ["pha_lang"] = (2, 10000, 1200, 2.2, 1),
                ["kinh_ba"] = (2, 14000, 2200, 3.2, 3),
                ["kim_tu"] = (2, 20000, 4000, 1.6, 1),
                ["cuu_van"] = (2, 45000, 6000, 4.5, 2)
            };

        public static void TriggerConBangNow(Zone zone = null)
        {
            long nowMs = ServerUtils.CurrentTimeMillis();
            lock (ConLock)
            {
                ConBoss.Phase = "bao";
                ConBoss.X = 960;
                ConBoss.Y = 520;
                ConBoss.MaxHp = 25000.0;
                ConBoss.CurHp = ConBoss.MaxHp;
                ConBoss.HpPct = 100.0;
                ConBoss.Rhythm = 0;
                ConBoss.Telegraph = 0;
                ConBoss.StartedAtMs = nowMs;
                ConBoss.SurfaceAtMs = nowMs + 10_000; // 10s báo trước rồi trồi ngay
                ConBoss.EndsAtMs = nowMs + 10_000 + 360_000; // 6 phút đấu Côn Bằng
                ConBoss.NextRhythmAtMs = ConBoss.SurfaceAtMs + 4000;
                ConBoss.NextAttackAtMs = ConBoss.SurfaceAtMs + 9000;
                ConBoss.Players.Clear();
            }

            zone ??= MapManager.Gi().GetMap("van_can")?.Zones?.FirstOrDefault(z => z.Id == 1);
            zone?.ZoneHandler.Broadcast(new Message("vancan", new { act = "conBao", x = ConBoss.X, y = ConBoss.Y }));
        }

        private static object BuildStatePayload(CharModel ch, long nowMs)
        {
            var stats = EnsureDailyStats(ch, nowMs);
            string pha;
            object conObj = null;
            lock (ConLock)
            {
                pha = ConBoss.Phase == "bao" ? "bao" : ConBoss.Phase == "con" ? "con" : "cau";
                if (ConBoss.Phase == "bao" || ConBoss.Phase == "con")
                {
                    conObj = new { x = ConBoss.X, y = ConBoss.Y, kq = "" };
                }
            }
            return new
            {
                ky = BuildKyObject(nowMs),
                hoLuon = true,
                pha,
                con = conObj,
                nl = stats.Value<int?>("nl") ?? 0,
                tran = DailyNguLanCap,
                ca = stats.Value<int?>("ca") ?? 0,
                luat = GetTodayLaw(nowMs),
                nuoc = BuildNuocObject(nowMs)
            };
        }

        public static void OnLeaveOrDisconnect(CharModel ch)
        {
            if (ch == null) return;
            ActiveSessions.TryRemove(ch.Uid, out _);
            if (ConBoss.Players.TryGetValue(ch.Uid, out var cp))
            {
                cp.Attached = false;
                cp.Holding = false;
            }
            ch.Fishing = false;
        }

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "vc.xem":
                    {
                        var tt = BuildStatePayload(ch, nowMs);
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["tt"] = tt }));
                        return true;
                    }

                case "vc.vao":
                    {
                        ActiveSessions.TryRemove(ch.Uid, out _);
                        ch.Fishing = false;
                        MapManager.Gi().JoinMap(ch, "van_can", 1, 33 * TileSize + 16, 31 * TileSize + 24, 3);
                        h.SendMessage(Service.Ack(rid, true));
                        return true;
                    }

                case "vc.ra":
                    {
                        ActiveSessions.TryRemove(ch.Uid, out _);
                        ch.Fishing = false;
                        MapManager.Gi().JoinMap(ch, "duoc_vien", 1, 2 * TileSize + 16, 21 * TileSize + 24, 2);
                        h.SendMessage(Service.Ack(rid, true));
                        return true;
                    }

                case "vc.quang":
                    HandleCast(ch, rid, args, nowMs);
                    return true;

                case "vc.giat":
                    HandleHook(ch, rid, nowMs);
                    return true;

                case "vc.giu":
                    HandleHold(ch, rid, args);
                    return true;

                case "vc.thu":
                    ActiveSessions.TryRemove(ch.Uid, out _);
                    if (ConBoss.Players.TryGetValue(ch.Uid, out var cpThu))
                    {
                        cpThu.Attached = false;
                        cpThu.Holding = false;
                    }
                    ch.Fishing = false;
                    h.SendMessage(Service.Ack(rid, true));
                    return true;

                case "vc.bang":
                    HandleBoard(ch, rid, nowMs);
                    return true;

                case "vc.doi":
                    HandleShopExchange(ch, rid, args, nowMs);
                    return true;

                case "vc.hop":
                    HandleOpenBox(ch, rid, args);
                    return true;

                case "vc.hoc":
                    HandleLearnSkill(ch, rid, args);
                    return true;

                case "vc.lap":
                    HandleEquipSkill(ch, rid, args);
                    return true;

                case "vc.con":
                    HandleConAttach(ch, rid, nowMs);
                    return true;

                case "vc.ky":
                    HandleConSkill(ch, rid, args, nowMs);
                    return true;

                default:
                    return false;
            }
        }

        private static void HandleCast(CharModel ch, int rid, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            if (!string.Equals(ch.MapId, "van_can", StringComparison.OrdinalIgnoreCase))
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_trong", toast: "Không đứng trong Hồ Tây."));
                return;
            }
            if (ch.ZoneId != 1)
            {
                h.SendMessage(Service.Ack(rid, false, why: "khu_san", toast: "Bãi săn không câu được — về khu 1 (hồ câu) bằng Bảng Khu."));
                return;
            }
            if (ch.Fly > 0)
            {
                h.SendMessage(Service.Ack(rid, false, why: "dang_bay", toast: "Hạ xuống bờ rồi hãy quăng câu."));
                return;
            }
            if (!IsNearWater(ch.X, ch.Y))
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_ben", toast: "Đứng sát mép nước rồi hãy quăng câu."));
                return;
            }

            var daily = EnsureDailyStats(ch, nowMs);
            if ((daily.Value<int?>("ca") ?? 0) >= DailyFishCap && ch.Player?.IsAdmin != true)
            {
                h.SendMessage(Service.Ack(rid, false, why: "du_ca", toast: "Hôm nay câu đủ cá rồi — mai quay lại."));
                return;
            }

            double luc = Math.Clamp(args.Value<double?>("luc") ?? 0.5, 0.0, 1.0);
            string moi = (args.Value<string>("moi") ?? "giun").Trim().ToLowerInvariant();
            string baitItem = moi switch
            {
                "giun" => null,
                "ngoc_ha" => "vc_moi_ngoc_ha",
                "linh_nhi" => "vc_moi_linh_nhi",
                "van_khau" => "vc_moi_van_khau",
                "huyet_tinh" => "vc_moi_huyet_tinh",
                "long_huong" => "vc_moi_long_huong",
                _ => "INVALID"
            };
            if (baitItem == "INVALID")
            {
                h.SendMessage(Service.Ack(rid, false, why: "moi_la", toast: "Không có loại mồi ấy."));
                return;
            }
            if (!string.IsNullOrEmpty(baitItem))
            {
                if (!RemoveItem(ch, baitItem, 1))
                {
                    h.SendMessage(Service.Ack(rid, false, why: "het_moi", toast: "Hết mồi này rồi."));
                    return;
                }
                h.PushState("vc_bait");
            }

            var pt = ComputeBobberPoint(ch.X, ch.Y, luc);
            if (!pt.HasValue)
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_ben", toast: "Đứng sát mép nước rồi hãy quăng câu."));
                return;
            }

            int nibbleDelay = ServerUtils.RandomNumber(900, 1700);
            int biteDelay = nibbleDelay + ServerUtils.RandomNumber(1100, 2200);
            var session = new FishingSession
            {
                Uid = ch.Uid,
                Char = ch,
                Phase = "cho",
                Px = pt.Value.px,
                Py = pt.Value.py,
                Power = luc,
                BaitId = moi,
                RodTier = GetPlayerRodTier(ch),
                StartedAtMs = nowMs,
                NibbleAtMs = nowMs + nibbleDelay,
                NibbleSent = false,
                BiteAtMs = nowMs + biteDelay,
                EscapeAtMs = nowMs + biteDelay + 3600,
                LastTickMs = nowMs
            };

            ActiveSessions[ch.Uid] = session;
            ch.Fishing = true;
            ch.FishX = pt.Value.px;
            ch.FishY = pt.Value.py;

            h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["px"] = pt.Value.px,
                ["py"] = pt.Value.py
            }));
        }

        private static void HandleHook(CharModel ch, int rid, long nowMs)
        {
            var h = ch.CharacterHandler;
            if (!ActiveSessions.TryGetValue(ch.Uid, out var s))
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_cau"));
                return;
            }

            if (s.Phase == "cho")
            {
                // Giật sớm trước khi cá cắn
                ActiveSessions.TryRemove(ch.Uid, out _);
                ch.Fishing = false;
                h.SendMessage(Service.Ack(rid, true));
                h.SendMessage(new Message("vancan", new { act = "so" }));
                h.SendMessage(new Message("vancan", new { act = "huy", why = "Giật quá sớm!" }));
                return;
            }

            if (s.Phase != "can")
            {
                h.SendMessage(Service.Ack(rid, true));
                return;
            }

            // Cá đã cắn -> roll loài cá & cân nặng, bắt đầu pha kéo ("keo")!
            var (fish, weight) = RollFish(s, nowMs);
            s.Fish = fish;
            s.Weight = weight;
            s.Phase = "keo";
            s.Distance = fish.Tier switch
            {
                "giao" => 68.0,
                "yeu" => 58.0,
                "linh" => 50.0,
                "la" => 36.0,
                _ => 42.0
            };
            s.Tension = 20.0;
            s.Rhythm = 0; // bơi
            s.Telegraph = 0;
            s.Holding = false;
            s.LastTickMs = nowMs;
            s.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(1300, 2100);

            h.SendMessage(Service.Ack(rid, true));
            h.SendMessage(new Message("vancan", new
            {
                act = "keo",
                d = (int)Math.Round(s.Distance),
                c = (int)Math.Round(s.Tension),
                n = s.Rhythm,
                b = s.Telegraph
            }));
        }

        private static void HandleHold(CharModel ch, int rid, JObject args)
        {
            bool hold = (args.Value<int?>("g") ?? 0) != 0;
            if (ActiveSessions.TryGetValue(ch.Uid, out var s))
            {
                s.Holding = hold;
            }
            if (ConBoss.Players.TryGetValue(ch.Uid, out var cp) && cp.Attached)
            {
                cp.Holding = hold;
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        private static void HandleConAttach(CharModel ch, int rid, long nowMs)
        {
            var h = ch.CharacterHandler;
            if (!string.Equals(ch.MapId, "van_can", StringComparison.OrdinalIgnoreCase) || ch.ZoneId != 1)
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_trong", toast: "Phải đứng trong Hồ Tây khu 1 mới gắn dây vào Côn Bằng."));
                return;
            }
            lock (ConLock)
            {
                if (ConBoss.Phase != "con")
                {
                    h.SendMessage(Service.Ack(rid, false, why: "chua_con", toast: "Cự Côn chưa trồi lên lúc này."));
                    return;
                }
                if (!IsNearWater(ch.X, ch.Y))
                {
                    h.SendMessage(Service.Ack(rid, false, why: "khong_ben", toast: "Đứng sát mép nước rồi hãy gắn dây vào Côn Bằng."));
                    return;
                }

                ActiveSessions.TryRemove(ch.Uid, out _);
                var cp = ConBoss.Players.GetOrAdd(ch.Uid, uid => new ConParticipant
                {
                    Uid = uid,
                    Char = ch,
                    Name = ch.Name,
                    Team = Math.Abs(uid.GetHashCode()) % 4
                });
                if (nowMs < cp.ReconnectAllowedAtMs)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "dut_cho", toast: "Dây vừa đứt — chờ nối lại."));
                    return;
                }
                cp.Char = ch;
                cp.Name = ch.Name;
                cp.Attached = true;
                cp.Holding = false;
                cp.Tension = 15.0;
                ch.Fishing = true;
                ch.FishX = ConBoss.X;
                ch.FishY = ConBoss.Y;

                h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                {
                    ["x"] = ConBoss.X,
                    ["y"] = ConBoss.Y
                }));
            }
        }

        private static void HandleConSkill(CharModel ch, int rid, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            int slot = args.Value<int?>("o") ?? 0;
            if (slot < 1 || slot > 2)
            {
                h.SendMessage(Service.Ack(rid, false, why: "sai_o"));
                return;
            }

            int maxSlots = GetRodSkillSlots(GetPlayerRodTier(ch));
            if (slot > maxSlots)
            {
                h.SendMessage(Service.Ack(rid, false, why: "o_khoa", toast: "Cần câu chưa đủ ô Ngư Quyết."));
                return;
            }

            var q = EnsureVcQuyet(ch);
            var oArr = q["o"] as JArray;
            string skillId = oArr != null && oArr.Count >= slot ? (oArr[slot - 1]?.Value<string>() ?? "") : "";
            if (string.IsNullOrEmpty(skillId) || !NguQuyetDefs.TryGetValue(skillId, out var def))
            {
                h.SendMessage(Service.Ack(rid, false, why: "o_trong", toast: "Ô này chưa lắp Ngư Quyết."));
                return;
            }

            lock (ConLock)
            {
                if (ConBoss.Phase != "con" || !ConBoss.Players.TryGetValue(ch.Uid, out var cp) || !cp.Attached)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "khong_day", toast: "Gắn dây vào Côn rồi mới dùng được Ngư Quyết."));
                    return;
                }

                int idx = slot - 1;
                if (nowMs < cp.SkillCdUntilMs[idx])
                {
                    h.SendMessage(Service.Ack(rid, false, why: "ky_hoi", toast: "Ngư Quyết chưa hồi."));
                    return;
                }

                int rodTier = GetPlayerRodTier(ch);
                double cdMult = rodTier >= 4 ? 0.8 : 1.0; // Côn Tu Kim Cần giảm hồi chiêu
                int cdMs = (int)Math.Round(def.cdMs * cdMult);
                cp.SkillCdUntilMs[idx] = nowMs + cdMs;
                cp.SkillBuffUntilMs[idx] = nowMs + def.durMs;
                cp.SkillBuffId[idx] = skillId;

                double baseDmg = 180.0 * (1.0 + rodTier * 0.25) * def.dmgMult;
                if (skillId == "pha_lang" && ConBoss.Rhythm == 3) baseDmg *= 1.65;
                if (skillId == "cuu_van") baseDmg *= 1.5;
                if (skillId == "loi_dan") cp.Tension = Math.Min(92.0, cp.Tension + 22.0);
                if (skillId == "kim_tu")
                {
                    // Kim Tu Triền: trói Côn hết quẫy, dây giảm căng!
                    if (ConBoss.Rhythm == 1) ConBoss.Rhythm = 0;
                    cp.Tension = Math.Max(0, cp.Tension - 35.0);
                }
                if (skillId == "thu_tuyen" || skillId == "hai_trieu")
                {
                    cp.Tension = Math.Max(0, cp.Tension - 20.0);
                }

                int dmgInt = (int)Math.Round(baseDmg);
                cp.TotalDamage += dmgInt;
                ConBoss.CurHp = Math.Max(0, ConBoss.CurHp - dmgInt);
                ConBoss.HpPct = Math.Clamp(ConBoss.CurHp * 100.0 / ConBoss.MaxHp, 0.0, 100.0);

                h.SendMessage(Service.Ack(rid, true));
                h.SendMessage(new Message("vancan", new
                {
                    act = "conKy",
                    o = slot,
                    id = skillId,
                    hoi = cdMs,
                    het = def.durMs,
                    st = dmgInt,
                    nhat = def.hits
                }));
            }
        }

        private static (FishDef fish, int weight) RollFish(FishingSession s, long nowMs)
        {
            string law = GetTodayLaw(nowMs);
            string spotTier = null;
            lock (SpotsLock)
            {
                foreach (var sp in _waterSpots)
                {
                    double dx = sp.X - s.Px, dy = sp.Y - s.Py;
                    if (dx * dx + dy * dy <= 66 * 66)
                    {
                        spotTier = sp.Tier;
                        break;
                    }
                }
            }

            int baitBonus = s.BaitId switch
            {
                "long_huong" => 40,
                "huyet_tinh" => 28,
                "van_khau" => 20,
                "linh_nhi" => 12,
                "ngoc_ha" => 6,
                _ => 0
            };
            int rodBonus = s.RodTier * 5;
            int depthBonus = s.Power >= 0.68 ? 10 : (s.Power >= 0.34 ? 4 : 0);

            int wPham = 48;
            int wLinh = 28 + baitBonus / 2 + rodBonus;
            int wYeu = 12 + baitBonus + rodBonus + depthBonus;
            int wGiao = 3 + baitBonus / 2 + rodBonus / 2 + (law == "linh_trieu" ? 6 : 0);
            int wLa = law == "lang_song" ? 18 : 9;

            if (spotTier == "giao") wGiao += 45;
            else if (spotTier == "yeu") wYeu += 50;
            else if (spotTier == "linh") wLinh += 45;
            else if (spotTier == "pham") wPham += 30;

            int total = wPham + wLinh + wYeu + wGiao + wLa;
            int roll = ServerUtils.RandomNumber(0, total);
            string chosenTier;
            if (roll < wGiao) chosenTier = "giao";
            else if (roll < wGiao + wYeu) chosenTier = "yeu";
            else if (roll < wGiao + wYeu + wLinh) chosenTier = "linh";
            else if (roll < wGiao + wYeu + wLinh + wLa) chosenTier = "la";
            else chosenTier = "pham";

            var candidates = FishTable.Where(f => f.Tier == chosenTier).ToArray();
            var fish = candidates[ServerUtils.RandomNumber(0, candidates.Length)];

            double weightMult = 1.0 + s.RodTier * 0.08 + (law == "nuoc_duc" ? 0.15 : 0.0) + (spotTier == chosenTier ? 0.18 : 0.0);
            double u = ServerUtils.RandomDouble();
            // Phân bố nghiêng về nhẹ-trung, thi thoảng nổ cá cực đại (15k - 160k cân!)
            double curve = u * u;
            int weight = (int)Math.Round((fish.MinWeight + (fish.MaxWeight - fish.MinWeight) * curve) * weightMult);
            weight = Math.Max(1, weight);
            return (fish, weight);
        }

        /// <summary>
        /// Gọi từ ZoneHandler.Tick (10Hz) khi có người trong map `van_can` (Khu 1).
        /// </summary>
        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || !string.Equals(zone.Map.Id, "van_can", StringComparison.OrdinalIgnoreCase) || zone.Id != 1)
                return;

            EnsureWaterSpots(nowMs, broadcast: true);
            TickConBang(zone, nowMs);

            foreach (var kv in ActiveSessions)
            {
                var s = kv.Value;
                if (s.Char == null || s.Char.Zone != zone || s.Char.Downed)
                {
                    ActiveSessions.TryRemove(kv.Key, out _);
                    if (s.Char != null) s.Char.Fishing = false;
                    continue;
                }

                if (s.Phase == "cho")
                {
                    if (!s.NibbleSent && nowMs >= s.NibbleAtMs)
                    {
                        s.NibbleSent = true;
                        s.Char.CharacterHandler.SendMessage(new Message("vancan", new { act = "ria" }));
                    }
                    if (nowMs >= s.BiteAtMs)
                    {
                        s.Phase = "can";
                        s.Char.CharacterHandler.SendMessage(new Message("vancan", new { act = "can" }));
                    }
                }
                else if (s.Phase == "can")
                {
                    if (nowMs >= s.EscapeAtMs)
                    {
                        ActiveSessions.TryRemove(kv.Key, out _);
                        s.Char.Fishing = false;
                        s.Char.CharacterHandler.SendMessage(new Message("vancan", new { act = "nha" }));
                    }
                }
                else if (s.Phase == "keo")
                {
                    double dt = Math.Clamp((nowMs - s.LastTickMs) / 1000.0, 0.05, 0.35);
                    s.LastTickMs = nowMs;

                    // Chuyển nhịp cá (bơi -> báo giãy -> giãy -> mỏi)
                    if (s.Rhythm == 0 && s.Telegraph == 0 && nowMs >= s.NextRhythmAtMs - 550)
                    {
                        if (s.Fish.Tier != "la" && ServerUtils.RandomNumber(0, 100) < 65)
                            s.Telegraph = 1;
                    }
                    if (nowMs >= s.NextRhythmAtMs)
                    {
                        if (s.Telegraph == 1)
                        {
                            s.Rhythm = 1; // Giãy!
                            s.Telegraph = 0;
                            s.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(900, 1500);
                        }
                        else if (s.Rhythm == 1)
                        {
                            s.Rhythm = 3; // Mỏi! (cơ hội kéo mạnh)
                            s.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(1400, 2200);
                        }
                        else if (s.Rhythm == 3)
                        {
                            s.Rhythm = ServerUtils.RandomNumber(0, 100) < 30 ? 2 : 0;
                            s.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(1200, 2000);
                        }
                        else
                        {
                            s.Rhythm = 0;
                            s.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(1100, 1800);
                        }
                    }

                    double rodPullBonus = 1.0 + s.RodTier * 0.14;
                    double rodResist = Math.Max(0.55, 1.0 - s.RodTier * 0.08);
                    double diff = s.Fish.PullDifficulty;

                    if (s.Holding)
                    {
                        switch (s.Rhythm)
                        {
                            case 3: // Mỏi -> kéo cực nhanh, ít căng
                                s.Distance -= 36.0 * rodPullBonus * dt;
                                s.Tension += 8.0 * rodResist * dt;
                                break;
                            case 1: // Giãy -> giữ sẽ tăng căng cực nhanh!
                                s.Distance -= 4.0 * dt;
                                s.Tension += 54.0 * diff * rodResist * dt;
                                break;
                            case 2: // Lặn -> kéo chậm, hơi căng
                                s.Distance -= 12.0 * rodPullBonus * dt;
                                s.Tension += 26.0 * diff * rodResist * dt;
                                break;
                            default: // Bơi -> kéo ổn định
                                s.Distance -= 24.0 * rodPullBonus * dt;
                                s.Tension += 17.0 * diff * rodResist * dt;
                                break;
                        }
                    }
                    else
                    {
                        s.Tension -= 44.0 * dt;
                        double drift = (s.Rhythm == 1 || s.Rhythm == 2) ? 13.0 * diff : 4.5;
                        s.Distance += drift * dt;
                    }

                    s.Tension = Math.Clamp(s.Tension, 0.0, 100.0);

                    if (s.Distance <= 0.0)
                    {
                        ActiveSessions.TryRemove(kv.Key, out _);
                        s.Char.Fishing = false;
                        FinishCatchSuccess(zone, s, nowMs);
                    }
                    else if (s.Tension >= 100.0)
                    {
                        ActiveSessions.TryRemove(kv.Key, out _);
                        s.Char.Fishing = false;
                        s.Char.CharacterHandler.SendMessage(new Message("vancan", new
                        {
                            act = "ket",
                            kq = "dut",
                            bac = s.Fish.Tier
                        }));
                    }
                    else if (s.Distance >= 100.0)
                    {
                        ActiveSessions.TryRemove(kv.Key, out _);
                        s.Char.Fishing = false;
                        s.Char.CharacterHandler.SendMessage(new Message("vancan", new
                        {
                            act = "ket",
                            kq = "song",
                            bac = s.Fish.Tier
                        }));
                    }
                    else
                    {
                        s.Char.CharacterHandler.SendMessage(new Message("vancan", new
                        {
                            act = "keo",
                            d = (int)Math.Round(s.Distance),
                            c = (int)Math.Round(s.Tension),
                            n = s.Rhythm,
                            b = s.Telegraph
                        }));
                    }
                }
            }
        }

        private static void FinishCatchSuccess(Zone zone, FishingSession s, long nowMs)
        {
            var ch = s.Char;
            var h = ch.CharacterHandler;
            var fish = s.Fish;
            var daily = EnsureDailyStats(ch, nowMs);

            int curNl = daily.Value<int?>("nl") ?? 0;
            int curCa = daily.Value<int?>("ca") ?? 0;
            int nlGain = Math.Min(Math.Max(0, DailyNguLanCap - curNl), fish.BaseNl);
            daily["nl"] = curNl + nlGain;
            daily["ca"] = curCa + 1;

            var rewards = new List<string>();
            if (nlGain > 0)
            {
                AddItem(ch, "ngu_lan", nlGain);
            }

            // Vật lạ Bình Rượu -> tặng item vc_binh_ruou để trả Lão Ngư Ông
            if (fish.Id == "binh_ruou")
            {
                AddItem(ch, "vc_binh_ruou", 1);
                rewards.Add("Bình Rượu Lão Ngư ×1");
            }
            // Cá lớn / Giao Ngư có tỉ lệ thưởng thêm mồi xịn hoặc hộp Ngư Quyết
            if (fish.Tier == "giao" && ServerUtils.RandomNumber(0, 100) < 35)
            {
                AddItem(ch, "vc_hop_ngu_quyet", 1);
                rewards.Add("Hộp Ngư Quyết ×1");
            }
            else if (fish.Tier == "yeu" && ServerUtils.RandomNumber(0, 100) < 30)
            {
                AddItem(ch, "vc_moi_van_khau", 1);
                rewards.Add("Vân Linh Khâu ×1");
            }

            // Cộng EXP & Linh Thạch nhẹ
            int expGain = fish.BaseExp * DatabaseManager.Manager.gI().ExpUp;
            ch.Exp += expGain;
            rewards.Add($"+{expGain} Đạo Hạnh");

            // Cập nhật Ngư Phổ trong flags["nguPho"]
            var flags = ch.SaveData["flags"] as JObject;
            var nguPho = flags["nguPho"] as JObject;
            if (nguPho == null)
            {
                nguPho = new JObject();
                flags["nguPho"] = nguPho;
            }
            int prevBest = nguPho.Value<int?>(fish.Id) ?? 0;
            bool isNewPho = prevBest <= 0;
            bool isPhoRecord = !isNewPho && s.Weight > prevBest;
            if (s.Weight > prevBest) nguPho[fish.Id] = s.Weight;

            // GĐ 29: Ghi nhận câu được cá >= 1 vạn cân (10.000 cân) và tự kiểm tra tiến độ nhiệm vụ
            if (s.Weight >= 10_000)
            {
                flags["ca_van_can"] = true;
                QuestHandler.TryAutoAdvance(ch);
            }

            // Danh hiệu Côn Bằng Khách nếu câu được cá >= 150.000 cân
            if (s.Weight >= 150_000)
            {
                var dh = ch.SaveData["danhHieu"] as JObject;
                if (dh == null) { dh = new JObject(); ch.SaveData["danhHieu"] = dh; }
                var soHuu = dh["soHuu"] as JArray ?? new JArray();
                if (!soHuu.Any(x => x?.Value<string>() == "con_bang_khach"))
                {
                    soHuu.Add("con_bang_khach");
                    dh["soHuu"] = soHuu;
                    rewards.Add("Danh hiệu: Côn Bằng Khách");
                }
            }

            bool isDailyRecord = RecordToBoard(ch, fish, s.Weight, nowMs);

            ch.Dirty = true;
            h.PushState("vc_catch");

            h.SendMessage(new Message("vancan", new
            {
                act = "ket",
                kq = "len",
                ca = fish.Id,
                bac = fish.Tier,
                can = s.Weight,
                nl = nlGain,
                nlNgay = curNl + nlGain,
                tran = DailyNguLanCap,
                kyLuc = isDailyRecord,
                pho = new { moi = isNewPho, kyLuc = isPhoRecord, qua = Array.Empty<string>() },
                qua = rewards
            }));

            // Báo cho những người chơi khác quanh hồ thấy cá nhảy lên!
            zone.ZoneHandler.BroadcastExcept(ch.Uid, new Message("vancan", new
            {
                act = "nguoi",
                id = ch.Uid,
                ca = fish.Id,
                can = s.Weight
            }));

            // Cá lớn (>= 8.000 cân hoặc Giao Ngư) thông báo toàn hồ giống bản gốc!
            if (s.Weight >= 8000 || fish.Tier == "giao")
            {
                string weightFmt = s.Weight.ToString("N0").Replace(',', '.');
                zone.ZoneHandler.Broadcast(Service.Chat("sys", "Hồ Tây",
                    $"{ch.Name} câu được {fish.Name} nặng {weightFmt} cân!"));
            }
        }

        private static bool RecordToBoard(CharModel ch, FishDef fish, int weight, long nowMs)
        {
            if (fish.Tier == "la") return false;
            string today = GetVnDayKey(nowMs);
            lock (BoardLock)
            {
                if (_boardDayKey != today)
                {
                    _boardDayKey = today;
                    DailyBoard.Clear();
                }

                bool isNewTop = DailyBoard.Count == 0 || weight > DailyBoard[0].Weight;
                UpdateBoardList(DailyBoard, ch, fish, weight, nowMs);
                UpdateBoardList(WeeklyBoard, ch, fish, weight, nowMs);
                return isNewTop;
            }
        }

        private static void UpdateBoardList(List<TopEntry> list, CharModel ch, FishDef fish, int weight, long nowMs)
        {
            var existing = list.FirstOrDefault(e => e.Uid == ch.Uid);
            if (existing != null)
            {
                if (weight > existing.Weight)
                {
                    existing.Weight = weight;
                    existing.FishId = fish.Id;
                    existing.Tier = fish.Tier;
                    existing.Name = ch.Name;
                    existing.AtMs = nowMs;
                }
            }
            else
            {
                list.Add(new TopEntry
                {
                    Uid = ch.Uid,
                    Name = ch.Name,
                    FishId = fish.Id,
                    Tier = fish.Tier,
                    Weight = weight,
                    AtMs = nowMs
                });
            }
            list.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            if (list.Count > 20) list.RemoveRange(20, list.Count - 20);
        }

        private static void HandleBoard(CharModel ch, int rid, long nowMs)
        {
            string today = GetVnDayKey(nowMs);
            object[] ngay, tuan;
            lock (BoardLock)
            {
                if (_boardDayKey != today)
                {
                    _boardDayKey = today;
                    DailyBoard.Clear();
                }
                ngay = DailyBoard.Take(10).Select(e => (object)new
                {
                    ten = e.Name,
                    ca = e.FishId,
                    bac = e.Tier,
                    can = e.Weight,
                    la = e.Uid == ch.Uid
                }).ToArray();
                tuan = WeeklyBoard.Take(10).Select(e => (object)new
                {
                    ten = e.Name,
                    ca = e.FishId,
                    bac = e.Tier,
                    can = e.Weight,
                    la = e.Uid == ch.Uid
                }).ToArray();
            }

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["ngay"] = ngay,
                ["tuan"] = tuan
            }));
        }

        private static void HandleShopExchange(CharModel ch, int rid, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            string ma = (args.Value<string>("ma") ?? "").Trim();

            // Trả Bình Rượu Lão Ngư
            if (string.Equals(ma, "tra_ruou", StringComparison.OrdinalIgnoreCase))
            {
                if (!RemoveItem(ch, "vc_binh_ruou", 1))
                {
                    h.SendMessage(Service.Ack(rid, false, why: "khong_ruou", toast: "Không có Bình Rượu nào để trả."));
                    return;
                }
                AddItem(ch, "ngu_lan", 15);
                AddItem(ch, "vc_moi_ngoc_ha", 3);
                ch.Dirty = true;
                h.PushState("vc_tra_ruou");
                h.SendMessage(Service.Ack(rid, true, toast: "Lão Ngư Ông cười khà khà tặng lại +15 Ngư Lân & 3 Mồi Ngọc Hà!"));
                return;
            }

            if (!QuayItems.TryGetValue(ma, out var def))
            {
                h.SendMessage(Service.Ack(rid, false, why: "hang_la", toast: "Quầy không có món ấy."));
                return;
            }

            if (def.OneTime && CountItem(ch, def.ItemId) > 0)
            {
                h.SendMessage(Service.Ack(rid, false, why: "da_co", toast: "Đã có món này rồi."));
                return;
            }

            if (def.CraftMats != null && def.CraftMats.Count > 0)
            {
                foreach (var mat in def.CraftMats)
                {
                    if (CountItem(ch, mat.Key) < mat.Value)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "thieu_vat", toast: "Thiếu nguyên liệu luyện."));
                        return;
                    }
                }
                foreach (var mat in def.CraftMats)
                    RemoveItem(ch, mat.Key, mat.Value);
            }
            else if (def.Gia > 0)
            {
                if (CountItem(ch, "ngu_lan") < def.Gia)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "thieu_ngu_lan", toast: "Không đủ Ngư Lân."));
                    return;
                }
                RemoveItem(ch, "ngu_lan", def.Gia);
            }

            AddItem(ch, def.ItemId, def.Qty);
            ch.Dirty = true;
            h.PushState("vc_doi");
            string itemName = Cache.Gi().Items.TryGetValue(def.ItemId, out var tpl) ? tpl.Name : def.ItemId;
            h.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi thành công {itemName} ×{def.Qty}!"));
        }

        private static void HandleOpenBox(CharModel ch, int rid, JObject args)
        {
            var h = ch.CharacterHandler;
            string boxKind = (args.Value<string>("id") ?? "").Trim().ToLowerInvariant();
            string boxItem = boxKind == "thuong" ? "vc_hop_ngu_quyet_thuong" : "vc_hop_ngu_quyet";

            if (!RemoveItem(ch, boxItem, 1))
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_hop", toast: "Không có hộp này trong túi."));
                return;
            }

            string[] pool = boxKind == "thuong"
                ? new[] { "hai_trieu", "loi_dan", "kinh_ba", "kim_tu", "cuu_van" }
                : new[] { "thu_tuyen", "pha_lang", "hai_trieu", "loi_dan", "kinh_ba", "kim_tu" };
            string picked = pool[ServerUtils.RandomNumber(0, pool.Length)];
            string bookItem = "vc_ngu_quyet_" + picked;
            AddItem(ch, bookItem, 1);
            ch.Dirty = true;
            h.PushState("vc_hop");

            string bookName = Cache.Gi().Items.TryGetValue(bookItem, out var tpl) ? tpl.Name : bookItem;
            h.SendMessage(Service.Ack(rid, true, toast: $"Mở hộp nhận được {bookName}!"));
        }

        private static JObject EnsureVcQuyet(CharModel ch)
        {
            var flags = ch.SaveData["flags"] as JObject;
            if (flags == null) { flags = new JObject(); ch.SaveData["flags"] = flags; }
            var q = flags["vcQuyet"] as JObject;
            if (q == null)
            {
                q = new JObject
                {
                    ["hoc"] = new JObject(),
                    ["o"] = new JArray("", "")
                };
                flags["vcQuyet"] = q;
            }
            if (q["hoc"] is not JObject) q["hoc"] = new JObject();
            if (q["o"] is not JArray arr || arr.Count < 2) q["o"] = new JArray("", "");
            return q;
        }

        private static void HandleLearnSkill(CharModel ch, int rid, JObject args)
        {
            var h = ch.CharacterHandler;
            string id = (args.Value<string>("id") ?? "").Trim();
            if (!NguQuyetSlots.ContainsKey(id))
            {
                h.SendMessage(Service.Ack(rid, false, why: "hang_la", toast: "Ngư Quyết không hợp lệ."));
                return;
            }

            string bookItem = "vc_ngu_quyet_" + id;
            if (!RemoveItem(ch, bookItem, 1))
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_sach", toast: "Không có sách Ngư Quyết này trong túi."));
                return;
            }

            var q = EnsureVcQuyet(ch);
            var hoc = (JObject)q["hoc"];
            if ((hoc.Value<int?>(id) ?? 0) > 0)
            {
                // Đã học rồi -> trả sách đổi Ngư Lân
                AddItem(ch, "ngu_lan", 15);
                ch.Dirty = true;
                h.PushState("vc_tra_sach");
                h.SendMessage(Service.Ack(rid, true, toast: "Đã trả sách Ngư Quyết thừa, nhận +15 Ngư Lân!"));
            }
            else
            {
                hoc[id] = 1;
                ch.Dirty = true;
                h.PushState("vc_hoc");
                h.SendMessage(Service.Ack(rid, true, toast: "Đã lĩnh ngộ Ngư Quyết thành công!"));
            }
        }

        private static void HandleEquipSkill(CharModel ch, int rid, JObject args)
        {
            var h = ch.CharacterHandler;
            int slot = args.Value<int?>("o") ?? 0;
            string id = (args.Value<string>("id") ?? "").Trim();
            if (slot < 1 || slot > 2)
            {
                h.SendMessage(Service.Ack(rid, false, why: "sai_o"));
                return;
            }

            int maxSlots = GetRodSkillSlots(GetPlayerRodTier(ch));
            if (slot > maxSlots && !string.IsNullOrEmpty(id))
            {
                h.SendMessage(Service.Ack(rid, false, why: "o_khoa", toast: "Cần câu đang dùng chưa có ô này."));
                return;
            }

            var q = EnsureVcQuyet(ch);
            var hoc = (JObject)q["hoc"];
            var oArr = (JArray)q["o"];

            if (!string.IsNullOrEmpty(id))
            {
                if (!NguQuyetSlots.TryGetValue(id, out int reqSlot) || reqSlot != slot)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "sai_o", toast: "Ngư Quyết này không lắp vào ô ấy."));
                    return;
                }
                if ((hoc.Value<int?>(id) ?? 0) <= 0)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "chua_hoc", toast: "Chưa học Ngư Quyết này."));
                    return;
                }
            }

            oArr[slot - 1] = id;
            ch.Dirty = true;
            h.PushState("vc_lap");
            h.SendMessage(Service.Ack(rid, true, toast: string.IsNullOrEmpty(id) ? $"Đã tháo Ngư Quyết ô {slot}." : $"Đã lắp Ngư Quyết vào ô {slot}!"));
        }

        private static void TickConBang(Zone zone, long nowMs)
        {
            // Kiểm tra lịch tự động Côn Bằng (12:30 và 19:30 giờ VN)
            var vnNow = DateTimeOffset.FromUnixTimeMilliseconds(nowMs + VnOffsetMs).UtcDateTime;
            string slotKey = null;
            if (vnNow.Hour == 12 && vnNow.Minute == 30) slotKey = $"{vnNow:yyyy-MM-dd}@12:30";
            else if (vnNow.Hour == 19 && vnNow.Minute == 30) slotKey = $"{vnNow:yyyy-MM-dd}@19:30";

            lock (ConLock)
            {
                if (slotKey != null && ConBoss.Phase == "none" && ConBoss.TriggeredSlotKey != slotKey)
                {
                    ConBoss.TriggeredSlotKey = slotKey;
                    ConBoss.Phase = "bao";
                    ConBoss.X = 960;
                    ConBoss.Y = 520;
                    ConBoss.MaxHp = 25000.0;
                    ConBoss.CurHp = ConBoss.MaxHp;
                    ConBoss.HpPct = 100.0;
                    ConBoss.Rhythm = 0;
                    ConBoss.Telegraph = 0;
                    ConBoss.StartedAtMs = nowMs;
                    ConBoss.SurfaceAtMs = nowMs + 30_000;
                    ConBoss.EndsAtMs = nowMs + 30_000 + 360_000;
                    ConBoss.NextRhythmAtMs = ConBoss.SurfaceAtMs + 4000;
                    ConBoss.NextAttackAtMs = ConBoss.SurfaceAtMs + 9000;
                    ConBoss.Players.Clear();
                    zone.ZoneHandler.Broadcast(new Message("vancan", new { act = "conBao", x = ConBoss.X, y = ConBoss.Y }));
                }

                if (ConBoss.Phase == "none") return;

                if (ConBoss.Phase == "bao")
                {
                    if (nowMs >= ConBoss.SurfaceAtMs)
                    {
                        ConBoss.Phase = "con";
                        ConBoss.LastBroadcastMs = 0;
                        ConBoss.LastTopBroadcastMs = 0;
                    }
                    return;
                }

                // Phase == "con"
                // 1. Nhịp Côn Bằng (0=Thở, 1=Quẫy, 2=Lặn hồi sức, 3=Kiệt)
                if (ConBoss.Rhythm == 0 && ConBoss.Telegraph == 0 && nowMs >= ConBoss.NextRhythmAtMs - 1200)
                {
                    if (ServerUtils.RandomNumber(0, 100) < 70) ConBoss.Telegraph = 1;
                }
                if (nowMs >= ConBoss.NextRhythmAtMs)
                {
                    if (ConBoss.Telegraph == 1)
                    {
                        ConBoss.Rhythm = 1; // Quẫy!
                        ConBoss.Telegraph = 0;
                        ConBoss.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(2400, 3600);
                    }
                    else if (ConBoss.Rhythm == 1)
                    {
                        ConBoss.Rhythm = 3; // Kiệt (cơ hội kéo mạnh!)
                        ConBoss.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(3200, 4500);
                    }
                    else if (ConBoss.Rhythm == 3)
                    {
                        ConBoss.Rhythm = ServerUtils.RandomNumber(0, 100) < 28 ? 2 : 0;
                        ConBoss.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(2400, 3400);
                    }
                    else
                    {
                        ConBoss.Rhythm = 0;
                        ConBoss.NextRhythmAtMs = nowMs + ServerUtils.RandomNumber(2400, 3600);
                    }
                }

                // Lặn hồi sức nhẹ
                if (ConBoss.Rhythm == 2 && ConBoss.CurHp < ConBoss.MaxHp)
                {
                    ConBoss.CurHp = Math.Min(ConBoss.MaxHp, ConBoss.CurHp + ConBoss.MaxHp * 0.0012);
                }

                // 2. Phun Bắc Minh Thủy Chưởng về phía người đang gắn dây
                if (nowMs >= ConBoss.NextAttackAtMs)
                {
                    ConBoss.NextAttackAtMs = nowMs + ServerUtils.RandomNumber(7500, 12000);
                    var targets = ConBoss.Players.Values
                        .Where(p => p.Attached && p.Char != null && p.Char.Zone == zone)
                        .OrderBy(_ => ServerUtils.RandomNumber(0, 1000))
                        .Take(4)
                        .Select(p => new { id = p.Uid, x = p.Char.X, y = p.Char.Y })
                        .ToArray();
                    if (targets.Length > 0)
                    {
                        zone.ZoneHandler.Broadcast(new Message("vancan", new
                        {
                            act = "conDon",
                            x = ConBoss.X,
                            y = ConBoss.Y,
                            tu = 500,
                            bay = 700,
                            n = targets.Length,
                            muc = targets
                        }));
                    }
                }

                // 3. Cập nhật kéo dây từng người chơi gắn dây
                int attachedCount = 0;
                double[] teamDmg = new double[4];
                foreach (var p in ConBoss.Players.Values)
                {
                    teamDmg[p.Team % 4] += p.TotalDamage;
                    if (!p.Attached) continue;
                    if (p.Char == null || p.Char.Zone != zone || p.Char.Downed)
                    {
                        p.Attached = false;
                        p.Holding = false;
                        continue;
                    }
                    attachedCount++;
                    int rodTier = GetPlayerRodTier(p.Char);
                    double rodResist = Math.Max(0.55, 1.0 - rodTier * 0.08);
                    bool cuuVanActive = p.SkillBuffId[1] == "cuu_van" && nowMs < p.SkillBuffUntilMs[1];
                    bool haiTrieuActive = p.SkillBuffId[0] == "hai_trieu" && nowMs < p.SkillBuffUntilMs[0];
                    bool thuTuyenActive = p.SkillBuffId[0] == "thu_tuyen" && nowMs < p.SkillBuffUntilMs[0];

                    if (p.Holding)
                    {
                        double dmgTick = 26.0 * (1.0 + rodTier * 0.25);
                        double tensionGain = 2.4 * rodResist;
                        if (ConBoss.Rhythm == 3 || cuuVanActive) { dmgTick *= 1.85; tensionGain *= 0.55; }
                        else if (ConBoss.Rhythm == 1) { dmgTick *= 0.25; tensionGain = 7.8 * rodResist; }
                        else if (ConBoss.Rhythm == 2) { dmgTick *= 0.4; tensionGain = 4.2 * rodResist; }

                        if (haiTrieuActive) { dmgTick *= 1.35; tensionGain *= 0.65; }
                        else if (thuTuyenActive) { dmgTick *= 1.25; tensionGain *= 0.7; }

                        // Bằng Vũ Thiên Cần: có tỉ lệ bạo kích x2
                        bool isCrit = rodTier >= 5 && ServerUtils.RandomNumber(0, 100) < 22;
                        if (isCrit) dmgTick *= 2.0;

                        p.TotalDamage += dmgTick;
                        teamDmg[p.Team % 4] += dmgTick;
                        ConBoss.CurHp = Math.Max(0, ConBoss.CurHp - dmgTick);
                        p.Tension = Math.Min(100.0, p.Tension + tensionGain);

                        if (p.Tension >= 100.0)
                        {
                            p.Attached = false;
                            p.Holding = false;
                            p.Tension = 0;
                            p.ReconnectAllowedAtMs = nowMs + 5000;
                            p.Char.Fishing = false;
                            p.Char.CharacterHandler.SendMessage(new Message("vancan", new { act = "conDut", noi = 5000 }));
                        }
                    }
                    else
                    {
                        p.Tension = Math.Max(0.0, p.Tension - 4.8);
                    }
                }

                ConBoss.HpPct = Math.Clamp(ConBoss.CurHp * 100.0 / ConBoss.MaxHp, 0.0, 100.0);

                // 4. Kiểm tra kết thúc (hóa Bằng khi Hp <= 0 hoặc lặn mất khi hết giờ)
                if (ConBoss.CurHp <= 0.0 || nowMs >= ConBoss.EndsAtMs)
                {
                    bool won = ConBoss.CurHp <= 0.0;
                    FinishConBang(zone, won, teamDmg, nowMs);
                    return;
                }

                // 5. Đồng bộ trạng thái Côn Bằng (mỗi 200ms) và bảng sát thương (mỗi 1.5s)
                if (nowMs - ConBoss.LastBroadcastMs >= 200)
                {
                    ConBoss.LastBroadcastMs = nowMs;
                    var ranked = ConBoss.Players.Values
                        .Where(p => p.TotalDamage > 0)
                        .OrderByDescending(p => p.TotalDamage)
                        .ToList();

                    foreach (var ch in zone.Characters.Values)
                    {
                        ConBoss.Players.TryGetValue(ch.Uid, out var cp);
                        int rank = cp != null ? ranked.FindIndex(x => x.Uid == ch.Uid) + 1 : 0;
                        object[] kyArr = BuildConSkillState(ch, cp, nowMs);
                        ch.CharacterHandler.SendMessage(new Message("vancan", new
                        {
                            act = "con",
                            x = ConBoss.X,
                            y = ConBoss.Y,
                            K = Math.Round(ConBoss.HpPct, 1),
                            n = ConBoss.Rhythm,
                            b = ConBoss.Telegraph,
                            so = attachedCount,
                            gan = (cp != null && cp.Attached) ? 1 : 0,
                            c = cp != null ? (int)Math.Round(cp.Tension) : 0,
                            noi = (cp != null && nowMs < cp.ReconnectAllowedAtMs) ? (int)(cp.ReconnectAllowedAtMs - nowMs) : 0,
                            st = cp != null ? (int)Math.Round(cp.TotalDamage) : 0,
                            hg = rank,
                            doi = cp != null ? cp.Team : -1,
                            ky = kyArr,
                            kq = ""
                        }));
                    }
                }

                if (nowMs - ConBoss.LastTopBroadcastMs >= 1500)
                {
                    ConBoss.LastTopBroadcastMs = nowMs;
                    var topList = ConBoss.Players.Values
                        .Where(p => p.TotalDamage > 0)
                        .OrderByDescending(p => p.TotalDamage)
                        .Take(10)
                        .Select(p => new { ten = p.Name, st = (int)Math.Round(p.TotalDamage), doi = p.Team })
                        .ToArray();
                    zone.ZoneHandler.Broadcast(new Message("vancan", new
                    {
                        act = "conTop",
                        tp = topList,
                        dd = teamDmg.Select(d => (int)Math.Round(d)).ToArray(),
                        so = ConBoss.Players.Count
                    }));
                }
            }
        }

        private static object[] BuildConSkillState(CharModel ch, ConParticipant cp, long nowMs)
        {
            var q = EnsureVcQuyet(ch);
            var oArr = q["o"] as JArray;
            int maxSlots = GetRodSkillSlots(GetPlayerRodTier(ch));
            var res = new object[2];
            for (int i = 0; i < 2; i++)
            {
                string id = (i < maxSlots && oArr != null && oArr.Count > i) ? (oArr[i]?.Value<string>() ?? "") : "";
                if (string.IsNullOrEmpty(id))
                {
                    res[i] = null;
                }
                else
                {
                    int hoi = cp != null ? Math.Max(0, (int)(cp.SkillCdUntilMs[i] - nowMs)) : 0;
                    int het = cp != null ? Math.Max(0, (int)(cp.SkillBuffUntilMs[i] - nowMs)) : 0;
                    res[i] = new object[] { id, hoi, het };
                }
            }
            return res;
        }

        private static void FinishConBang(Zone zone, bool won, double[] teamDmg, long nowMs)
        {
            if (won) _conWinCount++;
            int winTeam = 0;
            for (int i = 1; i < 4; i++)
                if (teamDmg[i] > teamDmg[winTeam]) winTeam = i;

            var ranked = ConBoss.Players.Values
                .Where(p => p.TotalDamage > 0)
                .OrderByDescending(p => p.TotalDamage)
                .ToList();

            var topArr = ranked.Take(10)
                .Select(p => new { ten = p.Name, st = (int)Math.Round(p.TotalDamage), doi = p.Team })
                .ToArray();
            var ddArr = teamDmg.Select(d => (int)Math.Round(d)).ToArray();

            ConParticipant treasureWinner = (won && ranked.Count > 0) ? ranked[0] : null;

            foreach (var ch in zone.Characters.Values)
            {
                ch.Fishing = false;
                ConBoss.Players.TryGetValue(ch.Uid, out var cp);
                int rank = cp != null ? ranked.FindIndex(x => x.Uid == ch.Uid) + 1 : 0;
                double dmg = cp?.TotalDamage ?? 0;
                int bac = dmg >= 3000 ? 3 : dmg >= 1000 ? 2 : dmg > 0 ? 1 : 0;
                var qua = new List<string>();

                if (won && bac > 0)
                {
                    int nlReward = rank == 1 ? 30 : rank <= 3 ? 20 : 10;
                    int ltReward = rank == 1 ? 1000 : rank <= 3 ? 600 : 300;
                    AddItem(ch, "ngu_lan", nlReward);
                    ch.Stones += ltReward;
                    qua.Add($"Ngư Lân ×{nlReward}");
                    qua.Add($"Linh Thạch ×{ltReward}");

                    if (rank == 1)
                    {
                        AddItem(ch, "vc_rau_con_bang", 1);
                        AddItem(ch, "vc_vay_con_bang", 2);
                        AddItem(ch, "vc_hop_ngu_quyet_thuong", 1);
                        qua.Add("Râu Côn Bằng ×1");
                        qua.Add("Vảy Côn Bằng ×2");
                        qua.Add("Hộp Ngư Quyết Thượng ×1");
                    }
                    else if (rank <= 3)
                    {
                        AddItem(ch, "vc_vay_con_bang", 1);
                        AddItem(ch, "vc_hop_ngu_quyet_thuong", 1);
                        qua.Add("Vảy Côn Bằng ×1");
                        qua.Add("Hộp Ngư Quyết Thượng ×1");
                    }
                    else
                    {
                        AddItem(ch, "vc_hop_ngu_quyet", 1);
                        qua.Add("Hộp Ngư Quyết ×1");
                    }
                    ch.Dirty = true;
                    ch.CharacterHandler.PushState("vc_con_reward");
                }

                object bvObj = treasureWinner != null
                    ? new { la = treasureWinner.Uid == ch.Uid, ten = treasureWinner.Name, n = 1 }
                    : null;

                ch.CharacterHandler.SendMessage(new Message("vancan", new
                {
                    act = "conKet",
                    kq = won ? "len" : "lan",
                    x = ConBoss.X,
                    y = ConBoss.Y,
                    bac,
                    hg = rank,
                    st = (int)Math.Round(dmg),
                    doi = cp != null ? cp.Team : -1,
                    dt = won ? winTeam : -1,
                    dd = ddArr,
                    top = topArr,
                    bv = bvObj,
                    qua,
                    lan = _conWinCount
                }));
            }

            ConBoss.Phase = "none";
            ConBoss.Players.Clear();
        }
    }
}

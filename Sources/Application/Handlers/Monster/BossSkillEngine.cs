using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Model.Map;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Monster
{
    /// <summary>
    /// Động cơ Kỹ Năng Boss — 8 CƠ CHẾ RA CHIÊU & HOẠT ẢNH HOÀN TOÀN KHÁC BIỆT:
    /// 1. `dash_bite`         : Boss co mình rồi LAO XUYÊN dọc dải thẳng (dịch chuyển thân Boss thật + cắn nổ điểm cuối).
    /// 2. `blink_ambush`      : Boss tàng hình sương mù rồi TỐC BIẾN ra sau lưng mục tiêu chém chữ X.
    /// 3. `barrage_volley`    : Boss bay/vươn mình PHÓNG QUẠT 5–7 viên đạn pixel bay xuyên màn hình (lách khe đạn).
    /// 4. `seismic_waves`     : Boss NHẢY CAO ĐẬP ĐẤT tạo 3 đợt vòng sóng địa chấn lan rộng nối tiếp (trong -> giữa -> ngoài).
    /// 5. `stalking_eruptions`: 4 cột nổ liên hoàn ĐUỔI THEO BƯỚC CHÂN người chơi từng đợt (phải chạy liên tục để né).
    /// 6. `sweep_breath`      : Boss gầm vang PHUN LUỒNG QUÉT NGANG 90° liên tục qua mặt đất.
    /// 7. `converging_orbit`  : 6 mũi băng/sét/đao XOAY QUANH MỤC TIÊU rồi đồng loạt phóng hội tụ đập vỡ tâm.
    /// 8. `vortex_slam`       : Mở xoáy HÚT NHẸ vào tâm rồi kích nổ (hoặc vòng nhẫn tâm xanh an toàn).
    ///
    /// Giữ vững quy tắc: 3–4 chiêu/con, random ở MỌI MỨC MÁU (100%->1%), mỗi lần ĐÚNG 1 CHIÊU nghỉ 6–9 giây,
    /// và luôn hiển thị vùng ra chiêu cảnh báo chuẩn game gốc!
    /// </summary>
    public static class BossSkillEngine
    {
        private sealed class SigMove
        {
            public string Key;          // khóa định danh + tên sprite-sheet nổ pixel sắc nét
            public string Mechanic;     // "dash_bite"|"blink_ambush"|"barrage_volley"|"seismic_waves"|"stalking_eruptions"|"sweep_breath"|"converging_orbit"|"vortex_slam"|"ring_blast"
            public string Label;
            public string Hint;
            public string Shape;        // "disk" | "ring" | "cone" | "line" | "rays"
            public int ProjIdx;         // 0=fire,1=feather,2=ice,3=venom,4=blood,5=tiger,6=thunder,7=rock
            public double Radius;
            public double InnerRadius;
            public double HalfWidth;    // line half-width HOẶC cone/fan half-angle (độ)
            public double DmgMul;
            public int WindMs;
            public bool AtTarget;
            public long CdMs;
            public int Count;           // số đạn (barrage/orbit) hoặc số đợt (stalking/seismic)

            public SigMove(
                string key,
                string mechanic,
                string label,
                string hint,
                string shape,
                int projIdx,
                double radius,
                double dmgMul,
                int windMs,
                bool atTarget = false,
                long cdMs = 14000,
                double innerRadius = 0,
                double halfWidth = 32,
                int count = 5)
            {
                Key = key;
                Mechanic = mechanic;
                Label = label;
                Hint = hint;
                Shape = shape;
                ProjIdx = projIdx;
                Radius = radius;
                InnerRadius = innerRadius;
                HalfWidth = halfWidth;
                DmgMul = dmgMul;
                WindMs = windMs;
                AtTarget = atTarget;
                CdMs = cdMs;
                Count = count;
            }
        }

        private sealed class BossProfile
        {
            public int AtkVariants = 1;
            public int GlobalMinMs = 6000;
            public int GlobalMaxMs = 9200;

            public bool HasPounce = false;
            public long PounceCdMs = 15000;
            public long PounceWindMs = 900;
            public double PounceRadius = 58;
            public double PounceDmgMul = 1.40;

            public bool HasBaoKich;
            public long BaoKichCdMs = 16500;
            public double BaoKichRadius = 165;
            public double BaoKichDmgMul = 1.50;

            public bool HasFireNova;
            public long NovaCdMs = 15500;
            public long NovaWindMs = 1200;
            public double NovaRadius = 82;
            public double NovaDmgMul = 1.50;

            public bool HasTuyetChieu;
            public string TcType = "vo_cao";
            public long TcCdMs = 24000;
            public long TcWindMs = 1750;
            public double TcRadius = 160;
            public double TcDmgMul = 1.90;

            public bool HasLuuTinh;
            public long LuuTinhCdMs = 22000;
            public int LuuTinhWaves = 3;
            public int LuuTinhWindMs = 1400;
            public double LuuTinhRadius = 76;
            public string LuuTinhMau = "";
            public string LuuTinhKieu = "";
            public double LuuTinhDmgMul = 1.35;
            public bool HasWebSpit;

            public bool HasPhunBang;
            public long PhunBangCdMs = 15500;
            public int PhunBangWindMs = 1450;
            public double PhunBangLen = 340;
            public double PhunBangDeg = 28;
            public double PhunBangDmgMul = 1.70;

            public bool HasTaHoa;
            public bool HasBossTactics;

            public bool HasPoisonSpit;
            public long PoisonCdMs = 13500;

            public SigMove[] SignatureMoves;
        }

        private sealed class PendingImpact
        {
            public string MobId;
            public string MobType;
            public long TriggerAtMs;
            public string Kind; // "disk"|"ring"|"cone"|"line"|"rays"|"points"|"target"|"dash_exec"|"blink_exec"|"stalk_step"|"vortex_pull"
            public double X;
            public double Y;
            public double DestX;
            public double DestY;
            public double Radius;
            public double InnerRadius;
            public double AngleRad;
            public double HalfWidth;
            public double ConeTan;
            public double[] RayAngles;
            public List<(int x, int y)> Points;
            public string TargetUid;
            public int Damage;
            public int IceSeq;
            public bool SendIceHitAct;
            // Dữ liệu cho chuỗi nổ đuổi chân `stalk_step`
            public string StalkKey;
            public string StalkLabel;
            public int StalkStepIdx;
            public int StalkTotal;
            public int StalkProjIdx;
            public int StalkWindMs;
        }

        private readonly struct SkillOption
        {
            public readonly string Key;
            public readonly Action Execute;
            public readonly bool SkipNormalLoop;

            public SkillOption(string key, Action execute, bool skipNormalLoop = false)
            {
                Key = key;
                Execute = execute;
                SkipNormalLoop = skipNormalLoop;
            }
        }

        private static readonly ConcurrentDictionary<string, List<PendingImpact>> _zoneImpacts = new();

        /// <summary>
        /// Danh sách CHÍNH XÁC 18 Boss chiến đấu thực thụ (khớp 100% isBoss: !0 trong ENEMY_DEFS client + htd_loi_thu).
        /// Tuyệt đối KHÔNG áp dụng skill đặc biệt/res Boss mới lên quái thường (Kiếp Tặc, Tiêu Sư, Sơn Tặc, Lính Hắc Sát, Yêu Thú cấp 1-2...).
        /// </summary>
        public static readonly HashSet<string> TrueCombatBossIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "nhen_bach_ngoc", "linh_ho_tran_son",
            "xich_mang_vuong", "thach_mach_vuong", "u_minh_cu_mang",
            "giao_long", "than_thu_xich_long",
            "song_duc_ma_bao", "hac_a_cau",
            "hoang_cuu_bao", "yl_toc_truong",
            "hsg_giao_chu", "hsg_bang_thi", "hsg_van_dien", "hsg_thiet_thu", "hsg_xa_thi",
            "htd_thach_ma", "htd_loi_thu"
        };

        public static bool IsTrueBoss(string type) => !string.IsNullOrEmpty(type) && TrueCombatBossIds.Contains(type);

        private static readonly HashSet<string> NonCombatBossIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "thuong_nhan", "ta_mach_tru", "yl_tran_son_bia", "htd_dinh", "vn_hom",
            "htd_tru_bang", "htd_tru_hoa", "tm_tru", "pd_bia",
            "tieu_xa_luc", "tieu_xa_do", "tieu_xa_vang",
            "tl_xich_tuong", "tl_soi_lon", "tl_soi_nho", "tl_nhen"
        };

        // ProjIdx: 0=fire, 1=feather, 2=ice, 3=venom, 4=blood, 5=tiger, 6=thunder, 7=rock
        private static readonly Dictionary<string, BossProfile> Profiles = new(StringComparer.OrdinalIgnoreCase)
        {
            // ========== 1. HẮC A CẨU — SÓI LỬA ĐỊA NGỤC (Lao Xuyên + 4 Cột Lửa Đuổi Chân + Vòng Lửa Tâm Xanh + Bạo Kích) ==========
            ["hac_a_cau"] = new BossProfile
            {
                GlobalMinMs = 6000, GlobalMaxMs = 8800,
                HasBaoKich = true, BaoKichCdMs = 16500, BaoKichRadius = 195, BaoKichDmgMul = 1.50,
                SignatureMoves = new[]
                {
                    new SigMove("boss_hac_cau_ham", "dash_bite", "Hắc Khuyển Xung Phệ", "LAO THẲNG · NÉ SANG BÊN", "line", 0, 235, 1.55, 1050, atTarget: false, cdMs: 13500, halfWidth: 34),
                    new SigMove("boss_hac_cau_ham", "stalking_eruptions", "Địa Ngục Liên Hoàn Phun", "ĐUỔI BƯỚC CHÂN · CHẠY LIÊN TỤC", "disk", 0, 88, 1.30, 820, atTarget: true, cdMs: 16000, count: 4),
                    new SigMove("boss_hac_cau_liet_hoa", "ring_blast", "Hắc Viêm Địa Ngục Trận", "VÀO TÂM XANH HOẶC RA XA", "ring", 0, 174, 1.65, 1300, atTarget: false, cdMs: 15000, innerRadius: 74)
                }
            },

            // ========== 2. SONG DỰC MA BÁO — BÁO CÁNH ÁM SÁT (Tốc Biến Sau Lưng + Phóng Quạt 7 Lông Vũ + Bão Cánh + Lưu Tinh) ==========
            ["song_duc_ma_bao"] = new BossProfile
            {
                AtkVariants = 3,
                GlobalMinMs = 6000, GlobalMaxMs = 8800,
                HasLuuTinh = true, LuuTinhCdMs = 22000, LuuTinhWaves = 3, LuuTinhWindMs = 1400, LuuTinhRadius = 78, LuuTinhMau = "xanh_tim", LuuTinhDmgMul = 1.35,
                SignatureMoves = new[]
                {
                    new SigMove("boss_ma_bao_mong_tu", "blink_ambush", "Ám Ảnh Thuấn Sát", "TỐC BIẾN SAU LƯNG · RỜI NGAY", "disk", 1, 114, 1.60, 950, atTarget: true, cdMs: 14000),
                    new SigMove("boss_ma_bao_canh_bao", "barrage_volley", "Song Dực Loạn Vũ", "7 LÔNG VŨ · LÁCH KHE ĐẠN", "rays", 1, 290, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 46, count: 7),
                    new SigMove("boss_ma_bao_canh_bao", "sweep_breath", "Hắc Dực Quét Ngang", "QUÉT QUẠT 90° · CHẠY NGƯỢC CHIỀU", "cone", 1, 225, 1.40, 1100, atTarget: false, cdMs: 14500, halfWidth: 42)
                }
            },

            // ========== 3. GIAO LONG — RỒNG BĂNG CỔ ĐẠI (Quét Băng 90° + 6 Mũi Băng Hội Tụ + Xoáy Hút Long Quyển + Lưu Tinh) ==========
            ["giao_long"] = new BossProfile
            {
                GlobalMinMs = 6000, GlobalMaxMs = 8800,
                HasPhunBang = true, PhunBangCdMs = 16000, PhunBangWindMs = 1450, PhunBangLen = 340, PhunBangDeg = 28, PhunBangDmgMul = 1.70,
                SignatureMoves = new[]
                {
                    new SigMove("boss_giao_long_han_tru", "converging_orbit", "Lục Băng Hội Tụ Trảm", "6 MŨI BĂNG ĐÂM TỤ · RỜI TÂM", "disk", 2, 112, 1.65, 1150, atTarget: true, cdMs: 14500, count: 6),
                    new SigMove("boss_giao_long_xoay", "vortex_slam", "Hàn Hải Long Quyển", "XOÁY HÚT VÀO TÂM · CHẠY RA NGOÀI", "disk", 2, 165, 1.60, 1300, atTarget: false, cdMs: 15000),
                    new SigMove("boss_giao_long_han_tru", "sweep_breath", "Hàn Băng Tảo Quét", "QUÉT BĂNG 90° · NÉ SANG BÊN", "cone", 2, 240, 1.40, 1100, atTarget: false, cdMs: 14500, halfWidth: 44)
                }
            },

            // ========== 4. NHỆN BẠCH NGỌC — MẠNG TƠ HÚT & BẮN ĐỘC (Xoáy Tơ Hút + Quạt 5 Viên Độc + Phún Tơ Gốc + Vồ Cao Gốc) ==========
            ["nhen_bach_ngoc"] = new BossProfile
            {
                GlobalMinMs = 6000, GlobalMaxMs = 9000,
                HasLuuTinh = true, LuuTinhCdMs = 21000, LuuTinhWaves = 3, LuuTinhWindMs = 1400, LuuTinhRadius = 78, LuuTinhMau = "ngoc", LuuTinhDmgMul = 1.35,
                HasWebSpit = true,
                HasTuyetChieu = true, TcType = "vo_cao", TcCdMs = 24000, TcWindMs = 1850, TcRadius = 165, TcDmgMul = 1.90,
                SignatureMoves = new[]
                {
                    new SigMove("boss_nhen_nanh_doc", "vortex_slam", "Tơ Ngọc Hút Hồn", "TƠ HÚT VÀO TÂM · CHẠY RA NGOÀI", "disk", 3, 142, 1.55, 1250, atTarget: true, cdMs: 14500),
                    new SigMove("boss_nhen_nanh_doc", "barrage_volley", "Bạch Ngọc Độc Châm", "5 CẦU ĐỘC · LÁCH KHE ĐẠN", "rays", 3, 275, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 42, count: 5)
                }
            },

            // ========== 5. LINH HỔ TRẤN SƠN — VUA ĐỊA CHẤN (Nhảy Đập 3 Vòng Sóng + Lao Hổ Trảo + Gầm Sóng Âm + Vồ Cao) ==========
            ["linh_ho_tran_son"] = new BossProfile
            {
                GlobalMinMs = 6000, GlobalMaxMs = 8800,
                HasTuyetChieu = true, TcType = "vo_cao", TcCdMs = 23000, TcWindMs = 1650, TcRadius = 155, TcDmgMul = 1.90,
                SignatureMoves = new[]
                {
                    new SigMove("boss_linh_ho_son_liet", "seismic_waves", "Trấn Sơn Tam Chấn", "3 VÒNG SÓNG LAN · LÙI RỒI BƯỚC VÀO", "disk", 7, 215, 1.50, 1000, atTarget: false, cdMs: 16000, count: 3),
                    new SigMove("boss_linh_ho_ho_khieu", "dash_bite", "Hổ Vương Xung Kích", "LAO HỔ TRẢO · NÉ SANG BÊN", "line", 5, 235, 1.55, 1050, atTarget: false, cdMs: 13500, halfWidth: 34),
                    new SigMove("boss_linh_ho_ho_khieu", "sweep_breath", "Hổ Khiếu Chấn Sơn", "SÓNG ÂM 90° · NÉ SANG BÊN", "cone", 5, 230, 1.45, 1100, atTarget: false, cdMs: 14000, halfWidth: 40)
                }
            },

            // ========== 6. THẦN THÚ XÍCH LONG — HỎA LONG ĐẰNG KHÔNG (Bay Phun Biển Lửa Toàn Đài + Phun Lửa Quét 90° + Chồm Đập Cánh + 4 Viêm Trụ) ==========
            ["than_thu_xich_long"] = new BossProfile
            {
                GlobalMinMs = 5200, GlobalMaxMs = 7600,
                HasTuyetChieu = false,
                SignatureMoves = new[]
                {
                    new SigMove("boss_xich_long_hoatru", "sky_inferno", "Xích Long Đằng Không · Phần Địa", "RỒNG BAY PHUN LỬA TOÀN ĐÀI · RỜI KHU VỰC ĐỎ", "disk", 0, 228, 1.90, 1650, atTarget: false, cdMs: 19500, count: 3),
                    new SigMove("boss_xich_long_hoatru", "sweep_breath", "Xích Long Phần Thiên", "LỬA RỒNG QUÉT 90° · CHẠY NGƯỢC CHIỀU", "cone", 0, 215, 1.45, 1100, atTarget: false, cdMs: 13500, halfWidth: 46),
                    new SigMove("boss_hac_cau_liet_hoa", "ring_blast", "Long Dực Phần Chấn", "CHỒM THÂN ĐẬP CÁNH · VÀO TÂM XANH HOẶC RA RÌA", "ring", 0, 182, 1.60, 1250, atTarget: false, cdMs: 14000, innerRadius: 68),
                    new SigMove("boss_xich_long_hoatru", "stalking_eruptions", "Viêm Trụ Truy Hồn", "4 CỘT LỬA ĐUỔI CHÂN · CHẠY LIÊN TỤC", "disk", 0, 88, 1.35, 840, atTarget: true, cdMs: 15500, count: 4)
                }
            },

            // ========== 7. HOÀNG CỬU BẢO — TÀ SOÁI LÔI ĐÌNH (Kỹ năng 1: Lôi Quang Trảm · Kỹ năng 2: Thiên Đỉnh Phong · Kỹ năng 3: Gáy Ò Ó O) ==========
            ["hoang_cuu_bao"] = new BossProfile
            {
                GlobalMinMs = 4200, GlobalMaxMs = 6400,
                HasTaHoa = false,
                SignatureMoves = new[]
                {
                    new SigMove("boss_hcb_loi_quang", "sweep_breath", "Lôi Quang Trảm", "KỸ NĂNG 1 · LÔI QUANG TRẢM — QUẠT RỒNG CHÉM SÉT 90°", "cone", 6, 215, 1.50, 1050, atTarget: false, cdMs: 9500, halfWidth: 46),
                    new SigMove("boss_hcb_thien_dinh", "converging_orbit", "Thiên Đỉnh Phong", "KỸ NĂNG 2 · THIÊN ĐỈNH PHONG — 6 CỘT THIÊN LÔI GIÁNG THẾ", "disk", 6, 128, 1.65, 1200, atTarget: true, cdMs: 11500, count: 6),
                    new SigMove("boss_hcb_gay_ooo", "ring_blast", "Gáy Ò Ó O", "KỸ NĂNG 3 · GÁY Ò Ó O — LINH KÊ HOÀNG KIM BÙNG SẤM SÉT", "ring", 6, 200, 1.80, 1350, atTarget: false, cdMs: 14000, innerRadius: 52)
                }
            },

            // ========== 8. HẮC SÁT GIÁO CHỦ & TỨ HUYẾT THỊ (MỖI CON 3 CHIÊU KHÁC NHAU HẲN!) ==========
            ["hsg_giao_chu"] = new BossProfile
            {
                GlobalMinMs = 6000, GlobalMaxMs = 8800,
                HasTaHoa = true,
                SignatureMoves = new[]
                {
                    new SigMove("boss_huyet_sat_lien", "converging_orbit", "Hắc Sát Lục Huyết Trận", "6 HUYẾT ĐAO HỘI TỤ · RỜI TÂM", "disk", 4, 118, 1.65, 1150, atTarget: true, cdMs: 15000, count: 6),
                    new SigMove("boss_huyet_sat_lien", "blink_ambush", "Ma Chủ Thuấn Sát", "TỐC BIẾN SAU LƯNG · RỜI NGAY", "disk", 4, 114, 1.60, 950, atTarget: true, cdMs: 14000),
                    new SigMove("boss_hac_cau_liet_hoa", "vortex_slam", "Hắc Sát Huyết Hải", "XOÁY HÚT VÀO TÂM · CHẠY RA NGOÀI", "disk", 4, 160, 1.60, 1300, atTarget: false, cdMs: 15000)
                }
            },
            ["hsg_bang_thi"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                SignatureMoves = new[]
                {
                    new SigMove("boss_giao_long_han_tru", "converging_orbit", "Hàn Thi Lục Băng", "6 MŨI BĂNG HỘI TỤ · RỜI TÂM", "disk", 2, 108, 1.55, 1150, atTarget: true, cdMs: 14500, count: 6),
                    new SigMove("boss_giao_long_xoay", "vortex_slam", "Băng Thi Hàn Quyển", "XOÁY HÚT · CHẠY RA NGOÀI", "disk", 2, 148, 1.55, 1250, atTarget: false, cdMs: 14500),
                    new SigMove("boss_giao_long_han_tru", "barrage_volley", "Băng Tiễn Loạn Xạ", "5 MŨI BĂNG · LÁCH KHE", "rays", 2, 260, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 40, count: 5)
                }
            },
            ["hsg_thiet_thu"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                SignatureMoves = new[]
                {
                    new SigMove("boss_linh_ho_son_liet", "seismic_waves", "Thiết Thủ Tam Chấn", "3 VÒNG ĐỊA CHẤN · LÙI RỒI VÀO", "disk", 7, 200, 1.50, 1000, atTarget: false, cdMs: 15500, count: 3),
                    new SigMove("boss_hac_cau_ham", "dash_bite", "Thiết Quyền Xung Phá", "LAO THẲNG · NÉ SANG BÊN", "line", 7, 220, 1.55, 1050, atTarget: false, cdMs: 13500, halfWidth: 32),
                    new SigMove("boss_linh_ho_son_liet", "ring_blast", "Phá Giáp Địa Trận", "VÀO TÂM XANH HOẶC RA XA", "ring", 7, 160, 1.55, 1300, atTarget: false, cdMs: 14500, innerRadius: 68)
                }
            },
            ["hsg_van_dien"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                SignatureMoves = new[]
                {
                    new SigMove("boss_ma_bao_mong_tu", "blink_ambush", "Văn Diện Thuấn Ảnh", "TỐC BIẾN SAU LƯNG · RỜI NGAY", "disk", 1, 108, 1.55, 950, atTarget: true, cdMs: 14000),
                    new SigMove("boss_ma_bao_canh_bao", "barrage_volley", "Quỷ Diện Phi Đao", "5 LƯỠI TÍM · LÁCH KHE", "rays", 1, 265, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 42, count: 5),
                    new SigMove("boss_huyet_sat_lien", "stalking_eruptions", "Ảo Ảnh Truy Hồn", "3 ĐỢT NỔ ĐUỔI CHÂN · CHẠY NGAY", "disk", 1, 86, 1.30, 820, atTarget: true, cdMs: 15500, count: 3)
                }
            },
            ["hsg_xa_thi"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                HasPoisonSpit = true, PoisonCdMs = 14000,
                SignatureMoves = new[]
                {
                    new SigMove("boss_nhen_nanh_doc", "barrage_volley", "Độc Xà Liên Xạ", "5 CẦU ĐỘC · LÁCH KHE", "rays", 3, 260, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 40, count: 5),
                    new SigMove("boss_nhen_nanh_doc", "stalking_eruptions", "Xà Độc Truy Tung", "3 ĐỢT ĐỘC ĐUỔI CHÂN · CHẠY NGAY", "disk", 3, 88, 1.30, 840, atTarget: true, cdMs: 15000, count: 3)
                }
            },

            // ========== 9. LÔI THÚ & HƯ THIÊN ĐIỆN & YÊN LÀNG ==========
            ["htd_loi_thu"] = new BossProfile
            {
                GlobalMinMs = 6000, GlobalMaxMs = 8800,
                HasBaoKich = true, BaoKichCdMs = 16500, BaoKichRadius = 150, BaoKichDmgMul = 1.50,
                SignatureMoves = new[]
                {
                    new SigMove("boss_loi_thu_loi_trao", "dash_bite", "Lôi Thú Xuyên Điện", "LAO SÉT THẲNG · NÉ SANG BÊN", "line", 6, 250, 1.55, 1050, atTarget: false, cdMs: 13500, halfWidth: 34),
                    new SigMove("boss_loi_thu_loi_vong", "converging_orbit", "Lục Lôi Hội Tụ", "6 THƯƠNG SÉT ĐÂM TỤ · RỜI TÂM", "disk", 6, 114, 1.65, 1150, atTarget: true, cdMs: 15000, count: 6),
                    new SigMove("boss_loi_thu_loi_vong", "stalking_eruptions", "Cửu Thiên Lôi Liên Hoàn", "4 SÉT ĐUỔI CHÂN · CHẠY LIÊN TỤC", "disk", 6, 86, 1.35, 800, atTarget: true, cdMs: 16000, count: 4)
                }
            },
            ["htd_thach_ma"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                HasFireNova = true, NovaCdMs = 15500, NovaWindMs = 1300, NovaRadius = 88, NovaDmgMul = 1.50,
                SignatureMoves = new[]
                {
                    new SigMove("boss_linh_ho_son_liet", "seismic_waves", "Cổ Thạch Tam Chấn", "3 VÒNG SÓNG · LÙI RỒI VÀO", "disk", 7, 195, 1.50, 1000, atTarget: false, cdMs: 15500, count: 3),
                    new SigMove("boss_ma_bao_mong_tu", "barrage_volley", "Thạch Đạn Loạn Xạ", "5 TẢNG ĐÁ BAY · LÁCH KHE", "rays", 7, 255, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 42, count: 5)
                }
            },
            ["yl_toc_truong"] = new BossProfile
            {
                GlobalMinMs = 6200, GlobalMaxMs = 9000,
                SignatureMoves = new[]
                {
                    new SigMove("boss_huyet_sat_lien", "blink_ambush", "Tộc Trưởng Thuấn Trảm", "TỐC BIẾN SAU LƯNG · RỜI NGAY", "disk", 4, 112, 1.55, 950, atTarget: true, cdMs: 14000),
                    new SigMove("boss_ma_bao_canh_bao", "sweep_breath", "Yêu Vương Quét Trảm", "QUÉT 90° · CHẠY NGƯỢC CHIỀU", "cone", 4, 210, 1.45, 1100, atTarget: false, cdMs: 14000, halfWidth: 40),
                    new SigMove("boss_hac_cau_liet_hoa", "ring_blast", "Huyết Ma Vòng Trận", "VÀO TÂM XANH HOẶC RA XA", "ring", 4, 162, 1.60, 1300, atTarget: false, cdMs: 15000, innerRadius: 68)
                }
            },

            // ========== 10. BOSS CHIẾN THUẬT (BossTactics gốc + 2 cơ chế riêng biệt!) ==========
            ["xich_mang_vuong"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                HasBossTactics = true,
                SignatureMoves = new[]
                {
                    new SigMove("boss_nhen_nanh_doc", "barrage_volley", "Xích Mãng Độc Tiễn", "5 CẦU ĐỘC · LÁCH KHE", "rays", 3, 255, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 40, count: 5),
                    new SigMove("boss_nhen_nanh_doc", "dash_bite", "Mãng Xà Xung Phệ", "LAO THẲNG · NÉ SANG BÊN", "line", 3, 215, 1.50, 1000, atTarget: false, cdMs: 14000, halfWidth: 32)
                }
            },
            ["thach_mach_vuong"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                HasBossTactics = true,
                SignatureMoves = new[]
                {
                    new SigMove("boss_linh_ho_son_liet", "seismic_waves", "Thạch Mạch Tam Chấn", "3 VÒNG SÓNG · LÙI RỒI VÀO", "disk", 7, 198, 1.50, 1000, atTarget: false, cdMs: 15500, count: 3),
                    new SigMove("boss_linh_ho_ho_khieu", "barrage_volley", "Loạn Thạch Bắn Tỏa", "5 TẢNG ĐÁ · LÁCH KHE", "rays", 7, 255, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 42, count: 5)
                }
            },
            ["u_minh_cu_mang"] = new BossProfile
            {
                GlobalMinMs = 6400, GlobalMaxMs = 9200,
                HasBossTactics = true,
                SignatureMoves = new[]
                {
                    new SigMove("boss_loi_thu_loi_vong", "converging_orbit", "U Minh Lục Lôi", "6 MŨI SÉT HỘI TỤ · RỜI TÂM", "disk", 6, 110, 1.55, 1150, atTarget: true, cdMs: 14500, count: 6),
                    new SigMove("boss_ma_bao_mong_tu", "vortex_slam", "U Minh Hút Hồn", "XOÁY HÚT · CHẠY RA NGOÀI", "disk", 1, 145, 1.55, 1250, atTarget: false, cdMs: 14500)
                }
            },

            // ========== 11. QUÁI THƯỜNG / YÊU THÚ CẤP 1–2 CHỈ GIỮ ĐÒN GỐC (KHÔNG CÓ SKILL BOSS / RES MỚI!) ==========
            ["yl_tinh_son_ho"] = new BossProfile { GlobalMinMs = 8000, GlobalMaxMs = 12000, HasPounce = true, PounceCdMs = 14000, PounceWindMs = 850, PounceRadius = 54, PounceDmgMul = 1.30 },
            ["bach_ho_tuyet"]  = new BossProfile { GlobalMinMs = 8000, GlobalMaxMs = 12000, HasPounce = true, PounceCdMs = 14000, PounceWindMs = 850, PounceRadius = 52, PounceDmgMul = 1.25 },
            ["xich_nhan_nguu"] = new BossProfile { GlobalMinMs = 8000, GlobalMaxMs = 12000, HasPounce = true, PounceCdMs = 14000, PounceWindMs = 850, PounceRadius = 52, PounceDmgMul = 1.25 },
            ["ngan_mao_hong"]  = new BossProfile { GlobalMinMs = 8000, GlobalMaxMs = 12000, HasPounce = true, PounceCdMs = 14000, PounceWindMs = 850, PounceRadius = 52, PounceDmgMul = 1.25 },
            ["nhen_ngoc_con"]  = new BossProfile { GlobalMinMs = 8500, GlobalMaxMs = 12500, HasPounce = true, PounceCdMs = 15000, PounceWindMs = 850, PounceRadius = 46, PounceDmgMul = 1.20 },

            ["xich_tinh_mang"] = new BossProfile { GlobalMinMs = 7500, GlobalMaxMs = 11000, HasPoisonSpit = true, PoisonCdMs = 12500 },
            ["doc_dang_yeu"]   = new BossProfile { GlobalMinMs = 7500, GlobalMaxMs = 11000, HasPoisonSpit = true, PoisonCdMs = 13000 }
        };

        private static readonly BossProfile FallbackIceBoss = new()
        {
            GlobalMinMs = 6400, GlobalMaxMs = 9200,
            SignatureMoves = new[]
            {
                new SigMove("boss_giao_long_han_tru", "converging_orbit", "Lục Băng Hội Tụ", "6 MŨI BĂNG ĐÂM TỤ · RỜI TÂM", "disk", 2, 108, 1.50, 1150, atTarget: true, cdMs: 14500, count: 6),
                new SigMove("boss_giao_long_xoay", "vortex_slam", "Hàn Băng Long Quyển", "XOÁY HÚT · CHẠY RA NGOÀI", "disk", 2, 145, 1.55, 1250, atTarget: false, cdMs: 14500),
                new SigMove("boss_giao_long_han_tru", "barrage_volley", "Băng Tiễn Loạn Xạ", "5 MŨI BĂNG · LÁCH KHE", "rays", 2, 250, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 40, count: 5)
            }
        };

        private static readonly BossProfile FallbackFireBoss = new()
        {
            GlobalMinMs = 6400, GlobalMaxMs = 9200,
            SignatureMoves = new[]
            {
                new SigMove("boss_hac_cau_ham", "dash_bite", "Liệt Hỏa Xung Phá", "LAO THẲNG · NÉ SANG BÊN", "line", 0, 220, 1.50, 1000, atTarget: false, cdMs: 13500, halfWidth: 32),
                new SigMove("boss_xich_long_hoatru", "stalking_eruptions", "Viêm Trụ Đuổi Chân", "3 CỘT LỬA ĐUỔI CHÂN · CHẠY NGAY", "disk", 0, 88, 1.35, 820, atTarget: true, cdMs: 15000, count: 3),
                new SigMove("boss_hac_cau_liet_hoa", "ring_blast", "Hỏa Ngục Vòng Trận", "VÀO TÂM XANH HOẶC RA XA", "ring", 0, 158, 1.55, 1300, atTarget: false, cdMs: 14500, innerRadius: 66)
            }
        };

        private static readonly BossProfile FallbackDarkBoss = new()
        {
            GlobalMinMs = 6400, GlobalMaxMs = 9200,
            SignatureMoves = new[]
            {
                new SigMove("boss_huyet_sat_lien", "blink_ambush", "Ám Ảnh Thuấn Sát", "TỐC BIẾN SAU LƯNG · RỜI NGAY", "disk", 4, 108, 1.50, 950, atTarget: true, cdMs: 14000),
                new SigMove("boss_ma_bao_canh_bao", "barrage_volley", "Hắc Phong Loạn Xạ", "5 LƯỠI TÍM · LÁCH KHE", "rays", 1, 255, 1.45, 950, atTarget: false, cdMs: 13500, halfWidth: 40, count: 5),
                new SigMove("boss_huyet_sat_lien", "converging_orbit", "Lục Trảm Hội Tụ", "6 ĐAO ĐÂM TỤ · RỜI TÂM", "disk", 4, 108, 1.55, 1150, atTarget: true, cdMs: 14500, count: 6)
            }
        };

        private static readonly BossProfile FallbackGeneralBoss = new()
        {
            GlobalMinMs = 6400, GlobalMaxMs = 9200,
            SignatureMoves = new[]
            {
                new SigMove("boss_linh_ho_son_liet", "seismic_waves", "Chấn Địa Tam Chấn", "3 VÒNG SÓNG · LÙI RỒI VÀO", "disk", 7, 190, 1.50, 1000, atTarget: false, cdMs: 15500, count: 3),
                new SigMove("boss_loi_thu_loi_vong", "converging_orbit", "Thiên Lôi Hội Tụ", "6 MŨI SÉT ĐÂM TỤ · RỜI TÂM", "disk", 6, 108, 1.50, 1150, atTarget: true, cdMs: 14500, count: 6),
                new SigMove("boss_linh_ho_ho_khieu", "sweep_breath", "Cuồng Thú Quét Sóng", "QUÉT 90° · NÉ SANG BÊN", "cone", 5, 210, 1.45, 1100, atTarget: false, cdMs: 14000, halfWidth: 38)
            }
        };

        private static BossProfile ResolveProfile(MonsterMap mob)
        {
            string type = mob.Type ?? "";
            if (Profiles.TryGetValue(type, out var prof)) return prof;
            // CHẶN TUYỆT ĐỐI: Chỉ 18 Boss thực thụ mới được dùng FallbackBoss (kể cả khi DB cũ đặt is_boss = 1 trên quái thường!)
            if (!IsTrueBoss(type)) return null;
            if (NonCombatBossIds.Contains(type) || (mob.Template != null && mob.Template.ContactDmg <= 6)) return null;

            string low = type.ToLowerInvariant();
            if (low.Contains("bang") || low.Contains("tuyet") || low.Contains("thuy")) return FallbackIceBoss;
            if (low.Contains("hoa") || low.Contains("xich") || low.Contains("viem") || low.Contains("long")) return FallbackFireBoss;
            if (low.Contains("ma") || low.Contains("huyet") || low.Contains("quy") || low.Contains("ta_") || low.Contains("u_minh")) return FallbackDarkBoss;
            return FallbackGeneralBoss;
        }

        private static string ZoneKey(Zone z) => $"{z.Map.Id}:{z.Id}";

        public static void TickZonePendingImpacts(Zone zone, CharModel[] players, long nowMs)
        {
            if (zone == null) return;
            var key = ZoneKey(zone);
            if (!_zoneImpacts.TryGetValue(key, out var list) || list.Count == 0) return;

            List<PendingImpact> due = null;
            lock (list)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (nowMs >= list[i].TriggerAtMs)
                    {
                        due ??= new List<PendingImpact>();
                        due.Add(list[i]);
                        list.RemoveAt(i);
                    }
                }
            }
            if (due == null) return;

            foreach (var imp in due)
            {
                var mob = zone.MonsterHandler.GetMonster(imp.MobId);
                if (mob == null || mob.Dead) continue;

                // Thần Thú Xích Long chỉ gây sát thương quanh đài Long Uyên (<= 255px từ tâm đài)
                var scopedPlayers = string.Equals(mob.Type, "than_thu_xich_long", StringComparison.OrdinalIgnoreCase)
                    ? players.Where(p => ((p.X - mob.HomeX) * (p.X - mob.HomeX) + (p.Y - mob.HomeY) * (p.Y - mob.HomeY)) <= 255.0 * 255.0).ToArray()
                    : players;

                if (imp.Kind == "disk")
                {
                    DealIsoDiskDamage(scopedPlayers, imp.X, imp.Y, imp.Radius, imp.Damage, imp.MobId);
                }
                else if (imp.Kind == "knockback_disk")
                {
                    DealIsoDiskDamage(scopedPlayers, imp.X, imp.Y, imp.Radius, imp.Damage, imp.MobId);
                    // Hất/đẩy lùi nhẹ ra ngoài tâm vụ nổ (Ngũ Kim Kê / Thiên Đỉnh Phong / Cuồng Nộ)
                    double r2 = imp.Radius * imp.Radius;
                    foreach (var p in scopedPlayers)
                    {
                        if (p.Downed) continue;
                        double dxk = p.X - imp.X;
                        double dyk = p.Y - imp.Y;
                        double isoD2 = dxk * dxk + (dyk * 2.0) * (dyk * 2.0);
                        if (isoD2 <= r2)
                        {
                            double len = Math.Sqrt(dxk * dxk + dyk * dyk);
                            if (len < 1) { dxk = (ServerUtils.RandomNumber(0, 2) == 0 ? 1 : -1); dyk = 0; len = 1; }
                            p.X += (int)Math.Round((dxk / len) * 26.0);
                            p.Y += (int)Math.Round((dyk / len) * 14.0);
                        }
                    }
                }
                else if (imp.Kind == "ring")
                {
                    DealIsoRingDamage(scopedPlayers, imp.X, imp.Y, imp.InnerRadius, imp.Radius, imp.Damage, imp.MobId);
                }
                else if (imp.Kind == "dash_exec")
                {
                    // Dịch chuyển thân Boss thật dọc đường lao + gây sát thương dải thẳng!
                    mob.X = imp.DestX;
                    mob.Y = imp.DestY;
                    if (Math.Abs(imp.DestX - imp.X) > 1) mob.Dir = imp.DestX >= imp.X ? 1 : -1;
                    DealIsoLineDamage(scopedPlayers, imp.X, imp.Y, imp.AngleRad, imp.Radius, imp.HalfWidth, imp.Damage, imp.MobId);
                }
                else if (imp.Kind == "blink_exec")
                {
                    // Tốc biến thân Boss thật ra sau lưng mục tiêu + chém nổ!
                    mob.X = imp.DestX;
                    mob.Y = imp.DestY;
                    if (Math.Abs(imp.X - imp.DestX) > 1) mob.Dir = imp.X >= imp.DestX ? 1 : -1;
                    DealIsoDiskDamage(scopedPlayers, imp.X, imp.Y, imp.Radius, imp.Damage, imp.MobId);
                }
                else if (imp.Kind == "line")
                {
                    DealIsoLineDamage(scopedPlayers, imp.X, imp.Y, imp.AngleRad, imp.Radius, imp.HalfWidth, imp.Damage, imp.MobId);
                }
                else if (imp.Kind == "rays" && imp.RayAngles != null)
                {
                    // Kiểm tra từng tia đạn bay — đứng đúng khe giữa 2 tia đạn KHÔNG bị trúng!
                    var hitSet = new HashSet<string>();
                    foreach (var p in scopedPlayers)
                    {
                        if (p.Downed || hitSet.Contains(p.Uid)) continue;
                        double dx = p.X - imp.X;
                        double dy = (p.Y - imp.Y) * 2.0;
                        foreach (double rad in imp.RayAngles)
                        {
                            double ca = Math.Cos(rad), sa = Math.Sin(rad);
                            double along = dx * ca + dy * sa;
                            double perp = Math.Abs(-dx * sa + dy * ca);
                            if (along >= 10 && along <= imp.Radius && perp <= 22.0)
                            {
                                hitSet.Add(p.Uid);
                                p.CharacterHandler.TakeDamage(imp.Damage, imp.MobId);
                                break;
                            }
                        }
                    }
                }
                else if (imp.Kind == "cone")
                {
                    double ca = Math.Cos(imp.AngleRad);
                    double sa = Math.Sin(imp.AngleRad);
                    foreach (var p in scopedPlayers)
                    {
                        if (p.Downed) continue;
                        double dx = p.X - imp.X;
                        double dy = (p.Y - imp.Y) * 2.0;
                        double fwd = dx * ca + dy * sa;
                        double side = Math.Abs(-dx * sa + dy * ca);
                        if (fwd >= -14 && fwd <= imp.Radius && side <= 24 + Math.Max(0, fwd) * imp.ConeTan)
                        {
                            p.CharacterHandler.TakeDamage(imp.Damage, imp.MobId);
                            if (imp.SendIceHitAct)
                            {
                                zone.ZoneHandler.Broadcast(Service.Act(new
                                {
                                    id = imp.MobId,
                                    k = "gl_bang_trung",
                                    s = imp.IceSeq,
                                    t = p.Uid,
                                    x = p.X,
                                    y = p.Y
                                }));
                            }
                        }
                    }
                }
                else if (imp.Kind == "vortex_pull")
                {
                    // Hút nhẹ người chơi đang đứng trong vùng xoáy về phía tâm (vẫn dễ dàng chạy thoát!)
                    double r2 = imp.Radius * imp.Radius;
                    foreach (var p in scopedPlayers)
                    {
                        if (p.Downed) continue;
                        double dx = imp.X - p.X;
                        double dy = imp.Y - p.Y;
                        double isoD2 = dx * dx + (dy * 2.0) * (dy * 2.0);
                        if (isoD2 <= r2 && isoD2 > 22 * 22)
                        {
                            double len = Math.Sqrt(dx * dx + dy * dy);
                            if (len > 1)
                            {
                                p.X += (int)Math.Round((dx / len) * 14.0);
                                p.Y += (int)Math.Round((dy / len) * 10.0);
                            }
                        }
                    }
                }
                else if (imp.Kind == "stalk_step")
                {
                    // Đợt nổ tiếp theo trong chuỗi đuổi bước chân -> lấy vị trí HIỆN TẠI của mục tiêu!
                    var target = players.FirstOrDefault(p => !p.Downed && p.Uid == imp.TargetUid)
                                 ?? players.FirstOrDefault(p => !p.Downed);
                    if (target != null)
                    {
                        zone.ZoneHandler.Broadcast(Service.Act(new
                        {
                            id = mob.Id,
                            k = "mob_skill",
                            t = mob.Type,
                            sk = imp.StalkKey,
                            mk = "stalking_step",
                            sh = "disk",
                            pj = imp.StalkProjIdx,
                            lbl = $"{imp.StalkLabel} ({imp.StalkStepIdx}/{imp.StalkTotal})",
                            hint = "CHẠY LIÊN TỤC!",
                            x = (int)Math.Round(mob.X),
                            y = (int)Math.Round(mob.Y),
                            tx = target.X,
                            ty = target.Y,
                            r = (int)Math.Round(imp.Radius),
                            w = imp.StalkWindMs
                        }));
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id,
                            MobType = mob.Type,
                            TriggerAtMs = nowMs + imp.StalkWindMs,
                            Kind = "disk",
                            X = target.X,
                            Y = target.Y,
                            Radius = imp.Radius,
                            Damage = imp.Damage
                        });
                    }
                }
                else if (imp.Kind == "points" && imp.Points != null)
                {
                    var hitSet = new HashSet<string>();
                    foreach (var p in players)
                    {
                        if (p.Downed || hitSet.Contains(p.Uid)) continue;
                        foreach (var pt in imp.Points)
                        {
                            double dx = p.X - pt.x;
                            double dy = (p.Y - pt.y) * 2.0;
                            if (dx * dx + dy * dy <= imp.Radius * imp.Radius)
                            {
                                hitSet.Add(p.Uid);
                                p.CharacterHandler.TakeDamage(imp.Damage, imp.MobId);
                                break;
                            }
                        }
                    }
                }
                else if (imp.Kind == "target")
                {
                    var target = players.FirstOrDefault(p => !p.Downed && p.Uid == imp.TargetUid);
                    if (target != null)
                        target.CharacterHandler.TakeDamage(imp.Damage, imp.MobId);
                }
            }
        }

        private static void EnqueueImpact(Zone zone, PendingImpact imp)
        {
            var list = _zoneImpacts.GetOrAdd(ZoneKey(zone), _ => new List<PendingImpact>());
            lock (list)
            {
                if (list.Count > 160) list.RemoveRange(0, 48);
                list.Add(imp);
            }
        }

        public static bool TryTickSkills(Zone zone, MonsterMap mob, CharModel[] players, CharModel chase, long nowMs)
        {
            if (zone == null || mob == null || mob.Dead || chase == null || chase.Downed) return false;
            var prof = ResolveProfile(mob);
            if (prof == null) return false;

            // 0. TÀ SOÁI HOÀNG CỬU BẢO — CƠ CHẾ BOSS 3 GIAI ĐOẠN RIÊNG BIỆT (100-70% · 70-30% · 30-0% CUỒNG NỘ + NGŨ KIM KÊ)
            if (string.Equals(mob.Type, "hoang_cuu_bao", StringComparison.OrdinalIgnoreCase))
            {
                return TryTickHoangCuuBao(zone, mob, players, chase, Math.Max(4, mob.Template.ContactDmg), nowMs);
            }

            // Thần Thú Xích Long chỉ thi triển kỹ năng với mục tiêu trong phạm vi đài Long Uyên (<= 245px từ tâm đài)
            if (string.Equals(mob.Type, "than_thu_xich_long", StringComparison.OrdinalIgnoreCase))
            {
                double chaseHomeDistSq = (chase.X - mob.HomeX) * (chase.X - mob.HomeX) + (chase.Y - mob.HomeY) * (chase.Y - mob.HomeY);
                if (chaseHomeDistSq > 245.0 * 245.0)
                {
                    mob.TcWindEndMs = 0;
                    return false;
                }
                players = players.Where(p => ((p.X - mob.HomeX) * (p.X - mob.HomeX) + (p.Y - mob.HomeY) * (p.Y - mob.HomeY)) <= 255.0 * 255.0).ToArray();
            }

            int baseDmg = Math.Max(4, mob.Template.ContactDmg);
            double dx = chase.X - mob.X;
            double dy = chase.Y - mob.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            // 1. Hoàn tất các chiêu gốc đang tụ lực
            if (mob.PounceWindEndMs > 0)
            {
                mob.State = "idle";
                if (nowMs >= mob.PounceWindEndMs)
                {
                    mob.PounceWindEndMs = 0;
                    mob.X = mob.PounceX;
                    mob.Y = mob.PounceY;
                    mob.PounceSeq++;
                    mob.LastHitAtMs = nowMs;
                    int dmg = Math.Max(1, (int)Math.Round(baseDmg * prof.PounceDmgMul));
                    DealIsoDiskDamage(players, mob.PounceX, mob.PounceY, prof.PounceRadius + 14, dmg, mob.Id);
                }
                return true;
            }

            if (mob.NovaWindEndMs > 0)
            {
                mob.State = "idle";
                if (nowMs >= mob.NovaWindEndMs)
                {
                    mob.NovaWindEndMs = 0;
                    mob.NovaSeq++;
                    mob.LastHitAtMs = nowMs;
                    int dmg = Math.Max(1, (int)Math.Round(baseDmg * prof.NovaDmgMul));
                    DealIsoDiskDamage(players, mob.NovaX, mob.NovaY, prof.NovaRadius + 14, dmg, mob.Id);
                }
                return true;
            }

            if (mob.TcWindEndMs > 0)
            {
                mob.State = "idle";
                if (nowMs >= mob.TcWindEndMs)
                {
                    mob.TcWindEndMs = 0;
                    if (mob.TcType == "vo_cao")
                    {
                        mob.X = mob.TcX;
                        mob.Y = mob.TcY;
                    }
                    mob.TcSeq++;
                    mob.LastHitAtMs = nowMs;
                    int dmg = Math.Max(1, (int)Math.Round(baseDmg * prof.TcDmgMul));
                    DealIsoDiskDamage(players, mob.TcX, mob.TcY, prof.TcRadius, dmg, mob.Id);
                }
                return true;
            }

            if (mob.CtWindEndMs > 0 && mob.CtMove > 0)
            {
                mob.State = "idle";
                if (nowMs >= mob.CtWindEndMs)
                {
                    mob.CtWindEndMs = 0;
                    ResolveBossTacticsImpact(zone, mob, players, baseDmg);
                    mob.CtMove = 0;
                    mob.CtRecoverEndMs = nowMs + 3200;
                    mob.LastHitAtMs = nowMs;
                }
                return true;
            }

            if (mob.CtRecoverEndMs > nowMs)
            {
                mob.State = "idle";
                return true;
            }

            // 2. Xử lý các đợt Lưu Tinh nối tiếp (khóa không ra chiêu khác song song)
            if (mob.LuuTinhWavesLeft > 0)
            {
                if (nowMs >= mob.LuuTinhNextWaveMs)
                {
                    mob.LuuTinhWavesLeft--;
                    mob.LuuTinhNextWaveMs = nowMs + 1250;
                    FireMeteorWave(zone, mob, players, prof, baseDmg, nowMs, isWeb: false);
                }
                return false;
            }

            // 3. Khóa nghiêm ngặt: Đang diễn chiêu hiện tại hoặc chưa hết thời gian nghỉ -> chỉ đánh thường!
            if (mob.AttackTelegraph) return false;
            if (nowMs < mob.ActiveSkillEndMs) return false;
            if (mob.NextAnySkillAtMs == 0)
            {
                mob.NextAnySkillAtMs = nowMs + ServerUtils.RandomNumber(2200, 3400);
                return false;
            }
            if (nowMs < mob.NextAnySkillAtMs) return false;
            if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;

            // 4. Gom 3–4 chiêu đang sẵn sàng -> BỐC NGẪU NHIÊN ĐÚNG 1 CHIÊU (không lặp liên tiếp)!
            var options = new List<SkillOption>(6);

            void LockAfterSkill(long activeDurationMs)
            {
                mob.ActiveSkillEndMs = nowMs + activeDurationMs;
                int gap = ServerUtils.RandomNumber(prof.GlobalMinMs, Math.Max(prof.GlobalMinMs + 500, prof.GlobalMaxMs));
                mob.NextAnySkillAtMs = mob.ActiveSkillEndMs + gap;
            }

            if (prof.HasTuyetChieu && nowMs >= mob.TcCooldownUntilMs && dist <= 340)
            {
                options.Add(new SkillOption("native_tuyet_chieu", () =>
                {
                    mob.TcCooldownUntilMs = nowMs + prof.TcCdMs;
                    mob.TcType = prof.TcType;
                    mob.TcRadius = prof.TcRadius;
                    mob.TcX = prof.TcType == "mua_lua" ? (int)Math.Round(mob.X) : chase.X;
                    mob.TcY = prof.TcType == "mua_lua" ? (int)Math.Round(mob.Y) : chase.Y;
                    mob.TcWindEndMs = nowMs + prof.TcWindMs;
                    mob.State = "idle";
                    LockAfterSkill(prof.TcWindMs + 500);
                }, skipNormalLoop: true));
            }

            if (prof.HasPhunBang && nowMs >= mob.IceBreathCooldownUntilMs && dist <= 350)
            {
                options.Add(new SkillOption("native_phun_bang", () =>
                {
                    mob.IceBreathCooldownUntilMs = nowMs + prof.PhunBangCdMs;
                    mob.IceBreathSeq++;
                    double angle = Math.Atan2((chase.Y - mob.Y) * 2.0, chase.X - mob.X);
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "gl_phun_bang",
                        x = (int)Math.Round(mob.X),
                        y = (int)Math.Round(mob.Y),
                        a = (int)Math.Round(angle * 1000.0),
                        w = prof.PhunBangWindMs,
                        s = mob.IceBreathSeq
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + prof.PhunBangWindMs,
                        Kind = "cone",
                        X = mob.X,
                        Y = mob.Y,
                        Radius = prof.PhunBangLen,
                        AngleRad = angle,
                        ConeTan = Math.Tan(prof.PhunBangDeg * Math.PI / 180.0),
                        Damage = Math.Max(1, (int)Math.Round(baseDmg * prof.PhunBangDmgMul)),
                        IceSeq = mob.IceBreathSeq,
                        SendIceHitAct = true
                    });
                    mob.LastHitAtMs = nowMs + prof.PhunBangWindMs;
                    LockAfterSkill(prof.PhunBangWindMs + 700);
                }));
            }

            if (prof.HasBossTactics && nowMs >= mob.CtCooldownUntilMs && dist <= 270)
            {
                options.Add(new SkillOption("native_boss_tactics", () =>
                {
                    mob.CtCooldownUntilMs = nowMs + 15000;
                    int moveIdx = ServerUtils.RandomNumber(1, 3);
                    mob.CtMove = moveIdx;
                    string mtype = (mob.Type ?? "").ToLowerInvariant();
                    long wind;
                    if (mtype == "xich_mang_vuong")
                    {
                        mob.CtX = moveIdx == 1 ? (int)Math.Round(mob.X) : chase.X;
                        mob.CtY = moveIdx == 1 ? (int)Math.Round(mob.Y) : chase.Y;
                        mob.CtAngleMrad = (int)Math.Round(Math.Atan2((chase.Y - mob.Y) * 2.0, chase.X - mob.X) * 1000.0);
                        wind = moveIdx == 1 ? 1400 : 1500;
                    }
                    else if (mtype == "thach_mach_vuong")
                    {
                        mob.CtX = (int)Math.Round(mob.X);
                        mob.CtY = (int)Math.Round(mob.Y);
                        wind = moveIdx == 1 ? 1600 : 1800;
                    }
                    else
                    {
                        mob.CtX = moveIdx == 1 ? chase.X : (int)Math.Round(mob.X);
                        mob.CtY = moveIdx == 1 ? chase.Y : (int)Math.Round(mob.Y);
                        wind = moveIdx == 1 ? 1600 : 1900;
                    }
                    mob.CtWindEndMs = nowMs + wind;
                    mob.State = "idle";
                    LockAfterSkill(wind + 3400);
                }, skipNormalLoop: true));
            }

            if (prof.HasFireNova && nowMs >= mob.NovaCooldownUntilMs && dist <= 200)
            {
                options.Add(new SkillOption("native_fire_nova", () =>
                {
                    mob.NovaCooldownUntilMs = nowMs + prof.NovaCdMs;
                    mob.NovaRadius = prof.NovaRadius;
                    mob.NovaX = (int)Math.Round(mob.X);
                    mob.NovaY = (int)Math.Round(mob.Y);
                    mob.NovaWindEndMs = nowMs + prof.NovaWindMs;
                    mob.State = "idle";
                    LockAfterSkill(prof.NovaWindMs + 500);
                }, skipNormalLoop: true));
            }

            if (prof.HasLuuTinh && nowMs >= mob.LuuTinhCooldownUntilMs && dist <= 460)
            {
                options.Add(new SkillOption("native_luu_tinh", () =>
                {
                    mob.LuuTinhCooldownUntilMs = nowMs + prof.LuuTinhCdMs;
                    if (prof.HasWebSpit && ServerUtils.RandomNumber(0, 100) < 50)
                    {
                        FireMeteorWave(zone, mob, players, prof, baseDmg, nowMs, isWeb: true);
                        LockAfterSkill(2000);
                    }
                    else
                    {
                        int waves = Math.Max(2, prof.LuuTinhWaves);
                        mob.LuuTinhWavesLeft = waves - 1;
                        mob.LuuTinhNextWaveMs = nowMs + 1250;
                        FireMeteorWave(zone, mob, players, prof, baseDmg, nowMs, isWeb: false);
                        LockAfterSkill((waves - 1) * 1250 + prof.LuuTinhWindMs + 500);
                    }
                }));
            }

            if (prof.HasTaHoa && nowMs >= mob.LuuTinhCooldownUntilMs && dist <= 340)
            {
                options.Add(new SkillOption("native_ta_hoa", () =>
                {
                    mob.LuuTinhCooldownUntilMs = nowMs + 16000;
                    if (ServerUtils.RandomNumber(0, 2) == 0)
                    {
                        var pts = BuildTargetPoints(players, chase, 3, 75);
                        zone.ZoneHandler.Broadcast(Service.Act(new
                        {
                            id = mob.Id,
                            k = "ll_ta_hoa",
                            pts = pts.Select(p => new { x = p.x, y = p.y }).ToArray(),
                            w = 1500,
                            r = 74
                        }));
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id,
                            MobType = mob.Type,
                            TriggerAtMs = nowMs + 1500,
                            Kind = "points",
                            Points = pts,
                            Radius = 74,
                            Damage = Math.Max(1, (int)Math.Round(baseDmg * 1.50))
                        });
                        LockAfterSkill(2000);
                    }
                    else
                    {
                        zone.ZoneHandler.Broadcast(Service.Act(new
                        {
                            id = mob.Id,
                            k = "ll_kim_kiem",
                            t = chase.Uid,
                            tx = chase.X,
                            ty = chase.Y,
                            w = 1750
                        }));
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id,
                            MobType = mob.Type,
                            TriggerAtMs = nowMs + 1750,
                            Kind = "target",
                            TargetUid = chase.Uid,
                            Damage = Math.Max(1, (int)Math.Round(baseDmg * 1.60))
                        });
                        LockAfterSkill(2200);
                    }
                }));
            }

            if (prof.HasBaoKich && nowMs >= mob.BaoKichCooldownUntilMs && dist <= prof.BaoKichRadius + 15)
            {
                options.Add(new SkillOption("native_bao_kich", () =>
                {
                    mob.BaoKichCooldownUntilMs = nowMs + prof.BaoKichCdMs;
                    mob.BaoKichSeq++;
                    mob.LastHitAtMs = nowMs + 600;
                    int dmg = Math.Max(1, (int)Math.Round(baseDmg * prof.BaoKichDmgMul));
                    DealIsoDiskDamage(players, mob.X, mob.Y, prof.BaoKichRadius, dmg, mob.Id);
                    LockAfterSkill(900);
                }));
            }

            if (prof.HasPounce && nowMs >= mob.PounceCooldownUntilMs && dist >= 70 && dist <= 280)
            {
                options.Add(new SkillOption("native_pounce", () =>
                {
                    mob.PounceCooldownUntilMs = nowMs + prof.PounceCdMs;
                    mob.PounceRadius = prof.PounceRadius;
                    mob.PounceX = chase.X;
                    mob.PounceY = chase.Y;
                    mob.PounceWindEndMs = nowMs + prof.PounceWindMs;
                    mob.State = "idle";
                    LockAfterSkill(prof.PounceWindMs + 500);
                }, skipNormalLoop: true));
            }

            if (prof.HasPoisonSpit && nowMs >= mob.PoisonCooldownUntilMs && dist <= 240)
            {
                options.Add(new SkillOption("native_poison", () =>
                {
                    mob.PoisonCooldownUntilMs = nowMs + prof.PoisonCdMs;
                    var targets = players
                        .Where(p => !p.Downed && DistSq(mob.X, mob.Y, p.X, p.Y) <= 250 * 250)
                        .Take(3)
                        .ToArray();
                    if (targets.Length > 0)
                    {
                        int dps = Math.Max(3, baseDmg / 3);
                        zone.ZoneHandler.Broadcast(Service.Act(new
                        {
                            id = mob.Id,
                            k = "enemy_poison",
                            x = (int)Math.Round(mob.X),
                            y = (int)Math.Round(mob.Y),
                            dps = dps,
                            targets = targets.Select(p => new { id = p.Uid, x = p.X, y = p.Y, t = 4 }).ToArray()
                        }));
                        foreach (var p in targets)
                            p.CharacterHandler.TakeDamage(Math.Max(1, (int)Math.Round(baseDmg * 0.9)), mob.Id);
                    }
                    LockAfterSkill(800);
                }));
            }

            // (J) 8 CƠ CHẾ TUYỆT KỸ RIÊNG BIỆT (khác hẳn nhau từ cách ra chiêu tới hoạt ảnh!)
            if (prof.SignatureMoves != null && prof.SignatureMoves.Length > 0)
            {
                foreach (var mv in prof.SignatureMoves)
                {
                    string cdKey = mv.Key + ":" + mv.Mechanic;
                    if (mob.SkillCooldowns.TryGetValue(cdKey, out long cdUntil) && nowMs < cdUntil) continue;
                    double castRange = mv.AtTarget ? (mv.Radius + 220) : (mv.Radius + 110);
                    if (dist > castRange) continue;

                    var move = mv;
                    options.Add(new SkillOption("sig_" + cdKey, () =>
                    {
                        mob.SkillCooldowns[cdKey] = nowMs + move.CdMs;
                        mob.AtkVariant = (mob.AtkVariant + 1) % Math.Max(1, prof.AtkVariants);
                        ExecuteSignatureMechanic(zone, mob, chase, move, baseDmg, nowMs, LockAfterSkill);
                    }));
                }
            }

            if (options.Count == 0) return false;

            List<SkillOption> pool = options;
            if (options.Count > 1 && !string.IsNullOrEmpty(mob.LastSkillKey))
            {
                var nonRepeat = options.Where(o => o.Key != mob.LastSkillKey).ToList();
                if (nonRepeat.Count > 0) pool = nonRepeat;
            }

            var picked = pool[ServerUtils.RandomNumber(0, pool.Count)];
            mob.LastSkillKey = picked.Key;
            picked.Execute();
            return picked.SkipNormalLoop;
        }

        // =========================================================================
        // TÀ SOÁI HOÀNG CỬU BẢO — KHÓA MỐC MÁU 3 GIAI ĐOẠN (100–70% · 70–30% · 30–0% CUỒNG NỘ)
        // Đảm bảo người chơi đánh mạnh tới đâu vẫn thấy rõ đủ 3 giai đoạn máu + chuyển pha!
        // =========================================================================
        public static int ClampHoangCuuBaoPhaseDamage(Zone zone, MonsterMap mob, int dmg, long nowMs)
        {
            if (zone == null || mob == null || mob.Dead || mob.HpMax <= 0) return dmg;
            if (!string.Equals(mob.Type, "hoang_cuu_bao", StringComparison.OrdinalIgnoreCase)) return dmg;

            // Miễn thương ngắn khi đang diễn cảnh chuyển pha (1.6s GĐ 2 / 2.0s GĐ 3)
            if (mob.SkillCooldowns.TryGetValue("hcb_phase_invuln", out long invUntil) && nowMs < invUntil)
                return 0;

            int baseDmg = Math.Max(4, mob.Template?.ContactDmg ?? 45);
            int ox = (int)Math.Round(mob.X);
            int oy = (int)Math.Round(mob.Y);

            // 1. Chuyển Giai Đoạn 1 -> Giai Đoạn 2 tại mốc 70% HP!
            int gate70 = Math.Max(1, (int)Math.Ceiling(mob.HpMax * 0.70));
            if (!mob.SkillCooldowns.ContainsKey("hcb_phase2_done") && mob.Hp - dmg <= gate70)
            {
                mob.SkillCooldowns["hcb_phase2_done"] = 1;
                mob.SkillCooldowns["hcb_phase_invuln"] = nowMs + 1600;
                mob.SkillCooldowns["hcb_force_skill"] = 2; // Ép tung ngay Thiên Đỉnh Phong khi vào GĐ 2!
                mob.SkillCooldowns.Remove("hcb_sk2");
                mob.State = "idle";
                mob.ActiveSkillEndMs = nowMs + 1500;
                mob.NextAnySkillAtMs = nowMs + 1600;

                zone.ZoneHandler.Broadcast(Service.Act(new
                {
                    id = mob.Id,
                    k = "mob_skill",
                    t = mob.Type,
                    sk = "boss_hcb_phase2",
                    mk = "hcb_phase2",
                    sh = "disk",
                    pj = 6,
                    lbl = "GIAI ĐOẠN 2 · LÔI ĐÌNH NGHIÊM TÚC!",
                    hint = "70% HP · HOÀNG CỬU BẢO BẮT ĐẦU NGHIÊM TÚC — MỞ KHÓA THIÊN ĐỈNH PHONG!",
                    x = ox,
                    y = oy,
                    tx = ox,
                    ty = oy,
                    r = 155,
                    w = 1500,
                    phase = 2,
                    enraged = false
                }));
                Character.LamLangHandler.BroadcastPhaseBanner(
                    zone,
                    "GIAI ĐOẠN 2 · LÔI ĐÌNH NGHIÊM TÚC (70% HP)",
                    "Hoàng Cửu Bảo thu thái độ khinh thường — liên tục triệu hồi Thiên Đỉnh Phong!",
                    nowMs
                );
                EnqueueImpact(zone, new PendingImpact
                {
                    MobId = mob.Id,
                    MobType = mob.Type,
                    TriggerAtMs = nowMs + 780,
                    Kind = "knockback_disk",
                    X = ox,
                    Y = oy,
                    Radius = 148,
                    Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.60))
                });
                return Math.Max(0, mob.Hp - gate70);
            }

            // 2. Chuyển Giai Đoạn 2 -> Giai Đoạn 3 (CUỒNG NỘ) tại mốc 30% HP!
            int gate30 = Math.Max(1, (int)Math.Ceiling(mob.HpMax * 0.30));
            if (mob.SkillCooldowns.ContainsKey("hcb_phase2_done")
                && !mob.SkillCooldowns.ContainsKey("hcb_enraged")
                && mob.Hp - dmg <= gate30)
            {
                mob.SkillCooldowns["hcb_enraged"] = 1;
                mob.SkillCooldowns["hcb_phase_invuln"] = nowMs + 2050;
                mob.SkillCooldowns["hcb_force_skill"] = 3; // Ép tung ngay GÁY Ò Ó O CUỒNG NỘ!
                mob.SkillCooldowns.Remove("hcb_sk3");
                mob.State = "idle";
                mob.ActiveSkillEndMs = nowMs + 1950;
                mob.NextAnySkillAtMs = nowMs + 2050;

                zone.ZoneHandler.Broadcast(Service.Act(new
                {
                    id = mob.Id,
                    k = "mob_skill",
                    t = mob.Type,
                    sk = "boss_hcb_cuong_no",
                    mk = "hcb_enrage",
                    sh = "disk",
                    pj = 6,
                    lbl = "GIAI ĐOẠN 3 · TÀ SOÁI CUỒNG NỘ!",
                    hint = "30% HP · CẮM QUẠT TRIỆU ĐẠI KIM KÊ — GÁY Ò Ó O CUỒNG NỘ!",
                    x = ox,
                    y = oy,
                    tx = ox,
                    ty = oy,
                    r = 190,
                    w = 1900,
                    phase = 3,
                    enraged = true
                }));
                Character.LamLangHandler.BroadcastPhaseBanner(
                    zone,
                    "GIAI ĐOẠN 3 · TÀ SOÁI CUỒNG NỘ (30% HP)",
                    "Hoàng Cửu Bảo cắm quạt triệu Đại Kim Kê — chuẩn bị hứng chịu GÁY Ò Ó O!",
                    nowMs
                );
                EnqueueImpact(zone, new PendingImpact
                {
                    MobId = mob.Id,
                    MobType = mob.Type,
                    TriggerAtMs = nowMs + 1100,
                    Kind = "knockback_disk",
                    X = ox,
                    Y = oy,
                    Radius = 175,
                    Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.90))
                });
                return Math.Max(0, mob.Hp - gate30);
            }

            return dmg;
        }

        // =========================================================================
        // TÀ SOÁI HOÀNG CỬU BẢO — BOSS 3 GIAI ĐOẠN (100–70% · 70–30% · 30–0% CUỒNG NỘ)
        // + Kỹ năng 1: Lôi Quang Trảm (tầm xa nhanh, sắc bén; Cuồng Nộ bắn song trảm)
        // + Kỹ năng 2: Thiên Đỉnh Phong (mây đen tím + 6 cột sét + sét trung tâm bạo phát)
        // + Kỹ năng 3: GÁY Ò Ó O (6 giai đoạn Ngũ Kim Kê 360° + Đại Kim Kê Bạo Phát)
        // + Kỹ năng phụ: Biến Mất (hóa lông vũ vàng, để bóng phân thân chỉnh kính, tốc biến sau lưng)
        // =========================================================================
        private static bool TryTickHoangCuuBao(Zone zone, MonsterMap mob, CharModel[] players, CharModel chase, int baseDmg, long nowMs)
        {
            double hpPct = mob.HpMax > 0 ? (double)mob.Hp / mob.HpMax : 1.0;
            bool enraged = mob.SkillCooldowns.ContainsKey("hcb_enraged") || hpPct <= 0.30;
            bool phase2 = enraged || mob.SkillCooldowns.ContainsKey("hcb_phase2_done") || hpPct <= 0.70;
            int phase = enraged ? 3 : (phase2 ? 2 : 1);
            int ox = (int)Math.Round(mob.X);
            int oy = (int)Math.Round(mob.Y);
            double dx = chase.X - mob.X;
            double dy = chase.Y - mob.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (Math.Abs(dx) > 0.5) mob.Dir = dx >= 0 ? 1 : -1;

            // Đang trong cảnh chuyển pha (bất tử tạm) -> đứng yên tụ lực
            if (mob.SkillCooldowns.TryGetValue("hcb_phase_invuln", out long invUntil) && nowMs < invUntil)
            {
                mob.State = "idle";
                return true;
            }

            if (mob.AttackTelegraph) return false;
            if (nowMs < mob.ActiveSkillEndMs) return false;
            if (mob.NextAnySkillAtMs == 0)
            {
                mob.NextAnySkillAtMs = nowMs + 1600;
                return false;
            }
            if (nowMs < mob.NextAnySkillAtMs) return false;

            bool Ready(string key) => !mob.SkillCooldowns.TryGetValue(key, out long until) || nowMs >= until;
            void LockHcb(long activeMs)
            {
                mob.ActiveSkillEndMs = nowMs + activeMs;
                int minGap = phase == 3 ? 2100 : (phase == 2 ? 2600 : 3200);
                int maxGap = phase == 3 ? 3200 : (phase == 2 ? 3800 : 4400);
                mob.NextAnySkillAtMs = mob.ActiveSkillEndMs + ServerUtils.RandomNumber(minGap, maxGap);
            }

            long forcedSkill = 0;
            if (mob.SkillCooldowns.TryGetValue("hcb_force_skill", out long fs) && fs > 0)
            {
                forcedSkill = fs;
                mob.SkillCooldowns.Remove("hcb_force_skill");
            }

            var weighted = new List<(string Key, int Weight, Func<bool> Cast)>(4);

            // Kỹ năng 1: Lôi Quang Trảm (nổi bật ở GĐ 1: 100-70%, vẫn dùng xuyên suốt và Cường Hóa ở GĐ 3)
            if (forcedSkill == 0 && Ready("hcb_sk1") && dist <= 340)
            {
                int w1 = phase == 1 ? 6 : (phase == 2 ? 2 : 3);
                weighted.Add(("hcb_sk1", w1, () =>
                {
                    mob.SkillCooldowns["hcb_sk1"] = nowMs + (enraged ? 5200 : 5800);
                    double ang = Math.Atan2((chase.Y - mob.Y) * 2.0, chase.X - mob.X);
                    int angMrad = (int)Math.Round(ang * 1000.0);
                    int wind = enraged ? 560 : 660;
                    double range = enraged ? 265 : 245;
                    int dmg1 = Math.Max(1, (int)Math.Round(baseDmg * (enraged ? 1.65 : 1.38)));
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = "boss_hcb_loi_quang",
                        mk = "hcb_loi_quang",
                        sh = "line",
                        pj = 6,
                        lbl = enraged ? "Lôi Quang Trảm · Song Kiếm" : "Lôi Quang Trảm",
                        hint = enraged ? "2 LƯỠI SÉT HOÀNG KIM LIÊN TIẾP · NÉ NGANG!" : "LƯỠI KIẾM LÔI QUANG TẦM XA · NÉ NGANG!",
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        r = (int)range,
                        hw = 46,
                        ang = angMrad,
                        w = wind,
                        phase = phase,
                        enraged = enraged
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id, MobType = mob.Type,
                        TriggerAtMs = nowMs + wind,
                        Kind = "line", X = ox, Y = oy, AngleRad = ang, Radius = range, HalfWidth = 46, Damage = dmg1
                    });
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id, MobType = mob.Type,
                        TriggerAtMs = nowMs + wind + 160,
                        Kind = "disk", X = chase.X, Y = chase.Y, Radius = 78, Damage = Math.Max(1, (int)Math.Round(dmg1 * 0.45))
                    });
                    if (enraged)
                    {
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id, MobType = mob.Type,
                            TriggerAtMs = nowMs + wind + 440,
                            Kind = "line", X = ox, Y = oy, AngleRad = ang, Radius = range + 15, HalfWidth = 50, Damage = Math.Max(1, (int)Math.Round(dmg1 * 0.85))
                        });
                    }
                    mob.LastHitAtMs = nowMs + wind + (enraged ? 520 : 250);
                    LockHcb(wind + (enraged ? 900 : 650));
                    return false;
                }));
            }

            // Kỹ năng 2: Thiên Đỉnh Phong (CHỈ MỞ KHÓA TỪ GĐ 2: 70-30%, ép tung ngay khi chạm 70%!)
            if ((forcedSkill == 2) || (forcedSkill == 0 && phase >= 2 && Ready("hcb_sk2") && dist <= 360))
            {
                int w2 = phase == 2 ? 6 : 3;
                weighted.Add(("hcb_sk2", w2, () =>
                {
                    mob.SkillCooldowns["hcb_sk2"] = nowMs + (enraged ? 7800 : 8600);
                    int cx = chase.X;
                    int cy = chase.Y;
                    int wind = enraged ? 920 : 1050;
                    var outerPts = new List<(int x, int y)>(4);
                    var innerPts = new List<(int x, int y)>(4);
                    double baseAng = ServerUtils.RandomDouble() * Math.PI * 2;
                    for (int i = 0; i < 3; i++)
                    {
                        double a1 = baseAng + (i * Math.PI * 2 / 3.0);
                        outerPts.Add((cx + (int)Math.Round(Math.Cos(a1) * 112), cy + (int)Math.Round(Math.Sin(a1) * 62)));
                        double a2 = a1 + Math.PI / 3.0;
                        innerPts.Add((cx + (int)Math.Round(Math.Cos(a2) * 68), cy + (int)Math.Round(Math.Sin(a2) * 38)));
                    }
                    var allPts = new List<object>();
                    foreach (var p in outerPts) allPts.Add(new { x = p.x, y = p.y, wave = 1 });
                    foreach (var p in innerPts) allPts.Add(new { x = p.x, y = p.y, wave = 2 });
                    allPts.Add(new { x = cx, y = cy, wave = 3 });

                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = "boss_hcb_thien_dinh",
                        mk = "hcb_thien_dinh",
                        sh = "disk",
                        pj = 6,
                        lbl = enraged ? "Thiên Đỉnh Phong · Cửu Thiên Kiếp" : "Thiên Đỉnh Phong",
                        hint = "THIÊN KIẾP GIÁNG LÂM · TRÁNH CỘT SÉT VÀ VỤ NỔ TRUNG TÂM!",
                        x = ox,
                        y = oy,
                        tx = cx,
                        ty = cy,
                        r = enraged ? 165 : 148,
                        w = wind,
                        pts = allPts,
                        phase = phase,
                        enraged = enraged
                    }));
                    int dmgWave = Math.Max(1, (int)Math.Round(baseDmg * (enraged ? 1.25 : 1.05)));
                    int dmgCore = Math.Max(1, (int)Math.Round(baseDmg * (enraged ? 1.75 : 1.45)));
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + wind, Kind = "points", Points = outerPts, Radius = 58, Damage = dmgWave });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + wind + 480, Kind = "points", Points = innerPts, Radius = 58, Damage = dmgWave });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + wind + 1020, Kind = "knockback_disk", X = cx, Y = cy, Radius = enraged ? 148 : 122, Damage = dmgCore });
                    mob.LastHitAtMs = nowMs + wind + 1150;
                    LockHcb(wind + 1550);
                    return false;
                }));
            }

            // Kỹ năng 3: GÁY Ò Ó O — NGŨ KIM KÊ AOE 360° (chủ lực ở GĐ 3, mở khóa từ GĐ 2, ép tung ngay khi chạm 30%!)
            if ((forcedSkill == 3) || (forcedSkill == 0 && phase >= 2 && Ready("hcb_sk3") && dist <= 340))
            {
                int w3 = phase == 3 ? 7 : 2;
                weighted.Add(("hcb_sk3", w3, () =>
                {
                    mob.SkillCooldowns["hcb_sk3"] = nowMs + (enraged ? 12500 : 16500);
                    mob.State = "idle";
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = "boss_hcb_gay_ooo",
                        mk = "hcb_ngu_kim_ke",
                        sh = "disk",
                        pj = 6,
                        lbl = enraged ? "GÁY Ò Ó O · NGŨ KIM KÊ CUỒNG NỘ" : "GÁY Ò Ó O · NGŨ KIM KÊ",
                        hint = "NGŨ KIM KÊ LOẠN VŨ 360° · CHẠY XA ĐẠI KIM KÊ BẠO PHÁT!",
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        r = 235,
                        ir = 46,
                        w = 1350,
                        phase = phase,
                        enraged = enraged
                    }));
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + 1250, Kind = "knockback_disk", X = ox, Y = oy, Radius = 148, Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.55)) });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + 2650, Kind = "ring", X = ox, Y = oy, InnerRadius = 42, Radius = 205, Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.65)) });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + 3550, Kind = "ring", X = ox, Y = oy, InnerRadius = 42, Radius = 210, Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.68)) });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + 4550, Kind = "knockback_disk", X = ox, Y = oy, Radius = 192, Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.95)) });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + 5650, Kind = "knockback_disk", X = ox, Y = oy, Radius = 238, Damage = Math.Max(1, (int)Math.Round(baseDmg * (enraged ? 1.60 : 1.38))) });
                    if (enraged)
                    {
                        EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + 6250, Kind = "knockback_disk", X = ox, Y = oy, Radius = 248, Damage = Math.Max(1, (int)Math.Round(baseDmg * 0.90)) });
                    }
                    mob.LastHitAtMs = nowMs + (enraged ? 6500 : 5900);
                    LockHcb(enraged ? 6900 : 6350);
                    return true;
                }));
            }

            // Kỹ năng phụ: Biến Mất (hóa đàn lông vũ vàng, để lại bóng phân thân chỉnh kính, tốc biến sau lưng chém bất ngờ)
            if (forcedSkill == 0 && Ready("hcb_bien_mat") && dist <= 320)
            {
                weighted.Add(("hcb_bien_mat", 2, () =>
                {
                    mob.SkillCooldowns["hcb_bien_mat"] = nowMs + (enraged ? 8500 : 10200);
                    int behindDir = chase.X >= mob.X ? 1 : -1;
                    double destX = chase.X + behindDir * 44;
                    double destY = chase.Y;
                    int wind = 780;
                    int dmgB = Math.Max(1, (int)Math.Round(baseDmg * (enraged ? 1.50 : 1.28)));
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = "boss_hcb_bien_mat",
                        mk = "hcb_bien_mat",
                        sh = "disk",
                        pj = 6,
                        lbl = "Biến Mất · Lông Vũ Hoàng Kim",
                        hint = "BÓNG PHÂN THÂN ĐÁNH LỪA · COI CHỪNG SAU LƯNG!",
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        dx = (int)Math.Round(destX),
                        dy = (int)Math.Round(destY),
                        r = 112,
                        w = wind,
                        phase = phase,
                        enraged = enraged
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id, MobType = mob.Type,
                        TriggerAtMs = nowMs + wind,
                        Kind = "blink_exec",
                        X = chase.X, Y = chase.Y,
                        DestX = destX, DestY = destY,
                        Radius = 112, Damage = dmgB
                    });
                    mob.LastHitAtMs = nowMs + wind + 350;
                    LockHcb(wind + 850);
                    return true;
                }));
            }

            if (weighted.Count == 0) return false;

            var pool = weighted;
            if (weighted.Count > 1 && !string.IsNullOrEmpty(mob.LastSkillKey))
            {
                var nonRepeat = weighted.Where(x => x.Key != mob.LastSkillKey).ToList();
                if (nonRepeat.Count > 0) pool = nonRepeat;
            }

            int totalW = pool.Sum(x => x.Weight);
            int roll = ServerUtils.RandomNumber(0, Math.Max(1, totalW));
            var chosen = pool[0];
            int acc = 0;
            foreach (var opt in pool)
            {
                acc += opt.Weight;
                if (roll < acc) { chosen = opt; break; }
            }

            mob.LastSkillKey = chosen.Key;
            return chosen.Cast();
        }

        private static void ExecuteSignatureMechanic(
            Zone zone,
            MonsterMap mob,
            CharModel chase,
            SigMove move,
            int baseDmg,
            long nowMs,
            Action<long> lockAfterSkill)
        {
            int ox = (int)Math.Round(mob.X);
            int oy = (int)Math.Round(mob.Y);
            int dmg = Math.Max(1, (int)Math.Round(baseDmg * move.DmgMul));
            double angleRad = Math.Atan2((chase.Y - mob.Y) * 2.0, chase.X - mob.X);
            int angleMrad = (int)Math.Round(angleRad * 1000.0);

            switch (move.Mechanic)
            {
                case "dash_bite":
                {
                    // Boss lao xuyên dọc đường thẳng (dịch chuyển thân Boss thật!)
                    double dashDist = Math.Min(move.Radius * 0.85, 210.0);
                    double destX = mob.X + Math.Cos(angleRad) * dashDist;
                    double destY = mob.Y + Math.Sin(angleRad) * dashDist * 0.5;
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "dash_bite",
                        sh = "line",
                        pj = move.ProjIdx,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = (int)Math.Round(destX),
                        ty = (int)Math.Round(destY),
                        r = (int)Math.Round(move.Radius),
                        hw = (int)Math.Round(move.HalfWidth),
                        ang = angleMrad,
                        w = move.WindMs
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + move.WindMs,
                        Kind = "dash_exec",
                        X = mob.X,
                        Y = mob.Y,
                        DestX = destX,
                        DestY = destY,
                        AngleRad = angleRad,
                        Radius = move.Radius,
                        HalfWidth = move.HalfWidth,
                        Damage = dmg
                    });
                    mob.LastHitAtMs = nowMs + move.WindMs + 350;
                    lockAfterSkill(move.WindMs + 1000);
                    break;
                }

                case "blink_ambush":
                {
                    // Boss tàng hình rồi tốc biến ra sau lưng người chơi!
                    int behindDir = chase.X >= mob.X ? 1 : -1;
                    double destX = chase.X + behindDir * 38;
                    double destY = chase.Y;
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "blink_ambush",
                        sh = "disk",
                        pj = move.ProjIdx,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        dx = (int)Math.Round(destX),
                        dy = (int)Math.Round(destY),
                        r = (int)Math.Round(move.Radius),
                        w = move.WindMs
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + move.WindMs,
                        Kind = "blink_exec",
                        X = chase.X,
                        Y = chase.Y,
                        DestX = destX,
                        DestY = destY,
                        Radius = move.Radius,
                        Damage = dmg
                    });
                    mob.LastHitAtMs = nowMs + move.WindMs + 350;
                    lockAfterSkill(move.WindMs + 1000);
                    break;
                }

                case "barrage_volley":
                {
                    // Bắn quạt 5–7 viên đạn bay xuyên màn hình (có khe để lách!)
                    int cnt = Math.Clamp(move.Count, 3, 7);
                    double halfSpreadRad = move.HalfWidth * Math.PI / 180.0;
                    var rayAngles = new double[cnt];
                    for (int i = 0; i < cnt; i++)
                    {
                        double u = cnt == 1 ? 0.0 : (-1.0 + 2.0 * i / (cnt - 1));
                        rayAngles[i] = angleRad + u * halfSpreadRad;
                    }
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "barrage_volley",
                        sh = "rays",
                        pj = move.ProjIdx,
                        cnt = cnt,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        r = (int)Math.Round(move.Radius),
                        hw = (int)Math.Round(move.HalfWidth),
                        ang = angleMrad,
                        w = move.WindMs
                    }));
                    // Sát thương khớp lúc đạn bay ngang qua tầm trung
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + move.WindMs + 220,
                        Kind = "rays",
                        X = mob.X,
                        Y = mob.Y,
                        Radius = move.Radius,
                        RayAngles = rayAngles,
                        Damage = dmg
                    });
                    mob.LastHitAtMs = nowMs + move.WindMs + 450;
                    lockAfterSkill(move.WindMs + 1100);
                    break;
                }

                case "seismic_waves":
                {
                    // Nhảy vọt lên trời đập đất -> 3 vòng địa chấn lan nối tiếp (0..82, 78..146, 142..215)!
                    double r1 = 82, r2 = Math.Max(142, move.Radius * 0.68), r3 = Math.Max(195, move.Radius);
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "seismic_waves",
                        sh = "disk",
                        pj = move.ProjIdx,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = ox,
                        ty = oy,
                        r = (int)Math.Round(r3),
                        r1 = (int)Math.Round(r1),
                        r2 = (int)Math.Round(r2),
                        w = move.WindMs
                    }));
                    // Đợt 1: tâm trong
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + move.WindMs, Kind = "disk", X = ox, Y = oy, Radius = r1, Damage = dmg });
                    // Đợt 2: vòng giữa (+450ms)
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + move.WindMs + 450, Kind = "ring", X = ox, Y = oy, InnerRadius = r1 - 6, Radius = r2, Damage = dmg });
                    // Đợt 3: vòng ngoài (+900ms)
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + move.WindMs + 900, Kind = "ring", X = ox, Y = oy, InnerRadius = r2 - 6, Radius = r3, Damage = dmg });
                    mob.LastHitAtMs = nowMs + move.WindMs + 950;
                    lockAfterSkill(move.WindMs + 1650);
                    break;
                }

                case "stalking_eruptions":
                {
                    // Chuỗi 3–4 cột nổ ĐUỔI THEO BƯỚC CHÂN người chơi từng đợt (mỗi đợt cách 540ms)!
                    int total = Math.Clamp(move.Count, 3, 4);
                    // Đợt 1 bắn ngay lập tức tại vị trí hiện tại
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "stalking_step",
                        sh = "disk",
                        pj = move.ProjIdx,
                        lbl = $"{move.Label} (1/{total})",
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        r = (int)Math.Round(move.Radius),
                        w = move.WindMs
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + move.WindMs,
                        Kind = "disk",
                        X = chase.X,
                        Y = chase.Y,
                        Radius = move.Radius,
                        Damage = dmg
                    });
                    // Đặt lịch các đợt 2..total đuổi theo vị trí mới nhất của người chơi!
                    for (int step = 2; step <= total; step++)
                    {
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id,
                            MobType = mob.Type,
                            TriggerAtMs = nowMs + (step - 1) * 560L,
                            Kind = "stalk_step",
                            TargetUid = chase.Uid,
                            Radius = move.Radius,
                            Damage = dmg,
                            StalkKey = move.Key,
                            StalkLabel = move.Label,
                            StalkStepIdx = step,
                            StalkTotal = total,
                            StalkProjIdx = move.ProjIdx,
                            StalkWindMs = move.WindMs
                        });
                    }
                    long fullDur = (total - 1) * 560L + move.WindMs + 500;
                    mob.LastHitAtMs = nowMs + fullDur - 300;
                    lockAfterSkill(fullDur);
                    break;
                }

                case "sweep_breath":
                {
                    // Quét quạt 90° liên tục theo 4 nhịp (từ -halfWidth -> +halfWidth)!
                    int sweepDir = ServerUtils.RandomNumber(0, 2) == 0 ? 1 : -1;
                    double halfRad = move.HalfWidth * Math.PI / 180.0;
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "sweep_breath",
                        sh = "cone",
                        pj = move.ProjIdx,
                        sd = sweepDir,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        r = (int)Math.Round(move.Radius),
                        hw = (int)Math.Round(move.HalfWidth),
                        ang = angleMrad,
                        w = move.WindMs
                    }));
                    int tickDmg = Math.Max(1, (int)Math.Round(dmg * 0.62));
                    for (int t = 0; t < 4; t++)
                    {
                        double u = -1.0 + (2.0 * t / 3.0);
                        double subAng = angleRad + sweepDir * u * halfRad * 0.78;
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id,
                            MobType = mob.Type,
                            TriggerAtMs = nowMs + move.WindMs + t * 220L,
                            Kind = "cone",
                            X = mob.X,
                            Y = mob.Y,
                            Radius = move.Radius,
                            AngleRad = subAng,
                            ConeTan = Math.Tan(17.0 * Math.PI / 180.0),
                            Damage = tickDmg
                        });
                    }
                    mob.LastHitAtMs = nowMs + move.WindMs + 900;
                    lockAfterSkill(move.WindMs + 1350);
                    break;
                }

                case "converging_orbit":
                {
                    // 6 mũi băng/sét/đao xoay tròn quanh mục tiêu rồi đồng loạt lao vào tâm!
                    int cnt = Math.Clamp(move.Count, 4, 8);
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "converging_orbit",
                        sh = "disk",
                        pj = move.ProjIdx,
                        cnt = cnt,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = chase.X,
                        ty = chase.Y,
                        r = (int)Math.Round(move.Radius),
                        w = move.WindMs
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + move.WindMs + 180,
                        Kind = "disk",
                        X = chase.X,
                        Y = chase.Y,
                        Radius = move.Radius,
                        Damage = dmg
                    });
                    mob.LastHitAtMs = nowMs + move.WindMs + 300;
                    lockAfterSkill(move.WindMs + 1000);
                    break;
                }

                case "vortex_slam":
                {
                    // Xoáy hút nhẹ vào tâm 2 nhịp trong lúc tụ lực rồi kích nổ!
                    int cx = move.AtTarget ? chase.X : ox;
                    int cy = move.AtTarget ? chase.Y : oy;
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "vortex_slam",
                        sh = "disk",
                        pj = move.ProjIdx,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = cx,
                        ty = cy,
                        r = (int)Math.Round(move.Radius),
                        w = move.WindMs
                    }));
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + move.WindMs / 3, Kind = "vortex_pull", X = cx, Y = cy, Radius = move.Radius });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + (move.WindMs * 2) / 3, Kind = "vortex_pull", X = cx, Y = cy, Radius = move.Radius });
                    EnqueueImpact(zone, new PendingImpact { MobId = mob.Id, MobType = mob.Type, TriggerAtMs = nowMs + move.WindMs, Kind = "disk", X = cx, Y = cy, Radius = move.Radius, Damage = dmg });
                    mob.LastHitAtMs = nowMs + move.WindMs + 250;
                    lockAfterSkill(move.WindMs + 1000);
                    break;
                }

                case "sky_inferno":
                {
                    // CHIÊU DIỆN RỘNG NHẤT CỦA XÍCH LONG:
                    // Rồng bay vọt lên cao giữa Đài Long Uyên (1.65s vỗ cánh gồng lửa) rồi phun biển lửa thẳng xuống đất 3 đợt liên tiếp!
                    int cx = (int)Math.Round(mob.HomeX);
                    int cy = (int)Math.Round(mob.HomeY);
                    int waves = Math.Clamp(move.Count, 2, 4);
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "sky_inferno",
                        sh = "disk",
                        pj = move.ProjIdx,
                        cnt = waves,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = cx,
                        ty = cy,
                        r = (int)Math.Round(move.Radius),
                        w = move.WindMs
                    }));
                    int waveDmg = Math.Max(1, (int)Math.Round(dmg * 0.58));
                    for (int wv = 0; wv < waves; wv++)
                    {
                        EnqueueImpact(zone, new PendingImpact
                        {
                            MobId = mob.Id,
                            MobType = mob.Type,
                            TriggerAtMs = nowMs + move.WindMs + wv * 440L,
                            Kind = "disk",
                            X = cx,
                            Y = cy,
                            Radius = move.Radius,
                            Damage = waveDmg
                        });
                    }
                    long fullDur = move.WindMs + (waves - 1) * 440L + 900L;
                    mob.LastHitAtMs = nowMs + fullDur - 300;
                    mob.State = "idle";
                    lockAfterSkill(fullDur);
                    break;
                }

                default:
                {
                    // `ring_blast` (vòng nhẫn đỏ có TÂM XANH AN TOÀN!)
                    int cx = move.AtTarget ? chase.X : ox;
                    int cy = move.AtTarget ? chase.Y : oy;
                    zone.ZoneHandler.Broadcast(Service.Act(new
                    {
                        id = mob.Id,
                        k = "mob_skill",
                        t = mob.Type,
                        sk = move.Key,
                        mk = "ring_blast",
                        sh = move.InnerRadius > 0 ? "ring" : "disk",
                        pj = move.ProjIdx,
                        lbl = move.Label,
                        hint = move.Hint,
                        x = ox,
                        y = oy,
                        tx = cx,
                        ty = cy,
                        r = (int)Math.Round(move.Radius),
                        ir = (int)Math.Round(move.InnerRadius),
                        w = move.WindMs
                    }));
                    EnqueueImpact(zone, new PendingImpact
                    {
                        MobId = mob.Id,
                        MobType = mob.Type,
                        TriggerAtMs = nowMs + move.WindMs,
                        Kind = move.InnerRadius > 0 ? "ring" : "disk",
                        X = cx,
                        Y = cy,
                        Radius = move.Radius,
                        InnerRadius = move.InnerRadius,
                        Damage = dmg
                    });
                    mob.LastHitAtMs = nowMs + move.WindMs + 250;
                    lockAfterSkill(move.WindMs + 1000);
                    break;
                }
            }
        }

        public static bool CanAgileHop(string type)
        {
            if (string.IsNullOrEmpty(type)) return false;
            string low = type.ToLowerInvariant();
            // Tuyệt đối KHÔNG nhảy vọt cho quái dạng người, cây cắm rễ, tượng đá, rùa, cua, rắn, trụ!
            if (low.Contains("tieu_su") || low.Contains("kiep_tac") || low.Contains("son_tac") ||
                low.Contains("ta_tu") || low.Contains("ta_ve") || low.Contains("hsg_") ||
                low.Contains("hoang_cuu") || low.Contains("toc_truong") || low.Contains("chap_phap") ||
                low.Contains("tieu_phu") || low.Contains("nong_phu") || low.Contains("duoc_nong") ||
                low.Contains("thu_sinh") || low.Contains("phu_khuan") || low.Contains("thuong_nhan") ||
                low.Contains("tieu_ve") || low.Contains("thu_ve") || low.Contains("ve_nhan") || low.Contains("hu_anh") ||
                low.Contains("yl_xa_") || low.Contains("yl_hau_") || low.Contains("yl_nhim_") ||
                low.Contains("yl_tuan_ve") || low.Contains("yl_ho_ve") ||
                low.Contains("doc_dang") || low.Contains("thach_") || low.Contains("khoi_loi") ||
                low.Contains("thi_khoi") || low.Contains("mang") || low.Contains("_xa") ||
                low.Contains("giai") || low.Contains("tru") || low.Contains("bia") ||
                low.Contains("hom") || low.Contains("dinh") || low.Contains("quy_phien"))
                return false;
            return true;
        }

        private static bool IsHumanoidType(string low)
        {
            return low.Contains("tieu_su") || low.Contains("kiep_tac") || low.Contains("son_tac") ||
                   low.Contains("ta_tu") || low.Contains("ta_ve") || low.Contains("hsg_") ||
                   low.Contains("hoang_cuu") || low.Contains("toc_truong") || low.Contains("chap_phap") ||
                   low.Contains("tieu_phu") || low.Contains("nong_phu") || low.Contains("duoc_nong") ||
                   low.Contains("thu_sinh") || low.Contains("phu_khuan") ||
                   low.Contains("tieu_ve") || low.Contains("thu_ve") || low.Contains("ve_nhan") || low.Contains("hu_anh") ||
                   low.Contains("yl_xa_") || low.Contains("yl_hau_") || low.Contains("yl_nhim_") ||
                   low.Contains("yl_tuan_ve") || low.Contains("yl_ho_ve") ||
                   low.Contains("khoi_loi") || low.Contains("thi_khoi");
        }

        public static void OnBasicAttackStrike(Zone zone, MonsterMap mob, CharModel chase)
        {
            if (zone == null || mob == null || chase == null) return;
            bool isBoss = IsTrueBoss(mob.Type);
            int variants = isBoss ? 3 : 2;
            if (Profiles.TryGetValue(mob.Type ?? "", out var prof) && prof.AtkVariants > 1)
                variants = prof.AtkVariants;
            mob.AtkVariant = (mob.AtkVariant + 1) % Math.Max(1, variants);

            // Dáng đánh tự nhiên đúng chủng loại: nhân hình & Boss đứng vững ra đòn uy lực (KHÔNG xoay tròn, KHÔNG nhảy vớ vẩn khi đánh thường!)
            string low = (mob.Type ?? "").ToLowerInvariant();
            string[] pool;
            if (IsHumanoidType(low))
                pool = new[] { "slash", "cross_slash", "overhead_cleave", "step_thrust" };
            else if (isBoss)
                pool = new[] { "slash", "cross_slash", "heavy_slam" };
            else if (low.Contains("doc_dang"))
                pool = new[] { "slash", "coil_dart", "heavy_slam" };
            else if (low.Contains("hac") || low.Contains("ung") || low.Contains("dieu") || low.Contains("long"))
                pool = new[] { "dive_swoop", "slash", "flurry_rush" };
            else if (low.Contains("xa") || low.Contains("mang") || low.Contains("sau"))
                pool = new[] { "coil_dart", "slash", "flurry_rush" };
            else if (low.Contains("thach") || low.Contains("nguu") || low.Contains("lon"))
                pool = new[] { "heavy_slam", "slash", "flurry_rush" };
            else
                pool = new[] { "slash", "heavy_slam", "flurry_rush" };

            int idx = ServerUtils.RandomNumber(0, pool.Length);
            if (idx == mob.LastPoseIdx) idx = (idx + 1) % pool.Length;
            mob.LastPoseIdx = idx;

            zone.ZoneHandler.Broadcast(Service.Act(new
            {
                id = mob.Id,
                k = "mob_skill",
                t = mob.Type,
                sk = "basic_strike",
                pose = pool[idx],
                av = mob.AtkVariant,
                x = (int)Math.Round(mob.X),
                y = (int)Math.Round(mob.Y),
                tx = chase.X,
                ty = chase.Y,
                tuid = chase.Uid,
                r = isBoss ? 72 : 34,
                w = 0
            }));
        }

        public static void OnMobChaseHop(Zone zone, MonsterMap mob, double x0, double y0, double x1, double y1)
        {
            if (zone == null || mob == null) return;
            zone.ZoneHandler.Broadcast(Service.Act(new
            {
                id = mob.Id,
                k = "mob_skill",
                t = mob.Type,
                sk = "mob_hop",
                pose = "hop",
                x = (int)Math.Round(x0),
                y = (int)Math.Round(y0),
                tx = (int)Math.Round(x1),
                ty = (int)Math.Round(y1),
                w = 380
            }));
        }

        private static void FireMeteorWave(Zone zone, MonsterMap mob, CharModel[] players, BossProfile prof, int baseDmg, long nowMs, bool isWeb)
        {
            var pts = BuildTargetPoints(players, players.FirstOrDefault(p => !p.Downed), 3, isWeb ? 60 : 90);
            if (pts.Count == 0) return;
            int wind = isWeb ? 1650 : prof.LuuTinhWindMs;
            double rad = isWeb ? 84 : prof.LuuTinhRadius;

            zone.ZoneHandler.Broadcast(Service.Act(new
            {
                id = mob.Id,
                k = "long_luu_tinh",
                kieu = isWeb ? "to_nhen" : prof.LuuTinhKieu,
                mau = isWeb ? "ngoc" : prof.LuuTinhMau,
                pts = pts.Select(p => new { x = p.x, y = p.y }).ToArray(),
                w = wind,
                r = (int)Math.Round(rad),
                tu = new { x = (int)Math.Round(mob.X), y = (int)Math.Round(mob.Y) }
            }));

            EnqueueImpact(zone, new PendingImpact
            {
                MobId = mob.Id,
                MobType = mob.Type,
                TriggerAtMs = nowMs + wind,
                Kind = "points",
                Points = pts,
                Radius = rad,
                Damage = Math.Max(1, (int)Math.Round(baseDmg * prof.LuuTinhDmgMul))
            });
        }

        private static void ResolveBossTacticsImpact(Zone zone, MonsterMap mob, CharModel[] players, int baseDmg)
        {
            string mtype = (mob.Type ?? "").ToLowerInvariant();
            int dmg = Math.Max(1, (int)Math.Round(baseDmg * 1.65));

            if (mtype == "xich_mang_vuong" && mob.CtMove == 1)
            {
                double rad = mob.CtAngleMrad / 1000.0;
                DealIsoLineDamage(players, mob.CtX, mob.CtY, rad, 260, 32, dmg, mob.Id);
                zone.ZoneHandler.Broadcast(Service.Act(new { id = mob.Id, k = "mob_skill", t = mob.Type, sk = "boss_nhen_nanh_doc", mk = "dash_bite", sh = "line", pj = 3, x = mob.CtX, y = mob.CtY, tx = (int)Math.Round(mob.CtX + Math.Cos(rad) * 200), ty = (int)Math.Round(mob.CtY + Math.Sin(rad) * 100), ang = mob.CtAngleMrad, r = 240, w = 0 }));
            }
            else if ((mtype == "thach_mach_vuong" || mtype == "u_minh_cu_mang") && mob.CtMove == 2)
            {
                double inner = mtype == "thach_mach_vuong" ? 64.0 : 68.0;
                double outer = mtype == "thach_mach_vuong" ? 154.0 : 160.0;
                DealIsoRingDamage(players, mob.CtX, mob.CtY, inner, outer, dmg, mob.Id);
                string sk = mtype == "thach_mach_vuong" ? "boss_linh_ho_son_liet" : "boss_loi_thu_loi_vong";
                zone.ZoneHandler.Broadcast(Service.Act(new { id = mob.Id, k = "mob_skill", t = mob.Type, sk = sk, mk = "ring_blast", sh = "ring", x = mob.CtX, y = mob.CtY, tx = mob.CtX, ty = mob.CtY, r = (int)outer, ir = (int)inner, w = 0 }));
            }
            else
            {
                double rad = mtype == "thach_mach_vuong" ? 96.0 : 72.0;
                DealIsoDiskDamage(players, mob.CtX, mob.CtY, rad, dmg, mob.Id);
                string sk = mtype == "thach_mach_vuong" ? "boss_linh_ho_son_liet" : mtype == "u_minh_cu_mang" ? "boss_ma_bao_mong_tu" : "boss_nhen_nanh_doc";
                zone.ZoneHandler.Broadcast(Service.Act(new { id = mob.Id, k = "mob_skill", t = mob.Type, sk = sk, mk = "ring_blast", sh = "disk", x = mob.CtX, y = mob.CtY, tx = mob.CtX, ty = mob.CtY, r = (int)rad, w = 0 }));
            }
        }

        private static List<(int x, int y)> BuildTargetPoints(CharModel[] players, CharModel primary, int count, int spread)
        {
            var pts = new List<(int x, int y)>();
            var alive = players.Where(p => !p.Downed).ToList();
            if (primary != null && !primary.Downed)
                pts.Add((primary.X, primary.Y));
            foreach (var p in alive)
            {
                if (pts.Count >= count) break;
                if (primary != null && p.Uid == primary.Uid) continue;
                pts.Add((p.X, p.Y));
            }
            if (pts.Count == 0) return pts;
            var anchor = pts[0];
            while (pts.Count < count)
            {
                double ang = ServerUtils.RandomDouble() * Math.PI * 2;
                double r = 36 + ServerUtils.RandomDouble() * spread;
                pts.Add((anchor.x + (int)Math.Round(Math.Cos(ang) * r), anchor.y + (int)Math.Round(Math.Sin(ang) * r * 0.55)));
            }
            return pts;
        }

        private static void DealIsoDiskDamage(CharModel[] players, double cx, double cy, double radius, int dmg, string attackerId)
        {
            double r2 = radius * radius;
            foreach (var p in players)
            {
                if (p.Downed) continue;
                double dx = p.X - cx;
                double dy = (p.Y - cy) * 2.0;
                if (dx * dx + dy * dy <= r2)
                    p.CharacterHandler.TakeDamage(dmg, attackerId);
            }
        }

        private static void DealIsoRingDamage(CharModel[] players, double cx, double cy, double innerRadius, double outerRadius, int dmg, string attackerId)
        {
            double in2 = innerRadius * innerRadius;
            double out2 = outerRadius * outerRadius;
            foreach (var p in players)
            {
                if (p.Downed) continue;
                double dx = p.X - cx;
                double dy = (p.Y - cy) * 2.0;
                double d2 = dx * dx + dy * dy;
                if (d2 <= out2 && d2 > in2)
                    p.CharacterHandler.TakeDamage(dmg, attackerId);
            }
        }

        private static void DealIsoLineDamage(CharModel[] players, double cx, double cy, double angleRad, double length, double halfWidth, int dmg, string attackerId)
        {
            double ca = Math.Cos(angleRad);
            double sa = Math.Sin(angleRad);
            foreach (var p in players)
            {
                if (p.Downed) continue;
                double dx = p.X - cx;
                double dy = (p.Y - cy) * 2.0;
                double along = dx * ca + dy * sa;
                double perp = Math.Abs(-dx * sa + dy * ca);
                if (along >= -14 && along <= length && perp <= halfWidth)
                    p.CharacterHandler.TakeDamage(dmg, attackerId);
            }
        }

        private static double DistSq(double x1, double y1, double x2, double y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return dx * dx + dy * dy;
        }
    }
}

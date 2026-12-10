(function () {
  'use strict';

  var TWO_PI = Math.PI * 2;

  var THEMES = {
    hac_a_cau: { k: 'hoa', core: '#fff3cf', mid: '#ff491c', dark: '#360606', glow: '#ff9642', rgb: '255,73,28' },
    song_duc_ma_bao: { k: 'ma', core: '#f8eaff', mid: '#b24cff', dark: '#220636', glow: '#d892ff', rgb: '178,76,255' },
    giao_long: { k: 'bang', core: '#f2fcff', mid: '#4dc4ff', dark: '#0b2c5c', glow: '#a8e8ff', rgb: '77,196,255' },
    nhen_bach_ngoc: { k: 'ngoc', core: '#ffffff', mid: '#8ce4ff', dark: '#132842', glow: '#fff0a8', rgb: '160,236,255' },
    nhen_ngoc_con: { k: 'ngoc', core: '#edfff9', mid: '#56dfb4', dark: '#114a3b', glow: '#9efbe0', rgb: '86,223,180' },
    linh_ho_tran_son: { k: 'kim', core: '#fff8db', mid: '#f2a930', dark: '#4f2806', glow: '#ffe184', rgb: '242,169,48' },
    yl_tinh_son_ho: { k: 'kim', core: '#fff8db', mid: '#4cd98c', dark: '#1a4224', glow: '#ffe184', rgb: '242,188,62' },
    bach_ho_tuyet: { k: 'bang', core: '#f4fdff', mid: '#6cd2ff', dark: '#12385e', glow: '#bcefff', rgb: '108,210,255' },
    than_thu_xich_long: { k: 'hoa', core: '#fff4cc', mid: '#ff5d1f', dark: '#540e04', glow: '#ffb04a', rgb: '255,93,31' },
    hoang_cuu_bao: { k: 'loi', core: '#fffbe0', mid: '#ffb820', dark: '#4a2604', glow: '#ffe478', rgb: '255,184,32' },
    hsg_giao_chu: { k: 'huyet', core: '#ffe2e8', mid: '#d81e3a', dark: '#36040d', glow: '#ff667e', rgb: '216,30,58' },
    hsg_bang_thi: { k: 'bang', core: '#f0fcff', mid: '#58c9ff', dark: '#0d3158', glow: '#b0ecff', rgb: '88,201,255' },
    hsg_thiet_thu: { k: 'tho', core: '#fff0cc', mid: '#d6973c', dark: '#452b0e', glow: '#f5cc78', rgb: '214,151,60' },
    hsg_van_dien: { k: 'um', core: '#eef0ff', mid: '#8e6dff', dark: '#1e1048', glow: '#c4b0ff', rgb: '142,109,255' },
    hsg_xa_thi: { k: 'doc', core: '#efffd6', mid: '#5bd44a', dark: '#124215', glow: '#a4f57a', rgb: '91,212,74' },
    hsg_linh: { k: 'huyet', core: '#ffe6eb', mid: '#cc2946', dark: '#380914', glow: '#ff7a92', rgb: '204,41,70' },
    htd_loi_thu: { k: 'loi', core: '#f4faff', mid: '#6eb8ff', dark: '#182a68', glow: '#bedeff', rgb: '110,184,255' },
    htd_thach_ma: { k: 'ma', core: '#f4e6ff', mid: '#a855f7', dark: '#270a42', glow: '#d8a8ff', rgb: '168,85,247' },
    yl_toc_truong: { k: 'ma', core: '#fbe8ff', mid: '#b04cff', dark: '#2a0638', glow: '#d27bff', rgb: '176,76,255' },
    xich_mang_vuong: { k: 'doc', core: '#efffd6', mid: '#52d462', dark: '#124822', glow: '#a4ff9c', rgb: '82,212,98' },
    thach_mach_vuong: { k: 'tho', core: '#fff2cc', mid: '#dca03c', dark: '#4a3010', glow: '#ffe08c', rgb: '220,160,60' },
    u_minh_cu_mang: { k: 'um', core: '#e6eeff', mid: '#6c8eff', dark: '#141e4c', glow: '#adc6ff', rgb: '108,142,255' },
    xich_nhan_nguu: { k: 'hoa', core: '#ffeed0', mid: '#e84824', dark: '#4a0d08', glow: '#ff9658', rgb: '232,72,36' },
    xich_ma: { k: 'hoa', core: '#ffeed0', mid: '#e82834', dark: '#4a0a12', glow: '#ff8a58', rgb: '232,40,52' },
    ngan_mao_hong: { k: 'phong', core: '#f6fbff', mid: '#a884ff', dark: '#261c4c', glow: '#dce8ff', rgb: '168,132,255' },
    yl_hac_tien: { k: 'phong', core: '#f2ffff', mid: '#72e0ee', dark: '#184e5c', glow: '#c2f7ff', rgb: '114,224,238' },
    ll_huyet_nguyet_ung: { k: 'huyet', core: '#ffe0e8', mid: '#e03052', dark: '#450818', glow: '#ff7e96', rgb: '224,48,82' },
    ll_khoi_loi_thiet: { k: 'kim', core: '#fff4d6', mid: '#d99b38', dark: '#452b0c', glow: '#ffd98a', rgb: '217,155,56' },
    tieu_su: { k: 'kim', core: '#fff5d8', mid: '#e6a83a', dark: '#4d2c0a', glow: '#ffe092', rgb: '230,168,58' },
    kiep_tac: { k: 'huyet', core: '#ffe4ea', mid: '#d6304c', dark: '#3c0814', glow: '#ff7a90', rgb: '214,48,76' },
    doc_dang_yeu: { k: 'doc', core: '#edffd4', mid: '#63d36a', dark: '#15441c', glow: '#b4f58a', rgb: '99,211,106' },
    xich_tinh_mang: { k: 'doc', core: '#edffd4', mid: '#5cd05c', dark: '#144418', glow: '#a4f27a', rgb: '92,208,92' },
    duoc_linh_thu: { k: 'ngoc', core: '#eefff6', mid: '#62dca0', dark: '#144c34', glow: '#a8f8ce', rgb: '98,220,160' }
  };

  var DEFAULT_THEME = { k: 'chung', core: '#fff5dc', mid: '#e08b46', dark: '#3e2112', glow: '#ffd48a', rgb: '224,139,70' };

  function themeOf(type) {
    if (!type) return DEFAULT_THEME;
    if (THEMES[type]) return THEMES[type];
    var low = String(type).toLowerCase();
    if (low.indexOf('bang') >= 0 || low.indexOf('thuy') >= 0 || low.indexOf('tuyet') >= 0) return THEMES.giao_long;
    if (low.indexOf('hoa') >= 0 || low.indexOf('xich') >= 0 || low.indexOf('viem') >= 0) return THEMES.than_thu_xich_long;
    if (low.indexOf('doc') >= 0 || low.indexOf('xa') >= 0 || low.indexOf('mang') >= 0) return THEMES.doc_dang_yeu;
    if (low.indexOf('loi') >= 0) return THEMES.htd_loi_thu;
    if (low.indexOf('huyet') >= 0 || low.indexOf('ta_') >= 0 || low.indexOf('hsg_') >= 0) return THEMES.hoang_cuu_bao;
    if (low.indexOf('ma') >= 0 || low.indexOf('quy') >= 0 || low.indexOf('u_minh') >= 0) return THEMES.yl_toc_truong;
    if (low.indexOf('thach') >= 0 || low.indexOf('son') >= 0 || low.indexOf('khoi_loi') >= 0) return THEMES.thach_mach_vuong;
    if (low.indexOf('ngoc') >= 0 || low.indexOf('moc') >= 0 || low.indexOf('linh') >= 0) return THEMES.duoc_linh_thu;
    return DEFAULT_THEME;
  }

  function clamp(v, lo, hi) { return v < lo ? lo : v > hi ? hi : v; }
  function clamp01(v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
  function easeOutCubic(t) { t = clamp01(t); return 1 - (1 - t) * (1 - t) * (1 - t); }
  function safe(fn) { try { fn(); } catch (_e) {} }

  var PROJ_SHEET_PATH = 'assets/sprites/fx/boss_custom/boss_projectiles.png';
  var PROJ_CELL = 64;

  // 12 bộ sprite-sheet PIXEL-ART SẮC NÉT (512x256 = 4x2, mỗi ô 128x128 viền 1px sắc!)
  var CUSTOM_SHEETS = {
    boss_hac_cau_ham:      { path: 'assets/sprites/fx/boss_custom/boss_hac_cau_ham.png',      cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 72, life: 0.68, sfx: 'boss_bao_kich', sizeMul: 1.95 },
    boss_hac_cau_liet_hoa: { path: 'assets/sprites/fx/boss_custom/boss_hac_cau_liet_hoa.png', cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 76, life: 0.78, sfx: 'boss_nova',     sizeMul: 2.15 },
    boss_ma_bao_canh_bao:  { path: 'assets/sprites/fx/boss_custom/boss_ma_bao_canh_bao.png',  cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 68, life: 0.66, sfx: 'boss_bao_kich', sizeMul: 1.85 },
    boss_ma_bao_mong_tu:   { path: 'assets/sprites/fx/boss_custom/boss_ma_bao_mong_tu.png',   cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 68, life: 0.64, sfx: 'boss_pounce',   sizeMul: 1.90 },
    boss_giao_long_xoay:   { path: 'assets/sprites/fx/boss_custom/boss_giao_long_xoay.png',   cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 78, life: 0.76, sfx: 'boss_nova',     sizeMul: 2.05 },
    boss_giao_long_han_tru:{ path: 'assets/sprites/fx/boss_custom/boss_giao_long_han_tru.png',cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 90, life: 0.70, sfx: 'boss_pounce',   sizeMul: 1.95 },
    boss_nhen_nanh_doc:    { path: 'assets/sprites/fx/boss_custom/boss_nhen_nanh_doc.png',    cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 74, life: 0.74, sfx: 'monster_attack_chitin', sizeMul: 2.05 },
    boss_linh_ho_ho_khieu: { path: 'assets/sprites/fx/boss_custom/boss_linh_ho_ho_khieu.png', cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 66, life: 0.68, sfx: 'boss_ultimate', sizeMul: 1.85 },
    boss_linh_ho_son_liet: { path: 'assets/sprites/fx/boss_custom/boss_linh_ho_son_liet.png', cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 80, life: 0.76, sfx: 'boss_pounce',   sizeMul: 2.15 },
    boss_xich_long_hoatru: { path: 'assets/sprites/fx/boss_custom/boss_xich_long_hoatru.png', cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 94, life: 0.74, sfx: 'boss_ultimate', sizeMul: 2.00 },
    boss_huyet_sat_lien:   { path: 'assets/sprites/fx/boss_custom/boss_huyet_sat_lien.png',   cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 80, life: 0.74, sfx: 'lam_lang_ta_khi_tram', sizeMul: 2.05 },
    boss_loi_thu_loi_trao: { path: 'assets/sprites/fx/boss_custom/boss_loi_thu_loi_trao.png', cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 86, life: 0.68, sfx: 'boss_nova',     sizeMul: 1.90 },
    boss_loi_thu_loi_vong: { path: 'assets/sprites/fx/boss_custom/boss_loi_thu_loi_trao.png', cols: 4, fw: 128, fh: 128, frames: 8, ax: 64, ay: 86, life: 0.72, sfx: 'boss_nova',     sizeMul: 2.05 }
  };

  // Danh sách CHÍNH XÁC 18 Boss chiến đấu thực thụ (không gắn Hào Quang / VFX Boss lên quái thường!)
  var TRUE_BOSS_IDS = {
    nhen_bach_ngoc: 1, linh_ho_tran_son: 1,
    xich_mang_vuong: 1, thach_mach_vuong: 1, u_minh_cu_mang: 1,
    giao_long: 1, than_thu_xich_long: 1,
    song_duc_ma_bao: 1, hac_a_cau: 1,
    hoang_cuu_bao: 1, yl_toc_truong: 1,
    hsg_giao_chu: 1, hsg_bang_thi: 1, hsg_van_dien: 1, hsg_thiet_thu: 1, hsg_xa_thi: 1,
    htd_thach_ma: 1, htd_loi_thu: 1
  };

  // =========================================================================
  // 0. NÂNG CẤP TRỰC TIẾP TOÀN BỘ 59 BỘ SPRITE-SHEET QUÁI THƯỜNG & BOSS + TĂNG FPS
  // =========================================================================
  var SHEET_UPGRADES = {
    linh_ho_tran_son: {"cols":4,"fw":256,"fh":184,"sprite":{"w":176,"h":126,"ax":96,"ay":118},"drawScale":1.62,"barY":138,"shadow":{"rx":56,"ry":11},"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[16,4],"attack3":[11,4],"roar":[14,2],"hurt":[20,2],"die":[20,5],"jump":[10,1],"pounce":[11,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true},
    hac_a_cau: {"cols":6,"fw":320,"fh":256,"sprite":{"w":196,"h":156,"ax":98,"ay":146},"drawScale":1.68,"barY":162,"shadow":{"rx":56,"ry":12},"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":true,"clearDeathVfx":true},
    song_duc_ma_bao: {"cols":5,"fw":512,"fh":368,"sprite":{"w":238,"h":170,"ax":122,"ay":160},"drawScale":1.72,"barY":172,"shadow":{"rx":64,"ry":13},"anims":{"idle":[0,2],"walk":[2,5],"run":[2,5],"attack":[7,3],"attack2":[10,5],"attack3":[15,5],"roar":[7,3],"hurt":[20,1],"die":[20,5],"jump":[15,2],"pounce":[7,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true},
    nhen_bach_ngoc: {"cols":4,"fw":288,"fh":224,"sprite":{"w":144,"h":112,"ax":72,"ay":76},"drawScale":1.0,"barY":66,"shadow":{"rx":50,"ry":16},"anims":{"idle":[0,2],"walk":[2,2],"run":[2,2],"attack":[4,2],"attack2":[5,1],"attack3":[4,2],"roar":[5,1],"hurt":[6,1],"die":[7,1],"jump":[5,1],"pounce":[5,1]},"attackAnims":["attack","attack2"],"clearDirs":false,"clearDeathVfx":true,"customFps":{"idle":3,"walk":6,"run":7,"attack":7,"attack2":6,"attack3":7,"roar":6,"hurt":6,"jump":6,"pounce":6}},
    hsg_xa_thi: {"cols":6,"fw":216,"fh":224,"sprite":{"w":112,"h":116,"ax":56,"ay":110},"drawScale":1.38,"barY":126,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":true,"clearDeathVfx":true},
    htd_loi_thu: {"cols":6,"fw":240,"fh":200,"sprite":{"w":144,"h":120,"ax":72,"ay":114},"drawScale":1.48,"barY":134,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true},
    hsg_giao_chu: {"cols":6,"fw":224,"fh":232,"sprite":{"w":122,"h":126,"ax":61,"ay":120},"drawScale":1.55,"barY":148,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":true,"clearDeathVfx":true},
    hsg_bang_thi: {"cols":6,"fw":216,"fh":224,"sprite":{"w":112,"h":116,"ax":56,"ay":110},"drawScale":1.38,"barY":126,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":true,"clearDeathVfx":true},
    hsg_thiet_thu: {"cols":6,"fw":216,"fh":224,"sprite":{"w":116,"h":118,"ax":58,"ay":112},"drawScale":1.42,"barY":128,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":true,"clearDeathVfx":true},
    hsg_van_dien: {"cols":6,"fw":216,"fh":224,"sprite":{"w":112,"h":116,"ax":56,"ay":110},"drawScale":1.38,"barY":126,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"attack2":[14,4],"attack3":[18,4],"roar":[22,2],"hurt":[24,2],"die":[26,5],"jump":[31,2],"pounce":[33,2]},"attackAnims":["attack","attack2","attack3"],"clearDirs":true,"clearDeathVfx":true},
    xich_mang_vuong: {"cols":6,"fw":264,"fh":240,"sprite":{"w":132,"h":120,"ax":66,"ay":114},"drawScale":1.45,"barY":130,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"jump":[15,3],"pounce":[18,3],"hurt":[21,2],"attack2":[24,4],"attack3":[28,4],"die":[32,5]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true},
    u_minh_cu_mang: {"cols":6,"fw":280,"fh":272,"sprite":{"w":140,"h":136,"ax":70,"ay":128},"drawScale":1.45,"barY":138,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"jump":[15,3],"pounce":[18,3],"hurt":[21,2],"attack2":[24,4],"attack3":[28,4],"die":[32,5]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true},
    thach_mach_vuong: {"cols":6,"fw":216,"fh":182,"sprite":{"w":108,"h":91,"ax":54,"ay":91},"drawScale":1.85,"barY":118,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"jump":[14,3],"pounce":[17,3],"hurt":[20,2],"die":[22,4],"attack2":[30,4],"attack3":[34,4]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true},
    htd_thach_ma: {"cols":6,"fw":216,"fh":182,"sprite":{"w":108,"h":91,"ax":54,"ay":91},"drawScale":1.78,"barY":118,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"jump":[14,3],"pounce":[17,3],"hurt":[20,2],"die":[22,4],"attack2":[30,4],"attack3":[34,4]},"attackAnims":["attack","attack2","attack3"],"clearDirs":false,"clearDeathVfx":true,"anhMob":"thach_giap_yeu","disableThanDa":true},
    sau_truc: {"cols":6,"fw":160,"fh":128,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    son_chuot: {"cols":6,"fw":168,"fh":92,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    duoc_linh_thu: {"cols":6,"fw":156,"fh":144,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    doc_dang_yeu: {"cols":6,"fw":176,"fh":172,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    yeu_quai_ha_pham: {"cols":6,"fw":168,"fh":120,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    xich_tinh_mang: {"cols":6,"fw":240,"fh":184,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"hurt":[15,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    pd_luu_khau: {"cols":6,"fw":220,"fh":156,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    pd_doat_dia: {"cols":6,"fw":220,"fh":156,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    pd_thu_linh: {"cols":6,"fw":140,"fh":100,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    vc_ha_giai: {"cols":6,"fw":220,"fh":156,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    vc_thuy_xa: {"cols":6,"fw":220,"fh":156,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    vc_thuy_yeu: {"cols":6,"fw":256,"fh":236,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    xuyen_son_giap: {"cols":6,"fw":168,"fh":120,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"hurt":[15,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    lu_long_tich: {"cols":6,"fw":150,"fh":88,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    thach_quy: {"cols":6,"fw":220,"fh":200,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    nhen_ngoc_con: {"cols":6,"fw":264,"fh":200,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,4],"hurt":[14,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    xich_nhan_nguu: {"cols":6,"fw":192,"fh":140,"anims":{"idle":[0,2],"run":[2,10],"attack":[12,4],"hurt":[16,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    xich_nhan_nguu_ngang: {"cols":6,"fw":192,"fh":140,"anims":{"idle":[0,2],"run":[2,10],"attack":[12,4],"hurt":[16,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    bach_ho_tuyet: {"cols":4,"fw":224,"fh":160,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"jump":[10,1],"pounce":[12,2],"hurt":[14,2],"attack2":[16,4],"die":[20,5]},"attackAnims":["attack","attack2"]},
    yl_tinh_son_ho: {"cols":4,"fw":224,"fh":160,"anims":{"idle":[0,4],"walk":[4,6],"run":[4,6],"attack":[10,4],"jump":[10,1],"pounce":[12,2],"hurt":[14,2],"attack2":[16,4],"die":[20,5]},"attackAnims":["attack","attack2"]},
    xich_ma: {"cols":6,"fw":192,"fh":140,"anims":{"idle":[0,2],"walk":[2,10],"run":[2,10],"attack":[12,4],"hurt":[16,2],"attack2":[18,4],"jump":[22,3],"pounce":[25,3],"die":[28,5]},"attackAnims":["attack","attack2"]},
    ngan_mao_hong: {"cols":5,"fw":420,"fh":260,"anims":{"idle":[0,2],"walk":[2,4],"run":[2,4],"attack":[6,3],"hurt":[9,1],"attack2":[10,4],"jump":[14,3],"pounce":[17,3],"die":[20,5]},"attackAnims":["attack","attack2"],"sprite":{"w":126,"h":78,"ax":68,"ay":75}},
    yl_hac_tien: {"cols":8,"fw":152,"fh":194,"anims":{"idle":[0,8],"run":[0,8],"attack":[8,4],"attack2":[12,4],"jump":[16,3],"pounce":[19,3],"hurt":[22,2],"die":[24,5]},"attackAnims":["attack","attack2"]},
    ll_huyet_nguyet_ung: {"cols":8,"fw":220,"fh":188,"anims":{"idle":[0,8],"run":[0,8],"attack":[8,4],"attack2":[12,4],"jump":[16,3],"pounce":[19,3],"hurt":[22,2],"die":[24,5]},"attackAnims":["attack","attack2"]},
    ll_khoi_loi_moc: {"cols":15,"fw":112,"fh":112,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"attack2":[60,4],"jump":[64,3],"pounce":[67,3],"hurt":[70,2],"die":[72,5]},"attackAnims":["attack","attack2"]},
    ll_khoi_loi_thiet: {"cols":15,"fw":112,"fh":112,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"attack2":[60,4],"jump":[64,3],"pounce":[67,3],"hurt":[70,2],"die":[72,5]},"attackAnims":["attack","attack2"]},
    ll_khoi_loi_cot: {"cols":15,"fw":112,"fh":112,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"attack2":[60,4],"jump":[64,3],"pounce":[67,3],"hurt":[70,2],"die":[72,5]},"attackAnims":["attack","attack2"]},
    yl_thi_khoi_thanh: {"cols":15,"fw":112,"fh":112,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"attack2":[60,4],"jump":[64,3],"pounce":[67,3],"hurt":[70,2],"die":[72,5]},"attackAnims":["attack","attack2"]},
    yl_thi_khoi_dong: {"cols":15,"fw":112,"fh":112,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"attack2":[60,4],"jump":[64,3],"pounce":[67,3],"hurt":[70,2],"die":[72,5]},"attackAnims":["attack","attack2"]},
    yl_thi_khoi_bach: {"cols":15,"fw":112,"fh":112,"anims":{"idle":[0,4],"run":[4,6],"attack":[10,5],"attack2":[60,4],"jump":[64,3],"pounce":[67,3],"hurt":[70,2],"die":[72,5]},"attackAnims":["attack","attack2"]}
  };

  function boostSheetFps(sh) {
    if (!sh || !sh.anims || sh._customFpsLock) return;
    sh.fps = clamp(Math.max(13, Math.round((sh.fps || 8) * 1.45)), 13, 18);
    var af = sh.animFps || (sh.animFps = {});
    af.idle = Math.max(af.idle || 0, 6);
    af.walk = Math.max(af.walk || 0, 11);
    af.run = Math.max(af.run || 0, 15);
    af.attack = Math.max(af.attack || 0, 14);
    af.attack2 = Math.max(af.attack2 || 0, 14);
    af.attack3 = Math.max(af.attack3 || 0, 14);
    af.jump = Math.max(af.jump || 0, 15);
    af.pounce = Math.max(af.pounce || 0, 15);
    af.roar = Math.max(af.roar || 0, 11);
    af.hurt = Math.max(af.hurt || 0, 12);
  }

  function applySheetUpgrade(target, spec) {
    if (!target || !spec) return;
    if (spec.anhMob) target.anhMob = spec.anhMob;
    if (spec.disableThanDa) target.thanDa = false;
    if (spec.sprite) target.sprite = { w: spec.sprite.w, h: spec.sprite.h, ax: spec.sprite.ax, ay: spec.sprite.ay };
    if (spec.shadow) target.shadow = { rx: spec.shadow.rx, ry: spec.shadow.ry };
    if (spec.drawScale) target.drawScale = spec.drawScale;
    if (spec.barY) target.barY = spec.barY;
    if (spec.clearDeathVfx) target.deathVfx = null;
    if (spec.clearDirs) {
      target.ngang = null;
      target.lung = null;
      target.hinh = null;
    }
    var sh = target.sheet || (target.sheet = {});
    delete sh.rects;
    delete sh.k;
    sh.cols = spec.cols;
    sh.fw = spec.fw;
    sh.fh = spec.fh;
    sh.anims = {};
    for (var ak in spec.anims) {
      if (Object.prototype.hasOwnProperty.call(spec.anims, ak)) sh.anims[ak] = spec.anims[ak].slice();
    }
    if (spec.attackAnims) sh.attackAnims = spec.attackAnims.slice();
    sh.actionDriven = true;
    boostSheetFps(sh);
    if (spec.customFps) {
      sh.animFps = Object.assign(sh.animFps || {}, spec.customFps);
      sh.fps = spec.customFps.run || 7;
      sh._customFpsLock = true;
    }
  }

  function upgradeEnemyDefs(NS) {
    var defs = NS && NS.ENEMY_DEFS;
    if (!defs) return;

    // 1. Ngân Mao Hống -> bản HI-RES v2 lưới chuẩn (sạch hoàn toàn, không lem đuôi + đủ attack2/jump/pounce/die!)
    if (defs.ngan_mao_hong) {
      defs.ngan_mao_hong.anhMob = 'ngan_mao_hong_v2';
      defs.ngan_mao_hong.barY = 82;
      defs.ngan_mao_hong.shadow = { rx: 38, ry: 8 };
    }

    // 2. Thần Thú Xích Long -> nâng cấp sang engine rồng thân dài UV-mapped 60 FPS (xich-long-dragon.js)
    // (không dùng spritesheet tĩnh than_thu_xich_long_v2 nữa)

    // 3. Tĩnh Sơn Hổ & Xích Ma -> sprite mới HI-RES đủ attack2/jump/pounce/die
    if (defs.yl_tinh_son_ho) {
      defs.yl_tinh_son_ho.anhMob = 'yl_tinh_son_ho';
      defs.yl_tinh_son_ho.sprite = { w: 112, h: 80, ax: 63, ay: 75 };
      defs.yl_tinh_son_ho.drawScale = 1.28;
      defs.yl_tinh_son_ho.barY = 92;
      defs.yl_tinh_son_ho.shadow = { rx: 38, ry: 8 };
    }
    if (defs.xich_ma) {
      defs.xich_ma.anhMob = 'xich_ma';
      defs.xich_ma.sprite = { w: 96, h: 70, ax: 48, ay: 68 };
      defs.xich_ma.drawScale = 1.32;
      defs.xich_ma.barY = 88;
      defs.xich_ma.shadow = { rx: 28, ry: 6 };
    }
    if (defs.xich_nhan_nguu) {
      defs.xich_nhan_nguu.sprite = { w: 112, h: 82, ax: 56, ay: 78 };
      defs.xich_nhan_nguu.barY = 86;
      defs.xich_nhan_nguu.shadow = { rx: 28, ry: 6 };
      if (defs.xich_nhan_nguu.ngang) {
        defs.xich_nhan_nguu.ngang.sprite = { w: 112, h: 82, ax: 56, ay: 78 };
      }
      if (defs.xich_nhan_nguu.lung) {
        defs.xich_nhan_nguu.lung = null;
      }
    }

    // 4. Gắn toàn bộ 15 Boss reskin mới & toàn bộ quái thường đã nâng cấp (gồm cả hướng ngang & lưng và `hinh`)!
    for (var id in defs) {
      if (!Object.prototype.hasOwnProperty.call(defs, id)) continue;
      var d = defs[id];
      if (!d) continue;
      if (SHEET_UPGRADES[id]) {
        applySheetUpgrade(d, SHEET_UPGRADES[id]);
        if (d.hinh) applySheetUpgrade(d.hinh, SHEET_UPGRADES[id]);
      }
      if (SHEET_UPGRADES[id + '_ngang']) {
        if (d.ngang) applySheetUpgrade(d.ngang, SHEET_UPGRADES[id + '_ngang']);
        if (d.hinh && d.hinh.ngang) applySheetUpgrade(d.hinh.ngang, SHEET_UPGRADES[id + '_ngang']);
      }
      if (SHEET_UPGRADES[id + '_lung']) {
        if (d.lung) applySheetUpgrade(d.lung, SHEET_UPGRADES[id + '_lung']);
        if (d.hinh && d.hinh.lung) applySheetUpgrade(d.hinh.lung, SHEET_UPGRADES[id + '_lung']);
      }
    }

    // 5. Nâng tầm vóc cho 2 Boss dạng tuSi (Hoàng Cửu Bảo, Yêu Linh Tộc Trưởng)
    var bossScaleUp = {
      hoang_cuu_bao:       { s: 1.68, by: 98 },
      yl_toc_truong:       { s: 1.58, by: 90 }
    };
    for (var bk in bossScaleUp) {
      if (defs[bk]) {
        defs[bk].drawScale = Math.max(defs[bk].drawScale || 1, bossScaleUp[bk].s);
        defs[bk].barY = Math.max(defs[bk].barY || 60, bossScaleUp[bk].by);
      }
    }

    // 7. Tăng mượt FPS hoạt ảnh cho TOÀN BỘ 113 quái thường & Boss (cả hướng dọc, ngang, lưng!)
    for (var id2 in defs) {
      if (!Object.prototype.hasOwnProperty.call(defs, id2)) continue;
      var d2 = defs[id2];
      if (!d2) continue;
      if (d2.sheet) boostSheetFps(d2.sheet);
      if (d2.ngang && d2.ngang.sheet) boostSheetFps(d2.ngang.sheet);
      if (d2.lung && d2.lung.sheet) boostSheetFps(d2.lung.sheet);
      if (d2.hinh) {
        if (d2.hinh.sheet) boostSheetFps(d2.hinh.sheet);
        if (d2.hinh.ngang && d2.hinh.ngang.sheet) boostSheetFps(d2.hinh.ngang.sheet);
        if (d2.hinh.lung && d2.hinh.lung.sheet) boostSheetFps(d2.hinh.lung.sheet);
      }
    }
  }

  window.__initMobBossVfx = function (NS) {
    if (!NS || NS.MobBossVFX) return;
    window.__ns_ = NS;

    safe(function () { upgradeEnemyDefs(NS); });
    safe(function () { if (window.__initXichLongDragon) window.__initXichLongDragon(NS); });
    safe(function () { if (window.__initHoangCuuBao) window.__initHoangCuuBao(NS); });

    function findEnemyById(id) {
      var sw = NS.SceneWorld;
      if (!sw || !sw.enemies) return null;
      for (var i = 0; i < sw.enemies.length; i++) {
        if (sw.enemies[i] && sw.enemies[i].id === id) return sw.enemies[i];
      }
      return null;
    }

    function pushVfx(obj) {
      if (!NS.VFX || !NS.VFX.list) return;
      obj.type = 'mob_fx';
      obj.max = obj.life;
      NS.VFX.list.push(obj);
    }

    function playSfx(name, x, y, gain, rate) {
      safe(function () {
        if (NS.Audio && NS.Audio.atPoint) {
          NS.Audio.atPoint(name, x, y, { gain: gain || 0.72, rate: rate || (0.93 + Math.random() * 0.14) });
        }
      });
    }

    var IMG_CACHE = {};
    function loadCustomImg(path) {
      if (!path) return null;
      var entry = IMG_CACHE[path];
      if (entry) return entry.ready ? entry.img : null;
      if (typeof Image === 'undefined') return null;
      var img = new Image();
      entry = { img: img, ready: false, failed: false };
      IMG_CACHE[path] = entry;
      img.onload = function () { entry.ready = true; };
      img.onerror = function () { entry.failed = true; };
      img.src = path + '?v=px3';
      return null;
    }

    safe(function () {
      loadCustomImg(PROJ_SHEET_PATH);
      var keys = Object.keys(CUSTOM_SHEETS);
      for (var i = 0; i < keys.length; i++) loadCustomImg(CUSTOM_SHEETS[keys[i]].path);
    });

    function snapScale(raw) {
      return clamp(Math.round(raw * 4) / 4, 0.75, 2.5);
    }

    function spawnCustomSheetAt(sk, x, y, radius, flip, customScale) {
      var s = CUSTOM_SHEETS[sk];
      if (!s) return;
      loadCustomImg(s.path);
      var sc = customScale || snapScale((radius * (s.sizeMul || 2.0)) / s.fw);
      pushVfx({ sub: 'custom_sheet', sheet: s, x: x, y: y, scale: sc, flip: !!flip, life: s.life });
    }

    function spawnFlyingProj(projIdx, x0, y0, x1, y1, life, scale, theme, onArrive) {
      loadCustomImg(PROJ_SHEET_PATH);
      pushVfx({
        sub: 'flying_proj', pj: projIdx | 0,
        x0: x0, y0: y0, x1: x1, y1: y1, x: x0, y: y0,
        scale: scale || 1.0, theme: theme, life: life, onEnd: onArrive || null
      });
    }

    function spawnDustBurst(x, y, count, color, rad) {
      var pts = [];
      for (var i = 0; i < count; i++) {
        var a = (i / count) * TWO_PI + Math.random() * 0.4;
        var spd = (rad || 28) * (0.7 + Math.random() * 0.7);
        pts.push({ vx: Math.cos(a) * spd, vy: Math.sin(a) * spd * 0.45 - 8 - Math.random() * 14, sz: 2 + (i % 2) });
      }
      pushVfx({ sub: 'dust_puff', x: x, y: y, pts: pts, col: color || '#e6dcc8', life: 0.36 });
    }

    // =========================================================================
    // 1. HÀO QUANG BOSS SẮC NÉT + CHUYỂN ĐỘNG 60 FPS ĐA DÁNG CHO MỌI QUÁI & BOSS
    // =========================================================================
    function isCombatBoss(mob) {
      if (!mob || !mob.type) return false;
      var def = mob.def;
      if (def && (def.tieuXa || def.tamLo || def.giaoLong)) return false;
      return !!TRUE_BOSS_IDS[mob.type];
    }

    function drawBossSovereignAura(ctx, mob, nowSec) {
      var th = themeOf(mob.type);
      var def = mob.def || {};
      var sc = def.drawScale || 1;
      var rad = clamp(((def.sprite && def.sprite.w ? def.sprite.w * 0.42 : 34) * sc), 28, 72);
      var pulse = 0.75 + 0.25 * Math.sin(nowSec * 3.8);

      ctx.save();
      // 1. Vòng trận Boss xoay chậm dưới chân (elip 2:1 cực gọn, sắc nét!)
      ctx.globalAlpha = 0.42 * pulse;
      ctx.strokeStyle = th.mid;
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.ellipse(0, 0, rad, rad * 0.44, 0, 0, TWO_PI);
      ctx.stroke();

      ctx.globalAlpha = 0.55 * pulse;
      ctx.strokeStyle = th.glow;
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.ellipse(0, 0, rad * 0.82, rad * 0.36, 0, 0, TWO_PI);
      ctx.stroke();

      // 6 điểm phù văn xoay quanh vòng chân Boss
      var rot = nowSec * 1.1;
      ctx.fillStyle = th.core;
      ctx.globalAlpha = 0.85 * pulse;
      for (var i = 0; i < 6; i++) {
        var a = rot + (i / 6) * TWO_PI;
        var rx = Math.round(Math.cos(a) * rad * 0.91);
        var ry = Math.round(Math.sin(a) * rad * 0.40);
        ctx.fillRect(rx - 1, ry - 1, 3, 3);
      }

      // 6 hạt linh khí bốc nhẹ quanh thân Boss (2x2 / 3x3 pixel vuông sắc nét)
      for (var j = 0; j < 6; j++) {
        var prog = (nowSec * 0.55 + j * 0.167) % 1;
        var ang = j * 1.15 + prog * 1.8;
        var mx = Math.round(Math.cos(ang) * rad * (0.65 - 0.15 * prog));
        var my = Math.round(-6 - prog * (rad * 1.25));
        ctx.globalAlpha = Math.sin(prog * Math.PI) * 0.82;
        ctx.fillStyle = j % 2 === 0 ? th.core : th.mid;
        var sz = j % 2 === 0 ? 3 : 2;
        ctx.fillRect(mx, my, sz, sz);
      }
      ctx.restore();
    }

    function applyBodyMotion(ctx, mob, nowSec) {
      if (!mob || mob.dead) return;
      var def = mob.def || {};
      if (def.giaoLong || def.tieuXa || def.tamLo) return;

      // Vẽ Hào Quang Boss Vương ngay dưới chân Boss trước khi biến hình thân!
      if (isCombatBoss(mob)) drawBossSovereignAura(ctx, mob, nowSec);

      var seed = (mob.homeX || 0) * 0.07 + (mob.homeY || 0) * 0.11;
      var isBoss = isCombatBoss(mob);
      var sx = 1, sy = 1, ox = 0, oy = 0, rot = 0;

      // 1. Nhịp thở đứng yên / chạy 60 FPS cực mượt (giảm cảm giác khựng giữa các frame ảnh!)
      if (mob.state === 'idle' || !mob.state) {
        var br = Math.sin(nowSec * (isBoss ? 2.6 : 3.6) + seed);
        sy = 1 + (isBoss ? 0.026 : 0.036) * br;
        sx = 1 - (isBoss ? 0.015 : 0.022) * br;
        var cycle = (nowSec + seed) % 4.2;
        if (cycle < 0.28) {
          var perk = Math.sin((cycle / 0.28) * Math.PI);
          oy -= (isBoss ? 2.2 : 3.2) * perk;
          rot += 0.035 * perk;
        }
      } else if (mob.state === 'chase' || mob.state === 'wander' || mob.state === 'return') {
        var runSpd = mob.state === 'chase' ? 14.5 : 8.5;
        var stride = Math.sin(nowSec * runSpd + seed);
        oy -= Math.abs(stride) * (isBoss ? 2.6 : 3.4);
        rot += stride * (mob.state === 'chase' ? 0.055 : 0.030);
        sx = 1 + 0.028 * Math.abs(stride);
        sy = 1 - 0.024 * Math.abs(stride);

        // Thỉnh thoảng bắn nhẹ 1 hạt bụi chân khi đang đuổi nhanh
        if (mob.state === 'chase' && (!mob._dustAt || nowSec - mob._dustAt > 0.34)) {
          mob._dustAt = nowSec;
          if (NS.VFX && NS.VFX.spawnDust) NS.VFX.spawnDust(mob.x, mob.y, 1);
        }
      }

      if (mob.attackState === 'telegraph') {
        var tp = 0.5 + 0.5 * Math.sin(nowSec * 30);
        ox -= isBoss ? 5.5 : 4.2;
        rot -= 0.095;
        sx *= 0.94 + 0.04 * tp;
        sy *= 1.06 + 0.03 * tp;
      }

      // 2. Bật nhảy bước ngắn gọn CHỈ cho quái thú thường nhỏ nhanh nhẹn (TUYỆT ĐỐI không bật nhảy trên Boss / người / cây!)
      var mtypeStr = String(mob.type || '');
      var isHumanoid = !!(def.human || def.tuSi || mtypeStr.indexOf('hsg_') === 0 || mtypeStr.indexOf('khoi_loi') >= 0 || mtypeStr.indexOf('thi_khoi') >= 0);
      var isRooted = mtypeStr === 'doc_dang_yeu';

      if (mob._hopUntil && nowSec < mob._hopUntil && !isBoss && !isHumanoid && !isRooted) {
        var hu0 = 1 - clamp01((mob._hopUntil - nowSec) / (mob._hopDur || 0.34));
        var hArc = Math.sin(hu0 * Math.PI);
        oy -= 10 * hArc;
        rot += (hu0 < 0.5 ? -0.07 : 0.06) * hArc;
        sx *= 1 + (hu0 < 0.2 || hu0 > 0.85 ? 0.06 : -0.04);
        sy *= 1 + (hu0 < 0.2 || hu0 > 0.85 ? -0.05 : 0.06);
      }

      // 3. Dáng tấn công tự nhiên theo chủng loại (TUYỆT ĐỐI không xoay tròn lộn ngược người 360°!)
      if (mob._poseUntil && nowSec < mob._poseUntil) {
        var pu = 1 - clamp01((mob._poseUntil - nowSec) / (mob._poseDur || 0.34));
        var pArc = Math.sin(pu * Math.PI);
        var pose = mob._poseKind || 'slash';

        if (isHumanoid) {
          // Dáng võ học đứng vững cho nhân hình (Kiếp Tặc, Tiêu Sư, Sơn Tặc, Tà Tu, Hoàng Cửu Bảo, Hắc Sát...)
          if (pose === 'cross_slash' || pose === 'spin_rush' || pose === 'flurry_rush') {
            var twin = Math.sin(pu * TWO_PI);
            ox += (isBoss ? 11 : 8) * pArc;
            oy -= (isBoss ? 4 : 2.5) * pArc;
            rot += 0.10 * twin;
            sx *= 1 + 0.07 * pArc;
          } else if (pose === 'overhead_cleave' || pose === 'heavy_slam') {
            if (pu < 0.42) {
              var hu1 = pu / 0.42;
              oy -= (isBoss ? 6 : 4) * hu1;
              ox -= 3 * hu1;
              rot -= 0.09 * hu1;
            } else {
              var hu2 = (pu - 0.42) / 0.58;
              var hSlam = Math.sin(hu2 * Math.PI);
              ox += (isBoss ? 11 : 8) * hSlam;
              rot += 0.12 * hSlam;
              sx *= 1 + 0.08 * hSlam;
              sy *= 1 - 0.06 * hSlam;
            }
          } else if (pose === 'step_thrust' || pose === 'leap_strike') {
            ox += (isBoss ? 13 : 10) * pArc;
            oy -= (isBoss ? 5 : 3) * pArc;
            rot += 0.10 * pArc;
            sx *= 1 + 0.09 * pArc;
          } else {
            ox += (isBoss ? 10 : 8) * pArc;
            oy -= (isBoss ? 3 : 2) * pArc;
            rot += 0.09 * pArc;
            sx *= 1 + 0.06 * pArc;
          }
        } else if (pose === 'leap_strike') {
          // Yêu thú bật vồ ngắn gọn (không nhảy quá cao!)
          oy -= (isRooted ? 0 : (isBoss ? 15 : 10)) * pArc;
          ox += (isBoss ? 12 : 8) * Math.sin(Math.min(1, pu * 1.25) * Math.PI);
          rot += (pu < 0.45 ? -0.12 : 0.14) * pArc;
          sx *= 1 + 0.09 * pArc;
          sy *= 1 - 0.06 * pArc;
        } else if (pose === 'heavy_slam' || pose === 'overhead_cleave') {
          if (pu < 0.45) {
            var u1 = pu / 0.45;
            oy -= (isRooted ? 0 : (isBoss ? 10 : 7)) * u1;
            ox -= 4 * u1;
            rot -= 0.14 * u1;
            sy *= 1 + 0.10 * u1;
          } else {
            var u2 = (pu - 0.45) / 0.55;
            var slam = Math.sin(u2 * Math.PI);
            ox += (isBoss ? 11 : 8) * slam;
            oy += 2.5 * slam;
            rot += 0.13 * slam;
            sx *= 1 + 0.12 * slam;
            sy *= 1 - 0.10 * slam;
          }
        } else if (pose === 'flurry_rush' || pose === 'cross_slash' || pose === 'spin_rush') {
          // Cào/chém liên kích 2 nhịp cực nhanh (KHÔNG lộn 360°!)
          var snap = Math.sin(pu * TWO_PI);
          oy -= (isRooted ? 0 : (isBoss ? 6 : 4)) * pArc;
          ox += (isBoss ? 11 : 8) * pArc;
          rot += 0.13 * snap;
          sx *= 1 + 0.08 * pArc;
        } else if (pose === 'dive_swoop') {
          if (pu < 0.4) {
            var du1 = pu / 0.4;
            oy -= (isBoss ? 18 : 12) * du1;
            ox -= 5 * du1;
            rot -= 0.15 * du1;
          } else {
            var du2 = (pu - 0.4) / 0.6;
            oy -= (isBoss ? 18 : 12) * (1 - du2);
            ox += (isBoss ? 13 : 9) * Math.sin(du2 * Math.PI);
            rot += 0.18 * Math.sin(du2 * Math.PI);
          }
        } else if (pose === 'coil_dart') {
          if (pu < 0.35) {
            var cu1 = pu / 0.35;
            sx *= 1 - 0.20 * cu1;
            sy *= 1 + 0.14 * cu1;
            ox -= 5 * cu1;
          } else {
            var cu2 = (pu - 0.35) / 0.65;
            var dart = Math.sin(cu2 * Math.PI);
            sx *= 1 + 0.22 * dart;
            sy *= 1 - 0.12 * dart;
            ox += (isBoss ? 13 : 9) * dart;
          }
        } else {
          ox += (isBoss ? 10 : 8) * pArc;
          oy -= (isRooted ? 0 : (isBoss ? 3 : 2)) * pArc;
          rot += 0.11 * pArc;
          sx *= 1 + 0.07 * pArc;
        }
      }

      // 4. Các hoạt ảnh thân Boss riêng cho 8 cơ chế kỹ năng lớn
      if (mob._jumpUntil && nowSec < mob._jumpUntil) {
        var ju = 1 - clamp01((mob._jumpUntil - nowSec) / (mob._jumpDur || 1.0));
        var arc = Math.sin(ju * Math.PI);
        oy -= 58 * arc;
        sx *= 1 - 0.08 * arc;
        sy *= 1 + 0.12 * arc;
      }

      if (mob._dashWindUntil && nowSec < mob._dashWindUntil) {
        var dwu = 1 - clamp01((mob._dashWindUntil - nowSec) / (mob._dashWindDur || 1.0));
        ox -= 12 * dwu + Math.sin(nowSec * 55) * 1.8;
        sx *= 1 + 0.14 * dwu;
        sy *= 1 - 0.12 * dwu;
        rot -= 0.10 * dwu;
      }

      if (mob._vanishUntil && nowSec < mob._vanishUntil) {
        var vu = 1 - clamp01((mob._vanishUntil - nowSec) / (mob._vanishDur || 0.95));
        ctx.globalAlpha = Math.max(0.14, 1 - vu * 0.86);
        ox += Math.sin(nowSec * 45) * 2.5;
      }

      if (mob._hoverUntil && nowSec < mob._hoverUntil) {
        var hvu = 1 - clamp01((mob._hoverUntil - nowSec) / (mob._hoverDur || 1.0));
        var hPeak = Math.sin(hvu * Math.PI);
        oy -= 18 * hPeak;
        sx *= 1 + 0.07 * hPeak;
        sy *= 1 + 0.08 * hPeak;
      }

      if (mob.giatNow > 0.01) {
        rot -= 0.13 * mob.giatNow;
        sx *= 1 - 0.07 * mob.giatNow;
      }

      if (ox || oy) ctx.translate(ox, oy);
      if (rot) ctx.rotate(rot);
      if (sx !== 1 || sy !== 1) ctx.scale(sx, sy);
    }

    // =========================================================================
    // 2. HOẠT ẢNH CHẾT ĐA FRAME & 4 GIAI ĐOẠN CHO TOÀN BỘ 113 QUÁI & BOSS
    // =========================================================================
    function extractFrameRect(img, sp, sh, frameIdx) {
      var sw = img.naturalWidth || img.width;
      var shh = img.naturalHeight || img.height;
      var sx = 0, sy = 0, dx = -sp.ax, dy = -sp.ay, dw = sp.w, dh = sp.h;
      if (sh) {
        if (sh.rects && sh.rects[frameIdx]) {
          var rr = sh.rects[frameIdx];
          var k = sh.k || 0.5;
          sx = rr[0]; sy = rr[1]; sw = rr[2]; shh = rr[3];
          dx = rr[4] * k; dy = rr[5] * k; dw = rr[2] * k; dh = rr[3] * k;
        } else if (sh.cols && sh.fw && sh.fh) {
          sx = (frameIdx % sh.cols) * sh.fw;
          sy = (sh.sourceY || 0) + Math.floor(frameIdx / sh.cols) * sh.fh;
          sw = sh.fw; shh = sh.fh;
        }
      }
      return { sx: sx, sy: sy, sw: sw, sh: shh, dx: dx, dy: dy, dw: dw, dh: dh };
    }

    function captureMobDeathData(mob) {
      var def = mob && mob.def;
      if (!def || def.giaoLong) return null;

      // 1. Hỗ trợ cả Quái / Boss dạng Nhân Hình (`human` / `tuSi` như Hoàng Cửu Bảo, Tộc Trưởng, Sơn Tặc, Tà Tu, Tiêu Sư!)
      if (def.human || def.tuSi) {
        var hSheet = mob.sheet;
        if (!hSheet && NS.SpriteFactory && NS.SpriteFactory.get) {
          safe(function () { hSheet = NS.SpriteFactory.get(def.tuSi || def.human); });
        }
        if (hSheet && (hSheet.width || hSheet.naturalWidth)) {
          var spH = def.sprite || { w: 32, h: 64, ax: 16, ay: 62 };
          var cellW = Math.min(spH.w, hSheet.width || spH.w);
          var cellH = Math.min(spH.h, hSheet.height || spH.h);
          var fr = { sx: 0, sy: 0, sw: cellW, sh: cellH, dx: -spH.ax, dy: -spH.ay, dw: spH.w, dh: spH.h };
          return { img: hSheet, scale: def.drawScale || 1, dieFrames: null, hurtFrame: fr, idleFrame: fr };
        }
        return null;
      }

      // 2. Quái / Boss sprite-sheet chuẩn (kể cả `hinh` của Hắc Sát Giáo Chủ / Tứ Huyết Thị & biến dị!)
      var sp = (def.hinh && def.hinh.sprite) || def.sprite || { w: 48, h: 48, ax: 24, ay: 46 };
      var sh = (def.hinh && def.hinh.sheet) || def.sheet;
      var key = (mob.bienDi && def.bienDi && def.bienDi.anhMob) || def.anhMob || mob.type;
      var img = NS.Assets && NS.Assets.mob ? NS.Assets.mob(key) : null;
      if (!img || !(img.width || img.naturalWidth)) return null;

      var anims = (sh && sh.anims) || {};
      var dieFrames = null;
      if (anims.die && anims.die[1] > 1) {
        dieFrames = [];
        for (var i = 0; i < anims.die[1]; i++) {
          dieFrames.push(extractFrameRect(img, sp, sh, anims.die[0] + i));
        }
      }
      var hurtIdx = anims.hurt ? anims.hurt[0] : (anims.idle ? anims.idle[0] : 0);
      var idleIdx = anims.die ? anims.die[0] : (anims.idle ? anims.idle[0] : 0);
      return {
        img: img,
        scale: def.drawScale || 1,
        dieFrames: dieFrames,
        hurtFrame: extractFrameRect(img, sp, sh, hurtIdx),
        idleFrame: extractFrameRect(img, sp, sh, idleIdx)
      };
    }

    function onKill(mob) {
      if (!mob) return;
      var def = mob.def || {};
      var isBoss = isCombatBoss(mob);
      var theme = themeOf(mob.type);
      var hasNativeDie = !!def.deathVfx;
      var deathData = hasNativeDie ? null : captureMobDeathData(mob);

      var pCount = isBoss ? 36 : 18;
      var parts = [];
      for (var i = 0; i < pCount; i++) {
        var ang = (i / pCount) * TWO_PI + (Math.random() - 0.5) * 0.45;
        var spd = (isBoss ? 42 : 24) + Math.random() * (isBoss ? 86 : 46);
        parts.push({
          x: (Math.random() - 0.5) * (isBoss ? 38 : 16),
          y: -8 - Math.random() * (isBoss ? 48 : 22),
          vx: Math.cos(ang) * spd,
          vy: Math.sin(ang) * spd * 0.55 - (28 + Math.random() * 52),
          sz: (isBoss ? 3 : 2),
          col: i % 3 === 0 ? theme.core : (i % 3 === 1 ? theme.mid : theme.glow)
        });
      }
      var wisps = [];
      var wCount = isBoss ? 12 : 5;
      for (var j = 0; j < wCount; j++) {
        wisps.push({
          ox: (Math.random() - 0.5) * (isBoss ? 54 : 22),
          oy: -6 - Math.random() * (isBoss ? 32 : 14),
          vy: -(34 + Math.random() * 38),
          amp: 6 + Math.random() * 10,
          freq: 3 + Math.random() * 3,
          ph: Math.random() * TWO_PI
        });
      }

      pushVfx({
        sub: 'mob_death',
        x: mob.x,
        y: mob.y,
        dir: mob.dir < 0 ? -1 : 1,
        isBoss: isBoss,
        theme: theme,
        data: deathData,
        slammed: false,
        parts: parts,
        wisps: wisps,
        rad: isBoss ? Math.max(60, (def.sprite && def.sprite.w ? def.sprite.w * 0.56 * (def.drawScale || 1) : 64)) : 26,
        life: isBoss ? 1.85 : 1.18
      });

      if (isBoss) {
        safe(function () {
          if (NS.VFX && NS.VFX.spawnPillar) NS.VFX.spawnPillar(mob.x, mob.y, 1.35);
          if (NS.VFX && NS.VFX.spawnRing) {
            NS.VFX.spawnRing(mob.x, mob.y, theme.mid, 120, 0.72);
            NS.VFX.spawnRing(mob.x, mob.y, theme.core, 70, 0.48);
          }
          if (NS.Camera && NS.Camera.shake) NS.Camera.shake(4.8, 0.38);
        });
      }
    }

    // =========================================================================
    // 3. ĐIỀU PHỐI KỸ NĂNG BOSS + ĐA DÁNG TẤN CÔNG & BAY NHẢY QUÁI THƯỜNG
    // =========================================================================
    function onSkill(pkt) {
      if (!pkt) return;
      var mob = findEnemyById(pkt.id);
      var nowSec = (NS.Game && NS.Game.time) || (Date.now() / 1000);
      var sk = pkt.sk || 'basic_strike';
      var mk = pkt.mk || 'ring_blast';
      var mobType = pkt.t || (mob && mob.type);
      var theme = themeOf(mobType);
      var ox = +pkt.x || (mob ? mob.x : 0);
      var oy = +pkt.y || (mob ? mob.y : 0);
      var tx = +pkt.tx || ox;
      var ty = +pkt.ty || oy;
      var r = Math.max(36, +pkt.r || 120);
      var ir = Math.max(0, +pkt.ir || 0);
      var hw = Math.max(16, +pkt.hw || 32);
      var pj = (pkt.pj | 0);
      var cnt = Math.max(3, +pkt.cnt || 5);
      var sh = pkt.sh || (ir > 0 ? 'ring' : 'disk');
      var angRad = isFinite(+pkt.ang) ? (+pkt.ang / 1000.0) : Math.atan2((ty - oy) * 2.0, tx - ox);
      var wind = Math.max(0, (+pkt.w || 0) / 1000);
      var lbl = pkt.lbl || '';
      var hint = pkt.hint || '';

      // Đồng bộ trực tiếp hoạt ảnh 12-frame cho Thần Thú · Xích Long (bay phun lửa, quét lửa 90°, chồm đập cánh!)
      if (mob && (mobType === 'than_thu_xich_long' || (mob.def && mob.def.giaoLong && mob.def.giaoLong.xichLong))) {
        safe(function () {
          if (window.__XichLongEngine && window.__XichLongEngine.queueSkill) {
            window.__XichLongEngine.queueSkill(mob, pkt);
          }
        });
      }

      // 0. QUÁI THƯỜNG & BOSS BẬT NHẢY ĐUỔI MỤC TIÊU (`mob_hop`)!
      if (sk === 'mob_hop') {
        if (mob) {
          mob._hopDur = Math.max(0.32, wind || 0.38);
          mob._hopUntil = nowSec + mob._hopDur;
          mob._jumpAnimDur = mob._hopDur;
          mob._jumpAnimUntil = nowSec + mob._hopDur;
        }
        spawnDustBurst(ox, oy, 6, '#e6dcc8', 24);
        pushVfx({
          sub: 'timer_cb', x: tx, y: ty, life: Math.max(0.28, wind || 0.36),
          onEnd: function () { spawnDustBurst(tx, ty, 7, theme.glow, 30); }
        });
        return;
      }

      // 1. ĐÁNH THƯỜNG ĐA DÁNG (nhân hình dùng thế kiếm/đao đứng vững, thú dùng vồ/đập/liên kích!)
      if (sk === 'basic_strike') {
        var pose = pkt.pose || 'slash';
        var isBoss = isCombatBoss(mob);
        var isHum = !!(mob && mob.def && (mob.def.human || mob.def.tuSi || String(mob.type || '').indexOf('hsg_') === 0));
        if (mob) {
          mob._poseKind = pose;
          mob._poseDur = pose === 'heavy_slam' || pose === 'overhead_cleave' || pose === 'dive_swoop' ? 0.38 : 0.32;
          mob._poseUntil = nowSec + mob._poseDur;
          mob.atkAnimAt = nowSec;
          if (pkt.av !== undefined) mob.atkAnimVar = pkt.av | 0;
          if (!isHum && (pose === 'leap_strike' || pose === 'dive_swoop')) {
            mob._jumpAnimDur = mob._poseDur;
            mob._jumpAnimUntil = nowSec + mob._poseDur;
          }
        }
        var V = NS.VFX;
        var dx = tx - ox, dy = ty - oy;
        var mx = (ox + tx) * 0.5, my = (oy + ty) * 0.5 - 8;
        var baseDeg = (Math.atan2(dy || 0, dx || 1) * 180) / Math.PI;
        safe(function () {
          if (pose === 'cross_slash' || pose === 'flurry_rush' || pose === 'spin_rush') {
            if (V && V.spawnBladeArc) {
              V.spawnBladeArc(mx, my - 4, { start: baseDeg - 65, sweep: 115, radius: isBoss ? 36 : 22, lift: 8, core: theme.core, glow: theme.mid, life: 0.22 });
              V.spawnBladeArc(mx, my + 2, { start: baseDeg + 55, sweep: -115, radius: isBoss ? 34 : 20, lift: 6, core: theme.glow, glow: theme.mid, life: 0.25 });
            }
          } else if (pose === 'overhead_cleave' || pose === 'heavy_slam') {
            if (V && V.spawnBladeArc) {
              V.spawnBladeArc(mx, my - 6, { start: baseDeg - 82, sweep: 130, radius: isBoss ? 38 : 24, lift: 10, core: theme.core, glow: theme.mid, life: 0.24 });
            }
            if (!isHum && V && V.spawnRing) V.spawnRing(tx, ty, theme.mid, isBoss ? 44 : 24, 0.28);
            spawnDustBurst(tx, ty, isBoss ? 7 : 4, theme.core, isBoss ? 30 : 18);
          } else if (pose === 'leap_strike') {
            if (V && V.spawnRing) V.spawnRing(tx, ty, theme.mid, isBoss ? 42 : 24, 0.28);
            spawnDustBurst(tx, ty, isBoss ? 7 : 4, theme.core, isBoss ? 30 : 18);
          } else if (pose === 'dive_swoop') {
            if (V && V.spawnBladeArc) {
              V.spawnBladeArc(mx, my - 4, { start: baseDeg - 75, sweep: 150, radius: isBoss ? 40 : 24, lift: 10, core: theme.core, glow: theme.glow, life: 0.24 });
            }
          } else if (V && isBoss && V.spawnBossStrike) {
            V.spawnBossStrike(mx, my, dx || 1, dy || 0, mobType, 1.15);
          } else if (V && V.spawnBladeArc) {
            V.spawnBladeArc(mx, my - 2, {
              start: baseDeg - 58, sweep: 116, radius: isBoss ? 34 : 22, lift: 8,
              core: theme.core, glow: theme.mid, life: 0.22
            });
          }
          if (V && V.spawnHitSpark) V.spawnHitSpark(tx, ty - 14, theme.core, theme.glow);
        });
        return;
      }

      if (CUSTOM_SHEETS[sk]) loadCustomImg(CUSTOM_SHEETS[sk].path);
      loadCustomImg(PROJ_SHEET_PATH);

      // Kích hoạt hoạt ảnh thân + sprite-sheet frames riêng biệt cho 8 cơ chế Boss!
      if (mob) {
        mob.roarAt = nowSec;
        mob.atkAnimAt = nowSec;
        if (mk === 'dash_bite') {
          mob._dashWindDur = Math.max(0.5, wind);
          mob._dashWindUntil = nowSec + mob._dashWindDur;
          mob._jumpAnimDur = mob._dashWindDur + 0.25;
          mob._jumpAnimUntil = nowSec + mob._jumpAnimDur;
        } else if (mk === 'blink_ambush') {
          mob._vanishDur = Math.max(0.5, wind);
          mob._vanishUntil = nowSec + mob._vanishDur;
        } else if (mk === 'seismic_waves') {
          mob._jumpDur = Math.max(0.6, wind);
          mob._jumpUntil = nowSec + mob._jumpDur;
          mob._jumpAnimDur = mob._jumpDur;
          mob._jumpAnimUntil = nowSec + mob._jumpDur;
        } else {
          mob._hoverDur = Math.max(0.6, wind + 0.2);
          mob._hoverUntil = nowSec + mob._hoverDur;
        }
      }

      // === CƠ CHẾ 1: LAO XUYÊN DẢI THẲNG & CẮN NỔ (`dash_bite`) ===
      if (mk === 'dash_bite') {
        var runDash = function () {
          spawnDustBurst(ox, oy, 8, theme.glow, 34);
          pushVfx({
            sub: 'dash_trail',
            x0: ox, y0: oy, x1: tx, y1: ty, x: ox, y: oy,
            pj: pj, theme: theme, life: 0.26,
            onEnd: function () {
              spawnCustomSheetAt(sk, tx, ty, Math.min(125, r * 0.56), Math.cos(angRad) < 0);
              spawnDustBurst(tx, ty, 10, theme.core, 44);
              safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(3.4, 0.22); });
              playSfx((CUSTOM_SHEETS[sk] && CUSTOM_SHEETS[sk].sfx) || 'boss_pounce', tx, ty, 0.78);
            }
          });
          playSfx('boss_pounce', ox, oy, 0.65, 1.15);
        };
        if (wind <= 0.05) { runDash(); return; }
        pushVfx({
          sub: 'boss_telegraph', sh: 'line', x: ox, y: oy, r: r, hw: hw, ang: angRad,
          lbl: lbl, hint: hint, theme: theme, life: wind, onEnd: runDash
        });
        return;
      }

      // === CƠ CHẾ 2: TỐC BIẾN SAU LƯNG & ÁM SÁT (`blink_ambush`) ===
      if (mk === 'blink_ambush') {
        var destX = +pkt.dx || tx;
        var destY = +pkt.dy || ty;
        safe(function () {
          if (NS.VFX && NS.VFX.spawnRing) NS.VFX.spawnRing(ox, oy, theme.mid, 52, 0.45);
        });
        pushVfx({
          sub: 'boss_telegraph', sh: 'disk', crossX: true, x: tx, y: ty, r: r,
          lbl: lbl, hint: hint, theme: theme, life: Math.max(0.35, wind),
          onEnd: function () {
            if (mob) mob.atkAnimAt = (NS.Game && NS.Game.time) || (Date.now() / 1000);
            safe(function () {
              if (NS.VFX && NS.VFX.spawnRing) NS.VFX.spawnRing(destX, destY, theme.core, 64, 0.32);
              if (NS.Camera && NS.Camera.shake) NS.Camera.shake(3.6, 0.24);
            });
            spawnFlyingProj(pj, tx - 56, ty - 26, tx + 56, ty + 26, 0.20, 1.25, theme);
            spawnFlyingProj(pj, tx + 56, ty - 26, tx - 56, ty + 26, 0.20, 1.25, theme);
            spawnCustomSheetAt(sk, tx, ty, r, destX > tx);
            playSfx((CUSTOM_SHEETS[sk] && CUSTOM_SHEETS[sk].sfx) || 'lam_lang_ta_khi_tram', tx, ty, 0.8);
          }
        });
        return;
      }

      // === CƠ CHẾ 3: PHÓNG QUẠT 5–7 ĐẠN PIXEL BAY XUYÊN (`barrage_volley`) ===
      if (mk === 'barrage_volley') {
        pushVfx({
          sub: 'boss_telegraph', sh: 'rays', x: ox, y: oy, r: r, hw: hw, ang: angRad, cnt: cnt,
          lbl: lbl, hint: hint, theme: theme, life: Math.max(0.35, wind),
          onEnd: function () {
            var halfSpread = (hw * Math.PI) / 180;
            for (var i = 0; i < cnt; i++) {
              var u = cnt === 1 ? 0 : (-1 + (2 * i) / (cnt - 1));
              var a = angRad + u * halfSpread;
              var ex = ox + Math.cos(a) * r;
              var ey = oy + Math.sin(a) * r * 0.5;
              (function (px, py, idx) {
                spawnFlyingProj(pj, ox, oy - 18, px, py - 8, 0.58, 1.0, theme, function () {
                  if (idx === 0 || idx === cnt - 1 || idx === Math.floor(cnt / 2)) {
                    spawnCustomSheetAt(sk, px, py, 56, Math.cos(a) < 0, 0.75);
                  }
                });
              })(ex, ey, i);
            }
            safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(2.4, 0.18); });
            playSfx('boss_bao_kich', ox, oy, 0.74, 1.1);
          }
        });
        return;
      }

      // === CƠ CHẾ 4: NHẢY ĐẬP ĐẤT 3 VÒNG ĐỊA CHẤN LAN NỐI TIẾP (`seismic_waves`) ===
      if (mk === 'seismic_waves') {
        var r1 = +pkt.r1 || 82;
        var r2 = +pkt.r2 || 145;
        var r3 = r;
        pushVfx({
          sub: 'boss_telegraph', sh: 'disk', x: ox, y: oy, r: r1,
          lbl: lbl + ' (1/3)', hint: hint, theme: theme, life: Math.max(0.4, wind),
          onEnd: function () {
            spawnCustomSheetAt(sk, ox, oy, r1, false);
            spawnDustBurst(ox, oy, 10, theme.core, 48);
            safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(3.4, 0.22); });
            playSfx('boss_pounce', ox, oy, 0.78);

            pushVfx({
              sub: 'boss_telegraph', sh: 'ring', x: ox, y: oy, r: r2, ir: r1 - 6,
              lbl: lbl + ' (2/3)', hint: 'BƯỚC VÀO TÂM XANH!', theme: theme, life: 0.45,
              onEnd: function () {
                spawnCustomSheetAt(sk, ox, oy, r2, false);
                for (var k = 0; k < 6; k++) {
                  var ka = (k / 6) * TWO_PI;
                  spawnFlyingProj(pj, ox + Math.cos(ka) * r1 * 0.7, oy + Math.sin(ka) * r1 * 0.35, ox + Math.cos(ka) * r2, oy + Math.sin(ka) * r2 * 0.5, 0.26, 0.85, theme);
                }
                safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(3.8, 0.22); });
                playSfx('boss_nova', ox, oy, 0.78, 0.94);

                pushVfx({
                  sub: 'boss_telegraph', sh: 'ring', x: ox, y: oy, r: r3, ir: r2 - 6,
                  lbl: lbl + ' (3/3)', hint: 'GIỮ TÂM XANH!', theme: theme, life: 0.45,
                  onEnd: function () {
                    spawnCustomSheetAt(sk, ox, oy, r3, false);
                    safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(4.4, 0.28); });
                    playSfx('boss_ultimate', ox, oy, 0.82, 0.88);
                  }
                });
              }
            });
          }
        });
        return;
      }

      // === CƠ CHẾ 5: PHUN LUỒNG QUÉT NGANG 90° LIÊN TỤC (`sweep_breath`) ===
      if (mk === 'sweep_breath') {
        var sweepDir = (+pkt.sd || 1) >= 0 ? 1 : -1;
        var halfRad = (hw * Math.PI) / 180;
        pushVfx({
          sub: 'boss_telegraph', sh: 'cone', sweepDir: sweepDir, x: ox, y: oy, r: r, hw: hw, ang: angRad,
          lbl: lbl, hint: hint, theme: theme, life: Math.max(0.4, wind),
          onEnd: function () {
            pushVfx({
              sub: 'sweep_stream',
              sk: sk, pj: pj, x: ox, y: oy, r: r,
              a0: angRad - sweepDir * halfRad,
              a1: angRad + sweepDir * halfRad,
              lastEmit: -1,
              theme: theme,
              life: 0.85
            });
            playSfx('boss_ultimate', ox, oy, 0.78);
          }
        });
        return;
      }

      // === CƠ CHẾ 6: 6 MŨI XOAY TRÒN QUANH MỤC TIÊU RỒI LAO HỘI TỤ (`converging_orbit`) ===
      if (mk === 'converging_orbit') {
        pushVfx({
          sub: 'orbit_telegraph',
          x: tx, y: ty, r: r, cnt: cnt, pj: pj,
          lbl: lbl, hint: hint, theme: theme, life: Math.max(0.5, wind),
          onEnd: function () {
            var orbitR = r + 52;
            for (var i = 0; i < cnt; i++) {
              var a = (i / cnt) * TWO_PI + 1.8;
              var sx = tx + Math.cos(a) * orbitR;
              var sy = ty + Math.sin(a) * orbitR * 0.5;
              spawnFlyingProj(pj, sx, sy - 10, tx, ty - 6, 0.22, 1.0, theme, i === 0 ? function () {
                spawnCustomSheetAt(sk, tx, ty, r, false);
                safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(3.8, 0.24); });
                playSfx((CUSTOM_SHEETS[sk] && CUSTOM_SHEETS[sk].sfx) || 'boss_ultimate', tx, ty, 0.8);
              } : null);
            }
            playSfx('boss_bao_kich', tx, ty, 0.65, 1.25);
          }
        });
        return;
      }

      // === CƠ CHẾ 7: XOÁY HÚT VÀO TÂM RỒI KÍCH NỔ (`vortex_slam`) ===
      if (mk === 'vortex_slam') {
        var motes = [];
        for (var m = 0; m < 18; m++) {
          motes.push({ a: (m / 18) * TWO_PI, r0: 0.55 + Math.random() * 0.55, spd: 2.2 + Math.random() * 1.4, sz: m % 2 === 0 ? 4 : 3 });
        }
        pushVfx({
          sub: 'vortex_telegraph',
          x: tx, y: ty, r: r, motes: motes,
          lbl: lbl, hint: hint, theme: theme, life: Math.max(0.5, wind),
          onEnd: function () {
            spawnCustomSheetAt(sk, tx, ty, r, false);
            safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(3.6, 0.25); });
            playSfx((CUSTOM_SHEETS[sk] && CUSTOM_SHEETS[sk].sfx) || 'boss_nova', tx, ty, 0.78);
          }
        });
        return;
      }

      // === CƠ CHẾ RIÊNG XÍCH LONG: ĐẰNG KHÔNG PHẦN ĐỊA (`sky_inferno`) — RỒNG BAY PHUN BIỂN LỬA 3 ĐỢT ===
      if (mk === 'sky_inferno') {
        var totalWaves = Math.max(2, Math.min(4, cnt || 3));
        pushVfx({
          sub: 'boss_telegraph', sh: 'disk', x: tx, y: ty, r: r, ir: 0, hw: hw, ang: angRad,
          lbl: lbl, hint: hint, theme: theme, life: Math.max(0.5, wind),
          onEnd: function () {
            for (var wi = 0; wi < totalWaves; wi++) {
              (function (waveIdx) {
                var delay = waveIdx * 0.44;
                var fireWave = function () {
                  spawnCustomSheetAt(sk, tx, ty, r * 0.96, false);
                  for (var sub = 0; sub < 3; sub++) {
                    var a = (sub / 3) * TWO_PI + waveIdx * 1.1;
                    var distSub = r * 0.48;
                    spawnCustomSheetAt(sk, tx + Math.cos(a) * distSub, ty + Math.sin(a) * distSub * 0.48, r * 0.48, false);
                  }
                  safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(waveIdx === 0 ? 4.2 : 2.8, 0.25); });
                  playSfx(waveIdx === 0 ? 'boss_ultimate' : 'boss_nova', tx, ty, waveIdx === 0 ? 0.85 : 0.72);
                };
                if (delay <= 0.01) fireWave();
                else pushVfx({ sub: 'timer_cb', x: tx, y: ty, life: delay, onEnd: fireWave });
              })(wi);
            }
          }
        });
        return;
      }

      // === CƠ CHẾ 8: CỘT NỔ ĐUỔI CHÂN (`stalking_step`) & VÒNG NHẪN TÂM XANH (`ring_blast`) ===
      if (wind <= 0.05) {
        spawnCustomSheetAt(sk, tx, ty, r, false);
        playSfx((CUSTOM_SHEETS[sk] && CUSTOM_SHEETS[sk].sfx) || 'boss_nova', tx, ty, 0.74);
        return;
      }
      pushVfx({
        sub: 'boss_telegraph', sh: sh, x: tx, y: ty, r: r, ir: ir, hw: hw, ang: angRad,
        lbl: lbl, hint: hint, theme: theme, life: wind,
        onEnd: function () {
          spawnCustomSheetAt(sk, tx, ty, r, false);
          safe(function () { if (NS.Camera && NS.Camera.shake) NS.Camera.shake(2.8, 0.2); });
          playSfx((CUSTOM_SHEETS[sk] && CUSTOM_SHEETS[sk].sfx) || 'boss_nova', tx, ty, 0.76);
        }
      });
    }

    // =========================================================================
    // 4. BỘ VẼ CANVAS PIXEL-ART SẮC NÉT (`imageSmoothingEnabled = false`)
    // =========================================================================
    function drawFx(ctx, fx, camX, camY, layer) {
      if (!fx) return;
      if (layer !== 'back' && layer !== 'front') return;
      var t = clamp01(1 - fx.life / (fx.max || 1));

      switch (fx.sub) {
        case 'mob_death':
          drawMobDeath(ctx, fx, camX, camY, layer, t);
          break;
        case 'dust_puff':
          if (layer === 'front') drawDustPuff(ctx, fx, camX, camY, t);
          break;
        case 'boss_telegraph':
          if (layer === 'back') drawBossTelegraph(ctx, fx, camX, camY, t);
          else drawTelegraphLabel(ctx, fx, camX, camY);
          break;
        case 'orbit_telegraph':
          if (layer === 'back') drawBossTelegraph(ctx, fx, camX, camY, t);
          else { drawOrbitTelegraph(ctx, fx, camX, camY, t); drawTelegraphLabel(ctx, fx, camX, camY); }
          break;
        case 'vortex_telegraph':
          if (layer === 'back') drawVortexTelegraph(ctx, fx, camX, camY, t);
          else drawTelegraphLabel(ctx, fx, camX, camY);
          break;
        case 'dash_trail':
          if (layer === 'front') drawDashTrail(ctx, fx, camX, camY, t);
          break;
        case 'flying_proj':
          if (layer === 'front') drawFlyingProj(ctx, fx, camX, camY, t);
          break;
        case 'sweep_stream':
          if (layer === 'front') tickAndDrawSweepStream(ctx, fx, camX, camY, t);
          break;
        case 'custom_sheet':
          if (layer === 'front') drawCustomSheet(ctx, fx, camX, camY, t);
          break;
      }
    }

    function drawDustPuff(ctx, fx, camX, camY, t) {
      var x = Math.round(fx.x - camX), y = Math.round(fx.y - camY);
      var dt = fx.max * t;
      ctx.save();
      ctx.fillStyle = fx.col;
      ctx.globalAlpha = clamp01(1 - t) * 0.85;
      for (var i = 0; i < fx.pts.length; i++) {
        var p = fx.pts[i];
        var px = Math.round(x + p.vx * dt);
        var py = Math.round(y + p.vy * dt + 28 * dt * dt);
        ctx.fillRect(px - (p.sz >> 1), py - (p.sz >> 1), p.sz, p.sz);
      }
      ctx.restore();
    }

    function drawProjSprite(ctx, pj, sx, sy, angleRad, scale) {
      var img = loadCustomImg(PROJ_SHEET_PATH);
      if (!img) return;
      var row = clamp(pj | 0, 0, 7);
      ctx.save();
      ctx.translate(Math.round(sx), Math.round(sy));
      ctx.rotate(angleRad);
      if (scale && scale !== 1) ctx.scale(scale, scale);
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(img, 0, row * PROJ_CELL, PROJ_CELL, PROJ_CELL, -32, -32, PROJ_CELL, PROJ_CELL);
      ctx.restore();
    }

    function drawCustomSheet(ctx, fx, camX, camY, t) {
      var s = fx.sheet;
      if (!s) return;
      var img = loadCustomImg(s.path);
      if (!img) return;
      var idx = Math.min(s.frames - 1, Math.floor(t * s.frames));
      var col = idx % s.cols;
      var row = Math.floor(idx / s.cols);
      var x = Math.round(fx.x - camX);
      var y = Math.round(fx.y - camY);
      var fade = t > 0.85 ? clamp01((1 - t) / 0.15) : 1;
      if (fade <= 0.02) return;

      ctx.save();
      ctx.translate(x, y);
      if (fx.flip) ctx.scale(-1, 1);
      if (fx.scale && fx.scale !== 1) ctx.scale(fx.scale, fx.scale);
      ctx.globalAlpha = fade;
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(img, col * s.fw, row * s.fh, s.fw, s.fh, -s.ax, -s.ay, s.fw, s.fh);
      ctx.restore();
    }

    function drawFlyingProj(ctx, fx, camX, camY, t) {
      var x = fx.x0 + (fx.x1 - fx.x0) * t;
      var y = fx.y0 + (fx.y1 - fx.y0) * t;
      fx.x = x; fx.y = y;
      var sx = x - camX, sy = y - camY;
      var ang = Math.atan2(fx.y1 - fx.y0, fx.x1 - fx.x0);
      var th = fx.theme;

      ctx.save();
      for (var k = 1; k <= 3; k++) {
        var bt = Math.max(0, t - k * 0.055);
        var bx = Math.round(fx.x0 + (fx.x1 - fx.x0) * bt - camX);
        var by = Math.round(fx.y0 + (fx.y1 - fx.y0) * bt - camY);
        var sz = Math.max(2, 6 - k);
        ctx.globalAlpha = 0.72 - k * 0.18;
        ctx.fillStyle = k === 1 ? th.core : th.mid;
        ctx.fillRect(bx - (sz >> 1), by - (sz >> 1), sz, sz);
      }
      ctx.restore();

      drawProjSprite(ctx, fx.pj, sx, sy, ang, fx.scale);
    }

    function drawDashTrail(ctx, fx, camX, camY, t) {
      var e = easeOutCubic(t);
      var cx = fx.x0 + (fx.x1 - fx.x0) * e;
      var cy = fx.y0 + (fx.y1 - fx.y0) * e;
      var ang = Math.atan2(fx.y1 - fx.y0, fx.x1 - fx.x0);
      var th = fx.theme;

      ctx.save();
      for (var i = 0; i < 4; i++) {
        var u = Math.max(0, e - i * 0.14);
        var px = Math.round(fx.x0 + (fx.x1 - fx.x0) * u - camX);
        var py = Math.round(fx.y0 + (fx.y1 - fx.y0) * u - camY - 12);
        ctx.globalAlpha = (1 - t * 0.7) * (0.65 - i * 0.13);
        ctx.fillStyle = i === 0 ? th.core : th.mid;
        ctx.fillRect(px - 18 + i * 3, py - 4, 36 - i * 6, 8 - i);
      }
      ctx.restore();

      drawProjSprite(ctx, fx.pj, cx - camX, cy - camY - 14, ang, 1.35);
    }

    function tickAndDrawSweepStream(ctx, fx, camX, camY, t) {
      var step = Math.floor(t * 9);
      if (step > fx.lastEmit && step < 9) {
        fx.lastEmit = step;
        var u = step / 8;
        var curAng = fx.a0 + (fx.a1 - fx.a0) * u;
        var ex = fx.x + Math.cos(curAng) * fx.r;
        var ey = fx.y + Math.sin(curAng) * fx.r * 0.5;
        spawnFlyingProj(fx.pj, fx.x, fx.y - 16, ex, ey - 8, 0.34, 1.15, fx.theme);
        if (step % 3 === 1) {
          spawnCustomSheetAt(fx.sk, fx.x + Math.cos(curAng) * fx.r * 0.68, fx.y + Math.sin(curAng) * fx.r * 0.34, 72, Math.cos(curAng) < 0, 1.0);
        }
      }
      var curA = fx.a0 + (fx.a1 - fx.a0) * t;
      var ox = Math.round(fx.x - camX), oy = Math.round(fx.y - camY - 14);
      var ex2 = Math.round(ox + Math.cos(curA) * fx.r);
      var ey2 = Math.round(oy + Math.sin(curA) * fx.r * 0.5);
      ctx.save();
      ctx.strokeStyle = fx.theme.core;
      ctx.lineWidth = 3;
      ctx.globalAlpha = 0.85 * (1 - t * 0.4);
      ctx.beginPath(); ctx.moveTo(ox, oy); ctx.lineTo(ex2, ey2); ctx.stroke();
      ctx.restore();
    }

    function drawOrbitTelegraph(ctx, fx, camX, camY, t) {
      var cx = fx.x - camX;
      var cy = fx.y - camY;
      var orbitR = fx.r + 52;
      var rot = t * 1.8;

      ctx.save();
      for (var i = 0; i < fx.cnt; i++) {
        var a = (i / fx.cnt) * TWO_PI + rot;
        var sx = cx + Math.cos(a) * orbitR;
        var sy = cy + Math.sin(a) * orbitR * 0.5 - 10;
        var aimAng = Math.atan2(cy - 6 - sy, cx - sx);

        ctx.strokeStyle = 'rgba(255,90,90,' + (0.35 + 0.55 * t).toFixed(2) + ')';
        ctx.lineWidth = 1.5;
        ctx.beginPath();
        ctx.moveTo(Math.round(sx), Math.round(sy));
        ctx.lineTo(Math.round(cx), Math.round(cy - 4));
        ctx.stroke();

        drawProjSprite(ctx, fx.pj, sx, sy, aimAng, 0.9);
      }
      ctx.restore();
    }

    function drawVortexTelegraph(ctx, fx, camX, camY, t) {
      drawBossTelegraph(ctx, fx, camX, camY, t);
      var cx = Math.round(fx.x - camX);
      var cy = Math.round(fx.y - camY);
      var th = fx.theme;

      ctx.save();
      for (var i = 0; i < fx.motes.length; i++) {
        var m = fx.motes[i];
        var prog = (t * m.spd + i * 0.17) % 1;
        var rad = fx.r * m.r0 * (1 - prog);
        var ang = m.a + prog * 4.2;
        var px = Math.round(cx + Math.cos(ang) * rad);
        var py = Math.round(cy + Math.sin(ang) * rad * 0.5);
        ctx.globalAlpha = 0.85 * Math.sin(prog * Math.PI);
        ctx.fillStyle = i % 2 === 0 ? th.core : th.mid;
        ctx.fillRect(px - (m.sz >> 1), py - (m.sz >> 1), m.sz, m.sz);
      }
      ctx.restore();
    }

    function drawBossTelegraph(ctx, fx, camX, camY, t) {
      var o = Math.round(fx.x - camX);
      var l = Math.round(fx.y - camY);
      var r = fx.r;
      var ir = fx.ir || 0;
      var th = fx.theme;
      var sh = fx.sh || 'disk';
      var dangerFill = 'rgba(240,65,65,' + (0.20 + 0.18 * t).toFixed(2) + ')';
      var waveFill = 'rgba(255,95,70,' + (0.14 + 0.20 * t).toFixed(2) + ')';

      ctx.save();
      if (sh === 'line') {
        var u = Math.cos(fx.ang), p = Math.sin(fx.ang);
        var w = fx.hw || 32;
        ctx.fillStyle = dangerFill;
        ctx.strokeStyle = th.mid;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.moveTo(o - p * w, l + (u * w) / 2);
        ctx.lineTo(o + u * r - p * w, l + (p * r + u * w) / 2);
        ctx.lineTo(o + u * r + p * w, l + (p * r - u * w) / 2);
        ctx.lineTo(o + p * w, l - (u * w) / 2);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        var progLen = r * t;
        ctx.fillStyle = waveFill;
        ctx.beginPath();
        ctx.moveTo(o - p * w, l + (u * w) / 2);
        ctx.lineTo(o + u * progLen - p * w, l + (p * progLen + u * w) / 2);
        ctx.lineTo(o + u * progLen + p * w, l + (p * progLen - u * w) / 2);
        ctx.lineTo(o + p * w, l - (u * w) / 2);
        ctx.closePath();
        ctx.fill();
      } else if (sh === 'rays') {
        var cnt = fx.cnt || 5;
        var halfSpread = ((fx.hw || 42) * Math.PI) / 180;
        var rw = 12;
        for (var i = 0; i < cnt; i++) {
          var frac = cnt === 1 ? 0 : (-1 + (2 * i) / (cnt - 1));
          var a = fx.ang + frac * halfSpread;
          var ca = Math.cos(a), sa = Math.sin(a);
          ctx.fillStyle = dangerFill;
          ctx.strokeStyle = th.mid;
          ctx.lineWidth = 1.5;
          ctx.beginPath();
          ctx.moveTo(o - sa * rw, l + (ca * rw) / 2);
          ctx.lineTo(o + ca * r - sa * rw, l + (sa * r + ca * rw) / 2);
          ctx.lineTo(o + ca * r + sa * rw, l + (sa * r - ca * rw) / 2);
          ctx.lineTo(o + sa * rw, l - (ca * rw) / 2);
          ctx.closePath();
          ctx.fill();
          ctx.stroke();

          var pl = r * t;
          ctx.strokeStyle = th.core;
          ctx.lineWidth = 2;
          ctx.beginPath();
          ctx.moveTo(o, l);
          ctx.lineTo(o + ca * pl, l + (sa * pl) / 2);
          ctx.stroke();
        }
      } else if (sh === 'cone') {
        var halfRad = (Math.max(16, fx.hw || 38) * Math.PI) / 180;
        var a0 = fx.ang - halfRad;
        var a1 = fx.ang + halfRad;
        ctx.translate(o, l);
        ctx.scale(1, 0.5);
        ctx.fillStyle = dangerFill;
        ctx.strokeStyle = th.mid;
        ctx.lineWidth = 2.2;
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.arc(0, 0, r, a0, a1);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();

        ctx.fillStyle = waveFill;
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.arc(0, 0, r * t, a0, a1);
        ctx.closePath();
        ctx.fill();

        var sd = fx.sweepDir || 1;
        var sweepA = fx.ang - sd * halfRad + sd * (halfRad * 2) * t;
        ctx.strokeStyle = th.core;
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.moveTo(0, 0);
        ctx.lineTo(Math.cos(sweepA) * r, Math.sin(sweepA) * r);
        ctx.stroke();
      } else if (sh === 'ring' && ir > 0) {
        ctx.fillStyle = dangerFill;
        ctx.strokeStyle = th.mid;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(o, l, r, r / 2, 0, 0, TWO_PI);
        ctx.moveTo(o + ir, l);
        ctx.ellipse(o, l, ir, ir / 2, 0, 0, TWO_PI);
        ctx.fill('evenodd');
        ctx.stroke();

        var curR = ir + (r - ir) * t;
        ctx.strokeStyle = th.core;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(o, l, curR, curR / 2, 0, 0, TWO_PI);
        ctx.stroke();

        ctx.beginPath();
        ctx.ellipse(o, l, ir, ir / 2, 0, 0, TWO_PI);
        ctx.fillStyle = 'rgba(60,210,130,0.18)';
        ctx.fill();
        ctx.strokeStyle = '#83ffc0';
        ctx.lineWidth = 2;
        ctx.stroke();
      } else {
        ctx.fillStyle = dangerFill;
        ctx.strokeStyle = th.mid;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(o, l, r, r / 2, 0, 0, TWO_PI);
        ctx.fill();
        ctx.stroke();

        var pr = Math.max(4, r * t);
        ctx.fillStyle = waveFill;
        ctx.beginPath();
        ctx.ellipse(o, l, pr, pr / 2, 0, 0, TWO_PI);
        ctx.fill();
        ctx.strokeStyle = th.core;
        ctx.lineWidth = 1.8;
        ctx.stroke();

        if (fx.crossX) {
          var xr = r * 0.55;
          ctx.strokeStyle = th.core;
          ctx.lineWidth = 2.5;
          ctx.beginPath();
          ctx.moveTo(o - xr, l - xr * 0.45); ctx.lineTo(o + xr, l + xr * 0.45);
          ctx.moveTo(o + xr, l - xr * 0.45); ctx.lineTo(o - xr, l + xr * 0.45);
          ctx.stroke();
        }
      }
      ctx.restore();
    }

    function drawTelegraphLabel(ctx, fx, camX, camY) {
      if (!fx.lbl) return;
      var o = Math.round(fx.x - camX);
      var l = Math.round(fx.y - camY);
      var ly = l - (fx.sh === 'cone' || fx.sh === 'line' || fx.sh === 'rays' ? 42 : Math.round(fx.r / 2) + 12);
      var txt = fx.lbl + (fx.hint ? ' · ' + fx.hint : '');
      if (NS.Pixel && NS.Pixel.text) {
        NS.Pixel.text(ctx, o, ly, txt, '#fff2ce', '#231510', '700 10px ' + (NS.Pixel.MAP_FONT || 'sans-serif'), 'center');
      }
    }

    function drawMobDeath(ctx, fx, camX, camY, layer, t) {
      var x = Math.round(fx.x - camX);
      var y = Math.round(fx.y - camY);
      var th = fx.theme;

      if (layer === 'back') {
        var ringAlpha = (1 - t) * (fx.isBoss ? 0.72 : 0.46);
        var rad = fx.rad * (0.35 + 0.92 * easeOutCubic(t));
        ctx.save();
        ctx.globalAlpha = ringAlpha;
        ctx.fillStyle = 'rgba(' + th.rgb + ',' + (0.22 * (1 - t)).toFixed(2) + ')';
        ctx.beginPath();
        ctx.ellipse(x, y, rad, rad * 0.48, 0, 0, TWO_PI);
        ctx.fill();
        ctx.strokeStyle = th.glow;
        ctx.lineWidth = fx.isBoss ? 2.4 : 1.5;
        ctx.beginPath();
        ctx.ellipse(x, y, rad, rad * 0.48, 0, 0, TWO_PI);
        ctx.stroke();
        ctx.restore();
        return;
      }

      var data = fx.data;
      if (data && t < 0.90) {
        if (data.dieFrames && data.dieFrames.length > 1) {
          // A. Quái / Boss có sẵn hoạt ảnh `anims.die` thật -> chạy ĐẦY ĐỦ TỪNG FRAME chết mượt mà!
          var dfIdx = Math.min(data.dieFrames.length - 1, Math.floor(clamp01(t / 0.68) * data.dieFrames.length));
          var df = data.dieFrames[dfIdx];
          var fadeA = t < 0.68 ? 1 : clamp01(1 - (t - 0.68) / 0.22);
          ctx.save();
          ctx.translate(x, y);
          if (fx.dir < 0) ctx.scale(-1, 1);
          if (data.scale !== 1) ctx.scale(data.scale, data.scale);
          ctx.imageSmoothingEnabled = false;
          ctx.globalAlpha = fadeA;
          ctx.drawImage(data.img, df.sx, df.sy, df.sw, df.sh, df.dx, df.dy, df.dw, df.dh);
          if (t < 0.16) {
            ctx.globalCompositeOperation = 'lighter';
            ctx.globalAlpha = (1 - t / 0.16) * 0.85;
            ctx.drawImage(data.img, df.sx, df.sy, df.sw, df.sh, df.dx, df.dy, df.dw, df.dh);
          }
          ctx.restore();
        } else {
          // B. 4-STAGE PIXEL-ART DEATH CHOREOGRAPHY cho toàn bộ quái thường & boss không có row `die`:
          // GĐ1 (0..0.16): Hitstop trắng + giật mạnh (frame hurt)
          // GĐ2 (0.16..0.46): Bật ngửa bay cong về sau
          // GĐ3 (0.46..0.72): Rơi đập đất nảy nhẹ + bùng bụi pixel
          // GĐ4 (0.72..0.90): Tan hóa thành các dải pixel bốc lên trời!
          var fr = t < 0.46 ? data.hurtFrame : data.idleFrame;
          var knockX = 0, hopY = 0, fallAng = 0, scx = data.scale, scy = data.scale, alpha = 1;

          if (t < 0.16) {
            var u1 = t / 0.16;
            knockX = Math.sin(u1 * 45) * 3.5;
            fallAng = -fx.dir * 0.16 * u1;
          } else if (t < 0.46) {
            var u2 = (t - 0.16) / 0.30;
            knockX = -fx.dir * (fx.isBoss ? 22 : 15) * u2;
            hopY = -(fx.isBoss ? 26 : 17) * Math.sin(u2 * Math.PI);
            fallAng = fx.dir * (1.32 * u2);
          } else if (t < 0.72) {
            if (!fx.slammed) {
              fx.slammed = true;
              spawnDustBurst(fx.x - fx.dir * (fx.isBoss ? 22 : 15), fx.y + 4, fx.isBoss ? 10 : 6, '#e6dcc8', fx.isBoss ? 40 : 24);
            }
            var u3 = (t - 0.46) / 0.26;
            var bounce = Math.sin(u3 * Math.PI) * (1 - u3);
            knockX = -fx.dir * (fx.isBoss ? 22 : 15);
            hopY = -bounce * (fx.isBoss ? 7 : 5) + 4;
            fallAng = fx.dir * 1.42;
            scx = data.scale * (1 + 0.14 * (1 - u3));
            scy = data.scale * (0.78 + 0.12 * bounce);
          } else {
            var u4 = clamp01((t - 0.72) / 0.18);
            knockX = -fx.dir * (fx.isBoss ? 22 : 15);
            hopY = 4 - u4 * 14;
            fallAng = fx.dir * 1.42;
            scx = data.scale * (1 + 0.10 * u4);
            scy = data.scale * 0.78 * (1 - 0.45 * u4);
            alpha = 1 - u4;
          }

          ctx.save();
          ctx.translate(Math.round(x + knockX), Math.round(y + hopY));
          ctx.rotate(fallAng);
          if (fx.dir < 0) ctx.scale(-1, 1);
          ctx.scale(scx, scy);
          ctx.imageSmoothingEnabled = false;
          ctx.globalAlpha = clamp01(alpha) * 0.94;
          ctx.drawImage(data.img, fr.sx, fr.sy, fr.sw, fr.sh, fr.dx, fr.dy, fr.dw, fr.dh);
          if (t < 0.16) {
            ctx.globalCompositeOperation = 'lighter';
            ctx.globalAlpha = (1 - t / 0.16) * 0.9;
            ctx.drawImage(data.img, fr.sx, fr.sy, fr.sw, fr.sh, fr.dx, fr.dy, fr.dw, fr.dh);
          }
          ctx.restore();
        }
      }

      var dt = fx.max * t;
      ctx.save();
      for (var i = 0; i < fx.parts.length; i++) {
        var p = fx.parts[i];
        var pa = clamp01(1 - t * 1.12);
        if (pa <= 0.02) continue;
        var px = Math.round(x + p.x + p.vx * dt * 0.55);
        var py = Math.round(y + p.y + p.vy * dt * 0.55 + 48 * dt * dt);
        ctx.globalAlpha = pa;
        ctx.fillStyle = p.col;
        ctx.fillRect(px - (p.sz >> 1), py - (p.sz >> 1), p.sz, p.sz);
      }
      for (var j = 0; j < fx.wisps.length; j++) {
        var w = fx.wisps[j];
        var wa = Math.sin(t * Math.PI) * 0.9;
        if (wa <= 0.02) continue;
        var wx = Math.round(x + w.ox + Math.sin(dt * w.freq + w.ph) * w.amp);
        var wy = Math.round(y + w.oy + w.vy * dt);
        ctx.globalAlpha = wa;
        ctx.fillStyle = th.glow;
        ctx.fillRect(wx - 2, wy - 2, 4, 4);
        ctx.fillStyle = th.core;
        ctx.fillRect(wx - 1, wy - 1, 2, 2);
      }
      ctx.restore();
    }

    NS.MobBossVFX = {
      applyBodyMotion: applyBodyMotion,
      onKill: onKill,
      onSkill: onSkill,
      drawFx: drawFx,
      themeOf: themeOf
    };

    safe(function () {
      if (typeof window.__initVillageDragon === 'function') window.__initVillageDragon(NS);
      if (typeof window.__initChienBangArenaVFX === 'function') window.__initChienBangArenaVFX(NS);
      if (typeof window.__initHoangCuuBao === 'function') window.__initHoangCuuBao(NS);
      if (typeof window.__initHuyetMaCoc === 'function') window.__initHuyetMaCoc(NS);
    });
  };
})();

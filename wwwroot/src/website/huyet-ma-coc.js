/* ============================================================================
 * BÍ CẢNH HUYẾT MA CỐC — 4 MÀN (4 BẢN ĐỒ ĐỘC LẬP) + CỬA QUA MÀN
 * ----------------------------------------------------------------------------
 * Mở tại NPC Nữ Tu Trông Miếu ở Miếu Hoang (`nu_tu_mieu_hoang`):
 *   - Màn 1 (`huyet_ma_coc_1` · Huyết Vụ Lâm): Quái nhỏ + 2 Ấn Trụ (2s/người,
 *     tính riêng từng người, rời trước 2s hủy tiến độ) -> Mở Cửa qua Màn 2.
 *   - Màn 2 (`huyet_ma_coc_2` · Huyết Trì): 2 Huyết Thú -> Rương Huyết Trì
 *     CHỈ xuất hiện khi cả 2 Huyết Thú đã chết -> Mở Cửa qua Màn 3.
 *   - Màn 3 (`huyet_ma_coc_3` · Phong Ma Điện): Cấm chế + 2 Hộ Pháp -> Trận
 *     pháp truyền tống CHỈ kích hoạt khi cả 2 Hộ Pháp đã chết -> Sang Màn 4.
 *   - Màn 4 (`huyet_ma_coc_4` · Huyết Ma Địa Uyên): Cửu U Huyết Phong Đại Trận
 *     + Huyết Ma Kiếm + Boss HUYẾT CỔ MA (chỉ xuất hiện sau truyền tống).
 * ============================================================================ */
(function () {
  'use strict';

  var MAP1 = 'huyet_ma_coc_1';
  var MAP2 = 'huyet_ma_coc_2';
  var MAP3 = 'huyet_ma_coc_3';
  var MAP4 = 'huyet_ma_coc_4';
  var ALL_MAPS = [MAP1, MAP2, MAP3, MAP4];

  var COLS = 36;
  var ROWS = 26;
  var TILE = 32;
  var TWO_PI = Math.PI * 2;

  var PILLAR1 = { tx: 11, ty: 11, x: 11 * TILE + 16, y: 11 * TILE + 16 };
  var PILLAR2 = { tx: 25, ty: 11, x: 25 * TILE + 16, y: 11 * TILE + 16 };
  var GATE    = { tx: 18, ty: 4,  x: 18 * TILE + 16, y: 4  * TILE + 16 };
  var CHEST   = { tx: 18, ty: 12, x: 18 * TILE + 16, y: 12 * TILE + 16 };
  var TP_ARR  = { tx: 18, ty: 9,  x: 18 * TILE + 16, y: 9  * TILE + 16 };
  var ABYSS_C = { tx: 18, ty: 10, x: 18 * TILE + 16, y: 10 * TILE + 16 };
  var EXIT_PT = { tx: 18, ty: 21, x: 18 * TILE + 16, y: 21 * TILE + 16 };

  var BOSS_IMG_SRC  = 'assets/sprites/mob/hmc_huyet_co_ma.png?v=hmc2';
  var SWORD_IMG_SRC = 'assets/sprites/mob/hmc_huyet_ma_kiem.png?v=hmc2';
  var bossImg = null, bossLoaded = false;
  var swordImg = null, swordLoaded = false;

  function preloadAssets() {
    if (typeof Image === 'undefined') return;
    if (!bossImg) {
      bossImg = new Image();
      bossImg.onload = function () { bossLoaded = true; };
      bossImg.src = BOSS_IMG_SRC;
    }
    if (!swordImg) {
      swordImg = new Image();
      swordImg.onload = function () { swordLoaded = true; };
      swordImg.src = SWORD_IMG_SRC;
    }
  }

  function clamp01(v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
  function nowMs() { return (typeof performance !== 'undefined' && performance.now) ? performance.now() : Date.now(); }

  var state = {
    runId: '',
    remSec: 900,
    exitSec: 0,
    doorOpen: false,
    doorDone: 0,
    doorReq: 2,
    doorKeys: [],
    holds: [],
    htDead: 0,
    chestOpen: false,
    chestClaimed: [],
    hpDead: 0,
    tpReady: false,
    bossAwake: false,
    bossDead: false,
    tpUids: [],
    victory: false
  };

  var activeSkills = [];
  var shakeUntil = 0;
  var shakePower = 0;

  // Hạt sương máu / tàn lửa chiến trường bay lơ lửng
  var particles = [];
  for (var pi = 0; pi < 36; pi++) {
    particles.push({
      x: (4 + Math.random() * 28) * TILE,
      y: (3 + Math.random() * 20) * TILE,
      vx: (Math.random() - 0.5) * 14,
      vy: -(6 + Math.random() * 14),
      sz: Math.random() < 0.35 ? 3 : 2,
      ph: Math.random() * TWO_PI
    });
  }

  function addShake(power, durMs) {
    var t = nowMs();
    shakePower = Math.max(shakePower, power || 6);
    shakeUntil = Math.max(shakeUntil, t + (durMs || 350));
  }

  function applyShake(ctx) {
    var cvs = ctx && ctx.canvas;
    if (!cvs) return;
    var t = nowMs();
    if (t >= shakeUntil || shakePower <= 0.2) {
      if (cvs._hmcShaking) { cvs.style.transform = ''; cvs._hmcShaking = false; }
      shakePower = 0;
      return;
    }
    var rem = clamp01((shakeUntil - t) / 400);
    var amp = shakePower * rem;
    cvs.style.transform = 'translate(' + Math.round((Math.random() - 0.5) * 2 * amp) + 'px,' + Math.round((Math.random() - 0.5) * 2 * amp) + 'px)';
    cvs._hmcShaking = true;
  }

  // ============================================================================
  // XÂY DỰNG 4 BẢN ĐỒ ĐỘC LẬP (MỖI MÀN 36x26 Ô, ĐỊA HÌNH ĐẶC TRƯNG RIÊNG)
  // ============================================================================
  var LEGEND = {
    '.': { ground: 'dirt', block: false },
    ',': { ground: 'dirt_pebble', block: false },
    's': { ground: 'stone_floor', block: false },
    '=': { ground: 'bridge', block: false },
    '~': { ground: 'water', block: true },
    'W': { ground: 'cliff', block: true, flyBlock: true }
  };

  function buildStage1Map() {
    var rows = [];
    for (var y = 0; y < ROWS; y++) {
      var line = '';
      for (var x = 0; x < COLS; x++) {
        var ch = 'W';
        if (x >= 4 && x <= COLS - 5 && y >= 3 && y <= ROWS - 3) {
          if (y === 3 && (x < 16 || x > 20)) ch = 'W';
          else if (y <= 5 && x >= 16 && x <= 20) ch = 's';
          else if (y >= 10 && y <= 12 && (Math.abs(x - 11) <= 1 || Math.abs(x - 25) <= 1)) ch = 's';
          else if (x >= 16 && x <= 20) ch = ',';
          else ch = ((x * 5 + y * 11) % 7 === 0) ? ',' : '.';
        }
        line += ch;
      }
      rows.push(line);
    }
    return {
      id: MAP1,
      scope: 'party',
      name: 'Huyết Ma Cốc · Màn 1: Huyết Vụ Lâm',
      subtitle: 'Rừng Sương Máu — Giữ 2 Ấn Trụ (2s/người) để mở Cửa qua Màn 2',
      width: COLS,
      height: ROWS,
      legend: LEGEND,
      ground: rows,
      decorations: [], props: [], interactables: [], critters: [], enemies: [], portals: [],
      spawn: { tx: 18, ty: 21 },
      ambient: '#1a080c'
    };
  }

  function buildStage2Map() {
    var rows = [];
    for (var y = 0; y < ROWS; y++) {
      var line = '';
      for (var x = 0; x < COLS; x++) {
        var ch = 'W';
        if (x >= 4 && x <= COLS - 5 && y >= 3 && y <= ROWS - 3) {
          if (y === 3 && (x < 16 || x > 20)) ch = 'W';
          else {
            // Hai hồ máu (Huyết Trì) hai bên + cầu đá băng qua đảo Rương Huyết Trì ở giữa!
            var inPoolLeft  = (x >= 6 && x <= 14 && ((y >= 6 && y <= 9) || (y >= 16 && y <= 19)));
            var inPoolRight = (x >= 22 && x <= 30 && ((y >= 6 && y <= 9) || (y >= 16 && y <= 19)));
            var onIsland    = (x >= 15 && x <= 21 && y >= 10 && y <= 15);
            var onBridge    = (x >= 16 && x <= 20);
            if (onIsland) ch = 's';
            else if (onBridge) ch = (y <= 5 || y >= 20) ? 's' : '=';
            else if (inPoolLeft || inPoolRight) ch = '~';
            else ch = ((x + y) % 4 === 0) ? ',' : '.';
          }
        }
        line += ch;
      }
      rows.push(line);
    }
    return {
      id: MAP2,
      scope: 'party',
      name: 'Huyết Ma Cốc · Màn 2: Huyết Trì',
      subtitle: 'Ao Máu Cổ — Hạ cả 2 Huyết Thú để hiện Rương Huyết Trì & mở Cửa qua Màn 3',
      width: COLS,
      height: ROWS,
      legend: LEGEND,
      ground: rows,
      decorations: [], props: [], interactables: [], critters: [], enemies: [], portals: [],
      spawn: { tx: 18, ty: 21 },
      ambient: '#20070c'
    };
  }

  function buildStage3Map() {
    var rows = [];
    for (var y = 0; y < ROWS; y++) {
      var line = '';
      for (var x = 0; x < COLS; x++) {
        var ch = 'W';
        if (x >= 5 && x <= COLS - 6 && y >= 4 && y <= ROWS - 3) {
          // 4 cột trụ đá cổ đối xứng trong Phong Ma Điện
          var isPillar = ((x === 9 || x === 27) && (y === 7 || y === 17));
          ch = isPillar ? 'W' : 's';
        }
        line += ch;
      }
      rows.push(line);
    }
    return {
      id: MAP3,
      scope: 'party',
      name: 'Huyết Ma Cốc · Màn 3: Phong Ma Điện',
      subtitle: 'Điện Phong Ma — Hạ cả 2 Hộ Pháp để phá Cấm Chế & kích hoạt Truyền Tống sang Màn 4',
      width: COLS,
      height: ROWS,
      legend: LEGEND,
      ground: rows,
      decorations: [], props: [], interactables: [], critters: [], enemies: [], portals: [],
      spawn: { tx: 18, ty: 21 },
      ambient: '#180612'
    };
  }

  function buildStage4Map() {
    var rows = [];
    for (var y = 0; y < ROWS; y++) {
      var line = '';
      for (var x = 0; x < COLS; x++) {
        var dx = (x - 18) / 13.5;
        var dy = (y - 13) / 10.2;
        var ch = (dx * dx + dy * dy <= 1.0 && y >= 3 && y <= ROWS - 3) ? 's' : 'W';
        line += ch;
      }
      rows.push(line);
    }
    return {
      id: MAP4,
      scope: 'party',
      name: 'Huyết Ma Cốc · Màn 4: Huyết Ma Địa Uyên',
      subtitle: 'Đáy Cốc Vạn Cổ — Cửu U Huyết Phong Đại Trận · Boss Cuối HUYẾT CỔ MA',
      width: COLS,
      height: ROWS,
      legend: LEGEND,
      ground: rows,
      decorations: [], props: [], interactables: [], critters: [], enemies: [], portals: [],
      spawn: { tx: 18, ty: 20 },
      ambient: '#240508'
    };
  }

  function registerEnemyDefs(NS) {
    if (!NS || !NS.ENEMY_DEFS) return;
    var defs = NS.ENEMY_DEFS;
    function cloneDef(baseKey, patch) {
      var base = defs[baseKey] || defs.thach_ma || defs.sau_truc || {};
      var out = {};
      for (var k in base) { if (Object.prototype.hasOwnProperty.call(base, k)) out[k] = base[k]; }
      for (var p in patch) { if (Object.prototype.hasOwnProperty.call(patch, p)) out[p] = patch[p]; }
      return out;
    }
    defs.hmc_huyet_binh = cloneDef('htd_tieu_ve', {
      name: 'Huyết Ma Binh', level: 14, hp: 950, exp: 65,
      tuSi: { gender: 'male', hair: 'thanh_van_bien', hairColor: 'hac', beard: 'none', outfit: 'huyet_tu_dao_bao', skin: 'pale', shoes: 'ink', weapon: 'xich_phi_kiem' },
      isBoss: false, respawnSec: 0
    });
    defs.hmc_huyet_cot = cloneDef('thach_ma', {
      name: 'Huyết Vụ Độc Cốt', level: 15, hp: 1150, exp: 80, isBoss: false, respawnSec: 0
    });
    defs.hmc_huyet_thu_1 = cloneDef('xich_nhan_nguu', {
      name: 'Huyết Sát Cuồng Thú', level: 17, hp: 3200, exp: 220, isBoss: true, respawnSec: 0
    });
    defs.hmc_huyet_thu_2 = cloneDef('hsg_xa_thi', {
      name: 'Xích Huyết Yêu Giao', level: 17, hp: 3200, exp: 220, isBoss: true, respawnSec: 0
    });
    defs.hmc_ho_phap_1 = cloneDef('hsg_thiet_thu', {
      name: 'Tả Huyết Hộ Pháp', level: 18, hp: 4200, exp: 280, isBoss: true, respawnSec: 0
    });
    defs.hmc_ho_phap_2 = cloneDef('hsg_van_dien', {
      name: 'Hữu Ma Hộ Pháp', level: 18, hp: 4200, exp: 280, isBoss: true, respawnSec: 0
    });
    defs.hmc_huyet_co_ma = cloneDef('hsg_giao_chu', {
      name: 'HUYẾT CỔ MA', level: 20, hp: 12000, exp: 900,
      barY: 132, barW: 96, hitRadius: 50, bodyRadius: 24, isBoss: true, respawnSec: 0
    });
  }

  function currentMapId(NS) {
    var sw = NS && NS.SceneWorld;
    return (sw && sw.map && sw.map.data && sw.map.data.id) || '';
  }

  function currentStage(NS) {
    var id = currentMapId(NS);
    if (id === MAP1) return 1;
    if (id === MAP2) return 2;
    if (id === MAP3) return 3;
    if (id === MAP4) return 4;
    return 0;
  }

  function sendCmd(NS, cmd, args, cb) {
    if (NS && NS.Gateway && typeof NS.Gateway.cmd === 'function') {
      NS.Gateway.cmd(cmd, args || {}, function (ack) {
        if (ack && !ack.ok && ack.why && NS.HUD && NS.HUD.setCaption) {
          NS.HUD.setCaption(ack.why);
          setTimeout(function () { if (NS.HUD && NS.HUD.setCaption) NS.HUD.setCaption(null); }, 2600);
        }
        if (cb) cb(ack);
      });
    }
  }

  // ============================================================================
  // UI ĐĂNG KÝ TẠI NPC NỮ TU TRÔNG MIẾU + CỐT TRUYỆN 4 MÀN
  // ============================================================================
  function openLoreDialog(NS) {
    if (!NS || !NS.HUD || !NS.HUD.openDialog) return;
    var story =
      'HUYẾT MA CỐC — CHIẾN TRƯỜNG VẠN CỔ (4 MÀN ĐỘC LẬP)\n\n' +
      'Hàng vạn năm trước, Nhân giới và Linh giới liên thủ lập Cửu U Huyết Phong Đại Trận phong ấn Huyết Cổ Ma dưới đáy cốc.\n' +
      'Nhưng Huyết Ma Kiếm (đứng đầu Thập Đại Hung Khí) chưa bị phong ấn hoàn toàn — nay nó đang dẫn dụ người sống đi qua 4 màn để nuôi dưỡng Huyết Cổ Ma!\n\n' +
      '• MÀN 1 · Huyết Vụ Lâm: Giữ 2 Ấn Trụ (2s/người, tính riêng, rời trước 2s hủy tiến độ) → Mở Cửa qua Màn 2.\n' +
      '• MÀN 2 · Huyết Trì: Hạ cả 2 Huyết Thú → Hiện Rương Huyết Trì & mở Cửa qua Màn 3.\n' +
      '• MÀN 3 · Phong Ma Điện: Hạ cả 2 Hộ Pháp → Phá Cấm Chế, kích hoạt Trận Pháp Truyền Tống sang Màn 4.\n' +
      '• MÀN 4 · Huyết Ma Địa Uyên: Truyền tống thành công mới thức tỉnh Boss HUYẾT CỔ MA · Hạ Boss rơi 1 trong 5 viên Huyết Ngưng Ngũ Hành!';
    NS.HUD.openDialog('Huyết Ma Cốc', story, {
      choiceOnly: true,
      choices: [
        {
          label: 'Tiến vào Màn 1 · Huyết Vụ Lâm',
          note: 'Đơn độc hoặc cùng Tổ Đội · 15 phút · 4 màn riêng biệt',
          onChoose: function () {
            NS.HUD.closeDialog && NS.HUD.closeDialog();
            sendCmd(NS, 'hmc.vao');
          }
        },
        {
          label: 'Lui bước',
          onChoose: function () { NS.HUD.closeDialog && NS.HUD.closeDialog(); }
        }
      ]
    });
  }

  function buildNpcChoice(NS) {
    return {
      the: true,
      mau: 'huyet',
      label: 'Huyết Ma Cốc',
      icon: 'huyet_ngung_ngu_hanh',
      note: '4 màn riêng biệt · Boss Huyết Cổ Ma · Rơi Huyết Ngưng Ngũ Hành',
      luot: 'Mở tự do · 1–6 người',
      nut: 'Vào Bí Cảnh',
      onChoose: function () {
        NS.HUD && NS.HUD.closeDialog && NS.HUD.closeDialog();
        sendCmd(NS, 'hmc.vao');
      },
      xem: {
        label: 'Cốt truyện & 4 Màn',
        title: 'Xem cốt truyện chiến trường vạn cổ và 4 màn Huyết Ma Cốc',
        onChoose: function () { openLoreDialog(NS); }
      }
    };
  }

  // ============================================================================
  // HUD THEO DÕI 4 MÀN (ĐẶT GỌN NGAY DƯỚI MINIMAP — KHÔNG CHE MINIMAP!)
  // ============================================================================
  var hudEl = null;
  function ensureHudDom(NS) {
    if (hudEl || typeof document === 'undefined') return hudEl;
    var el = document.createElement('div');
    el.id = 'hmc-tracker';
    el.style.cssText =
      'position:fixed;top:194px;right:12px;width:228px;z-index:115;display:none;' +
      'padding:8px 10px;border-radius:11px;font-family:system-ui,-apple-system,sans-serif;' +
      'background:linear-gradient(170deg,rgba(42,10,14,0.92),rgba(18,6,9,0.95));' +
      'border:1px solid rgba(226,88,92,0.68);box-shadow:0 8px 24px rgba(0,0,0,0.62);color:#fce6e6;font-size:11px;pointer-events:auto;';
    el.innerHTML =
      '<div style="display:flex;justify-content:space-between;align-items:center;border-bottom:1px solid rgba(255,140,140,0.22);padding-bottom:4px;margin-bottom:5px;">' +
        '<strong style="color:#ff9e9e;font-size:12px;letter-spacing:0.03em;">⚔ HUYẾT MA CỐC</strong>' +
        '<span id="hmc-clock" style="color:#ffd88a;font-weight:700;font-variant-numeric:tabular-nums;">15:00</span>' +
      '</div>' +
      '<div id="hmc-area" style="color:#ffd08a;font-weight:700;margin-bottom:4px;"></div>' +
      '<div id="hmc-steps" style="display:flex;flex-direction:column;gap:3px;font-size:10.5px;line-height:1.35;"></div>' +
      '<div style="margin-top:7px;display:flex;gap:6px;">' +
        '<button id="hmc-act-btn" type="button" style="display:none;flex:1;padding:5px 7px;border-radius:7px;border:1px solid #ffd078;background:linear-gradient(180deg,#a82424,#621014);color:#fff6de;font-weight:700;font-size:10.5px;cursor:pointer;"></button>' +
        '<button id="hmc-leave-btn" type="button" style="padding:5px 9px;border-radius:7px;border:1px solid rgba(255,170,170,0.38);background:rgba(36,14,18,0.85);color:#f2cccc;font-weight:600;font-size:10.5px;cursor:pointer;">Rời Cốc</button>' +
      '</div>';
    document.body.appendChild(el);

    var leaveBtn = el.querySelector('#hmc-leave-btn');
    if (leaveBtn) leaveBtn.addEventListener('click', function () { sendCmd(NS, 'hmc.roi'); });
    hudEl = el;
    return hudEl;
  }

  function updateHud(NS) {
    var el = ensureHudDom(NS);
    if (!el) return;
    var stg = currentStage(NS);
    if (!stg) {
      el.style.display = 'none';
      return;
    }
    el.style.display = 'block';

    var sec = state.victory && state.exitSec > 0 ? state.exitSec : state.remSec;
    var mm = Math.floor(sec / 60), ss = sec % 60;
    var clk = el.querySelector('#hmc-clock');
    if (clk) clk.textContent = (state.victory ? 'Thoát ' : '') + (mm < 10 ? '0' : '') + mm + ':' + (ss < 10 ? '0' : '') + ss;

    var names = {
      1: 'Màn 1 / 4 · Huyết Vụ Lâm',
      2: 'Màn 2 / 4 · Huyết Trì',
      3: 'Màn 3 / 4 · Phong Ma Điện',
      4: 'Màn 4 / 4 · Huyết Ma Địa Uyên'
    };
    var areaEl = el.querySelector('#hmc-area');
    if (areaEl) areaEl.textContent = names[stg] || 'Huyết Ma Cốc';

    var stepsEl = el.querySelector('#hmc-steps');
    if (stepsEl) {
      var myUid = NS.Gateway && NS.Gateway.selfId ? String(NS.Gateway.selfId) : '';
      var claimed = myUid && state.chestClaimed.indexOf(myUid) >= 0;
      var s1 = state.doorOpen
        ? '<span style="color:#88f0b8;">✓ Màn 1: Cửa qua Màn 2 đã mở!</span>'
        : '<span style="color:#ffd898;">◆ Màn 1: Giữ Ấn Trụ 2s/người (' + state.doorDone + '/' + state.doorReq + ')</span>';
      var s2 = state.chestOpen
        ? '<span style="color:#88f0b8;">✓ Màn 2: Rương ' + (claimed ? '(Đã mở)' : '(Đang hiện!)') + ' · Cửa Màn 3 mở!</span>'
        : '<span style="color:' + (stg >= 2 ? '#ffd898' : '#a88c8c') + ';">◆ Màn 2: Hạ 2 Huyết Thú (' + state.htDead + '/2)</span>';
      var s3 = state.tpReady
        ? '<span style="color:#88f0b8;">✓ Màn 3: Trận Truyền Tống đã kích hoạt!</span>'
        : '<span style="color:' + (stg >= 3 ? '#ffd898' : '#a88c8c') + ';">◆ Màn 3: Hạ 2 Hộ Pháp (' + state.hpDead + '/2)</span>';
      var s4 = state.bossDead
        ? '<span style="color:#88f0b8;">✓ Màn 4: Đã hạ HUYẾT CỔ MA!</span>'
        : state.bossAwake
          ? '<span style="color:#ff7e7e;font-weight:700;">⚔ Màn 4: Đánh bại HUYẾT CỔ MA!</span>'
          : '<span style="color:#a88c8c;">◆ Màn 4: Truyền tống để thức tỉnh Boss</span>';
      stepsEl.innerHTML = s1 + s2 + s3 + s4;
    }

    var actBtn = el.querySelector('#hmc-act-btn');
    var p = NS.SceneWorld && NS.SceneWorld.player;
    if (actBtn && p) {
      var myUid2 = NS.Gateway && NS.Gateway.selfId ? String(NS.Gateway.selfId) : '';
      if (stg === 1 && state.doorOpen) {
        actBtn.style.display = 'block';
        actBtn.textContent = 'Qua Màn 2 · Huyết Trì [E]';
        actBtn.onclick = function () { sendCmd(NS, 'hmc.qua_man_2'); };
      } else if (stg === 2 && state.chestOpen && Math.hypot(p.x - CHEST.x, p.y - CHEST.y) <= 120 && state.chestClaimed.indexOf(myUid2) < 0) {
        actBtn.style.display = 'block';
        actBtn.textContent = 'Mở Rương Huyết Trì [E]';
        actBtn.onclick = function () { sendCmd(NS, 'hmc.mo_ruong'); };
      } else if (stg === 2 && state.chestOpen) {
        actBtn.style.display = 'block';
        actBtn.textContent = 'Qua Màn 3 · Phong Ma Điện [E]';
        actBtn.onclick = function () { sendCmd(NS, 'hmc.qua_man_3'); };
      } else if (stg === 3 && state.tpReady) {
        actBtn.style.display = 'block';
        actBtn.textContent = 'Truyền Tống Màn 4 [E]';
        actBtn.onclick = function () { sendCmd(NS, 'hmc.truyen_tong'); };
      } else if (stg === 4 && state.bossDead) {
        actBtn.style.display = 'block';
        actBtn.textContent = 'Về Miếu Hoang [E]';
        actBtn.onclick = function () { sendCmd(NS, 'hmc.roi'); };
      } else {
        actBtn.style.display = 'none';
      }
    }
  }

  // ============================================================================
  // ĐỒ HỌA TỪNG MÀN: ẤN TRỤ KHẮC RUNE, CỔNG QUA MÀN, HỒ MÁU, TRẬN PHÁP, ĐẠI TRẬN
  // ============================================================================
  function drawOrnatePillar(ctx, NS, x, y, label, completed, holdObj, nowSec) {
    ctx.save();
    ctx.translate(x, y);
    var pulse = 0.72 + 0.28 * Math.sin(nowSec * 3.8);

    // Vòng cảm ứng đứng giữ 2 giây
    ctx.fillStyle = completed ? 'rgba(42,188,128,0.18)' : (holdObj ? 'rgba(255,202,72,0.24)' : 'rgba(198,32,46,0.16)');
    ctx.beginPath();
    ctx.ellipse(0, 6, 54, 27, 0, 0, TWO_PI);
    ctx.fill();

    ctx.strokeStyle = completed ? 'rgba(112,255,186,0.92)' : (holdObj ? 'rgba(255,226,112,0.98)' : 'rgba(248,92,98,0.72)');
    ctx.lineWidth = holdObj ? 2.6 : 1.8;
    ctx.setLineDash(completed ? [] : [7, 5]);
    ctx.beginPath();
    ctx.ellipse(0, 6, 54, 27, 0, 0, TWO_PI);
    ctx.stroke();
    ctx.setLineDash([]);

    // Đế đá bậc thang
    ctx.fillStyle = '#341e22';
    ctx.fillRect(-16, -2, 32, 10);
    ctx.strokeStyle = '#6c3a40';
    ctx.lineWidth = 1.2;
    ctx.strokeRect(-16, -2, 32, 10);

    // Trụ đá cổ khắc phù văn phát sáng
    ctx.fillStyle = '#241418';
    ctx.fillRect(-11, -34, 22, 33);
    ctx.strokeStyle = completed ? '#78ffbe' : (holdObj ? '#ffe278' : '#b8424c');
    ctx.lineWidth = 1.6;
    ctx.strokeRect(-11, -34, 22, 33);

    // Phù văn giữa thân trụ
    ctx.fillStyle = completed ? '#8affca' : (holdObj ? '#ffdf70' : '#ff5664');
    ctx.globalAlpha = pulse;
    ctx.fillRect(-2, -28, 4, 18);
    ctx.fillRect(-6, -22, 12, 3);
    ctx.fillRect(-5, -15, 10, 3);

    // Viên linh châu lơ lửng trên đỉnh trụ
    var orbY = -44 + Math.sin(nowSec * 4) * 2.5;
    var gOrb = ctx.createRadialGradient(0, orbY, 1, 0, orbY, 15);
    gOrb.addColorStop(0, '#ffffff');
    gOrb.addColorStop(0.35, completed ? 'rgba(104,255,182,0.9)' : (holdObj ? 'rgba(255,222,102,0.95)' : 'rgba(255,68,78,0.9)'));
    gOrb.addColorStop(1, 'rgba(0,0,0,0)');
    ctx.globalAlpha = 1;
    ctx.fillStyle = gOrb;
    ctx.beginPath();
    ctx.arc(0, orbY, 15, 0, TWO_PI);
    ctx.fill();

    // Vòng tiến độ giữ 2 giây ngay trên đỉnh trụ khi đang đứng giữ
    if (holdObj && holdObj.ms > 0) {
      var pct = clamp01(holdObj.ms / (holdObj.req || 2000));
      ctx.strokeStyle = 'rgba(18,8,10,0.88)';
      ctx.lineWidth = 6;
      ctx.beginPath();
      ctx.arc(0, -64, 16, 0, TWO_PI);
      ctx.stroke();

      ctx.strokeStyle = '#ffdf6b';
      ctx.lineWidth = 4;
      ctx.beginPath();
      ctx.arc(0, -64, 16, -Math.PI * 0.5, -Math.PI * 0.5 + TWO_PI * pct);
      ctx.stroke();

      if (NS.Pixel) {
        NS.Pixel.text(ctx, 0, -61, (holdObj.ms / 1000).toFixed(1) + 's', '#fff8ce', '#1a0608', '700 9px ' + NS.Pixel.MAP_FONT, 'center');
      }
    }

    if (NS.Pixel) {
      NS.Pixel.text(ctx, 0, 26, label + (completed ? ' ✓' : ' (Giữ 2s)'), completed ? '#90ffc8' : '#ffd8a8', '#140608', '700 9.5px ' + NS.Pixel.MAP_FONT, 'center');
    }
    ctx.restore();
  }

  function drawStagePortalGate(ctx, NS, x, y, unlocked, labelOpen, labelLocked, nowSec) {
    ctx.save();
    ctx.translate(x, y);
    var pulse = 0.72 + 0.28 * Math.sin(nowSec * 4.2);

    // Hai trụ cổng đá cổ
    ctx.fillStyle = '#2a161a';
    ctx.fillRect(-46, -46, 14, 52);
    ctx.fillRect(32, -46, 14, 52);
    ctx.fillRect(-50, -54, 100, 12);
    ctx.strokeStyle = unlocked ? '#ffd26a' : '#8a323c';
    ctx.lineWidth = 1.6;
    ctx.strokeRect(-46, -46, 14, 52);
    ctx.strokeRect(32, -46, 14, 52);
    ctx.strokeRect(-50, -54, 100, 12);

    if (unlocked) {
      // Cổng xoáy sáng mời bước qua màn tiếp theo!
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      var g = ctx.createRadialGradient(0, -18, 4, 0, -18, 38);
      g.addColorStop(0, 'rgba(255,244,188,' + (0.9 * pulse).toFixed(3) + ')');
      g.addColorStop(0.45, 'rgba(255,96,74,0.62)');
      g.addColorStop(1, 'rgba(120,12,24,0)');
      ctx.fillStyle = g;
      ctx.beginPath();
      ctx.ellipse(0, -18, 34, 28, 0, 0, TWO_PI);
      ctx.fill();

      ctx.strokeStyle = 'rgba(255,232,148,0.88)';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.ellipse(0, -18, 24, 20, nowSec * 1.6, 0, Math.PI * 1.4);
      ctx.stroke();
      ctx.restore();
    } else {
      // Màn chắn phong ấn đỏ khóa chặt cửa
      ctx.fillStyle = 'rgba(182,22,36,' + (0.36 * pulse).toFixed(3) + ')';
      ctx.fillRect(-32, -42, 64, 46);
      ctx.strokeStyle = 'rgba(255,126,112,0.82)';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(-32, -32); ctx.lineTo(32, -8);
      ctx.moveTo(-32, -8);  ctx.lineTo(32, -32);
      ctx.stroke();
    }

    if (NS.Pixel) {
      NS.Pixel.text(ctx, 0, -60, unlocked ? labelOpen : labelLocked, unlocked ? '#ffe896' : '#f29e9e', '#1a0406', '700 10px ' + NS.Pixel.MAP_FONT, 'center');
    }
    ctx.restore();
  }

  function drawBloodChest(ctx, NS, x, y, claimed, nowSec) {
    ctx.save();
    ctx.translate(x, y);
    var glow = 0.72 + 0.28 * Math.sin(nowSec * 4.2);

    if (!claimed) {
      var g = ctx.createRadialGradient(0, 0, 2, 0, 0, 42);
      g.addColorStop(0, 'rgba(255,216,108,' + (0.62 * glow).toFixed(3) + ')');
      g.addColorStop(0.55, 'rgba(220,52,58,0.24)');
      g.addColorStop(1, 'rgba(220,52,58,0)');
      ctx.fillStyle = g;
      ctx.beginPath();
      ctx.arc(0, 0, 42, 0, TWO_PI);
      ctx.fill();
    }

    ctx.fillStyle = claimed ? '#3a2224' : '#741620';
    ctx.fillRect(-18, -13, 36, 24);
    ctx.strokeStyle = claimed ? '#8f7468' : '#ffd268';
    ctx.lineWidth = 2;
    ctx.strokeRect(-18, -13, 36, 24);
    ctx.fillStyle = claimed ? '#6b564c' : '#ffe28c';
    ctx.fillRect(-18, -3, 36, 3);
    ctx.fillRect(-3, -6, 6, 9);

    if (NS.Pixel) {
      NS.Pixel.text(ctx, 0, -22, claimed ? 'Rương Huyết Trì (Đã nhận)' : '✦ Rương Huyết Trì [E] ✦', claimed ? '#bfa8a8' : '#ffe48a', '#180608', '700 10px ' + NS.Pixel.MAP_FONT, 'center');
    }
    ctx.restore();
  }

  function drawTeleportArray(ctx, NS, x, y, active, nowSec) {
    ctx.save();
    ctx.translate(x, y);
    var rot = active ? nowSec * 1.45 : nowSec * 0.14;
    var r = 52;

    var g = ctx.createRadialGradient(0, 0, 4, 0, 0, r * 1.38);
    g.addColorStop(0, active ? 'rgba(255,112,84,0.62)' : 'rgba(92,34,46,0.24)');
    g.addColorStop(0.65, active ? 'rgba(218,36,56,0.26)' : 'rgba(42,14,22,0.12)');
    g.addColorStop(1, 'rgba(0,0,0,0)');
    ctx.fillStyle = g;
    ctx.beginPath();
    ctx.ellipse(0, 0, r * 1.38, r * 0.72, 0, 0, TWO_PI);
    ctx.fill();

    ctx.save();
    ctx.scale(1, 0.56);
    ctx.rotate(rot);
    ctx.strokeStyle = active ? '#ffbe68' : 'rgba(176,84,96,0.48)';
    ctx.lineWidth = active ? 2.5 : 1.5;
    ctx.beginPath();
    ctx.arc(0, 0, r, 0, TWO_PI);
    ctx.stroke();

    ctx.strokeStyle = active ? '#ff5460' : 'rgba(130,54,66,0.42)';
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    for (var i = 0; i < 6; i++) {
      var a1 = (i * TWO_PI) / 6;
      var a2 = ((i + 2) * TWO_PI) / 6;
      ctx.moveTo(Math.cos(a1) * r * 0.88, Math.sin(a1) * r * 0.88);
      ctx.lineTo(Math.cos(a2) * r * 0.88, Math.sin(a2) * r * 0.88);
    }
    ctx.stroke();
    ctx.restore();

    if (active) {
      var colG = ctx.createLinearGradient(0, 0, 0, -88);
      colG.addColorStop(0, 'rgba(255,204,112,0.62)');
      colG.addColorStop(1, 'rgba(255,82,76,0)');
      ctx.fillStyle = colG;
      ctx.fillRect(-20, -88, 40, 88);
    }

    if (NS.Pixel) {
      var lbl = active ? '✦ Truyền Tống Sang Màn 4 · Địa Uyên [E] ✦' : 'Trận Pháp Phong Ma (Cấm Chế · Hạ 2 Hộ Pháp: ' + state.hpDead + '/2)';
      NS.Pixel.text(ctx, 0, -46, lbl, active ? '#ffe896' : '#d2989e', '#1a0608', '700 10px ' + NS.Pixel.MAP_FONT, 'center');
    }
    ctx.restore();
  }

  function drawAbyssSealAndSword(ctx, NS, x, y, bossAwake, bossDead, nowSec) {
    ctx.save();
    ctx.translate(x, y);

    var r = 152;
    var pulse = 0.72 + 0.28 * Math.sin(nowSec * 3.0);
    ctx.save();
    ctx.scale(1, 0.56);
    ctx.rotate(nowSec * (bossAwake && !bossDead ? 0.85 : 0.24));

    ctx.strokeStyle = bossDead ? 'rgba(130,224,186,0.48)' : ('rgba(232,42,58,' + (0.72 * pulse).toFixed(3) + ')');
    ctx.lineWidth = 3.2;
    ctx.beginPath();
    ctx.arc(0, 0, r, 0, TWO_PI);
    ctx.stroke();

    ctx.strokeStyle = bossDead ? 'rgba(180,250,220,0.34)' : 'rgba(255,186,96,0.52)';
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.arc(0, 0, r * 0.74, 0, TWO_PI);
    ctx.stroke();

    for (var i = 0; i < 9; i++) {
      var a = (i * TWO_PI) / 9;
      ctx.beginPath();
      ctx.moveTo(Math.cos(a) * r * 0.74, Math.sin(a) * r * 0.74);
      ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r);
      ctx.stroke();
    }
    ctx.restore();

    if (!bossAwake || bossDead) {
      var hoverY = -36 + Math.sin(nowSec * 3.2) * 6;
      if (swordLoaded) {
        ctx.save();
        ctx.translate(0, hoverY);
        var gS = ctx.createRadialGradient(0, 0, 2, 0, 0, 48);
        gS.addColorStop(0, bossDead ? 'rgba(140,210,190,0.35)' : 'rgba(255,46,56,0.65)');
        gS.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.fillStyle = gS;
        ctx.beginPath();
        ctx.arc(0, 0, 48, 0, TWO_PI);
        ctx.fill();
        ctx.drawImage(swordImg, -24, -48, 48, 96);
        ctx.restore();
      }
      if (NS.Pixel) {
        NS.Pixel.text(
          ctx, 0, hoverY - 54,
          bossDead ? 'Huyết Ma Kiếm (Đã Trấn Áp)' : '⚔ Huyết Ma Kiếm · Thập Đại Hung Khí ⚔',
          bossDead ? '#9ef0ce' : '#ff8c8c', '#180406', '700 10px ' + NS.Pixel.MAP_FONT, 'center'
        );
      }
    }
    ctx.restore();
  }

  function drawBossSkills(ctx, camX, camY) {
    var t = nowMs();
    for (var i = activeSkills.length - 1; i >= 0; i--) {
      var sk = activeSkills[i];
      if (t >= sk.endMs) { activeSkills.splice(i, 1); continue; }
      var pre = t < sk.hitMs;
      var prog = pre ? clamp01((t - sk.startMs) / Math.max(1, sk.hitMs - sk.startMs)) : clamp01((t - sk.hitMs) / Math.max(1, sk.endMs - sk.hitMs));

      for (var j = 0; j < sk.pts.length; j++) {
        var pt = sk.pts[j];
        var sx = Math.round(pt.x - camX);
        var sy = Math.round(pt.y - camY);
        ctx.save();
        ctx.translate(sx, sy);
        if (pre) {
          ctx.fillStyle = 'rgba(220,28,44,' + (0.14 + 0.22 * prog).toFixed(3) + ')';
          ctx.beginPath();
          ctx.ellipse(0, 0, sk.r, sk.r * 0.56, 0, 0, TWO_PI);
          ctx.fill();
          ctx.strokeStyle = 'rgba(255,112,96,0.94)';
          ctx.lineWidth = 2;
          ctx.beginPath();
          ctx.ellipse(0, 0, sk.r, sk.r * 0.56, 0, 0, TWO_PI);
          ctx.stroke();
          ctx.strokeStyle = 'rgba(255,224,132,0.88)';
          ctx.lineWidth = 1.6;
          ctx.beginPath();
          ctx.ellipse(0, 0, sk.r * prog, sk.r * 0.56 * prog, 0, 0, TWO_PI);
          ctx.stroke();
        } else {
          var fade = 1 - prog;
          ctx.globalCompositeOperation = 'lighter';
          var g = ctx.createRadialGradient(0, 0, 2, 0, 0, sk.r * 1.15);
          g.addColorStop(0, 'rgba(255,232,168,' + (0.88 * fade).toFixed(3) + ')');
          g.addColorStop(0.45, 'rgba(242,42,56,' + (0.74 * fade).toFixed(3) + ')');
          g.addColorStop(1, 'rgba(120,8,20,0)');
          ctx.fillStyle = g;
          ctx.beginPath();
          ctx.ellipse(0, 0, sk.r * (0.9 + 0.25 * prog), sk.r * 0.62 * (0.9 + 0.25 * prog), 0, 0, TWO_PI);
          ctx.fill();
          ctx.fillStyle = 'rgba(255,78,86,' + (0.58 * fade).toFixed(3) + ')';
          ctx.fillRect(-sk.r * 0.22, -sk.r * 1.35 * fade, sk.r * 0.44, sk.r * 1.35 * fade);
        }
        ctx.restore();
      }
    }
  }

  function drawTopBossBar(ctx, NS, boss) {
    if (!boss || boss.dead || !ctx || !ctx.canvas) return;
    var cw = ctx.canvas.width / (window.devicePixelRatio || 1);
    var barW = Math.min(340, cw - 120);
    if (barW < 140) return;
    var x = Math.round((cw - barW) / 2);
    var y = 18;
    var pct = boss.hpMax > 0 ? clamp01(boss.hp / boss.hpMax) : 0;

    ctx.save();
    ctx.fillStyle = 'rgba(22,6,10,0.88)';
    ctx.fillRect(x - 6, y - 4, barW + 12, 34);
    ctx.strokeStyle = '#e04852';
    ctx.lineWidth = 1.5;
    ctx.strokeRect(x - 6, y - 4, barW + 12, 34);

    ctx.fillStyle = '#380e14';
    ctx.fillRect(x, y + 14, barW, 10);
    var g = ctx.createLinearGradient(x, 0, x + barW, 0);
    g.addColorStop(0, '#9e1020');
    g.addColorStop(0.55, '#e8303e');
    g.addColorStop(1, '#ff8e5c');
    ctx.fillStyle = g;
    ctx.fillRect(x, y + 14, Math.round(barW * pct), 10);

    if (NS.Pixel) {
      NS.Pixel.text(ctx, Math.round(cw / 2), y + 9, '⚔ BOSS CUỐI · HUYẾT CỔ MA ⚔', '#ffd894', '#1a0406', '700 11px ' + NS.Pixel.MAP_FONT, 'center');
      NS.Pixel.text(ctx, Math.round(cw / 2), y + 22, Math.max(0, Math.round(boss.hp)) + ' / ' + Math.round(boss.hpMax) + ' (' + Math.round(pct * 100) + '%)', '#fff6ec', '#1a0406', '700 9px ' + NS.Pixel.MAP_FONT, 'center');
    }
    ctx.restore();
  }

  function renderHmcStageOverlay(NS, ctx, camX, camY, nowSec) {
    var stg = currentStage(NS);
    if (!stg) return;
    applyShake(ctx);

    var cw = ctx.canvas.width / (window.devicePixelRatio || 1);
    var ch = ctx.canvas.height / (window.devicePixelRatio || 1);

    // 1. Khí huyết & tàn lửa chiến trường vạn cổ
    ctx.save();
    var vig = ctx.createRadialGradient(cw * 0.5, ch * 0.5, Math.min(cw, ch) * 0.26, cw * 0.5, ch * 0.5, Math.max(cw, ch) * 0.72);
    vig.addColorStop(0, 'rgba(60,6,12,0)');
    vig.addColorStop(1, stg === 4 ? 'rgba(68,4,10,0.44)' : 'rgba(54,5,12,0.34)');
    ctx.fillStyle = vig;
    ctx.fillRect(0, 0, cw, ch);

    for (var pi = 0; pi < particles.length; pi++) {
      var pt = particles[pi];
      var px = ((pt.x + Math.sin(nowSec * 0.8 + pt.ph) * 18) - camX);
      var py = ((pt.y + ((nowSec * pt.vy) % (ROWS * TILE)) + ROWS * TILE) % (ROWS * TILE)) - camY;
      if (px < -10 || px > cw + 10 || py < -10 || py > ch + 10) continue;
      ctx.fillStyle = (pi % 3 === 0) ? 'rgba(255,204,116,0.55)' : 'rgba(232,52,66,0.52)';
      ctx.fillRect(Math.round(px), Math.round(py), pt.sz, pt.sz);
    }
    ctx.restore();

    // 2. Render đúng nội dung riêng của từng Màn 1..4
    if (stg === 1) {
      var hold1 = null, hold2 = null;
      for (var i = 0; i < (state.holds || []).length; i++) {
        if (state.holds[i].pillar === 1) hold1 = state.holds[i];
        if (state.holds[i].pillar === 2) hold2 = state.holds[i];
      }
      var p1Done = state.doorOpen || state.doorKeys.indexOf('solo_p1') >= 0 || state.doorDone >= 2;
      var p2Done = state.doorOpen || state.doorKeys.indexOf('solo_p2') >= 0 || state.doorDone >= 2;

      drawOrnatePillar(ctx, NS, Math.round(PILLAR1.x - camX), Math.round(PILLAR1.y - camY), 'Ấn Trụ Tả', p1Done, hold1, nowSec);
      drawOrnatePillar(ctx, NS, Math.round(PILLAR2.x - camX), Math.round(PILLAR2.y - camY), 'Ấn Trụ Hữu', p2Done, hold2, nowSec);
      drawStagePortalGate(
        ctx, NS,
        Math.round(GATE.x - camX), Math.round(GATE.y - camY),
        state.doorOpen,
        '✦ Cửa Qua Màn 2 · Huyết Trì [Bước vào / E] ✦',
        'Cửa Phong Ấn Khóa (' + state.doorDone + '/' + state.doorReq + ' Ấn Trụ)',
        nowSec
      );
    } else if (stg === 2) {
      // Nhuộm đỏ 4 hồ nước Huyết Trì cho đúng không khí Ao Máu!
      ctx.save();
      ctx.fillStyle = 'rgba(136,12,24,0.56)';
      var pools = [[6, 6, 9, 4], [22, 6, 9, 4], [6, 16, 9, 4], [22, 16, 9, 4]];
      for (var k = 0; k < pools.length; k++) {
        var pl = pools[k];
        ctx.fillRect(Math.round(pl[0] * TILE - camX), Math.round(pl[1] * TILE - camY), pl[2] * TILE, pl[3] * TILE);
      }
      ctx.restore();

      if (state.chestOpen) {
        var myUid = NS.Gateway && NS.Gateway.selfId ? String(NS.Gateway.selfId) : '';
        var claimed = myUid && state.chestClaimed.indexOf(myUid) >= 0;
        drawBloodChest(ctx, NS, Math.round(CHEST.x - camX), Math.round(CHEST.y - camY), claimed, nowSec);
      }
      drawStagePortalGate(
        ctx, NS,
        Math.round(GATE.x - camX), Math.round(GATE.y - camY),
        state.chestOpen,
        '✦ Cửa Qua Màn 3 · Phong Ma Điện [Bước vào / E] ✦',
        'Cửa Qua Màn 3 Khóa (Hạ 2 Huyết Thú: ' + state.htDead + '/2)',
        nowSec
      );
    } else if (stg === 3) {
      drawTeleportArray(ctx, NS, Math.round(TP_ARR.x - camX), Math.round(TP_ARR.y - camY), state.tpReady, nowSec);
    } else if (stg === 4) {
      drawAbyssSealAndSword(ctx, NS, Math.round(ABYSS_C.x - camX), Math.round(ABYSS_C.y - camY), state.bossAwake, state.bossDead, nowSec);
      drawBossSkills(ctx, camX, camY);
      if (state.bossAwake && !state.bossDead && NS.SceneWorld && NS.SceneWorld.enemies) {
        for (var m = 0; m < NS.SceneWorld.enemies.length; m++) {
          var mob = NS.SceneWorld.enemies[m];
          if (mob && mob.type === 'hmc_huyet_co_ma' && !mob.dead) {
            drawTopBossBar(ctx, NS, mob);
            break;
          }
        }
      }
      if (state.bossDead) {
        drawStagePortalGate(
          ctx, NS,
          Math.round(EXIT_PT.x - camX), Math.round(EXIT_PT.y - camY),
          true,
          '✦ Cổng Thoát Về Miếu Hoang [E] ✦',
          '',
          nowSec
        );
      }
    }

    updateHud(NS);
  }

  // ============================================================================
  // KHỞI TẠO & GẮN HOOK VÀO CLIENT ENGINE
  // ============================================================================
  function installHuyetMaCoc(passedNS) {
    var NS = passedNS || window.__ns_;
    if (!NS || NS.__huyetMaCocInstalled) return;
    NS.__huyetMaCocInstalled = true;
    preloadAssets();

    // 1. Đăng ký đầy đủ 4 MapData riêng biệt (`huyet_ma_coc_1..4`) + bọc `MapData.get`
    if (NS.MapData) {
      var maps = {};
      maps[MAP1] = buildStage1Map();
      maps[MAP2] = buildStage2Map();
      maps[MAP3] = buildStage3Map();
      maps[MAP4] = buildStage4Map();
      for (var i = 0; i < ALL_MAPS.length; i++) {
        var mid = ALL_MAPS[i];
        NS.MapData[mid] = maps[mid];
        NS.MapData[mid.toUpperCase()] = maps[mid];
      }
      if (typeof NS.MapData.get === 'function' && !NS.MapData.__hmcGetWrapped) {
        NS.MapData.__hmcGetWrapped = true;
        var origGet = NS.MapData.get;
        NS.MapData.get = function (id) {
          var low = id ? String(id).toLowerCase() : '';
          if (maps[low]) return maps[low];
          return origGet.apply(NS.MapData, arguments);
        };
      }
    }
    registerEnemyDefs(NS);

    // 2. Export API cho Nữ Tu Trông Miếu & Gateway (`case "hmc":`)
    NS.HuyetMaCocUI = {
      ALL_MAPS: ALL_MAPS,
      state: state,
      choice: function () { return buildNpcChoice(NS); },
      openLore: function () { openLoreDialog(NS); },
      onGoi: function (pkt) {
        if (!pkt) return;
        if (pkt.op === 'state') {
          state.runId = pkt.runId || '';
          state.remSec = Number(pkt.remSec) || 0;
          state.exitSec = Number(pkt.exitSec) || 0;
          state.doorOpen = !!pkt.doorOpen;
          state.doorDone = Number(pkt.doorDone) || 0;
          state.doorReq = Number(pkt.doorReq) || 2;
          state.doorKeys = Array.isArray(pkt.doorKeys) ? pkt.doorKeys : [];
          state.holds = Array.isArray(pkt.holds) ? pkt.holds : [];
          state.htDead = Number(pkt.htDead) || 0;
          state.chestOpen = !!pkt.chestOpen;
          state.chestClaimed = Array.isArray(pkt.chestClaimed) ? pkt.chestClaimed : [];
          state.hpDead = Number(pkt.hpDead) || 0;
          state.tpReady = !!pkt.tpReady;
          state.bossAwake = !!pkt.bossAwake;
          state.bossDead = !!pkt.bossDead;
          state.tpUids = Array.isArray(pkt.tpUids) ? pkt.tpUids : [];
          state.victory = !!pkt.victory;
          updateHud(NS);
        } else if (pkt.op === 'skill') {
          var t = nowMs();
          var delay = Math.max(400, Number(pkt.delayMs) || 1400);
          activeSkills.push({
            key: pkt.key || 'huyet_ma_kiem_tram',
            name: pkt.name || 'Huyết Ma Kiếm Trảm',
            r: Number(pkt.r) || 58,
            startMs: t,
            hitMs: t + delay,
            endMs: t + delay + 620,
            pts: Array.isArray(pkt.pts) ? pkt.pts : []
          });
          addShake(pkt.key === 'huyet_hai_phe_hon' ? 11 : 6, 480);
          if (NS.HUD && NS.HUD.setCaption && pkt.name) {
            NS.HUD.setCaption('⚔ Huyết Cổ Ma thi triển: ' + pkt.name + '!');
            setTimeout(function () { if (NS.HUD && NS.HUD.setCaption) NS.HUD.setCaption(null); }, 1800);
          }
        }
      }
    };

    // 3. Hook render môi trường 4 màn
    if (NS.GiaoLong && typeof NS.GiaoLong.draw === 'function') {
      var origGL = NS.GiaoLong.draw;
      NS.GiaoLong.draw = function (ctx, camX, camY, time) {
        origGL.apply(NS.GiaoLong, arguments);
        try {
          if (currentStage(NS) > 0) {
            renderHmcStageOverlay(NS, ctx, camX, camY, Number(time) || (nowMs() / 1000));
          } else if (hudEl && hudEl.style.display !== 'none') {
            hudEl.style.display = 'none';
          }
        } catch (_) {}
      };
    }

    // 4. Hook render Boss cuối HUYẾT CỔ MA (2x2 pixel-art sprite sheet)
    if (NS.Enemy && typeof NS.Enemy.draw === 'function') {
      var origEnemyDraw = NS.Enemy.draw;
      NS.Enemy.draw = function (e, ctx, camX, camY, nowSec) {
        if (!e || e.type !== 'hmc_huyet_co_ma' || !bossLoaded) {
          return origEnemyDraw.apply(NS.Enemy, arguments);
        }
        if (e.dead) return;

        var sx = Math.round(e.x - camX);
        var sy = Math.round(e.y - camY);
        var enraged = e.hpMax > 0 && (e.hp / e.hpMax) <= 0.50;

        var frameIdx = 0;
        if (activeSkills.length > 0) {
          var sk = activeSkills[activeSkills.length - 1];
          frameIdx = (sk.key === 'huyet_ma_kiem_tram') ? 2 : 3;
        } else if (e.state === 'attack') {
          frameIdx = 2;
        } else {
          frameIdx = (Math.floor(nowSec * 2.4) % 2);
        }

        var col = frameIdx % 2;
        var row = Math.floor(frameIdx / 2);
        var drawW = 136, drawH = 136;
        var bob = Math.sin(nowSec * 3.2) * 4;

        ctx.save();
        var gFoot = ctx.createRadialGradient(sx, sy - 4, 4, sx, sy - 4, enraged ? 64 : 48);
        gFoot.addColorStop(0, enraged ? 'rgba(255,48,58,0.68)' : 'rgba(204,28,44,0.52)');
        gFoot.addColorStop(1, 'rgba(120,0,16,0)');
        ctx.fillStyle = gFoot;
        ctx.beginPath();
        ctx.ellipse(sx, sy - 4, enraged ? 64 : 48, enraged ? 28 : 22, 0, 0, TWO_PI);
        ctx.fill();

        ctx.translate(sx, Math.round(sy + bob));
        if (e.dir < 0) ctx.scale(-1, 1);
        ctx.imageSmoothingEnabled = false;
        ctx.drawImage(bossImg, col * 256, row * 256, 256, 256, -Math.round(drawW / 2), -drawH + 14, drawW, drawH);
        ctx.restore();

        if (NS.Pixel) {
          var bw = 96, bx = sx - 48, by = sy - 128;
          var pct = e.hpMax > 0 ? clamp01(e.hp / e.hpMax) : 0;
          NS.Pixel.r(ctx, bx - 1, by - 1, bw + 2, 7, '#22060a');
          NS.Pixel.r(ctx, bx, by, bw, 5, '#4a1218');
          NS.Pixel.r(ctx, bx, by, Math.round(bw * pct), 5, enraged ? '#ff4636' : '#e0283c');
          NS.Pixel.text(ctx, sx, by - 6, enraged ? '⚔ HUYẾT CỔ MA · CUỒNG NỘ ⚔' : 'BOSS · HUYẾT CỔ MA', enraged ? '#ffeb82' : '#ff9c9c', '#1c0406', '700 11px ' + NS.Pixel.MAP_FONT, 'center');
        }
      };
    }

    // 5. Phím [E] tương tác nhanh theo từng màn (Qua Màn 2 / Mở Rương / Qua Màn 3 / Truyền Tống Màn 4 / Về Miếu Hoang)
    if (typeof window !== 'undefined' && !window.__hmcKeyHooked) {
      window.__hmcKeyHooked = true;
      window.addEventListener('keydown', function (ev) {
        if (!ev || (ev.key !== 'e' && ev.key !== 'E')) return;
        if (ev.target && (ev.target.tagName === 'INPUT' || ev.target.tagName === 'TEXTAREA')) return;
        var stg = currentStage(NS);
        if (!stg) return;
        var p = NS.SceneWorld && NS.SceneWorld.player;
        if (!p) return;

        if (stg === 1 && state.doorOpen && Math.hypot(p.x - GATE.x, p.y - GATE.y) <= 130) {
          sendCmd(NS, 'hmc.qua_man_2');
        } else if (stg === 2 && state.chestOpen) {
          if (Math.hypot(p.x - CHEST.x, p.y - CHEST.y) <= 120) sendCmd(NS, 'hmc.mo_ruong');
          else if (Math.hypot(p.x - GATE.x, p.y - GATE.y) <= 130) sendCmd(NS, 'hmc.qua_man_3');
        } else if (stg === 3 && state.tpReady && Math.hypot(p.x - TP_ARR.x, p.y - TP_ARR.y) <= 140) {
          sendCmd(NS, 'hmc.truyen_tong');
        } else if (stg === 4 && state.bossDead && Math.hypot(p.x - EXIT_PT.x, p.y - EXIT_PT.y) <= 130) {
          sendCmd(NS, 'hmc.roi');
        }
      });
    }
  }

  window.__initHuyetMaCoc = installHuyetMaCoc;
  preloadAssets();

  var tries = 0;
  var timer = setInterval(function () {
    tries++;
    if (window.__ns_ && window.__ns_.MapData && window.__ns_.ENEMY_DEFS) {
      installHuyetMaCoc(window.__ns_);
      clearInterval(timer);
    } else if (tries > 150) {
      clearInterval(timer);
    }
  }, 150);
})();

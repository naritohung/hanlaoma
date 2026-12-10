/* ============================================================================
 * THẦN THÚ · XÍCH LONG — 12-FRAME FLYING & SKILL-CASTING DRAGON ENGINE
 * - Sprite-sheet 12 frame (4x3, mỗi ô 480x360):
 *   `assets/sprites/mob/xich_long_sheet_v2.png?v=xls4`
 *   - Hàng 0 (F0..F3): Idle đứng oai vệ, Idle nâng cánh, Bước A, Bước B
 *   - Hàng 1 (F4..F7): Chồm 2 chân gầm há miệng (F4), Đập cánh vồ xuống (F5),
 *                      Khạc hỏa diễm quét ngang (F6), Vồ vuốt đánh thường (F7)
 *   - Hàng 2 (F8..F11): Bay vỗ cánh LÊN (F8), Bay vỗ cánh XUỐNG (F9),
 *                       Bay cúi đầu phun biển lửa xuống đất A/B (F10, F11)
 * - 3 hoạt ảnh chiêu thức đặc trưng đồng bộ trực tiếp với `BossSkillEngine.cs`:
 *   1. `sky_inferno` (Xích Long Đằng Không · Phần Địa — diện rộng nhất 228px):
 *      Rồng cất cánh bay lên cao, vỗ cánh gồng lửa rồi phun cột biển lửa thẳng
 *      xuống đốt toàn bộ mặt Đài Long Uyên (3 đợt sóng lửa), sau đó hạ cánh!
 *   2. `sweep_breath` (Xích Long Phần Thiên):
 *      Chồm người gầm tụ hỏa (F4) -> hạ thấp khạc luồng hỏa diễm quét ngang 90° (F6).
 *   3. `ring_blast` (Long Dực Phần Chấn) & `stalking_eruptions` (Viêm Trụ Truy Hồn):
 *      Chồm 2 chân sau bung cánh gầm trời (F4) -> đập cánh tạo vòng bão lửa (F5).
 * - Khử hoàn toàn nhấp nháy: 100% đục, đồng bộ FPS game (`nowSec`), làm mượt tốc độ/hướng.
 * ============================================================================ */
(function () {
  'use strict';

  var TWO_PI = Math.PI * 2;
  var SHEET_SRC = 'assets/sprites/mob/xich_long_sheet_v2.png?v=xls4';
  var COLS = 4;
  var CELL_W = 480;
  var CELL_H = 360;
  var DRAW_W = 304;
  var DRAW_H = 228;
  var BAR_Y = 208;

  // Neo vẽ từng hàng (Row 0 & 1 neo theo chân dưới; Row 2 bay trên không neo tâm thân)
  function getFrameAnchor(f) {
    if (f >= 8) return { ax: 0.50, ay: 0.56 };
    if (f === 4 || f === 5) return { ax: 0.50, ay: 0.92 };
    if (f === 6) return { ax: 0.51, ay: 0.90 };
    return { ax: 0.44, ay: 0.91 };
  }

  // Tọa độ tương đối mắt (ex, ey) & miệng (mx, my) theo tỉ lệ DRAW_W/DRAW_H tính từ neo khi quay TRÁI
  var FRAME_POINTS = [
    { ex: -0.22, ey: -0.55, mx: -0.26, my: -0.50 }, // F0: Idle đứng
    { ex: -0.22, ey: -0.57, mx: -0.26, my: -0.52 }, // F1: Idle nâng cánh
    { ex: -0.24, ey: -0.52, mx: -0.28, my: -0.47 }, // F2: Bước A
    { ex: -0.24, ey: -0.53, mx: -0.28, my: -0.48 }, // F3: Bước B
    { ex: -0.22, ey: -0.56, mx: -0.25, my: -0.49 }, // F4: Chồm gầm há miệng
    { ex: -0.25, ey: -0.49, mx: -0.28, my: -0.42 }, // F5: Đập cánh vồ xuống
    { ex: -0.34, ey: -0.42, mx: -0.37, my: -0.34 }, // F6: Khạc lửa quét ngang
    { ex: -0.25, ey: -0.47, mx: -0.29, my: -0.42 }, // F7: Vồ vuốt đánh thường
    { ex: -0.34, ey: -0.04, mx: -0.38, my:  0.02 }, // F8: Bay cánh LÊN
    { ex: -0.31, ey: -0.10, mx: -0.35, my: -0.04 }, // F9: Bay cánh XUỐNG
    { ex: -0.34, ey:  0.14, mx: -0.35, my:  0.23 }, // F10: Bay phun lửa xuống A
    { ex: -0.34, ey:  0.16, mx: -0.35, my:  0.25 }  // F11: Bay phun lửa xuống B
  ];

  var IDLE_SEQ = [0, 1];
  var WALK_SEQ = [0, 2, 1, 3];
  var FLY_FLAP_SEQ = [8, 9];
  var FLY_BREATH_SEQ = [10, 11];
  var STRIKE_SEQ = [4, 7, 7, 2];

  var sheetImg = null;
  var sheetLoaded = false;

  function preloadAssets() {
    if (sheetImg || typeof Image === 'undefined') return;
    sheetImg = new Image();
    sheetImg.onload = function () { sheetLoaded = true; };
    sheetImg.src = SHEET_SRC;
  }

  function makeEmbers(seed) {
    var list = [];
    for (var i = 0; i < 20; i++) {
      var s = Math.sin(seed * 13.7 + i * 7.3) * 43758.5453;
      var r1 = s - Math.floor(s);
      var s2 = Math.sin(seed * 29.1 + i * 11.9) * 43758.5453;
      var r2 = s2 - Math.floor(s2);
      list.push({
        ox: (r1 - 0.5) * 212,
        oy: -24 - r2 * 144,
        vx: (r2 - 0.5) * 22,
        vy: -(28 + r1 * 36),
        phase: r1,
        sz: r2 > 0.58 ? 3 : 2
      });
    }
    return list;
  }

  function getState(e, nowSec) {
    if (!e._xl) {
      var seed = Math.random() * 100;
      e._xl = {
        seed: seed,
        hx: e.x,
        hy: e.y,
        lastSrvX: e.x,
        lastSrvY: e.y,
        smoothSpeed: 0,
        isMoving: false,
        stopHoldUntil: 0,
        dir: (e.dir || -1) < 0 ? -1 : 1,
        dirLockUntil: 0,
        frame: 0,
        walkPhase: 0,
        hoverY: 0,
        roar: 0,
        chet: -1,
        lastT: nowSec,
        lastFlinchAt: -10,
        embers: makeEmbers(seed),
        mieng: null,
        // Trạng thái kỹ năng đồng bộ với BossSkillEngine.cs
        actKind: '',       // 'sky_inferno' | 'sweep_breath' | 'wing_slam' | 'stalk_roar' | 'strike'
        actStart: 0,
        actWindEnd: 0,
        actBreathEnd: 0,
        actEnd: 0,
        actTx: e.x,
        actTy: e.y,
        actR: 220,
        actAng: Math.PI,
        actSweepDir: 1,
        actHwDeg: 45,
        shockwaves: []
      };
    }
    return e._xl;
  }

  function queueSkillAnim(e, pkt) {
    if (!e || !pkt || pkt.__xlQueued) return;
    pkt.__xlQueued = true;
    e._xlPendingSkill = pkt;
  }

  function triggerSkillAnim(e, pkt, nowSec) {
    if (!e || e.dead) return;
    var st = getState(e, nowSec);
    var mk = (pkt && pkt.mk) || '';
    var sk = (pkt && pkt.sk) || 'basic_strike';
    if (sk === 'mob_hop' || mk === 'mob_hop') return;

    var ox = (pkt && isFinite(+pkt.x) && +pkt.x !== 0) ? +pkt.x : st.hx;
    var oy = (pkt && isFinite(+pkt.y) && +pkt.y !== 0) ? +pkt.y : st.hy;
    var tx = (pkt && isFinite(+pkt.tx) && +pkt.tx !== 0) ? +pkt.tx : ox;
    var ty = (pkt && isFinite(+pkt.ty) && +pkt.ty !== 0) ? +pkt.ty : oy;
    var dx = tx - ox;
    if (Math.abs(dx) > 6 && mk !== 'sky_inferno') {
      st.dir = dx > 0 ? 1 : -1;
      st.dirLockUntil = nowSec + 0.45;
    }

    var windSec = Math.max(0.2, ((pkt && +pkt.w) || 0) / 1000);
    var angRad = (pkt && isFinite(+pkt.ang))
      ? (+pkt.ang / 1000.0)
      : Math.atan2((ty - oy) * 2.0, dx || (st.dir >= 0 ? 1 : -1));

    st.actTx = tx;
    st.actTy = ty;
    st.actR = Math.max(80, (pkt && +pkt.r) || 180);
    st.actAng = angRad;
    st.actSweepDir = (pkt && +pkt.sd) < 0 ? -1 : 1;
    st.actHwDeg = Math.max(20, (pkt && +pkt.hw) || 45);

    if (mk === 'sky_inferno') {
      // HOẠT ẢNH 1 (CHIÊU DIỆN RỘNG NHẤT): Bay lên cao -> phun biển lửa xuống đất -> hạ cánh!
      var waves = Math.max(2, (pkt && +pkt.cnt) || 3);
      var breathDur = (waves - 1) * 0.44 + 0.65; // ~1.53s phun lửa liên tục xuống mặt đài
      var landDur = 0.52;
      st.actKind = 'sky_inferno';
      st.actStart = nowSec;
      st.actWindEnd = nowSec + windSec;
      st.actBreathEnd = st.actWindEnd + breathDur;
      st.actEnd = st.actBreathEnd + landDur;

      // Sóng cất cánh + 3 sóng biển lửa + sóng hạ cánh
      st.shockwaves.push({ t0: nowSec + 0.14, dur: 0.55, maxR: 120, col: '255,148,42', x: st.hx, y: st.hy });
      for (var wv = 0; wv < waves; wv++) {
        st.shockwaves.push({
          t0: st.actWindEnd + wv * 0.44,
          dur: 0.72,
          maxR: st.actR,
          col: wv === 0 ? '255,216,92' : '255,96,24',
          x: tx,
          y: ty
        });
      }
      st.shockwaves.push({ t0: st.actEnd - 0.12, dur: 0.50, maxR: 130, col: '255,130,36', x: st.hx, y: st.hy });
    } else if (mk === 'sweep_breath') {
      // HOẠT ẢNH 2: Chồm người gầm tụ hỏa -> hạ thấp khạc luồng hỏa diễm quét ngang 90°!
      st.actKind = 'sweep_breath';
      st.actStart = nowSec;
      st.actWindEnd = nowSec + windSec;
      st.actBreathEnd = st.actWindEnd + 1.05;
      st.actEnd = st.actBreathEnd;
      st.shockwaves.push({ t0: st.actWindEnd, dur: 0.60, maxR: 115, col: '255,112,28', x: ox, y: oy });
    } else if (mk === 'ring_blast') {
      // HOẠT ẢNH 3: Chồm 2 chân sau gầm trời bung cánh -> đập cánh bùng vòng bão lửa!
      st.actKind = 'wing_slam';
      st.actStart = nowSec;
      st.actWindEnd = nowSec + windSec;
      st.actBreathEnd = st.actWindEnd + 0.85;
      st.actEnd = st.actBreathEnd;
      st.shockwaves.push({ t0: st.actWindEnd, dur: 0.70, maxR: st.actR, col: '255,144,38', x: tx, y: ty });
      st.shockwaves.push({ t0: st.actWindEnd + 0.14, dur: 0.65, maxR: st.actR * 0.82, col: '255,222,108', x: tx, y: ty });
    } else if (mk === 'stalking_step' || mk === 'stalking_eruptions') {
      // HOẠT ẢNH 3B: Chồm người gầm gọi cột lửa đuổi chân (chỉ làm mới nếu chưa đang gầm)
      if (st.actKind !== 'sky_inferno' && nowSec >= st.actEnd - 0.25) {
        st.actKind = 'stalk_roar';
        st.actStart = nowSec;
        st.actWindEnd = nowSec + Math.min(0.55, windSec);
        st.actBreathEnd = st.actWindEnd + 0.65;
        st.actEnd = st.actBreathEnd;
      }
    } else {
      // Đòn đánh thường cận chiến: chồm vồ vuốt lửa
      if (st.actKind === 'sky_inferno' && nowSec < st.actEnd) return;
      st.actKind = 'strike';
      st.actStart = nowSec;
      st.actWindEnd = nowSec + Math.min(0.18, windSec);
      st.actBreathEnd = st.actWindEnd + 0.56;
      st.actEnd = st.actBreathEnd;
    }

    while (st.shockwaves.length > 10) st.shockwaves.shift();
  }

  function getPointWorld(st, frameIdx, propX, propY) {
    var pt = FRAME_POINTS[frameIdx] || FRAME_POINTS[0];
    var flip = st.dir >= 0 ? -1 : 1;
    var aerialOffset = frameIdx >= 8 ? -DRAW_H * 0.35 : 0;
    return {
      x: st.hx + pt[propX] * DRAW_W * flip,
      y: st.hy - st.hoverY + aerialOffset + pt[propY] * DRAW_H
    };
  }

  function getMouthWorldPos(st) {
    var p = getPointWorld(st, st.frame, 'mx', 'my');
    p.ms = (typeof performance !== 'undefined' ? performance.now() : Date.now());
    return p;
  }

  function drawOverlayUI(NS, e, st, ctx, camX, camY, nowSec) {
    var oldX = e.x, oldY = e.y, oldType = e.type;
    if (NS.GiaoLong) NS.GiaoLong.dangVe = true;
    e.x = st.hx;
    e.y = st.hy - st.hoverY;
    e.type = '__xich_long_ui';
    try {
      if (NS.Enemy && NS.Enemy.draw) NS.Enemy.draw(e, ctx, camX, camY, nowSec);
    } finally {
      e.x = oldX;
      e.y = oldY;
      e.type = oldType;
      if (NS.GiaoLong) NS.GiaoLong.dangVe = false;
    }
  }

  function drawCell(ctx, frameIdx, drawX, drawY) {
    var col = frameIdx % COLS;
    var row = (frameIdx / COLS) | 0;
    ctx.drawImage(
      sheetImg,
      col * CELL_W, row * CELL_H, CELL_W, CELL_H,
      drawX, drawY, DRAW_W, DRAW_H
    );
  }

  // Hiệu ứng móng vuốt rạch lửa khi đánh thường hoặc đập cánh
  function drawClawSlashVFX(ctx, sx, sy, facingRight, progress, outAlpha) {
    if (progress <= 0 || progress >= 1) return;
    var a = Math.sin(progress * Math.PI) * outAlpha;
    var dir = facingRight ? 1 : -1;
    var cx = sx + dir * (DRAW_W * 0.28 + progress * 22);
    var cy = sy - DRAW_H * 0.16;

    ctx.save();
    ctx.translate(cx, cy);
    if (!facingRight) ctx.scale(-1, 1);
    ctx.globalCompositeOperation = 'lighter';

    for (var s = -1; s <= 1; s++) {
      var offY = s * 14;
      var rad = 38 + (1 - Math.abs(s)) * 10;
      ctx.beginPath();
      ctx.arc(-8, offY, rad, -0.95 + progress * 0.35, 0.72 + progress * 0.25);
      ctx.strokeStyle = 'rgba(255, 76, 18, ' + (0.65 * a).toFixed(3) + ')';
      ctx.lineWidth = 8 - Math.abs(s) * 2;
      ctx.lineCap = 'round';
      ctx.stroke();

      ctx.strokeStyle = 'rgba(255, 236, 148, ' + (0.90 * a).toFixed(3) + ')';
      ctx.lineWidth = 2.6;
      ctx.stroke();
    }
    ctx.restore();
  }

  // Hiệu ứng bão cánh lửa hai bên khi đập cánh (`Long Dực Phần Chấn`)
  function drawWingGustVFX(ctx, sx, sy, progress, outAlpha) {
    if (progress <= 0 || progress >= 1) return;
    var env = Math.sin(progress * Math.PI) * outAlpha;
    var spread = 48 + progress * 115;

    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    for (var side = -1; side <= 1; side += 2) {
      ctx.beginPath();
      ctx.arc(sx + side * (spread * 0.45), sy - 26, spread * 0.62,
        side > 0 ? -0.95 : Math.PI - 0.85,
        side > 0 ?  0.85 : Math.PI + 0.95);
      ctx.strokeStyle = 'rgba(255, 118, 28, ' + (0.68 * env).toFixed(3) + ')';
      ctx.lineWidth = 10 * (1 - progress * 0.5);
      ctx.lineCap = 'round';
      ctx.stroke();

      ctx.strokeStyle = 'rgba(255, 240, 165, ' + (0.85 * env).toFixed(3) + ')';
      ctx.lineWidth = 3.2 * (1 - progress * 0.4);
      ctx.stroke();
    }
    ctx.restore();
  }

  // Hiệu ứng luồng lửa quét ngang 90° (`Xích Long Phần Thiên`)
  function drawSweepBreathVFX(ctx, mx, my, st, progress, nowSec, outAlpha) {
    if (progress <= 0 || progress >= 1) return;
    var env = Math.sin(progress * Math.PI) * outAlpha;
    var halfRad = (st.actHwDeg * Math.PI) / 180;
    var sweepU = -1 + 2 * progress;
    var curAng = st.actAng + st.actSweepDir * sweepU * halfRad * 0.82;
    var dx = Math.cos(curAng);
    var dy = Math.sin(curAng) * 0.55;
    var len = (118 + 62 * env) * (0.94 + 0.06 * Math.sin(nowSec * 28));
    var tx = mx + dx * len;
    var ty = my + dy * len;
    var perpX = -dy;
    var perpY = dx;
    var wEnd = 36 + 18 * env;

    ctx.save();
    ctx.globalCompositeOperation = 'lighter';

    var grad = ctx.createLinearGradient(mx, my, tx, ty);
    grad.addColorStop(0, 'rgba(255, 252, 210, ' + (0.94 * env).toFixed(3) + ')');
    grad.addColorStop(0.32, 'rgba(255, 142, 28, ' + (0.78 * env).toFixed(3) + ')');
    grad.addColorStop(0.74, 'rgba(228, 38, 12, ' + (0.48 * env).toFixed(3) + ')');
    grad.addColorStop(1, 'rgba(180, 14, 6, 0)');

    ctx.fillStyle = grad;
    ctx.beginPath();
    ctx.moveTo(mx + perpX * 6, my + perpY * 6);
    ctx.lineTo(tx + perpX * wEnd, ty + perpY * wEnd);
    ctx.lineTo(tx + dx * 16, ty + dy * 16);
    ctx.lineTo(tx - perpX * wEnd, ty - perpY * wEnd);
    ctx.lineTo(mx - perpX * 6, my - perpY * 6);
    ctx.closePath();
    ctx.fill();

    // Lõi lửa sáng rực
    ctx.strokeStyle = 'rgba(255, 248, 195, ' + (0.82 * env).toFixed(3) + ')';
    ctx.lineWidth = 10 + 4 * env;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(mx, my);
    ctx.lineTo(mx + dx * len * 0.62, my + dy * len * 0.62);
    ctx.stroke();

    // Tàn lửa bắn dọc theo tia lửa
    for (var i = 0; i < 10; i++) {
      var u = ((nowSec * 3.2 + i * 0.11) % 1);
      var jitter = Math.sin(i * 5.3 + nowSec * 16) * wEnd * 0.65 * u;
      var px = mx + dx * (len * u * 1.05) + perpX * jitter;
      var py = my + dy * (len * u * 1.05) + perpY * jitter;
      var sa = (1 - u) * env;
      ctx.fillStyle = i % 2 === 0
        ? 'rgba(255, 244, 165, ' + sa.toFixed(3) + ')'
        : 'rgba(255, 92, 24, ' + sa.toFixed(3) + ')';
      ctx.fillRect(Math.round(px), Math.round(py), 3, 3);
    }
    ctx.restore();
  }

  // HIỆU ỨNG ĐẠI CHIÊU: CỘT BIỂN LỬA PHUN TỪ TRÊN TRỜI XUỐNG ĐẤT (`Xích Long Đằng Không · Phần Địa`)
  // Tách 2 lớp: Ground Inferno (vẽ DƯỚI thân rồng bay) & Downward Breath Column (từ miệng rồng xuống đất!)
  function drawSkyInfernoGround(ctx, gx, gy, rad, progress, nowSec, outAlpha) {
    if (progress <= 0 || progress >= 1) return;
    var env = Math.min(1, progress * 4.5) * Math.min(1, (1 - progress) * 4.0) * outAlpha;
    var sweepX = Math.sin(progress * Math.PI * 2.5) * (rad * 0.32);
    var sweepY = Math.cos(progress * Math.PI * 2.0) * (rad * 0.12);
    var rx = rad * (0.88 + 0.12 * Math.sin(nowSec * 14));
    var ry = rx * 0.48;

    ctx.save();
    ctx.globalCompositeOperation = 'lighter';

    // 1. Biển dung nham cháy rực toàn bộ mặt Đài Long Uyên (r = 228px)
    var sea = ctx.createRadialGradient(gx + sweepX * 0.5, gy + sweepY * 0.5, 16, gx, gy, rx);
    sea.addColorStop(0, 'rgba(255, 246, 170, ' + (0.68 * env).toFixed(3) + ')');
    sea.addColorStop(0.32, 'rgba(255, 118, 22, ' + (0.50 * env).toFixed(3) + ')');
    sea.addColorStop(0.72, 'rgba(208, 32, 10, ' + (0.34 * env).toFixed(3) + ')');
    sea.addColorStop(1, 'rgba(150, 10, 6, 0)');
    ctx.fillStyle = sea;
    ctx.beginPath();
    ctx.ellipse(gx, gy, rx, ry, 0, 0, TWO_PI);
    ctx.fill();

    // 2. Viền lửa rực xoay quanh toàn chu vi 228px
    ctx.strokeStyle = 'rgba(255, 174, 48, ' + (0.72 * env).toFixed(3) + ')';
    ctx.lineWidth = 3.2;
    ctx.beginPath();
    ctx.ellipse(gx, gy, rx * 0.96, ry * 0.96, 0, 0, TWO_PI);
    ctx.stroke();

    // 3. 14 ngọn lửa lớn bùng cháy rải khắp mặt đài bị thiêu đốt
    for (var fi = 0; fi < 14; fi++) {
      var ang = (fi / 14) * TWO_PI + nowSec * 0.45;
      var distMul = 0.28 + ((fi * 37) % 66) / 100;
      var fx = gx + Math.cos(ang) * rx * distMul;
      var fy = gy + Math.sin(ang) * ry * distMul;
      var fh = (22 + ((fi * 19) % 24)) * (0.8 + 0.25 * Math.sin(nowSec * 15 + fi)) * env;
      var fw = 12 + (fi % 4) * 3;

      var fg = ctx.createLinearGradient(fx, fy + 4, fx, fy - fh);
      fg.addColorStop(0, 'rgba(255, 248, 185, ' + (0.85 * env).toFixed(3) + ')');
      fg.addColorStop(0.45, 'rgba(255, 106, 20, ' + (0.72 * env).toFixed(3) + ')');
      fg.addColorStop(1, 'rgba(210, 22, 8, 0)');
      ctx.fillStyle = fg;
      ctx.beginPath();
      ctx.moveTo(fx - fw, fy + 2);
      ctx.quadraticCurveTo(fx - fw * 0.35 + Math.sin(nowSec * 12 + fi) * 5, fy - fh * 0.65, fx, fy - fh);
      ctx.quadraticCurveTo(fx + fw * 0.35 + Math.cos(nowSec * 12 + fi) * 5, fy - fh * 0.65, fx + fw, fy + 2);
      ctx.closePath();
      ctx.fill();
    }

    ctx.restore();
    return { ix: gx + sweepX, iy: gy + sweepY };
  }

  function drawSkyInfernoBeam(ctx, mx, my, ix, iy, progress, nowSec, outAlpha) {
    if (progress <= 0 || progress >= 1) return;
    var env = Math.min(1, progress * 5.0) * Math.min(1, (1 - progress) * 4.5) * outAlpha;
    var dx = ix - mx;
    var dy = iy - my;
    var dist = Math.max(20, Math.hypot(dx, dy));
    var nx = -dy / dist;
    var ny = dx / dist;
    var pulse = 1 + 0.10 * Math.sin(nowSec * 32);
    var wTop = 10 * pulse;
    var wBot = 62 * pulse;

    ctx.save();
    ctx.globalCompositeOperation = 'lighter';

    // Luồng biển lửa khổng lồ đổ thẳng từ hàm rồng xuống mặt đài
    var bg = ctx.createLinearGradient(mx, my, ix, iy);
    bg.addColorStop(0, 'rgba(255, 255, 225, ' + (0.95 * env).toFixed(3) + ')');
    bg.addColorStop(0.28, 'rgba(255, 182, 54, ' + (0.86 * env).toFixed(3) + ')');
    bg.addColorStop(0.70, 'rgba(255, 86, 18, ' + (0.76 * env).toFixed(3) + ')');
    bg.addColorStop(1, 'rgba(220, 28, 10, ' + (0.38 * env).toFixed(3) + ')');

    ctx.fillStyle = bg;
    ctx.beginPath();
    ctx.moveTo(mx + nx * wTop, my + ny * wTop);
    ctx.lineTo(ix + nx * wBot, iy + ny * wBot);
    ctx.lineTo(ix - nx * wBot, iy - ny * wBot);
    ctx.lineTo(mx - nx * wTop, my - ny * wTop);
    ctx.closePath();
    ctx.fill();

    // Lõi trắng vàng nóng chảy ở chính giữa cột lửa
    var core = ctx.createLinearGradient(mx, my, ix, iy);
    core.addColorStop(0, 'rgba(255, 255, 240, ' + (0.96 * env).toFixed(3) + ')');
    core.addColorStop(0.55, 'rgba(255, 224, 128, ' + (0.72 * env).toFixed(3) + ')');
    core.addColorStop(1, 'rgba(255, 140, 32, 0)');
    ctx.fillStyle = core;
    ctx.beginPath();
    ctx.moveTo(mx + nx * (wTop * 0.55), my + ny * (wTop * 0.55));
    ctx.lineTo(ix + nx * (wBot * 0.36), iy + ny * (wBot * 0.36));
    ctx.lineTo(ix - nx * (wBot * 0.36), iy - ny * (wBot * 0.36));
    ctx.lineTo(mx - nx * (wTop * 0.55), my - ny * (wTop * 0.55));
    ctx.closePath();
    ctx.fill();

    // Quầng nổ ngay điểm chạm mặt đài + tia lửa bắn tung tóe
    var hitG = ctx.createRadialGradient(ix, iy, 6, ix, iy, 76 * pulse);
    hitG.addColorStop(0, 'rgba(255, 252, 210, ' + (0.92 * env).toFixed(3) + ')');
    hitG.addColorStop(0.42, 'rgba(255, 122, 24, ' + (0.68 * env).toFixed(3) + ')');
    hitG.addColorStop(1, 'rgba(210, 24, 8, 0)');
    ctx.fillStyle = hitG;
    ctx.beginPath();
    ctx.ellipse(ix, iy, 76 * pulse, 36 * pulse, 0, 0, TWO_PI);
    ctx.fill();

    // Các hạt lửa đổ ào ạt từ miệng xuống đất
    for (var i = 0; i < 14; i++) {
      var u = (nowSec * 3.8 + i / 14) % 1;
      var spread = (Math.sin(i * 7.1 + nowSec * 14) * (wTop + (wBot - wTop) * u) * 0.72);
      var px = mx + dx * u + nx * spread;
      var py = my + dy * u + ny * spread;
      var pa = Math.sin(u * Math.PI) * env;
      ctx.fillStyle = i % 3 === 0
        ? 'rgba(255, 250, 195, ' + pa.toFixed(3) + ')'
        : 'rgba(255, 112, 24, ' + pa.toFixed(3) + ')';
      ctx.fillRect(Math.round(px), Math.round(py), 4, 4);
    }
    ctx.restore();
  }

  function drawWingedDragon(NS, e, st, ctx, camX, camY, nowSec, quality) {
    // Tiêu thụ gói kỹ năng đang chờ bằng ĐÚNG đồng hồ nowSec của vòng lặp vẽ (khử 100% lệch clock!)
    if (e._xlPendingSkill) {
      var pendingPkt = e._xlPendingSkill;
      e._xlPendingSkill = null;
      triggerSkillAnim(e, pendingPkt, nowSec);
    }

    var rawDt = nowSec - st.lastT;
    var dt = rawDt > 0 ? Math.min(0.08, rawDt) : 0;
    st.lastT = nowSec;

    // 1. Nội suy vị trí mượt & bộ lọc vận tốc (chống giật theo gói tin server)
    var inAction = !e.dead && nowSec < st.actEnd;
    var isSkyUlt = inAction && st.actKind === 'sky_inferno';
    var targetX = isSkyUlt ? st.actTx : e.x;
    var targetY = isSkyUlt ? st.actTy : e.y;

    var moveDx = targetX - st.hx;
    var moveDy = targetY - st.hy;
    if (dt > 0) {
      var lerpRate = isSkyUlt ? 4.5 : 11;
      var lerpA = Math.min(1, dt * lerpRate);
      var stepX = moveDx * lerpA;
      var stepY = moveDy * lerpA;
      st.hx += stepX;
      st.hy += stepY;

      var instSpeed = isSkyUlt ? 0 : (Math.hypot(stepX, stepY) / dt);
      st.smoothSpeed += (instSpeed - st.smoothSpeed) * Math.min(1, dt * 7);

      if (!e.dead && !isSkyUlt && st.smoothSpeed > 14) {
        st.isMoving = true;
        st.stopHoldUntil = nowSec + 0.24;
      } else if (e.dead || isSkyUlt || (st.smoothSpeed < 6 && nowSec > st.stopHoldUntil)) {
        st.isMoving = false;
      }

      if (!isSkyUlt && nowSec >= st.dirLockUntil) {
        var srvDx = e.x - st.lastSrvX;
        if (Math.abs(srvDx) > 3.5) {
          var wantDir = srvDx > 0 ? 1 : -1;
          if (wantDir !== st.dir) {
            st.dir = wantDir;
            st.dirLockUntil = nowSec + 0.28;
          }
          st.lastSrvX = e.x;
          st.lastSrvY = e.y;
        } else if (e.dir && !inAction && !st.isMoving) {
          var wantSrvDir = e.dir < 0 ? -1 : 1;
          if (wantSrvDir !== st.dir) {
            st.dir = wantSrvDir;
            st.dirLockUntil = nowSec + 0.28;
          }
        }
      }
    }

    var moving = !e.dead && st.isMoving;

    // Fallback nhẹ nếu server báo attack/telegraph ngoài onSkill
    var serverAtk = !e.dead && e.state === 'attack';
    if (serverAtk && nowSec >= st.actEnd + 0.22) {
      st.actKind = 'strike';
      st.actStart = nowSec;
      st.actWindEnd = nowSec + 0.14;
      st.actBreathEnd = nowSec + 0.68;
      st.actEnd = st.actBreathEnd;
    }

    // 2. Tính toán độ cao bay (`hoverY`) & chọn frame (0..11) đồng bộ FPS game
    inAction = !e.dead && nowSec < st.actEnd;
    var inWindup = inAction && nowSec < st.actWindEnd;
    var inBreath = inAction && nowSec >= st.actWindEnd && nowSec < st.actBreathEnd;
    var inLand = inAction && nowSec >= st.actBreathEnd;

    var windDur = Math.max(0.15, st.actWindEnd - st.actStart);
    var windProg = inWindup ? Math.min(1, Math.max(0, (nowSec - st.actStart) / windDur)) : 0;
    var execDur = Math.max(0.20, st.actBreathEnd - st.actWindEnd);
    var execProg = inBreath ? Math.min(1, Math.max(0, (nowSec - st.actWindEnd) / execDur)) : 0;
    var landDur = Math.max(0.20, st.actEnd - st.actBreathEnd);
    var landProg = inLand ? Math.min(1, Math.max(0, (nowSec - st.actBreathEnd) / landDur)) : 0;

    var targetFrame = 0;
    var roarTarget = 0;
    var targetHoverY = 0;

    if (inAction && st.actKind === 'sky_inferno') {
      // === HOẠT ẢNH 1: BAY LÊN TRỜI PHUN BIỂN LỬA XUỐNG ĐẤT ===
      if (inWindup) {
        roarTarget = 0.85;
        if (windProg < 0.20) {
          // Chồm mình lấy đà cất cánh
          targetFrame = 4;
          targetHoverY = (windProg / 0.20) * 18;
        } else {
          // Cất cánh bay vọt lên cao + vỗ cánh mạnh (F8 <-> F9)
          var riseU = Math.min(1, (windProg - 0.20) / 0.48);
          var easeRise = 1 - Math.pow(1 - riseU, 3);
          targetHoverY = 18 + easeRise * 106 + Math.sin(nowSec * 6.5) * 6;
          targetFrame = FLY_FLAP_SEQ[Math.floor((nowSec - st.actStart) * 4.8) % FLY_FLAP_SEQ.length];
        }
      } else if (inBreath) {
        // Lơ lửng cao trên không, cúi đầu há miệng phun cột lửa xuống toàn Đài Long Uyên!
        roarTarget = 1.0;
        targetHoverY = 124 + Math.sin(nowSec * 7.5) * 5;
        targetFrame = FLY_BREATH_SEQ[Math.floor((nowSec - st.actWindEnd) * 4.2) % FLY_BREATH_SEQ.length];
      } else {
        // Hạ cánh uy lực xuống mặt đài
        roarTarget = 0.35 * (1 - landProg);
        var descEase = 1 - Math.pow(landProg, 2.2);
        targetHoverY = 124 * descEase;
        targetFrame = landProg < 0.72
          ? FLY_FLAP_SEQ[Math.floor((nowSec - st.actBreathEnd) * 5.0) % FLY_FLAP_SEQ.length]
          : 5;
      }
    } else if (inAction && st.actKind === 'sweep_breath') {
      // === HOẠT ẢNH 2: CHỒM NGƯỜI GẦM TỤ LỬA -> KHẠC LỬA QUÉT NGANG 90° ===
      targetHoverY = 0;
      if (inWindup) {
        roarTarget = 0.85;
        targetFrame = 4;
      } else {
        roarTarget = 1.0;
        targetFrame = 6;
      }
    } else if (inAction && (st.actKind === 'wing_slam' || st.actKind === 'stalk_roar')) {
      // === HOẠT ẢNH 3: CHỒM 2 CHÂN SAU GẦM TRỜI -> ĐẬP CÁNH BÃO LỬA ===
      targetHoverY = 0;
      if (inWindup) {
        roarTarget = 0.88;
        targetFrame = 4;
      } else {
        roarTarget = 1.0;
        targetFrame = execProg < 0.72 ? 5 : 0;
      }
    } else if (inAction && st.actKind === 'strike') {
      // Đòn đánh thường vồ vuốt lửa
      targetHoverY = 0;
      roarTarget = 0.75;
      if (inWindup) targetFrame = 4;
      else targetFrame = STRIKE_SEQ[Math.min(STRIKE_SEQ.length - 1, Math.floor(execProg * STRIKE_SEQ.length))];
    } else if (moving) {
      targetHoverY = 0;
      roarTarget = 0.08;
      if (dt > 0) st.walkPhase += dt * Math.min(7.2, Math.max(5.0, 5.2 + st.smoothSpeed * 0.018));
      targetFrame = WALK_SEQ[Math.floor(st.walkPhase) % WALK_SEQ.length];
    } else {
      targetHoverY = 0;
      roarTarget = 0;
      targetFrame = IDLE_SEQ[Math.floor((nowSec + st.seed * 0.1) * 1.65) % IDLE_SEQ.length];
    }

    st.frame = targetFrame;
    if (dt > 0) {
      st.hoverY += (targetHoverY - st.hoverY) * Math.min(1, dt * 14);
      st.roar += (roarTarget - st.roar) * Math.min(1, dt * 8);
    } else {
      st.hoverY = targetHoverY;
    }

    var outAlpha = 1;
    if (e.dead) {
      if (st.chet < 0) st.chet = nowSec;
      var deadAge = nowSec - st.chet;
      if (deadAge >= 1.45) return 0;
      outAlpha = Math.max(0, 1 - deadAge / 1.45);
      st.hoverY *= outAlpha;
    } else {
      st.chet = -1;
    }

    st.mieng = getMouthWorldPos(st);

    var sx = Math.round(st.hx - camX);
    var sy = Math.round(st.hy - camY);
    var facingRight = st.dir >= 0;
    var t = nowSec + st.seed;
    var altFrac = Math.min(1, st.hoverY / 128);

    ctx.save();
    ctx.globalAlpha = outAlpha;

    // 3. Bóng đổ trên mặt Đài Long Uyên (thu nhỏ mượt khi rồng bay lên cao!)
    var shadowScale = 1 - altFrac * 0.34;
    ctx.fillStyle = 'rgba(16, 4, 4, ' + (0.46 - altFrac * 0.14).toFixed(3) + ')';
    ctx.beginPath();
    ctx.ellipse(sx, sy + 2, (88 + st.roar * 10) * shadowScale, (23 + st.roar * 3) * shadowScale, 0, 0, TWO_PI);
    ctx.fill();

    // 4. Lớp mặt đất: Hào quang, Vòng phù văn, Sóng xung kích & BIỂN LỬA ĐẠI CHIÊU (vẽ DƯỚI thân rồng!)
    var skyHitPt = null;
    if (quality > 0) {
      var auraPulse = 0.78 + 0.22 * Math.sin(t * 2.8) + st.roar * 0.45;
      ctx.globalCompositeOperation = 'lighter';
      var auraR = 104 + st.roar * 24;
      var ag = ctx.createRadialGradient(sx, sy - 4, 10, sx, sy - 4, auraR);
      ag.addColorStop(0, 'rgba(255, 132, 38, ' + (0.18 * auraPulse).toFixed(3) + ')');
      ag.addColorStop(0.55, 'rgba(204, 28, 16, ' + (0.11 * auraPulse).toFixed(3) + ')');
      ag.addColorStop(1, 'rgba(160, 12, 8, 0)');
      ctx.fillStyle = ag;
      ctx.beginPath();
      ctx.ellipse(sx, sy - 4, auraR, auraR * 0.34, 0, 0, TWO_PI);
      ctx.fill();

      // Biển lửa cháy rực trên mặt đất khi Xích Long bay phun lửa xuống
      if (inBreath && st.actKind === 'sky_inferno') {
        var gx = Math.round(st.actTx - camX);
        var gy = Math.round(st.actTy - camY);
        skyHitPt = drawSkyInfernoGround(ctx, gx, gy, st.actR, execProg, nowSec, outAlpha);
      }

      // Vòng pháp trận 6 điểm phù văn xoay dưới đài khi gồng chiêu
      if (inWindup && (st.actKind === 'sky_inferno' || st.actKind === 'wing_slam' || st.actKind === 'sweep_breath')) {
        var ringBase = st.actKind === 'sky_inferno' ? st.actR * 0.65 : 92;
        var ringR = ringBase + 24 * windProg;
        ctx.strokeStyle = 'rgba(255, 186, 62, ' + (0.64 * outAlpha).toFixed(3) + ')';
        ctx.lineWidth = 2.4;
        ctx.beginPath();
        ctx.ellipse(sx, sy, ringR, ringR * 0.38, 0, 0, TWO_PI);
        ctx.stroke();

        for (var ri = 0; ri < 6; ri++) {
          var ang = nowSec * 2.6 + (ri * TWO_PI) / 6;
          var rx = sx + Math.cos(ang) * ringR;
          var ry = sy + Math.sin(ang) * ringR * 0.38;
          ctx.fillStyle = 'rgba(255, 244, 175, ' + (0.85 * outAlpha).toFixed(3) + ')';
          ctx.beginPath();
          ctx.arc(rx, ry, 3.2, 0, TWO_PI);
          ctx.fill();
        }
      }

      // Sóng xung kích hỏa diễm lan trên mặt đài
      for (var swi = st.shockwaves.length - 1; swi >= 0; swi--) {
        var sw = st.shockwaves[swi];
        var swAge = nowSec - sw.t0;
        if (swAge < 0) continue;
        if (swAge >= sw.dur) { st.shockwaves.splice(swi, 1); continue; }
        var u = swAge / sw.dur;
        var eased = 1 - (1 - u) * (1 - u);
        var curR = 26 + sw.maxR * eased;
        var swA = (1 - u) * 0.78 * outAlpha;
        var swx = Math.round((sw.x || st.hx) - camX);
        var swy = Math.round((sw.y || st.hy) - camY);
        ctx.strokeStyle = 'rgba(' + sw.col + ', ' + swA.toFixed(3) + ')';
        ctx.lineWidth = 4.4 * (1 - u * 0.6);
        ctx.beginPath();
        ctx.ellipse(swx, swy - 4, curR, curR * 0.44, 0, 0, TWO_PI);
        ctx.stroke();
      }
      ctx.globalCompositeOperation = 'source-over';
    }

    // 5. Nhịp thở / bước chân / chồm người (không rung lắc)
    var breathe = Math.sin(t * 2.4);
    var strideBob = moving ? (-Math.abs(Math.sin(st.walkPhase * Math.PI)) * 3.5) : (st.hoverY > 10 ? 0 : breathe * 1.4);
    var aerialScale = 1 + altFrac * 0.08; // Phóng nhẹ 8% khi bay gần góc nhìn trên cao!
    var scaleX = (1 + 0.010 * Math.cos(t * 2.4) + st.roar * 0.022) * aerialScale;
    var scaleY = (1 + 0.015 * breathe + st.roar * 0.020) * aerialScale;
    var lungeX = 0;

    if (inBreath) {
      if (st.actKind === 'sweep_breath') lungeX = (facingRight ? 1 : -1) * 10;
      else if (st.actKind === 'strike') lungeX = (facingRight ? 1 : -1) * Math.sin(execProg * Math.PI) * 16;
      else if (st.actKind === 'wing_slam') strideBob += Math.sin(execProg * Math.PI) * 5;
    }

    if (e.dead && st.chet >= 0) {
      var dProg = Math.min(1, (nowSec - st.chet) / 1.45);
      scaleX *= (1 - dProg * 0.14);
      scaleY *= (1 - dProg * 0.22);
      strideBob += dProg * 14;
    }

    var anchor = getFrameAnchor(st.frame);
    var aerialYOffset = st.frame >= 8 ? -DRAW_H * 0.35 : 0;
    var bodyX = Math.round(sx + lungeX);
    var bodyY = Math.round(sy - st.hoverY + aerialYOffset + strideBob);

    // 6. Vẽ Sprite-sheet 12 frame ĐỤC 100% (tuyệt đối không nhấp nháy!)
    ctx.save();
    ctx.translate(bodyX, bodyY);
    ctx.scale(facingRight ? -scaleX : scaleX, scaleY);

    var drawX = -DRAW_W * anchor.ax;
    var drawY = -DRAW_H * anchor.ay;

    if (sheetLoaded && sheetImg && sheetImg.width > 0) {
      ctx.imageSmoothingEnabled = true;
      ctx.globalAlpha = outAlpha;
      drawCell(ctx, st.frame, drawX, drawY);

      // Lóa nhẹ khi trúng đòn (tối đa 15%, 3 lần/giây -> chống chớp trắng)
      var flinchT = (NS && NS.CONFIG && NS.CONFIG.ENEMY && NS.CONFIG.ENEMY.FLINCH_TIME) || 0.16;
      var fl = ((e.flinchUntil || 0) - nowSec) / flinchT;
      if (fl > 0.65 && nowSec - st.lastFlinchAt >= 0.34) st.lastFlinchAt = nowSec;
      var flashAge = nowSec - st.lastFlinchAt;
      if (flashAge >= 0 && flashAge < 0.12 && quality > 0) {
        ctx.globalCompositeOperation = 'lighter';
        ctx.globalAlpha = (1 - flashAge / 0.12) * 0.15 * outAlpha;
        drawCell(ctx, st.frame, drawX, drawY);
      }
    }
    ctx.restore();

    // 7. Lớp Hỏa Diễm phía trên thân rồng (Mắt lửa, Cầu lửa tụ hàm, Luồng lửa phun xuống đất / quét ngang / bão cánh / cào vuốt)
    if (!e.dead && quality > 0) {
      var eyeP = getPointWorld(st, st.frame, 'ex', 'ey');
      var ex = Math.round(eyeP.x + lungeX - camX);
      var ey = Math.round(eyeP.y + strideBob - camY);
      var eyeR = 6 + st.roar * 7;

      ctx.globalCompositeOperation = 'lighter';
      var eg = ctx.createRadialGradient(ex, ey, 1, ex, ey, eyeR);
      eg.addColorStop(0, 'rgba(255, 250, 185, ' + (0.62 + st.roar * 0.32).toFixed(3) + ')');
      eg.addColorStop(0.5, 'rgba(255, 128, 30, ' + (0.32 + st.roar * 0.35).toFixed(3) + ')');
      eg.addColorStop(1, 'rgba(255, 42, 10, 0)');
      ctx.fillStyle = eg;
      ctx.beginPath();
      ctx.arc(ex, ey, eyeR, 0, TWO_PI);
      ctx.fill();

      var mx = Math.round(st.mieng.x + lungeX - camX);
      var my = Math.round(st.mieng.y + strideBob - camY);

      if (st.roar > 0.28) {
        var mr = 10 + st.roar * 18;
        var mg = ctx.createRadialGradient(mx, my, 2, mx, my, mr);
        mg.addColorStop(0, 'rgba(255, 252, 210, ' + (0.86 * st.roar).toFixed(3) + ')');
        mg.addColorStop(0.45, 'rgba(255, 118, 24, ' + (0.58 * st.roar).toFixed(3) + ')');
        mg.addColorStop(1, 'rgba(220, 22, 10, 0)');
        ctx.fillStyle = mg;
        ctx.beginPath();
        ctx.arc(mx, my, mr, 0, TWO_PI);
        ctx.fill();

        // Hạt lửa hút xoáy vào miệng khi đang gồng chiêu (windup)
        if (inWindup) {
          for (var wi = 0; wi < 8; wi++) {
            var wp = (nowSec * 2.4 + wi / 8) % 1;
            var wang = wi * 0.785 + nowSec * 4.2;
            var dist = (1 - wp) * 48;
            var wx = mx + Math.cos(wang) * dist;
            var wy = my + Math.sin(wang) * dist;
            ctx.fillStyle = 'rgba(255, 228, 125, ' + (wp * 0.88 * outAlpha).toFixed(3) + ')';
            ctx.fillRect(Math.round(wx), Math.round(wy), 3, 3);
          }
        }
      }

      // HOẠT ẢNH 1: Cột biển lửa đổ thẳng từ miệng rồng đang bay xuống mặt Đài Long Uyên!
      if (inBreath && st.actKind === 'sky_inferno' && skyHitPt) {
        drawSkyInfernoBeam(ctx, mx, my, skyHitPt.ix, skyHitPt.iy, execProg, nowSec, outAlpha);
      }

      // HOẠT ẢNH 2: Luồng hỏa diễm quét ngang 90° (Xích Long Phần Thiên)
      if (inBreath && st.actKind === 'sweep_breath') {
        drawSweepBreathVFX(ctx, mx, my, st, execProg, nowSec, outAlpha);
      }

      // HOẠT ẢNH 3: Bão cánh lửa hai bên khi đập cánh (Long Dực Phần Chấn)
      if (inBreath && st.actKind === 'wing_slam') {
        drawWingGustVFX(ctx, sx, sy, execProg, outAlpha);
      }

      // Đòn đánh thường vồ vuốt lửa
      if (inBreath && st.actKind === 'strike') {
        drawClawSlashVFX(ctx, sx + lungeX, sy + strideBob, facingRight, execProg, outAlpha);
      }

      // Tàn lửa bay quanh đôi cánh & thân rồng
      var emberCount = quality > 1 ? st.embers.length : 8;
      for (var ei = 0; ei < emberCount; ei++) {
        var em = st.embers[ei];
        var prog = (em.phase + nowSec * (0.42 + st.roar * 0.38)) % 1;
        var px = sx + em.ox * (0.85 + 0.25 * prog) + Math.sin(nowSec * 3.0 + ei) * 8;
        var py = (sy - st.hoverY) + em.oy + em.vy * prog * 1.4;
        var ea = Math.sin(prog * Math.PI) * (0.64 + st.roar * 0.30) * outAlpha;
        ctx.fillStyle = ei % 3 === 0
          ? 'rgba(255, 236, 146, ' + ea.toFixed(3) + ')'
          : 'rgba(255, 88, 28, ' + ea.toFixed(3) + ')';
        ctx.fillRect(Math.round(px), Math.round(py), em.sz, em.sz);
      }
    }

    ctx.restore();
    return outAlpha;
  }

  function hookBossSkillEvents(NS) {
    if (!NS || !NS.MobBossVFX || NS.MobBossVFX.__xichLongSkillHooked) return;
    NS.MobBossVFX.__xichLongSkillHooked = true;
    var origOnSkill = NS.MobBossVFX.onSkill;
    if (typeof origOnSkill !== 'function') return;

    NS.MobBossVFX.onSkill = function (pkt) {
      try {
        if (pkt && !pkt.__xlQueued) {
          var mob = null;
          var list = (NS.SceneWorld && NS.SceneWorld.enemies) || (NS.Game && NS.Game.enemies);
          if (list && list.length && pkt.id != null) {
            for (var i = 0; i < list.length; i++) {
              if (list[i] && (list[i].id === pkt.id || list[i].uid === pkt.id)) {
                mob = list[i];
                break;
              }
            }
          }
          if (mob && (pkt.t === 'than_thu_xich_long' || (mob.def && mob.def.giaoLong && mob.def.giaoLong.xichLong))) {
            queueSkillAnim(mob, pkt);
          }
        }
      } catch (_e) {}
      return origOnSkill.apply(this, arguments);
    };
  }

  var hitOffsets = [
    [0, -34], [-34, -46], [34, -46], [-18, -82], [22, -74]
  ];
  var hitSeq = 0;

  var XichLongEngine = {
    preload: preloadAssets,
    queueSkill: queueSkillAnim,
    onSkill: triggerSkillAnim,
    draw: function (NS, ctx, camX, camY, viewW, viewH, nowSec, list, quality) {
      if (!list || !list.length) return;
      if (quality == null) quality = 2;
      preloadAssets();
      hookBossSkillEvents(NS);

      for (var k = 0; k < list.length; k++) {
        var e = list[k];
        var st = getState(e, nowSec);
        drawWingedDragon(NS, e, st, ctx, camX, camY, nowSec, quality);
      }
      for (var k2 = 0; k2 < list.length; k2++) {
        var e2 = list[k2], st2 = e2._xl;
        if (!e2.dead && st2 && !(st2.hx < camX - 200 || st2.hx > camX + viewW + 200 || st2.hy < camY - 120 || st2.hy > camY + viewH + 260)) {
          drawOverlayUI(NS, e2, st2, ctx, camX, camY, nowSec);
        }
      }
    },
    diemNhan: function (e, idx) {
      if (!e || !e.def || !e.def.giaoLong) return e;
      var n = (idx == null) ? (hitSeq++) : (0 | idx);
      var off = hitOffsets[((n % hitOffsets.length) + hitOffsets.length) % hitOffsets.length];
      var proxy = Object.create(e);
      Object.defineProperty(proxy, 'x', {
        enumerable: true,
        set: function () {},
        get: function () { var s = e._xl; return (s && s.chet === -1) ? (s.hx + off[0]) : e.x; }
      });
      Object.defineProperty(proxy, 'y', {
        enumerable: true,
        set: function () {},
        get: function () { var s = e._xl; return (s && s.chet === -1) ? (s.hy - (s.hoverY || 0) + off[1]) : e.y; }
      });
      proxy.diemNhanCua = e;
      return proxy;
    },
    mieng: function (e) {
      var st = e && e._xl;
      if (!st || st.chet !== -1) return null;
      return getMouthWorldPos(st);
    },
    trangThai: function (e) {
      return e && e._xl ? {
        hx: e._xl.hx, hy: e._xl.hy - (e._xl.hoverY || 0), goc: e._xl.dir >= 0 ? 0 : Math.PI, v: 0, chet: e._xl.chet
      } : null;
    }
  };

  window.__XichLongEngine = XichLongEngine;
  if (typeof document !== 'undefined') preloadAssets();

  window.__initXichLongDragon = function (NS) {
    if (!NS || NS.__xichLongEngineHooked) return;
    NS.__xichLongEngineHooked = true;
    preloadAssets();
    hookBossSkillEvents(NS);

    var defs = NS.ENEMY_DEFS;
    if (defs && defs.than_thu_xich_long) {
      var d = defs.than_thu_xich_long;
      d.giaoLong = { cao: 40, xichLong: true };
      d.barY = BAR_Y;
      d.barW = 108;
      d.hitRadius = Math.max(d.hitRadius || 78, 108);
      d.bodyRadius = Math.max(d.bodyRadius || 44, 62);
      d.deathVfx = null;
      d.fireSheet = null;
      d.shadow = null;
    }

    var GL = NS.GiaoLong;
    if (GL && !GL.__xichLongWrapped) {
      GL.__xichLongWrapped = true;
      var origDraw = GL.draw;
      var origDiemNhan = GL.diemNhan;
      var origMieng = GL.mieng;
      var origTrangThai = GL.trangThai;

      GL.draw = function (ctx, camX, camY, viewW, viewH, nowSec, enemies, quality) {
        if (!enemies || !enemies.length) {
          if (origDraw) return origDraw.apply(GL, arguments);
          return;
        }
        var glList = null, xlList = null;
        for (var idx = 0; idx < enemies.length; idx++) {
          var en = enemies[idx];
          if (!en || !en.def || !en.def.giaoLong) continue;
          if (en.def.giaoLong.xichLong) (xlList || (xlList = [])).push(en);
          else (glList || (glList = [])).push(en);
        }
        if (glList && origDraw) {
          origDraw.call(GL, ctx, camX, camY, viewW, viewH, nowSec, glList, quality);
        }
        if (xlList) {
          XichLongEngine.draw(NS, ctx, camX, camY, viewW, viewH, nowSec, xlList, quality);
        }
      };

      GL.diemNhan = function (e, idx) {
        if (e && e.def && e.def.giaoLong && e.def.giaoLong.xichLong) {
          return XichLongEngine.diemNhan(e, idx);
        }
        return origDiemNhan ? origDiemNhan.apply(GL, arguments) : e;
      };

      GL.mieng = function (e) {
        if (e && e.def && e.def.giaoLong && e.def.giaoLong.xichLong) {
          return XichLongEngine.mieng(e);
        }
        return origMieng ? origMieng.apply(GL, arguments) : null;
      };

      GL.trangThai = function (e) {
        if (e && e.def && e.def.giaoLong && e.def.giaoLong.xichLong) {
          return XichLongEngine.trangThai(e);
        }
        return origTrangThai ? origTrangThai.apply(GL, arguments) : null;
      };
    }
  };
})();

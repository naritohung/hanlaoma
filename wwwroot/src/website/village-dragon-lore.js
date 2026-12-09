/* ============================================================================
 * TẢN VIÊN BẠCH NGỌC KIM LONG & PHIM TRUYỀN THUYẾT TẢN VIÊN (60 FPS LIVE PIXEL-ART)
 * - 100% Rồng Thủ Hộ thiết kế mới (Bạch Ngọc Kim Long có cánh phượng hoàng 4 frame,
 *   thân vảy ngọc bích-vàng kim UV-mapped mượt 60fps, bờm lửa trắng-vàng, Long Châu,
 *   dải lụa Tiên Đái, Tường Vân) — hoàn toàn tách biệt với Giao Long ở Chính Đảo!
 * - Phim hoạt hình pixel-art 57 giây 7 chương dựng sống động trong engine (KHÔNG dùng
 *   ảnh nền .webp tĩnh ghép slideshow!): nhân vật đi bộ / tọa thiền / kết ấn / xuất chiêu,
 *   màn hình chia 4 cảnh, đại chiến Boss 4-frame mới, Tam Hệ Tu, và Bạch Ngọc Kim Long
 *   bay lượn xuyên suốt + nhạc nền game + hiệu ứng âm thanh điện ảnh Web Audio!
 * ============================================================================ */
(function () {
  'use strict';

  var TWO_PI = Math.PI * 2;
  var PI = Math.PI;

  function clamp(v, lo, hi) { return v < lo ? lo : v > hi ? hi : v; }
  function clamp01(v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
  function lerp(a, b, t) { return a + (b - a) * t; }
  function smoothstep(t) { t = clamp01(t); return t * t * (3 - 2 * t); }
  function wrapAng(a) { while (a > PI) a -= TWO_PI; while (a < -PI) a += TWO_PI; return a; }
  function fmtTime(sec) {
    sec = Math.max(0, Math.floor(sec));
    var m = Math.floor(sec / 60);
    var s = sec % 60;
    return m + ':' + (s < 10 ? '0' + s : '' + s);
  }

  // =========================================================================
  // 0. QUẢN LÝ ẢNH TRỰC TIẾP (bypass ASSET_MANIFEST cho sprite mới & cảnh phim)
  // =========================================================================
  var IMG_CACHE = {};
  function getImg(src) {
    if (!src) return null;
    var rec = IMG_CACHE[src];
    if (rec) return rec;
    if (typeof Image === 'undefined') return null;
    var im = new Image();
    rec = { img: im, ok: false, w: 0, h: 0 };
    IMG_CACHE[src] = rec;
    im.onload = function () {
      rec.ok = true;
      rec.w = im.naturalWidth || im.width || 0;
      rec.h = im.naturalHeight || im.height || 0;
    };
    im.src = src;
    return rec;
  }

  var DRAGON_BODY_SRC  = 'assets/sprites/mob/tan_vien_kim_long_body.png?v=kl3';
  var DRAGON_PARTS_SRC = 'assets/sprites/mob/tan_vien_kim_long_parts.png?v=kl3';
  var GIAO_BODY_SRC    = 'assets/sprites/fx/giao_long_body.png';
  var XICH_BODY_SRC    = 'assets/sprites/fx/xich_long_body.png?v=xl1';

  // Decoded Uint32Array (192 x 64) for crisp per-pixel UV spline body mapping
  var bodyTexU32 = null;
  var giaoBodyTexU32 = null;
  var xichBodyTexU32 = null;
  var bodyTexW = 192, bodyTexH = 64;
  var INK_JADE_U32 = (255 << 24 | 0x24 << 16 | 0x22 << 8 | 0x0d) >>> 0; // #0d2224 RGBA little-endian
  var INK_BLUE_U32 = (255 << 24 | 0x26 << 16 | 0x0b << 8 | 0x06) >>> 0; // #060b26 RGBA little-endian
  var INK_RED_U32  = (255 << 24 | 0x04 << 16 | 0x06 << 8 | 0x22) >>> 0; // #220604 RGBA little-endian

  function decodeBodyStrip(src, existing) {
    if (existing) return existing;
    var rec = getImg(src);
    if (!rec || !rec.ok || typeof document === 'undefined') return null;
    try {
      var c = document.createElement('canvas');
      c.width = bodyTexW;
      c.height = bodyTexH;
      var cx = c.getContext('2d', { willReadFrequently: true });
      cx.imageSmoothingEnabled = false;
      cx.drawImage(rec.img, 0, 0, bodyTexW, bodyTexH);
      return new Uint32Array(cx.getImageData(0, 0, bodyTexW, bodyTexH).data.buffer);
    } catch (_e) {
      return null;
    }
  }

  function ensureBodyTexture() {
    if (!bodyTexU32) bodyTexU32 = decodeBodyStrip(DRAGON_BODY_SRC, bodyTexU32);
    return bodyTexU32;
  }

  function ensureGiaoBodyTexture() {
    if (!giaoBodyTexU32) giaoBodyTexU32 = decodeBodyStrip(GIAO_BODY_SRC, giaoBodyTexU32);
    return giaoBodyTexU32;
  }

  function ensureXichBodyTexture() {
    if (!xichBodyTexU32) xichBodyTexU32 = decodeBodyStrip(XICH_BODY_SRC, xichBodyTexU32);
    return xichBodyTexU32;
  }

  // Reference to live game namespace (set when __initVillageDragon runs) so cinema reads exact ENEMY_DEFS!
  var LIVE_NS = null;

  // =========================================================================
  // 1. ENGINE VẼ RỒNG MỚI: TẢN VIÊN BẠCH NGỌC KIM LONG (60 FPS SILKY SMOOTH)
  //    - Kích thước thanh thoát, bay cao thoáng tầm nhìn, chuyển hướng mượt không khựng!
  // =========================================================================
  var SPINE_N = 250;

  function createDragonRig(initX, initY, initHeading) {
    var rig = {
      N: SPINE_N,
      cx: new Float32Array(SPINE_N),
      cy: new Float32Array(SPINE_N),
      sx: new Float32Array(SPINE_N),
      sy: new Float32Array(SPINE_N),
      tx: new Float32Array(SPINE_N),
      ty: new Float32Array(SPINE_N),
      hx: initX || 480,
      hy: initY || 496,
      heading: initHeading || 0,
      visHeading: initHeading || 0,
      flipBlend: Math.cos(initHeading || 0) < 0 ? -1 : 1,
      speed: 70,
      lastSec: -1,
      alt: 150,
      roarUntil: -9,
      bufCv: null,
      bufCtx: null,
      bufImg: null,
      bufU32: null,
      bufW: 0,
      bufH: 0
    };
    resetDragonSpine(rig, initX || 480, initY || 496, initHeading || 0);
    return rig;
  }

  function resetDragonSpine(rig, x, y, heading) {
    rig.hx = x;
    rig.hy = y;
    rig.heading = heading;
    rig.visHeading = heading;
    rig.flipBlend = Math.cos(heading) < 0 ? -1 : 1;
    var back = heading + PI;
    var px = x, py = y;
    rig.cx[0] = px;
    rig.cy[0] = py;
    for (var i = 1; i < rig.N; i++) {
      var a = back + 0.42 * Math.sin(i / 48.0);
      px += Math.cos(a) * 0.96;
      py += Math.sin(a) * 0.96;
      rig.cx[i] = px;
      rig.cy[i] = py;
    }
  }

  function stepDragonRig(rig, targetX, targetY, alt, nowSec, maxSpeed) {
    if (rig.lastSec < 0 || nowSec < rig.lastSec || (nowSec - rig.lastSec) > 1.2) {
      rig.lastSec = nowSec;
      var dx0 = targetX - rig.hx, dy0 = targetY - rig.hy;
      if (dx0 * dx0 + dy0 * dy0 > 280 * 280) {
        resetDragonSpine(rig, targetX, targetY, Math.atan2(dy0 || 0.01, dx0 || 1));
      }
    }
    var dt = clamp(nowSec - rig.lastSec, 0, 0.05);
    rig.lastSec = nowSec;
    rig.alt = alt;

    var dx = targetX - rig.hx;
    var dy = targetY - rig.hy;
    var dist = Math.hypot(dx, dy);
    if (dist > 520) {
      resetDragonSpine(rig, targetX, targetY, Math.atan2(dy || 0.01, dx || 1));
      return;
    }

    if (dt > 0.0001) {
      var desiredAng = dist > 2.0 ? Math.atan2(dy, dx) : rig.heading;
      var diff = wrapAng(desiredAng - rig.heading);
      // Graceful wide banking turn (prevents tight kinks & jerky neck bends!)
      var turnRate = clamp(diff * 3.1, -2.15, 2.15);
      rig.heading = wrapAng(rig.heading + turnRate * dt);
      var wantSpd = clamp(dist * 1.95 + 36, 38, maxSpeed || 175);
      rig.speed += (wantSpd - rig.speed) * Math.min(1, dt * 4.2);
      rig.hx += Math.cos(rig.heading) * rig.speed * dt;
      rig.hy += Math.sin(rig.heading) * rig.speed * dt;
      rig.visHeading = wrapAng(rig.visHeading + wrapAng(rig.heading - rig.visHeading) * Math.min(1, dt * 5.2));

      // Smooth continuous horizontal flip transition (-1 <-> +1) — ZERO abrupt 180-deg snap!
      var cosH = Math.cos(rig.visHeading);
      var targetFlip = cosH < -0.14 ? -1 : (cosH > 0.14 ? 1 : (rig.flipBlend < 0 ? -1 : 1));
      rig.flipBlend += (targetFlip - rig.flipBlend) * Math.min(1, dt * 6.5);

      // Follow-the-leader smooth spine integration + gentle Laplacian relaxation on neck!
      var cx = rig.cx, cy = rig.cy;
      cx[0] = rig.hx;
      cy[0] = rig.hy;
      for (var i = 1; i < rig.N; i++) {
        var rx = cx[i] - cx[i - 1];
        var ry = cy[i] - cy[i - 1];
        var rl = Math.hypot(rx, ry);
        if (rl < 0.0001) { rx = -1; ry = 0; rl = 1; }
        cx[i] = cx[i - 1] + (rx / rl) * 0.96;
        cy[i] = cy[i - 1] + (ry / rl) * 0.96;
      }
      // Subtle smoothing across upper spine (indices 1..40) so neck flows like liquid silk
      for (var s = 1; s < 40; s++) {
        cx[s] = cx[s] * 0.72 + (cx[s - 1] + cx[s + 1]) * 0.14;
        cy[s] = cy[s] * 0.72 + (cy[s - 1] + cy[s + 1]) * 0.14;
      }
    }
  }

  function dragonRadiusAt(frac) {
    if (frac < 0.08) return 13.4 * (0.78 + 2.8 * frac);
    if (frac < 0.46) return 13.4 * (1.0 - 0.04 * Math.sin(8.0 * (frac - 0.08)));
    var u = (frac - 0.46) / 0.54;
    return 13.4 * Math.max(0.14, 0.96 - u * u * 0.84);
  }

  function ensureRigBuffer(rig, needW, needH) {
    if (typeof document === 'undefined') return false;
    needW = Math.max(32, Math.ceil(needW));
    needH = Math.max(32, Math.ceil(needH));
    if (!rig.bufCv || needW > rig.bufW || needH > rig.bufH) {
      var cw = Math.ceil(Math.max(needW, rig.bufW) / 64) * 64;
      var ch = Math.ceil(Math.max(needH, rig.bufH) / 64) * 64;
      rig.bufCv = document.createElement('canvas');
      rig.bufCv.width = cw;
      rig.bufCv.height = ch;
      rig.bufCtx = rig.bufCv.getContext('2d');
      rig.bufImg = rig.bufCtx.createImageData(cw, ch);
      rig.bufU32 = new Uint32Array(rig.bufImg.data.buffer);
      rig.bufW = cw;
      rig.bufH = ch;
    }
    return true;
  }

  function drawDragonLeg(ctx, ax, ay, dirX, sideSign, nowSec, phaseOff, scale, isFar) {
    var swing = Math.sin(nowSec * 3.6 + phaseOff) * 3.5;
    var kX = ax - dirX * (7 + swing * 0.6) * scale;
    var kY = ay + 13 * scale;
    var fX = kX + dirX * (10 + swing * 0.5) * scale;
    var fY = kY + 11 * scale;

    ctx.save();
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';

    // Golden elbow flame tuft
    ctx.strokeStyle = isFar ? '#46260a' : '#2a1506';
    ctx.lineWidth = 4.6 * scale;
    ctx.beginPath();
    ctx.moveTo(kX, kY);
    ctx.lineTo(kX - dirX * 13 * scale, kY + 2 * scale);
    ctx.stroke();
    ctx.strokeStyle = isFar ? '#c48628' : '#ffd862';
    ctx.lineWidth = 2.6 * scale;
    ctx.stroke();

    // Sculpted jade-pearl dragon limb
    ctx.strokeStyle = '#0d2224';
    ctx.lineWidth = 7.4 * scale;
    ctx.beginPath();
    ctx.moveTo(ax, ay);
    ctx.lineTo(kX, kY);
    ctx.lineTo(fX, fY);
    ctx.stroke();

    ctx.strokeStyle = isFar ? '#2a8478' : '#64dcc4';
    ctx.lineWidth = 5.0 * scale;
    ctx.stroke();

    ctx.strokeStyle = isFar ? '#76d8c6' : '#d6fff4';
    ctx.lineWidth = 2.0 * scale;
    ctx.beginPath();
    ctx.moveTo(ax, ay - 1 * scale);
    ctx.lineTo(kX, kY - 1 * scale);
    ctx.stroke();

    // 4 sculpted Imperial Golden Talons!
    var claws = [-0.42, -0.10, 0.24, 0.62];
    for (var i = 0; i < claws.length; i++) {
      var a = claws[i];
      var cl = (i === 1 || i === 2 ? 12.5 : 10.0) * scale;
      var tx = fX + dirX * Math.cos(a) * cl;
      var ty = fY + Math.sin(a) * cl + 2.5 * scale;
      ctx.strokeStyle = '#2a1506';
      ctx.lineWidth = 3.2 * scale;
      ctx.beginPath();
      ctx.moveTo(fX, fY);
      ctx.lineTo(tx, ty);
      ctx.stroke();
      ctx.strokeStyle = isFar ? '#d4962c' : '#ffe478';
      ctx.lineWidth = 1.6 * scale;
      ctx.stroke();
    }
    ctx.restore();
  }

  function drawPhoenixTail(ctx, tailX, tailY, backAng, nowSec, scale) {
    // 7 flowing sinuous golden-pearl phoenix silk plumes waving fluidly in real time!
    var specs = [
      { ao: -0.26, len: 46, w: 4.4, amp: -9,  c0: '#2fa692', c1: '#a8f4e2' },
      { ao:  0.26, len: 46, w: 4.4, amp:  9,  c0: '#2fa692', c1: '#a8f4e2' },
      { ao: -0.14, len: 64, w: 5.2, amp: -12, c0: '#7ce8d4', c1: '#f2fffc' },
      { ao:  0.14, len: 64, w: 5.2, amp:  12, c0: '#7ce8d4', c1: '#f2fffc' },
      { ao: -0.05, len: 78, w: 5.6, amp:  9,  c0: '#e8a228', c1: '#fff098' },
      { ao:  0.05, len: 78, w: 5.6, amp: -9,  c0: '#e8a228', c1: '#fff098' },
      { ao:  0.00, len: 88, w: 5.8, amp:  8,  c0: '#b8f8ea', c1: '#fff6bc' }
    ];
    ctx.save();
    ctx.lineCap = 'round';
    for (var i = 0; i < specs.length; i++) {
      var sp = specs[i];
      var wave = Math.sin(nowSec * 3.8 + i * 0.85) * 0.14;
      var fa = backAng + sp.ao + wave;
      var ca = Math.cos(fa), sa = Math.sin(fa);
      var px = -sa, py = ca;
      var L = sp.len * scale;
      var A = sp.amp * scale;
      var x1 = tailX + ca * L * 0.36 + px * A * 0.7;
      var y1 = tailY + sa * L * 0.36 + py * A * 0.7;
      var x2 = tailX + ca * L * 0.72 - px * A * 0.7;
      var y2 = tailY + sa * L * 0.72 - py * A * 0.7;
      var x3 = tailX + ca * L + px * A * 0.25;
      var y3 = tailY + sa * L + py * A * 0.25;

      // Crisp dark outline
      ctx.strokeStyle = '#0d2224';
      ctx.lineWidth = (sp.w + 2.2) * scale;
      ctx.beginPath();
      ctx.moveTo(tailX, tailY);
      ctx.bezierCurveTo(x1, y1, x2, y2, x3, y3);
      ctx.stroke();

      // Main luminous plume gradient
      var g = ctx.createLinearGradient(tailX, tailY, x3, y3);
      g.addColorStop(0, sp.c0);
      g.addColorStop(0.7, sp.c1);
      g.addColorStop(1, '#ffe478');
      ctx.strokeStyle = g;
      ctx.lineWidth = sp.w * scale;
      ctx.stroke();

      // Bright pearl core ridge
      ctx.strokeStyle = 'rgba(255,255,244,0.82)';
      ctx.lineWidth = Math.max(1, sp.w * 0.34 * scale);
      ctx.stroke();
    }
    ctx.restore();
  }

  function drawCelestialRibbon(ctx, sx, sy, tx, ty, N, nowSec, scale, frontPass) {
    // Smooth glowing golden silk ribbon (Tiên Đái) weaving around the dragon's sinuous coils!
    ctx.save();
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    var open = false;
    ctx.beginPath();
    for (var i = 20; i < N - 18; i += 6) {
      var ph = i * 0.048 - nowSec * 2.8;
      var depth = Math.sin(ph);
      var show = frontPass ? (depth >= -0.08) : (depth < 0.08);
      if (show) {
        var nx = -ty[i], ny = tx[i];
        var off = Math.cos(ph) * 23 * scale;
        var px = sx[i] + nx * off;
        var py = sy[i] + ny * off;
        if (!open) { ctx.moveTo(px, py); open = true; }
        else ctx.lineTo(px, py);
      } else {
        open = false;
      }
    }
    ctx.globalAlpha = frontPass ? 0.42 : 0.24;
    ctx.strokeStyle = '#ffd24c';
    ctx.lineWidth = 7.5 * scale;
    ctx.stroke();

    ctx.globalAlpha = frontPass ? 0.85 : 0.50;
    ctx.strokeStyle = '#fff3b0';
    ctx.lineWidth = 2.8 * scale;
    ctx.stroke();

    ctx.globalAlpha = frontPass ? 0.92 : 0.45;
    ctx.strokeStyle = '#ffffff';
    ctx.lineWidth = 1.1 * scale;
    ctx.stroke();
    ctx.restore();
  }

  function drawCelestialDragon(ctx, rig, camX, camY, viewW, viewH, nowSec, opts) {
    opts = opts || {};
    var scale = opts.scale || 1.0;
    var showShadow = opts.shadow !== false;
    var partsRec = getImg(DRAGON_PARTS_SRC);
    var bTex = ensureBodyTexture();

    var N = rig.N;
    var sx = rig.sx, sy = rig.sy, tx = rig.tx, ty = rig.ty;
    var cxArr = rig.cx, cyArr = rig.cy;

    // 1. Compute live undulating screen-space spine coordinates & smooth tangents
    //    Anchored cleanly at (cxArr[0] - camX, cyArr[0] - camY) so any scale stays 100% aligned with world coords!
    var anchorX = cxArr[0] - camX;
    var anchorY = cyArr[0] - camY;
    var minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
    var altBase = rig.alt;
    for (var i = 0; i < N; i++) {
      var a = i < 4 ? 0 : i - 4;
      var b = i + 4 > N - 1 ? N - 1 : i + 4;
      var ddx = cxArr[a] - cxArr[b];
      var ddy = cyArr[a] - cyArr[b];
      var ll = Math.hypot(ddx, ddy) || 1;
      tx[i] = ddx / ll;
      ty[i] = ddy / ll;
    }
    for (var j = 0; j < N; j++) {
      var frac = j / (N - 1);
      var env = Math.min(1, frac * 6.0) * (1.0 - 0.35 * frac);
      var sway = Math.sin(j * 0.044 - nowSec * 3.1) * 6.5 * env;
      var bob = Math.sin(nowSec * 2.2 - j * 0.032) * 4.2 * (0.35 + 0.65 * Math.min(1, frac * 3.5));
      var wx = cxArr[j] - ty[j] * sway;
      var wy = cyArr[j] + tx[j] * sway;
      var px = anchorX + (wx - cxArr[0]) * scale;
      var py = anchorY + (wy - cyArr[0]) * scale - (altBase + bob);
      sx[j] = px;
      sy[j] = py;
      if (px < minX) minX = px;
      if (px > maxX) maxX = px;
      if (py < minY) minY = py;
      if (py > maxY) maxY = py;
    }
    // Recompute screen tangents after wave offset
    for (var k = 0; k < N; k++) {
      var ka = k < 4 ? 0 : k - 4;
      var kb = k + 4 > N - 1 ? N - 1 : k + 4;
      var kdx = sx[ka] - sx[kb];
      var kdy = sy[ka] - sy[kb];
      var kl = Math.hypot(kdx, kdy) || 1;
      tx[k] = kdx / kl;
      ty[k] = kdy / kl;
    }

    // Viewport culling
    var pad = 160 * scale;
    if (maxX < -pad || minX > viewW + pad || maxY < -pad || minY > viewH + pad) return;

    var headAng = rig.visHeading;
    var flipVal = rig.flipBlend;
    var dirX = flipVal < 0 ? -1 : 1;
    var flipMag = Math.max(0.24, Math.abs(flipVal));
    var bodyAlpha = typeof opts.alpha === 'number' ? opts.alpha : 1.0;

    ctx.save();
    ctx.globalAlpha = bodyAlpha;

    // 2. Soft translucent curved cast ground shadow beneath the entire sinuous spine!
    if (showShadow) {
      ctx.save();
      ctx.fillStyle = 'rgba(10, 24, 16, ' + (0.20 * clamp01(1 - altBase / 280) + 0.06).toFixed(3) + ')';
      for (var si = 0; si < N; si += 7) {
        var sf = si / (N - 1);
        var sr = dragonRadiusAt(sf) * (1.10 + (altBase / 280) * 0.25) * scale;
        var gpx = anchorX + (cxArr[si] - cxArr[0]) * scale;
        var gpy = anchorY + (cyArr[si] - cyArr[0]) * scale + 6;
        ctx.beginPath();
        ctx.ellipse(gpx, gpy, sr * 1.12, sr * 0.45, 0, 0, TWO_PI);
        ctx.fill();
      }
      ctx.restore();
    }

    // 3. Drifting pixel-art Auspicious Clouds (Tường Vân) trailing beneath body coils!
    if (partsRec && partsRec.ok) {
      var cloudSpots = [62, 145, 215];
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      for (var ci = 0; ci < cloudSpots.length; ci++) {
        var idxC = cloudSpots[ci];
        var drift = Math.sin(nowSec * 1.2 + ci * 2.1) * 6 * scale;
        var csc = (0.74 + 0.14 * Math.sin(nowSec * 1.7 + ci)) * scale;
        ctx.globalAlpha = 0.72 * bodyAlpha;
        ctx.drawImage(
          partsRec.img, 448, 64, 64, 72,
          sx[idxC] - 32 * csc + drift,
          sy[idxC] - 18 * csc + (ci === 1 ? 8 : -4) * scale,
          64 * csc, 72 * csc
        );
      }
      ctx.restore();
    }

    // 4. Back half of Golden Celestial Silk Ribbon (Tiên Đái)
    drawCelestialRibbon(ctx, sx, sy, tx, ty, N, nowSec, scale, false);

    // 5. SILKY 60 FPS CONTINUOUS WINGBEAT (continuous sine-wave rotation + squash synced cleanly with 4 frames!)
    var wingPhase = nowSec * 4.5;
    var wingWave = Math.sin(wingPhase);      // -1 (downstroke) .. +1 (upstroke)
    var wingVel  = Math.cos(wingPhase);
    // Smoothly map continuous stroke to frames 0..3 with ZERO rapid jitter!
    var flapIdx = wingWave > 0.45 ? 0 : (wingWave > -0.1 ? 1 : (wingWave > -0.6 ? 2 : 3));
    var farWave = Math.sin(wingPhase + 0.42);
    var farFlapIdx = farWave > 0.45 ? 0 : (farWave > -0.1 ? 1 : (farWave > -0.6 ? 2 : 3));
    var shIdx = 44;
    var shX = sx[shIdx], shY = sy[shIdx];
    var shPitch = clamp(Math.asin(clamp(ty[shIdx], -0.75, 0.75)), -0.34, 0.34);

    if (partsRec && partsRec.ok) {
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.translate(shX + dirX * 11 * scale * flipMag, shY - 10 * scale);
      ctx.scale(dirX * scale * 0.90 * flipMag, scale * (0.88 + 0.12 * Math.cos(wingPhase + 0.42)));
      ctx.rotate(dirX * shPitch * 0.55 - 0.10 - farWave * 0.22);
      ctx.globalAlpha = 0.84 * bodyAlpha;
      ctx.drawImage(partsRec.img, farFlapIdx * 128, 144, 128, 144, -108, -114, 128, 144);
      ctx.restore();
    }

    // 6. Far Golden Dragon Legs (depth pair)
    drawDragonLeg(ctx, sx[56] + dirX * 5 * scale, sy[56] + 4 * scale, dirX, -1, nowSec, 1.8, scale * 0.90, true);
    drawDragonLeg(ctx, sx[158] + dirX * 4 * scale, sy[158] + 4 * scale, dirX, -1, nowSec, 4.2, scale * 0.86, true);

    // 7. Animated Flowing Multi-Plume Phoenix-Silk Dragon Tail
    var tailBackAng = Math.atan2(-ty[N - 1], -tx[N - 1]);
    drawPhoenixTail(ctx, sx[N - 1], sy[N - 1], tailBackAng, nowSec, scale);

    // 8. PER-PIXEL UV-MAPPED SCALLOPED PEARL-JADE & IMPERIAL GOLD DRAGON BODY!
    var bPad = Math.ceil(34 * scale);
    var bx0 = Math.max(0, Math.floor(minX - bPad));
    var by0 = Math.max(0, Math.floor(minY - bPad));
    var bx1 = Math.min(Math.ceil(viewW), Math.ceil(maxX + bPad));
    var by1 = Math.min(Math.ceil(viewH), Math.ceil(maxY + bPad));
    var bw = bx1 - bx0;
    var bh = by1 - by0;

    if (bTex && bw > 4 && bh > 4 && ensureRigBuffer(rig, bw, bh)) {
      var u32 = rig.bufU32;
      var stride = rig.bufW;
      // Clear only the active sub-rectangle rows (super fast!)
      for (var cyR = 0; cyR < bh; cyR++) {
        u32.fill(0, cyR * stride, cyR * stride + bw);
      }

      for (var bi = N - 1; bi >= 0; bi--) {
        var bf = bi / (N - 1);
        var rad = dragonRadiusAt(bf) * scale;
        var pcx = sx[bi] - bx0;
        var pcy = sy[bi] - by0;
        var bdx = tx[bi], bdy = ty[bi];
        // Normal pointing DOWN (+y) so dorsal fins always rise UP and golden belly faces DOWN!
        var bnx = -bdy, bny = bdx;
        if (bny < 0) { bnx = -bnx; bny = -bny; }

        var dorsal = (bf > 0.03 && bf < 0.93) ? rad * 0.84 : 0;
        var kMin = -rad - dorsal;
        var kMax = rad;
        if (pcx < -rad - dorsal - 2 || pcx > bw + rad + dorsal + 2 || pcy < -rad - dorsal - 2 || pcy > bh + rad + dorsal + 2) continue;

        var uTex = (Math.floor(bi * 1.15) % bodyTexW + bodyTexW) % bodyTexW;
        var invDorsal = dorsal > 0.5 ? 17.0 / dorsal : 0;
        var invDiam = 39.0 / (2.0 * rad);
        var stepK = 0.65;
        for (var kk = kMin; kk <= kMax; kk += stepK) {
          var vTex;
          if (kk < -rad) {
            vTex = (4 + (kk - kMin) * invDorsal + 0.5) | 0;
          } else {
            vTex = (21 + (kk + rad) * invDiam + 0.5) | 0;
          }
          if (vTex < 0) vTex = 0; else if (vTex > 63) vTex = 63;
          var col = bTex[vTex * bodyTexW + uTex];
          if ((col >>> 24) > 140) {
            var qx = (pcx + bnx * kk) | 0;
            var qy = (pcy + bny * kk) | 0;
            if (qx >= 1 && qx < bw - 1 && qy >= 1 && qy < bh - 1) {
              u32[qy * stride + qx] = col;
              // Fill 1px sub-step along tangent so tight curves have zero pinholes
              var qx2 = (pcx + bnx * kk - bdx * 0.65) | 0;
              var qy2 = (pcy + bny * kk - bdy * 0.65) | 0;
              if (qx2 >= 1 && qx2 < bw - 1 && qy2 >= 1 && qy2 < bh - 1) {
                u32[qy2 * stride + qx2] = col;
              }
            }
          }
        }
      }

      // Crisp 1px dark-jade silhouette outline pass around body perimeter
      var outlinePts = [];
      for (var oy = 1; oy < bh - 1; oy++) {
        var rowOff = oy * stride;
        for (var ox = 1; ox < bw - 1; ox++) {
          var idxP = rowOff + ox;
          if (u32[idxP] === 0) {
            if (u32[idxP - 1] || u32[idxP + 1] || u32[idxP - stride] || u32[idxP + stride]) {
              outlinePts.push(idxP);
            }
          }
        }
      }
      for (var oi = 0; oi < outlinePts.length; oi++) {
        u32[outlinePts[oi]] = INK_JADE_U32;
      }

      rig.bufCtx.putImageData(rig.bufImg, 0, 0, 0, 0, bw, bh);
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(rig.bufCv, 0, 0, bw, bh, bx0, by0, bw, bh);
      ctx.restore();
    } else {
      // Smooth fallback before PNG finishes decoding (first ~50ms)
      ctx.save();
      ctx.lineCap = 'round';
      ctx.strokeStyle = '#0d2224';
      ctx.lineWidth = 26 * scale;
      ctx.beginPath();
      for (var fi = 0; fi < N; fi += 6) {
        if (fi === 0) ctx.moveTo(sx[fi], sy[fi]); else ctx.lineTo(sx[fi], sy[fi]);
      }
      ctx.stroke();
      ctx.strokeStyle = '#68dfc8';
      ctx.lineWidth = 20 * scale;
      ctx.stroke();
      ctx.restore();
    }

    // 9. Near Hero Imperial Golden-Clawed Dragon Legs
    drawDragonLeg(ctx, sx[50], sy[50] + 5 * scale, dirX, 1, nowSec, 0.0, scale, false);
    drawDragonLeg(ctx, sx[152], sy[152] + 5 * scale, dirX, 1, nowSec, 2.6, scale * 0.94, false);

    // 10. Front Half of Glowing Golden Celestial Silk Ribbon (Tiên Đái) + Spirit Motes
    drawCelestialRibbon(ctx, sx, sy, tx, ty, N, nowSec, scale, true);
    ctx.save();
    for (var mi = 0; mi < 9; mi++) {
      var mIdx = Math.floor(((mi * 27 + nowSec * 22) % (N - 20)) + 10);
      var mOff = Math.sin(nowSec * 3.4 + mi * 1.9) * 22 * scale;
      var mx = sx[mIdx] - ty[mIdx] * mOff;
      var my = sy[mIdx] + tx[mIdx] * mOff;
      var ma = (0.45 + 0.55 * Math.sin(nowSec * 5.0 + mi * 2.3)) * bodyAlpha;
      ctx.globalAlpha = ma;
      ctx.fillStyle = mi % 2 === 0 ? '#fff6b0' : '#a8ffee';
      ctx.fillRect(Math.round(mx - 1), Math.round(my - 1), Math.max(2, Math.round(2.5 * scale)), Math.max(2, Math.round(2.5 * scale)));
    }
    ctx.restore();

    // 11. Near Hero Flapping Celestial Wing (silky continuous 60fps stroke!)
    if (partsRec && partsRec.ok) {
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.translate(sx[48], sy[48] - 2 * scale);
      ctx.scale(dirX * scale * flipMag, scale * (0.88 + 0.14 * wingVel));
      ctx.rotate(dirX * shPitch * 0.55 - wingWave * 0.24);
      ctx.drawImage(partsRec.img, flapIdx * 128, 144, 128, 144, -108, -114, 128, 144);
      ctx.restore();
    }

    // 12. Sculpted Imperial Celestial Dragon Head (smooth turn transition through Front Head — ZERO snap!)
    var isRoaring = (nowSec < rig.roarUntil) || (opts.roaring) || (Math.sin(nowSec * 0.55) > 0.88);
    var headPitch = clamp(Math.asin(clamp(Math.sin(headAng), -0.82, 0.82)), -0.34, 0.34);
    var isFrontView = Math.abs(flipVal) < 0.32 || (Math.sin(headAng) > 0.88 && Math.abs(Math.cos(headAng)) < 0.36);

    if (partsRec && partsRec.ok) {
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.translate(sx[0], sy[0]);
      if (isFrontView) {
        ctx.scale(scale * 0.90, scale * 0.90);
        ctx.drawImage(partsRec.img, 320, 0, 128, 136, -64, -68, 128, 136);
      } else {
        ctx.scale(dirX * scale * 0.92 * Math.max(0.55, flipMag), scale * 0.92);
        ctx.rotate(dirX * headPitch);
        var hxSrc = isRoaring ? 160 : 0;
        ctx.drawImage(partsRec.img, hxSrc, 0, 160, 136, -44, -74, 160, 136);
      }
      ctx.restore();

      // 13. Radiant Orbiting Celestial Dragon Pearl (Long Châu) ahead of snout!
      var pearlDist = (isFrontView ? 56 : 100) * scale;
      var pearlBobX = Math.cos(nowSec * 2.4) * 5 * scale;
      var pearlBobY = Math.sin(nowSec * 3.1) * 6 * scale;
      var pxOrb = sx[0] + Math.cos(headAng) * pearlDist + pearlBobX;
      var pyOrb = sy[0] + Math.sin(headAng) * (pearlDist * 0.55) - 5 * scale + pearlBobY;
      var pSc = (0.82 + 0.08 * Math.sin(nowSec * 4.2)) * scale;

      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      var pg = ctx.createRadialGradient(pxOrb, pyOrb, 2, pxOrb, pyOrb, 32 * pSc);
      pg.addColorStop(0, 'rgba(255, 246, 176, 0.44)');
      pg.addColorStop(0.55, 'rgba(120, 248, 218, 0.18)');
      pg.addColorStop(1, 'rgba(120, 248, 218, 0)');
      ctx.fillStyle = pg;
      ctx.beginPath();
      ctx.arc(pxOrb, pyOrb, 32 * pSc, 0, TWO_PI);
      ctx.fill();
      ctx.restore();

      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(
        partsRec.img, 448, 0, 64, 64,
        pxOrb - 32 * pSc, pyOrb - 32 * pSc,
        64 * pSc, 64 * pSc
      );
      ctx.restore();
    }
    ctx.restore();
  }

  // =========================================================================
  // 2. PHIM HOẠT HÌNH PIXEL-ART 57 GIÂY: TRUYỀN THUYẾT CHÂN NÚI TẢN VIÊN
  //    (60 FPS LIVE IN-ENGINE CUTSCENE DIRECTOR — KHÔNG dùng ảnh .webp tĩnh!)
  // =========================================================================
  var TOTAL_DUR = 57.0;
  var BGM_PATH = 'assets/audio/bgm/tien-tran-thanh-xuan.mp3';

  var SCENES = [
    {
      t0: 0, t1: 8,
      badge: 'CHƯƠNG I · TUYỆT MỆNH NHAI',
      title: 'BA TRĂM NĂM TRƯỚC · ĐẠI CHIẾN KIM ĐAN',
      sub1: 'Ba trăm năm trước, Huyền Thiên Tử độc thủ Tuyệt Mệnh Nhai giữ viên Kim Đan trấn rồng.',
      sub2: 'Sáu đại tông môn vây công — Kim Đan vỡ tan hóa thành bảy luồng linh quang giáng thế.'
    },
    {
      t0: 8, t1: 17,
      badge: 'CHƯƠNG II · CHÂN NÚI TẢN VIÊN',
      title: 'CHÂN NÚI TẢN VIÊN · BẠCH NGỌC KIM LONG',
      sub1: 'Kiếp này tái sinh làm một phàm nhân linh căn mờ nhạt, ngươi tỉnh dậy dưới Chân Núi Tản Viên.',
      sub2: 'Bạch Ngọc Kim Long ngàn năm hộ trì mạch núi, giáng phúc lên ngôi làng nhỏ nơi đạo đồ khởi nguồn.'
    },
    {
      t0: 17, t1: 25,
      badge: 'CHƯƠNG III · ĐẠO LỘ TÂN TU',
      title: 'HÁI DƯỢC · LUYỆN ĐAN · TỌA THIỀN · TRẢM YÊU',
      sub1: 'Từ Thảo Dược Cốc hái linh thảo, khai lò Thăng Long luyện đan, cho đến tọa thiền phá cảnh.',
      sub2: 'Vượt qua Rừng Trúc và Thung Lũng, đối mặt Linh Hổ Trấn Sơn canh giữ cổ linh mạch.'
    },
    {
      t0: 25, t1: 33,
      badge: 'CHƯƠNG IV · LONG UYÊN CỐC',
      title: 'LONG UYÊN CỐC · BIỂN LỬA XÍCH LONG',
      sub1: 'Tiến sâu vào Long Uyên Cốc rực lửa — nơi Thần Thú Xích Long ngàn năm ngự trị giữa dung nham.',
      sub2: 'Đạo hữu sát cánh đồng môn, ngự kiếm phá hỏa diễm đoạt lấy chân đan cổ bảo.'
    },
    {
      t0: 33, t1: 41,
      badge: 'CHƯƠNG V · THÀNH THĂNG LONG & MA ĐỘNG',
      title: 'THĂNG LONG PHỒN HOA · MA ĐỘNG TRỖI DẬY',
      sub1: 'Dưới ánh hoa đăng Thành Thăng Long phồn hoa, trăm tông hội tụ — nhưng bóng tối đang lan dần.',
      sub2: 'Từ vết nứt Ma Động và Yên Lãng Sơn, Hắc A Cẩu cùng Hắc Sát Giáo rục rịch khuấy đảo tam giới.'
    },
    {
      t0: 41, t1: 49,
      badge: 'CHƯƠNG VI · CHÍNH ĐẢO',
      title: 'CHÍNH ĐẢO · TAM HỆ TU · GIAO LONG CẤP 8',
      sub1: 'Giữa biển mây tuyết trắng Chính Đảo, ba mạch Kiếm Tu – Nho Tu – Thiền Tu cùng khai mở đại đạo.',
      sub2: 'Giao Long Cấp 8 cuộn mình quanh đỉnh đảo, chờ bậc Kết Đan đủ bản lĩnh tranh đoạt cơ duyên.'
    },
    {
      t0: 49, t1: 57,
      badge: 'CHƯƠNG VII · KHAI MỞ TIÊN ĐỒ',
      title: 'TU TIÊN ORIGIN · VIẾT LẠI THIÊN MỆNH',
      sub1: 'Phàm Nhân → Luyện Khí → Trúc Cơ → Kết Đan. Hộ Sơn Đại Trận đang chờ người kế thừa.',
      sub2: 'Bạch Ngọc Kim Long đã ban lời chúc phúc — chúc đạo hữu vững bước trên con đường Trường Sinh!'
    }
  ];

  // Live pixel-art actors & props preloaded for the animated cinema
  var CINEMA_ASSETS = {
    daoTruong: 'assets/sprites/costumes/dao-truong-toc-bac-64/full-sheet.png',
    kiemTu:    'assets/sprites/costumes/bach-huyen-dao-bao-64/full-sheet.png',
    nhoTu:     'assets/sprites/costumes/hao-nhien-nho-bao-64/full-sheet.png',
    hacKiem:   'assets/sprites/costumes/hac-tu-kiem-tran-64/full-sheet.png',
    hoLy:      'assets/sprites/costumes/ho-ly-trang-hong-64/full-sheet.png',
    banhTS:    'assets/sprites/npc/banh_tien_sinh_idle.png',
    daiPhu:    'assets/sprites/npc/dai_phu_idle.png',
    hongTy:    'assets/sprites/npc/hong_ty_idle.png',
    kimDan:    'assets/prologue/kim-dan-xich-long-v2.png',
    sword:     'assets/sprites/fx/bang_kiem_luan_sword.png',
    lightning: 'assets/sprites/fx/cuu_u_set.png',
    giaoHead:  'assets/sprites/fx/giao_long_head.png',
    giaoBody:  GIAO_BODY_SRC,
    xichHead:  'assets/sprites/fx/xich_long_head.png?v=xl1',
    xichBody:  XICH_BODY_SRC,
    clouds:    'assets/objects/tam_gioi_clouds.png',
    nha:       'assets/objects/llv_nha.png',
    thap:      'assets/objects/pvd_thap.png',
    stele:     'assets/objects/tan_vien_stele.png',
    banner:    'assets/objects/tan_vien_lantern_banner.png',
    treeWide:  'assets/objects/forest_tree_ancient_wide.png',
    bamboo:    'assets/objects/bich_ngoc_co_moc_cao.png',
    herb:      'assets/objects/herb.png',
    campfire:  'assets/objects/campfire_6.png',
    danLo:     'assets/objects/dan_lo_thang_long.png',
    drgStatue: 'assets/objects/long_uyen_dragon_statue.png',
    brazier:   'assets/objects/long_uyen_brazier.png',
    bossTiger: 'assets/sprites/mob/linh_ho_tran_son.png',
    bossXich:  'assets/sprites/mob/than_thu_xich_long_v2.png',
    bossHac:   'assets/sprites/mob/hac_a_cau.png'
  };

  function preloadCinemaAssets() {
    getImg(DRAGON_BODY_SRC);
    getImg(DRAGON_PARTS_SRC);
    getImg(GIAO_BODY_SRC);
    getImg(XICH_BODY_SRC);
    for (var k in CINEMA_ASSETS) {
      if (Object.prototype.hasOwnProperty.call(CINEMA_ASSETS, k)) getImg(CINEMA_ASSETS[k]);
    }
  }

  // --- Synthesized Cinematic Web Audio SFX (Thunder, Kim Dan Shatter, Sword Whoosh, Temple Bell!) ---
  var sfxState = { ac: null, fired: {} };
  function ensureAudioCtx() {
    if (sfxState.ac) return sfxState.ac;
    var Ctx = typeof window !== 'undefined' && (window.AudioContext || window.webkitAudioContext);
    if (!Ctx) return null;
    try { sfxState.ac = new Ctx(); } catch (_e) { sfxState.ac = null; }
    return sfxState.ac;
  }

  function playCinemaSfx(kind) {
    if (playerState.muted) return;
    var ac = ensureAudioCtx();
    if (!ac) return;
    if (ac.state === 'suspended') { try { ac.resume(); } catch (_e) {} }
    var now = ac.currentTime;
    try {
      if (kind === 'bell') {
        // Resonant Xianxia bronze temple bell chord
        var freqs = [220, 440.8, 659.2, 882];
        for (var i = 0; i < freqs.length; i++) {
          var o = ac.createOscillator();
          var g = ac.createGain();
          o.type = i === 0 ? 'sine' : 'triangle';
          o.frequency.setValueAtTime(freqs[i], now);
          g.gain.setValueAtTime(0.09 / (i + 1), now);
          g.gain.exponentialRampToValueAtTime(0.0005, now + 2.4 - i * 0.35);
          o.connect(g); g.connect(ac.destination);
          o.start(now); o.stop(now + 2.5);
        }
      } else if (kind === 'boom') {
        // Deep Kim Dan / thunder impact boom
        var ob = ac.createOscillator();
        var gb = ac.createGain();
        ob.type = 'sawtooth';
        ob.frequency.setValueAtTime(128, now);
        ob.frequency.exponentialRampToValueAtTime(32, now + 0.85);
        gb.gain.setValueAtTime(0.16, now);
        gb.gain.exponentialRampToValueAtTime(0.001, now + 0.9);
        ob.connect(gb); gb.connect(ac.destination);
        ob.start(now); ob.stop(now + 0.95);
      } else if (kind === 'sword') {
        // Crisp metallic spirit-sword slash chime
        var os = ac.createOscillator();
        var gs = ac.createGain();
        os.type = 'triangle';
        os.frequency.setValueAtTime(1480, now);
        os.frequency.exponentialRampToValueAtTime(360, now + 0.28);
        gs.gain.setValueAtTime(0.08, now);
        gs.gain.exponentialRampToValueAtTime(0.001, now + 0.3);
        os.connect(gs); gs.connect(ac.destination);
        os.start(now); os.stop(now + 0.32);
      } else if (kind === 'chime') {
        // Celestial dragon blessing shimmer arpeggio
        var notes = [523.25, 659.25, 783.99, 1046.5];
        for (var j = 0; j < notes.length; j++) {
          var oc = ac.createOscillator();
          var gc = ac.createGain();
          oc.type = 'sine';
          oc.frequency.setValueAtTime(notes[j], now + j * 0.09);
          gc.gain.setValueAtTime(0.055, now + j * 0.09);
          gc.gain.exponentialRampToValueAtTime(0.0005, now + j * 0.09 + 0.85);
          oc.connect(gc); gc.connect(ac.destination);
          oc.start(now + j * 0.09); oc.stop(now + j * 0.09 + 0.9);
        }
      }
    } catch (_e) {}
  }

  var SFX_CUES = [
    { id: 'c1_boom', t: 5.55, kind: 'boom' },
    { id: 'c2_chime', t: 8.6, kind: 'chime' },
    { id: 'c3_sword', t: 19.2, kind: 'sword' },
    { id: 'c4_boom', t: 27.6, kind: 'boom' },
    { id: 'c5_slash', t: 36.8, kind: 'sword' },
    { id: 'c6_bell', t: 41.8, kind: 'bell' },
    { id: 'c7_bell', t: 49.6, kind: 'bell' },
    { id: 'c7_chime', t: 51.0, kind: 'chime' }
  ];

  // --- Helper: Draw animated costume actor from 896x512 full-sheet (14x4 frames of 64x128) ---
  // dirRow: 0=South, 1=West, 2=East, 3=North
  // mode: 'walk' (0..3), 'attack' (4..5), 'idle' (6..7), 'meditate' (8..9), 'cast' (10..13)
  function drawCostumeActor(ctx, assetKey, x, y, dirRow, mode, t, scale, label, labelCol) {
    var rec = getImg(CINEMA_ASSETS[assetKey]);
    if (!rec || !rec.ok) return;
    var col = 6;
    if (mode === 'walk') col = Math.floor(t * 7.5) % 4;
    else if (mode === 'attack') col = 4 + (Math.floor(t * 6.0) % 2);
    else if (mode === 'idle') col = 6 + (Math.floor(t * 2.2) % 2);
    else if (mode === 'meditate') col = 8 + (Math.floor(t * 2.0) % 2);
    else if (mode === 'cast') col = 10 + (Math.floor(t * 5.0) % 4);

    var fw = 64, fh = 128;
    var dw = Math.round(fw * scale);
    var dh = Math.round(fh * scale);

    // Soft pixel ground shadow
    ctx.save();
    ctx.fillStyle = 'rgba(6, 10, 14, 0.42)';
    ctx.beginPath();
    ctx.ellipse(x, y + 4 * scale, 18 * scale, 7 * scale, 0, 0, TWO_PI);
    ctx.fill();
    ctx.imageSmoothingEnabled = false;
    ctx.drawImage(rec.img, col * fw, dirRow * fh, fw, fh, Math.round(x - dw * 0.5), Math.round(y - dh * 0.86), dw, dh);
    if (label) {
      ctx.font = '700 ' + Math.round(13 * Math.max(0.85, scale * 0.72)) + 'px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.lineWidth = 3.5;
      ctx.strokeStyle = 'rgba(8, 10, 14, 0.92)';
      ctx.strokeText(label, x, y - dh * 0.88);
      ctx.fillStyle = labelCol || '#a8f0ff';
      ctx.fillText(label, x, y - dh * 0.88);
    }
    ctx.restore();
  }

  // Exact original packed attack rects for legacy 2048x2048 linh_ho_tran_son.png (if server has pre-reskin PNG!)
  var LEGACY_TIGER_RECTS = [
    [486, 1332, 242, 236], [1812, 378, 226, 330], [1542, 1064, 252, 248],
    [0, 1064, 262, 266],   [1226, 1332, 264, 234], [1492, 1332, 246, 234]
  ];

  // --- Helper: Draw animated Boss matched 100% by ACTUAL loaded image dimensions + live NS.ENEMY_DEFS ---
  function drawAnimatedBoss(ctx, enemyType, assetKey, x, y, t, targetH, flipX, glowCol) {
    var def = LIVE_NS && LIVE_NS.ENEMY_DEFS && LIVE_NS.ENEMY_DEFS[enemyType];
    var useNgang = def && def.ngang && def.ngang.sheet && def.ngang.anh;
    var sheet = (useNgang ? def.ngang.sheet : (def && def.sheet)) || null;
    var img = null, imgW = 0, imgH = 0;

    // 1. Prefer the exact live texture already loaded by NS.Assets so sheet & image ALWAYS match!
    if (LIVE_NS && LIVE_NS.Assets && LIVE_NS.Assets.mob) {
      var mobKey = useNgang ? def.ngang.anh : enemyType;
      var liveIm = LIVE_NS.Assets.mob(mobKey);
      if (liveIm && (liveIm.naturalWidth || liveIm.width)) {
        img = liveIm;
        imgW = liveIm.naturalWidth || liveIm.width;
        imgH = liveIm.naturalHeight || liveIm.height;
      }
    }
    // 2. Fallback to direct path image
    if (!img) {
      var src = useNgang ? ('assets/sprites/mob/' + def.ngang.anh + '.png') : CINEMA_ASSETS[assetKey];
      var rec = getImg(src);
      if (!rec || !rec.ok) return;
      img = rec.img;
      imgW = rec.w;
      imgH = rec.h;
    }

    var sx = 0, sy = 0, sw = 0, sh = 0;
    var anims = sheet && sheet.anims;
    var anim = (anims && (anims.attack || anims.run || anims.walk || anims.idle)) || null;

    // CASE 0: Exact known pixel-dimension signatures (100% immune even when mob-boss-vfx.js patches def.sheet
    //         while server still serves legacy PNGs!)
    if (enemyType === 'linh_ho_tran_son' && (imgW >= 1800 || imgH >= 1650)) {
      // Legacy 2048x1804 / 2048x2048 TexturePacker atlas!
      var rects = (sheet && sheet.rects && sheet.rects.length >= 32) ? sheet.rects : null;
      if (rects) {
        var idxR = 26 + (Math.floor(t * 7.0) % 6);
        var rr = rects[idxR];
        sx = rr[0]; sy = rr[1]; sw = rr[2]; sh = rr[3];
      } else {
        var lr = LEGACY_TIGER_RECTS[Math.floor(t * 7.0) % LEGACY_TIGER_RECTS.length];
        sx = lr[0]; sy = lr[1]; sw = lr[2]; sh = lr[3];
      }
    } else if (enemyType === 'hac_a_cau' && imgW === 640 && imgH === 480) {
      // Legacy front hac_a_cau.png: exact 5 cols x 3 rows (128x160 per cell!), attack frames 10..13!
      var fiH = 10 + (Math.floor(t * 6.5) % 4);
      sx = (fiH % 5) * 128; sy = Math.floor(fiH / 5) * 160; sw = 128; sh = 160;
    } else if (enemyType === 'hac_a_cau' && imgW === 1120 && imgH === 480) {
      // Legacy side hac_a_cau_ngang.png: exact 5 cols x 3 rows (224x160 per cell!), attack frames 10..13!
      var fiN = 10 + (Math.floor(t * 6.5) % 4);
      sx = (fiN % 5) * 224; sy = Math.floor(fiN / 5) * 160; sw = 224; sh = 160;
    } else if (enemyType === 'than_thu_xich_long' && imgW === 1024 && imgH % 144 === 0) {
      // Legacy than_thu_xich_long_v2.png: exact 4 cols (256x144 per cell!), attack frames 5..7!
      var fiX = 5 + (Math.floor(t * 6.0) % 3);
      sx = (fiX % 4) * 256; sy = Math.floor(fiX / 4) * 144; sw = 256; sh = 144;
    } else if (enemyType === 'than_thu_xich_long' && imgW === 1088 && imgH === 272) {
      // Legacy than_thu_xich_long.png: exact 8 cols x 4 rows (136x68 per cell!), attack frames 14..18!
      var fiX0 = 14 + (Math.floor(t * 7.0) % 5);
      sx = (fiX0 % 8) * 136; sy = Math.floor(fiX0 / 8) * 68; sw = 136; sh = 68;
    } else if (enemyType === 'than_thu_xich_long' && imgW === 1920 && imgH === 1536) {
      // Brand-new TRUE Dragon-Headed Hoa Ky Lan (6 cols x 6 rows of 320x256, flame-breath & roar frames 13..17!)
      var afQL = 13 + (Math.floor(t * 6.5) % 4);
      sx = (afQL % 6) * 320; sy = Math.floor(afQL / 6) * 256; sw = 320; sh = 256;
    } else if (enemyType === 'linh_ho_tran_son' && imgW === 1024 && imgH === 1288) {
      // Evolved Hi-Res Linh Ho Tran Son (4 cols x 7 rows of 256x184, attack frames 10..13 / 16..19!)
      var afLH = 16 + (Math.floor(t * 6.0) % 4);
      sx = (afLH % 4) * 256; sy = Math.floor(afLH / 4) * 184; sw = 256; sh = 184;
    } else if (imgW === 1920 && imgH === 1536) {
      // New Hi-Res 6x6 sheet (320x256 per cell — Hac A Cau & Hoa Ky Lan, attack row 2!)
      var afHR = Math.floor(t * 6.0) % 4;
      sx = afHR * 320; sy = 2 * 256; sw = 320; sh = 256;
    } else if (imgW === 1440 && imgH === 1200) {
      // Legacy 6x6 reskinned boss sheet (240x200 per cell, row 2 = attack!)
      var af6 = Math.floor(t * 6.0) % 4;
      sx = af6 * 240; sy = 2 * 200; sw = 240; sh = 200;
    } else if (imgW === 1536 && imgH === 1248) {
      // Legacy 6x6 reskinned Xich Long v2 sheet (256x208 per cell, row 2 = attack!)
      var afX6 = Math.floor(t * 6.0) % 4;
      sx = afX6 * 256; sy = 2 * 208; sw = 256; sh = 208;
    }

    // CASE A: Generic packed rects from live ENEMY_DEFS
    if (sw <= 0 && sheet && sheet.rects && sheet.rects.length) {
      var startR = anim ? anim[0] : 0;
      var cntR = anim ? Math.max(1, anim[1]) : Math.min(6, sheet.rects.length);
      var ri = (startR + (Math.floor(t * 7.0) % cntR)) % sheet.rects.length;
      var r = sheet.rects[ri];
      if (r && r[0] + r[2] <= imgW + 2 && r[1] + r[3] <= imgH + 2) {
        sx = r[0]; sy = r[1]; sw = r[2]; sh = r[3];
      }
    }
    // CASE B: Uniform grid from live ENEMY_DEFS — ONLY if cols*fw EXACTLY matches imgW (never <=)!
    if (sw <= 0 && sheet && sheet.cols && sheet.fw && sheet.fh &&
        Math.abs(sheet.cols * sheet.fw - imgW) <= 4 && imgH >= sheet.fh) {
      var maxFrames = sheet.cols * Math.max(1, Math.floor(imgH / sheet.fh));
      var startC = anim ? anim[0] : 0;
      var cntC = anim ? Math.max(1, anim[1]) : Math.min(4, maxFrames);
      var fi = (startC + (Math.floor(t * 6.5) % cntC)) % maxFrames;
      sx = (fi % sheet.cols) * sheet.fw;
      sy = Math.floor(fi / sheet.cols) * sheet.fh;
      sw = sheet.fw;
      sh = sheet.fh;
    }
    // CASE C: Safe fallback by clean divisor
    if (sw <= 0) {
      var cols = imgW % 5 === 0 ? 5 : (imgW % 6 === 0 ? 6 : 4);
      var rows = imgH % 3 === 0 ? 3 : Math.max(1, Math.round(imgH / (imgW / cols)));
      sw = Math.floor(imgW / cols);
      sh = Math.floor(imgH / rows);
      var af = Math.floor(t * 6.0) % Math.min(4, cols);
      sx = af * sw;
      sy = 0;
    }

    if (sw <= 0 || sh <= 0) return;
    var sc = (targetH || 220) / sh;
    var dw = Math.round(sw * sc);
    var dh = Math.round(sh * sc);
    ctx.save();
    ctx.fillStyle = 'rgba(6, 8, 12, 0.45)';
    ctx.beginPath();
    ctx.ellipse(x, y + dh * 0.36, dw * 0.34, dh * 0.11, 0, 0, TWO_PI);
    ctx.fill();
    ctx.translate(Math.round(x), Math.round(y));
    if (flipX) ctx.scale(-1, 1);
    ctx.imageSmoothingEnabled = false;
    if (glowCol) { ctx.shadowColor = glowCol; ctx.shadowBlur = 22; }
    ctx.drawImage(img, sx, sy, sw, sh, -dw >> 1, -dh >> 1, dw, dh);
    ctx.restore();
  }

  // --- Helper: Draw single animated NPC frame from 128x128 (2x1 of 64x128) ---
  function drawNpcIdle(ctx, assetKey, x, y, t, scale, label) {
    var rec = getImg(CINEMA_ASSETS[assetKey]);
    if (!rec || !rec.ok) return;
    var col = Math.floor(t * 2.2) % 2;
    var fw = 64, fh = 128;
    var dw = Math.round(fw * scale);
    var dh = Math.round(fh * scale);
    ctx.save();
    ctx.fillStyle = 'rgba(6, 10, 14, 0.38)';
    ctx.beginPath();
    ctx.ellipse(x, y + 4 * scale, 16 * scale, 6 * scale, 0, 0, TWO_PI);
    ctx.fill();
    ctx.imageSmoothingEnabled = false;
    ctx.drawImage(rec.img, col * fw, 0, fw, fh, Math.round(x - dw * 0.5), Math.round(y - dh * 0.86), dw, dh);
    if (label) {
      ctx.font = '700 12px "Segoe UI", system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.lineWidth = 3;
      ctx.strokeStyle = 'rgba(8, 10, 14, 0.9)';
      ctx.strokeText(label, x, y - dh * 0.88);
      ctx.fillStyle = '#ffe8a4';
      ctx.fillText(label, x, y - dh * 0.88);
    }
    ctx.restore();
  }

  // --- Helper: Crisp Pixel-Art Tile Arena Ground Generator (cached offscreen!) ---
  var TILE_CACHE = {};
  function getTilePatternCanvas(theme) {
    if (TILE_CACHE[theme]) return TILE_CACHE[theme];
    if (typeof document === 'undefined') return null;
    var c = document.createElement('canvas');
    c.width = 64; c.height = 64;
    var g = c.getContext('2d');
    if (theme === 'grass') {
      g.fillStyle = '#48763e'; g.fillRect(0, 0, 64, 64);
      var tufts = [[6,8,'#5a8e4a'],[22,18,'#3a6432'],[42,10,'#6aa054'],[14,44,'#5c924c'],[50,36,'#3c6634'],[30,52,'#629a50'],[54,54,'#385e30']];
      for (var i = 0; i < tufts.length; i++) {
        g.fillStyle = tufts[i][2];
        g.fillRect(tufts[i][0], tufts[i][1], 6, 4);
        g.fillRect(tufts[i][0] + 2, tufts[i][1] - 2, 2, 4);
      }
      // tiny wildflowers
      g.fillStyle = '#fff0a4'; g.fillRect(26, 28, 2, 2);
      g.fillStyle = '#ffd2e0'; g.fillRect(52, 16, 2, 2);
    } else if (theme === 'stone_dark') {
      g.fillStyle = '#1b1d28'; g.fillRect(0, 0, 64, 64);
      g.strokeStyle = '#0e1018'; g.lineWidth = 2;
      g.strokeRect(1, 1, 30, 30); g.strokeRect(33, 1, 30, 30);
      g.strokeRect(1, 33, 30, 30); g.strokeRect(33, 33, 30, 30);
      g.fillStyle = '#262a3a'; g.fillRect(3, 3, 24, 4); g.fillRect(35, 35, 24, 4);
      g.fillStyle = '#32384c'; g.fillRect(10, 14, 6, 2); g.fillRect(42, 48, 8, 2);
    } else if (theme === 'lava') {
      g.fillStyle = '#241012'; g.fillRect(0, 0, 64, 64);
      g.strokeStyle = '#d84414'; g.lineWidth = 2;
      g.beginPath(); g.moveTo(0, 18); g.lineTo(24, 28); g.lineTo(44, 14); g.lineTo(64, 24); g.stroke();
      g.beginPath(); g.moveTo(18, 64); g.lineTo(32, 42); g.lineTo(64, 52); g.stroke();
      g.strokeStyle = '#ffb838'; g.lineWidth = 1; g.stroke();
    } else if (theme === 'snow') {
      g.fillStyle = '#dcebfa'; g.fillRect(0, 0, 64, 64);
      g.strokeStyle = '#9dbcd8'; g.lineWidth = 1;
      g.strokeRect(0.5, 0.5, 31, 31); g.strokeRect(32.5, 32.5, 31, 31);
      g.fillStyle = '#f2faff'; g.fillRect(4, 4, 20, 6); g.fillRect(36, 36, 20, 6);
      g.fillStyle = '#b6d2ec'; g.fillRect(18, 48, 10, 4);
    } else if (theme === 'city') {
      g.fillStyle = '#3b3444'; g.fillRect(0, 0, 64, 64);
      g.strokeStyle = '#221c2a'; g.lineWidth = 2;
      g.strokeRect(1, 1, 30, 30); g.strokeRect(33, 1, 30, 30);
      g.strokeRect(1, 33, 30, 30); g.strokeRect(33, 33, 30, 30);
      g.fillStyle = '#4c4458'; g.fillRect(4, 4, 22, 6); g.fillRect(36, 36, 22, 6);
    }
    TILE_CACHE[theme] = c;
    return c;
  }

  function fillTiledGround(ctx, x0, y0, w, h, theme, scrollX, scrollY) {
    var tile = getTilePatternCanvas(theme);
    if (!tile) { ctx.fillStyle = '#182428'; ctx.fillRect(x0, y0, w, h); return; }
    ctx.save();
    ctx.beginPath();
    ctx.rect(x0, y0, w, h);
    ctx.clip();
    ctx.imageSmoothingEnabled = false;
    var ox = ((scrollX || 0) % 64 + 64) % 64;
    var oy = ((scrollY || 0) % 64 + 64) % 64;
    for (var ty = y0 - oy; ty < y0 + h + 64; ty += 64) {
      for (var tx = x0 - ox; tx < x0 + w + 64; tx += 64) {
        ctx.drawImage(tile, Math.round(tx), Math.round(ty));
      }
    }
    ctx.restore();
  }

  function drawFormationRing(ctx, cx, cy, rx, ry, rot, col1, col2, alpha) {
    ctx.save();
    ctx.translate(cx, cy);
    ctx.scale(1, ry / rx);
    ctx.globalAlpha = alpha;
    ctx.strokeStyle = col1;
    ctx.lineWidth = 2.6;
    ctx.beginPath(); ctx.arc(0, 0, rx, 0, TWO_PI); ctx.stroke();

    ctx.strokeStyle = col2;
    ctx.lineWidth = 1.6;
    ctx.beginPath(); ctx.arc(0, 0, rx * 0.78, 0, TWO_PI); ctx.stroke();

    // Rotating octagon Bagua rune geometry!
    ctx.rotate(rot);
    ctx.beginPath();
    for (var i = 0; i < 8; i++) {
      var a = (i / 8) * TWO_PI;
      var x = Math.cos(a) * rx * 0.92;
      var y = Math.sin(a) * rx * 0.92;
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.closePath();
    ctx.stroke();

    // Inner counter-star
    ctx.rotate(-rot * 2);
    ctx.strokeStyle = col1;
    for (var j = 0; j < 8; j++) {
      var ja = (j / 8) * TWO_PI;
      ctx.beginPath();
      ctx.moveTo(Math.cos(ja) * rx * 0.42, Math.sin(ja) * rx * 0.42);
      ctx.lineTo(Math.cos(ja) * rx * 0.76, Math.sin(ja) * rx * 0.76);
      ctx.stroke();
    }
    ctx.restore();
  }

  function drawSpaceCracks(ctx, cx, cy, radius, progress, colCore) {
    if (progress <= 0) return;
    ctx.save();
    ctx.translate(cx, cy);
    ctx.globalCompositeOperation = 'lighter';
    var arms = 9;
    for (var i = 0; i < arms; i++) {
      var ang = (i / arms) * TWO_PI + 0.28;
      var len = radius * progress * (0.72 + (i % 3) * 0.16);
      ctx.beginPath();
      ctx.moveTo(0, 0);
      var px = 0, py = 0;
      for (var s = 1; s <= 5; s++) {
        var f = s / 5;
        var jit = Math.sin(i * 7.3 + s * 4.1) * 18 * f;
        px = Math.cos(ang) * len * f - Math.sin(ang) * jit;
        py = Math.sin(ang) * len * f + Math.cos(ang) * jit;
        ctx.lineTo(px, py);
      }
      ctx.strokeStyle = colCore || '#ffd872';
      ctx.lineWidth = 4.5 * (1 - progress * 0.35);
      ctx.stroke();
      ctx.strokeStyle = '#ffffff';
      ctx.lineWidth = 1.8;
      ctx.stroke();
    }
    ctx.restore();
  }

  function drawSpiritLeyLines(ctx, W, H, t, col) {
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    for (var k = 0; k < 2; k++) {
      var ph = t * (0.55 + k * 0.25) + k * 2.2;
      var yb = H * (0.28 + k * 0.36);
      var gr = ctx.createLinearGradient(0, yb - 70, W, yb + 70);
      gr.addColorStop(0, 'rgba(255,255,255,0)');
      gr.addColorStop(0.25, col);
      gr.addColorStop(0.55, '#ffffff');
      gr.addColorStop(0.82, col);
      gr.addColorStop(1, 'rgba(255,255,255,0)');
      ctx.strokeStyle = gr;
      ctx.globalAlpha = 0.22;
      ctx.lineWidth = 7 - k * 2;
      ctx.beginPath();
      for (var x = 0; x <= W; x += 32) {
        var u = x / W;
        var y = yb + Math.sin(u * 4.2 + ph) * 58 + Math.cos(u * 2.1 - ph * 0.7) * 28;
        if (x === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
      }
      ctx.stroke();
      ctx.globalAlpha = 0.65;
      ctx.lineWidth = 2;
      ctx.stroke();
    }
    ctx.restore();
  }

  // Dedicated cinema rig for Bạch Ngọc Kim Long starring in Scenes 2 & 7!
  var cinemaDragonRig = createDragonRig(-120, 260, 0);

  // =========================================================================
  // 2B. 7 CẢNH HOẠT HÌNH PIXEL-ART 60 FPS (MỖI CẢNH LÀ 1 ĐOẠN PHIM ĐỘC LẬP!)
  // =========================================================================
  function drawScene1_TuyetMenhNhai(ctx, W, H, t, lt) {
    // Camera shake when swords impact & when Kim Dan shatters at t=5.6s!
    var shatterT = clamp01((t - 5.5) / 2.2);
    var shake = (t > 2.2 && t < 5.5) ? Math.sin(t * 48) * 3.5 : (shatterT > 0 && shatterT < 0.35 ? Math.sin(t * 72) * 14 * (1 - shatterT / 0.35) : 0);

    ctx.save();
    ctx.translate(shake, shake * 0.6);

    // Stormy abyssal tile arena
    fillTiledGround(ctx, -20, -20, W + 40, H + 40, 'stone_dark', t * 8, 0);
    var bg = ctx.createRadialGradient(W * 0.5, H * 0.48, 60, W * 0.5, H * 0.5, W * 0.65);
    bg.addColorStop(0, 'rgba(130, 28, 38, 0.32)');
    bg.addColorStop(0.65, 'rgba(24, 10, 24, 0.55)');
    bg.addColorStop(1, 'rgba(6, 4, 10, 0.90)');
    ctx.fillStyle = bg;
    ctx.fillRect(-20, -20, W + 40, H + 40);

    // Drifting storm clouds
    var clRec = getImg(CINEMA_ASSETS.clouds);
    if (clRec && clRec.ok) {
      ctx.save();
      ctx.globalAlpha = 0.24;
      ctx.imageSmoothingEnabled = false;
      for (var c = 0; c < 4; c++) {
        var cx = ((c * 380 - t * (48 + c * 12)) % (W + 420) + W + 420) % (W + 420) - 210;
        ctx.drawImage(clRec.img, 0, 0, clRec.w / 3, clRec.h, cx, 60 + c * 145, 360, 120);
      }
      ctx.restore();
    }

    // Center rotating golden defense array around Huyền Thiên Tử
    var hx = W * 0.50, hy = H * 0.58;
    drawFormationRing(ctx, hx, hy + 10, 138, 62, t * 1.4, '#ffd452', '#ff8c42', 0.85 * (1 - shatterT * 0.8));

    // 6 Sect Masters surrounding Tuyệt Mệnh Nhai casting flying swords!
    var masters = [
      { k: 'hacKiem', x: 185, y: 295, d: 2, name: 'Hắc Sát Trưởng Lão' },
      { k: 'kiemTu',  x: 150, y: 455, d: 2, name: 'Kiếm Tông Sư Tổ' },
      { k: 'nhoTu',   x: 240, y: 575, d: 2, name: 'Nho Tông Chưởng Môn' },
      { k: 'hoLy',    x: 1095, y: 295, d: 1, name: 'Hợp Hoan Cung Chủ' },
      { k: 'kiemTu',  x: 1130, y: 455, d: 1, name: 'Băng Tông Trưởng Lão' },
      { k: 'hacKiem', x: 1040, y: 575, d: 1, name: 'U Minh Tông Chủ' }
    ];
    for (var mi = 0; mi < masters.length; mi++) {
      var m = masters[mi];
      var pushOut = shatterT * 95 * (m.x < W * 0.5 ? -1 : 1);
      drawCostumeActor(ctx, m.k, m.x + pushOut, m.y, m.d, t < 1.2 ? 'walk' : 'cast', t + mi * 0.3, 1.35, m.name, '#ffcaa0');
    }

    // Huyền Thiên Tử holding off all 6 sects in the center!
    drawCostumeActor(ctx, 'daoTruong', hx, hy, 0, t < 5.5 ? 'cast' : 'idle', t, 1.65, 'Huyền Thiên Tử', '#ffe88a');

    // Blazing spinning Kim Đan Trấn Long levitating above Huyền Thiên Tử!
    var kdRec = getImg(CINEMA_ASSETS.kimDan);
    if (kdRec && kdRec.ok && shatterT < 0.35) {
      var kdSc = (0.17 + 0.02 * Math.sin(t * 7)) * (1 + shatterT * 2.2);
      var kdSz = kdRec.w * kdSc;
      ctx.save();
      ctx.globalAlpha = 1 - shatterT * 2.8;
      ctx.translate(hx, hy - 140 + Math.sin(t * 4) * 7);
      ctx.rotate(t * 0.9);
      ctx.shadowColor = '#ffb430';
      ctx.shadowBlur = 32;
      ctx.drawImage(kdRec.img, -kdSz * 0.5, -kdSz * 0.5, kdSz, kdSz);
      ctx.restore();
    }

    // 6 blazing flying spirit swords streaking from the 6 Sect Masters slamming into golden barrier!
    var swRec = getImg(CINEMA_ASSETS.sword);
    if (t > 1.2 && t < 5.7) {
      for (var si = 0; si < masters.length; si++) {
        var ms = masters[si];
        var prog = ((t * 1.15 + si * 0.19) % 1.0);
        var tx = lerp(ms.x, hx, prog * 0.84);
        var ty = lerp(ms.y - 50, hy - 55, prog * 0.84);
        var ang = Math.atan2((hy - 55) - (ms.y - 50), hx - ms.x);
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        ctx.strokeStyle = si % 2 === 0 ? '#78e6ff' : '#ff6870';
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.moveTo(tx - Math.cos(ang) * 72, ty - Math.sin(ang) * 72);
        ctx.lineTo(tx, ty);
        ctx.stroke();
        if (swRec && swRec.ok) {
          ctx.translate(tx, ty);
          ctx.rotate(ang + PI * 0.25);
          ctx.imageSmoothingEnabled = false;
          ctx.drawImage(swRec.img, -28, -28, 56, 56);
        }
        ctx.restore();
      }
      // Glowing golden barrier dome sparks
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      ctx.strokeStyle = 'rgba(255, 224, 110, 0.72)';
      ctx.lineWidth = 4;
      ctx.beginPath();
      ctx.arc(hx, hy - 56, 112 + Math.sin(t * 28) * 3, 0, TWO_PI);
      ctx.stroke();
      ctx.restore();
    }

    // Lightning bolts flashing during battle (8 exact 170x224 frames!)
    var lRec = getImg(CINEMA_ASSETS.lightning);
    if (lRec && lRec.ok && Math.sin(t * 11.5) > 0.72) {
      var lf = Math.floor(t * 18) % 8;
      var lfw = Math.floor(lRec.w / 8);
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(lRec.img, lf * lfw, 0, lfw, lRec.h, hx - 110, 45, 220, 310);
      ctx.restore();
    }

    // DRAMATIC KIM ĐAN SHATTER AT t = 5.5s -> space cracks + 7 golden meteors soaring away!
    if (shatterT > 0) {
      drawSpaceCracks(ctx, hx, hy - 95, 520, Math.min(1, shatterT * 2.2), '#ffd24c');
      // 7 shooting golden spirit stars streaking toward Chân Núi Tản Viên!
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      for (var st = 0; st < 7; st++) {
        var sa = -PI * 0.85 + (st / 6) * PI * 0.7;
        var dist = shatterT * 780;
        var sx = hx + Math.cos(sa) * dist;
        var sy = (hy - 95) + Math.sin(sa) * dist * 0.65;
        ctx.strokeStyle = '#ffe888';
        ctx.lineWidth = 5;
        ctx.beginPath();
        ctx.moveTo(sx - Math.cos(sa) * 90, sy - Math.sin(sa) * 60);
        ctx.lineTo(sx, sy);
        ctx.stroke();
        ctx.fillStyle = '#ffffff';
        ctx.beginPath(); ctx.arc(sx, sy, 7, 0, TWO_PI); ctx.fill();
      }
      if (shatterT < 0.25) {
        ctx.fillStyle = 'rgba(255, 248, 210, ' + (1 - shatterT / 0.25) * 0.82 + ')';
        ctx.fillRect(-20, -20, W + 40, H + 40);
      }
      ctx.restore();
    }
    ctx.restore();
  }

  function drawScene2_ChanNuiTanVien(ctx, W, H, t, lt) {
    // Smooth cinematic pan over living pixel-art Chân Núi Tản Viên village!
    var panX = lerp(0, 240, smoothstep(lt));
    fillTiledGround(ctx, 0, 0, W, H, 'grass', panX, 0);

    // Warm sunlit village cobblestone plaza & winding turquoise mountain brook!
    ctx.save();
    ctx.translate(-panX, 0);
    // Cobblestone village square
    ctx.fillStyle = '#b9a684';
    ctx.fillRect(260, 390, 920, 165);
    ctx.fillStyle = '#cbb996';
    ctx.fillRect(274, 404, 892, 136);
    // Shimmering turquoise stream flowing across bottom
    ctx.fillStyle = '#3da8b8';
    ctx.fillRect(0, 585, 1600, 145);
    ctx.fillStyle = 'rgba(216, 255, 248, 0.45)';
    for (var ri = 0; ri < 26; ri++) {
      var rx = ((ri * 78 + t * 54) % 1580);
      var ry = 602 + (ri % 5) * 24;
      ctx.fillRect(Math.round(rx), ry, 34, 4);
    }

    // Authentic pixel-art village architecture, trees, banners, stele & campfire!
    ctx.imageSmoothingEnabled = false;
    var nha = getImg(CINEMA_ASSETS.nha);
    var tree = getImg(CINEMA_ASSETS.treeWide);
    var stele = getImg(CINEMA_ASSETS.stele);
    var ban = getImg(CINEMA_ASSETS.banner);
    var camp = getImg(CINEMA_ASSETS.campfire);
    var herb = getImg(CINEMA_ASSETS.herb);
    var banh = getImg(CINEMA_ASSETS.banhTS);
    var daip = getImg(CINEMA_ASSETS.daiPhu);
    var hong = getImg(CINEMA_ASSETS.hongTy);

    if (tree && tree.ok) {
      var trees = [[80, 90], [220, 60], [820, 70], [1080, 90], [1340, 75], [140, 420], [1260, 410]];
      for (var ti = 0; ti < trees.length; ti++) {
        ctx.drawImage(tree.img, trees[ti][0], trees[ti][1], tree.w * 2.2, tree.h * 2.2);
      }
    }
    if (nha && nha.ok) {
      // llv_nha.png is 3 distinct village house variants (120x104 each)!
      var hW = Math.floor(nha.w / 3);
      ctx.drawImage(nha.img, 0,      0, hW, nha.h, 310, 180, hW * 2.1, nha.h * 2.1);
      ctx.drawImage(nha.img, hW,     0, hW, nha.h, 640, 175, hW * 2.1, nha.h * 2.1);
      ctx.drawImage(nha.img, hW * 2, 0, hW, nha.h, 990, 185, hW * 2.0, nha.h * 2.0);
    }
    if (stele && stele.ok) ctx.drawImage(stele.img, 555, 318, stele.w * 1.9, stele.h * 1.9);
    if (ban && ban.ok) {
      ctx.drawImage(ban.img, 265, 310, ban.w * 1.7, ban.h * 1.7);
      ctx.drawImage(ban.img, 935, 310, ban.w * 1.7, ban.h * 1.7);
    }
    if (camp && camp.ok) {
      var cf = Math.floor(t * 7) % 3;
      var cfw = Math.floor(camp.w / 3);
      ctx.drawImage(camp.img, cf * cfw, 0, cfw, camp.h, 765, 435, cfw * 2.2, camp.h * 2.2);
    }
    if (herb && herb.ok) {
      var hfw = Math.floor(herb.w / 3);
      for (var hi = 0; hi < 5; hi++) {
        ctx.drawImage(herb.img, (hi % 3) * hfw, 0, hfw, herb.h, 190 + hi * 255, 545, hfw * 1.8, herb.h * 1.8);
      }
    }

    // Peaceful village NPCs welcoming the reborn disciple (crisp single animated frames!)
    drawNpcIdle(ctx, 'banhTS', 435, 452, t,       1.38, 'Bành Tiên Sinh');
    drawNpcIdle(ctx, 'hongTy', 875, 456, t + 0.4, 1.38, 'Hồng Tỷ');
    drawNpcIdle(ctx, 'daiPhu', 1110, 452, t + 0.8, 1.38, 'Đại Phu');

    // Reborn young disciple walking peacefully across the village square then looking up at the dragon!
    var walkProg = clamp01(lt / 0.58);
    var heroX = lerp(310, 685, smoothstep(walkProg));
    var heroMode = walkProg < 0.98 ? 'walk' : 'idle';
    drawCostumeActor(ctx, 'kiemTu', heroX, 470, walkProg < 0.98 ? 2 : 3, heroMode, t, 1.48, 'Tân Tu Tản Viên', '#a6ffca');

    // Warm golden sunrise light wash
    var sun = ctx.createRadialGradient(900, 80, 40, 900, 120, 680);
    sun.addColorStop(0, 'rgba(255, 240, 168, 0.34)');
    sun.addColorStop(1, 'rgba(255, 240, 168, 0)');
    ctx.fillStyle = sun;
    ctx.fillRect(0, 0, 1600, H);
    ctx.restore();

    // HERO STAR MOMENT: OUR BRAND-NEW BẠCH NGỌC KIM LONG SOARING ACROSS CHÂN NÚI TẢN VIÊN AT 60 FPS!
    var dTx = lerp(-120, W + 240, lt);
    var dTy = 265 + Math.sin(lt * PI * 2.2) * 78;
    if (lt < 0.03) resetDragonSpine(cinemaDragonRig, -160, 265, 0);
    stepDragonRig(cinemaDragonRig, dTx, dTy, 58, t, 310);
    drawCelestialDragon(ctx, cinemaDragonRig, 0, 0, W, H, t, { scale: 1.05, shadow: true, roaring: lt > 0.42 && lt < 0.62 });
  }

  function drawScene3_FourPanelMontage(ctx, W, H, t, lt) {
    // 4-PANEL LIVE ANIMATED PIXEL-ART SPLIT-SCREEN (exact same awesome format as huyen-khong.mp4!)
    var hw = W >> 1, hh = H >> 1;
    var panels = [
      { x: 0,  y: 0,  badge: '✓ Hái Linh Thảo · Thảo Dược Cốc', theme: 'grass' },
      { x: hw, y: 0,  badge: '✓ Luyện Đan Đạo · Đan Lô Thăng Long', theme: 'stone_dark' },
      { x: 0,  y: hh, badge: '✓ Tọa Thiền Phá Cảnh · Nối Linh Mạch', theme: 'city' },
      { x: hw, y: hh, badge: '✓ Trảm Yêu Trấn Sơn · Linh Hổ', theme: 'grass' }
    ];

    for (var p = 0; p < 4; p++) {
      var pn = panels[p];
      ctx.save();
      ctx.beginPath();
      ctx.rect(pn.x, pn.y, hw, hh);
      ctx.clip();
      fillTiledGround(ctx, pn.x, pn.y, hw, hh, pn.theme, p === 0 ? t * 26 : 0, 0);
      ctx.imageSmoothingEnabled = false;

      var cx = pn.x + hw * 0.5, cy = pn.y + hh * 0.62;
      if (p === 0) {
        // Panel 1: Bamboo grove + glowing herbs + cultivator walking & gathering spirit orbs
        var bm = getImg(CINEMA_ASSETS.bamboo);
        var hb = getImg(CINEMA_ASSETS.herb);
        if (bm && bm.ok) {
          for (var bi = 0; bi < 5; bi++) ctx.drawImage(bm.img, pn.x + 30 + bi * 135, pn.y + 42, bm.w * 1.9, bm.h * 1.9);
        }
        if (hb && hb.ok) {
          var hfw = Math.floor(hb.w / 3);
          for (var hi = 0; hi < 4; hi++) ctx.drawImage(hb.img, (hi % 3) * hfw, 0, hfw, hb.h, pn.x + 90 + hi * 135, pn.y + 250, hfw * 2.0, hb.h * 2.0);
        }
        var wx = pn.x + lerp(130, 480, lt);
        drawCostumeActor(ctx, 'kiemTu', wx, cy + 16, 2, 'walk', t, 1.38, 'Lăng Vân', '#92f8cc');
        // Rising emerald herb essence
        ctx.fillStyle = '#a8ffe0';
        for (var e = 0; e < 8; e++) {
          ctx.fillRect(Math.round(wx + Math.sin(t * 3 + e) * 48), Math.round(cy - ((t * 50 + e * 24) % 120)), 4, 4);
        }
      } else if (p === 1) {
        // Panel 2: Alchemy Furnace + Daoist channeling golden fire into Đan Lô Thăng Long!
        var dl = getImg(CINEMA_ASSETS.danLo);
        drawFormationRing(ctx, cx + 68, cy + 8, 94, 40, t * 1.5, '#ffb844', '#ff6424', 0.72);
        if (dl && dl.ok) {
          var dfw = Math.floor(dl.w / 12);
          var df = Math.floor(t * 9) % 12;
          ctx.drawImage(dl.img, df * dfw, 0, dfw, dl.h, cx + 68 - dfw * 1.1, cy - dl.h * 1.3, dfw * 2.2, dl.h * 2.2);
        }
        drawCostumeActor(ctx, 'daoTruong', cx - 95, cy + 14, 2, 'cast', t, 1.38, 'Thiết Sơn', '#ffd884');
        // Golden alchemy spirit stream flowing from palms into furnace!
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        ctx.strokeStyle = '#ffcf58';
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.moveTo(cx - 58, cy - 34);
        ctx.quadraticCurveTo(cx, cy - 66 + Math.sin(t * 9) * 14, cx + 68, cy - 28);
        ctx.stroke();
        ctx.restore();
      } else if (p === 2) {
        // Panel 3: Lotus meditation inside glowing golden-violet Spirit Circuit!
        drawFormationRing(ctx, cx, cy + 12, 128, 56, -t * 1.1, '#ffd966', '#b88aff', 0.88);
        drawCostumeActor(ctx, 'hoLy', cx, cy + 6 + Math.sin(t * 3.2) * 5, 0, 'meditate', t, 1.42, 'Tô Dao', '#ffb8e4');
        // Swirling qi tendrils converging into meditator
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        for (var q = 0; q < 4; q++) {
          var qa = t * 2.4 + (q / 4) * TWO_PI;
          var qx = cx + Math.cos(qa) * 96;
          var qy = cy + Math.sin(qa) * 42;
          ctx.fillStyle = '#fff4b4';
          ctx.beginPath(); ctx.arc(qx, qy, 5, 0, TWO_PI); ctx.fill();
        }
        ctx.restore();
      } else {
        // Panel 4: Live Boss Battle — Swordsman vs Linh Hổ Trấn Sơn (auto-matched to live sheet!)
        var slashWave = (t * 1.6) % 1.0;
        drawCostumeActor(ctx, 'hacKiem', cx - 135, cy + 16, 2, 'attack', t, 1.38, 'Mặc Ảnh', '#86e2ff');
        drawAnimatedBoss(ctx, 'linh_ho_tran_son', 'bossTiger', cx + 112 + Math.sin(t * 4) * 14, cy - 8, t, 215, true, '#ff9838');
        // Sweeping cyan crescent sword wave flying into Linh Hổ!
        var slX = lerp(cx - 80, cx + 80, slashWave);
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        ctx.strokeStyle = '#7cf5ff';
        ctx.lineWidth = 7;
        ctx.beginPath();
        ctx.arc(slX, cy - 18, 42, -0.95, 0.95);
        ctx.stroke();
        ctx.strokeStyle = '#ffffff';
        ctx.lineWidth = 3;
        ctx.stroke();
        ctx.restore();
      }

      // Crisp Jade Checkmark Pill Badge in top-left of each panel (exact huyen-khong.mp4 look!)
      var byOff = p >= 2 ? 22 : 54;
      ctx.fillStyle = 'rgba(26, 62, 50, 0.88)';
      ctx.strokeStyle = '#92e8c0';
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      ctx.roundRect ? ctx.roundRect(pn.x + 14, pn.y + byOff, 304, 30, 6) : ctx.rect(pn.x + 14, pn.y + byOff, 304, 30);
      ctx.fill();
      ctx.stroke();
      ctx.font = '700 14px "Segoe UI", system-ui, sans-serif';
      ctx.fillStyle = '#e8fff2';
      ctx.textAlign = 'left';
      ctx.fillText(pn.badge, pn.x + 26, pn.y + byOff + 20);
      ctx.restore();
    }

    // Crisp golden grid dividers between the 4 panels
    ctx.strokeStyle = '#d4a64c';
    ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.moveTo(hw, 0); ctx.lineTo(hw, H);
    ctx.moveTo(0, hh); ctx.lineTo(W, hh);
    ctx.stroke();
  }

  function drawScene4_LongUyenCoc(ctx, W, H, t, lt) {
    var shake = Math.sin(t * 36) * (lt > 0.35 && lt < 0.72 ? 5.0 : 1.0);
    ctx.save();
    ctx.translate(shake, shake * 0.5);
    fillTiledGround(ctx, -20, -20, W + 40, H + 40, 'lava', t * 14, t * 6);

    // Fiery volcanic heat vignette
    var vg = ctx.createRadialGradient(W * 0.68, H * 0.50, 40, W * 0.55, H * 0.52, W * 0.65);
    vg.addColorStop(0, 'rgba(255, 118, 28, 0.36)');
    vg.addColorStop(1, 'rgba(18, 4, 8, 0.72)');
    ctx.fillStyle = vg;
    ctx.fillRect(-20, -20, W + 40, H + 40);

    // Authentic pixel-art Dragon Statues & Flickering Fire Braziers of Long Uyên Cốc!
    ctx.imageSmoothingEnabled = false;
    var st = getImg(CINEMA_ASSETS.drgStatue);
    var br = getImg(CINEMA_ASSETS.brazier);
    if (st && st.ok) {
      ctx.drawImage(st.img, 95, 120, st.w * 2.1, st.h * 2.1);
      ctx.drawImage(st.img, 1045, 120, st.w * 2.1, st.h * 2.1);
    }
    if (br && br.ok) {
      ctx.drawImage(br.img, 240, 215, br.w * 1.7, br.h * 1.7);
      ctx.drawImage(br.img, 920, 215, br.w * 1.7, br.h * 1.7);
    }

    // Two heroic disciples fighting side-by-side on the left!
    drawFormationRing(ctx, 275, 485, 128, 52, t * 1.8, '#7ce8ff', '#ffe272', 0.8);
    drawCostumeActor(ctx, 'kiemTu', 245, 465, 2, 'cast', t, 1.55, 'Kiếm Tu', '#86ecff');
    drawCostumeActor(ctx, 'nhoTu',  320, 520, 2, 'attack', t + 0.4, 1.48, 'Đồng Môn', '#ffe488');

    // Thần Thú Xích Long (Rồng thân dài UV-mapped như Giao Long, đỏ thẫm hoàng kim oai phong!)
    var dragonY = 398 + Math.sin(t * 2.8) * 14;
    var xh = getImg(CINEMA_ASSETS.xichHead);
    var xTex = ensureXichBodyTexture();
    var xlN = 260;
    var xsx = new Float32Array(xlN), xsy = new Float32Array(xlN);
    var xMinX = 1e9, xMaxX = -1e9, xMinY = 1e9, xMaxY = -1e9;
    var xlHeadX = 875 + Math.sin(t * 1.9) * 10;
    var xlHeadY = dragonY - 8;
    for (var xi = 0; xi < xlN; xi++) {
      var xf = xi / (xlN - 1);
      var pxX = xlHeadX + xi * 1.48;
      var pyX = xlHeadY + Math.sin(t * 3.4 - xi * 0.036) * (20 + Math.min(26, xi * 0.14)) + Math.sin(xf * PI) * 28;
      xsx[xi] = pxX;
      xsy[xi] = pyX;
      if (pxX < xMinX) xMinX = pxX;
      if (pxX > xMaxX) xMaxX = pxX;
      if (pyX < xMinY) xMinY = pyX;
      if (pyX > xMaxY) xMaxY = pyX;
    }
    // Blazing crimson-gold phoenix tail plumes
    var xtX = xsx[xlN - 1], xtY = xsy[xlN - 1];
    ctx.save();
    ctx.lineCap = 'round';
    for (var xtf = -2; xtf <= 2; xtf++) {
      var xtfa = xtf * 0.22 + Math.sin(t * 4.2 + xtf) * 0.16;
      var xtlen = 52 - Math.abs(xtf) * 8;
      var xex = xtX + Math.cos(xtfa) * xtlen;
      var xey = xtY + Math.sin(xtfa) * xtlen;
      ctx.strokeStyle = '#220604'; ctx.lineWidth = 6;
      ctx.beginPath(); ctx.moveTo(xtX, xtY); ctx.quadraticCurveTo(xtX + xtlen * 0.5, xtY + xtf * 10, xex, xey); ctx.stroke();
      ctx.strokeStyle = xtf % 2 === 0 ? '#ff9624' : '#ffe26a'; ctx.lineWidth = 3.2;
      ctx.stroke();
    }
    ctx.restore();

    // Per-pixel UV-mapped xich_long_body.png (192x64) body
    var xbx0 = Math.max(0, Math.floor(xMinX - 36));
    var xby0 = Math.max(0, Math.floor(xMinY - 40));
    var xbx1 = Math.min(W, Math.ceil(xMaxX + 36));
    var xby1 = Math.min(H, Math.ceil(xMaxY + 36));
    var xbw = xbx1 - xbx0, xbh = xby1 - xby0;
    if (xTex && xbw > 4 && xbh > 4 && ensureRigBuffer(cinemaDragonRig, xbw, xbh)) {
      var xu32 = cinemaDragonRig.bufU32;
      var xstr = cinemaDragonRig.bufW;
      for (var xr = 0; xr < xbh; xr++) xu32.fill(0, xr * xstr, xr * xstr + xbw);
      for (var xbi = xlN - 1; xbi >= 0; xbi--) {
        var xbf = xbi / (xlN - 1);
        var xrad = xbf < 0.08 ? 18 * (0.8 + 2.5 * xbf) : (xbf < 0.45 ? 18 : 18 * Math.max(0.14, 1 - Math.pow((xbf - 0.45) / 0.55, 1.8) * 0.86));
        var xpcx = xsx[xbi] - xbx0, xpcy = xsy[xbi] - xby0;
        var xba = xbi < 3 ? 0 : xbi - 3, xbb = xbi + 3 > xlN - 1 ? xlN - 1 : xbi + 3;
        var xddx = xsx[xba] - xsx[xbb], xddy = xsy[xba] - xsy[xbb];
        var xdll = Math.hypot(xddx, xddy) || 1;
        xddx /= xdll; xddy /= xdll;
        var xbnx = -xddy, xbny = xddx;
        if (xbny < 0) { xbnx = -xbnx; xbny = -xbny; }
        var xdorsal = (xbf > 0.02 && xbf < 0.94) ? xrad * 0.72 : 0;
        var xkMin = -xrad - xdorsal, xkMax = xrad;
        var xuTex = (Math.floor(xbi * 1.2) % bodyTexW + bodyTexW) % bodyTexW;
        for (var xkk = xkMin; xkk <= xkMax; xkk += 0.65) {
          var xvTex = xkk < -xrad
            ? (10 + ((xkk - xkMin) / Math.max(0.5, xdorsal)) * 12) | 0
            : (22 + ((xkk + xrad) / (2 * xrad)) * 34) | 0;
          if (xvTex < 0) xvTex = 0; else if (xvTex > 63) xvTex = 63;
          var xcol = xTex[xvTex * bodyTexW + xuTex];
          if ((xcol >>> 24) > 140) {
            var xqx = (xpcx + xbnx * xkk) | 0, xqy = (xpcy + xbny * xkk) | 0;
            if (xqx >= 1 && xqx < xbw - 1 && xqy >= 1 && xqy < xbh - 1) {
              xu32[xqy * xstr + xqx] = xcol;
              var xqx2 = (xpcx + xbnx * xkk - xddx * 0.75) | 0, xqy2 = (xpcy + xbny * xkk - xddy * 0.75) | 0;
              if (xqx2 >= 1 && xqx2 < xbw - 1 && xqy2 >= 1 && xqy2 < xbh - 1) xu32[xqy2 * xstr + xqx2] = xcol;
            }
          }
        }
      }
      var xOut = [];
      for (var xoy = 1; xoy < xbh - 1; xoy++) {
        var xro = xoy * xstr;
        for (var xox = 1; xox < xbw - 1; xox++) {
          var xip = xro + xox;
          if (xu32[xip] === 0 && (xu32[xip - 1] || xu32[xip + 1] || xu32[xip - xstr] || xu32[xip + xstr])) xOut.push(xip);
        }
      }
      for (var xoi = 0; xoi < xOut.length; xoi++) xu32[xOut[xoi]] = INK_RED_U32;
      cinemaDragonRig.bufCtx.putImageData(cinemaDragonRig.bufImg, 0, 0, 0, 0, xbw, xbh);
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(cinemaDragonRig.bufCv, 0, 0, xbw, xbh, xbx0, xby0, xbw, xbh);
      ctx.restore();
    }

    // Crimson-gold claws + Xích Long pixel-art head + blazing solar pearl
    var xLegPts = [54, 162];
    for (var xli = 0; xli < xLegPts.length; xli++) {
      var xlix = xLegPts[xli];
      var xlx = xsx[xlix], xly = xsy[xlix] + 8;
      ctx.save(); ctx.lineCap = 'round';
      ctx.strokeStyle = '#220604'; ctx.lineWidth = 10;
      ctx.beginPath(); ctx.moveTo(xlx, xly); ctx.lineTo(xlx + 10, xly + 18); ctx.lineTo(xlx - 4, xly + 28); ctx.stroke();
      ctx.strokeStyle = '#c82414'; ctx.lineWidth = 6.5; ctx.stroke();
      ctx.strokeStyle = '#ffd858'; ctx.lineWidth = 2.6;
      ctx.beginPath();
      ctx.moveTo(xlx - 4, xly + 28); ctx.lineTo(xlx - 14, xly + 31);
      ctx.moveTo(xlx - 4, xly + 28); ctx.lineTo(xlx - 10, xly + 36);
      ctx.stroke();
      ctx.restore();
    }
    if (xh && xh.ok) {
      ctx.save();
      ctx.translate(xsx[0] + 6, xsy[0] + 4);
      ctx.scale(-1.12, 1.12);
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(xh.img, -27, -72);
      ctx.restore();
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      var xpg = ctx.createRadialGradient(xsx[0] - 122, xsy[0] - 4, 2, xsx[0] - 122, xsy[0] - 4, 26);
      xpg.addColorStop(0, '#fffce0');
      xpg.addColorStop(0.38, 'rgba(255, 168, 42, 0.88)');
      xpg.addColorStop(1, 'rgba(220, 40, 10, 0)');
      ctx.fillStyle = xpg;
      ctx.beginPath(); ctx.arc(xsx[0] - 122, xsy[0] - 4, 26, 0, TWO_PI); ctx.fill();
      ctx.restore();
    }

    // LIVE EPIC BEAM CLASH: Orbiting Ice-Swords & Cyan Beam vs Crimson Dragonfire Torrent!
    var clashX = 560 + Math.sin(t * 8.5) * 34;
    var clashY = 408;
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    // Cyan sword beam from left
    var gL = ctx.createLinearGradient(310, clashY, clashX, clashY);
    gL.addColorStop(0, '#58c8ff'); gL.addColorStop(1, '#ffffff');
    ctx.strokeStyle = gL; ctx.lineWidth = 22 + Math.sin(t * 22) * 5;
    ctx.beginPath(); ctx.moveTo(310, 425); ctx.lineTo(clashX, clashY); ctx.stroke();

    // Crimson dragonfire torrent from Xích Long jaws on right
    var gR = ctx.createLinearGradient(xsx[0] - 110, xsy[0] - 4, clashX, clashY);
    gR.addColorStop(0, '#ff3814'); gR.addColorStop(0.5, '#ffaa28'); gR.addColorStop(1, '#fff6b0');
    ctx.strokeStyle = gR; ctx.lineWidth = 26 + Math.cos(t * 24) * 6;
    ctx.beginPath(); ctx.moveTo(xsx[0] - 110, xsy[0] - 4); ctx.lineTo(clashX, clashY); ctx.stroke();

    // Central clash shockwave burst + flying swords!
    var orb = ctx.createRadialGradient(clashX, clashY, 4, clashX, clashY, 86);
    orb.addColorStop(0, '#ffffff');
    orb.addColorStop(0.35, 'rgba(255, 224, 110, 0.85)');
    orb.addColorStop(1, 'rgba(255, 80, 20, 0)');
    ctx.fillStyle = orb;
    ctx.beginPath(); ctx.arc(clashX, clashY, 86, 0, TWO_PI); ctx.fill();

    var sw = getImg(CINEMA_ASSETS.sword);
    if (sw && sw.ok) {
      for (var k = 0; k < 5; k++) {
        var sa = t * 3.8 + (k / 5) * TWO_PI;
        var sx = 280 + Math.cos(sa) * 95;
        var sy = 380 + Math.sin(sa) * 44;
        ctx.save();
        ctx.translate(sx, sy);
        ctx.rotate(PI * 0.25);
        ctx.imageSmoothingEnabled = false;
        ctx.drawImage(sw.img, -24, -24, 48, 48);
        ctx.restore();
      }
    }
    ctx.restore();
    ctx.restore();
  }

  function drawScene5_ThangLongMaDong(ctx, W, H, t, lt) {
    // First half (lt < 0.48): Warm Lantern-Lit Thành Thăng Long -> Diagonal Demon Rift Slash into Ma Động!
    var split = smoothstep(clamp01((lt - 0.42) / 0.16));

    // LEFT / BEFORE: Thành Thăng Long warm imperial plaza
    if (split < 0.99) {
      fillTiledGround(ctx, 0, 0, W, H, 'city', t * 18, 0);
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      var thap = getImg(CINEMA_ASSETS.thap);
      var nha = getImg(CINEMA_ASSETS.nha);
      var ban = getImg(CINEMA_ASSETS.banner);
      if (nha && nha.ok) {
        var nW = Math.floor(nha.w / 3);
        ctx.drawImage(nha.img, 0,      0, nW, nha.h, 120, 190, nW * 2.0, nha.h * 2.0);
        ctx.drawImage(nha.img, nW * 2, 0, nW, nha.h, 910, 190, nW * 2.0, nha.h * 2.0);
      }
      if (thap && thap.ok) {
        // pvd_thap.png is 2 tower sprites (80x150 each) — render crisp single imperial pagoda!
        var tW = Math.floor(thap.w / 2);
        ctx.drawImage(thap.img, 0, 0, tW, thap.h, W * 0.5 - tW * 1.25, 76, tW * 2.5, thap.h * 2.5);
      }
      if (ban && ban.ok) {
        ctx.drawImage(ban.img, 420, 310, ban.w * 1.7, ban.h * 1.7);
        ctx.drawImage(ban.img, 790, 310, ban.w * 1.7, ban.h * 1.7);
      }
      // Busy cultivators strolling through Thăng Long festival!
      drawCostumeActor(ctx, 'nhoTu',  lerp(220, 480, lt), 475, 2, 'walk', t, 1.42, 'Thư Sinh', '#ffe6a0');
      drawCostumeActor(ctx, 'hoLy',   lerp(960, 720, lt), 488, 1, 'walk', t + 0.5, 1.42, 'Nữ Hiệp', '#ffc4e6');

      // 20 warm golden Sky-Lanterns (Hoa Đăng) drifting gracefully upward!
      for (var i = 0; i < 20; i++) {
        var lx = ((i * 73 + Math.sin(t + i) * 24) % W + W) % W;
        var ly = ((H + 80 - (t * (38 + (i % 4) * 14) + i * 54)) % (H + 120) + H + 120) % (H + 120) - 40;
        ctx.fillStyle = 'rgba(255, 168, 48, 0.25)';
        ctx.beginPath(); ctx.arc(lx, ly, 16, 0, TWO_PI); ctx.fill();
        ctx.fillStyle = '#ff9c28';
        ctx.fillRect(Math.round(lx - 5), Math.round(ly - 7), 10, 14);
        ctx.fillStyle = '#fff6b0';
        ctx.fillRect(Math.round(lx - 2), Math.round(ly - 3), 4, 6);
      }
      ctx.restore();
    }

    // RIGHT / AFTER: Sweeping Demon Abyss Wipe into MA ĐỘNG with Hắc A Cẩu & Violet Lightning!
    if (split > 0.01) {
      ctx.save();
      var cutX = lerp(W + 160, -160, split);
      ctx.beginPath();
      ctx.moveTo(cutX, 0);
      ctx.lineTo(W + 20, 0);
      ctx.lineTo(W + 20, H);
      ctx.lineTo(cutX - 140, H);
      ctx.closePath();
      ctx.clip();

      fillTiledGround(ctx, 0, 0, W, H, 'stone_dark', -t * 16, 0);
      var dv = ctx.createRadialGradient(W * 0.52, H * 0.48, 40, W * 0.52, H * 0.5, W * 0.6);
      dv.addColorStop(0, 'rgba(138, 28, 180, 0.44)');
      dv.addColorStop(1, 'rgba(10, 4, 20, 0.86)');
      ctx.fillStyle = dv;
      ctx.fillRect(0, 0, W, H);

      drawFormationRing(ctx, W * 0.52, 468, 205, 82, -t * 2.1, '#d84cff', '#ff3458', 0.88);
      // Hắc A Cẩu lunging amidst dark lightning (auto-matched to live sheet — ZERO half-cut sprite!)
      var dogX = W * 0.52 + Math.sin(t * 3.4) * 32;
      drawAnimatedBoss(ctx, 'hac_a_cau', 'bossHac', dogX, 396, t, 265, false, '#ff2c48');

      // Crackling violet demonic lightning (8 exact 170x224 frames!)
      var lRec = getImg(CINEMA_ASSETS.lightning);
      if (lRec && lRec.ok) {
        var lf = Math.floor(t * 14) % 8;
        var lfw = Math.floor(lRec.w / 8);
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        ctx.imageSmoothingEnabled = false;
        ctx.drawImage(lRec.img, lf * lfw, 0, lfw, lRec.h, dogX - 280, 95, 220, 320);
        ctx.drawImage(lRec.img, ((lf + 4) % 8) * lfw, 0, lfw, lRec.h, dogX + 95, 95, 220, 320);
        ctx.restore();
      }
      ctx.restore();

      // Glowing crimson-violet rift edge during transition wipe
      if (split > 0.02 && split < 0.98) {
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        ctx.strokeStyle = '#ff48a4';
        ctx.lineWidth = 10;
        ctx.beginPath(); ctx.moveTo(cutX, 0); ctx.lineTo(cutX - 140, H); ctx.stroke();
        ctx.strokeStyle = '#ffffff';
        ctx.lineWidth = 3;
        ctx.stroke();
        ctx.restore();
      }
    }
  }

  function drawScene6_ChinhDaoTamHeTu(ctx, W, H, t, lt) {
    // Deep azure cloud-sea sky + snowy Chính Đảo sanctuary floating in center!
    var sky = ctx.createLinearGradient(0, 0, 0, H);
    sky.addColorStop(0, '#0a183a');
    sky.addColorStop(0.55, '#193a6e');
    sky.addColorStop(1, '#0e224a');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, W, H);

    // Drifting authentic pixel-art cloud sea (tam_gioi_clouds.png!)
    var cl = getImg(CINEMA_ASSETS.clouds);
    if (cl && cl.ok) {
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      var cw = cl.w / 3;
      for (var c = 0; c < 7; c++) {
        var cx = ((c * 240 + t * (28 + (c % 3) * 14)) % (W + 380)) - 190;
        var cy = 60 + (c % 4) * 160;
        ctx.globalAlpha = 0.55;
        ctx.drawImage(cl.img, (c % 3) * cw, 0, cw, cl.h, cx, cy, cw * 1.4, cl.h * 1.4);
      }
      ctx.restore();
    }

    // Floating Snowy Chính Đảo Sanctuary Island Plaza in center!
    ctx.save();
    ctx.beginPath();
    ctx.ellipse(W * 0.5, 488, 495, 146, 0, 0, TWO_PI);
    ctx.clip();
    fillTiledGround(ctx, 120, 330, 1040, 320, 'snow', 0, 0);
    ctx.restore();
    ctx.strokeStyle = '#8ad4ff';
    ctx.lineWidth = 3.5;
    ctx.beginPath();
    ctx.ellipse(W * 0.5, 488, 495, 146, 0, 0, TWO_PI);
    ctx.stroke();

    // THREE CULTIVATION PATHS AWAKENING: KIẾM TU — THIỀN TU — NHO TU!
    var paths = [
      { x: 355, y: 492, k: 'kiemTu',    mode: 'cast',     name: 'KIẾM TU',  c1: '#64e4ff', c2: '#ffffff', on: lt > 0.08 },
      { x: 640, y: 506, k: 'daoTruong', mode: 'meditate', name: 'THIỀN TU', c1: '#ffd966', c2: '#fff4b0', on: lt > 0.24 },
      { x: 925, y: 492, k: 'nhoTu',     mode: 'cast',     name: 'NHO TU',   c1: '#8cffb8', c2: '#ffe478', on: lt > 0.40 }
    ];
    var sw = getImg(CINEMA_ASSETS.sword);
    for (var pi = 0; pi < paths.length; pi++) {
      var pa = paths[pi];
      if (!pa.on) continue;
      drawFormationRing(ctx, pa.x, pa.y + 8, 104, 44, t * (pi === 1 ? -1.4 : 1.7), pa.c1, pa.c2, 0.88);
      // Ascending celestial light pillar
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      var pg = ctx.createLinearGradient(pa.x, pa.y, pa.x, 40);
      pg.addColorStop(0, pa.c1);
      pg.addColorStop(1, 'rgba(255,255,255,0)');
      ctx.globalAlpha = 0.28 + 0.1 * Math.sin(t * 6 + pi);
      ctx.fillStyle = pg;
      ctx.fillRect(pa.x - 42, 40, 84, pa.y - 40);
      ctx.restore();

      drawCostumeActor(ctx, pa.k, pa.x, pa.y, 0, pa.mode, t + pi, 1.52, pa.name, pa.c1);

      // Orbiting flying swords around Kiếm Tu!
      if (pi === 0 && sw && sw.ok) {
        for (var s = 0; s < 6; s++) {
          var sa = t * 3.2 + (s / 6) * TWO_PI;
          var sx = pa.x + Math.cos(sa) * 76;
          var sy = pa.y - 68 + Math.sin(sa) * 28;
          ctx.save();
          ctx.translate(sx, sy);
          ctx.rotate(PI * 0.25);
          ctx.imageSmoothingEnabled = false;
          ctx.drawImage(sw.img, -20, -20, 40, 40);
          ctx.restore();
        }
      }
    }

    // Majestic AUTHENTIC PIXEL-ART GIAO LONG CẤP 8 (UV-mapped real giao_long_body.png scales + dorsal fins + belly + claws + tail + head!)
    var gh = getImg(CINEMA_ASSETS.giaoHead);
    var gTex = ensureGiaoBodyTexture();
    var glX = lerp(W + 180, -340, lt);
    var glY = 178 + Math.sin(t * 2.1) * 18;
    var gN = 320;
    var gsx = new Float32Array(gN), gsy = new Float32Array(gN);
    var gMinX = 1e9, gMaxX = -1e9, gMinY = 1e9, gMaxY = -1e9;
    for (var gi = 0; gi < gN; gi++) {
      var pxG = glX + gi * 1.45;
      var pyG = glY + Math.sin(t * 3.2 - gi * 0.032) * (16 + Math.min(12, gi * 0.06));
      gsx[gi] = pxG;
      gsy[gi] = pyG;
      if (pxG < gMinX) gMinX = pxG;
      if (pxG > gMaxX) gMaxX = pxG;
      if (pyG < gMinY) gMinY = pyG;
      if (pyG > gMaxY) gMaxY = pyG;
    }

    // Flowing azure Giao Long tail plumes at spine tail!
    var gtX = gsx[gN - 1], gtY = gsy[gN - 1];
    ctx.save();
    ctx.lineCap = 'round';
    for (var tf = -2; tf <= 2; tf++) {
      var tfa = tf * 0.20 + Math.sin(t * 3.8 + tf) * 0.14;
      var tlen = 54 - Math.abs(tf) * 8;
      var ex = gtX + Math.cos(tfa) * tlen;
      var ey = gtY + Math.sin(tfa) * tlen;
      ctx.strokeStyle = '#060b26'; ctx.lineWidth = 6;
      ctx.beginPath(); ctx.moveTo(gtX, gtY); ctx.quadraticCurveTo(gtX + tlen * 0.5, gtY + tf * 10, ex, ey); ctx.stroke();
      ctx.strokeStyle = tf % 2 === 0 ? '#5cc4ff' : '#a8eeff'; ctx.lineWidth = 3.2;
      ctx.stroke();
    }
    ctx.restore();

    // Per-pixel UV-mapped real giao_long_body.png (192x64) scaled body!
    var gbx0 = Math.max(0, Math.floor(gMinX - 36));
    var gby0 = Math.max(0, Math.floor(gMinY - 40));
    var gbx1 = Math.min(W, Math.ceil(gMaxX + 36));
    var gby1 = Math.min(H, Math.ceil(gMaxY + 36));
    var gbw = gbx1 - gbx0, gbh = gby1 - gby0;
    if (gTex && gbw > 4 && gbh > 4 && ensureRigBuffer(cinemaDragonRig, gbw, gbh)) {
      var gu32 = cinemaDragonRig.bufU32;
      var gstr = cinemaDragonRig.bufW;
      for (var gr = 0; gr < gbh; gr++) gu32.fill(0, gr * gstr, gr * gstr + gbw);

      for (var bi = gN - 1; bi >= 0; bi--) {
        var bf = bi / (gN - 1);
        var rad = bf < 0.08 ? 17 * (0.8 + 2.5 * bf) : (bf < 0.45 ? 17 : 17 * Math.max(0.14, 1 - Math.pow((bf - 0.45) / 0.55, 1.8) * 0.86));
        var pcx = gsx[bi] - gbx0;
        var pcy = gsy[bi] - gby0;
        var ba = bi < 3 ? 0 : bi - 3, bb = bi + 3 > gN - 1 ? gN - 1 : bi + 3;
        var ddx = gsx[ba] - gsx[bb], ddy = gsy[ba] - gsy[bb];
        var dll = Math.hypot(ddx, ddy) || 1;
        ddx /= dll; ddy /= dll;
        var bnx = -ddy, bny = ddx;
        if (bny < 0) { bnx = -bnx; bny = -bny; }

        var dorsal = (bf > 0.02 && bf < 0.94) ? rad * 0.72 : 0;
        var kMin = -rad - dorsal, kMax = rad;
        var uTex = (Math.floor(bi * 1.2) % bodyTexW + bodyTexW) % bodyTexW;
        for (var kk = kMin; kk <= kMax; kk += 0.65) {
          var vTex = kk < -rad
            ? (10 + ((kk - kMin) / Math.max(0.5, dorsal)) * 12) | 0
            : (22 + ((kk + rad) / (2 * rad)) * 34) | 0;
          if (vTex < 0) vTex = 0; else if (vTex > 63) vTex = 63;
          var col = gTex[vTex * bodyTexW + uTex];
          if ((col >>> 24) > 140) {
            var qx = (pcx + bnx * kk) | 0, qy = (pcy + bny * kk) | 0;
            if (qx >= 1 && qx < gbw - 1 && qy >= 1 && qy < gbh - 1) {
              gu32[qy * gstr + qx] = col;
              var qx2 = (pcx + bnx * kk - ddx * 0.75) | 0, qy2 = (pcy + bny * kk - ddy * 0.75) | 0;
              if (qx2 >= 1 && qx2 < gbw - 1 && qy2 >= 1 && qy2 < gbh - 1) gu32[qy2 * gstr + qx2] = col;
            }
          }
        }
      }
      // Crisp 1px deep-navy outline around Giao Long body
      var gOut = [];
      for (var oy = 1; oy < gbh - 1; oy++) {
        var ro = oy * gstr;
        for (var ox = 1; ox < gbw - 1; ox++) {
          var ip = ro + ox;
          if (gu32[ip] === 0 && (gu32[ip - 1] || gu32[ip + 1] || gu32[ip - gstr] || gu32[ip + gstr])) gOut.push(ip);
        }
      }
      for (var oi = 0; oi < gOut.length; oi++) gu32[gOut[oi]] = INK_BLUE_U32;
      cinemaDragonRig.bufCtx.putImageData(cinemaDragonRig.bufImg, 0, 0, 0, 0, gbw, gbh);
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(cinemaDragonRig.bufCv, 0, 0, gbw, gbh, gbx0, gby0, gbw, gbh);
      ctx.restore();
    }

    // Blue Dragon Claws + Sculpted Giao Long Head seamlessly anchored at neck + Ice Pearl!
    var legPts = [64, 196];
    for (var li = 0; li < legPts.length; li++) {
      var lix = legPts[li];
      var lx = gsx[lix], ly = gsy[lix] + 8;
      ctx.save(); ctx.lineCap = 'round';
      ctx.strokeStyle = '#060b26'; ctx.lineWidth = 10;
      ctx.beginPath(); ctx.moveTo(lx, ly); ctx.lineTo(lx + 10, ly + 18); ctx.lineTo(lx - 4, ly + 28); ctx.stroke();
      ctx.strokeStyle = '#2d8ae0'; ctx.lineWidth = 6.5; ctx.stroke();
      ctx.strokeStyle = '#ffd258'; ctx.lineWidth = 2.5;
      ctx.beginPath();
      ctx.moveTo(lx - 4, ly + 28); ctx.lineTo(lx - 14, ly + 31);
      ctx.moveTo(lx - 4, ly + 28); ctx.lineTo(lx - 10, ly + 36);
      ctx.stroke();
      ctx.restore();
    }
    if (gh && gh.ok) {
      ctx.save();
      ctx.translate(gsx[0] + 6, gsy[0] + 4);
      ctx.scale(-1.05, 1.05);
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(gh.img, -27, -72);
      ctx.restore();
      // Glowing icy pearl right in front of Giao Long snout!
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      var ipg = ctx.createRadialGradient(gsx[0] - 118, gsy[0] - 4, 2, gsx[0] - 118, gsy[0] - 4, 22);
      ipg.addColorStop(0, '#ffffff');
      ipg.addColorStop(0.4, 'rgba(130, 224, 255, 0.85)');
      ipg.addColorStop(1, 'rgba(60, 150, 255, 0)');
      ctx.fillStyle = ipg;
      ctx.beginPath(); ctx.arc(gsx[0] - 118, gsy[0] - 4, 22, 0, TWO_PI); ctx.fill();
      ctx.restore();
    }
  }

  function drawScene7_GrandFinale(ctx, W, H, t, lt) {
    // Cosmic Xianxia Starfield + Multi-Layer Cloud Sea + Monumental Rotating Bagua Array + Bạch Ngọc Kim Long Spiral!
    var sky = ctx.createLinearGradient(0, 0, 0, H);
    sky.addColorStop(0, '#050a1c');
    sky.addColorStop(0.50, '#122848');
    sky.addColorStop(0.84, '#4c5c6a');
    sky.addColorStop(1, '#d8b062');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, W, H);

    // Volumetric golden-jade sunbeams radiating from center
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    var rad = ctx.createRadialGradient(W * 0.5, H * 0.45, 20, W * 0.5, H * 0.45, 560);
    rad.addColorStop(0, 'rgba(255, 236, 152, 0.34)');
    rad.addColorStop(0.5, 'rgba(86, 232, 198, 0.16)');
    rad.addColorStop(1, 'rgba(0,0,0,0)');
    ctx.fillStyle = rad;
    ctx.fillRect(0, 0, W, H);

    // Monumental Rotating Celestial Bagua Array (Hộ Sơn Đại Trận!)
    var arrayScale = smoothstep(clamp01(lt / 0.35));
    drawFormationRing(ctx, W * 0.5, H * 0.46, 285 * arrayScale, 285 * arrayScale, t * 0.45, '#ffd966', '#7ef5dc', 0.55);
    drawFormationRing(ctx, W * 0.5, H * 0.46, 195 * arrayScale, 195 * arrayScale, -t * 0.72, '#a8ffee', '#fff2b0', 0.42);
    ctx.restore();

    // Rolling pixel-art cloud sea along lower horizon
    var cl = getImg(CINEMA_ASSETS.clouds);
    if (cl && cl.ok) {
      ctx.save();
      ctx.imageSmoothingEnabled = false;
      var cw = cl.w / 3;
      for (var c = 0; c < 6; c++) {
        var cx = ((c * 280 - t * (32 + (c % 3) * 14)) % (W + 420) + W + 420) % (W + 420) - 210;
        ctx.globalAlpha = 0.72;
        ctx.drawImage(cl.img, (c % 3) * cw, 0, cw, cl.h, cx, H - 185 + (c % 2) * 34, cw * 1.6, cl.h * 1.6);
      }
      ctx.restore();
    }

    // OUR BRAND-NEW BẠCH NGỌC KIM LONG SPIRALING MAJESTICALLY AROUND THE CELESTIAL ARRAY!
    var orbA = lt * TWO_PI * 1.15 - PI * 0.75;
    var dx = W * 0.5 + Math.cos(orbA) * 395;
    var dy = H * 0.46 + Math.sin(orbA) * 165;
    if (lt < 0.03) resetDragonSpine(cinemaDragonRig, dx - 60, dy, 0);
    stepDragonRig(cinemaDragonRig, dx, dy, 20, t, 380);
    drawCelestialDragon(ctx, cinemaDragonRig, 0, 0, W, H, t, { scale: 1.0, shadow: false, roaring: lt > 0.55 });
  }

  // =========================================================================
  // 3. TRÌNH PHÁT PHIM 60 FPS HD + ĐẦY ĐỦ ĐIỀU KHIỂN + NHẠC NỀN GAME + SFX
  // =========================================================================
  var playerState = {
    open: false,
    playing: false,
    t: 0,
    lastMs: 0,
    rafId: 0,
    muted: false,
    vol: 0.72,
    audio: null,
    particles: [],
    modal: null,
    canvas: null,
    ctx: null,
    badgeEl: null,
    playBtn: null,
    timeEl: null,
    fillEl: null,
    muteBtn: null,
    dragSeek: false
  };

  function initCinemaParticles() {
    playerState.particles = [];
    for (var i = 0; i < 48; i++) {
      playerState.particles.push({
        x: Math.random(),
        y: Math.random(),
        vx: (Math.random() - 0.5) * 0.04,
        vy: -0.02 - Math.random() * 0.05,
        sz: 2 + (i % 4),
        ph: Math.random() * TWO_PI
      });
    }
  }

  function injectCinemaStyles() {
    if (typeof document === 'undefined' || document.getElementById('tv-dragon-cinema-css')) return;
    var st = document.createElement('style');
    st.id = 'tv-dragon-cinema-css';
    st.textContent = [
      '#tv-dragon-modal{position:fixed;inset:0;z-index:99999;background:rgba(4,6,12,0.94);display:flex;align-items:center;justify-content:center;padding:16px;font-family:Georgia,"Times New Roman",serif;animation:tvFadeIn .28s ease;}',
      '@keyframes tvFadeIn{from{opacity:0}to{opacity:1}}',
      '.tv-cinema-box{position:relative;width:min(1140px,96vw);aspect-ratio:16/9;background:#06080e;border:2px solid #c99b44;border-radius:8px;box-shadow:0 0 48px rgba(120,248,216,0.18),0 0 36px rgba(255,204,88,0.22),0 24px 64px rgba(0,0,0,0.92);overflow:hidden;user-select:none;}',
      '.tv-cinema-canvas{width:100%;height:100%;display:block;background:#06080e;}',
      '.tv-cinema-top{position:absolute;top:10px;left:14px;right:14px;display:flex;align-items:center;justify-content:space-between;pointer-events:none;z-index:3;}',
      '.tv-cinema-badge{background:rgba(10,14,18,0.78);border:1px solid rgba(154,242,216,0.55);color:#f7e8b2;padding:5px 13px;border-radius:999px;font-size:12px;letter-spacing:.6px;font-family:system-ui,sans-serif;pointer-events:auto;}',
      '.tv-cinema-close{background:rgba(20,12,10,0.86);border:1px solid #d4a44e;color:#fff2cc;padding:6px 14px;border-radius:6px;font-size:13px;font-weight:700;cursor:pointer;font-family:system-ui,sans-serif;pointer-events:auto;transition:background .15s;}',
      '.tv-cinema-close:hover{background:#8c261c;border-color:#ffcf78;}',
      '.tv-cinema-bar{position:absolute;left:0;right:0;bottom:0;height:46px;background:linear-gradient(to top,rgba(4,5,8,0.95),rgba(4,5,8,0.52),transparent);display:flex;align-items:center;gap:10px;padding:0 14px;z-index:4;font-family:system-ui,sans-serif;}',
      '.tv-ctrl-btn{background:none;border:none;color:#f7ebd0;font-size:16px;cursor:pointer;width:30px;height:30px;border-radius:4px;display:flex;align-items:center;justify-content:center;padding:0;}',
      '.tv-ctrl-btn:hover{background:rgba(255,214,120,0.18);color:#ffe49c;}',
      '.tv-time{color:#e6dcc8;font-size:12px;min-width:74px;font-variant-numeric:tabular-nums;}',
      '.tv-scrub{position:relative;flex:1;height:18px;display:flex;align-items:center;cursor:pointer;}',
      '.tv-scrub-track{position:relative;width:100%;height:5px;background:rgba(255,255,255,0.22);border-radius:99px;overflow:hidden;}',
      '.tv-scrub-fill{height:100%;width:0%;background:linear-gradient(90deg,#6ef5d6,#ffd85c);border-radius:99px;}',
      '.tv-chap-tick{position:absolute;top:0;bottom:0;width:1.5px;background:rgba(255,255,255,0.5);pointer-events:none;}'
    ].join('');
    document.head.appendChild(st);
  }

  function ensureCinemaModal() {
    if (playerState.modal) return;
    injectCinemaStyles();
    var modal = document.createElement('div');
    modal.id = 'tv-dragon-modal';
    modal.style.display = 'none';

    var box = document.createElement('div');
    box.className = 'tv-cinema-box';

    var cv = document.createElement('canvas');
    cv.className = 'tv-cinema-canvas';
    cv.width = 1280;
    cv.height = 720;
    box.appendChild(cv);

    var top = document.createElement('div');
    top.className = 'tv-cinema-top';
    var badge = document.createElement('div');
    badge.className = 'tv-cinema-badge';
    badge.textContent = '🐉 Tản Viên Bạch Ngọc Kim Long · Truyền Thuyết Chân Núi Tản Viên';
    var closeBtn = document.createElement('button');
    closeBtn.className = 'tv-cinema-close';
    closeBtn.type = 'button';
    closeBtn.textContent = '✕ Đóng Phim';
    closeBtn.onclick = closeCinema;
    top.appendChild(badge);
    top.appendChild(closeBtn);
    box.appendChild(top);

    var bar = document.createElement('div');
    bar.className = 'tv-cinema-bar';

    var playBtn = document.createElement('button');
    playBtn.className = 'tv-ctrl-btn';
    playBtn.type = 'button';
    playBtn.title = 'Phát / Tạm dừng';
    playBtn.textContent = '⏸';
    playBtn.onclick = togglePlay;

    var timeEl = document.createElement('span');
    timeEl.className = 'tv-time';
    timeEl.textContent = '0:00 / ' + fmtTime(TOTAL_DUR);

    var scrub = document.createElement('div');
    scrub.className = 'tv-scrub';
    var track = document.createElement('div');
    track.className = 'tv-scrub-track';
    var fill = document.createElement('div');
    fill.className = 'tv-scrub-fill';
    track.appendChild(fill);
    for (var i = 1; i < SCENES.length; i++) {
      var tk = document.createElement('div');
      tk.className = 'tv-chap-tick';
      tk.style.left = ((SCENES[i].t0 / TOTAL_DUR) * 100).toFixed(2) + '%';
      track.appendChild(tk);
    }
    scrub.appendChild(track);

    function seekFromEvent(ev) {
      var r = scrub.getBoundingClientRect();
      var frac = clamp01((ev.clientX - r.left) / Math.max(1, r.width));
      playerState.t = frac * TOTAL_DUR;
      sfxState.fired = {};
      if (playerState.audio && isFinite(playerState.audio.duration) && playerState.audio.duration > 1) {
        try { playerState.audio.currentTime = playerState.t % playerState.audio.duration; } catch (_e) {}
      }
      renderCinemaFrame(playerState.t);
    }
    scrub.addEventListener('pointerdown', function (ev) { playerState.dragSeek = true; seekFromEvent(ev); });
    window.addEventListener('pointermove', function (ev) { if (playerState.dragSeek && playerState.open) seekFromEvent(ev); });
    window.addEventListener('pointerup', function () { playerState.dragSeek = false; });

    var muteBtn = document.createElement('button');
    muteBtn.className = 'tv-ctrl-btn';
    muteBtn.type = 'button';
    muteBtn.title = 'Bật / Tắt âm thanh';
    muteBtn.textContent = '🔊';
    muteBtn.onclick = function () {
      playerState.muted = !playerState.muted;
      muteBtn.textContent = playerState.muted ? '🔇' : '🔊';
      if (playerState.audio) playerState.audio.muted = playerState.muted;
    };

    var fsBtn = document.createElement('button');
    fsBtn.className = 'tv-ctrl-btn';
    fsBtn.type = 'button';
    fsBtn.title = 'Toàn màn hình';
    fsBtn.textContent = '⛶';
    fsBtn.onclick = function () {
      try {
        if (document.fullscreenElement) document.exitFullscreen();
        else if (box.requestFullscreen) box.requestFullscreen();
      } catch (_e) {}
    };

    bar.appendChild(playBtn);
    bar.appendChild(timeEl);
    bar.appendChild(scrub);
    bar.appendChild(muteBtn);
    bar.appendChild(fsBtn);
    box.appendChild(bar);

    cv.addEventListener('click', togglePlay);
    modal.addEventListener('click', function (ev) { if (ev.target === modal) closeCinema(); });
    document.addEventListener('keydown', function (ev) {
      if (!playerState.open) return;
      if (ev.key === 'Escape') closeCinema();
      else if (ev.key === ' ') { ev.preventDefault(); togglePlay(); }
    });

    modal.appendChild(box);
    document.body.appendChild(modal);

    playerState.modal = modal;
    playerState.canvas = cv;
    playerState.ctx = cv.getContext('2d');
    playerState.badgeEl = badge;
    playerState.playBtn = playBtn;
    playerState.timeEl = timeEl;
    playerState.fillEl = fill;
    playerState.muteBtn = muteBtn;
  }

  function togglePlay() {
    if (!playerState.open) return;
    if (playerState.t >= TOTAL_DUR - 0.05) {
      playerState.t = 0;
      sfxState.fired = {};
      if (playerState.audio) { try { playerState.audio.currentTime = 0; } catch (_e) {} }
    }
    playerState.playing = !playerState.playing;
    playerState.playBtn.textContent = playerState.playing ? '⏸' : '▶';
    playerState.lastMs = performance.now();
    if (playerState.audio) {
      try {
        if (playerState.playing) playerState.audio.play().catch(function () {});
        else playerState.audio.pause();
      } catch (_e) {}
    }
  }

  function openCinema() {
    if (typeof document === 'undefined') return;
    ensureCinemaModal();
    preloadCinemaAssets();
    if (!playerState.particles.length) initCinemaParticles();

    playerState.open = true;
    playerState.playing = true;
    playerState.t = 0;
    sfxState.fired = {};
    playerState.lastMs = performance.now();
    playerState.playBtn.textContent = '⏸';
    playerState.modal.style.display = 'flex';

    try {
      if (!playerState.audio && typeof Audio !== 'undefined') {
        playerState.audio = new Audio(BGM_PATH);
        playerState.audio.loop = true;
      }
      if (playerState.audio) {
        playerState.audio.muted = playerState.muted;
        playerState.audio.volume = playerState.vol;
        playerState.audio.currentTime = 0;
        playerState.audio.play().catch(function () {});
      }
    } catch (_e) {}

    if (playerState.rafId) cancelAnimationFrame(playerState.rafId);
    function loop(nowMs) {
      if (!playerState.open) return;
      var dt = Math.min(0.05, Math.max(0, (nowMs - playerState.lastMs) / 1000));
      playerState.lastMs = nowMs;
      if (playerState.playing && !playerState.dragSeek) {
        playerState.t += dt;
        // Fire choreographed Web Audio SFX cues cleanly
        for (var i = 0; i < SFX_CUES.length; i++) {
          var cue = SFX_CUES[i];
          if (!sfxState.fired[cue.id] && playerState.t >= cue.t && playerState.t < cue.t + 0.35) {
            sfxState.fired[cue.id] = true;
            playCinemaSfx(cue.kind);
          }
        }
        if (playerState.t >= TOTAL_DUR) {
          playerState.t = TOTAL_DUR;
          playerState.playing = false;
          playerState.playBtn.textContent = '↻';
          if (playerState.audio) { try { playerState.audio.pause(); } catch (_e) {} }
        }
      }
      renderCinemaFrame(playerState.t);
      playerState.rafId = requestAnimationFrame(loop);
    }
    playerState.rafId = requestAnimationFrame(loop);
  }

  function closeCinema() {
    playerState.open = false;
    playerState.playing = false;
    if (playerState.rafId) { cancelAnimationFrame(playerState.rafId); playerState.rafId = 0; }
    if (playerState.audio) { try { playerState.audio.pause(); } catch (_e) {} }
    if (playerState.modal) playerState.modal.style.display = 'none';
    try { if (document.fullscreenElement) document.exitFullscreen(); } catch (_e) {}
  }

  function renderCinemaFrame(t) {
    var ctx = playerState.ctx;
    if (!ctx) return;
    var W = 1280, H = 720;

    if (playerState.timeEl) playerState.timeEl.textContent = fmtTime(t) + ' / ' + fmtTime(TOTAL_DUR);
    if (playerState.fillEl) playerState.fillEl.style.width = ((clamp01(t / TOTAL_DUR)) * 100).toFixed(2) + '%';

    var idx = SCENES.length - 1;
    for (var i = 0; i < SCENES.length; i++) {
      if (t >= SCENES[i].t0 && t < SCENES[i].t1) { idx = i; break; }
    }
    var sc = SCENES[idx];
    var lt = clamp01((t - sc.t0) / Math.max(0.1, sc.t1 - sc.t0));
    if (playerState.badgeEl) playerState.badgeEl.textContent = '🐉 ' + sc.badge;

    ctx.fillStyle = '#06080e';
    ctx.fillRect(0, 0, W, H);

    // 1. LIVE ANIMATED PIXEL-ART CUTSCENE DIRECTOR (7 unique scenes!)
    if (idx === 0)      drawScene1_TuyetMenhNhai(ctx, W, H, t, lt);
    else if (idx === 1) drawScene2_ChanNuiTanVien(ctx, W, H, t, lt);
    else if (idx === 2) drawScene3_FourPanelMontage(ctx, W, H, t, lt);
    else if (idx === 3) drawScene4_LongUyenCoc(ctx, W, H, t, lt);
    else if (idx === 4) drawScene5_ThangLongMaDong(ctx, W, H, t, lt);
    else if (idx === 5) drawScene6_ChinhDaoTamHeTu(ctx, W, H, t, lt);
    else                drawScene7_GrandFinale(ctx, W, H, t, lt);

    // 2. Dải linh khí phát sáng uốn lượn (đặc trưng huyen-khong.mp4!)
    var leyCols = ['#ff9258', '#8cf5cc', '#88f5c8', '#ffb248', '#d286ff', '#7ce0ff', '#ffe278'];
    if (idx !== 2) drawSpiritLeyLines(ctx, W, H, t, leyCols[idx]);

    // 3. Hạt lá / đốm lửa / tuyết / linh quang sống động
    ctx.save();
    for (var pi = 0; pi < playerState.particles.length; pi++) {
      var p = playerState.particles[pi];
      var px = ((p.x + p.vx * t + 10) % 1) * W;
      var py = ((p.y + (idx === 5 ? Math.abs(p.vy) * 0.9 : p.vy) * t + 10) % 1) * H;
      ctx.globalAlpha = 0.35 + 0.5 * Math.sin(t * 2.8 + p.ph);
      ctx.fillStyle = idx === 5 ? '#eaf8ff' : (idx === 1 || idx === 2 ? '#b8ffd6' : (idx === 6 ? '#ffe888' : '#ffaa5c'));
      ctx.fillRect(Math.round(px), Math.round(py), p.sz, p.sz);
    }
    ctx.restore();

    // 4. Cinematic letterbox bars & smooth crossfade transitions between chapters
    var fadeIn = clamp01((t - sc.t0) / 0.55);
    var fadeOut = clamp01((sc.t1 - t) / 0.45);
    var veil = 1 - Math.min(fadeIn, fadeOut);
    if (veil > 0.01) {
      ctx.fillStyle = 'rgba(4, 6, 12, ' + (veil * 0.88).toFixed(3) + ')';
      ctx.fillRect(0, 0, W, H);
    }

    ctx.fillStyle = 'rgba(0,0,0,0.68)';
    ctx.fillRect(0, 0, W, 46);

    // 5. TIÊU ĐỀ VÀNG THƯ PHÁP ĐIỆN ẢNH (Times New Roman / Cambria chuẩn dấu Tiếng Việt 100%!)
    var titleIn = smoothstep(clamp01((t - sc.t0 - 0.18) / 0.65));
    var titleOut = idx === 2 ? smoothstep(clamp01((sc.t0 + 3.2 - t) / 0.6)) : smoothstep(clamp01((sc.t1 - t) / 0.55));
    var titleA = Math.min(titleIn, titleOut);
    if (titleA > 0.01) {
      ctx.save();
      ctx.globalAlpha = titleA;
      ctx.font = (idx === 6 ? '900 50px' : '900 40px') + ' "Times New Roman", "Cambria", "Segoe UI", serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      var ty = (idx === 6 ? H * 0.44 : (idx === 2 ? H * 0.49 : 96)) + (1 - titleIn) * 10;
      ctx.lineWidth = 9;
      ctx.strokeStyle = 'rgba(14, 8, 4, 0.95)';
      ctx.lineJoin = 'round';
      ctx.strokeText(sc.title, W * 0.5, ty);
      var tg = ctx.createLinearGradient(0, ty - 24, 0, ty + 24);
      tg.addColorStop(0, '#fff9d6');
      tg.addColorStop(0.48, '#ffd452');
      tg.addColorStop(1, '#d88218');
      ctx.fillStyle = tg;
      ctx.shadowColor = 'rgba(255, 198, 74, 0.6)';
      ctx.shadowBlur = 18;
      ctx.fillText(sc.title, W * 0.5, ty);
      ctx.restore();
    }

    // 6. KHUNG PHỤ ĐỀ SẮC NÉT PHÍA DƯỚI
    var subIn = smoothstep(clamp01((t - sc.t0 - 0.4) / 0.55));
    var subOut = smoothstep(clamp01((sc.t1 - t) / 0.45));
    var subA = Math.min(subIn, subOut);
    if (subA > 0.01) {
      var boxW = 980, boxH = 78;
      var bx = (W - boxW) * 0.5;
      var by = H - 134;
      ctx.save();
      ctx.globalAlpha = subA;
      ctx.fillStyle = 'rgba(5, 8, 14, 0.80)';
      ctx.fillRect(bx, by, boxW, boxH);
      ctx.strokeStyle = 'rgba(218, 184, 96, 0.45)';
      ctx.lineWidth = 1.5;
      ctx.strokeRect(bx, by, boxW, boxH);

      ctx.font = '700 21px system-ui, "Segoe UI", sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.lineWidth = 4;
      ctx.strokeStyle = '#06080c';
      ctx.fillStyle = '#ffffff';
      ctx.strokeText(sc.sub1, W * 0.5, by + 25);
      ctx.fillText(sc.sub1, W * 0.5, by + 25);
      ctx.fillStyle = '#f6e8c2';
      ctx.strokeText(sc.sub2, W * 0.5, by + 54);
      ctx.fillText(sc.sub2, W * 0.5, by + 54);
      ctx.restore();
    }
  }

  // =========================================================================
  // 4. RỒNG THỦ HỘ MỚI (BẠCH NGỌC KIM LONG) BAY QUANH LÀNG CHÂN NÚI TẢN VIÊN
  // =========================================================================
  window.__initVillageDragon = function (NS) {
    if (!NS || NS.__villageDragonReady) return;
    NS.__villageDragonReady = true;
    LIVE_NS = NS;

    // Preload new dragon textures immediately!
    getImg(DRAGON_BODY_SRC);
    getImg(DRAGON_PARTS_SRC);
    getImg(GIAO_BODY_SRC);

    // Tọa độ bãi cỏ trống trung tâm làng Chân Núi Tản Viên (tx=15, ty=15.5 -> 480, 496)
    var LAND_X = 480;
    var LAND_Y = 496;
    var FLY_ALT = 195;   // Bay thật cao thoáng trên bầu trời làng — không che tầm nhìn!
    var LAND_ALT = 24;   // Hạ cánh gọn đẹp trên bãi cỏ trung tâm!

    var PHASE_FLY  = 15.0;
    var PHASE_DESC = 3.6;
    var PHASE_LAND = 15.0;
    var PHASE_ASC  = 3.6;
    var CYCLE_LEN  = PHASE_FLY + PHASE_DESC + PHASE_LAND + PHASE_ASC;

    var villageRig = createDragonRig(LAND_X + 260, LAND_Y - 120, PI);
    var dragonState = {
      phase: 'flying',
      alt: FLY_ALT,
      hovered: false,
      lastDrawSec: 0
    };

    function isInVillage() {
      var sw = NS.SceneWorld;
      var id = sw && sw.map && sw.map.data && sw.map.data.id;
      return id === 'tan_vien';
    }

    function updateVillageDragon(nowSec) {
      // Bắt đầu từ giây 11 để người chơi vừa vào làng thấy rồng bay cao vài giây rồi nhẹ nhàng đáp xuống!
      var ct = (nowSec + 11.0) % CYCLE_LEN;
      // Quỹ đạo elip rộng thoáng bao quanh bầu trời làng (không bẻ cua gắt, không cuộn cục!)
      var flyAng = nowSec * 0.30;
      var orbitX = LAND_X + Math.cos(flyAng) * 345;
      var orbitY = LAND_Y + Math.sin(flyAng) * 178 - 36;
      var tx = orbitX, ty = orbitY, alt = FLY_ALT, maxSpd = 160;

      if (ct < PHASE_FLY) {
        dragonState.phase = 'flying';
        alt = FLY_ALT + Math.sin(nowSec * 1.8) * 12;
      } else if (ct < PHASE_FLY + PHASE_DESC) {
        if (dragonState.phase !== 'descending') villageRig.roarUntil = nowSec + 1.5;
        dragonState.phase = 'descending';
        var u = smoothstep((ct - PHASE_FLY) / PHASE_DESC);
        var la = nowSec * 0.34;
        tx = lerp(orbitX, LAND_X + Math.cos(la) * 96, u);
        ty = lerp(orbitY, LAND_Y + Math.sin(la) * 40, u);
        alt = lerp(FLY_ALT, LAND_ALT, u);
        maxSpd = 128;
      } else if (ct < PHASE_FLY + PHASE_DESC + PHASE_LAND) {
        dragonState.phase = 'landed';
        // Lượn vòng elip thanh thoát quanh bãi đáp (bán kính rộng vừa đủ để toàn thân duỗi mượt không khựng!)
        var ca = nowSec * 0.34;
        tx = LAND_X + Math.cos(ca) * 96;
        ty = LAND_Y + Math.sin(ca) * 40;
        alt = LAND_ALT + Math.sin(nowSec * 2.2) * 3.0;
        maxSpd = 74;
      } else {
        if (dragonState.phase !== 'ascending') villageRig.roarUntil = nowSec + 1.3;
        dragonState.phase = 'ascending';
        var au = smoothstep((ct - (PHASE_FLY + PHASE_DESC + PHASE_LAND)) / PHASE_ASC);
        var ca2 = nowSec * 0.34;
        tx = lerp(LAND_X + Math.cos(ca2) * 96, orbitX, au);
        ty = lerp(LAND_Y + Math.sin(ca2) * 40, orbitY, au);
        alt = lerp(LAND_ALT, FLY_ALT, au);
        maxSpd = 155;
      }

      dragonState.alt = alt;
      dragonState.lastDrawSec = nowSec;
      stepDragonRig(villageRig, tx, ty, alt, nowSec, maxSpd);
    }

    function drawDragonNameplate(ctx, nowSec) {
      var isLanded = dragonState.phase === 'landed';
      // Bảng tên gọn sắc nét nổi phía trên Rồng (không che NPC hay nhân vật!)
      if (NS.Pixel && NS.Pixel.text) {
        var hx = Math.round(villageRig.sx[0]);
        var hy = Math.round(villageRig.sy[0]);
        var labelY = hy - 68;
        var fontBase = NS.Pixel.MAP_FONT || '"Segoe UI", sans-serif';
        NS.Pixel.text(ctx, hx, labelY, 'Tản Viên Bạch Ngọc Kim Long', '#ffe88a', '#101c18', '700 10.5px ' + fontBase, 'center');
        if (isLanded || dragonState.hovered) {
          var subTxt = isLanded ? '▶ Bấm vào Rồng xem Phim Truyền Thuyết' : '▶ Bấm xem Phim Truyền Thuyết';
          var subCol = dragonState.hovered ? '#a6ffe2' : '#d6f8ff';
          NS.Pixel.text(ctx, hx, labelY + 13, subTxt, subCol, '#0a1218', '700 9px ' + fontBase, 'center');
        }
      }
    }

    // 3. Hook vào vòng vẽ NS.GiaoLong.draw CHỈ để đặt đúng lớp z-index trên bản đồ tan_vien
    if (NS.GiaoLong && typeof NS.GiaoLong.draw === 'function' && !NS.GiaoLong.__wrappedVillage) {
      var origDraw = NS.GiaoLong.draw;
      NS.GiaoLong.__wrappedVillage = true;
      NS.GiaoLong.draw = function (ctx, camX, camY, viewW, viewH, nowSec, enemies, quality) {
        origDraw.call(this, ctx, camX, camY, viewW, viewH, nowSec, enemies, quality);
        if (!isInVillage()) return;
        updateVillageDragon(nowSec);
        if (dragonState.phase !== 'flying') {
          var ga = clamp01(1 - (dragonState.alt - LAND_ALT) / 88);
          var pulse = 0.78 + 0.22 * Math.sin(nowSec * 4.2);
          drawFormationRing(
            ctx, Math.round(LAND_X - camX), Math.round(LAND_Y - camY + 6),
            52, 22, nowSec * 0.85, '#ffd966', '#86fae0',
            ga * (dragonState.hovered ? 0.90 : 0.62) * pulse
          );
        }
        // Uy nghiêm vừa đẹp scale=0.78, bay cao FLY_ALT=195 + hơi mờ nhẹ (0.90) khi lượn cao trên mây!
        var highFrac = clamp01((dragonState.alt - LAND_ALT) / (FLY_ALT - LAND_ALT));
        drawCelestialDragon(ctx, villageRig, camX, camY, viewW, viewH, nowSec, {
          scale: 0.78,
          shadow: true,
          alpha: dragonState.hovered ? 1.0 : lerp(1.0, 0.90, highFrac),
          roaring: dragonState.hovered
        });
        drawDragonNameplate(ctx, nowSec);
      };
    }

    // 4. Bắt sự kiện rê chuột & bấm vào Rồng Thủ Hộ (ưu tiên capture để không vung kiếm / đi nhầm!)
    function hitTestDragon(clientX, clientY) {
      if (!isInVillage() || playerState.open || dragonState.lastDrawSec <= 0) return false;
      var rd = NS.Renderer;
      var cam = NS.Camera;
      if (!rd || !rd.screenToBuffer || !cam) return false;
      var buf = rd.screenToBuffer(clientX, clientY);
      var bx = buf.x, by = buf.y;

      for (var i = 0; i < villageRig.N; i += 20) {
        var dx = bx - villageRig.sx[i];
        var dy = by - villageRig.sy[i];
        var r = i === 0 ? 54 : 34;
        if (dx * dx + dy * dy <= r * r) return true;
      }

      if (dragonState.phase === 'landed' || dragonState.phase === 'descending') {
        var gx = LAND_X - ((cam.x || 0) + (cam.ox || 0));
        var gy = LAND_Y - ((cam.y || 0) + (cam.oy || 0));
        var gdx = bx - gx, gdy = by - gy;
        if (gdx * gdx + gdy * gdy <= 64 * 64) return true;
      }
      return false;
    }

    function bindCanvasPointer() {
      if (typeof document === 'undefined') return;
      var cv = (NS.Renderer && NS.Renderer.canvas) || document.getElementById('game-canvas') || document.getElementById('game');
      if (!cv || cv.__tvDragonBound) return;
      cv.__tvDragonBound = true;

      cv.addEventListener('mousemove', function (ev) {
        if (!isInVillage() || playerState.open) {
          if (dragonState.hovered) { dragonState.hovered = false; cv.style.cursor = ''; }
          return;
        }
        var hit = hitTestDragon(ev.clientX, ev.clientY);
        if (hit !== dragonState.hovered) {
          dragonState.hovered = hit;
          cv.style.cursor = hit ? 'pointer' : '';
        }
      }, true);

      var lastOpenMs = 0;
      function onTrigger(ev) {
        var pt = (ev.touches && ev.touches[0]) || ev;
        if (!pt || typeof pt.clientX !== 'number') return;
        if (hitTestDragon(pt.clientX, pt.clientY)) {
          ev.preventDefault();
          ev.stopPropagation();
          if (ev.stopImmediatePropagation) ev.stopImmediatePropagation();
          var nowMs = Date.now();
          if (nowMs - lastOpenMs > 350) {
            lastOpenMs = nowMs;
            openCinema();
          }
        }
      }
      cv.addEventListener('pointerdown', onTrigger, true);
      cv.addEventListener('mousedown', onTrigger, true);
      cv.addEventListener('touchstart', onTrigger, { capture: true, passive: false });
    }

    if (typeof document !== 'undefined') {
      bindCanvasPointer();
      setTimeout(bindCanvasPointer, 800);
    }

    // Export nhẹ để test / kiểm chứng
    window.__tvDragonOpenVideo = openCinema;
    window.__tvDragonRenderCinemaAt = function (sec) {
      if (!playerState.ctx) ensureCinemaModal();
      renderCinemaFrame(sec);
    };
  };
})();

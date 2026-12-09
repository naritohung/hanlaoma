/* ============================================================================
 * THẦN THÚ · XÍCH LONG — 60 FPS LIVE UV-MAPPED SERPENTINE DRAGON ENGINE
 * - Sử dụng đúng kiến trúc render thân rồng đa đốt UV-mapped 60 FPS như Giao Long
 *   (đầu 3 góc độ xoay mượt: ngang / chính diện / lưng, thân vảy rồng 440 đốt uốn
 *   lượn theo vật lý dây sống, vây lưng hoàng kim, 4 móng vuốt hoàng kim, bờm lửa
 *   cổ, đuôi phượng lửa, vân hỏa mây vờn, Xích Long Châu phát quang & tàn lửa bay).
 * - Tách riêng hoàn toàn với Giao Long (Chính Đảo) và Bạch Ngọc Kim Long (Tản Viên).
 * ============================================================================ */
(function () {
  'use strict';

  var SEG_N = 440; // Hoành tráng & uyển chuyển trên Long Đàn Long Uyên Cốc
  var HEAD_SCALE = 1.45;

  function packRGBA(hex, alpha) {
    var r = parseInt(hex.substr(1, 2), 16);
    var g = parseInt(hex.substr(3, 2), 16);
    var b = parseInt(hex.substr(5, 2), 16);
    return (((alpha === void 0 ? 255 : alpha) << 24) | (b << 16) | (g << 8) | r) >>> 0;
  }

  function packList(arr) {
    return arr.map(function (c) { return packRGBA(c); });
  }

  // Bảng màu Xích Long Hoàng Kim (Imperial Ruby-Crimson & 24K Solar-Gold)
  var f = packList(['#220604', '#460b07', '#76120c', '#a81c10', '#d42c16', '#f25420', '#ff8e36', '#ffe08c']);
  var h = f[0]; // 1px viền mực đỏ đen sắc nét
  var iPal = packList(['#4a2406', '#8c4a0e', '#c97a16', '#eca628', '#ffd45c', '#fff6c8']); // vảy bụng hoàng kim
  var vPal = packList(['#541604', '#a8320c', '#e66414', '#ff9e24', '#ffd954', '#fff9cf']); // vây lưng, đuôi lửa, Long Châu, tàn lửa
  var uPal = packList(['#3a1c04', '#7a420a', '#bd7616', '#eba92c', '#ffdb6e', '#fff6cc']); // móng vuốt hoàng kim
  var lPal = packList(['#5c1208', '#b82c12', '#f5761e', '#ffe278']); // bờm lửa cổ
  var mPal = packList(['#782410', '#d96c28', '#ffb65c', '#fff0c2']); // vân hỏa mây lượn quanh thân

  var cShadow = packRGBA('#240604', 94);
  var cMouthDark = packRGBA('#2c0408');
  var cMouthMid = packRGBA('#c82820');
  var cMouthHi = packRGBA('#ff7048');
  var cFang = packRGBA('#fff9eb');
  var cEye = packRGBA('#ffe048');
  var cEyeHi = packRGBA('#fffad0');
  var cPupil = packRGBA('#7a0806');
  var cWhisker = packRGBA('#ffe9a8');

  var b = new Float32Array(SEG_N + 1);
  var I = new Float32Array(SEG_N + 1);
  var A = new Float32Array(SEG_N + 1);
  var tx = new Float32Array(SEG_N + 1);
  var ty = new Float32Array(SEG_N + 1);
  var q = new Float32Array(SEG_N + 1);
  var L = new Float32Array(SEG_N + 1);

  var E = null, F = null, N = null, C = null, D = null;
  var S = 0, T = 0, O = 0, R = 0, U = 0, Y = 0;
  var glowList = [];

  function fract(x) { return x - Math.floor(x); }
  function hash2(x, y) {
    var v = 43758.5453 * Math.sin(127.1 * x + 311.7 * y);
    return v - Math.floor(v);
  }
  function clamp(v, lo, hi) { return v < lo ? lo : v > hi ? hi : v; }
  function wrapAng(a) {
    while (a > Math.PI) a -= 2 * Math.PI;
    while (a < -Math.PI) a += 2 * Math.PI;
    return a;
  }

  function bodyRadius(frac) {
    if (frac < 0.07) return 14 * (0.68 + 4.6 * frac);
    if (frac < 0.42) return 14 * (1 - 0.06 * Math.sin(9 * (frac - 0.07)));
    var u = (frac - 0.42) / 0.58;
    return 14 * Math.max(0.1, 0.96 - u * u * 0.86);
  }

  function initSpine(st, e) {
    st.hx = st.px = e.x;
    st.hy = st.py = e.y;
    st.vx = st.vy = 0;
    st.v = 0;
    st.om = 0;
    st.goc = e.dir < 0 ? Math.PI : 0;
    st.gv = st.goc;
    st.lat = e.dir < 0;
    st.quay = 0;
    st.idlePhase = st.seed;
    var back = st.goc + Math.PI;
    var px = e.x, py = e.y;
    st.cx[0] = px;
    st.cy[0] = py;
    for (var k = 1; k < SEG_N; k++) {
      var ang = back + 0.92 * Math.sin(k / 108);
      px += Math.cos(ang);
      py += Math.sin(ang);
      st.cx[k] = px;
      st.cy[k] = py;
    }
  }

  function getState(e, nowSec) {
    var st = e._xl;
    if (!st) {
      st = e._xl = {
        cx: new Float32Array(SEG_N),
        cy: new Float32Array(SEG_N),
        hx: 0, hy: 0, goc: 0, v: 0, om: 0,
        px: 0, py: 0, vx: 0, vy: 0,
        gv: 0, lat: false, quay: 0,
        tg: false, canLuc: -9,
        dt: 0, tLast: nowSec,
        chet: e.dead ? -99 : -1,
        seed: 6 * hash2(e.homeX || 3, e.homeY || 7),
        idlePhase: 0,
        stillTime: 0
      };
      if (!e.dead) initSpine(st, e);
    }
    return st;
  }

  function stepPhysics(e, st, nowSec) {
    var dt = clamp(nowSec - st.tLast, 0, 0.1);
    st.tLast = nowSec;
    st.dt = dt;
    if (e.dead) {
      if (st.chet === -1) st.chet = nowSec;
      return;
    }
    if (st.chet !== -1) {
      st.chet = -1;
      initSpine(st, e);
      return;
    }

    var ex = e.x, ey = e.y;
    if (dt > 0) {
      var dvx = (ex - st.px) / dt;
      var dvy = (ey - st.py) / dt;
      if (dvx * dvx + dvy * dvy > 90000) dvx = dvy = 0;
      var alpha = Math.min(1, 2 * dt);
      st.vx += (dvx - st.vx) * alpha;
      st.vy += (dvy - st.vy) * alpha;
    }
    st.px = ex;
    st.py = ey;

    var rawDx = ex - st.hx;
    var rawDy = ey - st.hy;
    if (rawDx * rawDx + rawDy * rawDy > 176400) {
      initSpine(st, e);
      return;
    }

    var isTele = e.attackState === 'telegraph' || (e.novaWind > 0) || (e.tcWind > 0);
    if (isTele && !st.tg) st.canLuc = nowSec;
    st.tg = isTele;
    if (dt <= 0) return;

    var srvSpd = Math.sqrt(st.vx * st.vx + st.vy * st.vy);
    var inCombatOrbit = srvSpd < 12;
    if (inCombatOrbit) st.stillTime = Math.min(3, st.stillTime + dt);
    else st.stillTime = Math.max(0, st.stillTime - dt * 3);

    // Khi Xích Long trấn giữ trên Long Đàn (đứng yên / chờ đánh), lượn hình số 8 uy nghi
    // quanh tâm đàn (bán kính ~52x26px) để thân rồng 440 đốt luôn uốn sóng sống động 60 FPS!
    var orbitBlend = clamp((st.stillTime - 0.15) / 0.85, 0, 1);
    st.idlePhase += dt * 0.72;
    var txPos = ex + Math.cos(st.idlePhase) * 56 * orbitBlend;
    var tyPos = ey + Math.sin(st.idlePhase * 2) * 24 * orbitBlend;

    var gx = txPos + 0.15 * st.vx - st.hx;
    var gy = tyPos + 0.15 * st.vy - st.hy;
    var dist = Math.sqrt(gx * gx + gy * gy);
    var angErr = dist > 0.5 ? wrapAng(Math.atan2(gy, gx) - st.goc) : 0;
    var cosErr = Math.cos(angErr);

    var targetSpd;
    if (dist <= 16 || (cosErr < 0 && dist < 44)) {
      targetSpd = Math.max(orbitBlend * 34, srvSpd * Math.max(0, cosErr) * Math.min(1, dist / 16));
    } else {
      targetSpd = srvSpd * Math.max(0, cosErr) + 3 * (dist - 16);
      if (cosErr < 0.85 && targetSpd < 36) targetSpd = 36;
    }
    if (targetSpd > 260) targetSpd = 260;

    st.v += (targetSpd - st.v) * Math.min(1, 5 * dt);
    var maxTurn = Math.max(0.8, st.v / 26);
    st.om += (clamp(5 * angErr, -maxTurn, maxTurn) - st.om) * Math.min(1, 8 * dt);
    st.om = clamp(st.om, -maxTurn, maxTurn);
    st.goc = wrapAng(st.goc + st.om * dt);
    st.hx += Math.cos(st.goc) * st.v * dt;
    st.hy += Math.sin(st.goc) * st.v * dt;

    var cx = st.cx, cy = st.cy;
    cx[0] = st.hx;
    cy[0] = st.hy;
    for (var k = 1; k < SEG_N; k++) {
      var rx = cx[k] - cx[k - 1];
      var ry = cy[k] - cy[k - 1];
      var rl = Math.sqrt(rx * rx + ry * ry);
      if (rl < 1e-4) { rx = 1; ry = 0; rl = 1; }
      cx[k] = cx[k - 1] + rx / rl;
      cy[k] = cy[k - 1] + ry / rl;
    }
  }

  function computeTangents(len, xs, ys, from, to) {
    for (var k = from; k < to; k++) {
      var k0 = k < 5 ? 0 : k - 5;
      var k1 = k + 5 > len - 1 ? len - 1 : k + 5;
      var dx = xs[k0] - xs[k1];
      var dy = ys[k0] - ys[k1];
      var l = Math.sqrt(dx * dx + dy * dy) || 1;
      tx[k] = dx / l;
      ty[k] = dy / l;
    }
  }

  function putPx(x, y, col) {
    if (x >= 0 && y >= 0 && x < O && y < R) {
      C[(0 | x) + (0 | y) * S] = col;
    }
  }

  function strokeCapsule(x0, y0, x1, y1, r0, r1, fillCol, outCol) {
    var len = Math.sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
    var steps = Math.max(1, Math.ceil(len));
    for (var pass = outCol ? 0 : 1; pass < 2; pass++) {
      for (var k = 0; k <= steps; k++) {
        var frac = k / steps;
        var rad = r0 + (r1 - r0) * frac + (pass === 0 ? 1 : 0);
        var px = x0 + (x1 - x0) * frac;
        var py = y0 + (y1 - y0) * frac;
        var ir = Math.ceil(rad);
        for (var dy = -ir; dy <= ir; dy++) {
          for (var dx = -ir; dx <= ir; dx++) {
            if (dx * dx + dy * dy <= rad * rad + 0.3) {
              putPx(px + dx, py + dy, pass === 0 ? outCol : fillCol);
            }
          }
        }
      }
    }
  }

  // Direct Image Loader (độc lập với manifest, tự nạp ngay lập tức!)
  var HEAD_SPRITES = [
    { path: 'assets/sprites/fx/xich_long_head.png?v=xl1',       w: 152, h: 119, ax: 27, ay: 72, img: null, px: null },
    { path: 'assets/sprites/fx/xich_long_head_front.png?v=xl1', w: 114, h: 137, ax: 57, ay: 59, img: null, px: null },
    { path: 'assets/sprites/fx/xich_long_head_back.png?v=xl1',  w: 108, h: 122, ax: 54, ay: 94, img: null, px: null }
  ];
  var BODY_SPRITE = { path: 'assets/sprites/fx/xich_long_body.png?v=xl1', img: null, px: null };

  function preloadAssets() {
    if (typeof Image === 'undefined') return;
    for (var k = 0; k < HEAD_SPRITES.length; k++) {
      (function (item) {
        if (item.img) return;
        var im = new Image();
        item.img = im;
        im.onload = function () {
          try {
            var cv = document.createElement('canvas');
            cv.width = item.w; cv.height = item.h;
            var cx = cv.getContext('2d', { willReadFrequently: true });
            cx.imageSmoothingEnabled = false;
            cx.drawImage(im, 0, 0, item.w, item.h);
            item.px = new Uint32Array(cx.getImageData(0, 0, item.w, item.h).data.buffer);
          } catch (_e) {}
        };
        im.src = item.path;
      })(HEAD_SPRITES[k]);
    }
    if (!BODY_SPRITE.img) {
      var bim = new Image();
      BODY_SPRITE.img = bim;
      bim.onload = function () {
        try {
          var cv = document.createElement('canvas');
          cv.width = 192; cv.height = 64;
          var cx = cv.getContext('2d', { willReadFrequently: true });
          cx.imageSmoothingEnabled = false;
          cx.drawImage(bim, 0, 0, 192, 64);
          BODY_SPRITE.px = new Uint32Array(cx.getImageData(0, 0, 192, 64).data.buffer);
        } catch (_e) {}
      };
      bim.src = BODY_SPRITE.path;
    }
  }

  function headsReady() {
    if (!HEAD_SPRITES[0].img) preloadAssets();
    return !!(HEAD_SPRITES[0].px && HEAD_SPRITES[1].px && HEAD_SPRITES[2].px);
  }

  function sampleBodyTex(tex, arcLen, vCoord) {
    var uIdx = 183 - Math.floor(176 * fract(arcLen / 128));
    var vIdx = clamp(Math.round(vCoord), 0, 63);
    var px = tex[uIdx + 192 * vIdx];
    return (px >>> 24) > 160 ? ((0xff000000 | px) >>> 0) : 0;
  }

  var HEAD_R = 132;
  var HEAD_SIZE = 265;
  var headBuf = new Uint32Array(HEAD_SIZE * HEAD_SIZE);
  var headTmp = new Uint32Array(HEAD_SIZE * HEAD_SIZE);
  var polyX = new Float32Array(64);
  var polyY = new Float32Array(64);
  var polyHits = new Float32Array(64);
  var headCacheKey = '';
  var headBounds = [HEAD_R, HEAD_R, HEAD_R, HEAD_R];
  var headDirty = [0, 0, 264, 264];
  var fallbackPolys = [null, null];
  var jawPivot = [-5, 4.5];

  function rotPoly(pts, ang) {
    if (!ang) return pts;
    var cs = Math.cos(ang), sn = Math.sin(ang), out = [];
    for (var k = 0; k < pts.length; k += 2) {
      var dx = pts[k] - jawPivot[0], dy = pts[k + 1] - jawPivot[1];
      out.push(jawPivot[0] + dx * cs - dy * sn, jawPivot[1] + dx * sn + dy * cs);
    }
    return out;
  }

  function blendOver(dst, src) {
    var da = (dst >>> 24) / 255;
    var sa = (src >>> 24) / 255;
    var oa = sa + da * (1 - sa);
    if (oa <= 0) return 0;
    var de = da * (1 - sa);
    var r = ((src & 255) * sa + (dst & 255) * de) / oa;
    var g = (((src >>> 8) & 255) * sa + ((dst >>> 8) & 255) * de) / oa;
    var bCh = (((src >>> 16) & 255) * sa + ((dst >>> 16) & 255) * de) / oa;
    return ((Math.round(255 * oa) << 24) | (Math.round(bCh) << 16) | (Math.round(g) << 8) | Math.round(r)) >>> 0;
  }

  function blitHeadArt(art, a11, a21, a12, a22, alpha) {
    var det = a11 * a22 - a21 * a12;
    if (Math.abs(det) < 1e-6) return;
    var i11 = a22 / det, i12 = -a12 / det, i21 = -a21 / det, i22 = a11 / det;
    var x0 = -art.ax, y0 = -art.ay, x1 = art.w - art.ax, y1 = art.h - art.ay;
    var xs = [a11 * x0 + a12 * y0, a11 * x1 + a12 * y0, a11 * x0 + a12 * y1, a11 * x1 + a12 * y1];
    var ys = [a21 * x0 + a22 * y0, a21 * x1 + a22 * y0, a21 * x0 + a22 * y1, a21 * x1 + a22 * y1];
    var minX = Math.max(0, Math.floor(HEAD_R + Math.min(xs[0], xs[1], xs[2], xs[3])));
    var maxX = Math.min(264, Math.ceil(HEAD_R + Math.max(xs[0], xs[1], xs[2], xs[3])));
    var minY = Math.max(0, Math.floor(HEAD_R + Math.min(ys[0], ys[1], ys[2], ys[3])));
    var maxY = Math.min(264, Math.ceil(HEAD_R + Math.max(ys[0], ys[1], ys[2], ys[3])));
    if (minX < headDirty[0]) headDirty[0] = minX;
    if (minY < headDirty[1]) headDirty[1] = minY;
    if (maxX > headDirty[2]) headDirty[2] = maxX;
    if (maxY > headDirty[3]) headDirty[3] = maxY;
    var srcPx = art.px, sw = art.w, sh = art.h, ax = art.ax, ay = art.ay;
    for (var py = minY; py <= maxY; py++) {
      var ry = py + 0.5 - HEAD_R;
      var rx0 = minX + 0.5 - HEAD_R;
      var dstIdx = minX + py * HEAD_SIZE;
      var sx = i11 * rx0 + i12 * ry + ax;
      var sy = i21 * rx0 + i22 * ry + ay;
      for (var px = minX; px <= maxX; px++, dstIdx++, sx += i11, sy += i21) {
        if (sx < 0 || sy < 0 || sx >= sw || sy >= sh) continue;
        var col = srcPx[(0 | sx) + (0 | sy) * sw];
        var al = col >>> 24;
        if (!al) continue;
        if (alpha < 1) {
          al = Math.round(al * alpha);
          if (!al) continue;
          col = ((col & 0x00ffffff) | (al << 24)) >>> 0;
        }
        var cur = headBuf[dstIdx];
        headBuf[dstIdx] = (al !== 255 && cur) ? blendOver(cur, col) : col;
      }
    }
  }

  function applyHeadLabel(head) {
    head.nhanX = head.ox + (headBounds[0] + headBounds[2]) / 2 - HEAD_R;
    head.nhanY = head.oy + headBounds[1] - HEAD_R;
    return true;
  }

  function headPt(head, lx, ly) {
    lx *= HEAD_SCALE * head.sg;
    ly *= HEAD_SCALE;
    return {
      x: head.ox + lx * head.fx + ly * head.dx,
      y: head.oy + lx * head.fy + ly * head.dy
    };
  }

  // Shadow stamp cache
  var shadowRGB = cShadow & 0x00ffffff;
  var shadowMaxA = cShadow >>> 24;
  var shadowCache = {};
  function getShadowStamp(rad) {
    var st = shadowCache[rad];
    if (st) return st;
    var ry = Math.max(1, Math.ceil(rad / 2));
    var w = 2 * rad + 1, hh = 2 * ry + 1;
    var arr = new Uint8Array(w * hh);
    for (var y = -ry; y <= ry; y++) {
      for (var x = -rad; x <= rad; x++) {
        var d = Math.sqrt(x * x + y * y * 4) / rad;
        if (d < 1) {
          var t = 1 - d;
          arr[(x + rad) + (y + ry) * w] = Math.round(shadowMaxA * t * t * (3 - 2 * t));
        }
      }
    }
    return (shadowCache[rad] = { a: arr, w: w, h: hh, R: rad, ry: ry });
  }

  function drawClawLimb(len, idx, side, tAnim, isBack) {
    var bx = q[idx], by = L[idx];
    var ftx = tx[idx], fty = ty[idx];
    var nx = -fty * side, ny = ftx * side;
    var rad = bodyRadius(idx / (len - 1));
    var sw = Math.sin(3.2 * tAnim + 0.05 * idx + (side > 0 ? 0 : 2.4));
    var sx = bx + nx * rad * 0.4;
    var sy = by + ny * rad * 0.4;
    var kx = bx + nx * (rad + 5) - ftx * (4 + 3 * sw);
    var ky = by + ny * (rad + 5) - fty * (4 + 3 * sw);
    var wx = kx + 4 * nx + ftx * (6 + 2.5 * sw);
    var wy = ky + 4 * ny + fty * (6 + 2.5 * sw);

    // Chỏ lửa vàng kim & cẳng chân đỏ thẫm rực lửa
    strokeCapsule(kx, ky, kx - 6 * ftx + 2.5 * nx, ky - 6 * fty + 2.5 * ny, 1.6, 0.35, vPal[isBack ? 2 : 4], vPal[0]);
    strokeCapsule(sx, sy, kx, ky, 0.34 * rad, 0.27 * rad, isBack ? f[2] : f[4], h);
    strokeCapsule(kx, ky, wx, wy, 0.26 * rad, 0.22 * rad, isBack ? f[2] : f[3], h);
    if (!isBack) {
      strokeCapsule(sx - 1, sy - 1, kx - 1, ky - 1, 1.2, 0.8, vPal[3], 0);
      strokeCapsule(kx - 1, ky - 1, wx - 1, wy - 1, 0.8, 0.5, vPal[4], 0);
    }
    // 3 móng vuốt hoàng kim sắc lẹm
    for (var c = -1; c <= 1; c++) {
      var ex = wx + ftx * (7 + 2 * (1 - Math.abs(c))) + nx * c * 3.7;
      var ey = wy + fty * (7 + 2 * (1 - Math.abs(c))) + ny * c * 3.7;
      var mx = wx + 0.65 * (ex - wx);
      var my = wy + 0.65 * (ey - wy);
      strokeCapsule(wx, wy, mx, my, 1.6, 1, isBack ? f[2] : f[4], h);
      strokeCapsule(mx, my, ex, ey, 1.2, 0.25, isBack ? uPal[2] : uPal[4], h);
      if (!isBack) putPx(ex, ey, iPal[5]);
    }
  }

  var glowCanvas = null;
  function getGlowSprite() {
    if (glowCanvas) return glowCanvas;
    glowCanvas = document.createElement('canvas');
    glowCanvas.width = glowCanvas.height = 64;
    var cx = glowCanvas.getContext('2d');
    var gr = cx.createRadialGradient(32, 32, 0, 32, 32, 32);
    gr.addColorStop(0, 'rgba(255, 244, 185, 0.96)');
    gr.addColorStop(0.32, 'rgba(255, 118, 24, 0.46)');
    gr.addColorStop(1, 'rgba(210, 26, 6, 0)');
    cx.fillStyle = gr;
    cx.fillRect(0, 0, 64, 64);
    return glowCanvas;
  }

  function renderDragonToBuffer(NS, e, st, nowSec, quality, camX, camY, viewW, viewH) {
    var riseY = 0, outAlpha = 1, dying = false;
    if (e.dead) {
      if (st.chet < 0) return 0;
      var deadT = (nowSec - st.chet) / 2.6;
      if (deadT >= 1) return 0;
      dying = true;
      outAlpha = (1 - deadT) * (1 - 0.4 * deadT);
      riseY = deadT * deadT * 90;
    }

    var baseAlt = (e.def && e.def.giaoLong && e.def.giaoLong.cao) || 36;
    var animT = nowSec + st.seed;
    var k;
    for (k = 0; k < SEG_N; k++) {
      b[k] = st.cx[k];
      I[k] = st.cy[k];
    }
    computeTangents(SEG_N, b, I, 0, SEG_N);
    for (k = 0; k < SEG_N; k++) {
      var frac = k / (SEG_N - 1);
      var sway = 6 * Math.min(1, 5 * frac) * (1 - 0.4 * frac) * Math.sin(k / 95 - 2.3 * animT);
      b[k] += -ty[k] * sway;
      I[k] += tx[k] * sway;
      A[k] = baseAlt + riseY + 4 * Math.sin(1.5 * animT - k / 90) * (0.35 + 0.65 * Math.min(1, 3 * frac));
    }

    for (k = 0; k < SEG_N; k++) {
      q[k] = b[k];
      L[k] = I[k] - A[k];
    }
    computeTangents(SEG_N, q, L, 0, SEG_N);

    // Tính góc xoay đầu hướng về người chơi khi giao chiến / ra chiêu
    var head = (function () {
      var dt = st.dt || 0;
      var spineAng = Math.atan2(ty[0], tx[0]);
      var wantAng = spineAng;
      var sinceBite = nowSec - st.canLuc;
      var aggressive = st.tg || sinceBite < 0.6 || (e.novaWind > 0) || (e.tcWind > 0);
      var pl = NS && NS.SceneWorld && NS.SceneWorld.player;
      if (pl && !pl.downed && !pl.dead) {
        var pdx = pl.x - e.x, pdy = pl.y - e.y;
        var aggR = ((e.def && e.def.hitRadius) || 104) + (aggressive ? 120 : 60);
        if (pdx * pdx + pdy * pdy < aggR * aggR) {
          wantAng = spineAng + clamp(wrapAng(Math.atan2(pl.y - 24 - L[0], pl.x - q[0]) - spineAng), -1.15, 1.15);
        }
      }
      var turn = wrapAng(wantAng - st.gv) * (1 - Math.exp(-dt * (aggressive ? 10 : 7)));
      st.gv = wrapAng(st.gv + clamp(turn, -3.6 * dt, 3.6 * dt));
      st.lat = Math.cos(st.gv) < 0;
      st.quay = 0;
      var gq = Math.round(st.gv / 0.006);
      var hAng = 0.006 * gq;
      var pitch = clamp(Math.asin(Math.sin(hAng)), -0.75, 0.75);
      var fx = (st.lat ? -1 : 1) * Math.cos(pitch);
      var fy = Math.sin(pitch);
      var lunge = (sinceBite >= 0 && sinceBite < 0.5) ? 7 * Math.sin(sinceBite / 0.5 * Math.PI) : 0;
      return {
        ox: Math.round(q[0] + Math.cos(hAng) * (4 + lunge)),
        oy: Math.round(L[0] + Math.sin(hAng) * (4 + lunge)),
        fx: fx, fy: fy,
        dx: st.lat ? fy : -fy,
        dy: st.lat ? -fx : fx,
        sg: 1, heading: hAng, gq: gq, sq: 40,
        lat: st.lat,
        mo: aggressive
      };
    })();

    // Nắn 30 đốt cổ mượt mà nối khít với đầu rồng
    (function () {
      var ch = Math.cos(head.heading), sh = Math.sin(head.heading);
      for (var m = 0; m < 30; m++) {
        var u = 1 - m / 30;
        var w = u * u * (3 - 2 * u);
        q[m] += (head.ox - ch * (4 + m) - q[m]) * w;
        L[m] += (head.oy - sh * (4 + m) - L[m]) * w;
      }
      computeTangents(SEG_N, q, L, 0, 36);
    })();

    // Bounding box gọn theo camera
    var minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
    for (k = 0; k < SEG_N; k += 2) {
      var xk = q[k], yk = L[k], gyk = I[k];
      if (xk < minX) minX = xk;
      if (xk > maxX) maxX = xk;
      if (yk < minY) minY = yk;
      if (gyk > maxY) maxY = gyk;
      if (yk > maxY) maxY = yk;
    }
    var pad = 14 + (dying ? 80 : 36);
    minX = Math.max(Math.min(minX - pad, head.ox - HEAD_R), camX - 2);
    maxX = Math.min(Math.max(maxX + pad, head.ox + HEAD_R), camX + viewW + 2);
    minY = Math.max(Math.min(minY - pad, head.oy - HEAD_R), camY - 2);
    maxY = Math.min(Math.max(maxY + pad, head.oy + HEAD_R), camY + viewH + 2);
    if (maxX <= minX || maxY <= minY) return 0;

    U = Math.floor(minX);
    Y = Math.floor(minY);
    var needW = Math.max(8, Math.ceil(maxX) - U + 1);
    var needH = Math.max(8, Math.ceil(maxY) - Y + 1);
    if (!E || needW > S || needH > T) {
      var cw = 64 * Math.ceil(Math.max(needW, S) / 64);
      var ch = 64 * Math.ceil(Math.max(needH, T) / 64);
      E = document.createElement('canvas');
      E.width = cw; E.height = ch;
      F = E.getContext('2d');
      N = F.createImageData(cw, ch);
      C = new Uint32Array(N.data.buffer);
      D = new Uint16Array(cw * ch);
      S = cw; T = ch;
    }
    O = needW; R = needH;
    C.fill(0, 0, S * R);
    D.fill(0, 0, S * R);

    for (k = 0; k < SEG_N; k++) {
      q[k] -= U;
      L[k] -= Y;
    }
    head.ox -= U;
    head.oy -= Y;

    // 1. Bóng rồng mềm trải dài dưới Long Đàn
    if (!dying) {
      for (k = SEG_N - 1; k >= 0; k -= 3) {
        var sx = Math.round(b[k] - U);
        var sy = Math.round(I[k] - Y);
        var srad = bodyRadius(k / (SEG_N - 1)) * (k < 6 ? 1.5 : 1);
        var stp = getShadowStamp(Math.round(2 * srad + 5));
        var sa = stp.a, sr = stp.R, sry = stp.ry;
        if (sx < -sr || sy < -sry || sx > O + sr || sy > R + sry) continue;
        var y0 = Math.max(0, sy - sry), y1 = Math.min(R - 1, sy + sry);
        var x0 = Math.max(0, sx - sr), x1 = Math.min(O - 1, sx + sr);
        for (var py = y0; py <= y1; py++) {
          var sRow = (py - sy + sry) * stp.w - sx + sr;
          var dRow = py * S;
          for (var px = x0; px <= x1; px++) {
            var al = sa[sRow + px];
            if (al && al > (C[dRow + px] >>> 24)) {
              C[dRow + px] = ((al << 24) | shadowRGB) >>> 0;
            }
          }
        }
      }
    }

    // 2. Vân hỏa mây đỏ vàng lượn quanh các khúc uốn thân rồng
    if (quality > 0 && !dying) {
      var cloudFracs = [0.1, 0.31, 0.52, 0.72, 0.9];
      for (var ci = 0; ci < cloudFracs.length; ci++) {
        var idx = Math.floor(cloudFracs[ci] * (SEG_N - 1));
        var cr = bodyRadius(cloudFracs[ci]);
        var cfx = tx[idx], cfy = ty[idx];
        var cnx = -cfy, cny = cfx;
        if (cny < 0) { cnx = -cnx; cny = -cny; }
        var wob = 3 * Math.sin(0.7 * animT + 1.9 * ci);
        var cx0 = q[idx] + cnx * (0.55 * cr) - cfx * (4 + wob);
        var cy0 = L[idx] + cny * (0.55 * cr) + 4 - cfy * wob;
        var puffs = [[0, 0, 6.5], [-7, 1.5, 4.8], [7, 1.8, 5.2], [-12, 3.5, 3.2], [12, 3.8, 3.4], [-2, 3.5, 5]];
        for (var pass = 0; pass < 2; pass++) {
          for (var pi = 0; pi < puffs.length; pi++) {
            var pcx = cx0 + puffs[pi][0], pcy = cy0 + puffs[pi][1];
            var pr = puffs[pi][2] + (pass === 0 ? 1 : 0);
            var pir = Math.ceil(pr);
            for (var py2 = -pir; py2 <= pir; py2++) {
              for (var px2 = -pir; px2 <= pir; px2++) {
                if (px2 * px2 + py2 * py2 > pr * pr) continue;
                var col = mPal[0];
                if (pass === 1) {
                  var lit = -(0.4 * px2 + 0.9 * py2) / pr;
                  col = lit > 0.45 ? mPal[3] : lit > -0.25 ? mPal[2] : mPal[1];
                }
                putPx(pcx + px2, pcy + py2, col);
              }
            }
          }
        }
        for (var swi = 0; swi < 9; swi++) {
          var swa = 0.7 * swi + 0.5 * animT;
          var swr = 4.2 - 0.38 * swi;
          putPx(cx0 - 2 + Math.cos(swa) * swr, cy0 - 1 + Math.sin(swa) * swr * 0.7, mPal[1]);
        }
      }
    }

    // 3. Đuôi phượng lửa hoàng kim 7 tia rực cháy
    (function () {
      var last = SEG_N - 1;
      var ex = q[last], ey = L[last];
      var baseA = Math.atan2(-ty[last], -tx[last]);
      for (var fi = -3; fi <= 3; fi++) {
        var fa = baseA + 0.21 * fi + 0.12 * Math.sin(2.6 * animT + 0.7 * fi);
        var flen = 38 - 4.1 * Math.abs(fi);
        var ux = ex, uy = ey;
        for (var seg = 1; seg <= 4; seg++) {
          var sa2 = fa + 0.11 * Math.sin(3 * animT + 0.8 * seg + fi) * seg;
          var nx2 = ux + Math.cos(sa2) * flen / 4;
          var ny2 = uy + Math.sin(sa2) * flen / 4;
          strokeCapsule(ux, uy, nx2, ny2, 3.5 * (1 - (seg - 1) / 4) + 0.3, 3.5 * (1 - seg / 4) + 0.3,
            (fi & 1) ? vPal[2 + (seg > 2 ? 1 : 0)] : vPal[3 + (seg > 2 ? 1 : 0)], vPal[0]);
          strokeCapsule(ux, uy - 0.6, nx2, ny2 - 0.6, 0.7, 0.2, vPal[seg > 2 ? 5 : 3], 0);
          ux = nx2; uy = ny2;
        }
      }
    })();

    // 4. Hai chân sau (lớp dưới thân)
    var legIndices = [Math.floor(0.17 * (SEG_N - 1)), Math.floor(0.53 * (SEG_N - 1))];
    for (k = 0; k < legIndices.length; k++) {
      drawClawLimb(SEG_N, legIndices[k], tx[legIndices[k]] <= 0 ? 1 : -1, animT, true);
    }

    // 5. Thân Xích Long UV-mapped 440 đốt từ xich_long_body.png (vảy đỏ thẫm + bụng hoàng kim + vây lửa)
    (function () {
      if (!BODY_SPRITE.img) preloadAssets();
      var tex = BODY_SPRITE.px;
      for (var idx = SEG_N - 1; idx >= 0; idx--) {
        var bx = q[idx], by = L[idx];
        var frac = idx / (SEG_N - 1);
        var rad = bodyRadius(frac);
        var ftx = tx[idx], fty = ty[idx];
        var nx = -fty, ny = ftx;
        var sideSign = ny <= 0 ? 1 : -1;
        var absNy = ny < 0 ? -ny : ny;
        var sideBlend = absNy < 0.1 ? 0 : absNy > 0.6 ? 1 : (absNy - 0.1) / 0.5;
        var finH = (frac > 0.035 && frac < 0.94) ? (0.62 * rad + 2.5) * sideBlend : 0;
        var kMin = -rad, kMax = rad;
        if (sideSign > 0) kMax += finH; else kMin -= finH;
        var maxExtent = (kMax > -kMin ? kMax : -kMin) + 1;
        if (bx < -maxExtent || by < -maxExtent || bx > O + maxExtent || by > R + maxExtent) continue;

        var arc = idx;
        var depthId = idx + 1;
        var bellyCut = 0.55 * sideBlend - 1;
        var scaleRows = rad > 6 ? 3 : 2;
        var lightN = -0.36 * nx - 0.6 * ny;
        var stepX = 0.5 * ftx, stepY = 0.5 * fty;
        var finWave = fract(arc / 8);
        var finTip = finH * (0.3 + 0.7 * (1 - finWave) * (1 - finWave));
        var finDark = fract(3 * arc / 8) < 0.16;
        var bellyBand = fract(arc / 4) < 0.25;

        for (var kk = kMin; kk <= kMax; kk += 0.5) {
          var dorsalCoord = kk * sideSign;
          var col = 0;
          if (kk <= rad && kk >= -rad) {
            var z = kk / rad;
            var jCoord = dorsalCoord / rad;
            var lit = z * lightN + 0.71 * Math.sqrt(Math.max(0, 1 - z * z));
            if (tex) col = sampleBodyTex(tex, arc, 22 + 0.5 * (1 - jCoord) * (21 + 8 * sideBlend));
            if (!col) {
              if (jCoord < bellyCut && rad > 3.5) {
                var bi = Math.round(2.3 + 2.3 * lit) - (bellyBand ? 1 : 0);
                col = iPal[clamp(bi, 0, 5)];
              } else if (rad > 3.5 && sideBlend > 0.15 && jCoord < bellyCut + 0.13) {
                col = uPal[lit > 0.25 ? 4 : 3];
              } else {
                var sr = (0.5 * z + 0.5) * scaleRows;
                var sri = Math.floor(sr);
                var srf = sr - sri;
                var sc = arc / 6 + 0.5 * (sri & 1);
                var shade = 2.6 + 2.8 * lit;
                if (sc - Math.floor(sc) > 0.7 + 0.24 * (1 - (2 * srf - 1) * (2 * srf - 1))) shade -= 0.85;
                col = f[clamp(Math.round(shade), 1, 7)];
              }
            }
          } else if (dorsalCoord > 0 && finH > 0) {
            var ea = dorsalCoord - rad;
            if (tex) col = sampleBodyTex(tex, arc, 22 - (ea / finH) * 10);
            else if (ea <= finTip) {
              var fi2 = 1 + Math.floor((ea / finTip) * 4) - (finDark ? 1 : 0);
              col = vPal[clamp(fi2, 1, 5)];
            }
          }
          if (col) {
            var px1 = bx + nx * kk, py1 = by + ny * kk;
            if (px1 >= 0 && py1 >= 0 && px1 < O && py1 < R) {
              var di1 = (0 | px1) + (0 | py1) * S;
              C[di1] = col; D[di1] = depthId;
            }
            px1 -= stepX; py1 -= stepY;
            if (px1 >= 0 && py1 >= 0 && px1 < O && py1 < R) {
              var di2 = (0 | px1) + (0 | py1) * S;
              C[di2] = col; D[di2] = depthId;
            }
          }
        }
      }

      // Lấp lỗ 1px & viền mực đỏ đen 1px sắc nét (depth-aware self-overlap!)
      var maxX1 = O - 1, maxY1 = R - 1;
      for (var y = 1; y < maxY1; y++) {
        for (var x = 1; x < maxX1; x++) {
          var id = x + y * S;
          if (!D[id]) {
            if (D[id - 1] && D[id + 1]) { C[id] = C[id - 1]; D[id] = D[id - 1]; }
            else if (D[id - S] && D[id + S]) { C[id] = C[id - S]; D[id] = D[id - S]; }
          }
        }
      }
      for (var y2 = 1; y2 < maxY1; y2++) {
        for (var x2 = 1; x2 < maxX1; x2++) {
          var id2 = x2 + y2 * S;
          var dep = D[id2];
          if (dep) {
            var thr = dep - 30;
            if (!D[id2 - 1] || !D[id2 + 1] || !D[id2 - S] || !D[id2 + S] ||
                D[id2 - 1] < thr || D[id2 + 1] < thr || D[id2 - S] < thr || D[id2 + S] < thr) {
              C[id2] = h;
            }
          }
        }
      }
    })();

    // 6. Hai chân trước (lớp trên thân)
    for (k = 0; k < legIndices.length; k++) {
      drawClawLimb(SEG_N, legIndices[k], tx[legIndices[k]] <= 0 ? -1 : 1, animT, false);
    }

    // 7. Bờm lửa hoàng kim chảy dài dọc cổ rồng
    (function () {
      var topN = Math.floor(0.16 * SEG_N);
      for (var start = topN - 1 - (topN - 3) % 9; start >= 2; start -= 9) {
        var segs = 8 + (start % 3) * 3;
        var px0 = 0, py0 = 0;
        for (var j = 0; j <= segs; j++) {
          var ii = Math.min(SEG_N - 1, start + 3 * j);
          var nx = -ty[ii], ny = tx[ii];
          var sg = ny <= 0 ? 1 : -1;
          var absNy = ny < 0 ? -ny : ny;
          nx *= sg; ny *= sg;
          var dist = bodyRadius(ii / (SEG_N - 1)) - 1.5 + j * (0.25 + 0.4 * Math.min(1, 2 * absNy)) + Math.sin(0.55 * j - 4.2 * animT + start) * j * 0.2;
          var sx = q[ii] + nx * dist;
          var sy = L[ii] + ny * dist;
          if (j > 0) {
            strokeCapsule(px0, py0, sx, sy, 2.3 - (j / segs) * 1.8, 2.3 - ((j + 1) / segs) * 1.8,
              j > segs - 3 ? lPal[3] : ((start / 9) & 1) ? lPal[2] : lPal[1], 0);
          }
          px0 = sx; py0 = sy;
        }
      }
    })();

    // 8. Đầu Xích Long Hoàng Kim (3 góc nhìn pixel-art siêu nét xich_long_head*.png)
    var roaring = !dying && head.mo;
    (function () {
      var usedArt = false;
      if (headsReady()) {
        usedArt = true;
        var tBlend = clamp((Math.abs(Math.sin(head.heading)) - 0.68) / 0.22, 0, 1);
        var sBlend = tBlend * tBlend * (3 - 2 * tBlend);
        var facingDown = Math.sin(head.heading) >= 0;
        var frontBack = HEAD_SPRITES[facingDown ? 1 : 2];
        var key = 'xl:' + head.gq;
        head.art = true;
        var mouthDist = 114 * (1 - sBlend) + (facingDown ? 90 : 96) * sBlend;
        head.mx = head.ox + Math.cos(head.heading) * mouthDist;
        head.my = head.oy + Math.sin(head.heading) * mouthDist + 3 * (1 - sBlend);
        var pAng = wrapAng(head.heading - Math.PI / 2);
        var cp = Math.cos(pAng), sp = Math.sin(pAng);
        var elx = 73 * head.fx * (1 - 0.28 * sBlend) - 12 * head.dx;
        var ely = 73 * head.fy * (1 - 0.28 * sBlend) - 12 * head.dy;
        head.eye = (!facingDown && sBlend > 0.8) ? null : {
          x: head.ox + elx * (1 - sBlend) + (-18 * cp - 12 * sp) * sBlend,
          y: head.oy + ely * (1 - sBlend) + (-18 * sp + 12 * cp) * sBlend
        };
        if (key !== headCacheKey) {
          for (var cy = headDirty[1]; cy <= headDirty[3]; cy++) {
            headBuf.fill(0, headDirty[0] + cy * HEAD_SIZE, headDirty[2] + cy * HEAD_SIZE + 1);
          }
          headDirty[0] = headDirty[1] = HEAD_SIZE;
          headDirty[2] = headDirty[3] = -1;
          var sideScale = 1 - 0.28 * sBlend;
          if (sBlend < 1) {
            blitHeadArt(HEAD_SPRITES[0], head.fx * sideScale, head.fy * sideScale, head.dx, head.dy, 1 - sBlend);
          }
          if (sBlend > 0) {
            var rotA = wrapAng(head.heading - (facingDown ? Math.PI / 2 : -Math.PI / 2));
            var cr = Math.cos(rotA), sr = Math.sin(rotA);
            blitHeadArt(frontBack, cr, sr, -sr, cr, sBlend);
          }
          headBounds = [HEAD_SIZE, HEAD_SIZE, 0, 0];
          for (var by2 = headDirty[1]; by2 <= headDirty[3]; by2++) {
            for (var bx2 = headDirty[0]; bx2 <= headDirty[2]; bx2++) {
              if ((headBuf[bx2 + by2 * HEAD_SIZE] >>> 24) >= 128) {
                if (bx2 < headBounds[0]) headBounds[0] = bx2;
                if (bx2 > headBounds[2]) headBounds[2] = bx2;
                if (by2 < headBounds[1]) headBounds[1] = by2;
                if (by2 > headBounds[3]) headBounds[3] = by2;
              }
            }
          }
          headCacheKey = key;
        }
        applyHeadLabel(head);
      } else {
        // Fallback vector rasterized head trong tích tắc chờ PNG nạp xong
        var fKey = (roaring ? 1 : 0) + ':' + head.gq + ':' + head.sq + ':' + (head.lat ? 1 : 0);
        if (fKey !== headCacheKey) {
          headCacheKey = fKey;
          headBuf.fill(0);
          var a11 = HEAD_SCALE * head.sg * head.fx, a21 = HEAD_SCALE * head.sg * head.fy;
          var a12 = HEAD_SCALE * head.dx, a22 = HEAD_SCALE * head.dy;
          var det = a11 * a22 - a12 * a21;
          if (Math.abs(det) >= 1e-6) {
            var i11 = a22 / det, i12 = -a12 / det, i21 = -a21 / det, i22 = a11 / det;
            var polys = fallbackPolys[roaring ? 1 : 0] || (fallbackPolys[roaring ? 1 : 0] = (function (openJaw) {
              var out = [], ja = openJaw ? 0.33 : 0, jc = Math.cos(ja), js = Math.sin(ja);
              function add(p, m) { out.push({ p: p, m: m }); }
              function invJ(x, y) { var dx = x - jawPivot[0], dy = y - jawPivot[1]; return { x: jawPivot[0] + dx * jc + dy * js, y: jawPivot[1] - dx * js + dy * jc }; }
              function hornCol(isFar) { return function (x, y) { var t = y < -22 ? 4 : y < -15 ? 3 : 2; if (Math.floor(x - 0.6 * y) % 4 === 0) t -= 1; return uPal[clamp(t - (isFar ? 1 : 0), 1, 5)]; }; }
              function finCol(x) { return vPal[clamp(Math.round(2 + (-x - 4) / 6), 1, 5)]; }
              function maneCol(x, y) { return lPal[clamp(Math.round(2.4 - (y + 2) / 8 + (Math.floor(0.7 * x + y) % 3 === 0 ? -1 : 0)), 0, 3)]; }
              function shift(pts, dx, dy) { var res = []; for (var ii = 0; ii < pts.length; ii += 2) res.push(pts[ii] + dx, pts[ii + 1] + dy); return res; }
              var hMain = [-2, -11, -8, -16, -15, -21, -23, -25, -31, -26.5, -28, -24, -21, -21.5, -13, -16.5, -6, -10];
              var hBr1 = [-15, -19, -15.5, -27, -13, -28.5, -12, -18];
              var hBr2 = [-23, -24, -27, -31.5, -25, -32, -21, -23.5];
              add(shift(hMain, 5, 1.5), hornCol(true));
              add(shift(hBr1, 5, 1.5), hornCol(true));
              add(shift(hBr2, 5, 1.5), hornCol(true));
              add([-8, -8, -24, -14, -35, -12, -27, -8.5, -39, -5, -25, -3, -10, -2], maneCol);
              add([-10, 0, -30, 2, -41, 7, -29, 6.5, -37, 13, -22, 9.5, -8, 6], maneCol);
              add([-9, -11, -18, -20, -27, -21, -18, -15, -7, -8], maneCol);
              add([-4, 0, -22, -6, -10, 2], finCol);
              add([-4, 4, -26, 4, -10, 7], finCol);
              add([-3, 8, -20, 15, -8, 10], finCol);
              if (openJaw) {
                var rp = rotPoly([-4, 4.5, 14, 4.5, 24, 4.2, 32, 4, 37, 4.5], ja), rev = [];
                for (var ri = rp.length - 2; ri >= 0; ri -= 2) rev.push(rp[ri], rp[ri + 1]);
                add([-4, 3, 20, 2.6, 41, 1.6].concat(rev), cMouthDark);
                add(rotPoly([2, 6, 24, 6.4, 33, 4.8, 31, 8, 20, 9, 4, 8.4], ja), cMouthMid);
                add(rotPoly([10, 6.6, 26, 6.8, 22, 7.6, 10, 7.6], ja), cMouthHi);
              }
              add(rotPoly([-6, 4, 4, 4.5, 14, 4.5, 24, 4.2, 32, 4, 37, 4.5, 38, 7, 35, 10, 26, 11.5, 16, 11.5, 6, 11, -2, 10, -7, 7], ja), function (x, y) {
                var p = invJ(x, y);
                if (p.y < 6.2) return f[3];
                var ti = p.y < 8.6 ? 3 : 4;
                if (Math.floor(p.x) % 4 === 0) ti -= 1;
                return iPal[ti];
              });
              [12, 18, 24, 29].forEach(function (tx2) { add(rotPoly([tx2 - 1.3, 4.6, tx2 + 1.3, 4.6, tx2, 2.2], ja), cFang); });
              add(rotPoly([32, 4.6, 35, 4.6, 33.5, 0.2], ja), cFang);
              add([-12, -3, -10, -9, -5, -12.5, 1, -13.5, 6, -12.6, 10, -11.6, 15, -10, 19, -8.6, 25, -8.2, 30, -8.6, 34, -10.5, 38, -11.8, 42, -10.6, 44.8, -7.6, 45.2, -3.8, 43.4, -0.6, 40, 1.2, 36, 1.8, 28, 2.2, 18, 2.6, 10, 3, 4, 3.5, -2, 5, -8, 5, -12, 2], function (x, y) {
                if (y > -1.2 && x > 3) return iPal[Math.floor(x) % 4 === 0 ? 3 : 4];
                var ti = y < -10 ? 6 : y < -7 ? 5 : y < -3.5 ? 4 : 3;
                return f[clamp(ti, 1, 7)];
              });
              add([6, -8, 12, -9, 18.6, -7.2, 16.4, -4.4, 9, -4.6], cEye);
              add([7.6, -7.6, 10.6, -8.2, 9.6, -6.6], cEyeHi);
              add([13, -8.6, 14.6, -8.2, 14.4, -5, 12.8, -5.2], cPupil);
              add(hMain, hornCol(false));
              add(hBr1, hornCol(false));
              add(hBr2, hornCol(false));
              return out;
            })(roaring));
            for (var pi = 0; pi < polys.length; pi++) {
              var pts = polys[pi].p, mat = polys[pi].m, isFn = typeof mat === 'function', cnt = pts.length >> 1;
              var pyMin = 1e9, pyMax = -1e9;
              for (var vi = 0; vi < cnt; vi++) {
                polyX[vi] = HEAD_R + a11 * pts[2 * vi] + a12 * pts[2 * vi + 1];
                polyY[vi] = HEAD_R + a21 * pts[2 * vi] + a22 * pts[2 * vi + 1];
                if (polyY[vi] < pyMin) pyMin = polyY[vi];
                if (polyY[vi] > pyMax) pyMax = polyY[vi];
              }
              var sy0 = Math.max(0, Math.floor(pyMin)), sy1 = Math.min(264, Math.ceil(pyMax));
              for (var sy = sy0; sy <= sy1; sy++) {
                var yy = sy + 0.5, nh = 0;
                for (var vi2 = 0, vj = cnt - 1; vi2 < cnt; vj = vi2++) {
                  var yA = polyY[vj], yB = polyY[vi2];
                  if ((yA > yy) !== (yB > yy)) polyHits[nh++] = polyX[vj] + (yy - yA) * (polyX[vi2] - polyX[vj]) / (yB - yA);
                }
                for (var si = 1; si < nh; si++) {
                  var kv = polyHits[si], sj = si - 1;
                  while (sj >= 0 && polyHits[sj] > kv) { polyHits[sj + 1] = polyHits[sj]; sj--; }
                  polyHits[sj + 1] = kv;
                }
                for (var si2 = 0; si2 + 1 < nh; si2 += 2) {
                  var sx0 = Math.max(0, Math.ceil(polyHits[si2] - 0.5));
                  var sx1 = Math.min(264, Math.floor(polyHits[si2 + 1] - 0.5));
                  for (var sx = sx0; sx <= sx1; sx++) {
                    if (isFn) {
                      var lx = sx + 0.5 - HEAD_R, ly = yy - HEAD_R;
                      headBuf[sx + sy * HEAD_SIZE] = mat(i11 * lx + i12 * ly, i21 * lx + i22 * ly);
                    } else headBuf[sx + sy * HEAD_SIZE] = mat;
                  }
                }
              }
            }
            headTmp.set(headBuf);
            for (var oy = 1; oy < 264; oy++) {
              for (var ox = 1; ox < 264; ox++) {
                var oid = ox + oy * HEAD_SIZE;
                if (!headTmp[oid] && (headTmp[oid - 1] || headTmp[oid + 1] || headTmp[oid - HEAD_SIZE] || headTmp[oid + HEAD_SIZE])) {
                  headBuf[oid] = h;
                }
              }
            }
          }
        }
      }

      var baseOx = head.ox - HEAD_R, baseOy = head.oy - HEAD_R;
      var bx0 = usedArt ? headDirty[0] : 0, by0 = usedArt ? headDirty[1] : 0;
      var bx1 = usedArt ? headDirty[2] : 264, by1 = usedArt ? headDirty[3] : 264;
      for (var hy = by0; hy <= by1; hy++) {
        var dy = baseOy + hy;
        if (dy < 0 || dy >= R) continue;
        for (var hx = bx0; hx <= bx1; hx++) {
          var px = headBuf[hx + hy * HEAD_SIZE];
          var dx = baseOx + hx;
          if (px && dx >= 0 && dx < O) {
            var di = dx + dy * S;
            C[di] = ((px >>> 24) !== 255 && C[di]) ? blendOver(C[di], px) : px;
          }
        }
      }
    })();

    st.nhan = head.art ? { x: head.nhanX + U, y: head.nhanY + Y } : null;

    // Râu rồng vàng kim nếu đang ở fallback vector
    if (!head.art) {
      for (var ws = -1; ws <= 1; ws += 2) {
        var wp = headPt(head, 41, 0.5);
        for (var wi = 1; wi <= 30; wi++) {
          var wn = headPt(head, 41 + 4 * Math.sin(Math.min(wi, 6) / 6 * Math.PI / 2) - 1.55 * Math.max(0, wi - 4),
            0.5 + ws * wi * 0.42 + 0.22 * wi + Math.sin(0.36 * wi - 4 * animT + ws) * wi * 0.19);
          strokeCapsule(wp.x, wp.y, wn.x, wn.y, 0.45, 0.45, wi < 20 ? cWhisker : uPal[3], 0);
          wp = wn;
        }
      }
    }

    // 9. Xích Long Hỏa Châu phát sáng rực rỡ trước miệng rồng!
    var orbPos = head.art
      ? { x: head.mx + 2 * Math.sin(2.1 * animT), y: head.my + 2.5 * Math.sin(1.3 * animT) }
      : headPt(head, 52 + 2 * Math.sin(2.1 * animT), 2.5 * Math.sin(1.3 * animT) - 1);
    for (var oy = -6; oy <= 6; oy++) {
      for (var ox = -6; ox <= 6; ox++) {
        var d = Math.sqrt(ox * ox + oy * oy) / 5;
        if (d > 1.12) continue;
        var oc;
        if (d > 0.92) oc = vPal[0];
        else {
          var lit = -(0.6 * ox + 0.8 * oy) / 5 + 0.6 * (1 - d);
          oc = lit > 0.7 ? vPal[5] : lit > 0.2 ? vPal[4] : lit > -0.3 ? vPal[3] : vPal[2];
        }
        putPx(orbPos.x + ox, orbPos.y + oy, oc);
      }
    }
    if (0.5 * (Math.sin(5.3 * animT) + 1) > 0.6) {
      putPx(orbPos.x - 2, orbPos.y - 6, vPal[5]);
      putPx(orbPos.x - 2, orbPos.y - 7, vPal[4]);
      putPx(orbPos.x - 1, orbPos.y - 6, vPal[4]);
    }
    glowList.push([orbPos.x, orbPos.y, roaring ? 28 : 18, roaring ? 0.98 : 0.60 + 0.16 * Math.sin(3 * animT)]);

    var mouthWorld = head.art ? { x: head.mx, y: head.my } : headPt(head, 52, -1);
    st.mieng = { x: mouthWorld.x + U, y: mouthWorld.y + Y, ms: performance.now() };

    // 10. Tàn lửa hoàng kim bốc lên quanh thân rồng
    if (quality > 0) {
      var pCount = dying ? 75 : (quality > 1 ? 42 : 20);
      for (var pi = 0; pi < pCount; pi++) {
        var pf = animT * (dying ? 0.7 : 0.95) + 7 * hash2(pi, 3);
        var ph = Math.floor(pf);
        var pSeg = Math.floor(hash2(pi, ph) * (SEG_N - 1));
        var pu = pf - ph;
        var pRad = bodyRadius(pSeg / (SEG_N - 1)) + (dying ? 28 : 14) * pu;
        var pAng = 6.28 * hash2(pi, ph + 9);
        var px = q[pSeg] + Math.cos(pAng) * pRad;
        var py = L[pSeg] + Math.sin(pAng) * pRad - pu * (dying ? 32 : 11);
        if (pu < 0.78) {
          putPx(px, py, pu < 0.35 ? vPal[5] : vPal[4]);
          if (pu < 0.22) {
            putPx(px + 1, py, vPal[3]);
            putPx(px - 1, py, vPal[3]);
            putPx(px, py - 1, vPal[3]);
            putPx(px, py + 1, vPal[3]);
          }
        }
      }
    }

    // Hào quang mắt rực cháy khi gầm/ra chiêu + ánh kim chạy dọc 9 điểm trên thân
    if (roaring && (!head.art || head.eye)) {
      var ep = head.art ? head.eye : headPt(head, 12.5, -6.6);
      glowList.push([ep.x, ep.y, 13, 0.92]);
    }
    if (quality > 1) {
      for (k = 0; k < 9; k++) {
        var gi = Math.floor((k + 0.5) / 9 * (SEG_N - 1));
        glowList.push([q[gi], L[gi], 2.5 * bodyRadius(gi / (SEG_N - 1)), 0.16 + 0.06 * Math.sin(2 * animT + k)]);
      }
    }

    return outAlpha;
  }

  function drawOverlayUI(NS, e, st, ctx, camX, camY, nowSec) {
    var oldX = e.x, oldY = e.y, oldType = e.type;
    if (NS.GiaoLong) NS.GiaoLong.dangVe = true;
    e.x = st.nhan ? st.nhan.x : st.hx;
    e.y = st.nhan ? (st.nhan.y + ((e.def && e.def.barY) || 104) - 12) : st.hy;
    // Tạm ẩn key khỏi bảng aura cũ Ta[e.type] để không vẽ vòng lửa bầu dục lạc chỗ trên cổ rồng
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

  var HIT_FRACS = [0, 0.125, 0.25, 0.375, 0.5];
  var hitSeq = 0;

  var XichLongEngine = {
    SEG_N: SEG_N,
    preload: preloadAssets,
    draw: function (NS, ctx, camX, camY, viewW, viewH, nowSec, list, quality) {
      if (!list || !list.length) return;
      if (quality == null) quality = 2;
      var k;
      for (k = 0; k < list.length; k++) {
        var e = list[k];
        var st = getState(e, nowSec);
        stepPhysics(e, st, nowSec);
        glowList.length = 0;
        var alpha = renderDragonToBuffer(NS, e, st, nowSec, quality, camX, camY, viewW, viewH);
        if (alpha > 0) {
          var flinchT = (NS && NS.CONFIG && NS.CONFIG.ENEMY && NS.CONFIG.ENEMY.FLINCH_TIME) || 0.16;
          var fl = ((e.flinchUntil || 0) - nowSec) / flinchT;
          var flash = fl > 0 ? Math.min(1, fl) : 0;
          F.putImageData(N, 0, 0, 0, 0, O, R);
          var dx = U - camX, dy = Y - camY;
          ctx.save();
          ctx.imageSmoothingEnabled = false;
          ctx.globalAlpha = alpha;
          ctx.drawImage(E, 0, 0, O, R, dx, dy, O, R);
          ctx.globalCompositeOperation = 'lighter';
          if (flash > 0 && quality > 0) {
            ctx.globalAlpha = 0.5 * flash * alpha;
            ctx.drawImage(E, 0, 0, O, R, dx, dy, O, R);
          }
          if (quality > 0 && glowList.length) {
            var glSp = getGlowSprite();
            for (var gi = 0; gi < glowList.length; gi++) {
              var g = glowList[gi], gr = g[2];
              ctx.globalAlpha = g[3] * alpha;
              ctx.drawImage(glSp, g[0] + U - camX - gr, g[1] + Y - camY - gr, 2 * gr, 2 * gr);
            }
          }
          ctx.restore();
        }
      }
      for (k = 0; k < list.length; k++) {
        var e2 = list[k], st2 = e2._xl;
        if (!e2.dead && st2 && !(st2.hx < camX - 80 || st2.hx > camX + viewW + 80 || st2.hy < camY - 30 || st2.hy > camY + viewH + 140)) {
          drawOverlayUI(NS, e2, st2, ctx, camX, camY, nowSec);
        }
      }
    },
    diemNhan: function (e, idx) {
      if (!e || !e.def || !e.def.giaoLong) return e;
      var n = (idx == null) ? (hitSeq++) : (0 | idx);
      var len = HIT_FRACS.length;
      var dot = Math.round(HIT_FRACS[((n % len) + len) % len] * (SEG_N - 1)) + ((7 * n) % 21) - 10;
      dot = clamp(dot, 0, SEG_N - 1);
      var proxy = Object.create(e);
      Object.defineProperty(proxy, 'x', {
        enumerable: true,
        set: function () {},
        get: function () { var s = e._xl; return (s && s.chet === -1) ? s.cx[dot] : e.x; }
      });
      Object.defineProperty(proxy, 'y', {
        enumerable: true,
        set: function () {},
        get: function () { var s = e._xl; return (s && s.chet === -1) ? s.cy[dot] : e.y; }
      });
      proxy.diemNhanCua = e;
      proxy.diemNhanDot = dot;
      return proxy;
    },
    mieng: function (e) {
      var st = e && e._xl;
      if (!st || st.chet !== -1) return null;
      if (st.mieng && performance.now() - st.mieng.ms < 250) return st.mieng;
      var alt = (e.def && e.def.giaoLong && e.def.giaoLong.cao) || 36;
      return {
        x: st.hx + 90 * Math.cos(st.gv || 0),
        y: st.hy - alt - 18 + 40 * Math.sin(st.gv || 0)
      };
    },
    trangThai: function (e) {
      return e && e._xl ? {
        hx: e._xl.hx, hy: e._xl.hy, goc: e._xl.goc, v: e._xl.v, chet: e._xl.chet
      } : null;
    }
  };

  window.__XichLongEngine = XichLongEngine;

  // Bắt đầu nạp 4 ảnh Xích Long ngay khi trang tải
  if (typeof document !== 'undefined') preloadAssets();

  window.__initXichLongDragon = function (NS) {
    if (!NS || NS.__xichLongEngineHooked) return;
    NS.__xichLongEngineHooked = true;
    preloadAssets();

    // 1. Nâng cấp định nghĩa Thần Thú · Xích Long sang engine rồng thân dài sống động như Giao Long
    var defs = NS.ENEMY_DEFS;
    if (defs && defs.than_thu_xich_long) {
      var d = defs.than_thu_xich_long;
      d.giaoLong = { cao: 36, xichLong: true };
      d.barY = 104;
      d.barW = 96;
      d.hitRadius = Math.max(d.hitRadius || 78, 102);
      d.bodyRadius = Math.max(d.bodyRadius || 44, 60);
      d.deathVfx = null;
      d.fireSheet = null;
      d.shadow = null;
    }

    // 2. Bọc NS.GiaoLong để phân luồng sạch: Giao Long -> bản gốc xanh băng; Xích Long -> engine Xích Long Hoàng Kim!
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

      if (origDiemNhan) {
        GL.diemNhan = function (en, idx) {
          if (en && en.def && en.def.giaoLong && en.def.giaoLong.xichLong) {
            return XichLongEngine.diemNhan(en, idx);
          }
          return origDiemNhan.call(GL, en, idx);
        };
      }
      if (origMieng) {
        GL.mieng = function (en) {
          if (en && en.def && en.def.giaoLong && en.def.giaoLong.xichLong) {
            return XichLongEngine.mieng(en);
          }
          return origMieng.call(GL, en);
        };
      }
      if (origTrangThai) {
        GL.trangThai = function (en) {
          if (en && en.def && en.def.giaoLong && en.def.giaoLong.xichLong) {
            return XichLongEngine.trangThai(en);
          }
          return origTrangThai.call(GL, en);
        };
      }
    }
  };
})();

/* ============================================================================
 * TÀ SOÁI HOÀNG CỬU BẢO — COMPLETE 3-PHASE BOSS ENGINE, GOLDEN ROOSTER SPRITE
 * ANIMATIONS (ĐẠI KIM KÊ TUNG CÁNH -> NGŨ KIM KÊ NHỎ TO DẦN 360°), FORKED
 * CELESTIAL GOLDEN LIGHTNING, 3-PHASE TOP HP HUD, PERSONALITY & 3S CAGE UNLOCK
 * ----------------------------------------------------------------------------
 * Assets giữ nguyên & bổ sung Thần Kê:
 *   - Boss 4x2: `assets/sprites/mob/hoang_cuu_bao_sheet.png?v=hcb2`
 *   - Thần Kê 2x2: `assets/sprites/mob/kim_ke_spirit_sheet.png?v=kk1`
 *       + F0 (0,0): Đại Kim Kê tung cánh gáy vang
 *       + F1 (1,0): Kim Kê bay đập cánh lên (facing RIGHT)
 *       + F2 (0,1): Kim Kê bay đập cánh xuống (facing RIGHT)
 *       + F3 (1,1): Đại Kim Kê lao bổ thiên thạch
 * ============================================================================ */
(function () {
  'use strict';

  var TWO_PI = Math.PI * 2;
  var SHEET_SRC = 'assets/sprites/mob/hoang_cuu_bao_sheet.png?v=hcb2';
  var ROOSTER_SRC = 'assets/sprites/mob/kim_ke_spirit_sheet.png?v=kk1';
  var COLS = 4;
  var CELL_W = 160;
  var CELL_H = 180;
  var DRAW_W = 116;
  var DRAW_H = 130;
  var BAR_Y = 128;
  var R_CELL = 256;

  var sheetImg = null, sheetLoaded = false;
  var roosterImg = null, roosterLoaded = false;

  function preload() {
    if (typeof Image === 'undefined') return;
    if (!sheetImg) {
      sheetImg = new Image();
      sheetImg.onload = function () { sheetLoaded = true; };
      sheetImg.src = SHEET_SRC;
    }
    if (!roosterImg) {
      roosterImg = new Image();
      roosterImg.onload = function () { roosterLoaded = true; };
      roosterImg.src = ROOSTER_SRC;
    }
  }

  function clamp01(v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
  function lerp(a, b, t) { return a + (b - a) * t; }
  function nowPerf() { return (typeof performance !== 'undefined' && performance.now) ? performance.now() : Date.now(); }

  function hash01(seed) {
    var s = Math.sin(seed * 127.1 + 311.7) * 43758.5453;
    return s - Math.floor(s);
  }

  var activeSkills = Object.create(null);
  var deathSpawnedAt = Object.create(null);
  var activeCageChannel = null;
  var cageTickTimer = null;

  // Rung màn hình 60 FPS
  var shakeState = { power: 0, endMs: 0, durMs: 1 };
  function addShake(power, durSec) {
    var now = nowPerf();
    var durMs = Math.max(120, (durSec || 0.35) * 1000);
    if (power >= shakeState.power * 0.7 || now >= shakeState.endMs) {
      shakeState.power = Math.min(18, Math.max(shakeState.power * 0.5, power));
      shakeState.endMs = now + durMs;
      shakeState.durMs = durMs;
    }
  }
  function applyCanvasShake(ctx) {
    var cvs = ctx && ctx.canvas;
    if (!cvs) return;
    var now = nowPerf();
    if (now >= shakeState.endMs || shakeState.power <= 0.2) {
      if (cvs._hcbShaking) { cvs.style.transform = ''; cvs._hcbShaking = false; }
      shakeState.power = 0;
      return;
    }
    var rem = clamp01((shakeState.endMs - now) / shakeState.durMs);
    var amp = shakeState.power * rem;
    cvs.style.transform = 'translate(' + Math.round((Math.random() - 0.5) * 2 * amp) + 'px,' + Math.round((Math.random() - 0.5) * 2 * amp) + 'px)';
    cvs._hcbShaking = true;
  }

  // Bầu không khí chiến trường
  var skyState = { stormUntil: 0, enrageActive: false, flashAlpha: 0, flashUntil: 0, flashDur: 400 };
  function triggerScreenFlash(alpha, durMs) {
    var now = nowPerf();
    skyState.flashAlpha = Math.max(skyState.flashAlpha, alpha || 0.55);
    skyState.flashUntil = now + (durMs || 450);
    skyState.flashDur = durMs || 450;
  }

  function findBossById(NS, id) {
    var list = (NS && NS.SceneWorld && NS.SceneWorld.enemies) || (NS && NS.Game && NS.Game.enemies);
    if (!list) return null;
    for (var i = 0; i < list.length; i++) {
      var m = list[i];
      if (m && id && (m.id === id || m.uid === id)) return m;
    }
    for (var j = 0; j < list.length; j++) {
      if (list[j] && list[j].type === 'hoang_cuu_bao' && !list[j].dead) return list[j];
    }
    return null;
  }

  function pushCustomFx(NS, fx) {
    if (!NS || !NS.VFX || !NS.VFX.list) return;
    fx.type = 'mob_fx';
    fx.max = fx.life;
    NS.VFX.list.push(fx);
  }

  function playSfx(NS, name, x, y, gain, rate) {
    try {
      if (NS && NS.Audio && NS.Audio.atPoint) {
        NS.Audio.atPoint(name, x, y, { gain: gain || 0.78, rate: rate || (0.94 + Math.random() * 0.12) });
      }
    } catch (_) {}
  }

  function showCaption(NS, text) {
    try { if (NS && NS.HUD && NS.HUD.setCaption && text) NS.HUD.setCaption(text); } catch (_) {}
  }

  // ============================================================================
  // 1. TIA SÉT HOÀNG KIM PHÂN NHÁNH CHÓI LÒA (CHUẨN VIBE ẢNH MẪU!)
  //    + 3 lớp additive glow: viền cam-vàng rực -> lõi vàng chói -> sợi trắng tinh
  //    + Phân 2-3 nhánh sét sắc nhọn như tia thiên lôi thật!
  // ============================================================================
  function strokeBoltPath(ctx, pts, width, alpha) {
    ctx.beginPath();
    ctx.moveTo(pts[0][0], pts[0][1]);
    for (var i = 1; i < pts.length; i++) ctx.lineTo(pts[i][0], pts[i][1]);

    // Lớp 1: Hào quang cam-vàng rộng rực lửa điện
    ctx.strokeStyle = 'rgba(255, 162, 18, ' + (alpha * 0.42).toFixed(3) + ')';
    ctx.lineWidth = width + 7.5;
    ctx.stroke();

    // Lớp 2: Thân sét vàng kim chói
    ctx.strokeStyle = 'rgba(255, 224, 68, ' + (alpha * 0.90).toFixed(3) + ')';
    ctx.lineWidth = width + 2.4;
    ctx.stroke();

    // Lớp 3: Lõi sợi sét trắng-vàng sắc lẹm
    ctx.strokeStyle = 'rgba(255, 254, 236, ' + alpha.toFixed(3) + ')';
    ctx.lineWidth = Math.max(1.0, width * 0.85);
    ctx.stroke();
  }

  function buildBoltPoints(x0, y0, x1, y1, seed, jitter, segs) {
    var pts = [[x0, y0]];
    var dx = x1 - x0, dy = y1 - y0;
    var len = Math.sqrt(dx * dx + dy * dy) || 1;
    var nx = -dy / len, ny = dx / len;
    for (var i = 1; i < segs; i++) {
      var t = i / segs;
      var env = Math.sin(t * Math.PI); // Bẻ khúc mạnh nhất ở thân giữa, gọn ở 2 đầu
      var off = (hash01(seed + i * 29.7) - 0.5) * 2 * jitter * (0.45 + 0.75 * env);
      pts.push([x0 + dx * t + nx * off, y0 + dy * t + ny * off]);
    }
    pts.push([x1, y1]);
    return pts;
  }

  function drawJaggedBolt(ctx, x0, y0, x1, y1, seed, jitter, width, alpha, branches) {
    if (alpha <= 0.03) return;
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';

    var segs = 7;
    var mainPts = buildBoltPoints(x0, y0, x1, y1, seed, jitter, segs);
    strokeBoltPath(ctx, mainPts, width, alpha);

    // Các nhánh sét phụ sắc nhọn rẽ ra hai bên (giống hệt ảnh mẫu!)
    var branchCount = branches != null ? branches : 2;
    var dx = x1 - x0, dy = y1 - y0;
    var baseAng = Math.atan2(dy, dx);
    var totalLen = Math.sqrt(dx * dx + dy * dy) || 1;
    for (var b = 0; b < branchCount; b++) {
      var pick = 1 + Math.floor(hash01(seed + b * 47.3) * (segs - 2));
      var origin = mainPts[pick];
      var side = (b % 2 === 0 ? 1 : -1) * (0.38 + hash01(seed + b * 19.1) * 0.55);
      var bLen = totalLen * (0.28 + hash01(seed + b * 61.7) * 0.30);
      var bx1 = origin[0] + Math.cos(baseAng + side) * bLen;
      var by1 = origin[1] + Math.sin(baseAng + side) * bLen;
      var subPts = buildBoltPoints(origin[0], origin[1], bx1, by1, seed + b * 113, jitter * 0.62, 4);
      strokeBoltPath(ctx, subPts, Math.max(0.8, width * 0.55), alpha * 0.82);
    }
    ctx.restore();
  }

  // Đá đen vỡ viền vàng bay lơ lửng quanh pháp trận (chi tiết đặc trưng trong ảnh mẫu!)
  function drawFloatingCharredRocks(ctx, cx, cy, rad, nowSec, alpha, count) {
    if (alpha <= 0.03) return;
    ctx.save();
    ctx.globalAlpha = clamp01(alpha);
    var n = count || 10;
    for (var i = 0; i < n; i++) {
      var a = (i / n) * TWO_PI + nowSec * 0.35 + hash01(i * 17.3) * 0.4;
      var dist = rad * (0.68 + hash01(i * 7.1) * 0.42);
      var floatY = Math.sin(nowSec * 3.8 + i * 1.9) * 8 + (hash01(i * 11.7) * 26);
      var rx = Math.round(cx + Math.cos(a) * dist);
      var ry = Math.round(cy + Math.sin(a) * dist * 0.52 - floatY);
      var sz = 4 + (i % 3) * 2;

      ctx.save();
      ctx.translate(rx, ry);
      ctx.rotate(nowSec * (i % 2 === 0 ? 1.1 : -0.9) + i);
      // Viền lửa vàng rực quanh mảnh đá đen
      ctx.fillStyle = '#ffbe33';
      ctx.fillRect(-sz, -sz + 1, sz * 2, sz * 2 - 1);
      ctx.fillStyle = '#1b1310';
      ctx.fillRect(-sz + 1, -sz + 2, sz * 2 - 2, sz * 2 - 3);
      ctx.fillStyle = '#fff3a8';
      ctx.fillRect(-sz + 1, -sz + 1, Math.max(2, sz - 1), 2);
      ctx.restore();
    }
    ctx.restore();
  }

  function drawSunglassesGlint(ctx, x, y, size, alpha, color) {
    if (alpha <= 0.03) return;
    ctx.save();
    ctx.translate(Math.round(x), Math.round(y));
    ctx.globalAlpha = clamp01(alpha);
    ctx.fillStyle = color || '#fffbe0';
    ctx.fillRect(-size, -1, size * 2, 2);
    ctx.fillRect(-1, -size, 2, size * 2);
    ctx.fillStyle = '#ffd54a';
    ctx.fillRect(-Math.round(size * 0.45), -Math.round(size * 0.45), Math.round(size * 0.9), Math.round(size * 0.9));
    ctx.restore();
  }

  function drawSpeechBubble(ctx, NS, x, y, text, isLoud, alpha) {
    if (!text || alpha <= 0.04) return;
    ctx.save();
    ctx.globalAlpha = clamp01(alpha);
    var font = (isLoud ? '700 13px ' : '600 11px ') + ((NS && NS.Pixel && NS.Pixel.MAP_FONT) || 'sans-serif');
    ctx.font = font;
    var tw = Math.ceil(ctx.measureText(text).width);
    var padX = isLoud ? 12 : 9;
    var bw = tw + padX * 2;
    var bh = isLoud ? 28 : 22;
    var bx = Math.round(x - bw / 2);
    var by = Math.round(y - bh);

    ctx.fillStyle = isLoud ? 'rgba(42, 14, 6, 0.94)' : 'rgba(18, 12, 26, 0.90)';
    ctx.fillRect(bx, by, bw, bh);
    ctx.strokeStyle = isLoud ? '#ffe159' : '#e6b84c';
    ctx.lineWidth = isLoud ? 2 : 1.3;
    ctx.strokeRect(bx + 0.5, by + 0.5, bw - 1, bh - 1);

    ctx.fillStyle = isLoud ? 'rgba(42, 14, 6, 0.94)' : 'rgba(18, 12, 26, 0.90)';
    ctx.beginPath();
    ctx.moveTo(x - 5, by + bh); ctx.lineTo(x + 5, by + bh); ctx.lineTo(x, by + bh + 6);
    ctx.closePath();
    ctx.fill();
    ctx.strokeStyle = isLoud ? '#ffe159' : '#e6b84c';
    ctx.beginPath();
    ctx.moveTo(x - 5, by + bh); ctx.lineTo(x, by + bh + 6); ctx.lineTo(x + 5, by + bh);
    ctx.stroke();

    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillStyle = isLoud ? '#fff280' : '#fff4cf';
    ctx.fillText(text, x, by + Math.round(bh / 2) + 1);
    ctx.restore();
  }

  function drawDroppedFan(ctx, x, y, rot, alpha) {
    ctx.save();
    ctx.translate(Math.round(x), Math.round(y));
    ctx.rotate(rot);
    ctx.globalAlpha = clamp01(alpha);
    ctx.beginPath();
    ctx.moveTo(0, 0);
    ctx.arc(0, 0, 18, -Math.PI * 0.85, -Math.PI * 0.15);
    ctx.closePath();
    ctx.fillStyle = '#1f1b24';
    ctx.fill();
    ctx.lineWidth = 1.6;
    ctx.strokeStyle = '#ffd24c';
    ctx.stroke();
    ctx.strokeStyle = '#e5a928';
    ctx.lineWidth = 1;
    for (var i = 1; i <= 4; i++) {
      var a = -Math.PI * 0.85 + (i / 5) * (Math.PI * 0.70);
      ctx.beginPath(); ctx.moveTo(0, 0); ctx.lineTo(Math.cos(a) * 16, Math.sin(a) * 16); ctx.stroke();
    }
    ctx.fillStyle = '#ffe573';
    ctx.fillRect(-5, -12, 10, 3);
    ctx.restore();
  }

  // ============================================================================
  // 2. VẼ THẦN KÊ HOÀNG KIM TỪ SPRITE-SHEET `kim_ke_spirit_sheet.png` (2x2)
  //    + F0: Đại Kim Kê tung đôi cánh vàng khổng lồ gáy vang
  //    + F1 / F2: Kim Kê bay đập cánh mượt mà (phóng từ nhỏ -> to dần!)
  //    + F3: Đại Kim Kê lao bổ rực sáng hoàng kim
  // ============================================================================
  function drawRoosterSprite(ctx, frameIdx, cx, cy, sizePx, flipX, rotRad, alpha, goldenGlow) {
    if (!roosterLoaded || alpha <= 0.02 || sizePx <= 4) return;
    var col = frameIdx % 2;
    var row = Math.floor(frameIdx / 2);
    ctx.save();
    ctx.translate(Math.round(cx), Math.round(cy));
    if (rotRad) ctx.rotate(rotRad);

    // Quầng hào quang vàng kim rực rỡ phía sau Thần Kê
    if (goldenGlow !== false) {
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      var rG = sizePx * 0.62;
      var gr = ctx.createRadialGradient(0, 0, sizePx * 0.06, 0, 0, rG);
      gr.addColorStop(0, 'rgba(255, 250, 198, ' + (alpha * 0.62).toFixed(3) + ')');
      gr.addColorStop(0.48, 'rgba(255, 196, 36, ' + (alpha * 0.34).toFixed(3) + ')');
      gr.addColorStop(1, 'rgba(255, 140, 0, 0)');
      ctx.fillStyle = gr;
      ctx.beginPath();
      ctx.arc(0, 0, rG, 0, TWO_PI);
      ctx.fill();
      ctx.restore();
    }

    if (flipX) ctx.scale(-1, 1);
    ctx.globalAlpha = clamp01(alpha);
    ctx.imageSmoothingEnabled = false;
    var half = Math.round(sizePx / 2);
    ctx.drawImage(roosterImg, col * R_CELL, row * R_CELL, R_CELL, R_CELL, -half, -half, Math.round(sizePx), Math.round(sizePx));

    // Phủ thêm 1 lớp sáng vàng nhẹ (`lighter`) cho hiệu ứng linh thể điện quang chói lòa!
    ctx.globalCompositeOperation = 'lighter';
    ctx.globalAlpha = clamp01(alpha * 0.34);
    ctx.drawImage(roosterImg, col * R_CELL, row * R_CELL, R_CELL, R_CELL, -half, -half, Math.round(sizePx), Math.round(sizePx));
    ctx.restore();
  }

  // ============================================================================
  // 3. THANH MÁU BOSS 3 GIAI ĐOẠN TRÊN ĐỈNH MÀN HÌNH (100-70% · 70-30% · 30-0%)
  //    Giúp người chơi nhìn RÕ RÀNG 100% Boss đang ở giai đoạn nào & sắp chuyển pha!
  // ============================================================================
  function drawTopBossHpBar(ctx, NS, boss, nowMs) {
    if (!ctx || !ctx.canvas || !boss || boss.dead || boss.hpMax <= 0) return;
    var w = ctx.canvas.width;
    var hpPct = clamp01(boss.hp / boss.hpMax);
    var st = boss._hcb || {};
    var phase = (st.serverPhase || (hpPct <= 0.30 ? 3 : (hpPct <= 0.70 ? 2 : 1)));
    var invuln = st.invulnUntil && nowMs < st.invulnUntil;

    var barW = Math.min(440, Math.max(260, Math.round(w * 0.38)));
    var barH = 16;
    var bx = Math.round((w - barW) / 2);
    var by = 54;

    ctx.save();
    ctx.setTransform(1, 0, 0, 1, 0, 0);

    // Khung hộp tiên hiệp đen-vàng sang trọng
    ctx.fillStyle = phase === 3 ? 'rgba(32, 8, 42, 0.90)' : 'rgba(18, 12, 24, 0.86)';
    ctx.fillRect(bx - 12, by - 26, barW + 24, barH + 44);
    ctx.strokeStyle = phase === 3 ? '#ffeb6b' : (phase === 2 ? '#ffb833' : '#d8a642');
    ctx.lineWidth = phase === 3 ? 2.2 : 1.5;
    ctx.strokeRect(bx - 11.5, by - 25.5, barW + 23, barH + 43);

    // Tiêu đề Boss & Nhãn giai đoạn máu
    var font = (NS && NS.Pixel && NS.Pixel.MAP_FONT) || 'sans-serif';
    var phaseLabel = invuln
      ? '🛡️ ĐANG CHUYỂN GIAI ĐOẠN · MIỄN THƯƠNG!'
      : (phase === 3
          ? 'GIAI ĐOẠN 3/3 · CUỒNG NỘ (GÁY Ò Ó O)'
          : (phase === 2 ? 'GIAI ĐOẠN 2/3 · NGHIÊM TÚC (THIÊN ĐỈNH PHONG)' : 'GIAI ĐOẠN 1/3 · NGẠO MẠN (LÔI QUANG TRẢM)'));
    ctx.font = '700 12px ' + font;
    ctx.textAlign = 'left';
    ctx.fillStyle = '#ffe570';
    ctx.fillText('⚡ Tà Soái · Hoàng Cửu Bảo', bx, by - 9);

    ctx.font = '700 11px ' + font;
    ctx.textAlign = 'right';
    ctx.fillStyle = phase === 3 ? '#ff9944' : (phase === 2 ? '#ffd24c' : '#fff0b3');
    ctx.fillText(Math.ceil(hpPct * 100) + '%', bx + barW, by - 9);

    // Nền rãnh thanh máu
    ctx.fillStyle = '#240c10';
    ctx.fillRect(bx, by, barW, barH);

    // Thanh máu tô gradient theo 3 giai đoạn
    var fillW = Math.round(barW * hpPct);
    if (fillW > 0) {
      var g = ctx.createLinearGradient(bx, by, bx + barW, by);
      if (phase === 3) {
        g.addColorStop(0, '#ff3b1f');
        g.addColorStop(0.55, '#ff9818');
        g.addColorStop(1, '#fff078');
      } else if (phase === 2) {
        g.addColorStop(0, '#e66a18');
        g.addColorStop(0.6, '#ffbb28');
        g.addColorStop(1, '#fff29c');
      } else {
        g.addColorStop(0, '#d68c1c');
        g.addColorStop(0.65, '#f7c538');
        g.addColorStop(1, '#fff3a8');
      }
      ctx.fillStyle = invuln ? '#fff4b0' : g;
      ctx.fillRect(bx, by, fillW, barH);
    }

    // 2 Vạch mốc phân chia 3 giai đoạn máu (30% và 70%) cực rõ ràng!
    var m30 = bx + Math.round(barW * 0.30);
    var m70 = bx + Math.round(barW * 0.70);
    ctx.fillStyle = '#160908';
    ctx.fillRect(m30 - 1, by - 2, 3, barH + 4);
    ctx.fillRect(m70 - 1, by - 2, 3, barH + 4);
    ctx.fillStyle = '#fff5b8';
    ctx.fillRect(m30, by - 2, 1, barH + 4);
    ctx.fillRect(m70, by - 2, 1, barH + 4);

    // Viền ngoài thanh máu
    ctx.strokeStyle = '#ffd966';
    ctx.lineWidth = 1.2;
    ctx.strokeRect(bx + 0.5, by + 0.5, barW - 1, barH - 1);

    // Dòng trạng thái giai đoạn phía dưới thanh máu
    ctx.font = '700 10px ' + font;
    ctx.textAlign = 'center';
    ctx.fillStyle = invuln ? '#ffffff' : (phase === 3 ? '#ffdf6b' : '#f5d98e');
    ctx.fillText(phaseLabel + '   [Mốc pha: 70% · 30%]', bx + Math.round(barW / 2), by + barH + 12);

    ctx.restore();
  }

  // ============================================================================
  // VÒNG TRẬN DƯỚI CHÂN & HÀO QUANG SÉT VÀNG PHÂN NHÁNH
  // ============================================================================
  function drawThunderRuneCircle(ctx, cx, cy, nowSec, intensity, enraged) {
    ctx.save();
    var rx = 40 + intensity * 14 + (enraged ? 14 : 0);
    var ry = 15 + intensity * 6 + (enraged ? 6 : 0);
    var pulse = 0.70 + 0.30 * Math.sin(nowSec * (enraged ? 8.5 : 5.2));

    ctx.fillStyle = enraged ? 'rgba(26, 6, 38, 0.68)' : 'rgba(12, 8, 22, 0.50)';
    ctx.beginPath();
    ctx.ellipse(cx, cy + 2, rx * 0.92, ry * 0.92, 0, 0, TWO_PI);
    ctx.fill();

    var grad = ctx.createRadialGradient(cx, cy, 3, cx, cy, rx * 1.35);
    grad.addColorStop(0, 'rgba(255, 242, 148, ' + ((0.24 + intensity * 0.30 + (enraged ? 0.18 : 0)) * pulse).toFixed(3) + ')');
    grad.addColorStop(0.55, 'rgba(255, 178, 24, ' + ((0.14 + intensity * 0.20 + (enraged ? 0.12 : 0)) * pulse).toFixed(3) + ')');
    grad.addColorStop(1, 'rgba(255, 130, 0, 0)');
    ctx.fillStyle = grad;
    ctx.beginPath();
    ctx.ellipse(cx, cy, rx * 1.35, ry * 1.35, 0, 0, TWO_PI);
    ctx.fill();

    ctx.strokeStyle = 'rgba(255, 226, 92, ' + ((0.52 + intensity * 0.38) * pulse).toFixed(3) + ')';
    ctx.lineWidth = enraged ? 2.4 : 1.7;
    ctx.setLineDash([7, 4]);
    ctx.lineDashOffset = -nowSec * (enraged ? 48 : 26);
    ctx.beginPath();
    ctx.ellipse(cx, cy, rx, ry, 0, 0, TWO_PI);
    ctx.stroke();

    ctx.strokeStyle = 'rgba(255, 252, 214, ' + ((0.38 + intensity * 0.36) * pulse).toFixed(3) + ')';
    ctx.lineWidth = 1.2;
    ctx.setLineDash([4, 5]);
    ctx.lineDashOffset = nowSec * (enraged ? 34 : 18);
    ctx.beginPath();
    ctx.ellipse(cx, cy, rx * 0.68, ry * 0.68, 0, 0, TWO_PI);
    ctx.stroke();
    ctx.setLineDash([]);
    ctx.restore();
  }

  function drawLightningAura(ctx, cx, cy, nowSec, intensity, enraged) {
    var step = Math.floor(nowSec * (enraged ? 15 : 11));
    var boltCount = enraged ? 5 : (intensity > 0.45 ? 4 : 2);
    for (var i = 0; i < boltCount; i++) {
      var seed = step * 19 + i * 57;
      if (!enraged && intensity <= 0.25 && hash01(seed + 7) < 0.38) continue;
      var ang1 = hash01(seed + 1) * TWO_PI;
      var ang2 = ang1 + (hash01(seed + 2) - 0.5) * 1.9;
      var r1 = 18 + hash01(seed + 3) * (20 + intensity * 22 + (enraged ? 14 : 0));
      var r2 = 34 + hash01(seed + 4) * (28 + intensity * 30 + (enraged ? 18 : 0));
      var yBase = cy - 48 + (hash01(seed + 5) - 0.5) * 60;
      drawJaggedBolt(
        ctx,
        cx + Math.cos(ang1) * r1, yBase + Math.sin(ang1) * (r1 * 0.5),
        cx + Math.cos(ang2) * r2, yBase - 16 + Math.sin(ang2) * (r2 * 0.5),
        seed, 10 + intensity * 8, 1.3 + intensity * 0.7, 0.80 + intensity * 0.18,
        (enraged || intensity > 0.5) ? 2 : 1
      );
    }

    ctx.save();
    var sparkN = enraged ? 16 : (intensity > 0.35 ? 11 : 6);
    for (var s = 0; s < sparkN; s++) {
      var p = (nowSec * (0.7 + hash01(s * 9.1) * 0.6) + hash01(s * 3.7)) % 1;
      var sx = cx + (hash01(s * 13.3) - 0.5) * (76 + intensity * 34 + (enraged ? 24 : 0)) + Math.sin(nowSec * 5 + s) * 5;
      var sy = cy - 8 - p * (104 + intensity * 28 + (enraged ? 22 : 0));
      var a = Math.sin(p * Math.PI) * (0.80 + intensity * 0.20);
      ctx.fillStyle = s % 2 === 0
        ? 'rgba(255, 252, 206, ' + a.toFixed(3) + ')'
        : 'rgba(255, 198, 42, ' + a.toFixed(3) + ')';
      var sz = s % 3 === 0 ? 3 : 2;
      ctx.fillRect(Math.round(sx), Math.round(sy), sz, sz);
    }
    ctx.restore();
  }

  // ============================================================================
  // 4. NHẬN GÓI SKILL TỪ SERVER (`MobBossVFX.onSkill`)
  // ============================================================================
  function setBossSay(boss, text, durMs, isLoud) {
    if (!boss || !text) return;
    var st = boss._hcb || (boss._hcb = { lx: boss.x, ly: boss.y, moveT: 0, dir: -1 });
    st.sayText = text;
    st.sayUntil = nowPerf() + (durMs || 2600);
    st.sayLoud = !!isLoud;
  }

  function triggerGlint(boss, durMs) {
    if (!boss) return;
    var st = boss._hcb || (boss._hcb = { lx: boss.x, ly: boss.y, moveT: 0, dir: -1 });
    st.glintUntil = nowPerf() + (durMs || 520);
  }

  function handleHoangCuuBaoSkill(NS, pkt) {
    if (!pkt) return;
    var sk = String(pkt.sk || '').toLowerCase();
    var mk = String(pkt.mk || '').toLowerCase();
    var bossId = pkt.id || 'll_ta_soai';
    var boss = findBossById(NS, bossId);
    var bx = (pkt.x != null ? pkt.x : (boss ? boss.x : 0));
    var by = (pkt.y != null ? pkt.y : (boss ? boss.y : 0));
    var tx = (pkt.tx != null ? pkt.tx : bx);
    var ty = (pkt.ty != null ? pkt.ty : by);
    var angRad = (pkt.ang != null) ? (pkt.ang / 1000) : Math.atan2(ty - by, tx - bx);
    var enraged = !!pkt.enraged || pkt.phase === 3;
    var now = nowPerf();

    if (boss) {
      var st = boss._hcb || (boss._hcb = { lx: boss.x, ly: boss.y, moveT: 0, dir: -1 });
      if (Math.abs(tx - bx) > 4) st.dir = (tx >= bx) ? 1 : -1;
      else if (Math.cos(angRad) !== 0) st.dir = Math.cos(angRad) >= 0 ? 1 : -1;
      if (pkt.phase) st.serverPhase = Math.max(st.serverPhase || 1, pkt.phase);
      if (enraged) st.enraged = true;
    }

    // CHUYỂN PHA 2 (70% HP): Bắt đầu nghiêm túc!
    if (sk.indexOf('phase2') >= 0 || mk === 'hcb_phase2') {
      if (boss && boss._hcb) {
        boss._hcb.serverPhase = 2;
        boss._hcb.invulnUntil = now + 1600;
      }
      activeSkills[bossId] = { kind: 'phase2', startedAt: now, until: now + 1550, enraged: false };
      setBossSay(boss, 'Khá lắm... đến lúc ta phải nghiêm túc rồi!', 2600, true);
      triggerGlint(boss, 950);
      addShake(10, 0.50);
      triggerScreenFlash(0.45, 340);
      pushCustomFx(NS, { kind: 'hcb_phase2', x: bx, y: by, r: pkt.r || 155, life: 1.65 });
      playSfx(NS, 'boss_nova', bx, by, 0.90);
      return;
    }

    // CHUYỂN PHA 3 (30% HP): CUỒNG NỘ!
    if (sk.indexOf('cuong_no') >= 0 || mk === 'hcb_enrage') {
      if (boss && boss._hcb) {
        boss._hcb.serverPhase = 3;
        boss._hcb.enraged = true;
        boss._hcb.invulnUntil = now + 2050;
      }
      skyState.enrageActive = true;
      skyState.stormUntil = Math.max(skyState.stormUntil, now + 5000);
      activeSkills[bossId] = { kind: 'enrage', startedAt: now, until: now + 2050, enraged: true };
      setBossSay(boss, 'Được lắm... hãy chứng kiến Thần Kê Cuồng Nộ!', 2800, true);
      triggerGlint(boss, 1000);
      pushCustomFx(NS, { kind: 'hcb_enrage', x: bx, y: by, r: pkt.r || 190, life: 2.15, shook: false });
      playSfx(NS, 'boss_ultimate', bx, by, 0.96);
      return;
    }

    // KỸ NĂNG 1: LÔI QUANG TRẢM
    if (sk.indexOf('loi_quang') >= 0 || mk === 'hcb_loi_quang' || mk === 'sweep_breath') {
      var windSec = Math.max(0.45, (pkt.w || 660) / 1000);
      var totalSec = windSec + (enraged ? 1.15 : 0.78);
      activeSkills[bossId] = { kind: 'loi_quang', startedAt: now, windMs: windSec * 1000, until: now + totalSec * 1000, enraged: enraged };
      setBossSay(boss, enraged ? 'Lôi Quang Song Trảm!' : 'Lôi Quang Trảm!', 1400, false);
      pushCustomFx(NS, {
        kind: 'hcb_loi_quang', x: bx, y: by, tx: tx, ty: ty, ang: angRad,
        r: pkt.r || 245, wind: windSec, enraged: enraged, life: totalSec, fired1: false, fired2: false
      });
      return;
    }

    // KỸ NĂNG 2: THIÊN ĐỈNH PHONG
    if (sk.indexOf('thien_dinh') >= 0 || mk === 'hcb_thien_dinh' || mk === 'converging_orbit') {
      var w2 = Math.max(0.80, (pkt.w || 1050) / 1000);
      var total2 = w2 + 1.85;
      skyState.stormUntil = Math.max(skyState.stormUntil, now + total2 * 1000);
      activeSkills[bossId] = { kind: 'thien_dinh', startedAt: now, windMs: w2 * 1000, until: now + total2 * 1000, enraged: enraged };
      setBossSay(boss, enraged ? 'Thiên Đỉnh Phong · Cửu Thiên Kiếp!' : 'Để xem các ngươi đỡ nổi thiên kiếp không!', 2200, true);
      var pts = [];
      if (Array.isArray(pkt.pts) && pkt.pts.length) {
        for (var i = 0; i < pkt.pts.length; i++) pts.push({ x: pkt.pts[i].x, y: pkt.pts[i].y, wave: pkt.pts[i].wave || 1 });
      } else {
        for (var p = 0; p < 6; p++) {
          var a = (p / 6) * TWO_PI + 0.35;
          var rad = p < 3 ? 112 : 68;
          pts.push({ x: tx + Math.cos(a) * rad, y: ty + Math.sin(a) * rad * 0.56, wave: p < 3 ? 1 : 2 });
        }
        pts.push({ x: tx, y: ty, wave: 3 });
      }
      var rocks = [];
      for (var rk = 0; rk < 32; rk++) {
        var ra = (rk / 32) * TWO_PI + Math.random() * 0.2;
        rocks.push({ vx: Math.cos(ra) * (40 + Math.random() * 110), vy: -45 - Math.random() * 90, sz: 3 + (rk % 3) });
      }
      pushCustomFx(NS, {
        kind: 'hcb_thien_dinh', x: bx, y: by, tx: tx, ty: ty, r: pkt.r || 152, wind: w2,
        pts: pts, rocks: rocks, enraged: enraged, life: total2, w1Done: false, w2Done: false, w3Done: false
      });
      return;
    }

    // KỸ NĂNG 3: GÁY Ò Ó O — ĐẠI KIM KÊ TUNG CÁNH -> NGŨ KIM KÊ NHỎ BAY RA TO DẦN 360°!
    if (sk.indexOf('gay_ooo') >= 0 || mk === 'hcb_ngu_kim_ke' || mk === 'ring_blast') {
      var total3 = enraged ? 7.10 : 6.65;
      activeSkills[bossId] = { kind: 'gay_ooo', startedAt: now, until: now + total3 * 1000, enraged: enraged };
      setBossSay(boss, 'Hừm... nghe cho rõ đây!', 950, false);
      pushCustomFx(NS, {
        kind: 'hcb_ngu_kim_ke', bossId: bossId, x: bx, y: by, tx: tx, ty: ty,
        r: pkt.r || 235, enraged: enraged, life: total3,
        s2Done: false, s4aDone: false, s4bDone: false, s5Done: false, s6Done: false, s6ExtraDone: false, outroDone: false
      });
      return;
    }

    // KỸ NĂNG PHỤ: BIẾN MẤT
    if (sk.indexOf('bien_mat') >= 0 || mk === 'hcb_bien_mat' || mk === 'blink_ambush') {
      var wB = Math.max(0.55, (pkt.w || 780) / 1000);
      var dx = pkt.dx != null ? pkt.dx : tx;
      var dy = pkt.dy != null ? pkt.dy : ty;
      activeSkills[bossId] = { kind: 'bien_mat', startedAt: now, windMs: wB * 1000, until: now + (wB + 0.65) * 1000, enraged: enraged };
      var feathers = [];
      for (var fi = 0; fi < 26; fi++) {
        var fa = (fi / 26) * TWO_PI + (Math.random() - 0.5) * 0.3;
        feathers.push({
          vx: Math.cos(fa) * (32 + Math.random() * 78),
          vy: Math.sin(fa) * (20 + Math.random() * 44) - 25 - Math.random() * 35,
          rot: Math.random() * TWO_PI, vrot: (Math.random() - 0.5) * 8, len: 7 + (fi % 4) * 2
        });
      }
      pushCustomFx(NS, {
        kind: 'hcb_bien_mat', x: bx, y: by, tx: tx, ty: ty, dx: dx, dy: dy,
        dir: (boss && boss._hcb && boss._hcb.dir) || -1, wind: wB, feathers: feathers, life: wB + 0.72, struck: false
      });
      playSfx(NS, 'boss_pounce', bx, by, 0.72);
    }
  }

  function spawnDeathAnimation(NS, mob) {
    if (!mob) return;
    var key = mob.id || 'll_ta_soai';
    var now = nowPerf();
    if (deathSpawnedAt[key] && now - deathSpawnedAt[key] < 3500) return;
    deathSpawnedAt[key] = now;
    skyState.enrageActive = false;

    var dir = (mob._hcb && mob._hcb.dir) ? mob._hcb.dir : (mob.dir >= 0 ? 1 : -1);
    var motes = [];
    for (var i = 0; i < 48; i++) {
      motes.push({
        ox: (Math.random() - 0.5) * 58, oy: -10 - Math.random() * 88,
        vx: (Math.random() - 0.5) * 46, vy: -28 - Math.random() * 78,
        sz: (i % 4 === 0) ? 4 : (i % 2 === 0 ? 3 : 2), delay: Math.random() * 0.42
      });
    }
    pushCustomFx(NS, { kind: 'hcb_death', x: mob.x, y: mob.y, dir: dir, motes: motes, life: 2.10 });
    addShake(9, 0.45);
    playSfx(NS, 'boss_ultimate', mob.x, mob.y, 0.95);
  }

  // ============================================================================
  // 5. MỞ LỒNG 3 GIÂY (BÍ CẢNH LÃM LÀNG)
  // ============================================================================
  function getPropCenter(prop) {
    if (!prop) return { x: 0, y: 0 };
    if (prop.x != null && prop.y != null) return { x: prop.x, y: prop.y };
    return { x: (prop.tx || 0) * 32 + 16, y: (prop.ty || 0) * 32 + 16 };
  }
  function getLocalPlayer(NS) {
    return (NS && NS.SceneWorld && NS.SceneWorld.player) || (NS && NS.Game && NS.Game.player) || null;
  }
  function cancelCageChannel(NS, reason) {
    if (cageTickTimer) { clearInterval(cageTickTimer); cageTickTimer = null; }
    if (!activeCageChannel) return;
    if (activeCageChannel.fx) activeCageChannel.fx.life = 0;
    activeCageChannel = null;
    if (reason) showCaption(NS, reason);
  }
  function startCageChannel(NS, prop, durationMs, cx, cy) {
    cancelCageChannel(NS, null);
    var pl = getLocalPlayer(NS);
    var pos = { x: cx || getPropCenter(prop).x, y: cy || getPropCenter(prop).y };
    var startMs = nowPerf();
    var dur = Math.max(2000, Number(durationMs) || 3000);
    var fxObj = {
      kind: 'll_cage_channel', propId: prop.id, x: pos.x, y: pos.y,
      startMs: startMs, durMs: dur, startPx: pl ? pl.x : pos.x, startPy: pl ? pl.y : pos.y, life: (dur / 1000) + 1.0
    };
    pushCustomFx(NS, fxObj);
    activeCageChannel = {
      propId: prop.id, x: pos.x, y: pos.y, startMs: startMs, durMs: dur,
      startPx: pl ? pl.x : pos.x, startPy: pl ? pl.y : pos.y, fx: fxObj, finishing: false
    };
    cageTickTimer = setInterval(function () {
      if (!activeCageChannel) { clearInterval(cageTickTimer); cageTickTimer = null; return; }
      tickCageChannel(NS);
    }, 80);
    showCaption(NS, 'Đang phá phong ấn lồng (3 giây) — giữ nguyên vị trí!');
    playSfx(NS, 'boss_nova', pos.x, pos.y, 0.55);
  }
  function spawnCageBreakFx(NS, x, y) {
    var shards = [];
    for (var i = 0; i < 28; i++) {
      var a = (i / 28) * TWO_PI + (Math.random() - 0.5) * 0.2;
      var sp = 42 + Math.random() * 115;
      shards.push({ vx: Math.cos(a) * sp, vy: Math.sin(a) * sp * 0.6 - 30 - Math.random() * 55, sz: i % 3 === 0 ? 4 : 3, purple: i % 3 === 0 });
    }
    pushCustomFx(NS, { kind: 'll_cage_break', x: x, y: y, shards: shards, life: 1.05 });
    playSfx(NS, 'boss_bao_kich', x, y, 0.82);
  }
  function tickCageChannel(NS) {
    if (!activeCageChannel) return;
    var ch = activeCageChannel;
    var pl = getLocalPlayer(NS);
    if (!pl || pl.dead || pl.downed) { cancelCageChannel(NS, 'Đã gục — hủy mở lồng!'); return; }
    if (Math.hypot(pl.x - ch.startPx, pl.y - ch.startPy) > 82 || Math.hypot(pl.x - ch.x, pl.y - ch.y) > 195) {
      cancelCageChannel(NS, 'Đã di chuyển — hủy mở lồng phong ấn!');
      return;
    }
    if (nowPerf() - ch.startMs >= ch.durMs && !ch.finishing) {
      ch.finishing = true;
      if (cageTickTimer) { clearInterval(cageTickTimer); cageTickTimer = null; }
      var pid = ch.propId, fxX = ch.x, fxY = ch.y;
      if (ch.fx) ch.fx.life = 0;
      activeCageChannel = null;
      if (NS && NS.Gateway && typeof NS.Gateway.cmd === 'function') {
        NS.Gateway.cmd('lamlang.moLao', { propId: pid }, function (ack) {
          if (ack && ack.ok) { spawnCageBreakFx(NS, fxX, fxY); if (ack.toast) showCaption(NS, ack.toast); }
          else if (ack && ack.why) showCaption(NS, ack.why);
        });
      }
    }
  }

  // ============================================================================
  // 6. VẼ TOÀN BỘ CUSTOM VFX (CHUYỂN PHA + 4 SKILL + NGŨ KIM KÊ + DEATH + LỒNG)
  // ============================================================================
  function drawBattleAtmosphere(ctx, nowMs) {
    if (!ctx || !ctx.canvas) return;
    var w = ctx.canvas.width, h = ctx.canvas.height;
    var storming = nowMs < skyState.stormUntil;
    if (storming || skyState.enrageActive) {
      ctx.save();
      ctx.setTransform(1, 0, 0, 1, 0, 0);
      var g = ctx.createRadialGradient(w * 0.5, h * 0.5, Math.min(w, h) * 0.25, w * 0.5, h * 0.5, Math.max(w, h) * 0.72);
      g.addColorStop(0, storming ? 'rgba(26, 8, 44, 0.14)' : 'rgba(22, 6, 36, 0.05)');
      g.addColorStop(1, storming ? 'rgba(22, 6, 40, 0.52)' : 'rgba(42, 12, 54, 0.34)');
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, w, h);
      if (storming) {
        var cg = ctx.createLinearGradient(0, 0, 0, Math.round(h * 0.28));
        cg.addColorStop(0, 'rgba(18, 4, 34, 0.72)');
        cg.addColorStop(0.6, 'rgba(42, 12, 68, 0.32)');
        cg.addColorStop(1, 'rgba(42, 12, 68, 0)');
        ctx.fillStyle = cg;
        ctx.fillRect(0, 0, w, Math.round(h * 0.28));
      }
      ctx.restore();
    }
    if (nowMs < skyState.flashUntil && skyState.flashAlpha > 0.01) {
      var fa = skyState.flashAlpha * clamp01((skyState.flashUntil - nowMs) / skyState.flashDur);
      ctx.save();
      ctx.setTransform(1, 0, 0, 1, 0, 0);
      ctx.fillStyle = 'rgba(255, 242, 168, ' + fa.toFixed(3) + ')';
      ctx.fillRect(0, 0, w, h);
      ctx.restore();
    }
  }

  function drawCustomFx(NS, ctx, fx, camX, camY, layer) {
    var elapsed = fx.max - fx.life;
    var t = fx.max > 0 ? clamp01(elapsed / fx.max) : 1;
    var nowMs = nowPerf();
    var nowSec = nowMs / 1000;
    var sx = Math.round(fx.x - camX);
    var sy = Math.round(fx.y - camY);

    if (layer === 'front') applyCanvasShake(ctx);

    // 0. Đánh thường — vệt quạt lôi bán nguyệt vàng
    if (fx.kind === 'hcb_basic_slash') {
      if (layer !== 'front') return true;
      var fade0 = 1 - t;
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      ctx.translate(sx, sy - 42);
      if (fx.dir > 0) ctx.scale(-1, 1);
      ctx.strokeStyle = 'rgba(255, 198, 42, ' + (0.72 * fade0).toFixed(3) + ')';
      ctx.lineWidth = 10 * fade0 + 2;
      ctx.lineCap = 'round';
      ctx.beginPath();
      ctx.arc(-14, 0, 42 + t * 18, Math.PI * 0.65, Math.PI * 1.45);
      ctx.stroke();
      ctx.strokeStyle = 'rgba(255, 254, 224, ' + (0.95 * fade0).toFixed(3) + ')';
      ctx.lineWidth = 3.5 * fade0 + 1;
      ctx.beginPath();
      ctx.arc(-14, 0, 44 + t * 18, Math.PI * 0.72, Math.PI * 1.38);
      ctx.stroke();
      ctx.restore();
      return true;
    }

    // A0. CHUYỂN GIAI ĐOẠN 2 (70% HP) — Lôi Đình Nghiêm Túc!
    if (fx.kind === 'hcb_phase2') {
      var fP2 = 1 - t;
      if (layer === 'back') {
        ctx.save();
        var pr2 = 34 + t * (fx.r || 155);
        ctx.strokeStyle = 'rgba(255, 224, 82, ' + (0.92 * fP2).toFixed(3) + ')';
        ctx.lineWidth = 5 * fP2 + 1.5;
        ctx.beginPath();
        ctx.ellipse(sx, sy, pr2, pr2 * 0.54, 0, 0, TWO_PI);
        ctx.stroke();
        ctx.restore();
        return true;
      }
      if (layer === 'front') {
        var stepP2 = Math.floor(nowSec * 16);
        drawFloatingCharredRocks(ctx, sx, sy, 82, nowSec, fP2, 8);
        for (var b2 = 0; b2 < 6; b2++) {
          var a2 = (b2 / 6) * TWO_PI + t * 0.8;
          var rx2 = sx + Math.cos(a2) * 95;
          var ry2 = sy + Math.sin(a2) * 52;
          drawJaggedBolt(ctx, rx2, ry2 - 220, rx2, ry2, stepP2 * 19 + b2 * 37, 16, 2.2, fP2, 2);
        }
        if (NS.Pixel) {
          NS.Pixel.text(ctx, sx, sy - 160, '⚡ GIAI ĐOẠN 2 · LÔI ĐÌNH NGHIÊM TÚC (70% HP) ⚡', '#ffe868', '#2a0e03', '700 14px ' + NS.Pixel.MAP_FONT, 'center');
        }
      }
      return true;
    }

    // A. CHUYỂN GIAI ĐOẠN 3 (30% HP) — CUỒNG NỘ (Sét trời phân nhánh + Đại Kim Kê tung cánh!)
    if (fx.kind === 'hcb_enrage') {
      if (layer === 'back') {
        ctx.save();
        var pr = 40 + t * (fx.r || 190);
        ctx.strokeStyle = 'rgba(255, 214, 68, ' + ((1 - t) * 0.92).toFixed(3) + ')';
        ctx.lineWidth = 5 * (1 - t) + 1.5;
        ctx.beginPath();
        ctx.ellipse(sx, sy, pr, pr * 0.52, 0, 0, TWO_PI);
        ctx.stroke();
        ctx.restore();
        return true;
      }
      if (layer === 'front') {
        drawBattleAtmosphere(ctx, nowMs);
        drawFloatingCharredRocks(ctx, sx, sy, 115, nowSec, Math.min(1, t * 2) * (1 - t * 0.35), 12);
        // Đại Kim Kê tung cánh khổng lồ (Sprite F0) hiện phía sau Hoàng Cửu Bảo!
        var spSize = lerp(120, 260, clamp01(t * 1.4));
        var spAlpha = t < 0.78 ? Math.min(0.95, t * 2.4) : clamp01(1 - (t - 0.78) / 0.22) * 0.95;
        drawRoosterSprite(ctx, 0, sx, sy - 102, spSize, false, 0, spAlpha, true);

        if (elapsed >= 0.85 && elapsed <= 1.85) {
          if (!fx.shook) { fx.shook = true; addShake(15, 0.68); triggerScreenFlash(0.65, 420); }
          var bt = clamp01(1 - (elapsed - 0.85) / 1.0);
          var bw = Math.round(52 * bt + 10);
          var g = ctx.createLinearGradient(sx - bw, sy, sx + bw, sy);
          g.addColorStop(0, 'rgba(255, 180, 20, 0)');
          g.addColorStop(0.3, 'rgba(255, 206, 54, ' + (0.75 * bt).toFixed(3) + ')');
          g.addColorStop(0.5, 'rgba(255, 255, 232, ' + bt.toFixed(3) + ')');
          g.addColorStop(0.7, 'rgba(255, 206, 54, ' + (0.75 * bt).toFixed(3) + ')');
          g.addColorStop(1, 'rgba(255, 180, 20, 0)');
          ctx.fillStyle = g;
          ctx.fillRect(sx - bw, sy - 420, bw * 2, 430);
          drawJaggedBolt(ctx, sx, sy - 410, sx, sy, Math.floor(nowSec * 18) * 19, 28, 3.8, bt, 3);
        }
        if (NS.Pixel) {
          NS.Pixel.text(ctx, sx, sy - 178, '🔥 GIAI ĐOẠN 3 · TÀ SOÁI CUỒNG NỘ (30% HP) 🔥', '#fff078', '#2a0836', '700 15px ' + NS.Pixel.MAP_FONT, 'center');
        }
      }
      return true;
    }

    // B. KỸ NĂNG 1: LÔI QUANG TRẢM
    if (fx.kind === 'hcb_loi_quang') {
      var wind = fx.wind || 0.66;
      var ang = fx.ang || 0;
      var distR = fx.r || 245;
      var dirX = Math.cos(ang), dirY = Math.sin(ang) * 0.56;

      if (elapsed < wind) {
        var wp = clamp01(elapsed / wind);
        if (layer === 'back') {
          ctx.save();
          ctx.strokeStyle = 'rgba(255, 220, 82, ' + (0.35 + 0.5 * wp).toFixed(3) + ')';
          ctx.lineWidth = 4 + wp * 14;
          ctx.beginPath(); ctx.moveTo(sx, sy - 10); ctx.lineTo(sx + dirX * distR, sy - 10 + dirY * distR); ctx.stroke();
          ctx.strokeStyle = 'rgba(255, 250, 210, ' + (0.75 * wp).toFixed(3) + ')';
          ctx.lineWidth = 2; ctx.setLineDash([10, 6]); ctx.lineDashOffset = -nowSec * 65;
          ctx.beginPath(); ctx.moveTo(sx, sy - 10); ctx.lineTo(sx + dirX * distR, sy - 10 + dirY * distR); ctx.stroke();
          ctx.setLineDash([]);
          ctx.restore();
        } else if (layer === 'front') {
          drawJaggedBolt(ctx, sx - 18, sy - 60, sx + 18, sy - 26, Math.floor(nowSec * 20) * 17, 9, 2.2, 0.95, 2);
          if (NS.Pixel) NS.Pixel.text(ctx, sx, sy - 150, fx.enraged ? '⚡ LÔI QUANG SONG TRẢM ⚡' : '⚡ LÔI QUANG TRẢM ⚡', '#ffe870', '#281003', '700 13px ' + NS.Pixel.MAP_FONT, 'center');
        }
        return true;
      }

      if (layer !== 'front') return true;
      var waves = fx.enraged ? [0, 0.42] : [0];
      for (var wi = 0; wi < waves.length; wi++) {
        var stE = elapsed - wind - waves[wi];
        if (stE < 0 || stE > 0.72) continue;
        if (wi === 0 && !fx.fired1) { fx.fired1 = true; addShake(6, 0.25); playSfx(NS, 'boss_bao_kich', fx.x, fx.y, 0.88); }
        if (wi === 1 && !fx.fired2) { fx.fired2 = true; addShake(7, 0.28); playSfx(NS, 'boss_bao_kich', fx.x, fx.y, 0.92, 1.08); }

        var flyP = clamp01(stE / 0.26);
        var bxP = sx + dirX * (distR * flyP), byP = sy - 30 + dirY * (distR * flyP);
        if (stE < 0.34) {
          ctx.save();
          ctx.globalCompositeOperation = 'lighter';
          ctx.translate(bxP, byP);
          ctx.rotate(Math.atan2(dirY, dirX));
          var tg = ctx.createLinearGradient(-76, 0, 14, 0);
          tg.addColorStop(0, 'rgba(255, 185, 20, 0)');
          tg.addColorStop(1, 'rgba(255, 242, 160, 0.80)');
          ctx.fillStyle = tg;
          ctx.beginPath(); ctx.moveTo(14, -48); ctx.lineTo(-78, -18); ctx.lineTo(-78, 18); ctx.lineTo(14, 48); ctx.closePath(); ctx.fill();
          ctx.strokeStyle = 'rgba(255, 194, 30, 0.95)'; ctx.lineWidth = 18; ctx.lineCap = 'round';
          ctx.beginPath(); ctx.arc(-18, 0, 56, -0.95, 0.95); ctx.stroke();
          ctx.strokeStyle = '#fffef0'; ctx.lineWidth = 7;
          ctx.beginPath(); ctx.arc(-14, 0, 56, -0.88, 0.88); ctx.stroke();
          ctx.restore();
        }
        if (stE >= 0.22) {
          var exP = clamp01((stE - 0.22) / 0.50), exF = 1 - exP;
          var endX = sx + dirX * distR, endY = sy - 20 + dirY * distR;
          var step1 = Math.floor(nowSec * 20) + wi * 31;
          for (var sb = 0; sb < 10; sb++) {
            var ba = (sb / 10) * TWO_PI + exP * 0.6;
            var bl = (32 + (sb % 3) * 18) * (0.4 + exP * 0.9);
            drawJaggedBolt(ctx, endX, endY, endX + Math.cos(ba) * bl, endY + Math.sin(ba) * bl * 0.62, step1 * 17 + sb * 41, 12, 1.8, exF, 2);
          }
          ctx.save();
          ctx.strokeStyle = 'rgba(255, 234, 120, ' + (0.85 * exF).toFixed(3) + ')';
          ctx.lineWidth = 3 * exF + 1;
          ctx.beginPath(); ctx.ellipse(endX, endY + 12, 22 + exP * 68, (22 + exP * 68) * 0.52, 0, 0, TWO_PI); ctx.stroke();
          ctx.restore();
        }
      }
      return true;
    }

    // C. KỸ NĂNG 2: THIÊN ĐỈNH PHONG
    if (fx.kind === 'hcb_thien_dinh') {
      var w2 = fx.wind || 1.05;
      var tcx = Math.round(fx.tx - camX), tcy = Math.round(fx.ty - camY);
      var bigR = fx.r || 152;
      var pts = fx.pts || [{ x: fx.tx, y: fx.ty, wave: 3 }];

      if (layer === 'back') {
        var fFade = t < 0.82 ? Math.min(1, elapsed / 0.35) : clamp01(1 - (t - 0.82) / 0.18);
        ctx.save();
        var g2 = ctx.createRadialGradient(tcx, tcy, 8, tcx, tcy, bigR * 1.15);
        g2.addColorStop(0, 'rgba(255, 212, 68, ' + (0.28 * fFade).toFixed(3) + ')');
        g2.addColorStop(0.65, 'rgba(138, 48, 224, ' + (0.24 * fFade).toFixed(3) + ')');
        g2.addColorStop(1, 'rgba(42, 8, 68, 0)');
        ctx.fillStyle = g2;
        ctx.beginPath(); ctx.ellipse(tcx, tcy, bigR * 1.15, bigR * 0.62, 0, 0, TWO_PI); ctx.fill();
        ctx.strokeStyle = 'rgba(255, 224, 96, ' + (0.85 * fFade).toFixed(3) + ')';
        ctx.lineWidth = 2.6; ctx.setLineDash([12, 6]); ctx.lineDashOffset = -nowSec * 42;
        ctx.beginPath(); ctx.ellipse(tcx, tcy, bigR, bigR * 0.54, 0, 0, TWO_PI); ctx.stroke();
        ctx.setLineDash([]);

        for (var ci = 0; ci < pts.length; ci++) {
          var pt = pts[ci];
          var hitTime = pt.wave === 1 ? w2 : (pt.wave === 2 ? w2 + 0.48 : w2 + 1.02);
          if (elapsed < hitTime) continue;
          var crFade = clamp01(1 - (elapsed - hitTime) / 1.15);
          if (crFade <= 0.02) continue;
          var pxC = Math.round(pt.x - camX), pyC = Math.round(pt.y - camY);
          var crRad = pt.wave === 3 ? 64 : 34;
          ctx.strokeStyle = 'rgba(26, 12, 6, ' + (0.85 * crFade).toFixed(3) + ')';
          ctx.lineWidth = pt.wave === 3 ? 3.5 : 2;
          for (var sp = 0; sp < 6; sp++) {
            var ca = (sp / 6) * TWO_PI + ci * 0.5;
            ctx.beginPath(); ctx.moveTo(pxC, pyC);
            ctx.lineTo(pxC + Math.cos(ca) * crRad * 0.55, pyC + Math.sin(ca) * crRad * 0.3);
            ctx.lineTo(pxC + Math.cos(ca + 0.25) * crRad, pyC + Math.sin(ca + 0.25) * crRad * 0.52);
            ctx.stroke();
          }
          ctx.strokeStyle = 'rgba(255, 206, 64, ' + (0.78 * crFade).toFixed(3) + ')';
          ctx.lineWidth = 1.2;
          ctx.beginPath(); ctx.ellipse(pxC, pyC, crRad * 0.6, crRad * 0.32, 0, 0, TWO_PI); ctx.stroke();
        }
        ctx.restore();
        return true;
      }

      if (layer === 'front') {
        drawBattleAtmosphere(ctx, nowMs);
        drawFloatingCharredRocks(ctx, tcx, tcy, bigR * 0.85, nowSec, t < 0.85 ? 0.9 : (1 - t) * 5, 10);
        var step2 = Math.floor(nowSec * 18);
        if (elapsed >= w2 && !fx.w1Done) { fx.w1Done = true; addShake(7, 0.30); playSfx(NS, 'boss_bao_kich', fx.tx, fx.ty, 0.85); }
        if (elapsed >= w2 + 0.48 && !fx.w2Done) { fx.w2Done = true; addShake(8, 0.32); playSfx(NS, 'boss_bao_kich', fx.tx, fx.ty, 0.88, 1.06); }
        if (elapsed >= w2 + 1.02 && !fx.w3Done) {
          fx.w3Done = true; addShake(15, 0.60); triggerScreenFlash(0.58, 360); playSfx(NS, 'boss_ultimate', fx.tx, fx.ty, 0.96);
        }

        for (var pi = 0; pi < pts.length; pi++) {
          var pObj = pts[pi];
          var px = Math.round(pObj.x - camX), py = Math.round(pObj.y - camY);
          var hitAt = pObj.wave === 1 ? w2 : (pObj.wave === 2 ? w2 + 0.48 : w2 + 1.02);
          if (elapsed < hitAt && elapsed >= hitAt - 0.72) {
            var pre = clamp01((elapsed - (hitAt - 0.72)) / 0.72);
            ctx.fillStyle = 'rgba(255, 224, 96, ' + (0.14 + 0.25 * pre).toFixed(3) + ')';
            ctx.fillRect(px - 2, py - 340, 4, 340);
          } else if (elapsed >= hitAt && elapsed <= hitAt + 0.65) {
            var lf = clamp01(1 - (elapsed - hitAt) / 0.65);
            var isCore = pObj.wave === 3;
            var bw2 = Math.round((isCore ? 56 : 26) * lf + (isCore ? 12 : 4));
            var gr2 = ctx.createLinearGradient(px - bw2, py, px + bw2, py);
            gr2.addColorStop(0, 'rgba(255, 170, 20, 0)');
            gr2.addColorStop(0.28, 'rgba(255, 204, 46, ' + (0.72 * lf).toFixed(3) + ')');
            gr2.addColorStop(0.5, 'rgba(255, 255, 232, ' + lf.toFixed(3) + ')');
            gr2.addColorStop(0.72, 'rgba(255, 204, 46, ' + (0.72 * lf).toFixed(3) + ')');
            gr2.addColorStop(1, 'rgba(255, 170, 20, 0)');
            ctx.fillStyle = gr2;
            ctx.fillRect(px - bw2, py - 380, bw2 * 2, 386);
            drawJaggedBolt(ctx, px, py - 370, px, py, step2 * 23 + pi * 59, isCore ? 26 : 16, isCore ? 3.8 : 2.2, lf, 3);

            if (isCore) {
              var dtR = elapsed - hitAt;
              ctx.save();
              for (var rk = 0; rk < fx.rocks.length; rk++) {
                var rObj = fx.rocks[rk];
                ctx.fillStyle = rk % 3 === 0 ? 'rgba(255, 234, 118, ' + lf.toFixed(3) + ')' : 'rgba(130, 108, 92, ' + lf.toFixed(3) + ')';
                ctx.fillRect(Math.round(px + rObj.vx * dtR), Math.round(py + rObj.vy * dtR + 220 * dtR * dtR), rObj.sz, rObj.sz);
              }
              ctx.restore();
            }
          }
        }
        if (NS.Pixel && elapsed < w2 + 1.55) {
          NS.Pixel.text(ctx, tcx, tcy - 125, fx.enraged ? '⛈ THIÊN ĐỈNH PHONG · CỬU THIÊN KIẾP ⛈' : '⛈ THIÊN ĐỈNH PHONG ⛈', '#ffe86e', '#240736', '700 14px ' + NS.Pixel.MAP_FONT, 'center');
        }
      }
      return true;
    }

    // ==================================================================
    // D. KỸ NĂNG 3: GÁY Ò Ó O — ĐẠI KIM KÊ TUNG CÁNH -> 5 KIM KÊ NHỎ TO DẦN!
    //    Chuẩn 100% vibe vàng sét phân nhánh & đá đen bay như ảnh mẫu!
    //    GĐ 1 (0.00-0.85s): Khởi động, pháp trận vàng, đá đen nâng lên, sét chạy quanh thân
    //    GĐ 2 (0.85-1.95s): ĐẠI KIM KÊ KHỔNG LỒ (Sprite F0) TUNG CÁNH GÁY VANG phía sau Boss!
    //    GĐ 3 (1.80-2.55s): Từ đôi cánh gà lớn, 5 CON KIM KÊ NHỎ (Sprite F1/F2) bay vọt ra & TO DẦN (38px -> 78px)!
    //    GĐ 4 (2.55-4.20s): NGŨ KÊ LOẠN VŨ 360° — 5 con gà TIẾP TỤC PHÓNG TO DẦN (78px -> 124px) bay xoáy vàng cực uy mãnh!
    //    GĐ 5 (4.20-5.20s): NGŨ KÊ ĐỒNG KÍCH — 5 con gà to lớn tách 5 hướng -> lao bổ đồng loạt (Sprite F3) nổ sét kim quang!
    //    GĐ 6 (5.20-6.65s): ĐẠI KIM KÊ BẠO PHÁT — Hợp nhất ĐẠI KIM KÊ (260px, Sprite F3) bay vòng -> lao nổ 360°!
    // ==================================================================
    if (fx.kind === 'hcb_ngu_kim_ke') {
      var bossRef = findBossById(NS, fx.bossId);
      var bxK = bossRef ? Math.round(bossRef.x - camX) : sx;
      var byK = bossRef ? Math.round(bossRef.y - camY) : sy;
      var maxR = fx.r || 235;

      if (elapsed >= 0.85 && !fx.s2Done) {
        fx.s2Done = true;
        addShake(14, 0.85);
        triggerScreenFlash(0.48, 440);
        setBossSay(bossRef, 'GÁYYYYYYYY... Ò Ó OOOOO!!!', 1900, true);
        playSfx(NS, 'boss_ultimate', fx.x, fx.y, 0.96);
      }
      if (elapsed >= 2.65 && !fx.s4aDone) { fx.s4aDone = true; addShake(7, 0.35); playSfx(NS, 'boss_bao_kich', fx.x, fx.y, 0.82); }
      if (elapsed >= 3.55 && !fx.s4bDone) { fx.s4bDone = true; addShake(8, 0.35); playSfx(NS, 'boss_bao_kich', fx.x, fx.y, 0.86, 1.08); }
      if (elapsed >= 4.55 && !fx.s5Done) { fx.s5Done = true; addShake(13, 0.55); triggerScreenFlash(0.40, 280); playSfx(NS, 'boss_nova', fx.x, fx.y, 0.95); }
      if (elapsed >= 5.65 && !fx.s6Done) { fx.s6Done = true; addShake(18, 0.85); triggerScreenFlash(0.86, 650); playSfx(NS, 'boss_ultimate', fx.x, fx.y, 1.0); }
      if (fx.enraged && elapsed >= 6.25 && !fx.s6ExtraDone) { fx.s6ExtraDone = true; addShake(14, 0.55); triggerScreenFlash(0.55, 360); playSfx(NS, 'boss_bao_kich', fx.x, fx.y, 0.96, 0.88); }
      if (elapsed >= (fx.enraged ? 6.60 : 6.15) && !fx.outroDone) {
        fx.outroDone = true;
        triggerGlint(bossRef, 950);
        setBossSay(bossRef, 'Chỉ là tiếng gáy buổi sáng thôi mà!', 2600, false);
      }

      if (layer === 'back') {
        ctx.save();
        var ringA = elapsed < 6.1 ? Math.min(0.95, elapsed * 1.4) : clamp01(1 - (elapsed - 6.1) / 0.55);
        var radNow = elapsed < 0.85 ? lerp(52, maxR * 0.85, elapsed / 0.85) : maxR;
        var gK = ctx.createRadialGradient(bxK, byK, 14, bxK, byK, radNow);
        gK.addColorStop(0, 'rgba(255, 248, 178, ' + (0.34 * ringA).toFixed(3) + ')');
        gK.addColorStop(0.55, 'rgba(255, 188, 28, ' + (0.26 * ringA).toFixed(3) + ')');
        gK.addColorStop(1, 'rgba(255, 130, 0, 0)');
        ctx.fillStyle = gK;
        ctx.beginPath(); ctx.ellipse(bxK, byK, radNow, radNow * 0.54, 0, 0, TWO_PI); ctx.fill();

        ctx.strokeStyle = 'rgba(255, 228, 92, ' + (0.90 * ringA).toFixed(3) + ')';
        ctx.lineWidth = 3.2; ctx.setLineDash([14, 6]);
        ctx.lineDashOffset = -nowSec * (elapsed >= 2.55 && elapsed <= 4.25 ? 115 : 44);
        ctx.beginPath(); ctx.ellipse(bxK, byK, radNow, radNow * 0.54, 0, 0, TWO_PI); ctx.stroke();
        ctx.setLineDash([]);

        if (elapsed >= 0.85 && elapsed <= 2.15) {
          for (var sw = 0; sw < 3; sw++) {
            var swP = ((elapsed - 0.85) * 1.5 - sw * 0.24);
            if (swP < 0 || swP > 1) continue;
            var swR = 25 + swP * maxR * 1.18;
            ctx.strokeStyle = 'rgba(255, 250, 192, ' + ((1 - swP) * 0.94).toFixed(3) + ')';
            ctx.lineWidth = 5 * (1 - swP) + 1.5;
            ctx.beginPath(); ctx.ellipse(bxK, byK, swR, swR * 0.54, 0, 0, TWO_PI); ctx.stroke();
          }
        }
        ctx.restore();
        return true;
      }

      if (layer === 'front') {
        drawBattleAtmosphere(ctx, nowMs);
        var stepK = Math.floor(nowSec * 16);

        // Đá đen viền vàng bay lơ lửng quanh pháp trận (y hệt ảnh mẫu!)
        if (elapsed < 6.0) {
          drawFloatingCharredRocks(ctx, bxK, byK, maxR * 0.72, nowSec, Math.min(0.95, elapsed * 1.5), 12);
        }

        // GĐ 2 & đầu GĐ 3 (0.85–2.55s): CON GÀ LỚN (ĐẠI KIM KÊ F0) TUNG ĐÔI CÁNH VÀNG KHỔNG LỒ!
        if (elapsed >= 0.85 && elapsed <= 2.65) {
          var grow2 = clamp01((elapsed - 0.85) / 0.55);
          var fade2Out = elapsed > 2.05 ? clamp01(1 - (elapsed - 2.05) / 0.60) : 1;
          var giantSize = lerp(110, 295, grow2) + Math.sin(nowSec * 10) * 8;
          drawRoosterSprite(ctx, 0, bxK + 18, byK - 108, giantSize, false, 0, 0.96 * fade2Out, true);

          // 8 tia sét vàng phân nhánh bùng quanh đôi cánh Đại Kim Kê (đúng vibe ảnh mẫu!)
          for (var kb = 0; kb < 8; kb++) {
            var ka = (kb / 8) * TWO_PI + nowSec * 0.4;
            var kr0 = 42, kr1 = 155 + (kb % 2) * 45;
            drawJaggedBolt(
              ctx,
              bxK + Math.cos(ka) * kr0, byK - 92 + Math.sin(ka) * kr0 * 0.65,
              bxK + Math.cos(ka) * kr1, byK - 92 + Math.sin(ka) * kr1 * 0.65,
              stepK * 23 + kb * 47, 22, 2.5, 0.92 * fade2Out, 3
            );
          }
          if (NS.Pixel && elapsed < 2.2) {
            NS.Pixel.text(ctx, bxK, byK - 210, '🐓 GÁYYYYYYYY... Ò Ó OOOOO!!! ⚡', '#fff480', '#330c02', '700 18px ' + NS.Pixel.MAP_FONT, 'center');
          }
        }

        // GĐ 3 (1.80–2.55s) + GĐ 4 (2.55–4.20s) + GĐ 5 (4.20–5.20s):
        // TỪ ĐÔI CÁNH GÀ LỚN BAY RA 5 CON KIM KÊ NHỎ RỒI PHÓNG TO DẦN!
        if (elapsed >= 1.80 && elapsed <= 5.25) {
          var stageLabel = elapsed < 2.55 ? '✨ NGŨ KIM KÊ TỪ CÁNH THẦN KÊ BAY RA! ✨'
            : (elapsed < 4.20 ? '⚡ NGŨ KÊ LOẠN VŨ 360°!! ⚡' : '💥 NGŨ KÊ ĐỒNG KÍCH!! 💥');
          if (NS.Pixel) {
            NS.Pixel.text(ctx, bxK, byK - 186, stageLabel, '#ffe86b', '#2b0d03', '700 15px ' + NS.Pixel.MAP_FONT, 'center');
          }

          var flapFrame = (Math.floor(nowSec * 11) % 2 === 0) ? 1 : 2; // F1 (đập cánh lên) <-> F2 (đập cánh xuống)

          for (var i = 0; i < 5; i++) {
            var rx = bxK, ry = byK - 60;
            var flipLeft = false;
            var rSize = 44;
            var useFrame = flapFrame;
            var rotR = 0;

            if (elapsed < 2.55) {
              // GĐ 3: Bay vọt ra từ đôi cánh Đại Kim Kê — TỪ RẤT NHỎ (34px) TO DẦN LÊN (82px)!
              var p3 = clamp01((elapsed - 1.80) / 0.75);
              var a3 = (i / 5) * TWO_PI - Math.PI / 2;
              var rad3 = lerp(22, 132, p3);
              rx = bxK + Math.cos(a3) * rad3;
              ry = byK - 82 + Math.sin(a3) * rad3 * 0.52 + p3 * 28;
              rSize = lerp(34, 82, p3);
              flipLeft = Math.cos(a3) < 0;
              // Tia sét vàng nối từ đôi cánh gà lớn ra từng con gà nhỏ!
              drawJaggedBolt(ctx, bxK, byK - 96, rx, ry, stepK * 13 + i * 31, 12, 1.8, (1 - p3 * 0.4) * 0.9, 1);
            } else if (elapsed < 4.20) {
              // GĐ 4: NGŨ KÊ LOẠN VŨ 360° — TIẾP TỤC PHÓNG TO DẦN (82px -> 126px) + XOÁY NHANH DẦN!
              var t4 = elapsed - 2.55; // 0..1.65s
              var grow4 = clamp01(t4 / 1.45);
              var spinAng = (i / 5) * TWO_PI + t4 * (2.5 + t4 * 2.8);
              var baseRad = lerp(128, 178, grow4);

              var activeDasher = Math.floor(t4 / 0.34) % 5;
              var dashSub = (t4 % 0.34) / 0.34;
              var dashBoost = (i === activeDasher) ? Math.sin(dashSub * Math.PI) * 74 : 0;
              var rad4 = baseRad + dashBoost;

              rx = bxK + Math.cos(spinAng) * rad4;
              ry = byK - 44 + Math.sin(spinAng) * rad4 * 0.54;
              // Phóng to dần từ 82px -> 126px (con thứ 4 Sơn to thêm 15%!)
              rSize = lerp(82, 126, grow4) * (i === 3 ? 1.14 : 1.0);
              flipLeft = (-Math.sin(spinAng)) < 0;

              // Vệt sét vòng xoáy vàng nối đuôi mỗi con Kim Kê!
              var prevA = spinAng - 0.58;
              var pxPrev = bxK + Math.cos(prevA) * baseRad;
              var pyPrev = byK - 44 + Math.sin(prevA) * baseRad * 0.54;
              drawJaggedBolt(ctx, pxPrev, pyPrev, rx, ry, stepK * 17 + i * 53, 14, i === activeDasher ? 2.6 : 1.7, 0.88, 1);

              if (i === activeDasher && dashSub > 0.32 && dashSub < 0.72) {
                ctx.save();
                ctx.strokeStyle = 'rgba(255, 248, 186, 0.90)';
                ctx.lineWidth = 3.2;
                ctx.beginPath(); ctx.ellipse(rx, ry + 26, 46, 24, 0, 0, TWO_PI); ctx.stroke();
                ctx.restore();
              }
            } else {
              // GĐ 5: NGŨ KÊ ĐỒNG KÍCH — 5 con gà to lớn (128px) tách 5 hướng rồi đồng loạt lao bổ vào tâm!
              var t5 = elapsed - 4.20;
              var a5 = (i / 5) * TWO_PI - Math.PI / 2 + 0.3;
              rSize = 128 * (i === 3 ? 1.12 : 1.0);
              if (t5 < 0.30) {
                var pOut = clamp01(t5 / 0.30);
                var radOut = lerp(165, 232, pOut);
                rx = bxK + Math.cos(a5) * radOut;
                ry = byK - 48 + Math.sin(a5) * radOut * 0.54;
                flipLeft = Math.cos(a5) < 0;
              } else if (t5 < 0.62) {
                var pIn = clamp01((t5 - 0.30) / 0.32);
                var radIn = lerp(232, 36, pIn * pIn);
                rx = bxK + Math.cos(a5) * radIn;
                ry = byK - 48 + Math.sin(a5) * radIn * 0.54;
                useFrame = 3; // Sprite F3 lao bổ thiên thạch!
                flipLeft = (-Math.cos(a5)) < 0;
                drawJaggedBolt(ctx, bxK + Math.cos(a5) * 232, byK - 48 + Math.sin(a5) * 125, rx, ry, stepK * 11 + i * 29, 14, 2.6, 0.95, 2);
              } else {
                var pBoom = clamp01((t5 - 0.62) / 0.38);
                var ex = bxK + Math.cos(a5) * 58, ey = byK - 24 + Math.sin(a5) * 32;
                rx = ex; ry = ey;
                rSize = lerp(128, 60, pBoom);
                var bf5 = 1 - pBoom;
                ctx.save();
                ctx.globalCompositeOperation = 'lighter';
                var bg5 = ctx.createRadialGradient(ex, ey, 4, ex, ey, 26 + pBoom * 82);
                bg5.addColorStop(0, 'rgba(255, 255, 236, ' + bf5.toFixed(3) + ')');
                bg5.addColorStop(0.45, 'rgba(255, 206, 46, ' + (0.78 * bf5).toFixed(3) + ')');
                bg5.addColorStop(1, 'rgba(255, 140, 0, 0)');
                ctx.fillStyle = bg5;
                ctx.beginPath(); ctx.arc(ex, ey, 26 + pBoom * 82, 0, TWO_PI); ctx.fill();
                ctx.restore();
                if (NS.Pixel && bf5 > 0.25 && i % 2 === 0) {
                  NS.Pixel.text(ctx, ex, ey - 38 - Math.round(pBoom * 26), i === 0 ? 'Ò Ó O!!' : 'BÙM!!', '#fff48f', '#360d02', '700 14px ' + NS.Pixel.MAP_FONT, 'center');
                }
              }
            }

            drawRoosterSprite(ctx, useFrame, rx, ry, rSize, flipLeft, rotR, 0.98, true);
          }
        }

        // GĐ 6 (5.20–6.65s): ĐẠI KIM KÊ BẠO PHÁT — Hợp nhất ĐẠI KIM KÊ (Sprite F3 khổng lồ!) bay vòng -> lao bổ nổ 360°!
        if (elapsed >= 5.20) {
          var t6 = elapsed - 5.20;
          if (t6 < 0.48) {
            var pDive = clamp01(t6 / 0.48);
            var loopAng = -Math.PI * 0.8 + pDive * Math.PI * 1.45;
            var px6 = bxK + Math.cos(loopAng) * (1 - pDive) * 95;
            var py6 = byK - lerp(215, 34, pDive * pDive);
            drawRoosterSprite(ctx, 3, px6, py6, lerp(190, 290, pDive), false, pDive * 0.35, 1.0, true);
            drawJaggedBolt(ctx, px6 - 80, py6 - 110, px6, py6, stepK * 31, 20, 3.2, 0.95, 3);
            if (NS.Pixel) {
              NS.Pixel.text(ctx, bxK, byK - 215, '🔥 ĐẠI KIM KÊ BẠO PHÁT!! 🔥', '#fff588', '#380902', '700 18px ' + NS.Pixel.MAP_FONT, 'center');
            }
          } else {
            var pEx = clamp01((t6 - 0.48) / 1.05);
            var fEx = 1 - pEx;
            var exR = 48 + pEx * (maxR * 1.38);
            ctx.save();
            ctx.globalCompositeOperation = 'lighter';
            var ge6 = ctx.createRadialGradient(bxK, byK - 18, 12, bxK, byK - 18, exR);
            ge6.addColorStop(0, 'rgba(255, 255, 240, ' + (0.96 * fEx).toFixed(3) + ')');
            ge6.addColorStop(0.45, 'rgba(255, 212, 54, ' + (0.76 * fEx).toFixed(3) + ')');
            ge6.addColorStop(0.8, 'rgba(255, 146, 18, ' + (0.38 * fEx).toFixed(3) + ')');
            ge6.addColorStop(1, 'rgba(255, 120, 0, 0)');
            ctx.fillStyle = ge6;
            ctx.beginPath(); ctx.ellipse(bxK, byK - 12, exR, exR * 0.62, 0, 0, TWO_PI); ctx.fill();
            ctx.strokeStyle = 'rgba(255, 252, 208, ' + (0.95 * fEx).toFixed(3) + ')';
            ctx.lineWidth = 10 * fEx + 2;
            ctx.beginPath(); ctx.ellipse(bxK, byK, exR, exR * 0.54, 0, 0, TWO_PI); ctx.stroke();
            ctx.restore();

            // 10 cột thiên lôi vàng phân nhánh bung 360° quanh vụ nổ!
            if (fEx > 0.12) {
              for (var lb = 0; lb < 10; lb++) {
                var la = (lb / 10) * TWO_PI + pEx * 0.5;
                var lx6 = bxK + Math.cos(la) * (maxR * 0.80);
                var ly6 = byK + Math.sin(la) * (maxR * 0.44);
                drawJaggedBolt(ctx, lx6, ly6 - 310, lx6, ly6, stepK * 29 + lb * 53, 22, 2.8, fEx, 3);
              }
            }
          }
        }
      }
      return true;
    }

    // E. KỸ NĂNG PHỤ: BIẾN MẤT
    if (fx.kind === 'hcb_bien_mat') {
      var wB = fx.wind || 0.78;
      var oldX = Math.round(fx.x - camX), oldY = Math.round(fx.y - camY);
      var dstX = Math.round(fx.dx - camX), dstY = Math.round(fx.dy - camY);

      if (layer === 'back') {
        if (elapsed < wB) {
          var bp = clamp01(elapsed / wB);
          ctx.save();
          ctx.strokeStyle = 'rgba(255, 224, 92, ' + (0.45 + 0.5 * bp).toFixed(3) + ')';
          ctx.lineWidth = 2.4;
          ctx.beginPath(); ctx.ellipse(dstX, dstY, 52 * (1 - bp * 0.25), 26 * (1 - bp * 0.25), 0, 0, TWO_PI); ctx.stroke();
          ctx.restore();
        }
        return true;
      }
      if (layer === 'front') {
        if (sheetLoaded && elapsed < wB + 0.18) {
          var decFade = elapsed < wB ? 0.62 : clamp01(1 - (elapsed - wB) / 0.18) * 0.62;
          ctx.save();
          ctx.translate(oldX, oldY);
          if (fx.dir > 0) ctx.scale(-1, 1);
          ctx.globalAlpha = decFade;
          ctx.filter = 'sepia(1) saturate(3) brightness(1.25)';
          ctx.imageSmoothingEnabled = false;
          ctx.drawImage(sheetImg, 0, 0, CELL_W, CELL_H, -Math.round(DRAW_W / 2), -DRAW_H + 10, DRAW_W, DRAW_H);
          ctx.restore();
          drawSunglassesGlint(ctx, oldX + (fx.dir > 0 ? 6 : -6), oldY - 82, 9, decFade * 1.4);
          if (elapsed < wB) drawSpeechBubble(ctx, NS, oldX, oldY - 122, 'Chậm quá đấy!', false, decFade * 1.4);
        }
        var flFade = clamp01(1 - elapsed / (wB + 0.45));
        if (flFade > 0.04) {
          ctx.save();
          for (var fi = 0; fi < fx.feathers.length; fi++) {
            var fe = fx.feathers[fi];
            ctx.save();
            ctx.translate(oldX + fe.vx * elapsed, oldY - 46 + fe.vy * elapsed + 28 * elapsed * elapsed);
            ctx.rotate(fe.rot + fe.vrot * elapsed);
            ctx.globalAlpha = flFade;
            ctx.fillStyle = fi % 2 === 0 ? '#ffe86b' : '#ffb82e';
            ctx.beginPath(); ctx.ellipse(0, 0, fe.len, 2.5, 0, 0, TWO_PI); ctx.fill();
            ctx.restore();
          }
          ctx.restore();
        }
        if (elapsed >= wB) {
          if (!fx.struck) { fx.struck = true; addShake(8, 0.28); playSfx(NS, 'boss_bao_kich', fx.dx, fx.dy, 0.90); }
          var sP = clamp01((elapsed - wB) / 0.55), sF = 1 - sP;
          drawJaggedBolt(ctx, oldX, oldY - 46, dstX, dstY - 46, Math.floor(nowSec * 18) * 17, 16, 2.6, sF, 2);
          ctx.save();
          ctx.strokeStyle = 'rgba(255, 212, 54, ' + (0.9 * sF).toFixed(3) + ')';
          ctx.lineWidth = 14 * sF + 2;
          ctx.beginPath(); ctx.arc(dstX, dstY - 38, 44 + sP * 56, 0, TWO_PI); ctx.stroke();
          ctx.restore();
          if (NS.Pixel && sF > 0.2) NS.Pixel.text(ctx, dstX, dstY - 135, '⚡ BẤT NGỜ CHƯA?! ⚡', '#fff088', '#2a0e02', '700 13px ' + NS.Pixel.MAP_FONT, 'center');
        }
      }
      return true;
    }

    // F. HIỆU ỨNG BỊ TIÊU DIỆT (QUẠT RƠI XUỐNG + FRAME 7 TAN THÀNH ĐỐM SÁNG VÀNG!)
    if (fx.kind === 'hcb_death') {
      if (layer === 'back') {
        var shrink = t < 0.65 ? (1 + 0.12 * Math.sin(t * 20)) : Math.max(0.05, 1 - (t - 0.65) / 0.35);
        var aBg = t < 0.72 ? 0.85 : clamp01(1 - (t - 0.72) / 0.28);
        ctx.save();
        ctx.strokeStyle = 'rgba(255, 214, 68, ' + aBg.toFixed(3) + ')';
        ctx.lineWidth = 2.6;
        ctx.beginPath(); ctx.ellipse(sx, sy, 52 * shrink, 22 * shrink, 0, 0, TWO_PI); ctx.stroke();
        ctx.restore();
        return true;
      }
      if (layer === 'front') {
        var stepD = Math.floor(nowSec * 16);
        var fanT = clamp01(elapsed / 0.55);
        var bounce = fanT < 1 ? Math.abs(Math.sin(fanT * Math.PI * 1.5)) * (1 - fanT) * 26 : 0;
        var fanX = sx + (fx.dir > 0 ? 32 : -32) + fanT * (fx.dir > 0 ? 18 : -18);
        var fanY = sy - 58 * (1 - fanT * fanT) - bounce + 4;
        var fanAlpha = elapsed < 1.55 ? 0.96 : clamp01(1 - (elapsed - 1.55) / 0.55);
        drawDroppedFan(ctx, fanX, fanY, fanT * 2.4 * (fx.dir > 0 ? 1 : -1), fanAlpha);

        if (sheetLoaded && t < 0.68) {
          var dissolve = t > 0.42 ? clamp01((t - 0.42) / 0.26) : 0;
          var shakeX = (t < 0.50) ? Math.round((hash01(stepD * 11) - 0.5) * 5) : 0;
          ctx.save();
          ctx.translate(sx + shakeX, sy);
          if (fx.dir > 0) ctx.scale(-1, 1);
          ctx.imageSmoothingEnabled = false;
          ctx.globalAlpha = clamp01(1 - dissolve);
          if (t > 0.30 && Math.floor(t * 20) % 2 === 0) ctx.filter = 'brightness(1.85)';
          var dw = Math.round(DRAW_W * 1.10), dh = Math.round(DRAW_H * 1.10);
          ctx.drawImage(sheetImg, 3 * CELL_W, 1 * CELL_H, CELL_W, CELL_H, -Math.round(dw / 2), -dh + 10, dw, dh);
          ctx.restore();
        }
        if (elapsed < 0.95) drawSpeechBubble(ctx, NS, sx, sy - 118, 'Hừ... hôm nay chỉ là chưa gáy hết sức...', false, clamp01(1 - elapsed / 0.95));

        if (t < 0.65) {
          var ringA2 = t < 0.45 ? 0.9 : clamp01(1 - (t - 0.45) / 0.20);
          ctx.save();
          for (var rIdx = 0; rIdx < 3; rIdx++) {
            var ryOff = -18 - rIdx * 26 - t * 18;
            var rRad = 46 - rIdx * 5;
            ctx.strokeStyle = 'rgba(255, 232, 118, ' + ringA2.toFixed(3) + ')';
            ctx.lineWidth = 2.6; ctx.setLineDash([12, 8]);
            ctx.lineDashOffset = (rIdx % 2 === 0 ? -1 : 1) * nowSec * 85;
            ctx.beginPath(); ctx.ellipse(sx, sy + ryOff, rRad, rRad * 0.34, (rIdx - 1) * 0.22, 0, TWO_PI); ctx.stroke();
          }
          ctx.setLineDash([]);
          ctx.restore();
        }
        if (t >= 0.32) {
          ctx.save();
          var motes = fx.motes || [];
          for (var mi = 0; mi < motes.length; mi++) {
            var m = motes[mi];
            var mt = clamp01((t - 0.32 - m.delay * 0.4) / 0.55);
            if (mt <= 0 || mt >= 1) continue;
            var ma = Math.sin(mt * Math.PI);
            ctx.fillStyle = mi % 2 === 0 ? 'rgba(255, 250, 198, ' + ma.toFixed(3) + ')' : 'rgba(255, 202, 48, ' + ma.toFixed(3) + ')';
            ctx.fillRect(Math.round(sx + m.ox + m.vx * mt), Math.round(sy + m.oy + m.vy * mt), m.sz, m.sz);
          }
          ctx.restore();
        }
      }
      return true;
    }

    // G. MỞ LỒNG PHONG ẤN 3 GIÂY & VỠ PHONG ẤN
    if (fx.kind === 'll_cage_channel') {
      tickCageChannel(NS);
      if (!activeCageChannel || activeCageChannel.fx !== fx) { fx.life = 0; return true; }
      var prog = clamp01((nowMs - fx.startMs) / fx.durMs);
      var remSec = Math.max(0, (fx.durMs - (nowMs - fx.startMs)) / 1000);
      if (layer === 'back') {
        ctx.save();
        var rOut = 48 + Math.sin(nowSec * 8) * 3;
        var gC = ctx.createRadialGradient(sx, sy, 6, sx, sy, rOut * 1.2);
        gC.addColorStop(0, 'rgba(255, 224, 96, ' + (0.18 + prog * 0.25).toFixed(3) + ')');
        gC.addColorStop(0.6, 'rgba(182, 92, 255, ' + (0.20 + prog * 0.16).toFixed(3) + ')');
        gC.addColorStop(1, 'rgba(140, 50, 220, 0)');
        ctx.fillStyle = gC;
        ctx.beginPath(); ctx.ellipse(sx, sy, rOut * 1.2, rOut * 0.65, 0, 0, TWO_PI); ctx.fill();
        ctx.strokeStyle = 'rgba(255, 224, 96, 0.88)'; ctx.lineWidth = 3;
        ctx.beginPath(); ctx.ellipse(sx, sy, rOut, rOut * 0.54, 0, -Math.PI / 2, -Math.PI / 2 + TWO_PI * prog); ctx.stroke();
        ctx.strokeStyle = 'rgba(202, 128, 255, 0.72)'; ctx.lineWidth = 1.6; ctx.setLineDash([7, 5]); ctx.lineDashOffset = -nowSec * 42;
        ctx.beginPath(); ctx.ellipse(sx, sy, rOut * 0.78, rOut * 0.42, 0, 0, TWO_PI); ctx.stroke();
        ctx.setLineDash([]);
        ctx.restore();
        return true;
      }
      if (layer === 'front') {
        var stepC = Math.floor(nowSec * 14);
        for (var ci2 = 0; ci2 < 3; ci2++) {
          var ca2 = nowSec * 3.8 + (ci2 / 3) * TWO_PI;
          drawJaggedBolt(ctx, sx + Math.cos(ca2) * 34, sy + Math.sin(ca2) * 16, sx + Math.cos(ca2 + 0.7) * 14, sy - 58 - prog * 18, stepC * 17 + ci2 * 31, 8, 1.8, 0.85, 1);
        }
        ctx.save();
        for (var cs = 0; cs < 10; cs++) {
          var cp = (nowSec * 1.1 + cs * 0.13) % 1;
          ctx.fillStyle = cs % 2 === 0 ? 'rgba(255, 240, 148, ' + Math.sin(cp * Math.PI).toFixed(3) + ')' : 'rgba(206, 138, 255, ' + Math.sin(cp * Math.PI).toFixed(3) + ')';
          ctx.fillRect(Math.round(sx + Math.cos(nowSec * 4 + cs * 1.7) * (24 + (1 - cp) * 18)), Math.round(sy + 6 - cp * 82), 3, 3);
        }
        var barW = 94, barH = 9, bxC = sx - 47, byC = sy - 86;
        ctx.fillStyle = 'rgba(18, 10, 28, 0.88)'; ctx.fillRect(bxC - 2, byC - 2, barW + 4, barH + 4);
        ctx.strokeStyle = '#ffd55c'; ctx.lineWidth = 1; ctx.strokeRect(bxC - 1.5, byC - 1.5, barW + 3, barH + 3);
        var gradBar = ctx.createLinearGradient(bxC, byC, bxC + barW, byC);
        gradBar.addColorStop(0, '#c070ff'); gradBar.addColorStop(0.55, '#ffb82e'); gradBar.addColorStop(1, '#fff39c');
        ctx.fillStyle = gradBar; ctx.fillRect(bxC, byC, Math.round(barW * prog), barH);
        ctx.restore();
        if (NS.Pixel) NS.Pixel.text(ctx, sx, byC - 6, 'Đang mở lồng... ' + remSec.toFixed(1) + 's', '#ffe885', '#1a0b24', '700 11px ' + NS.Pixel.MAP_FONT, 'center');
      }
      return true;
    }

    if (fx.kind === 'll_cage_break') {
      var fadeB = clamp01(1 - t);
      if (layer === 'back') {
        ctx.save();
        var brB = 20 + t * 88;
        ctx.strokeStyle = 'rgba(255, 224, 96, ' + (0.9 * fadeB).toFixed(3) + ')';
        ctx.lineWidth = 4 * fadeB + 1;
        ctx.beginPath(); ctx.ellipse(sx, sy, brB, brB * 0.54, 0, 0, TWO_PI); ctx.stroke();
        ctx.restore();
        return true;
      }
      if (layer === 'front') {
        ctx.save();
        var colW = Math.round(28 * fadeB);
        var gCol = ctx.createLinearGradient(sx - colW, sy, sx + colW, sy);
        gCol.addColorStop(0, 'rgba(255, 215, 72, 0)');
        gCol.addColorStop(0.5, 'rgba(255, 248, 198, ' + (0.85 * fadeB).toFixed(3) + ')');
        gCol.addColorStop(1, 'rgba(255, 215, 72, 0)');
        ctx.fillStyle = gCol; ctx.fillRect(sx - colW, sy - 160, colW * 2, 168);
        var shList = fx.shards || [], dtB = t * 0.95;
        for (var jB = 0; jB < shList.length; jB++) {
          var sh = shList[jB];
          ctx.fillStyle = sh.purple ? 'rgba(196, 112, 255, ' + fadeB.toFixed(3) + ')' : 'rgba(255, 232, 112, ' + fadeB.toFixed(3) + ')';
          ctx.fillRect(Math.round(sx + sh.vx * dtB), Math.round(sy - 26 + sh.vy * dtB + 110 * dtB * dtB), sh.sz, sh.sz);
        }
        ctx.restore();
        if (NS.Pixel && fadeB > 0.15) NS.Pixel.text(ctx, sx, sy - 88 - Math.round(t * 28), '✨ Đã phá phong ấn cứu dân! ✨', '#fff099', '#1e0c2b', '700 12px ' + NS.Pixel.MAP_FONT, 'center');
      }
      return true;
    }

    return false;
  }

  // ============================================================================
  // 7. CHỌN FRAME, CÁ TÍNH & CẬP NHẬT HOẠT ẢNH HOÀNG CỬU BẢO
  // ============================================================================
  var TAUNT_LINES = [
    'Hừ, trình này chưa đủ để ta nghiêm túc.',
    'Để ta dùng một tay phe phẩy quạt thôi nhé.',
    'Đừng có làm bẩn áo bào của ta!',
    'Cứ đánh mạnh lên, ta còn chưa kịp nóng tay.'
  ];

  function updatePersonalityAndPickFrame(NS, e, nowSec) {
    var nowMs = nowPerf();
    var hpPct = e.hpMax > 0 ? (e.hp / e.hpMax) : 1;
    var enraged = hpPct <= 0.30;
    if (enraged) skyState.enrageActive = true;
    else if (hpPct > 0.35) skyState.enrageActive = false;

    var st = e._hcb || (e._hcb = {
      lx: e.x, ly: e.y, moveT: 0, speed: 0, dir: -1,
      lastHp: e.hp, introDone: false, lowCrowDone: false, victorySpoken: false,
      nextTauntMs: nowMs + 7500, glintUntil: 0,
      sayText: '', sayUntil: 0, sayLoud: false,
      ghosts: [], lastAttackAt: 0, hitTiltUntil: 0,
      serverPhase: 1, invulnUntil: 0
    });
    st.enraged = enraged || st.serverPhase >= 3;
    if (hpPct > 0.72) st.serverPhase = 1;
    else if (hpPct <= 0.30) st.serverPhase = 3;
    else if (hpPct <= 0.70 && st.serverPhase < 2) st.serverPhase = 2;

    var locPl = getLocalPlayer(NS);
    if (locPl && (locPl.dead || locPl.downed)) {
      if (!st.victorySpoken) { st.victorySpoken = true; st.glintUntil = nowMs + 900; setBossSay(e, 'Thế thôi à? Chưa kịp nóng tay!', 3200, false); }
    } else {
      st.victorySpoken = false;
    }

    if (!st.introDone) {
      st.introDone = true;
      st.glintUntil = nowMs + 900;
      setBossSay(e, 'Lũ kiến hôi này... mà cũng dám gọi ta ra sao?', 3400, false);
    }

    if (st.lastHp > e.hp && e.hp > 0) {
      var dmgTaken = st.lastHp - e.hp;
      st.hitTiltUntil = nowMs + 280;
      st.glintUntil = nowMs + 340;
      if (dmgTaken > e.hpMax * 0.045 && nowMs > st.sayUntil) setBossSay(e, 'Tch... suýt làm lệch kính của ta!', 1900, false);
    }
    st.lastHp = e.hp;

    if (!st.lowCrowDone && hpPct <= 0.45 && hpPct > 0.30) {
      st.lowCrowDone = true;
      setBossSay(e, 'Ò... hừm! Cũng có chút bản lĩnh đấy.', 2500, false);
    }

    if (nowMs >= st.nextTauntMs && nowMs > st.sayUntil) {
      st.nextTauntMs = nowMs + 9000 + Math.floor(Math.random() * 5000);
      st.glintUntil = nowMs + 600;
      setBossSay(e, TAUNT_LINES[Math.floor(Math.random() * TAUNT_LINES.length)], 2400, false);
    }

    var dx = e.x - st.lx, dy = e.y - st.ly;
    var moved = Math.hypot(dx, dy);
    if (Math.abs(dx) > 0.35) st.dir = dx > 0 ? 1 : -1;
    else if (e.dir && e.dir !== 0) st.dir = e.dir > 0 ? 1 : -1;
    st.lx = e.x; st.ly = e.y;
    st.speed = st.speed * 0.72 + moved * 0.28;

    if (st.speed > 1.85 && (!st._lastGhostMs || nowMs - st._lastGhostMs > 65)) {
      st._lastGhostMs = nowMs;
      st.ghosts.push({ x: e.x, y: e.y, dir: st.dir, f: 2 + (Math.floor(nowSec * 8) % 2), birth: nowMs });
      if (st.ghosts.length > 4) st.ghosts.shift();
    }
    while (st.ghosts.length && nowMs - st.ghosts[0].birth > 320) st.ghosts.shift();

    var sk = activeSkills[e.id] || activeSkills['ll_ta_soai'];
    if (sk && nowMs < sk.until) {
      var skEl = (nowMs - sk.startedAt) / 1000;
      if (sk.kind === 'phase2') return { f: 5, intensity: 0.95, hover: 6, hidden: false, tilt: 0 };
      if (sk.kind === 'enrage') return { f: skEl < 0.85 ? 5 : 6, intensity: 1.0, hover: skEl < 0.85 ? 8 : 2, hidden: false, tilt: 0 };
      if (sk.kind === 'bien_mat') return { f: 4, intensity: 0.9, hover: 0, hidden: skEl < ((sk.windMs || 780) / 1000), tilt: 0 };
      if (sk.kind === 'gay_ooo') {
        if (skEl < 0.85) return { f: 1, intensity: 0.85, hover: 0, hidden: false, tilt: 0 };
        if (skEl < 2.25) return { f: 6, intensity: 1.0, hover: 4, hidden: false, tilt: 0 };
        if (skEl < 5.65) return { f: 5, intensity: 1.0, hover: 10 + Math.sin(nowSec * 8) * 3, hidden: false, tilt: 0 };
        return { f: 0, intensity: 0.5, hover: 0, hidden: false, tilt: 0 };
      }
      if (sk.kind === 'thien_dinh') return { f: 5, intensity: 1.0, hover: 12 + Math.sin(nowSec * 6) * 3, hidden: false, tilt: 0 };
      if (sk.kind === 'loi_quang') {
        var isCast = skEl >= ((sk.windMs || 660) / 1000) - 0.12;
        return { f: isCast ? 4 : 1, intensity: isCast ? 0.95 : 0.65, hover: 0, hidden: false, tilt: isCast ? (st.dir * 0.06) : 0 };
      }
    }

    if (e.attackState === 'telegraph' || e.attackState === 'strike' || e.state === 'attack') {
      if (e.attackState === 'strike' && nowMs - st.lastAttackAt > 420) {
        st.lastAttackAt = nowMs;
        pushCustomFx(NS, { kind: 'hcb_basic_slash', x: e.x, y: e.y, dir: st.dir, life: 0.28 });
      }
      return { f: 4, intensity: st.enraged ? 0.85 : 0.60, hover: 0, hidden: false, tilt: st.dir * 0.05 };
    }

    var isMoving = moved > 0.35 || e.state === 'chase' || e.state === 'wander' || e.state === 'return';
    if (isMoving) st.moveT = nowSec + 0.16;
    if (nowSec < st.moveT) {
      var isRun = st.speed > 1.85;
      var wf = Math.floor(nowSec * (isRun ? 9.0 : 5.4)) % 2;
      return { f: 2 + wf, intensity: st.enraged ? 0.65 : (isRun ? 0.42 : 0.22), hover: wf === 0 ? 1.5 : 0, hidden: false, tilt: isRun ? (st.dir * 0.07) : 0 };
    }

    var idf = Math.floor(nowSec * 2.1) % 2;
    return { f: idf, intensity: st.enraged ? 0.60 : 0.18, hover: Math.sin(nowSec * 2.4) * 1.4, hidden: false, tilt: 0 };
  }

  // ============================================================================
  // 8. GẮN HOOK VÀO ENGINE GAME (MobBossVFX, Enemy, LamLangUI)
  // ============================================================================
  function hookMobBossVfx(NS) {
    if (!NS || !NS.MobBossVFX || NS.MobBossVFX.__hcbHooked) return;
    NS.MobBossVFX.__hcbHooked = true;

    var origOnSkill = NS.MobBossVFX.onSkill;
    if (typeof origOnSkill === 'function') {
      NS.MobBossVFX.onSkill = function (pkt) {
        try {
          if (pkt && (pkt.t === 'hoang_cuu_bao' || (pkt.sk && String(pkt.sk).indexOf('boss_hcb_') === 0))) {
            handleHoangCuuBaoSkill(NS, pkt);
            return;
          }
        } catch (_) {}
        return origOnSkill.apply(this, arguments);
      };
    }

    var origOnKill = NS.MobBossVFX.onKill;
    if (typeof origOnKill === 'function') {
      NS.MobBossVFX.onKill = function (mob, killerId) {
        if (mob && mob.type === 'hoang_cuu_bao') {
          try { spawnDeathAnimation(NS, mob); } catch (_) {}
          return;
        }
        return origOnKill.apply(this, arguments);
      };
    }

    var origDrawFx = NS.MobBossVFX.drawFx;
    if (typeof origDrawFx === 'function') {
      NS.MobBossVFX.drawFx = function (ctx, fx, camX, camY, layer) {
        if (fx && fx.kind && (fx.kind.indexOf('hcb_') === 0 || fx.kind.indexOf('ll_cage_') === 0)) {
          if (drawCustomFx(NS, ctx, fx, camX, camY, layer)) return;
        }
        return origDrawFx.apply(this, arguments);
      };
    }
  }

  function hookLamLangCageInteract(NS) {
    if (!NS || !NS.LamLangUI || NS.LamLangUI.__hcbCageHooked) return;
    if (typeof NS.LamLangUI.interact !== 'function') return;
    NS.LamLangUI.__hcbCageHooked = true;

    var origInteract = NS.LamLangUI.interact;
    NS.LamLangUI.interact = function (prop) {
      if (!prop || prop.type !== 'll_lao') return origInteract.apply(NS.LamLangUI, arguments);
      var st = NS.LamLangUI.st;
      if (!st || st.gd === 'tap_hop') return origInteract.apply(NS.LamLangUI, arguments);
      var lao = st.lao && st.lao.filter(function (x) { return x.id === prop.id; })[0];
      if (lao && lao.tt !== 'giam') return origInteract.apply(NS.LamLangUI, arguments);
      if (activeCageChannel && activeCageChannel.propId === prop.id) {
        showCaption(NS, 'Đang mở lồng phong ấn — giữ nguyên vị trí 3 giây!');
        return true;
      }
      if (NS.Gateway && typeof NS.Gateway.cmd === 'function') {
        NS.Gateway.cmd('lamlang.batDauMoLao', { propId: prop.id }, function (ack) {
          if (ack && ack.ok) startCageChannel(NS, prop, ack.durationMs || 3000, ack.x, ack.y);
          else if (ack && ack.why) showCaption(NS, ack.why);
        });
        return true;
      }
      return origInteract.apply(NS.LamLangUI, arguments);
    };
  }

  function installHoangCuuBao(passedNS) {
    var NS = passedNS || window.__ns_;
    if (!NS) return;
    preload();
    hookMobBossVfx(NS);
    hookLamLangCageInteract(NS);

    if (!NS.Enemy || NS.__hoangCuuBaoUpgraded) return;
    NS.__hoangCuuBaoUpgraded = true;

    if (NS.ENEMY_DEFS && NS.ENEMY_DEFS.hoang_cuu_bao) {
      var d = NS.ENEMY_DEFS.hoang_cuu_bao;
      d.name = 'Tà Soái · Hoàng Cửu Bảo';
      d.barY = BAR_Y;
      d.barW = 92;
      d.hitRadius = 46;
      d.bodyRadius = 20;
    }

    var origDraw = NS.Enemy.draw;
    NS.Enemy.draw = function (e, ctx, camX, camY, nowSec) {
      if (NS.MobBossVFX && !NS.MobBossVFX.__hcbHooked) hookMobBossVfx(NS);
      if (NS.LamLangUI && !NS.LamLangUI.__hcbCageHooked) hookLamLangCageInteract(NS);

      if (!e || e.type !== 'hoang_cuu_bao' || !sheetLoaded) {
        return origDraw.apply(NS.Enemy, arguments);
      }
      applyCanvasShake(ctx);

      if (e.dead) {
        if (!e._hcbDeadHandled) { e._hcbDeadHandled = true; spawnDeathAnimation(NS, e); }
        return;
      }
      e._hcbDeadHandled = false;

      var nowMs = nowPerf();
      var sx = Math.round(e.x - camX);
      var sy = Math.round(e.y - camY);

      var flinch = (e.flinchUntil - nowSec) / ((NS.CONFIG && NS.CONFIG.ENEMY && NS.CONFIG.ENEMY.FLINCH_TIME) || 0.16);
      var flinchAmt = flinch > 0 ? Math.min(1, flinch) : 0;
      e.giatNow = flinchAmt;
      e.drawTime = nowSec;

      var anim = updatePersonalityAndPickFrame(NS, e, nowSec);
      var st = e._hcb;
      var enraged = !!st.enraged;
      var faceDir = st.dir || (e.dir >= 0 ? 1 : -1);

      // Luôn vẽ Thanh Máu Boss 3 Giai Đoạn trên đỉnh màn hình khi Hoàng Cửu Bảo xuất hiện!
      drawTopBossHpBar(ctx, NS, e, nowMs);

      if (anim.hidden) return;

      // 0. Nếu đang Cuồng Nộ (<=30% HP): hiện bóng Đại Kim Kê (Sprite F0) tung cánh mờ sau lưng!
      if (enraged) {
        var spiritPulse = 0.24 + 0.14 * Math.sin(nowSec * 4.5);
        drawRoosterSprite(ctx, 0, sx, sy - 92, 200, false, 0, spiritPulse, true);
      }

      // 1. Trận lôi quang dưới chân
      drawThunderRuneCircle(ctx, sx, sy, nowSec, anim.intensity, enraged);

      // 2. Bóng điện vàng khi Run
      if (st.ghosts && st.ghosts.length) {
        for (var gi = 0; gi < st.ghosts.length; gi++) {
          var gh = st.ghosts[gi];
          var ga = clamp01(1 - (nowMs - gh.birth) / 320) * 0.42;
          if (ga <= 0.02) continue;
          ctx.save();
          ctx.translate(Math.round(gh.x - camX), Math.round(gh.y - camY));
          if (gh.dir > 0) ctx.scale(-1, 1);
          ctx.globalAlpha = ga;
          ctx.filter = 'sepia(1) saturate(4) brightness(1.35)';
          ctx.imageSmoothingEnabled = false;
          ctx.drawImage(sheetImg, (gh.f % COLS) * CELL_W, 0, CELL_W, CELL_H, -Math.round(DRAW_W / 2), -DRAW_H + 10, DRAW_W, DRAW_H);
          ctx.restore();
        }
      }

      // 3. Vẽ pixel-art Hoàng Cửu Bảo (giữ nguyên asset!)
      var col = anim.f % COLS;
      var row = Math.floor(anim.f / COLS);
      var drawW = anim.f >= 4 ? Math.round(DRAW_W * 1.18) : DRAW_W;
      var drawH = anim.f >= 4 ? Math.round(DRAW_H * 1.18) : DRAW_H;
      var hitTilt = (nowMs < st.hitTiltUntil) ? (-faceDir * 0.14) : 0;

      ctx.save();
      ctx.translate(sx, sy - Math.round(anim.hover || 0));
      if (anim.tilt || hitTilt) ctx.rotate((anim.tilt || 0) + hitTilt);
      if (faceDir > 0) ctx.scale(-1, 1);
      if (flinchAmt > 0.05) ctx.filter = 'brightness(' + (1 + flinchAmt * 0.65).toFixed(2) + ')';
      ctx.imageSmoothingEnabled = false;
      ctx.drawImage(sheetImg, col * CELL_W, row * CELL_H, CELL_W, CELL_H, -Math.round(drawW / 2), -drawH + 10, drawW, drawH);

      if (enraged && anim.f !== 6) {
        var eyeY = anim.f >= 4 ? -96 : -84;
        ctx.fillStyle = '#fff899';
        ctx.fillRect(-10, eyeY, 5, 2);
        ctx.fillRect(-2, eyeY, 5, 2);
        drawSunglassesGlint(ctx, -7, eyeY + 1, 6, 0.85, '#ffe85c');
      }
      ctx.restore();

      // 4. Lóe sáng đẩy kính râm
      if (nowMs < st.glintUntil) {
        var gProg = clamp01((st.glintUntil - nowMs) / 520);
        drawSunglassesGlint(ctx, sx + (faceDir > 0 ? 7 : -7), sy - 86 - Math.round(anim.hover || 0), 11, Math.sin(gProg * Math.PI), '#fffce0');
      }

      // 5. Tia sét hoàng kim phân nhánh quanh thân
      drawLightningAura(ctx, sx, sy, nowSec, anim.intensity, enraged);

      // 6. Thanh máu nhỏ + Danh hiệu giai đoạn trên đầu Boss
      var barW = 96;
      var barX = sx - Math.round(barW / 2);
      var barY = sy - BAR_Y;
      var hpPct = e.hpMax > 0 ? clamp01(e.hp / e.hpMax) : 0;
      var phase = st.serverPhase || (hpPct <= 0.30 ? 3 : (hpPct <= 0.70 ? 2 : 1));
      var phaseTag = phase === 3 ? '⚡ GĐ 3 · CUỒNG NỘ ⚡' : (phase === 2 ? 'GĐ 2 · Lôi Đình Nghiêm Túc' : 'GĐ 1 · Lôi Đình Tà Soái');

      if (NS.Pixel) {
        NS.Pixel.r(ctx, barX - 1, barY - 1, barW + 2, 7, phase === 3 ? '#2e083d' : '#1a120a');
        NS.Pixel.r(ctx, barX, barY, barW, 5, '#4a1812');
        NS.Pixel.r(ctx, barX, barY, Math.round(barW * hpPct), 5, flinchAmt > 0.1 ? '#fff2b0' : (phase === 3 ? '#ff5c26' : '#f2a830'));
        NS.Pixel.r(ctx, barX + Math.round(barW * 0.30), barY, 1, 5, '#1a0a04');
        NS.Pixel.r(ctx, barX + Math.round(barW * 0.70), barY, 1, 5, '#1a0a04');
        NS.Pixel.text(ctx, sx, barY - 5, phaseTag, phase === 3 ? '#ffeb70' : '#ffe38c', phase === 3 ? '#2a0638' : '#1a0e06', '700 9px ' + NS.Pixel.MAP_FONT, 'center');
        NS.Pixel.text(ctx, sx, barY - 17, 'Tà Soái · Hoàng Cửu Bảo', phase === 3 ? '#fff280' : '#ffd24c', '#1a0a04', '700 12px ' + NS.Pixel.MAP_FONT, 'center');
      }

      // 7. Bong bóng thoại cá tính
      if (st.sayText && nowMs < st.sayUntil) {
        drawSpeechBubble(ctx, NS, sx, barY - 26, st.sayText, st.sayLoud, Math.min(1, (st.sayUntil - nowMs) / 380));
      }
    };
  }

  window.__initHoangCuuBao = installHoangCuuBao;
  preload();

  var tries = 0;
  var timer = setInterval(function () {
    tries++;
    if (window.__ns_) {
      installHoangCuuBao(window.__ns_);
      if (window.__ns_.MobBossVFX && window.__ns_.MobBossVFX.__hcbHooked && window.__ns_.LamLangUI && window.__ns_.LamLangUI.__hcbCageHooked) {
        clearInterval(timer);
      }
    }
    if (tries > 150) clearInterval(timer);
  }, 150);
})();

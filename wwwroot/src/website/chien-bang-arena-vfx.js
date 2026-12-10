/* ============================================================================
 * CHIẾN BẢNG ĐÀI — EPIC BATTLEFIELD ATMOSPHERE, REFEREE NPC & DUEL TARGET VFX
 * - Kích hoạt duy nhất trên bản đồ `chien_bang_dai`.
 * - Vẽ vòng trận chiến trường đỏ-vàng xoay mượt ở tâm đài, 4 đài lửa chiến trường
 *   4 góc, tàn lửa bay khắp không gian, viền khói lửa chiến địa, và vòng khóa mục
 *   tiêu đỏ rực + ấn kiếm ⚔ dưới chân / trên đầu nhân bản đối thủ.
 * - Vẽ nhân vật Trọng Tài Chiến Bảng (phi mục tiêu, không thể tấn công) đứng ở
 *   đài giám sát phía trên trung tâm để thông báo luật trận đấu qua khung thoại.
 * ============================================================================ */
(function () {
  'use strict';

  var TWO_PI = Math.PI * 2;
  var CENTER_X = 17 * 32;
  var CENTER_Y = 13 * 32;
  var REF_X = 17 * 32;
  var REF_Y = 9.45 * 32;

  var BRAZIERS = [
    { x: 10.5 * 32, y: 8.2 * 32 },
    { x: 23.5 * 32, y: 8.2 * 32 },
    { x: 10.5 * 32, y: 17.8 * 32 },
    { x: 23.5 * 32, y: 17.8 * 32 }
  ];

  var REFEREE_RULES = [
    '⚖ Luật Chiến Bảng: Đánh bại nhân bản đối thủ trong 90 giây để đoạt hạng!',
    '⚖ Hết giờ xử thắng theo % Khí Huyết còn lại · Rời đài hoặc gục bị xử thua!',
    '⚖ Thắng Top 20 nhận +50 Linh Thạch · Chốt hạng & phát thưởng 22:00 mỗi ngày!',
    '⚖ Có 10/10 lượt · Tự hồi 1 lượt sau 2 giờ · Trọng Tài bất khả xâm phạm!'
  ];

  var embers = [];
  for (var i = 0; i < 42; i++) {
    embers.push({
      x: (8 + Math.random() * 18) * 32,
      y: (6 + Math.random() * 14) * 32,
      vx: (Math.random() - 0.5) * 14,
      vy: -(16 + Math.random() * 26),
      sz: Math.random() < 0.35 ? 3 : 2,
      ph: Math.random() * TWO_PI,
      life: Math.random()
    });
  }

  function drawRoundedRect(ctx, x, y, w, h, r) {
    ctx.beginPath();
    ctx.moveTo(x + r, y);
    ctx.lineTo(x + w - r, y);
    ctx.quadraticCurveTo(x + w, y, x + w, y + r);
    ctx.lineTo(x + w, y + h - r);
    ctx.quadraticCurveTo(x + w, y + h, x + w - r, y + h);
    ctx.lineTo(x + r, y + h);
    ctx.quadraticCurveTo(x, y + h, x, y + h - r);
    ctx.lineTo(x, y + r);
    ctx.quadraticCurveTo(x, y, x + r, y);
    ctx.closePath();
  }

  function wrapLines(ctx, text, maxW) {
    var words = text.split(' ');
    var lines = [];
    var cur = '';
    for (var i = 0; i < words.length; i++) {
      var test = cur ? (cur + ' ' + words[i]) : words[i];
      if (ctx.measureText(test).width > maxW && cur) {
        lines.push(cur);
        cur = words[i];
      } else {
        cur = test;
      }
    }
    if (cur) lines.push(cur);
    return lines;
  }

  window.__initChienBangArenaVFX = function (NS) {
    if (!NS || !NS.GiaoLong || typeof NS.GiaoLong.draw !== 'function' || NS.__cbArenaVfxInstalled) return;
    NS.__cbArenaVfxInstalled = true;

    var enteredAtSec = -1;
    var wasInArena = false;
    var lastScreenRef = { x: -999, y: -999, viewW: 0, viewH: 0, active: false };
    var manualRuleIndex = -1;
    var manualRuleUntil = 0;

    function currentMapId() {
      var sw = NS.SceneWorld;
      return (sw && sw.map && sw.map.data && sw.map.data.id) || '';
    }

    function isInArena() {
      return currentMapId() === 'chien_bang_dai';
    }

    function isInSoloDuelArena() {
      var id = currentMapId();
      return id === 'san_dau_vip' || id === 'dai_hoi_dau';
    }

    function drawWarRing(ctx, cx, cy, nowSec) {
      var pulse = 0.72 + 0.28 * Math.sin(nowSec * 3.1);
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';

      // Hào quang chiến khí đỏ vàng lan tỏa từ tâm đài
      var rg = ctx.createRadialGradient(cx, cy, 14, cx, cy, 172);
      rg.addColorStop(0, 'rgba(255, 168, 60, ' + (0.14 * pulse).toFixed(3) + ')');
      rg.addColorStop(0.55, 'rgba(220, 48, 28, ' + (0.09 * pulse).toFixed(3) + ')');
      rg.addColorStop(1, 'rgba(180, 20, 12, 0)');
      ctx.fillStyle = rg;
      ctx.beginPath();
      ctx.ellipse(cx, cy, 172, 114, 0, 0, TWO_PI);
      ctx.fill();

      // Vòng pháp trận chiến trường xoay ngược chiều nhau
      ctx.strokeStyle = 'rgba(255, 178, 72, ' + (0.42 * pulse).toFixed(3) + ')';
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.ellipse(cx, cy, 138, 90, 0, 0, TWO_PI);
      ctx.stroke();

      ctx.strokeStyle = 'rgba(255, 72, 42, ' + (0.48 * pulse).toFixed(3) + ')';
      ctx.lineWidth = 2;
      ctx.setLineDash([14, 10]);
      ctx.lineDashOffset = -nowSec * 22;
      ctx.beginPath();
      ctx.ellipse(cx, cy, 124, 80, 0, 0, TWO_PI);
      ctx.stroke();
      ctx.setLineDash([]);

      // 8 điểm ấn chiến khí xoay quanh chu vi đài
      var baseAng = nowSec * 0.55;
      for (var k = 0; k < 8; k++) {
        var a = baseAng + (k * TWO_PI) / 8;
        var sx = Math.round(cx + Math.cos(a) * 138);
        var sy = Math.round(cy + Math.sin(a) * 90);
        ctx.fillStyle = k % 2 === 0 ? 'rgba(255, 224, 120, 0.85)' : 'rgba(255, 92, 52, 0.82)';
        ctx.fillRect(sx - 2, sy - 2, 4, 4);
      }

      ctx.restore();
    }

    function drawCornerBraziers(ctx, camX, camY, nowSec) {
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      for (var i = 0; i < BRAZIERS.length; i++) {
        var b = BRAZIERS[i];
        var bx = Math.round(b.x - camX);
        var by = Math.round(b.y - camY);
        var flk = 0.78 + 0.22 * Math.sin(nowSec * 9.5 + i * 1.7);

        // Ánh lửa chiến trường tỏa ra mặt đá
        var g = ctx.createRadialGradient(bx, by, 4, bx, by, 54 * flk);
        g.addColorStop(0, 'rgba(255, 210, 96, 0.42)');
        g.addColorStop(0.45, 'rgba(255, 86, 26, 0.20)');
        g.addColorStop(1, 'rgba(200, 30, 10, 0)');
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(bx, by, 54 * flk, 0, TWO_PI);
        ctx.fill();

        // Ngọn lửa pixel động ở 4 góc đài
        for (var f = 0; f < 4; f++) {
          var t = (nowSec * 2.4 + i * 0.37 + f * 0.25) % 1;
          var fx = bx + Math.round(Math.sin(nowSec * 7 + f * 2.1 + i) * (3 + t * 5));
          var fy = by - Math.round(t * 24);
          var sz = Math.max(2, Math.round((1 - t) * 5));
          ctx.fillStyle = t < 0.35 ? 'rgba(255,244,176,0.9)' : t < 0.7 ? 'rgba(255,134,36,0.8)' : 'rgba(220,42,20,0.45)';
          ctx.fillRect(fx - (sz >> 1), fy - (sz >> 1), sz, sz);
        }
      }
      ctx.restore();
    }

    function drawEmbers(ctx, camX, camY, viewW, viewH, nowSec) {
      ctx.save();
      ctx.globalCompositeOperation = 'lighter';
      for (var i = 0; i < embers.length; i++) {
        var p = embers[i];
        var t = (p.life + nowSec * 0.22) % 1;
        var wx = p.x + Math.sin(nowSec * 1.8 + p.ph) * 14 + p.vx * t * 1.6;
        var wy = p.y + p.vy * t * 3.8;
        var sx = Math.round(wx - camX);
        var sy = Math.round(wy - camY);
        if (sx < -8 || sy < -8 || sx > viewW + 8 || sy > viewH + 8) continue;
        var a = Math.sin(t * Math.PI) * 0.85;
        ctx.fillStyle = i % 3 === 0
          ? 'rgba(255, 226, 128, ' + a.toFixed(3) + ')'
          : 'rgba(255, 96, 38, ' + a.toFixed(3) + ')';
        ctx.fillRect(sx, sy, p.sz, p.sz);
      }
      ctx.restore();
    }

    // ==================== NHÂN VẬT TRỌNG TÀI CHIẾN BẢNG (BẤT KHẢ XÂM PHẠM) ====================
    function drawRefereeNPC(ctx, camX, camY, nowSec) {
      var rx = Math.round(REF_X - camX);
      var ry = Math.round(REF_Y - camY);
      lastScreenRef.x = rx;
      lastScreenRef.y = ry;
      lastScreenRef.active = true;

      var breathe = Math.round(Math.sin(nowSec * 2.6));
      var auraPulse = 0.72 + 0.28 * Math.sin(nowSec * 3.2);

      ctx.save();

      // 1. Vòng pháp trận kim quang hộ thể dưới chân Trọng Tài (báo hiệu bất khả xâm phạm)
      ctx.globalCompositeOperation = 'lighter';
      var halo = ctx.createRadialGradient(rx, ry + 1, 2, rx, ry + 1, 28);
      halo.addColorStop(0, 'rgba(255, 224, 128, ' + (0.38 * auraPulse).toFixed(3) + ')');
      halo.addColorStop(0.6, 'rgba(240, 178, 56, ' + (0.16 * auraPulse).toFixed(3) + ')');
      halo.addColorStop(1, 'rgba(240, 178, 56, 0)');
      ctx.fillStyle = halo;
      ctx.beginPath();
      ctx.ellipse(rx, ry + 2, 28, 13, 0, 0, TWO_PI);
      ctx.fill();

      ctx.strokeStyle = 'rgba(255, 222, 118, ' + (0.78 * auraPulse).toFixed(3) + ')';
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.ellipse(rx, ry + 2, 20, 9, 0, 0, TWO_PI);
      ctx.stroke();

      ctx.strokeStyle = 'rgba(104, 240, 210, ' + (0.48 * auraPulse).toFixed(3) + ')';
      ctx.lineWidth = 1;
      ctx.setLineDash([5, 4]);
      ctx.lineDashOffset = nowSec * 12;
      ctx.beginPath();
      ctx.ellipse(rx, ry + 2, 24, 11, 0, 0, TWO_PI);
      ctx.stroke();
      ctx.setLineDash([]);

      ctx.globalCompositeOperation = 'source-over';

      // Bóng đổ dưới chân
      ctx.fillStyle = 'rgba(0, 0, 0, 0.42)';
      ctx.beginPath();
      ctx.ellipse(rx, ry + 2, 12, 5, 0, 0, TWO_PI);
      ctx.fill();

      var by = ry + breathe;

      // 2. Quyền trượng Trọng Tài (tay phải) gắn ngọc đèn kim quang
      ctx.fillStyle = '#3b2416';
      ctx.fillRect(rx + 10, by - 35, 3, 35);
      ctx.fillStyle = '#d9a441';
      ctx.fillRect(rx + 10, by - 36, 3, 4);
      ctx.fillRect(rx + 9, by - 38, 5, 2);
      // Ngọc sáng đầu trượng
      ctx.fillStyle = '#fff3b8';
      ctx.fillRect(rx + 10, by - 42, 3, 4);
      ctx.globalCompositeOperation = 'lighter';
      var orbG = ctx.createRadialGradient(rx + 11, by - 40, 1, rx + 11, by - 40, 11 * auraPulse);
      orbG.addColorStop(0, 'rgba(255, 244, 168, 0.85)');
      orbG.addColorStop(0.5, 'rgba(255, 186, 62, 0.35)');
      orbG.addColorStop(1, 'rgba(255, 186, 62, 0)');
      ctx.fillStyle = orbG;
      ctx.beginPath();
      ctx.arc(rx + 11, by - 40, 11 * auraPulse, 0, TWO_PI);
      ctx.fill();
      ctx.globalCompositeOperation = 'source-over';

      // 3. Chân & Hài quan bào
      ctx.fillStyle = '#1b1412';
      ctx.fillRect(rx - 6, ry - 4, 5, 5);
      ctx.fillRect(rx + 1, ry - 4, 5, 5);
      ctx.fillStyle = '#e7c46a';
      ctx.fillRect(rx - 5, ry - 1, 3, 1);
      ctx.fillRect(rx + 2, ry - 1, 3, 1);

      // 4. Quan bào Trọng Tài (đỏ thẫm viền vàng hoàng kim + đai ngọc)
      // Viền ngoài tối cho sắc nét theo phong cách pixel
      ctx.fillStyle = '#240b0b';
      ctx.fillRect(rx - 10, by - 25, 20, 22);
      // Thân áo đỏ uy nghiêm
      ctx.fillStyle = '#8f1d1d';
      ctx.fillRect(rx - 9, by - 24, 18, 20);
      ctx.fillStyle = '#b52828';
      ctx.fillRect(rx - 7, by - 23, 14, 18);
      // Dải cổ chữ V + vạt giữa vàng kim
      ctx.fillStyle = '#f2c864';
      ctx.fillRect(rx - 2, by - 24, 4, 19);
      ctx.fillStyle = '#fff0b2';
      ctx.fillRect(rx - 1, by - 23, 2, 17);
      // Viền gấu áo vàng
      ctx.fillStyle = '#e6b84c';
      ctx.fillRect(rx - 9, by - 6, 18, 2);
      // Đai lưng đen khảm ngọc bích
      ctx.fillStyle = '#1e1714';
      ctx.fillRect(rx - 9, by - 15, 18, 3);
      ctx.fillStyle = '#53e3c6';
      ctx.fillRect(rx - 2, by - 15, 4, 3);

      // Tay áo rộng 2 bên
      ctx.fillStyle = '#751616';
      ctx.fillRect(rx - 13, by - 22, 4, 11);
      ctx.fillRect(rx + 9, by - 22, 4, 10);
      ctx.fillStyle = '#f2c864';
      ctx.fillRect(rx - 13, by - 12, 4, 2);
      ctx.fillRect(rx + 9, by - 13, 4, 2);

      // 5. Cuộn Luật Bảng / Thánh Chỉ vàng ở tay trái
      ctx.fillStyle = '#f7e3a1';
      ctx.fillRect(rx - 15, by - 16, 6, 8);
      ctx.fillStyle = '#c88c2b';
      ctx.fillRect(rx - 16, by - 17, 8, 2);
      ctx.fillRect(rx - 16, by - 9, 8, 2);
      ctx.fillStyle = '#8b261d';
      ctx.fillRect(rx - 13, by - 14, 2, 4);

      // 6. Đầu, khuôn mặt uy nghiêm & râu bạc dài
      ctx.fillStyle = '#2b1b12';
      ctx.fillRect(rx - 7, by - 36, 14, 12);
      ctx.fillStyle = '#f2caa4';
      ctx.fillRect(rx - 6, by - 35, 12, 10);
      // Mắt nghiêm nghị
      ctx.fillStyle = '#1c120e';
      ctx.fillRect(rx - 4, by - 32, 2, 2);
      ctx.fillRect(rx + 2, by - 32, 2, 2);
      // Lông mày bạc
      ctx.fillStyle = '#e8ecf2';
      ctx.fillRect(rx - 5, by - 34, 4, 1);
      ctx.fillRect(rx + 1, by - 34, 4, 1);
      // Râu bạc dài uy nghi
      ctx.fillStyle = '#eef2f7';
      ctx.fillRect(rx - 4, by - 27, 8, 3);
      ctx.fillRect(rx - 3, by - 24, 6, 4);
      ctx.fillRect(rx - 2, by - 20, 4, 2);

      // 7. Mũ Quan Mão (mũ cánh chuồn trọng tài cổ trang đen - vàng - ngọc)
      ctx.fillStyle = '#18141c';
      ctx.fillRect(rx - 7, by - 41, 14, 6);
      ctx.fillRect(rx - 5, by - 44, 10, 4);
      // Hai cánh mũ vươn sang hai bên
      ctx.fillRect(rx - 13, by - 40, 6, 3);
      ctx.fillRect(rx + 7, by - 40, 6, 3);
      // Viền mũ & ngọc ấn giữa trán mũ
      ctx.fillStyle = '#f3c75a';
      ctx.fillRect(rx - 7, by - 36, 14, 2);
      ctx.fillRect(rx - 13, by - 38, 5, 1);
      ctx.fillRect(rx + 8, by - 38, 5, 1);
      ctx.fillStyle = '#58f0d2';
      ctx.fillRect(rx - 1, by - 41, 2, 3);

      // 8. Bảng tên Trọng Tài + Nhãn miễn nhiễm công kích
      ctx.textAlign = 'center';
      ctx.font = 'bold 10px sans-serif';
      var title = '⚖ Trọng Tài Chiến Bảng';
      var tw = Math.ceil(ctx.measureText(title).width) + 12;
      ctx.fillStyle = 'rgba(18, 12, 8, 0.82)';
      drawRoundedRect(ctx, rx - tw / 2, ry + 9, tw, 15, 4);
      ctx.fill();
      ctx.strokeStyle = 'rgba(243, 199, 90, 0.85)';
      ctx.lineWidth = 1;
      ctx.stroke();
      ctx.fillStyle = '#ffe28a';
      ctx.fillText(title, rx, ry + 20);

      // 9. Khung thoại thông báo luật trận đấu phía trên đầu Trọng Tài
      var elapsed = enteredAtSec >= 0 ? Math.max(0, nowSec - enteredAtSec) : nowSec;
      var ruleIdx;
      if (manualRuleIndex >= 0 && nowSec < manualRuleUntil) {
        ruleIdx = manualRuleIndex % REFEREE_RULES.length;
      } else {
        ruleIdx = Math.floor(elapsed / 5.5) % REFEREE_RULES.length;
      }
      var ruleText = REFEREE_RULES[ruleIdx];

      ctx.font = '11px sans-serif';
      var lines = wrapLines(ctx, ruleText, 212);
      var maxLineW = 0;
      for (var li = 0; li < lines.length; li++) {
        var lw = ctx.measureText(lines[li]).width;
        if (lw > maxLineW) maxLineW = lw;
      }
      var bw = Math.ceil(maxLineW) + 18;
      var bh = lines.length * 14 + 10;
      var bx = Math.round(rx - bw / 2);
      var bubbleY = Math.round(by - 54 - bh);

      // Khung thoại kiểu bảng cáo thị cổ phong
      ctx.fillStyle = 'rgba(24, 14, 10, 0.88)';
      drawRoundedRect(ctx, bx, bubbleY, bw, bh, 6);
      ctx.fill();
      ctx.strokeStyle = 'rgba(243, 199, 90, 0.9)';
      ctx.lineWidth = 1.2;
      ctx.stroke();

      // Mũi nhọn chỉ xuống Trọng Tài
      ctx.beginPath();
      ctx.moveTo(rx - 5, bubbleY + bh);
      ctx.lineTo(rx + 5, bubbleY + bh);
      ctx.lineTo(rx, bubbleY + bh + 6);
      ctx.closePath();
      ctx.fillStyle = 'rgba(24, 14, 10, 0.92)';
      ctx.fill();
      ctx.strokeStyle = 'rgba(243, 199, 90, 0.9)';
      ctx.stroke();

      ctx.fillStyle = '#fff2cf';
      for (var lj = 0; lj < lines.length; lj++) {
        ctx.fillText(lines[lj], rx, bubbleY + 14 + lj * 14);
      }

      ctx.restore();
    }

    function drawOpponentHostileMarker(ctx, camX, camY, nowSec) {
      var gw = NS.Gateway;
      if (!gw || !gw.duel || !gw.remotes) return;
      var foe = gw.remotes[gw.duel.id];
      if (!foe || foe.downed) return;

      var fx = Math.round(foe.x - camX);
      var fy = Math.round(foe.y - camY);
      var pulse = 0.72 + 0.28 * Math.sin(nowSec * 6.5);

      ctx.save();
      // Vòng đỏ thù địch dưới chân đối thủ để dễ nhận diện & bấm đánh
      ctx.strokeStyle = 'rgba(255, 62, 48, ' + (0.85 * pulse).toFixed(3) + ')';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.ellipse(fx, fy + 2, 18 + 2 * pulse, 9 + pulse, 0, 0, TWO_PI);
      ctx.stroke();

      ctx.globalCompositeOperation = 'lighter';
      ctx.strokeStyle = 'rgba(255, 198, 92, ' + (0.55 * pulse).toFixed(3) + ')';
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.ellipse(fx, fy + 2, 23, 12, 0, nowSec * 2.2, nowSec * 2.2 + Math.PI * 1.2);
      ctx.stroke();

      // Huy hiệu phía trên đầu đối thủ ("⚔ ĐẠI PHU" trên Sân Đấu, "⚔ ĐỐI THỦ" trên Chiến Bảng / Đại Hội)
      ctx.globalCompositeOperation = 'source-over';
      var bob = Math.round(Math.sin(nowSec * 5) * 2);
      var tag = String(gw.duel.id || '').indexOf('daiphu_boss_') === 0 ? '⚔ ĐẠI PHU' : '⚔ ĐỐI THỦ';
      ctx.font = 'bold 10px sans-serif';
      ctx.textAlign = 'center';
      ctx.fillStyle = 'rgba(20, 4, 4, 0.78)';
      ctx.fillRect(fx - 30, fy - 62 + bob, 60, 13);
      ctx.strokeStyle = 'rgba(255, 88, 64, 0.85)';
      ctx.lineWidth = 1;
      ctx.strokeRect(fx - 30, fy - 62 + bob, 60, 13);
      ctx.fillStyle = '#ffd58a';
      ctx.fillText(tag, fx, fy - 52 + bob);
      ctx.restore();
    }

    function drawBattleVignette(ctx, viewW, viewH, nowSec) {
      ctx.save();
      var pulse = 0.88 + 0.12 * Math.sin(nowSec * 2.4);
      var vg = ctx.createRadialGradient(
        viewW * 0.5, viewH * 0.5, Math.min(viewW, viewH) * 0.34,
        viewW * 0.5, viewH * 0.5, Math.max(viewW, viewH) * 0.74
      );
      vg.addColorStop(0, 'rgba(0, 0, 0, 0)');
      vg.addColorStop(0.72, 'rgba(56, 10, 6, ' + (0.14 * pulse).toFixed(3) + ')');
      vg.addColorStop(1, 'rgba(32, 4, 4, ' + (0.36 * pulse).toFixed(3) + ')');
      ctx.fillStyle = vg;
      ctx.fillRect(0, 0, viewW, viewH);
      ctx.restore();
    }

    // Bấm vào Trọng Tài để đọc nhanh luật thi đấu (chặn luôn không phát đòn vào Trọng Tài)
    if (typeof window !== 'undefined' && !window.__cbRefClickBound) {
      window.__cbRefClickBound = true;
      window.addEventListener('pointerdown', function (ev) {
        if (!lastScreenRef.active || !lastScreenRef.viewW || !isInArena()) return;
        var canvas = document.querySelector('canvas');
        if (!canvas || ev.target !== canvas) return;
        var rect = canvas.getBoundingClientRect();
        if (!rect.width || !rect.height) return;
        var lx = (ev.clientX - rect.left) * (lastScreenRef.viewW / rect.width);
        var ly = (ev.clientY - rect.top) * (lastScreenRef.viewH / rect.height);
        var hit = Math.abs(lx - lastScreenRef.x) <= 22 && ly >= lastScreenRef.y - 46 && ly <= lastScreenRef.y + 12;
        if (!hit) return;

        ev.stopPropagation();
        ev.preventDefault();
        var nowSec = (NS.Game && NS.Game.time) || (Date.now() / 1000);
        manualRuleIndex = (manualRuleIndex + 1) % REFEREE_RULES.length;
        manualRuleUntil = nowSec + 6.5;
        var msg = REFEREE_RULES[manualRuleIndex];
        if (NS.HUD && NS.HUD.setCaption) NS.HUD.setCaption(msg);
        if (NS.HUD && NS.HUD.toast) NS.HUD.toast(msg);
      }, true);
    }

    var origDraw = NS.GiaoLong.draw;
    NS.GiaoLong.draw = function (ctx, camX, camY, viewW, viewH, nowSec, enemies, quality) {
      origDraw.call(this, ctx, camX, camY, viewW, viewH, nowSec, enemies, quality);
      var inArena = isInArena();
      if (!inArena) {
        wasInArena = false;
        lastScreenRef.active = false;
        if (isInSoloDuelArena()) {
          try {
            drawOpponentHostileMarker(ctx, camX, camY, nowSec);
          } catch (_e2) { }
        }
        return;
      }
      lastScreenRef.viewW = viewW;
      lastScreenRef.viewH = viewH;
      if (!wasInArena) {
        wasInArena = true;
        enteredAtSec = nowSec;
        manualRuleIndex = -1;
      }
      try {
        drawWarRing(ctx, Math.round(CENTER_X - camX), Math.round(CENTER_Y - camY), nowSec);
        drawCornerBraziers(ctx, camX, camY, nowSec);
        drawEmbers(ctx, camX, camY, viewW, viewH, nowSec);
        drawRefereeNPC(ctx, camX, camY, nowSec);
        drawOpponentHostileMarker(ctx, camX, camY, nowSec);
        drawBattleVignette(ctx, viewW, viewH, nowSec);
      } catch (_e) { }
    };
  };
})();

/* ============================================================================
 * TIÊU XA TIÊN HIỆP — UPGRADED 4-TIER ESCORT CARRIAGE RENDERER & AUTO-ESCORT FIX
 * - Vẽ lại 4 hạng Tiêu Xa (Trắng · Lục · Đỏ · Vàng) từ sprite-sheet độ nét cao:
 *   `assets/sprites/mob/tieu_xa_sheet.png?v=tx1` (4x1, mỗi ô 360x260)
 * - Hiệu ứng 60 FPS:
 *   + Xóc nảy bánh xe & bụi đường khi lăn bánh theo chủ nhân
 *   + Đèn lồng phát quang & hào quang linh khí theo hạng (Bạc / Ngọc Lục / Chu Sa / Hoàng Kim)
 *   + Sợi dây linh khí nối từ càng xe tới người áp tải
 * - Mở khóa chức năng Tự Động Vận Tiêu hoạt động mượt ngay từ chuyến đầu & mọi khung giờ.
 * ============================================================================ */
(function () {
  'use strict';

  var TWO_PI = Math.PI * 2;
  var SHEET_SRC = 'assets/sprites/mob/tieu_xa_sheet.png?v=tx1';
  var CELL_W = 360;
  var CELL_H = 260;

  var TIER_CFG = {
    trang: { col: 0, w: 122, h: 88, barY: 88,  glow: '236,232,220', core: '255,250,232', spark: '#f2efe6', lx: 0.23, ly: -0.58 },
    luc:   { col: 1, w: 130, h: 94, barY: 94,  glow: '72,224,158',  core: '215,255,236', spark: '#68f0b8', lx: 0.25, ly: -0.54 },
    do:    { col: 2, w: 136, h: 98, barY: 100, glow: '255,102,42',  core: '255,232,168', spark: '#ff8a48', lx: 0.26, ly: -0.56 },
    vang:  { col: 3, w: 146, h: 105,barY: 108, glow: '255,204,64',  core: '255,252,210', spark: '#ffe078', lx: 0.26, ly: -0.56 }
  };

  var img = null;
  var loaded = false;

  function preload() {
    if (img || typeof Image === 'undefined') return;
    img = new Image();
    img.onload = function () { loaded = true; };
    img.src = SHEET_SRC;
  }

  function installUpgrade() {
    var NS = window.__ns_;
    if (!NS || NS.__tieuXaUpgraded) return;
    NS.__tieuXaUpgraded = true;
    preload();

    // 1. Mở khóa Tự Động Vận Tiêu ngay từ chuyến 1 & không khóa giờ test
    if (NS.VanTieu) {
      NS.VanTieu.moTuChay = function () { return true; };
      NS.VanTieu.dangMo = function () { return true; };
    }

    // 2. Điều chỉnh chiều cao thanh máu & bóng đổ khớp 4 mẫu Tiêu Xa mới
    if (NS.ENEMY_DEFS) {
      Object.keys(TIER_CFG).forEach(function (k) {
        var def = NS.ENEMY_DEFS['tieu_xa_' + k];
        if (def) {
          def.barY = TIER_CFG[k].barY;
          def.barW = 54;
          def.shadow = { rx: Math.round(TIER_CFG[k].w * 0.38), ry: 9, dx: 0, dy: 2 };
        }
      });
    }

    // 3. Nâng cấp trình vẽ NS.TieuXaArt.ve
    var art = NS.TieuXaArt || (NS.TieuXaArt = {});
    var origVe = art.ve;

    art.ve = function (ctx, e) {
      if (!e || !e.def) return origVe ? origVe.apply(art, arguments) : false;
      preload();
      if (!loaded || !img || !img.width) {
        return origVe ? origVe.apply(art, arguments) : false;
      }

      var hang = e.def.tieuXaHang || 'trang';
      var cfg = TIER_CFG[hang] || TIER_CFG.trang;
      var t = (e.drawTime != null ? e.drawTime : e.animTime) || (performance.now() / 1000);
      var dir = (e.dir || 1) < 0 ? -1 : 1;
      var isFlash = ctx.globalCompositeOperation === 'lighter';
      var quality = NS.Quality ? NS.Quality.tier : 2;

      // Theo dõi di chuyển để tạo nhịp xóc bánh xe + bụi đường + VFX trúng đòn
      if (e._txT !== t) {
        var dmx = e._wx == null ? 0 : e.x - e._wx;
        var dmy = e._wy == null ? 0 : e.y - e._wy;
        var moved = Math.abs(dmx) + Math.abs(dmy);
        e._wx = e.x;
        e._wy = e.y;
        e._txT = t;
        e._txDi = moved > 0.35 || e.state === 'chase';

        if (quality >= 1) {
          var dust = e._bui || (e._bui = []);
          if (e._txDi && (!dust.length || t - dust[dust.length - 1].t > 0.14)) {
            dust.push({ ox: -dir * (cfg.w * 0.24), oy: -2, t: t, sz: 4 + Math.random() * 3 });
            if (dust.length > 5) dust.shift();
          }
          for (var di = dust.length - 1; di >= 0; di--) {
            if (t - dust[di].t > 0.55 || t < dust[di].t) dust.splice(di, 1);
          }
        }

        var hpMax = e.hpMax || 1;
        if (e._txHp != null && e.hp < e._txHp - 0.5) {
          e._txRung = t + 0.18;
          if (NS.TieuXaFX && NS.TieuXaFX.trung) NS.TieuXaFX.trung(e);
        }
        e._txHp = e.hp;
      }

      // 1. Vẽ dây kéo linh khí nối càng xe tới người chơi đang áp tải (nếu ở gần)
      if (!isFlash && NS.SceneWorld && NS.SceneWorld.player && NS.VanTieuUI && NS.VanTieuUI.chuyen) {
        var pl = NS.SceneWorld.player;
        var pdx = pl.x - e.x;
        var pdy = pl.y - e.y;
        var pdist = Math.hypot(pdx, pdy);
        if (pdist > 22 && pdist < 325) {
          var sx0 = dir * (cfg.w * 0.34);
          var sy0 = -16;
          var tx0 = pdx;
          var ty0 = pdy - 22;
          var sag = Math.max(6, Math.min(22, (1 - pdist / 320) * 20));
          ctx.save();
          ctx.strokeStyle = 'rgba(' + cfg.glow + ', 0.42)';
          ctx.lineWidth = 3.2;
          ctx.beginPath();
          ctx.moveTo(sx0, sy0);
          ctx.quadraticCurveTo((sx0 + tx0) * 0.5, Math.max(sy0, ty0) + sag, tx0, ty0);
          ctx.stroke();

          ctx.strokeStyle = 'rgba(' + cfg.core + ', 0.88)';
          ctx.lineWidth = 1.2;
          ctx.beginPath();
          ctx.moveTo(sx0, sy0);
          ctx.quadraticCurveTo((sx0 + tx0) * 0.5, Math.max(sy0, ty0) + sag, tx0, ty0);
          ctx.stroke();
          ctx.restore();
        }
      }

      // 2. Hào quang dưới bánh xe + bụi đường lăn bánh
      if (!isFlash && quality >= 1) {
        var pulse = 0.78 + 0.22 * Math.sin(t * 3.2);
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        var rg = ctx.createRadialGradient(0, -4, 6, 0, -4, cfg.w * 0.52);
        rg.addColorStop(0, 'rgba(' + cfg.glow + ', ' + (0.20 * pulse).toFixed(3) + ')');
        rg.addColorStop(0.65, 'rgba(' + cfg.glow + ', ' + (0.09 * pulse).toFixed(3) + ')');
        rg.addColorStop(1, 'rgba(' + cfg.glow + ', 0)');
        ctx.fillStyle = rg;
        ctx.beginPath();
        ctx.ellipse(0, -4, cfg.w * 0.52, cfg.h * 0.18, 0, 0, TWO_PI);
        ctx.fill();
        ctx.restore();

        if (e._bui && e._bui.length) {
          ctx.save();
          for (var bi = 0; bi < e._bui.length; bi++) {
            var bp = e._bui[bi];
            var u = Math.min(1, (t - bp.t) / 0.55);
            ctx.fillStyle = 'rgba(218, 200, 168, ' + ((1 - u) * 0.36).toFixed(3) + ')';
            ctx.beginPath();
            ctx.arc(bp.ox - dir * u * 14, bp.oy - u * 8, bp.sz * (0.7 + u * 0.8), 0, TWO_PI);
            ctx.fill();
          }
          ctx.restore();
        }
      }

      // 3. Nhịp xóc bánh xe khi di chuyển & rung nhẹ khi trúng đòn
      var bounceY = e._txDi ? (-Math.abs(Math.sin(t * 11.5)) * 2.4) : (Math.sin(t * 2.2) * 0.6);
      var tilt = e._txDi ? (Math.sin(t * 11.5) * 0.022) : 0;
      var shakeX = (e._txRung && t < e._txRung) ? Math.sin(t * 62) * 3.2 : 0;

      // 4. Vẽ Sprite Tiêu Xa (gốc quay PHẢI, lật ngang khi quay TRÁI)
      ctx.save();
      ctx.translate(Math.round(shakeX), Math.round(bounceY));
      if (tilt) ctx.rotate(tilt);
      if (dir < 0) ctx.scale(-1, 1);
      ctx.imageSmoothingEnabled = true;

      ctx.drawImage(
        img,
        cfg.col * CELL_W, 0, CELL_W, CELL_H,
        -cfg.w * 0.5, -cfg.h * 0.94, cfg.w, cfg.h
      );
      ctx.restore();

      // 5. Đèn lồng phát sáng ấm & hạt linh khí bay quanh Tiêu Xa hạng Lục/Đỏ/Vàng
      if (!isFlash && quality >= 1) {
        var lx = dir * (cfg.w * cfg.lx) + shakeX;
        var ly = cfg.h * cfg.ly + bounceY;
        var lr = 16 + Math.sin(t * 4.5) * 2.5;
        ctx.save();
        ctx.globalCompositeOperation = 'lighter';
        var lg = ctx.createRadialGradient(lx, ly, 2, lx, ly, lr);
        lg.addColorStop(0, 'rgba(' + cfg.core + ', 0.68)');
        lg.addColorStop(0.5, 'rgba(' + cfg.glow + ', 0.28)');
        lg.addColorStop(1, 'rgba(' + cfg.glow + ', 0)');
        ctx.fillStyle = lg;
        ctx.beginPath();
        ctx.arc(lx, ly, lr, 0, TWO_PI);
        ctx.fill();

        if (hang !== 'trang' && quality >= 2) {
          var sparkCount = hang === 'vang' ? 8 : (hang === 'do' ? 6 : 4);
          for (var si = 0; si < sparkCount; si++) {
            var sp = (t * 0.55 + si / sparkCount) % 1;
            var ang = si * 1.9 + t * 1.4;
            var px = Math.cos(ang) * (cfg.w * 0.36);
            var py = -12 - sp * (cfg.h * 0.85);
            var sa = Math.sin(sp * Math.PI) * 0.85;
            ctx.fillStyle = 'rgba(' + cfg.core + ', ' + sa.toFixed(3) + ')';
            ctx.fillRect(Math.round(px), Math.round(py), si % 2 === 0 ? 3 : 2, si % 2 === 0 ? 3 : 2);
          }
        }
        ctx.restore();
      }

      return true;
    };
  }

  if (typeof document !== 'undefined') {
    preload();
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', installUpgrade);
    } else {
      installUpgrade();
    }
    setTimeout(installUpgrade, 150);
  }
})();

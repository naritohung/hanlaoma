'use strict';

const $ = (s) => document.querySelector(s);
const $$ = (s) => Array.from(document.querySelectorAll(s));
const THEME_KEY = 'tutien2d_admin_theme';
const ART_BASE = 'https://art.local/';

let currentNav = 'dash';
let gameDataCache = null;
let currentGdTab = 'items';
let currentItemCat = 'all';

const ITEM_SLOTS = [
  { id: '', label: '— Không mặc (vật phẩm/tiêu hao)' },
  { id: 'vu_khi', label: 'Vũ khí (vu_khi)' },
  { id: 'ao', label: 'Áo / Ngoại trang (ao)' },
  { id: 'phi_hanh', label: 'Phi hành / Cánh / Thú cưỡi (phi_hanh)' },
  { id: 'mu', label: 'Mũ / Trâm (mu)' },
  { id: 'giap', label: 'Giáp hộ thân (giap)' },
  { id: 'giay', label: 'Giày / Hài (giay)' },
  { id: 'nhan', label: 'Nhẫn / Giới chỉ (nhan)' },
  { id: 'phap_boi', label: 'Pháp bội / Ngọc bội (phap_boi)' },
  { id: 'hu_anh', label: 'Hư ảnh / Độn quang (hu_anh)' },
];

const ITEM_TYPES = [
  { id: 'vu_khi', label: 'Vũ khí (vu_khi)' },
  { id: 'vat_pham', label: 'Trang bị / Vật phẩm (vat_pham)' },
  { id: 'bi_tich', label: 'Bí tịch (bi_tich)' },
  { id: 'dan_duoc', label: 'Đan dược (dan_duoc)' },
  { id: 'phu_chu', label: 'Phù chú (phu_chu)' },
  { id: 'tran_ban', label: 'Trận bàn (tran_ban)' },
  { id: 'thuc_pham', label: 'Thực phẩm (thuc_pham)' },
  { id: 'duoc_lieu', label: 'Dược liệu (duoc_lieu)' },
  { id: 'nguyen_lieu', label: 'Nguyên liệu (nguyen_lieu)' },
  { id: 'nguyen_lieu_ren_khi', label: 'Nguyên liệu rèn khí (nguyen_lieu_ren_khi)' },
  { id: 'hat_giong', label: 'Hạt giống (hat_giong)' },
  { id: 'tien_te', label: 'Tiền tệ (tien_te)' },
  { id: 'nhiem_vu', label: 'Nhiệm vụ (nhiem_vu)' },
];

const ITEM_CATEGORIES = [
  { id: 'all', label: 'Tất cả', match: () => true },
  { id: 'equip_all', label: '🛡 Tất cả trang bị', match: (x) => !!x.slot },
  { id: 'vu_khi', label: '⚔ Vũ khí', match: (x) => x.slot === 'vu_khi' },
  { id: 'ao', label: '👘 Áo / Ngoại trang', match: (x) => x.slot === 'ao' },
  { id: 'phi_hanh', label: '🪽 Phi hành', match: (x) => x.slot === 'phi_hanh' },
  { id: 'mu', label: '🎩 Mũ', match: (x) => x.slot === 'mu' },
  { id: 'giap', label: '🛡 Giáp', match: (x) => x.slot === 'giap' },
  { id: 'giay', label: '👟 Giày', match: (x) => x.slot === 'giay' },
  { id: 'nhan', label: '💍 Nhẫn', match: (x) => x.slot === 'nhan' },
  { id: 'phap_boi', label: '🔮 Pháp bội', match: (x) => x.slot === 'phap_boi' },
  { id: 'hu_anh', label: '✨ Hư ảnh', match: (x) => x.slot === 'hu_anh' },
  { id: 'bi_tich', label: '📜 Bí tịch', match: (x) => x.type === 'bi_tich' },
  { id: 'consumable', label: '💊 Đan / Phù', match: (x) => ['dan_duoc', 'phu_chu', 'thuc_pham', 'thuc_an_linh_thu'].includes(x.type) },
  { id: 'material', label: '🌿 Nguyên liệu / Khác', match: (x) => !x.slot && x.type !== 'bi_tich' && !['dan_duoc', 'phu_chu', 'thuc_pham', 'thuc_an_linh_thu'].includes(x.type) },
];

const SLOT_LABELS = {
  vu_khi: 'Vũ khí', ao: 'Áo', phi_hanh: 'Phi hành', mu: 'Mũ', giap: 'Giáp',
  giay: 'Giày', nhan: 'Nhẫn', phap_boi: 'Pháp bội', hu_anh: 'Hư ảnh',
};

const SPECIAL_OPT_PRESETS = {
  lifesteal: { label: 'Hút huyết', sample: { pct: 0.1, pvp: 0.05 } },
  poison: { label: 'Trúng độc', sample: { chance: 0.25, time: 3, dps: 10 } },
  burn: { label: 'Thiêu đốt', sample: { chance: 0.2, time: 3, dps: 12 } },
  wound: { label: 'Trọng thương', sample: { chance: 0.25, time: 4, cut: 0.3 } },
  fear: { label: 'Khiếp sợ', sample: { chance: 0.12, time: 1.5 } },
  thunder: { label: 'Sấm sét', sample: { chance: 0.15, mult: 0.6 } },
  phanDon: { label: 'Phản đòn', sample: 0.08 },
  xuyenKich: { label: 'Xuyên kích / Xuyên giáp', sample: 0.12 },
  mpOnHit: { label: 'Hồi MP khi đánh', sample: 5 },
  phanQuang: { label: 'Phản quang', sample: { pct: 0.15 } },
  phanChan: { label: 'Phản chấn', sample: { pct: 0.12, r: 80 } },
  trien: { label: 'Triền thân (làm chậm)', sample: { chance: 0.25, slow: 0.3, time: 2 } },
  longGiap: { label: 'Long giáp (khiên)', sample: { pct: 0.15, cd: 20 } },
  hasteProc: { label: 'Tăng tốc đột biến', sample: { chance: 0.15, mult: 1.25, time: 3 } },
  hanhNgoa: { label: 'Hành ngoa (tốc chạy)', sample: { pct: 0.1 } },
  linhGioi: { label: 'Linh giới', sample: { r: 90, pct: 0.1 } },
  chuong: { label: 'Chuông hộ thể', sample: { cd: 25, shield: 120 } },
  phapBao: { label: 'Pháp bảo chủ động', sample: { cd: 18, coef: 1.2 } },
  boDo: { label: 'Bộ đồ (Set bonus)', sample: { id: 'custom_set', pieces: 2 } },
};

const CORE_OPT_KEYS = new Set(['atkBonus', 'hpBonus', 'mpBonus', 'bpBonus', 'spBonus', 'mpRegen', 'spRegen', 'giamNhan', 'resistBonus', 'fly']);
let currentResCat = 'items';
let lastSnap = null;
let toastTimer = null;
let modalSubmitFn = null;
let serverOnline = false;
let reconnectTimer = null;

// Sprite sheet single-frame cropper cache (prevents showing multi-frame sprite grids)
const croppedFrameCache = new Map();

function artUrl(rel) {
  return ART_BASE + String(rel || '').split('/').map(encodeURIComponent).join('/');
}

function normalizeArt(art) {
  if (!art) return null;
  if (typeof art === 'string') return art ? { p: art, fw: 0, fh: 0 } : null;
  if (art.p) return { p: art.p, fw: Number(art.fw || 0), fh: Number(art.fh || 0) };
  return null;
}

function inferAutoSheetFrame(w, h, relPath) {
  const low = (relPath || '').toLowerCase();
  if (low.includes('full-sheet.png')) {
    return w >= 1600 ? [128, 160] : [64, 128];
  }
  if (w <= 180 && h <= 180) return null;
  // Detect sprite strips/grids (mobs, pets, mounts, fx, aura, weapons strip)
  const isSheetFolder =
    low.startsWith('sprites/mob/') ||
    low.startsWith('sprites/costumes/') ||
    low.startsWith('sprites/linh_sung/') ||
    low.startsWith('sprites/mount/') ||
    low.startsWith('sprites/fx/') ||
    low.startsWith('sprites/aura/') ||
    w > h * 2.1;
  if (!isSheetFolder) return null;

  // Horizontal strip (e.g. 832x208 => 4x1)
  if (w >= h * 2.2 && h <= 360) {
    const cols = Math.max(2, Math.round(w / h));
    if (cols <= 16) return [Math.floor(w / cols), h];
  }
  // Multi-row grid (e.g. 816x516, 1680x448, 540x360)
  let best = null;
  for (const cols of [4, 5, 6, 7, 8, 3, 2]) {
    for (const rows of [4, 3, 2, 1, 5]) {
      if (w % cols !== 0 || h % rows !== 0) continue;
      const fw = w / cols;
      const fh = h / rows;
      if (fw < 24 || fh < 24 || fw > 360 || fh > 360) continue;
      const ratio = fw / fh;
      if (ratio < 0.35 || ratio > 2.6) continue;
      const score = Math.abs(Math.log(ratio)) + (cols === 4 ? -0.08 : 0);
      if (!best || score < best.score) best = { fw, fh, score };
    }
  }
  return best ? [best.fw, best.fh] : null;
}

function cropSingleFrameToDataUrl(img, fw, fh) {
  const w = img.naturalWidth || img.width;
  const h = img.naturalHeight || img.height;
  const cw = Math.min(fw, w);
  const ch = Math.min(fh, h);
  const tmp = document.createElement('canvas');
  tmp.width = cw;
  tmp.height = ch;
  const ctx = tmp.getContext('2d', { willReadFrequently: true });
  ctx.imageSmoothingEnabled = false;
  ctx.drawImage(img, 0, 0, cw, ch, 0, 0, cw, ch);

  // Trim transparent padding around frame 0 so character/mob sits large & centered
  try {
    const data = ctx.getImageData(0, 0, cw, ch).data;
    let minX = cw, minY = ch, maxX = -1, maxY = -1;
    for (let y = 0; y < ch; y++) {
      for (let x = 0; x < cw; x++) {
        if (data[(y * cw + x) * 4 + 3] > 12) {
          if (x < minX) minX = x;
          if (x > maxX) maxX = x;
          if (y < minY) minY = y;
          if (y > maxY) maxY = y;
        }
      }
    }
    if (maxX >= minX && maxY >= minY) {
      const tw = maxX - minX + 1;
      const th = maxY - minY + 1;
      const out = document.createElement('canvas');
      out.width = tw;
      out.height = th;
      const octx = out.getContext('2d');
      octx.imageSmoothingEnabled = false;
      octx.drawImage(tmp, minX, minY, tw, th, 0, 0, tw, th);
      return out.toDataURL('image/png');
    }
  } catch { }
  return tmp.toDataURL('image/png');
}

function hydrateSmartImages(container = document) {
  const imgs = container.querySelectorAll('img[data-art-path]');
  imgs.forEach((el) => {
    const rel = el.dataset.artPath;
    if (!rel || el.dataset.hydrated === '1') return;
    el.dataset.hydrated = '1';
    const fw = Number(el.dataset.fw || 0);
    const fh = Number(el.dataset.fh || 0);
    const autoCrop = el.dataset.autoCrop === '1';
    const cacheKey = `${rel}:${fw}x${fh}:${autoCrop ? 1 : 0}`;

    if (croppedFrameCache.has(cacheKey)) {
      const cached = croppedFrameCache.get(cacheKey);
      el.src = cached.url;
      if (cached.isSheet && el.parentElement && el.parentElement.classList.contains('res-preview')) {
        const tag = el.parentElement.querySelector('.res-tag');
        if (tag) tag.hidden = false;
      }
      return;
    }

    const rawUrl = artUrl(rel);
    if (fw <= 0 && !autoCrop) {
      el.src = rawUrl;
      return;
    }

    const loader = new Image();
    loader.crossOrigin = 'anonymous';
    loader.onload = () => {
      const nw = loader.naturalWidth;
      const nh = loader.naturalHeight;
      let useFw = fw;
      let useFh = fh;
      if (useFw <= 0 && autoCrop) {
        const inferred = inferAutoSheetFrame(nw, nh, rel);
        if (inferred) { useFw = inferred[0]; useFh = inferred[1]; }
      }
      if (useFw > 0 && useFh > 0 && (nw > useFw || nh > useFh)) {
        const cropped = cropSingleFrameToDataUrl(loader, useFw, useFh);
        croppedFrameCache.set(cacheKey, { url: cropped, isSheet: true });
        el.src = cropped;
        if (el.parentElement && el.parentElement.classList.contains('res-preview')) {
          const tag = el.parentElement.querySelector('.res-tag');
          if (tag) tag.hidden = false;
        }
      } else {
        croppedFrameCache.set(cacheKey, { url: rawUrl, isSheet: false });
        el.src = rawUrl;
      }
    };
    loader.onerror = () => { el.src = 'bearlogo.png'; };
    loader.src = rawUrl;
  });
}

function artThumb(art, fallbackText = '?', lg = false) {
  const cls = lg ? 'art-thumb lg' : 'art-thumb';
  const spec = normalizeArt(art);
  if (!spec) {
    const ch = String(fallbackText || '?').trim().slice(0, 2).toUpperCase();
    return `<span class="${cls}"><span class="art-fallback">${esc(ch)}</span></span>`;
  }
  const needsCrop = spec.fw > 0 && spec.fh > 0;
  if (needsCrop) {
    return `<span class="${cls}"><img data-art-path="${esc(spec.p)}" data-fw="${spec.fw}" data-fh="${spec.fh}" alt=""></span>`;
  }
  return `<span class="${cls}"><img src="${artUrl(spec.p)}" loading="lazy" alt="" onerror="this.src='bearlogo.png'"></span>`;
}

function userAvatarThumb(u) {
  if (u.hasChar && u.charAvatar && u.charAvatar.p) {
    return artThumb(u.charAvatar, u.charName || u.username, false);
  }
  return `<span class="art-thumb" title="Chưa tạo nhân vật"><img src="bearlogo.png" class="bear-avatar" alt="BEAR"></span>`;
}

// Canvas Minimap renderer for all 44 game maps
function drawMinimap(canvas, map, large = false) {
  if (!canvas || !map) return;
  const dpr = window.devicePixelRatio || 1;
  const cssW = large ? (canvas.clientWidth || 460) : 96;
  const cssH = large ? 280 : 60;
  canvas.width = Math.round(cssW * dpr);
  canvas.height = Math.round(cssH * dpr);
  const ctx = canvas.getContext('2d');
  ctx.scale(dpr, dpr);

  const theme = map.theme || { bg: '#1b3a2b', grid: '#254d39', accent: '#34d399', label: 'Linh Sơn' };
  const cols = Math.max(10, Number(map.cols || 60));
  const rows = Math.max(10, Number(map.rows || 40));
  const pad = large ? 18 : 5;
  const w = cssW - pad * 2;
  const h = cssH - pad * 2;
  const sx = (tx) => pad + (Math.max(0, Math.min(cols, tx)) / cols) * w;
  const sy = (ty) => pad + (Math.max(0, Math.min(rows, ty)) / rows) * h;

  // Background gradient
  const grad = ctx.createLinearGradient(0, 0, cssW, cssH);
  grad.addColorStop(0, theme.bg);
  grad.addColorStop(1, '#0c1018');
  ctx.fillStyle = grad;
  ctx.fillRect(0, 0, cssW, cssH);

  // Inner map bounds & grid
  ctx.strokeStyle = theme.grid;
  ctx.lineWidth = 1;
  const stepX = large ? 6 : 4;
  const stepY = large ? 4 : 3;
  for (let i = 0; i <= stepX; i++) {
    const x = pad + (w / stepX) * i;
    ctx.beginPath(); ctx.moveTo(x, pad); ctx.lineTo(x, pad + h); ctx.stroke();
  }
  for (let j = 0; j <= stepY; j++) {
    const y = pad + (h / stepY) * j;
    ctx.beginPath(); ctx.moveTo(pad, y); ctx.lineTo(pad + w, y); ctx.stroke();
  }

  // Safe zone border tint
  ctx.strokeStyle = map.safe ? 'rgba(34,197,94,0.65)' : theme.accent + '66';
  ctx.lineWidth = large ? 1.5 : 1;
  ctx.strokeRect(pad, pad, w, h);

  // Regular mobs (coral) & Bosses (purple/gold ring)
  (map.mobPts || []).forEach((m) => {
    const x = sx(m.tx);
    const y = sy(m.ty);
    if (m.boss) {
      ctx.fillStyle = '#f43f5e';
      ctx.beginPath(); ctx.arc(x, y, large ? 5.5 : 2.6, 0, Math.PI * 2); ctx.fill();
      ctx.strokeStyle = '#fbbf24';
      ctx.lineWidth = large ? 1.8 : 1;
      ctx.beginPath(); ctx.arc(x, y, large ? 8.5 : 4.2, 0, Math.PI * 2); ctx.stroke();
    } else {
      ctx.fillStyle = 'rgba(251, 146, 60, 0.85)';
      ctx.beginPath(); ctx.arc(x, y, large ? 3.2 : 1.7, 0, Math.PI * 2); ctx.fill();
    }
  });

  // Portals (cyan diamonds)
  const seenPortalTo = new Set();
  (map.portalPts || []).forEach((p) => {
    const x = sx(p.tx);
    const y = sy(p.ty);
    const r = large ? 5 : 2.4;
    ctx.fillStyle = '#38bdf8';
    ctx.beginPath();
    ctx.moveTo(x, y - r); ctx.lineTo(x + r, y); ctx.lineTo(x, y + r); ctx.lineTo(x - r, y);
    ctx.closePath(); ctx.fill();
    if (large && p.to && !seenPortalTo.has(p.to)) {
      seenPortalTo.add(p.to);
      ctx.fillStyle = '#bae6fd';
      ctx.font = '600 10px "Segoe UI", sans-serif';
      ctx.fillText('→ ' + p.to, Math.min(cssW - 90, x + 7), Math.max(14, y + 3));
    }
  });

  // Spawn marker (bright gold star/dot)
  if (map.spawn) {
    const x = sx(map.spawn.tx);
    const y = sy(map.spawn.ty);
    ctx.fillStyle = '#fde047';
    ctx.beginPath(); ctx.arc(x, y, large ? 4.5 : 2.3, 0, Math.PI * 2); ctx.fill();
    if (large) {
      ctx.fillStyle = '#fef08a';
      ctx.font = '700 10px "Segoe UI", sans-serif';
      ctx.fillText('Spawn', Math.min(cssW - 50, x + 7), Math.max(14, y - 5));
    }
  }

  // Online players (emerald dots)
  (map.playerPts || []).forEach((pl) => {
    const x = sx(pl.tx);
    const y = sy(pl.ty);
    ctx.fillStyle = '#22c55e';
    ctx.beginPath(); ctx.arc(x, y, large ? 4.5 : 2.4, 0, Math.PI * 2); ctx.fill();
    if (large && pl.name) {
      ctx.fillStyle = '#86efac';
      ctx.font = '600 10px "Segoe UI", sans-serif';
      ctx.fillText(pl.name, Math.min(cssW - 80, x + 6), Math.max(14, y + 3));
    }
  });

  if (large) {
    ctx.fillStyle = 'rgba(255,255,255,0.65)';
    ctx.font = '600 11px Consolas, monospace';
    ctx.fillText(`${cols}×${rows} tiles · ${theme.label}`, pad + 6, cssH - pad - 6);
  }
}

function hydrateMinimaps(container = document) {
  const list = container.querySelectorAll('canvas[data-map-id]');
  if (!list.length || !gameDataCache) return;
  const byId = new Map((gameDataCache.maps || []).map((m) => [m.id, m]));
  list.forEach((cv) => {
    const m = byId.get(cv.dataset.mapId);
    if (m) drawMinimap(cv, m, cv.dataset.large === '1');
  });
}

// Local Named Pipe bridge via WebView2 postMessage (0 HTTP calls)
const pendingIpc = new Map();
let ipcSeq = 0;

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener('message', (ev) => {
    const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
    if (!msg || !msg.reqId) return;
    const entry = pendingIpc.get(msg.reqId);
    if (!entry) return;
    pendingIpc.delete(msg.reqId);
    clearTimeout(entry.timer);
    entry.resolve({ status: msg.status || 200, data: msg.data || {} });
  });
}

function ipcSend(payload, timeoutMs = 8000) {
  return new Promise((resolve) => {
    if (!(window.chrome && window.chrome.webview)) {
      resolve({ status: 503, data: { ok: false, offline: true, error: 'Chế độ WinForms IPC chưa sẵn sàng.' } });
      return;
    }
    const reqId = 'r' + (++ipcSeq);
    const timer = setTimeout(() => {
      pendingIpc.delete(reqId);
      resolve({ status: 504, data: { ok: false, offline: true, error: 'Quá thời gian phản hồi từ TuTien2D_Server.' } });
    }, timeoutMs);
    pendingIpc.set(reqId, { resolve, timer });
    window.chrome.webview.postMessage(Object.assign({ reqId }, payload));
  });
}

async function api(url, opts = {}) {
  const method = (opts.method || 'GET').toUpperCase();
  let body = {};
  if (typeof opts.body === 'string' && opts.body.trim()) {
    try { body = JSON.parse(opts.body); } catch { body = {}; }
  } else if (opts.body && typeof opts.body === 'object') {
    body = opts.body;
  }
  const res = await ipcSend({ type: 'api', method, path: url, body });
  if (res.data && res.data.offline) {
    setServerOffline(true);
  } else if (res.status < 500) {
    setServerOffline(false);
  }
  return res;
}

function setServerOffline(isOff) {
  serverOnline = !isOff;
  $('#offlineOverlay').hidden = !isOff;
  const badge = $('#statusBadge');
  badge.classList.toggle('off', isOff);
  $('#trangThai').textContent = isOff ? 'Chưa kết nối' : 'Đang chạy';
  if (isOff && !reconnectTimer) {
    reconnectTimer = setInterval(async () => {
      const r = await ipcSend({ type: 'api', method: 'GET', path: '/api/admin/ping', body: {} }, 2000);
      if (r.data && r.data.ok) {
        clearInterval(reconnectTimer);
        reconnectTimer = null;
        setServerOffline(false);
        await bootConnected();
      }
    }, 2000);
  } else if (!isOff && reconnectTimer) {
    clearInterval(reconnectTimer);
    reconnectTimer = null;
  }
}

function esc(s) {
  return String(s ?? '').replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
}

function fmtNum(n) {
  return Number(n || 0).toLocaleString('vi-VN');
}

function fmtUptime(sec) {
  sec = Math.max(0, Number(sec || 0));
  const h = Math.floor(sec / 3600);
  const m = Math.floor((sec % 3600) / 60);
  const s = sec % 60;
  return `${h}g ${m}p ${s}s`;
}

function showToast(msg) {
  const el = $('#toast');
  el.textContent = msg;
  el.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { el.hidden = true; }, 2800);
}

function openModal(title, html, onSubmit, okText = 'Lưu thay đổi') {
  $('#modalTitle').textContent = title;
  $('#modalBody').innerHTML = html;
  $('#modalOk').textContent = okText;
  $('#modalOk').hidden = typeof onSubmit !== 'function';
  modalSubmitFn = onSubmit || null;
  $('#modalBackdrop').hidden = false;
  hydrateSmartImages($('#modalBody'));
  hydrateMinimaps($('#modalBody'));
}

function closeModal() {
  $('#modalBackdrop').hidden = true;
  const modalBox = document.querySelector('#modalBackdrop .modal-box');
  if (modalBox) modalBox.classList.remove('modal-wide');
  modalSubmitFn = null;
}

function stripVi(s) {
  return String(s || '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase();
}

$('#modalClose').onclick = closeModal;
$('#modalCancel').onclick = closeModal;
$('#modalBackdrop').onclick = (e) => { if (e.target === $('#modalBackdrop')) closeModal(); };
$('#modalOk').onclick = async () => {
  if (typeof modalSubmitFn === 'function') await modalSubmitFn();
};

function applyTheme(theme) {
  document.documentElement.setAttribute('data-theme', theme);
  localStorage.setItem(THEME_KEY, theme);
}
applyTheme(localStorage.getItem(THEME_KEY) || 'dark');
$('#btnThemeToggle').onclick = () => {
  const cur = document.documentElement.getAttribute('data-theme');
  applyTheme(cur === 'dark' ? 'light' : 'dark');
};

$('#btnCollapseSb').onclick = () => $('#appShell').classList.toggle('sb-collapsed');

$('#btnStartSrv').onclick = async () => {
  $('#offlineMsg').innerHTML = 'Đang khởi chạy <strong>TuTien2D_Server</strong>, vui lòng chờ vài giây để tự kết nối...';
  const r = await ipcSend({ type: 'start-server' });
  if (r.data && r.data.ok) showToast(r.data.message);
  else showToast(r.data?.error || 'Không bật được server.');
};

$('#btnReconnect').onclick = async () => {
  const r = await api('/api/admin/ping');
  if (r.data && r.data.ok) await bootConnected();
  else showToast('Máy chủ chưa sẵn sàng.');
};

const TITLES = {
  dash: 'Bảng điều khiển',
  taikhoan: 'Quản lý Tài khoản (users)',
  nguoichoi: 'Quản lý Nhân vật (characters)',
  boss: 'Quản lý Boss Thế Giới',
  giftcode: 'Quản lý Giftcode',
  sect: 'Quản lý Tông Môn',
  rates: 'Quản lý Vòng Quay & Đập Đồ',
  gamedata: 'Dữ liệu Game (MySQL tutien2d)',
  res: 'Kho Tài Nguyên Game (RES)',
  anticheat: 'Phiên WebSocket & Nhật ký Anti-Cheat',
};

$$('#masterNav .sb-item').forEach((btn) => {
  btn.onclick = () => {
    currentNav = btn.dataset.nav;
    $$('#masterNav .sb-item').forEach((b) => b.classList.toggle('on', b === btn));
    $$('.view').forEach((v) => v.classList.toggle('active', v.id === 'view-' + currentNav));
    $('#pageTitle').textContent = TITLES[currentNav] || 'Quản trị';
    refreshCurrentView();
  };
});

async function ensureGameData() {
  if (gameDataCache) return gameDataCache;
  const { data } = await api('/api/admin/gamedata');
  if (data.ok) {
    gameDataCache = data;
    $('#tabGdItems').textContent = `Vật phẩm (${(data.items || []).length})`;
    $('#tabGdMaps').textContent = `Bản đồ (${(data.maps || []).length})`;
    $('#tabGdEnemies').textContent = `Quái & Boss (${(data.enemies || []).length})`;
    $('#tabGdSkills').textContent = `Kỹ năng (${(data.skills || []).length})`;
    $('#tabGdRealms').textContent = `Cảnh giới (${(data.realms || []).length})`;
  }
  return gameDataCache;
}

async function refreshCurrentView() {
  await loadSnapshot();
  if (!serverOnline) return;
  if (currentNav === 'taikhoan') await loadUsers();
  else if (currentNav === 'nguoichoi') await loadCharacters();
  else if (currentNav === 'boss') await loadBosses();
  else if (currentNav === 'giftcode') await loadGiftcodes();
  else if (currentNav === 'sect') await loadSects();
  else if (currentNav === 'rates') await loadRatesConfig();
  else if (currentNav === 'gamedata') { gameDataCache = null; await ensureGameData(); renderGameData(); }
  else if (currentNav === 'res') await loadResources();
  else if (currentNav === 'anticheat') await loadAntiCheat();
}

$('#btnRefresh').onclick = refreshCurrentView;
$('#btnSaveAll').onclick = async () => {
  const { data } = await api('/api/admin/save-all', { method: 'POST', body: JSON.stringify({ gc: false }) });
  if (data.ok) showToast(data.message);
};

async function loadSnapshot() {
  const { data } = await api('/api/admin/snapshot');
  if (!data.ok) return;
  lastSnap = data;
  $('#kpiPort').textContent = ':' + data.port;
  $('#kpiOnlineVal').textContent = `${data.onlinePlayers} Online`;
  $('#kpiOnlineSub').textContent = `${data.sessions} phiên WS · ${data.mapsCount} bản đồ`;
  $('#kpiProto').textContent = 'Proto ' + data.protocol;
  $('#kpiSysVal').textContent = `${data.ramMb} MB RAM`;
  $('#kpiSysSub').textContent = `Uptime ${fmtUptime(data.uptimeSec)} · ${data.threads} luồng`;
  $('#kpiCommVal').textContent = `${data.usersCount} tài khoản`;
  $('#kpiCommSub').textContent = `${data.charsCount} nhân vật · ${data.sectsCount} tông môn`;
  $('#kpiRateTag').textContent = `x${data.expUp} / x${data.stoneUp}`;
  const acOn = data.antiCheatEnabled !== false;
  $('#kpiBossVal').textContent = `${data.bossAlive} / ${data.bossTotal} Boss sống`;
  $('#kpiBossSub').textContent = `Giftcode: ${data.giftCount} · Anti-Cheat: ${acOn ? 'BẬT' : 'TẮT'} (${data.anticheatCount})`;
  $('#lblCmdRates').textContent = `EXP & Linh Thạch (x${data.expUp} / x${data.stoneUp})`;
  renderAntiCheatToggle(acOn);
  $('#snapUpdated').textContent = 'Cập nhật ' + new Date().toLocaleTimeString('vi-VN');
  $('#subMeta').textContent = `Local IPC · ${data.database}`;

  const setCnt = (id, val) => { const el = $(id); if (!el) return; el.textContent = val; el.hidden = !val; };
  setCnt('#cnt_taikhoan', data.usersCount);
  setCnt('#cnt_nguoichoi', data.charsCount);
  setCnt('#cnt_boss', data.bossAlive);
  setCnt('#cnt_gift', data.giftCount);
  setCnt('#cnt_sect', data.sectsCount);
  setCnt('#cnt_ac', data.anticheatCount);

  $('#maintLiveAlert').hidden = !data.maintActive;
  if (data.maintActive) $('#maintLiveText').textContent = `Máy chủ đang đếm ngược bảo trì: còn ${data.maintMinutes} phút...`;

  const kvs = [
    ['Tên máy chủ', data.serverName],
    ['Cổng Game HTTP / WS', String(data.port)],
    ['Kênh Admin Panel', 'Named Pipe (Nội bộ)'],
    ['CSDL MySQL', data.database],
    ['Hệ số EXP / Linh Thạch', `x${data.expUp} / x${data.stoneUp}`],
    ['Bộ nhớ sử dụng', `${data.ramMb} MB`],
  ];
  $('#diagGrid').innerHTML = kvs.map(([k, v]) => `<div class="sys-kv"><span>${esc(k)}</span><strong>${esc(v)}</strong></div>`).join('');

  $('#tbTopPower').innerHTML = (data.topPower || []).map((r, i) => `
    <tr>
      <td><strong>#${i + 1}</strong></td>
      <td>${esc(r.name || r.Name)}</td>
      <td><span class="badge blue">${esc(r.realmId || r.RealmId)}</span></td>
      <td class="num">${fmtNum(r.exp ?? r.Exp)}</td>
      <td class="num">${fmtNum(r.stones ?? r.Stones)}</td>
    </tr>
  `).join('') || '<tr><td colspan="5" class="muted">Chưa có nhân vật nào.</td></tr>';

  $('#tbRecentAc').innerHTML = (data.recentAntiCheat || []).map((l) => `
    <tr>
      <td>${esc(l.charName || ('#' + l.userId))}</td>
      <td><span class="badge red">${esc(l.violation)}</span></td>
      <td>${esc(l.detail)}</td>
      <td class="muted">${esc(l.createdAt)}</td>
    </tr>
  `).join('') || '<tr><td colspan="4" class="muted">Chưa ghi nhận hành vi gian lận nào.</td></tr>';
}

$('#cmdBroadcast').onclick = () => {
  openModal('Phát thông báo toàn máy chủ', `
    <div class="field"><label>Nội dung thông báo In-Game</label><textarea id="mBcText" rows="3" placeholder="Nhập thông báo gửi tới toàn bộ người chơi..."></textarea></div>
  `, async () => {
    const text = $('#mBcText').value.trim();
    if (!text) return;
    const { data } = await api('/api/admin/broadcast', { method: 'POST', body: JSON.stringify({ text }) });
    if (data.ok) { closeModal(); showToast(data.message); }
  }, 'Phát ngay');
};

$('#cmdRates').onclick = () => {
  openModal('Chỉnh hệ số EXP & Linh Thạch', `
    <div class="field"><label>Hệ số Đạo Hạnh (EXP x)</label><input id="mExpUp" type="number" min="1" max="100" value="${lastSnap?.expUp || 1}"></div>
    <div class="field"><label>Hệ số Linh Thạch (x)</label><input id="mStoneUp" type="number" min="1" max="100" value="${lastSnap?.stoneUp || 1}"></div>
  `, async () => {
    const expUp = Number($('#mExpUp').value) || 1;
    const stoneUp = Number($('#mStoneUp').value) || 1;
    const { data } = await api('/api/admin/rates', { method: 'POST', body: JSON.stringify({ expUp, stoneUp }) });
    if (data.ok) { closeModal(); showToast(`Đã cập nhật EXP x${expUp} · Linh Thạch x${stoneUp}`); loadSnapshot(); }
  }, 'Áp dụng ngay');
};

$('#cmdRespawnBoss').onclick = async () => {
  const { data } = await api('/api/admin/bosses/respawn', { method: 'POST', body: JSON.stringify({ all: true }) });
  if (data.ok) { showToast(data.message); loadSnapshot(); }
};

$('#cmdFlushGc').onclick = async () => {
  const { data } = await api('/api/admin/save-all', { method: 'POST', body: JSON.stringify({ gc: true }) });
  if (data.ok) { showToast(data.message); loadSnapshot(); }
};

$('#cmdSiteConfig').onclick = async () => {
  const { data } = await api('/api/admin/site-config');
  const w = (data && data.website) || {};
  const zaloLines = (w.zaloBoxes || []).map((b) => `${b.name} | ${b.url}`).join('\n');
  openModal('Cấu hình Web & Link Cộng Đồng (config.json)', `
    <div class="field"><label>Tên thương hiệu Game</label><input id="scBrand" value="${esc(w.brandName || 'Tu Tiên Origin')}"></div>
    <div class="field"><label>Khẩu hiệu phụ (Tagline)</label><input id="scTag" value="${esc(w.brandTagline || 'ONLINE MMORPG PIXEL')}"></div>
    <div class="field"><label>Tên miền (Domain)</label><input id="scDom" value="${esc(w.domain || 'tutienorigin.site')}"></div>
    <div class="field"><label>Thông báo đầu trang chủ</label><textarea id="scNotice" rows="2">${esc(w.noticeBanner || '')}</textarea></div>
    <div class="field"><label>Link Fanpage Facebook</label><input id="scFb" value="${esc(w.fanpageUrl || '')}"></div>
    <div class="field"><label>Link Nhóm Cộng Đồng Facebook</label><input id="scGroup" value="${esc(w.communityGroupUrl || '')}"></div>
    <div class="field"><label>Link Discord</label><input id="scDc" value="${esc(w.discordUrl || '')}"></div>
    <div class="field"><label>Danh sách Box Zalo (mỗi dòng: <code>Tên Box | https://zalo.me/...</code>)</label><textarea id="scZalo" rows="4">${esc(zaloLines)}</textarea></div>
  `, async () => {
    const zaloBoxes = $('#scZalo').value.split('\n').map((line) => line.trim()).filter(Boolean).map((line) => {
      const parts = line.split('|');
      return { name: (parts[0] || 'Box Zalo').trim(), url: (parts[1] || parts[0] || '').trim() };
    }).filter((x) => x.url);
    const payload = {
      brandName: $('#scBrand').value.trim(),
      brandTagline: $('#scTag').value.trim(),
      domain: $('#scDom').value.trim(),
      noticeBanner: $('#scNotice').value.trim(),
      fanpageUrl: $('#scFb').value.trim(),
      communityGroupUrl: $('#scGroup').value.trim(),
      discordUrl: $('#scDc').value.trim(),
      zaloBoxes,
    };
    const r = await api('/api/admin/site-config', { method: 'POST', body: JSON.stringify({ website: payload }) });
    if (r.data && r.data.ok) { closeModal(); showToast(r.data.message); }
    else showToast(r.data?.error || 'Lỗi lưu cấu hình website.');
  }, 'Lưu cấu hình');
};

$('#cmdEnvSetup').onclick = () => {
  openModal('Cài Môi Trường VPS (.NET 8 & WebView2)', `
    <div class="muted" style="line-height:1.6">
      Hỗ trợ cả <strong>Windows Server 2012 / 2012 R2</strong> (tự động dùng <strong>WebView2 v109.0.1518.78</strong> tương thích Win 2012) và <strong>Windows 10 / 11 / Server 2016+</strong>.<br><br>
      Trên VPS mới chưa có .NET 8, bạn cũng có thể bấm chạy trực tiếp file <code>cai-moi-truong-vps.bat</code> trong thư mục Server.
    </div>
    <div class="toolbar" style="margin-top:8px">
      <button type="button" class="btn btn-primary" id="btnRunEnvTool">Mở bộ cài tự động (.NET 8 + WebView2 + Port 41740)</button>
    </div>
    <div class="toolbar">
      <button type="button" class="btn btn-ghost" id="btnOpenWv2Url">Trang tải WebView2 (Microsoft)</button>
      <button type="button" class="btn btn-ghost" id="btnOpenNet8Url">Trang tải .NET 8.0 (Microsoft)</button>
    </div>
  `, null);
  $('#btnRunEnvTool').onclick = async () => {
    const r = await ipcSend({ type: 'open-env-setup' });
    if (r.data && r.data.ok) { showToast(r.data.message); closeModal(); }
    else showToast(r.data?.error || 'Không mở được bộ cài.');
  };
  $('#btnOpenWv2Url').onclick = () => ipcSend({ type: 'open-url', url: 'https://developer.microsoft.com/en-us/microsoft-edge/webview2/' });
  $('#btnOpenNet8Url').onclick = () => ipcSend({ type: 'open-url', url: 'https://dotnet.microsoft.com/en-us/download/dotnet/8.0' });
};

$('#cmdMaint').onclick = () => {
  openModal('Bắt đầu đếm ngược bảo trì', `
    <div class="field"><label>Số phút đếm ngược trước khi dừng server</label><input id="mMaintMin" type="number" min="1" max="120" value="5"></div>
  `, async () => {
    const minutes = Number($('#mMaintMin').value) || 5;
    const { data } = await api('/api/admin/maintenance', { method: 'POST', body: JSON.stringify({ minutes }) });
    if (data.ok) { closeModal(); showToast(data.message); loadSnapshot(); }
  }, 'Bắt đầu bảo trì');
};

$('#btnCancelMaintLive').onclick = async () => {
  const { data } = await api('/api/admin/maintenance', { method: 'POST', body: JSON.stringify({ cancel: true }) });
  if (data.ok) { showToast(data.message); loadSnapshot(); }
};

function renderAntiCheatToggle(enabled) {
  const btn = $('#cmdToggleAntiCheat');
  const lbl = $('#lblCmdAntiCheat');
  if (!btn || !lbl) return;
  btn.classList.toggle('on', !!enabled);
  btn.classList.toggle('off', !enabled);
  lbl.textContent = enabled ? 'Anti-Cheat: Đang BẬT' : 'Anti-Cheat: Đang TẮT';
  btn.title = enabled
    ? 'Anti-Cheat đang BẬT — bấm để TẮT và gỡ toàn bộ khóa tạm'
    : 'Anti-Cheat đang TẮT — bấm để BẬT lại hệ thống chống gian lận';
}

$('#cmdKickAll').onclick = async () => {
  if (!confirm('Ngắt kết nối toàn bộ người chơi đang online?')) return;
  const { data } = await api('/api/admin/kick-all', { method: 'POST', body: '{}' });
  if (data.ok) { showToast(data.message); loadSnapshot(); }
};

$('#cmdToggleAntiCheat').onclick = async () => {
  const curOn = lastSnap ? lastSnap.antiCheatEnabled !== false : true;
  const next = !curOn;
  const btn = $('#cmdToggleAntiCheat');
  if (btn) btn.disabled = true;
  try {
    const { data } = await api('/api/admin/anticheat/toggle', {
      method: 'POST',
      body: JSON.stringify({ enabled: next }),
    });
    if (data && data.ok) {
      if (lastSnap) lastSnap.antiCheatEnabled = !!data.enabled;
      renderAntiCheatToggle(!!data.enabled);
      showToast(data.message || (data.enabled ? 'Đã BẬT Anti-Cheat!' : 'Đã TẮT Anti-Cheat!'));
      loadSnapshot();
    } else {
      showToast((data && data.error) || 'Không thể đổi trạng thái Anti-Cheat.');
    }
  } finally {
    if (btn) btn.disabled = false;
  }
};

// Danh mục đầy đủ 43 mốc Nhiệm Vụ Chính Tuyến (GĐ 0..42) & Level / Cảnh giới gợi ý
const QUEST_STAGES = [
  { s: 0,  name: 'Nhập Môn — Chưa Có Duyên Pháp',           recRealm: 'pham_nhan',   recLv: 0  },
  { s: 1,  name: 'Lĩnh Ngộ Cổ Pháp',                        recRealm: 'pham_nhan',   recLv: 0  },
  { s: 2,  name: 'Hái Tẩy Uế Thảo',                         recRealm: 'pham_nhan',   recLv: 0  },
  { s: 3,  name: 'Sắc Tẩy Tuỷ Thang',                       recRealm: 'pham_nhan',   recLv: 0  },
  { s: 4,  name: 'Tẩy Uế Thể Xác (Lên LK 1)',               recRealm: 'pham_nhan',   recLv: 0  },
  { s: 5,  name: 'Dọn Yêu Thú Rừng Trúc',                   recRealm: 'luyen_khi_1', recLv: 1  },
  { s: 6,  name: 'Tuần Tra Rừng Trúc (3 Manh Mối)',         recRealm: 'luyen_khi_1', recLv: 1  },
  { s: 7,  name: 'Bái Kiến Đại Phu (Thảo Dược Cốc)',        recRealm: 'luyen_khi_1', recLv: 1  },
  { s: 8,  name: 'Trồng Linh Thảo (Vườn Cá Nhân)',          recRealm: 'luyen_khi_1', recLv: 1  },
  { s: 9,  name: 'Sắc Linh Dược',                           recRealm: 'luyen_khi_1', recLv: 1  },
  { s: 10, name: 'Dùng Dược Luyện Khí (Lên LK 2)',          recRealm: 'luyen_khi_1', recLv: 1  },
  { s: 11, name: 'Dược Viên Có Khách Lạ (2 Linh Thúy)',     recRealm: 'luyen_khi_2', recLv: 2  },
  { s: 12, name: 'Luyện Tụ Khí Đan',                        recRealm: 'luyen_khi_2', recLv: 2  },
  { s: 13, name: 'Đột Phá Luyện Khí Tầng 3',                recRealm: 'luyen_khi_2', recLv: 2  },
  { s: 14, name: 'Duyên Pháp Bí Tịch (Tầng 4 + Miếu Hoang)',recRealm: 'luyen_khi_3', recLv: 3  },
  { s: 15, name: 'Yêu Cốt Miếu Hoang (10 Yêu Cốt)',         recRealm: 'luyen_khi_4', recLv: 4  },
  { s: 16, name: 'Độc Đằng và Linh Ngư',                    recRealm: 'luyen_khi_4', recLv: 4  },
  { s: 17, name: 'Hỏi Đạo và Tàng Kinh Các',                recRealm: 'luyen_khi_4', recLv: 4  },
  { s: 18, name: 'Cửa Quan Tầng 5 và 6',                    recRealm: 'luyen_khi_4', recLv: 4  },
  { s: 19, name: 'Chiến Bảng và Phong Linh Thảo',           recRealm: 'luyen_khi_6', recLv: 6  },
  { s: 20, name: 'Hang Động và Rèn Binh Khí (LK 7)',        recRealm: 'luyen_khi_7', recLv: 7  },
  { s: 21, name: 'Thử Lửa Đạo Tâm (Huyết Xích Cấm Địa)',    recRealm: 'luyen_khi_7', recLv: 7  },
  { s: 22, name: 'Tầng 10 và Thỉnh Giáo Đại Phu',           recRealm: 'luyen_khi_9', recLv: 9  },
  { s: 23, name: 'Hạ Thần Thú Xích Long (Long Uyên)',       recRealm: 'luyen_khi_10',recLv: 10 },
  { s: 24, name: 'Trúc Cơ và Đan Ngũ Hành',                 recRealm: 'luyen_khi_13',recLv: 13 },
  { s: 25, name: 'Vận Tiêu (3 Chuyến)',                     recRealm: 'truc_co_1',   recLv: 14 },
  { s: 26, name: 'Gia Nhập Tông Môn, Chọn Đạo',             recRealm: 'truc_co_1',   recLv: 14 },
  { s: 27, name: 'Lễ Nhập Môn, Đột Phá Kỹ Năng',           recRealm: 'truc_co_1',   recLv: 14 },
  { s: 28, name: 'Xuyên Sơn Giáp Biến Dị',                  recRealm: 'truc_co_1',   recLv: 14 },
  { s: 29, name: 'Tẩy Tâm Đan & Cá Vạn Cân',                recRealm: 'truc_co_1',   recLv: 14 },
  { s: 30, name: 'Hạ Tộc Trưởng (Yên Lãng Sơn)',            recRealm: 'truc_co_1',   recLv: 14 },
  { s: 31, name: 'Hoàng Cửu Bảo (Bí Cảnh Lãm Làng)',        recRealm: 'truc_co_1',   recLv: 14 },
  { s: 32, name: 'Tìm Hắc Thị (Quỷ Diện)',                  recRealm: 'truc_co_1',   recLv: 14 },
  { s: 33, name: 'Chuyến Hàng Đầu (Quỷ Nha)',               recRealm: 'truc_co_1',   recLv: 14 },
  { s: 34, name: 'Huyết Ngọc Chi & Linh Hổ Trấn Sơn',       recRealm: 'truc_co_1',   recLv: 14 },
  { s: 35, name: 'Phá Quan Trúc Cơ Trung Kỳ',               recRealm: 'truc_co_1',   recLv: 14 },
  { s: 36, name: 'Lập Công (Tiêu Đỏ + 50 Thạch Quy BĐ)',    recRealm: 'truc_co_2',   recLv: 15 },
  { s: 37, name: 'Luyện Định Cơ Đan',                       recRealm: 'truc_co_2',   recLv: 15 },
  { s: 38, name: 'Phá Quan Trúc Cơ Hậu Kỳ',                 recRealm: 'truc_co_2',   recLv: 15 },
  { s: 39, name: 'Vạn Niên Linh Chi (3 Ngưu Sừng + 3 Nanh)',recRealm: 'truc_co_3',   recLv: 16 },
  { s: 40, name: 'Luyện Hàng Trần Đan',                     recRealm: 'truc_co_3',   recLv: 16 },
  { s: 41, name: 'Phá Quan Kết Đan',                        recRealm: 'truc_co_3',   recLv: 16 },
  { s: 42, name: 'Hoàn Thành Toàn Bộ Chính Tuyến',          recRealm: 'ket_dan_1',   recLv: 18 },
];

const QUEST_PRESETS = [
  { s: 0,  label: 'GĐ 0 Nhập môn' },
  { s: 1,  label: 'GĐ 1 Tẩy Tuỷ' },
  { s: 7,  label: 'GĐ 7 Dược Viên' },
  { s: 14, label: 'GĐ 14 Bí Tịch' },
  { s: 20, label: 'GĐ 20 Hang Động' },
  { s: 23, label: 'GĐ 23 Xích Long' },
  { s: 24, label: 'GĐ 24 Trúc Cơ' },
  { s: 35, label: 'GĐ 35 Trung Kỳ' },
  { s: 36, label: 'GĐ 36 Lập Công' },
  { s: 41, label: 'GĐ 41 Kết Đan' },
  { s: 42, label: 'GĐ 42 Xong hết' },
];

function jsonAttr(obj) {
  return JSON.stringify(obj).replace(/'/g, '\\u0027');
}

function getStageMeta(stage) {
  const s = Math.max(0, Math.min(42, Number(stage) || 0));
  return QUEST_STAGES[s] || { s, name: `Giai đoạn ${s}`, recRealm: 'pham_nhan', recLv: 0 };
}

function buildStageOptions(selectedStage) {
  const cur = Math.max(0, Math.min(42, Number(selectedStage) || 0));
  return QUEST_STAGES.map((q) =>
    `<option value="${q.s}" ${q.s === cur ? 'selected' : ''}>GĐ ${q.s} — ${esc(q.name)}</option>`
  ).join('');
}

function buildRealmOptions(selectedRealmId) {
  const list = gameDataCache?.realms || [];
  return list.map((r, idx) =>
    `<option value="${esc(r.id)}" data-lv="${idx}" ${r.id === selectedRealmId ? 'selected' : ''}>Lv.${idx} — ${esc(r.name)} (${esc(r.id)})</option>`
  ).join('');
}

window.editQuestLevel = async (info) => {
  await ensureGameData();
  const realms = gameDataCache?.realms || [];
  const curStage = Math.max(0, Math.min(42, Number(info.stage) || 0));
  const curRealmId = info.realmId || (realms[info.realmIndex || 0]?.id) || 'pham_nhan';
  const curRealmIdx = Math.max(0, realms.findIndex((r) => r.id === curRealmId));
  const maxLv = Math.max(0, realms.length - 1);
  const stageMeta = getStageMeta(curStage);
  const curRealmName = realms[curRealmIdx]?.name || info.realmName || curRealmId;

  const presetBtns = QUEST_PRESETS.map((p) =>
    `<button type="button" class="ql-preset ${p.s === curStage ? 'on' : ''}" data-stage="${p.s}">${esc(p.label)}</button>`
  ).join('');

  openModal(`Chỉnh Nhiệm Vụ & Level — ${info.name} (#${info.userId})`, `
    <div class="gift-preview">
      ${artThumb(info.avatar, info.name, true)}
      <div>
        <strong>${esc(info.name)}</strong> ${info.username ? `<span class="muted">(${esc(info.username)})</span>` : ''}
        <div class="muted">Hiện tại: <span class="badge blue">Lv.${curRealmIdx} · ${esc(curRealmName)}</span> <span class="badge amber">GĐ ${curStage}</span></div>
      </div>
    </div>

    <div class="ql-card">
      <div class="ql-card-head">
        <strong>1. Giai đoạn Nhiệm vụ (GĐ 0 – 42)</strong>
        <span class="badge amber" id="qlStageBadge">GĐ ${curStage}</span>
      </div>
      <div class="ql-sync-row">
        <select id="qlStageSel">${buildStageOptions(curStage)}</select>
        <input id="qlStageNum" class="ql-num" type="number" min="0" max="42" value="${curStage}" title="Nhập số Giai đoạn (0-42)">
      </div>
      <div class="ql-presets" id="qlPresets">${presetBtns}</div>
      <div class="ql-hint">
        <span id="qlRecHint">Gợi ý cho GĐ ${curStage}: <strong>Lv.${stageMeta.recLv}</strong> (${esc(realms[stageMeta.recLv]?.name || stageMeta.recRealm)})</span>
        <button type="button" id="qlBtnMatchLv" class="btn btn-mini">Khớp Level theo GĐ</button>
      </div>
    </div>

    <div class="ql-card">
      <div class="ql-card-head">
        <strong>2. Cấp độ / Cảnh giới (Level 0 – ${maxLv})</strong>
        <span class="badge blue" id="qlLvBadge">Lv.${curRealmIdx}</span>
      </div>
      <div class="ql-sync-row">
        <select id="qlRealmSel">${buildRealmOptions(curRealmId)}</select>
        <input id="qlLvNum" class="ql-num" type="number" min="0" max="${maxLv}" value="${curRealmIdx}" title="Nhập số Level (0-${maxLv})">
      </div>
      <div class="ql-hint">
        <span>Chọn theo Cảnh giới hoặc gõ trực tiếp số Level (<code>0</code> = Phàm Nhân, <code>1–13</code> = Luyện Khí 1–13, <code>14–16</code> = Trúc Cơ, <code>17</code> = Giả Đan, <code>18</code> = Kết Đan).</span>
      </div>
    </div>

    <div class="field">
      <label><input id="qlSyncFlags" type="checkbox" checked> Tự đồng bộ cờ nhiệm vụ (xóa cờ tương lai để không tự nhảy lại &amp; bật cờ tiên quyết để không kẹt NPC)</label>
    </div>
    <div class="field">
      <label><input id="qlRefill" type="checkbox" checked> Hồi đầy HP / Linh Lực / Giáp sau khi áp dụng</label>
    </div>
  `, async () => {
    const newStage = Math.max(0, Math.min(42, Number($('#qlStageNum').value) || 0));
    const newRealmId = $('#qlRealmSel').value;
    const newRealmIdx = Math.max(0, Math.min(maxLv, Number($('#qlLvNum').value) || 0));
    const { data } = await api('/api/admin/characters/update', {
      method: 'POST',
      body: JSON.stringify({
        userId: info.userId,
        stage: newStage,
        realmId: newRealmId,
        realmIndex: newRealmIdx,
        syncQuestFlags: $('#qlSyncFlags').checked,
        refillHp: $('#qlRefill').checked,
      }),
    });
    if (data.ok) {
      closeModal();
      showToast(data.message);
      loadUsers();
      loadCharacters();
      loadSnapshot();
    } else {
      showToast(data.error || 'Lỗi cập nhật nhiệm vụ & level');
    }
  }, 'Áp dụng NV & Level');

  // Đồng bộ 2 chiều giữa dropdown, ô nhập số & nút chọn nhanh
  const syncStageUI = (sVal) => {
    const s = Math.max(0, Math.min(42, parseInt(sVal, 10) || 0));
    $('#qlStageSel').value = String(s);
    $('#qlStageNum').value = String(s);
    $('#qlStageBadge').textContent = `GĐ ${s}`;
    const meta = getStageMeta(s);
    const recName = realms[meta.recLv]?.name || meta.recRealm;
    $('#qlRecHint').innerHTML = `Gợi ý cho GĐ ${s}: <strong>Lv.${meta.recLv}</strong> (${esc(recName)})`;
    $$('#qlPresets .ql-preset').forEach((b) => b.classList.toggle('on', Number(b.dataset.stage) === s));
  };
  const syncRealmByIdx = (lvVal) => {
    const lv = Math.max(0, Math.min(maxLv, parseInt(lvVal, 10) || 0));
    $('#qlLvNum').value = String(lv);
    if (realms[lv]) $('#qlRealmSel').value = realms[lv].id;
    $('#qlLvBadge').textContent = `Lv.${lv}`;
  };
  const syncRealmById = (rid) => {
    const idx = Math.max(0, realms.findIndex((r) => r.id === rid));
    $('#qlLvNum').value = String(idx);
    $('#qlLvBadge').textContent = `Lv.${idx}`;
  };

  $('#qlStageSel').onchange = () => syncStageUI($('#qlStageSel').value);
  $('#qlStageNum').oninput = () => syncStageUI($('#qlStageNum').value);
  $('#qlRealmSel').onchange = () => syncRealmById($('#qlRealmSel').value);
  $('#qlLvNum').oninput = () => syncRealmByIdx($('#qlLvNum').value);
  $('#qlBtnMatchLv').onclick = () => {
    const meta = getStageMeta($('#qlStageNum').value);
    syncRealmByIdx(meta.recLv);
  };
  $$('#qlPresets .ql-preset').forEach((btn) => {
    btn.onclick = () => syncStageUI(btn.dataset.stage);
  });
};

async function loadUsers() {
  const q = encodeURIComponent($('#qUsers').value.trim());
  const { data } = await api('/api/admin/users?q=' + q);
  if (!data.ok) return;
  $('#tbUsers').innerHTML = (data.rows || []).map((u) => {
    const stMeta = getStageMeta(u.charStage);
    const qlPayload = u.hasChar ? jsonAttr({
      userId: u.id, username: u.username, name: u.charName,
      realmId: u.charRealmId, realmName: u.charRealm, realmIndex: u.charRealmIndex,
      stage: u.charStage, avatar: u.charAvatar
    }) : '';
    return `
    <tr>
      <td><strong>#${u.id}</strong></td>
      <td>
        <div class="entity-cell">
          ${userAvatarThumb(u)}
          <div>
            <strong>${esc(u.username)}</strong>
            <div class="muted">${u.hasChar
              ? `NV: <strong>${esc(u.charName)}</strong> · <span class="badge blue">Lv.${u.charRealmIndex ?? 0} ${esc(u.charRealm)}</span> <span class="badge amber" title="${esc(stMeta.name)}">GĐ ${u.charStage ?? 0}</span>`
              : 'Chưa tạo nhân vật'}</div>
          </div>
        </div>
      </td>
      <td><code>${esc(u.password)}</code></td>
      <td>${u.role === 1 ? '<span class="badge blue">1 · GM</span>' : '<span class="badge gray">0 · User</span>'}</td>
      <td>
        ${u.ban ? '<span class="badge red">Bị khóa</span>' : (u.online ? '<span class="badge green">Online</span>' : '<span class="badge gray">Offline</span>')}
      </td>
      <td>${esc(u.lastIp || '—')}</td>
      <td>
        <div class="actions-wrap">
          ${u.hasChar ? `<button class="btn btn-mini btn-amber" onclick='editQuestLevel(${qlPayload})'>NV / Level</button>` : ''}
          <button class="btn btn-mini" onclick='editUser(${jsonAttr(u)})'>Sửa</button>
          <button class="btn btn-mini btn-danger" onclick="deleteUser(${u.id}, '${esc(u.username)}')">Xóa</button>
        </div>
      </td>
    </tr>`;
  }).join('') || '<tr><td colspan="7" class="muted">Không có tài khoản nào.</td></tr>';
  hydrateSmartImages($('#tbUsers'));
}

$('#btnSearchUsers').onclick = loadUsers;
$('#qUsers').onkeydown = (e) => { if (e.key === 'Enter') loadUsers(); };
$('#btnNewUser').onclick = () => {
  openModal('Tạo tài khoản mới', `
    <div class="field"><label>Tên đăng nhập</label><input id="nuName" type="text"></div>
    <div class="field"><label>Mật khẩu (tối thiểu 6 ký tự)</label><input id="nuPass" type="text" value="123456"></div>
    <div class="field"><label>Quyền In-Game</label><select id="nuRole"><option value="0">0 - Người chơi thường</option><option value="1">1 - GM In-Game</option></select></div>
  `, async () => {
    const { data } = await api('/api/admin/users/create', {
      method: 'POST',
      body: JSON.stringify({ username: $('#nuName').value.trim(), password: $('#nuPass').value, role: Number($('#nuRole').value) }),
    });
    if (data.ok) { closeModal(); showToast(data.message); loadUsers(); loadSnapshot(); }
    else showToast(data.error || 'Lỗi tạo tài khoản');
  }, 'Tạo tài khoản');
};

window.editUser = (u) => {
  const stMeta = getStageMeta(u.charStage);
  openModal(`Sửa tài khoản #${u.id} (${u.username})`, `
    <div class="gift-preview">
      ${userAvatarThumb(u)}
      <div><strong>${esc(u.username)}</strong><div class="muted">${u.hasChar ? `Đạo hiệu: ${esc(u.charName)} (Lv.${u.charRealmIndex ?? 0} ${esc(u.charRealm)} · GĐ ${u.charStage ?? 0})` : 'Chưa có nhân vật'}</div></div>
    </div>
    ${u.hasChar ? `
    <div class="ql-inline-banner">
      <div>
        <div class="ql-ib-txt"><strong>Nhiệm vụ &amp; Level nhân vật:</strong> GĐ ${u.charStage ?? 0} (${esc(stMeta.name)}) · Lv.${u.charRealmIndex ?? 0} ${esc(u.charRealm)}</div>
        <div class="ql-ib-sub">Chỉnh trực tiếp giai đoạn nhiệm vụ (0–42) và cấp độ / cảnh giới từ mục Tài khoản</div>
      </div>
      <button type="button" id="euOpenQL" class="btn btn-mini btn-amber">Chỉnh NV / Level</button>
    </div>` : ''}
    <div class="field"><label>Mật khẩu</label><input id="euPass" type="text" value="${esc(u.password)}"></div>
    <div class="field"><label>Quyền In-Game</label><select id="euRole"><option value="0" ${u.role === 0 ? 'selected' : ''}>0 - Người chơi thường</option><option value="1" ${u.role === 1 ? 'selected' : ''}>1 - GM In-Game</option></select></div>
    <div class="field"><label>Khóa tài khoản (Ban)</label><select id="euBan"><option value="0" ${!u.ban ? 'selected' : ''}>0 - Bình thường</option><option value="1" ${u.ban ? 'selected' : ''}>1 - Khóa tài khoản</option></select></div>
    <div class="field"><label>Lý do khóa (nếu khóa)</label><input id="euBanReason" type="text" value="${esc(u.banReason || '')}"></div>
  `, async () => {
    const { data } = await api('/api/admin/users/update', {
      method: 'POST',
      body: JSON.stringify({
        id: u.id,
        password: $('#euPass').value,
        role: Number($('#euRole').value),
        ban: Number($('#euBan').value),
        banReason: $('#euBanReason').value,
      }),
    });
    if (data.ok) { closeModal(); showToast(data.message); loadUsers(); }
    else showToast(data.error || 'Lỗi cập nhật');
  });

  if (u.hasChar && $('#euOpenQL')) {
    $('#euOpenQL').onclick = () => editQuestLevel({
      userId: u.id, username: u.username, name: u.charName,
      realmId: u.charRealmId, realmName: u.charRealm, realmIndex: u.charRealmIndex,
      stage: u.charStage, avatar: u.charAvatar
    });
  }
};

window.deleteUser = async (id, name) => {
  if (!confirm(`Xóa vĩnh viễn tài khoản #${id} (${name}) và nhân vật của nó?`)) return;
  const { data } = await api('/api/admin/users/delete', { method: 'POST', body: JSON.stringify({ id }) });
  if (data.ok) { showToast(data.message); loadUsers(); loadSnapshot(); }
  else showToast(data.error || 'Không xóa được');
};

async function loadCharacters() {
  const q = encodeURIComponent($('#qChars').value.trim());
  const { data } = await api('/api/admin/characters?q=' + q);
  if (!data.ok) return;
  $('#tbChars').innerHTML = (data.rows || []).map((c) => {
    const stMeta = getStageMeta(c.stage);
    return `
    <tr>
      <td><strong>#${c.userId}</strong></td>
      <td>
        <div class="entity-cell">
          ${artThumb(c.avatar, c.name, false)}
          <strong>${esc(c.name)}</strong>
        </div>
      </td>
      <td>${c.online ? '<span class="badge green">Online</span>' : '<span class="badge gray">Offline</span>'}</td>
      <td><span class="badge blue">Lv.${c.realmIndex ?? 0} · ${esc(c.realmName)}</span></td>
      <td>
        <span class="badge amber">GĐ ${c.stage ?? 0}</span>
        <div class="stage-sub" title="${esc(stMeta.name)}">${esc(stMeta.name)}</div>
      </td>
      <td class="num">${fmtNum(c.exp)}</td>
      <td class="num">${fmtNum(c.stones)}</td>
      <td><code>${esc(c.mapId)}</code> K${c.zoneId} (${c.x},${c.y})</td>
      <td>
        <div class="actions-wrap">
          <button class="btn btn-mini btn-amber" onclick='editQuestLevel(${jsonAttr(c)})'>NV / Level</button>
          <button class="btn btn-mini" onclick='editChar(${jsonAttr(c)})'>Sửa</button>
          <button class="btn btn-mini btn-primary" onclick="giveItemModal(${c.userId}, '${esc(c.name)}')">Tặng đồ</button>
          <button class="btn btn-mini" onclick="unstuckChar(${c.userId}, '${esc(c.name)}')">Thoát kẹt</button>
          ${c.online ? `<button class="btn btn-mini btn-danger" onclick="kickUser(${c.userId})">Kick</button>` : ''}
        </div>
      </td>
    </tr>`;
  }).join('') || '<tr><td colspan="9" class="muted">Chưa có nhân vật nào.</td></tr>';
  hydrateSmartImages($('#tbChars'));
}

$('#btnSearchChars').onclick = loadCharacters;
$('#qChars').onkeydown = (e) => { if (e.key === 'Enter') loadCharacters(); };

window.editChar = async (c) => {
  await ensureGameData();
  const realms = buildRealmOptions(c.realmId);
  const maps = (gameDataCache?.maps || []).map((m) => `<option value="${esc(m.id)}" ${m.id === c.mapId ? 'selected' : ''}>${esc(m.name)} (${esc(m.id)})</option>`).join('');
  const curStage = Math.max(0, Math.min(42, Number(c.stage) || 0));
  openModal(`Chỉnh sửa nhân vật ${c.name} (#${c.userId})`, `
    <div class="gift-preview">${artThumb(c.avatar, c.name, true)}<div><strong>${esc(c.name)}</strong><div class="muted">Lv.${c.realmIndex ?? 0} · ${esc(c.realmName)} · GĐ ${curStage} · <code>${esc(c.mapId)}</code></div></div></div>
    <div class="field"><label>Cảnh giới / Level</label><select id="ecRealm">${realms}</select></div>
    <div class="field"><label>Đạo Hạnh (EXP)</label><input id="ecExp" type="number" value="${c.exp}"></div>
    <div class="field"><label>Linh Thạch</label><input id="ecStones" type="number" value="${c.stones}"></div>
    <div class="field">
      <label>Giai đoạn nhiệm vụ (GĐ 0 – 42)</label>
      <div class="ql-sync-row">
        <select id="ecStageSel">${buildStageOptions(curStage)}</select>
        <input id="ecStage" class="ql-num" type="number" min="0" max="42" value="${curStage}">
      </div>
    </div>
    <div class="field"><label><input id="ecSyncFlags" type="checkbox" checked> Tự đồng bộ cờ nhiệm vụ khi đổi Giai đoạn (tránh kẹt / nhảy lại)</label></div>
    <div class="field"><label>Chuyển bản đồ</label><select id="ecMap">${maps}</select></div>
    <div class="field"><label><input id="ecRefill" type="checkbox" checked> Hồi đầy HP / Linh Lực / Giáp</label></div>
  `, async () => {
    const newStage = Math.max(0, Math.min(42, Number($('#ecStage').value) || 0));
    const { data } = await api('/api/admin/characters/update', {
      method: 'POST',
      body: JSON.stringify({
        userId: c.userId,
        realmId: $('#ecRealm').value,
        exp: Number($('#ecExp').value),
        stones: Number($('#ecStones').value),
        stage: newStage,
        syncQuestFlags: $('#ecSyncFlags').checked,
        mapId: $('#ecMap').value,
        refillHp: $('#ecRefill').checked,
      }),
    });
    if (data.ok) { closeModal(); showToast(data.message); loadCharacters(); loadUsers(); }
    else showToast(data.error || 'Lỗi cập nhật');
  });

  $('#ecStageSel').onchange = () => { $('#ecStage').value = $('#ecStageSel').value; };
  $('#ecStage').oninput = () => {
    const s = Math.max(0, Math.min(42, parseInt($('#ecStage').value, 10) || 0));
    $('#ecStageSel').value = String(s);
  };
};

window.giveItemModal = async (userId, charName) => {
  await ensureGameData();
  const items = gameDataCache?.items || [];
  const datalist = items.map((i) => `<option value="${esc(i.id)}">${esc(i.name)}</option>`).join('');
  openModal(`Tặng vật phẩm cho ${charName}`, `
    <div id="giPreview" class="gift-preview">
      <span class="art-thumb"><img src="bearlogo.png" class="bear-avatar" alt=""></span>
      <div><strong>Chọn mã vật phẩm</strong><div class="muted">Gõ tên hoặc mã item bên dưới</div></div>
    </div>
    <div class="field"><label>Mã vật phẩm (itemId)</label><input id="giItem" list="dlItems" placeholder="VD: huyet_kiem, bach_loi_tien..."><datalist id="dlItems">${datalist}</datalist></div>
    <div class="field"><label>Số lượng</label><input id="giQty" type="number" min="1" max="9999" value="1"></div>
  `, async () => {
    const { data } = await api('/api/admin/characters/give-item', {
      method: 'POST',
      body: JSON.stringify({ userId, itemId: $('#giItem').value.trim(), qty: Number($('#giQty').value) || 1 }),
    });
    if (data.ok) { closeModal(); showToast(data.message); }
    else showToast(data.error || 'Lỗi tặng đồ');
  }, 'Gửi vật phẩm');

  $('#giItem').oninput = () => {
    const id = $('#giItem').value.trim();
    const found = items.find((x) => x.id === id);
    if (found) {
      $('#giPreview').innerHTML = `${artThumb(found.icon, found.name, true)}<div><strong>${esc(found.name)}</strong><div class="muted"><code>${esc(found.id)}</code> · Công +${found.atkBonus} · HP +${found.hpBonus}</div></div>`;
      hydrateSmartImages($('#giPreview'));
    }
  };
};

window.unstuckChar = async (userId, name) => {
  const { data } = await api('/api/admin/characters/unstuck', { method: 'POST', body: JSON.stringify({ userId }) });
  if (data.ok) { showToast(data.message); loadCharacters(); }
  else showToast(data.error || 'Không thoát kẹt được.');
};

window.kickUser = async (userId) => {
  const { data } = await api('/api/admin/characters/kick', { method: 'POST', body: JSON.stringify({ userId }) });
  if (data.ok) { showToast(data.message); loadCharacters(); loadSnapshot(); }
};

async function loadBosses() {
  const { data } = await api('/api/admin/bosses');
  if (!data.ok) return;
  $('#tbBosses').innerHTML = (data.rows || []).map((b) => `
    <tr>
      <td>
        <div class="entity-cell">
          ${artThumb(b.icon, b.name, true)}
          <div><strong>${esc(b.name)}</strong><div class="muted"><code>${esc(b.id)}</code></div></div>
        </div>
      </td>
      <td>${esc(b.mapName)} <span class="muted">(Khu 1)</span></td>
      <td class="num">${b.level}</td>
      <td class="num">${fmtNum(b.hp)} / ${fmtNum(b.hpMax)}</td>
      <td>${b.alive ? '<span class="badge green">Đang sống</span>' : `<span class="badge amber">Hồi sinh sau ${b.respawnInSec}s</span>`}</td>
      <td><div class="actions-wrap"><button class="btn btn-mini btn-primary" onclick="respawnBoss('${esc(b.id)}')">Triệu hồi</button></div></td>
    </tr>
  `).join('') || '<tr><td colspan="6" class="muted">Chưa có Boss nào trên các map.</td></tr>';
  hydrateSmartImages($('#tbBosses'));
}

window.respawnBoss = async (id) => {
  const { data } = await api('/api/admin/bosses/respawn', { method: 'POST', body: JSON.stringify({ id }) });
  if (data.ok) { showToast(data.message); loadBosses(); }
};
$('#btnRespawnAllBoss').onclick = async () => {
  const { data } = await api('/api/admin/bosses/respawn', { method: 'POST', body: JSON.stringify({ all: true }) });
  if (data.ok) { showToast(data.message); loadBosses(); }
};
$('#btnReloadBoss').onclick = loadBosses;

let giftcodeRowsCache = [];

function parseGiftItemsObj(jsonStr) {
  const map = new Map();
  try {
    const obj = JSON.parse(jsonStr || '{}');
    if (obj && typeof obj === 'object' && !Array.isArray(obj)) {
      for (const [k, v] of Object.entries(obj)) {
        const id = String(k || '').trim();
        const qty = Math.max(1, Math.floor(Number(v) || 1));
        if (id) map.set(id, qty);
      }
    }
  } catch { }
  return map;
}

function serializeGiftItemsMap(map) {
  const obj = {};
  for (const [id, qty] of map.entries()) {
    const cleanId = String(id || '').trim();
    const cleanQty = Math.max(1, Math.floor(Number(qty) || 1));
    if (cleanId) obj[cleanId] = cleanQty;
  }
  return JSON.stringify(obj);
}

function renderGiftTableItems(itemsJson, itemById) {
  const entries = Array.from(parseGiftItemsObj(itemsJson).entries());
  if (!entries.length) return '<span class="muted">Không có</span>';
  return `<div class="gc-tbl-items">${entries.map(([id, qty]) => {
    const it = itemById.get(id);
    const name = it ? it.name : id;
    const icon = it ? it.icon : null;
    return `<span class="gc-tbl-pill" title="${esc(id)}">${artThumb(icon, name)}<span>${esc(name)}</span><span class="gc-tbl-qty">×${fmtNum(qty)}</span></span>`;
  }).join('')}</div>`;
}

async function loadGiftcodes() {
  const [, res] = await Promise.all([ensureGameData(), api('/api/admin/giftcodes')]);
  const { data } = res;
  if (!data.ok) return;
  giftcodeRowsCache = data.rows || [];
  const itemById = new Map((gameDataCache?.items || []).map((x) => [x.id, x]));
  $('#tbGifts').innerHTML = giftcodeRowsCache.map((g) => `
    <tr>
      <td>#${g.id}</td>
      <td><code><strong>${esc(g.code)}</strong></code></td>
      <td class="num">${fmtNum(g.stones)}</td>
      <td class="num">${fmtNum(g.exp)}</td>
      <td>${renderGiftTableItems(g.itemsJson, itemById)}</td>
      <td class="num">${g.usedCount} / ${g.maxUses}</td>
      <td>${g.active ? '<span class="badge green">Đang mở</span>' : '<span class="badge gray">Đang tắt</span>'}</td>
      <td>
        <div class="actions-wrap">
          <button class="btn btn-mini" onclick="editGiftById(${g.id})">Sửa</button>
          <button class="btn btn-mini btn-danger" onclick="delGift(${g.id})">Xóa</button>
        </div>
      </td>
    </tr>
  `).join('') || '<tr><td colspan="8" class="muted">Chưa có Giftcode nào.</td></tr>';
  hydrateSmartImages($('#tbGifts'));
}

async function openGiftModal(g = null) {
  await ensureGameData();
  const allItems = gameDataCache?.items || [];
  const itemById = new Map(allItems.map((x) => [x.id, x]));
  const selected = parseGiftItemsObj(g?.itemsJson || '{}');
  let pickCat = 'all';

  const modalBox = document.querySelector('#modalBackdrop .modal-box');
  if (modalBox) modalBox.classList.add('modal-wide');

  const bodyHtml = `
    <div class="form-grid-2">
      <div class="field"><label>Mã Giftcode</label><input id="gcCode" value="${esc(g?.code || '')}" placeholder="VD: VIP2026" style="text-transform:uppercase;font-weight:700"></div>
      <div class="field"><label>Trạng thái</label><select id="gcActive"><option value="1" ${g?.active !== false ? 'selected' : ''}>Đang mở</option><option value="0" ${g?.active === false ? 'selected' : ''}>Tắt</option></select></div>
    </div>
    <div class="form-grid-3">
      <div class="field"><label>Linh Thạch thưởng</label><input id="gcStones" type="number" min="0" value="${g?.stones ?? 500}"></div>
      <div class="field"><label>Đạo Hạnh thưởng</label><input id="gcExp" type="number" min="0" value="${g?.exp ?? 200}"></div>
      <div class="field"><label>Số lượt tối đa</label><input id="gcMax" type="number" min="1" value="${g?.maxUses ?? 1000}"></div>
    </div>

    <div class="item-form-sec">
      <div class="gc-sec-head">
        <h4>Vật phẩm đính kèm (<span id="gcSelCount">${selected.size}</span> món)</h4>
        <button type="button" id="gcClearItemsBtn" class="btn btn-ghost btn-mini" ${selected.size ? '' : 'hidden'}>Xóa hết món</button>
      </div>
      <div id="gcSelectedList" class="gc-sel-list"></div>

      <div class="gc-picker-box">
        <div class="gc-picker-bar">
          <input id="gcPickSearch" class="gc-pick-search" type="text" placeholder="Tìm tên hoặc mã vật phẩm (vd: huyết kiếm, tụ khí đan, bí tịch...)">
          <label class="gc-pick-qty-wrap">SL thêm:<input id="gcPickQty" class="gc-pick-qty" type="number" min="1" max="999999" value="1"></label>
        </div>
        <div id="gcPickCats" class="gc-pick-cats"></div>
        <div id="gcPickList" class="gc-pick-list"></div>
      </div>

      <details class="gc-json-details">
        <summary>Xem / nhập trực tiếp JSON nâng cao</summary>
        <input id="gcItems" value='${esc(serializeGiftItemsMap(selected))}' placeholder='{"huyet_kiem":1,"tu_khi_dan":10}'>
      </details>
    </div>
  `;

  openModal(g ? `Sửa Giftcode ${g.code}` : 'Tạo Giftcode mới', bodyHtml, async () => {
    const codeVal = $('#gcCode').value.trim().toUpperCase();
    if (!codeVal) { showToast('Vui lòng nhập mã Giftcode.'); $('#gcCode').focus(); return; }
    const itemsJsonVal = serializeGiftItemsMap(selected);
    const { data } = await api('/api/admin/giftcodes/save', {
      method: 'POST',
      body: JSON.stringify({
        id: g?.id || 0,
        code: codeVal,
        stones: Math.max(0, Number($('#gcStones').value) || 0),
        exp: Math.max(0, Number($('#gcExp').value) || 0),
        itemsJson: itemsJsonVal,
        maxUses: Math.max(1, Number($('#gcMax').value) || 1000),
        active: Number($('#gcActive').value),
      }),
    });
    if (data.ok) { closeModal(); showToast(data.message); loadGiftcodes(); loadSnapshot(); }
    else showToast(data.error || 'Lỗi lưu Giftcode');
  });

  function syncJsonInput() {
    const inp = $('#gcItems');
    if (inp) inp.value = serializeGiftItemsMap(selected);
    const cnt = $('#gcSelCount');
    if (cnt) cnt.textContent = String(selected.size);
    const clr = $('#gcClearItemsBtn');
    if (clr) clr.hidden = selected.size === 0;
  }

  function renderSelectedList() {
    syncJsonInput();
    const wrap = $('#gcSelectedList');
    if (!wrap) return;
    if (selected.size === 0) {
      wrap.innerHTML = '<div class="gc-sel-empty">Chưa chọn vật phẩm nào — tìm &amp; bấm <strong>+ Thêm</strong> ở danh sách bên dưới.</div>';
      return;
    }
    wrap.innerHTML = Array.from(selected.entries()).map(([id, qty]) => {
      const it = itemById.get(id);
      const name = it ? it.name : id;
      const icon = it ? it.icon : null;
      return `
        <div class="gc-sel-row" data-item-id="${esc(id)}">
          <div class="gc-sel-info">
            ${artThumb(icon, name)}
            <div class="gc-sel-meta">
              <div class="gc-sel-name" title="${esc(name)}">${esc(name)}</div>
              <div class="gc-sel-id">${esc(id)}</div>
            </div>
          </div>
          <div class="gc-qty-ctrl">
            <button type="button" class="btn gc-qty-btn" data-act="dec" title="Giảm 1">−</button>
            <input type="number" class="gc-qty-inp" min="1" max="999999" value="${qty}">
            <button type="button" class="btn gc-qty-btn" data-act="inc" title="Tăng 1">+</button>
          </div>
          <button type="button" class="btn btn-danger btn-mini" data-act="rm" title="Bỏ món này" style="padding:4px 0;justify-content:center">&times;</button>
        </div>
      `;
    }).join('');
    hydrateSmartImages(wrap);

    wrap.querySelectorAll('.gc-sel-row').forEach((row) => {
      const id = row.dataset.itemId;
      const inp = row.querySelector('.gc-qty-inp');
      const setQty = (next) => {
        const clamped = Math.max(1, Math.min(999999, Math.floor(Number(next) || 1)));
        selected.set(id, clamped);
        inp.value = String(clamped);
        syncJsonInput();
        renderPickerList();
      };
      row.querySelector('[data-act="dec"]').onclick = () => setQty((selected.get(id) || 1) - 1);
      row.querySelector('[data-act="inc"]').onclick = () => setQty((selected.get(id) || 1) + 1);
      inp.oninput = () => {
        const v = Math.floor(Number(inp.value));
        if (Number.isFinite(v) && v >= 1) {
          selected.set(id, Math.min(999999, v));
          syncJsonInput();
        }
      };
      inp.onblur = () => setQty(inp.value);
      row.querySelector('[data-act="rm"]').onclick = () => {
        selected.delete(id);
        renderSelectedList();
        renderPickerList();
      };
    });
  }

  function renderPickerCats() {
    const bar = $('#gcPickCats');
    if (!bar) return;
    bar.innerHTML = ITEM_CATEGORIES.map((c) => `
      <button type="button" class="cat-chip${pickCat === c.id ? ' on' : ''}" data-cat="${c.id}">${c.label}</button>
    `).join('');
    bar.querySelectorAll('.cat-chip').forEach((btn) => {
      btn.onclick = () => {
        pickCat = btn.dataset.cat;
        renderPickerCats();
        renderPickerList();
      };
    });
  }

  function renderPickerList() {
    const listEl = $('#gcPickList');
    if (!listEl) return;
    const rawQ = ($('#gcPickSearch')?.value || '').trim();
    const q = stripVi(rawQ);
    const catDef = ITEM_CATEGORIES.find((c) => c.id === pickCat) || ITEM_CATEGORIES[0];
    const matched = allItems.filter((it) => {
      if (!catDef.match(it)) return false;
      if (!q) return true;
      return stripVi(it.name).includes(q) || stripVi(it.id).includes(q) || stripVi(SLOT_LABELS[it.slot] || it.type || '').includes(q);
    });
    const limit = 80;
    const shown = matched.slice(0, limit);
    if (!shown.length) {
      listEl.innerHTML = '<div class="gc-pick-more">Không tìm thấy vật phẩm nào phù hợp.</div>';
      return;
    }
    listEl.innerHTML = shown.map((it) => {
      const chosenQty = selected.get(it.id) || 0;
      const tagTxt = it.slot ? (SLOT_LABELS[it.slot] || it.slot) : (it.type || 'vật phẩm');
      return `
        <div class="gc-pick-row" data-pick-id="${esc(it.id)}">
          <div class="gc-sel-info">
            ${artThumb(it.icon, it.name)}
            <div class="gc-sel-meta">
              <div class="gc-sel-name">${esc(it.name)}</div>
              <div class="gc-sel-id">${esc(it.id)} · ${esc(tagTxt)}</div>
            </div>
          </div>
          <div class="gc-pick-right">
            ${chosenQty > 0 ? `<span class="badge green">Đã chọn ×${fmtNum(chosenQty)}</span>` : ''}
            <button type="button" class="btn btn-primary btn-mini" data-act="add">+ Thêm</button>
          </div>
        </div>
      `;
    }).join('') + (matched.length > limit ? `<div class="gc-pick-more">Đang hiện ${limit}/${matched.length} món — gõ thêm từ khóa để lọc nhanh hơn.</div>` : '');
    hydrateSmartImages(listEl);

    listEl.querySelectorAll('.gc-pick-row [data-act="add"]').forEach((btn) => {
      btn.onclick = () => {
        const id = btn.closest('.gc-pick-row').dataset.pickId;
        const addQty = Math.max(1, Math.min(999999, Math.floor(Number($('#gcPickQty')?.value) || 1)));
        selected.set(id, Math.min(999999, (selected.get(id) || 0) + addQty));
        renderSelectedList();
        renderPickerList();
      };
    });
  }

  $('#gcPickSearch').oninput = renderPickerList;
  $('#gcClearItemsBtn').onclick = () => {
    selected.clear();
    renderSelectedList();
    renderPickerList();
  };
  $('#gcItems').onchange = () => {
    const parsed = parseGiftItemsObj($('#gcItems').value);
    selected.clear();
    for (const [k, v] of parsed.entries()) selected.set(k, v);
    renderSelectedList();
    renderPickerList();
  };

  renderPickerCats();
  renderSelectedList();
  renderPickerList();
}
window.editGiftById = (id) => {
  const found = giftcodeRowsCache.find((x) => x.id === id);
  if (found) openGiftModal(found);
};
window.editGift = (g) => openGiftModal(g);
$('#btnNewGift').onclick = () => openGiftModal(null);
$('#btnReloadGift').onclick = loadGiftcodes;
window.delGift = async (id) => {
  if (!confirm(`Xóa Giftcode #${id}?`)) return;
  const { data } = await api('/api/admin/giftcodes/delete', { method: 'POST', body: JSON.stringify({ id }) });
  if (data.ok) { showToast(data.message); loadGiftcodes(); }
};

async function loadSects() {
  const { data } = await api('/api/admin/sects');
  if (!data.ok) return;
  $('#tbSects').innerHTML = (data.rows || []).map((s) => `
    <tr>
      <td>#${s.id}</td>
      <td><strong>${esc(s.name)}</strong><div class="muted">${esc(s.slogan)}</div></td>
      <td><span class="badge blue">${esc(s.phe)}</span></td>
      <td>#${esc(s.leaderId)}</td>
      <td class="num">${s.level}</td>
      <td class="num">${s.memberCount}</td>
      <td><div class="actions-wrap"><button class="btn btn-mini btn-danger" onclick="delSect(${s.id})">Giải tán</button></div></td>
    </tr>
  `).join('') || '<tr><td colspan="7" class="muted">Chưa có Tông Môn nào.</td></tr>';
}
$('#btnReloadSect').onclick = loadSects;
window.delSect = async (id) => {
  if (!confirm(`Giải tán Tông Môn #${id}?`)) return;
  const { data } = await api('/api/admin/sects/delete', { method: 'POST', body: JSON.stringify({ id }) });
  if (data.ok) { showToast(data.message); loadSects(); }
};

$$('#gdTabs .seg').forEach((btn) => {
  btn.onclick = () => {
    currentGdTab = btn.dataset.gd;
    $$('#gdTabs .seg').forEach((b) => b.classList.toggle('on', b === btn));
    renderGameData();
  };
});
$('#qGd').oninput = renderGameData;
$('#btnReloadGdSql').onclick = async () => {
  const { data } = await api('/api/admin/gamedata/reload', { method: 'POST', body: '{}' });
  if (data.ok) {
    gameDataCache = null;
    await ensureGameData();
    renderGameData();
    showToast(data.message);
  }
};

function formatItemStatTags(i) {
  const opts = (i.options && typeof i.options === 'object') ? i.options : {};
  const tags = [];
  if (i.atkBonus) tags.push(`<span class="stat-tag atk">Công +${fmtNum(i.atkBonus)}</span>`);
  if (i.hpBonus) tags.push(`<span class="stat-tag hp">HP +${fmtNum(i.hpBonus)}</span>`);
  if (i.mpBonus) tags.push(`<span class="stat-tag mp">MP +${fmtNum(i.mpBonus)}</span>`);
  if (i.bpBonus) tags.push(`<span class="stat-tag">Giáp +${fmtNum(i.bpBonus)}</span>`);
  const sp = Number(i.spBonus || opts.spBonus || 0);
  if (sp) tags.push(`<span class="stat-tag sp">Thần Thức +${fmtNum(sp)}</span>`);
  const mpR = Number(i.mpRegen || opts.mpRegen || 0);
  if (mpR) tags.push(`<span class="stat-tag mp">Hồi MP +${mpR}/s</span>`);
  const spR = Number(i.spRegen || opts.spRegen || 0);
  if (spR) tags.push(`<span class="stat-tag sp">Hồi SP +${spR}/s</span>`);
  if (i.healHp) tags.push(`<span class="stat-tag hp">Hồi HP +${fmtNum(i.healHp)}</span>`);
  if (i.healMp) tags.push(`<span class="stat-tag mp">Hồi MP +${fmtNum(i.healMp)}</span>`);
  if (opts.giamNhan) tags.push(`<span class="stat-tag opt">Giảm ST ${Math.round(Number(opts.giamNhan) * 100)}%</span>`);
  if (opts.resistBonus) tags.push(`<span class="stat-tag opt">Kháng CC ${Math.round(Number(opts.resistBonus) * 100)}%</span>`);
  if (opts.fly && typeof opts.fly === 'object' && opts.fly.speed) tags.push(`<span class="stat-tag opt">Bay ×${opts.fly.speed}</span>`);
  for (const [k, v] of Object.entries(opts)) {
    if (CORE_OPT_KEYS.has(k) || v == null) continue;
    const preset = SPECIAL_OPT_PRESETS[k];
    const lbl = preset ? preset.label : k;
    let valTxt = '';
    if (typeof v === 'number') valTxt = v < 1 && v > 0 ? `${Math.round(v * 100)}%` : String(v);
    else if (typeof v === 'object') {
      if (v.pct) valTxt = `${Math.round(Number(v.pct) * 100)}%`;
      else if (v.chance) valTxt = `${Math.round(Number(v.chance) * 100)}%`;
      else valTxt = '✓';
    } else valTxt = String(v);
    tags.push(`<span class="stat-tag opt">${esc(lbl)}${valTxt ? ' ' + esc(valTxt) : ''}</span>`);
  }
  return tags.length ? `<div class="stat-tags">${tags.join('')}</div>` : '<span class="muted">—</span>';
}

function renderItemCatBar(allItems) {
  const bar = $('#gdItemCatBar');
  if (!bar) return;
  if (currentGdTab !== 'items') { bar.hidden = true; return; }
  bar.hidden = false;
  bar.innerHTML = ITEM_CATEGORIES.map((cat) => {
    const cnt = allItems.filter(cat.match).length;
    return `<button type="button" class="cat-chip${currentItemCat === cat.id ? ' on' : ''}" data-cat="${cat.id}">${cat.label} <span class="cat-cnt">(${cnt})</span></button>`;
  }).join('');
  bar.querySelectorAll('.cat-chip').forEach((btn) => {
    btn.onclick = () => {
      currentItemCat = btn.dataset.cat;
      renderGameData();
    };
  });
}

$('#btnAddGdItem').onclick = () => openItemEditor(null, false);

function renderGameData() {
  if (!gameDataCache) return;
  const q = $('#qGd').value.trim().toLowerCase();
  const addBtn = $('#btnAddGdItem');
  if (addBtn) addBtn.style.display = currentGdTab === 'items' ? '' : 'none';
  renderItemCatBar(gameDataCache.items || []);

  if (currentGdTab === 'items') {
    const catDef = ITEM_CATEGORIES.find((c) => c.id === currentItemCat) || ITEM_CATEGORIES[0];
    const realmMap = Object.fromEntries((gameDataCache.realms || []).map((r) => [r.id, r.name]));
    $('#thGd').innerHTML = '<tr><th>Vật phẩm</th><th>Phân loại</th><th class="num">Giá mua / bán</th><th>Chỉ số &amp; Option</th><th style="width:130px">Thao tác</th></tr>';
    const filtered = (gameDataCache.items || []).filter((x) => {
      if (!catDef.match(x)) return false;
      if (!q) return true;
      const optStr = JSON.stringify(x.options || {}).toLowerCase();
      return (x.id || '').toLowerCase().includes(q) || (x.name || '').toLowerCase().includes(q) || (x.slot || '').toLowerCase().includes(q) || optStr.includes(q);
    });
    const rows = (currentItemCat === 'all' && !q) ? filtered.slice(0, 260) : filtered;
    $('#tbGd').innerHTML = rows.map((i) => {
      const slotTxt = i.slot ? `<span class="badge blue">${esc(SLOT_LABELS[i.slot] || i.slot)}</span>` : `<span class="badge gray">${esc(i.type || 'vật phẩm')}</span>`;
      const realmTxt = i.requireRealm ? `<div class="muted" style="margin-top:3px;font-size:11px">YC: ${esc(realmMap[i.requireRealm] || i.requireRealm)}</div>` : '';
      return `
      <tr>
        <td>
          <div class="entity-cell">
            ${artThumb(i.icon, i.name)}
            <div><strong>${esc(i.name)}</strong><div class="muted"><code>${esc(i.id)}</code></div></div>
          </div>
        </td>
        <td>${slotTxt}${realmTxt}</td>
        <td class="num"><div>${fmtNum(i.price)}</div><div class="muted" style="font-size:11px">bán: ${fmtNum(i.sell)}</div></td>
        <td>${formatItemStatTags(i)}</td>
        <td>
          <div class="actions-wrap">
            <button class="btn btn-mini" onclick="editGdItemById('${esc(i.id)}')">Sửa</button>
            <button class="btn btn-ghost btn-mini" title="Nhân bản thành trang bị mới" onclick="cloneGdItemById('${esc(i.id)}')">Nhân bản</button>
          </div>
        </td>
      </tr>`;
    }).join('') || '<tr><td colspan="5" class="muted">Không tìm thấy vật phẩm phù hợp.</td></tr>';
  } else if (currentGdTab === 'maps') {
    $('#thGd').innerHTML = '<tr><th>Minimap &amp; Bản Đồ</th><th class="num">Kích thước</th><th class="num">Khu</th><th class="num">Cổng / Quái</th><th class="num">Online</th><th>An toàn</th><th style="width:120px">Thao tác</th></tr>';
    const rows = (gameDataCache.maps || []).filter((x) => !q || (x.id || '').toLowerCase().includes(q) || (x.name || '').toLowerCase().includes(q));
    $('#tbGd').innerHTML = rows.map((m) => `
      <tr>
        <td>
          <div class="entity-cell">
            <canvas class="minimap-thumb" data-map-id="${esc(m.id)}" title="Bấm để phóng to Minimap" onclick="openMinimapModal('${esc(m.id)}')"></canvas>
            <div>
              <strong>${esc(m.name)}</strong>
              <div class="muted"><code>${esc(m.id)}</code> · ${esc(m.theme?.label || 'Linh Sơn')}</div>
            </div>
          </div>
        </td>
        <td class="num">${m.cols}×${m.rows}</td>
        <td class="num">${m.zones || 3}</td>
        <td class="num">${m.portals} cổng · ${m.mobs} quái</td>
        <td class="num">${m.players > 0 ? `<span class="badge green">${m.players}</span>` : '0'}</td>
        <td>${m.safe ? '<span class="badge green">Safe</span>' : '<span class="badge gray">PK</span>'}</td>
        <td>
          <div class="actions-wrap">
            <button class="btn btn-mini" onclick="openMinimapModal('${esc(m.id)}')">Map</button>
            <button class="btn btn-mini" onclick="editGdMapById('${esc(m.id)}')">Sửa</button>
          </div>
        </td>
      </tr>
    `).join('');
    hydrateMinimaps($('#tbGd'));
  } else if (currentGdTab === 'enemies') {
    $('#thGd').innerHTML = '<tr><th>Quái / Boss</th><th class="num">Cấp</th><th class="num">HP</th><th class="num">EXP</th><th class="num">Sát thương</th><th>Loại</th><th style="width:90px">Sửa</th></tr>';
    const rows = (gameDataCache.enemies || []).filter((x) => !q || (x.id || '').toLowerCase().includes(q) || (x.name || '').toLowerCase().includes(q));
    $('#tbGd').innerHTML = rows.map((e) => `
      <tr>
        <td>
          <div class="entity-cell">
            ${artThumb(e.icon, e.name, true)}
            <div><strong>${esc(e.name)}</strong><div class="muted"><code>${esc(e.id)}</code></div></div>
          </div>
        </td>
        <td class="num">${e.level}</td>
        <td class="num">${fmtNum(e.hp)}</td>
        <td class="num">${fmtNum(e.exp)}</td>
        <td class="num">${fmtNum(e.contactDmg)}</td>
        <td>${e.isBoss ? '<span class="badge red">Boss</span>' : '<span class="badge gray">Thường</span>'}</td>
        <td><div class="actions-wrap"><button class="btn btn-mini" onclick='editGdMonster(${JSON.stringify(e)})'>Sửa</button></div></td>
      </tr>
    `).join('');
  } else if (currentGdTab === 'skills') {
    $('#thGd').innerHTML = '<tr><th>Kỹ năng</th><th class="num">Tiêu hao MP</th><th class="num">Hồi chiêu (s)</th><th class="num">Hệ số ST</th><th class="num">Tầm đánh</th></tr>';
    const rows = (gameDataCache.skills || []).filter((x) => !q || (x.id || '').toLowerCase().includes(q) || (x.name || '').toLowerCase().includes(q));
    $('#tbGd').innerHTML = rows.map((s) => `
      <tr>
        <td>
          <div class="entity-cell">
            ${artThumb(s.icon, s.name)}
            <div><strong>${esc(s.name)}</strong><div class="muted"><code>${esc(s.id)}</code></div></div>
          </div>
        </td>
        <td class="num">${fmtNum(s.mpCost)}</td>
        <td class="num">${s.cooldownSec}s</td>
        <td class="num">x${s.dmgMul}</td>
        <td class="num">${s.range} px</td>
      </tr>
    `).join('');
  } else {
    $('#thGd').innerHTML = '<tr><th style="width:48px">#</th><th>Mã Cảnh Giới</th><th>Tên</th><th class="num">HP Max</th><th class="num">MP Max</th><th class="num">EXP Đột Phá</th><th style="width:90px">Sửa</th></tr>';
    const rows = (gameDataCache.realms || []).filter((x) => !q || (x.id || '').toLowerCase().includes(q) || (x.name || '').toLowerCase().includes(q));
    $('#tbGd').innerHTML = rows.map((r) => `
      <tr>
        <td>${r.index}</td>
        <td><code>${esc(r.id)}</code></td>
        <td><strong>${esc(r.name)}</strong></td>
        <td class="num">${fmtNum(r.hpMax)}</td>
        <td class="num">${fmtNum(r.mpMax)}</td>
        <td class="num">${fmtNum(r.expMax)}</td>
        <td><div class="actions-wrap"><button class="btn btn-mini" onclick='editGdRealm(${JSON.stringify(r)})'>Sửa</button></div></td>
      </tr>
    `).join('');
  }
  hydrateSmartImages($('#tbGd'));
}

window.openMinimapModal = (mapId) => {
  const m = (gameDataCache?.maps || []).find((x) => x.id === mapId);
  if (!m) return;
  openModal(`Minimap: ${m.name} (${m.id})`, `
    <canvas class="minimap-large" data-map-id="${esc(m.id)}" data-large="1"></canvas>
    <div class="minimap-legend">
      <span><i class="lg-dot" style="background:#fde047"></i> Điểm Spawn (${m.spawn?.tx ?? 0}, ${m.spawn?.ty ?? 0})</span>
      <span><i class="lg-dot" style="background:#38bdf8"></i> Cổng dịch chuyển (${m.portals})</span>
      <span><i class="lg-dot" style="background:#fb923c"></i> Quái thường (${m.mobs})</span>
      <span><i class="lg-dot" style="background:#f43f5e"></i> Boss Thế Giới</span>
      <span><i class="lg-dot" style="background:#22c55e"></i> Người chơi online (${m.players})</span>
    </div>
    <div class="muted">Số khu: <strong>${m.zones || 3}</strong> · Chế độ: <strong>${m.safe ? 'An toàn (Cấm PK)' : 'Tự do PK'}</strong></div>
  `, null);
};

window.editGdItemById = (id) => {
  const it = (gameDataCache?.items || []).find((x) => x.id === id);
  if (it) openItemEditor(it, false);
};

window.cloneGdItemById = (id) => {
  const it = (gameDataCache?.items || []).find((x) => x.id === id);
  if (!it) return;
  const copy = JSON.parse(JSON.stringify(it));
  copy.id = `${it.id}_vip`;
  copy.name = `${it.name} (Mới)`;
  openItemEditor(copy, true);
};

function openItemEditor(item, isNew) {
  const createMode = isNew || !item;
  const i = item || {
    id: '', name: '', slot: 'vu_khi', type: 'vu_khi', requireRealm: '',
    price: 0, sell: 0, atkBonus: 0, hpBonus: 0, mpBonus: 0, bpBonus: 0,
    healHp: 0, healMp: 0, spBonus: 0, mpRegen: 0, spRegen: 0, options: {},
  };
  const opts = (i.options && typeof i.options === 'object') ? JSON.parse(JSON.stringify(i.options)) : {};
  const spBonus = Number(i.spBonus ?? opts.spBonus ?? 0);
  const mpRegen = Number(i.mpRegen ?? opts.mpRegen ?? 0);
  const spRegen = Number(i.spRegen ?? opts.spRegen ?? 0);
  const giamNhan = Number(opts.giamNhan ?? 0);
  const resistBonus = Number(opts.resistBonus ?? 0);
  const flySpeed = (opts.fly && typeof opts.fly === 'object') ? Number(opts.fly.speed ?? 0) : 0;

  const specialEntries = [];
  for (const [k, v] of Object.entries(opts)) {
    if (!CORE_OPT_KEYS.has(k)) specialEntries.push({ key: k, val: v });
  }

  const slotOpts = ITEM_SLOTS.map((s) => `<option value="${s.id}" ${s.id === (i.slot || '') ? 'selected' : ''}>${esc(s.label)}</option>`).join('');
  const typeOpts = ITEM_TYPES.map((t) => `<option value="${t.id}" ${t.id === (i.type || 'vat_pham') ? 'selected' : ''}>${esc(t.label)}</option>`).join('');
  const realmOpts = ['<option value="">— Không yêu cầu cảnh giới</option>']
    .concat((gameDataCache?.realms || []).map((r) => `<option value="${esc(r.id)}" ${r.id === (i.requireRealm || '') ? 'selected' : ''}>${esc(r.name)} (${esc(r.id)})</option>`))
    .join('');
  const presetOpts = Object.entries(SPECIAL_OPT_PRESETS)
    .map(([k, p]) => `<option value="${k}">${esc(p.label)} (${k})</option>`)
    .join('');

  const modalBox = document.querySelector('#modalBackdrop .modal-box');
  if (modalBox) modalBox.classList.add('modal-wide');

  const bodyHtml = `
    ${!createMode ? `<div class="gift-preview">${artThumb(i.icon, i.name, true)}<div><strong>${esc(i.name)}</strong><div class="muted"><code>${esc(i.id)}</code></div></div></div>` : ''}
    <div class="form-grid-2">
      <div class="field"><label>Mã ID vật phẩm (a-z, 0-9, _)</label><input id="giId" value="${esc(i.id)}" ${!createMode ? 'readonly style="opacity:.7"' : 'placeholder="vd: thanh_long_kiem"'}></div>
      <div class="field"><label>Tên vật phẩm</label><input id="giName" value="${esc(i.name)}" placeholder="vd: Thanh Long Thần Kiếm"></div>
      <div class="field"><label>Ô trang bị (Slot)</label><select id="giSlot">${slotOpts}</select></div>
      <div class="field"><label>Phân loại (Type)</label><select id="giType">${typeOpts}</select></div>
      <div class="field"><label>Yêu cầu cảnh giới</label><select id="giRealm">${realmOpts}</select></div>
      <div class="form-grid-2">
        <div class="field"><label>Giá mua (LT)</label><input id="giPrice" type="number" value="${i.price || 0}"></div>
        <div class="field"><label>Giá bán (LT)</label><input id="giSell" type="number" value="${i.sell || 0}"></div>
      </div>
    </div>

    <div class="item-form-sec">
      <h4>Chỉ số trang bị &amp; tiêu hao</h4>
      <div class="form-grid-3">
        <div class="field"><label>Công kích (atkBonus)</label><input id="giAtk" type="number" value="${i.atkBonus || 0}"></div>
        <div class="field"><label>Khí Huyết (hpBonus)</label><input id="giHp" type="number" value="${i.hpBonus || 0}"></div>
        <div class="field"><label>Linh Lực (mpBonus)</label><input id="giMp" type="number" value="${i.mpBonus || 0}"></div>
        <div class="field"><label>Giáp (bpBonus)</label><input id="giBp" type="number" value="${i.bpBonus || 0}"></div>
        <div class="field"><label>Thần Thức (spBonus)</label><input id="giSp" type="number" value="${spBonus}"></div>
        <div class="field"><label>Hồi MP/s (mpRegen)</label><input id="giMpRegen" type="number" step="0.1" value="${mpRegen}"></div>
        <div class="field"><label>Hồi SP/s (spRegen)</label><input id="giSpRegen" type="number" step="0.1" value="${spRegen}"></div>
        <div class="field"><label>Giảm ST nhận (0.08 = 8%)</label><input id="giGiamNhan" type="number" step="0.01" value="${giamNhan}"></div>
        <div class="field"><label>Kháng khống chế (0.1 = 10%)</label><input id="giResist" type="number" step="0.01" value="${resistBonus}"></div>
        <div class="field"><label>Hồi HP khi dùng (healHp)</label><input id="giHealHp" type="number" value="${i.healHp || 0}"></div>
        <div class="field"><label>Hồi MP khi dùng (healMp)</label><input id="giHealMp" type="number" value="${i.healMp || 0}"></div>
        <div class="field"><label>Tốc độ bay (fly.speed)</label><input id="giFlySpeed" type="number" step="0.05" value="${flySpeed}" placeholder="vd: 1.6"></div>
      </div>
    </div>

    <div class="item-form-sec">
      <h4>Option đặc biệt (Hút máu, Độc, Thiêu đốt, Phản đòn, Xuyên giáp...)</h4>
      <div id="giOptList" class="opt-list"></div>
      <div class="opt-add-bar">
        <select id="giOptSelect">${presetOpts}</select>
        <button type="button" id="giOptAddBtn" class="btn btn-ghost btn-mini">+ Thêm Option</button>
      </div>
    </div>

    ${!createMode ? `<div class="item-form-sec" style="display:flex;justify-content:flex-end"><button type="button" id="giDelBtn" class="btn btn-danger btn-mini">Xóa vật phẩm này</button></div>` : ''}
  `;

  openModal(createMode ? 'Thêm Trang Bị / Vật Phẩm Mới' : `Chỉnh Sửa: ${i.name} (${i.id})`, bodyHtml, async () => {
    const builtOpts = {};
    const nAtk = Number($('#giAtk').value) || 0;
    const nHp = Number($('#giHp').value) || 0;
    const nMp = Number($('#giMp').value) || 0;
    const nBp = Number($('#giBp').value) || 0;
    const nSp = Number($('#giSp').value) || 0;
    const nMpR = Number($('#giMpRegen').value) || 0;
    const nSpR = Number($('#giSpRegen').value) || 0;
    const nGiam = Number($('#giGiamNhan').value) || 0;
    const nRes = Number($('#giResist').value) || 0;
    const nFly = Number($('#giFlySpeed').value) || 0;

    if (nAtk) builtOpts.atkBonus = nAtk;
    if (nHp) builtOpts.hpBonus = nHp;
    if (nMp) builtOpts.mpBonus = nMp;
    if (nBp) builtOpts.bpBonus = nBp;
    if (nSp) builtOpts.spBonus = nSp;
    if (nMpR) builtOpts.mpRegen = nMpR;
    if (nSpR) builtOpts.spRegen = nSpR;
    if (nGiam) builtOpts.giamNhan = nGiam;
    if (nRes) builtOpts.resistBonus = nRes;
    if (nFly > 0) {
      const prevFly = (opts.fly && typeof opts.fly === 'object') ? Object.assign({}, opts.fly) : {};
      prevFly.speed = nFly;
      builtOpts.fly = prevFly;
    }

    for (const row of document.querySelectorAll('#giOptList .opt-row')) {
      const k = row.dataset.optKey;
      const rawVal = row.querySelector('input').value.trim();
      if (!k || !rawVal) continue;
      try {
        builtOpts[k] = JSON.parse(rawVal);
      } catch {
        const num = Number(rawVal);
        builtOpts[k] = Number.isFinite(num) ? num : rawVal;
      }
    }

    const payload = {
      id: $('#giId').value.trim(),
      name: $('#giName').value.trim(),
      slot: $('#giSlot').value,
      type: $('#giType').value,
      requireRealm: $('#giRealm').value,
      price: Number($('#giPrice').value) || 0,
      sell: Number($('#giSell').value) || 0,
      atkBonus: nAtk,
      hpBonus: nHp,
      mpBonus: nMp,
      bpBonus: nBp,
      healHp: Number($('#giHealHp').value) || 0,
      healMp: Number($('#giHealMp').value) || 0,
      options: builtOpts,
    };

    const endpoint = createMode ? '/api/admin/gamedata/create-item' : '/api/admin/gamedata/update-item';
    const { data } = await api(endpoint, { method: 'POST', body: JSON.stringify(payload) });
    if (data.ok) {
      if (modalBox) modalBox.classList.remove('modal-wide');
      closeModal();
      gameDataCache = null;
      await ensureGameData();
      renderGameData();
      showToast(data.message);
    } else {
      showToast(data.error || 'Lưu thất bại!', true);
    }
  });

  const listEl = $('#giOptList');
  function appendOptRow(key, val) {
    const existing = listEl.querySelector(`.opt-row[data-opt-key="${key}"]`);
    if (existing) { existing.querySelector('input').focus(); return; }
    const preset = SPECIAL_OPT_PRESETS[key];
    const row = document.createElement('div');
    row.className = 'opt-row';
    row.dataset.optKey = key;
    const strVal = typeof val === 'string' ? val : JSON.stringify(val);
    row.innerHTML = `
      <div class="opt-label">${esc(preset ? preset.label : key)}<small>${esc(key)}</small></div>
      <input type="text" value='${esc(strVal)}'>
      <button type="button" class="btn btn-danger btn-mini" title="Xóa option">&times;</button>
    `;
    row.querySelector('button').onclick = () => row.remove();
    listEl.appendChild(row);
  }
  specialEntries.forEach((e) => appendOptRow(e.key, e.val));

  $('#giOptAddBtn').onclick = () => {
    const k = $('#giOptSelect').value;
    const preset = SPECIAL_OPT_PRESETS[k];
    appendOptRow(k, preset ? preset.sample : 0);
  };

  const delBtn = $('#giDelBtn');
  if (delBtn) {
    delBtn.onclick = async () => {
      if (!confirm(`Xóa vĩnh viễn vật phẩm "${i.name}" (${i.id}) khỏi MySQL?`)) return;
      const { data } = await api('/api/admin/gamedata/delete-item', { method: 'POST', body: JSON.stringify({ id: i.id }) });
      if (data.ok) {
        if (modalBox) modalBox.classList.remove('modal-wide');
        closeModal();
        gameDataCache = null;
        await ensureGameData();
        renderGameData();
        showToast(data.message);
      } else {
        showToast(data.error || 'Xóa thất bại!', true);
      }
    };
  }
}

window.editGdItem = (i) => openItemEditor(i, false);

window.editGdMonster = (e) => {
  openModal(`Sửa Quái ${e.id} (game_monsters)`, `
    <div class="gift-preview">${artThumb(e.icon, e.name, true)}<div><strong>${esc(e.name)}</strong><div class="muted"><code>${esc(e.id)}</code></div></div></div>
    <div class="field"><label>Tên Quái / Boss</label><input id="gmName" value="${esc(e.name)}"></div>
    <div class="field"><label>Cấp</label><input id="gmLv" type="number" value="${e.level}"></div>
    <div class="field"><label>HP</label><input id="gmHp" type="number" value="${e.hp}"></div>
    <div class="field"><label>Đạo Hạnh rơi (EXP)</label><input id="gmExp" type="number" value="${e.exp}"></div>
    <div class="field"><label>Sát thương đánh</label><input id="gmDmg" type="number" value="${e.contactDmg || 4}"></div>
    <div class="field"><label>Thời gian hồi sinh (giây)</label><input id="gmRs" type="number" value="${e.respawnSec || 12}"></div>
    <div class="field"><label><input id="gmBoss" type="checkbox" ${e.isBoss ? 'checked' : ''}> Là Boss Thế Giới</label></div>
  `, async () => {
    const { data } = await api('/api/admin/gamedata/update-monster', {
      method: 'POST',
      body: JSON.stringify({ id: e.id, name: $('#gmName').value, level: Number($('#gmLv').value), hp: Number($('#gmHp').value), exp: Number($('#gmExp').value), contactDmg: Number($('#gmDmg').value), respawnSec: Number($('#gmRs').value), isBoss: $('#gmBoss').checked }),
    });
    if (data.ok) { closeModal(); gameDataCache = null; await ensureGameData(); renderGameData(); showToast(data.message); }
  });
};

window.editGdRealm = (r) => {
  openModal(`Sửa Cảnh Giới ${r.id} (game_realms)`, `
    <div class="field"><label>Tên cảnh giới</label><input id="grName" value="${esc(r.name)}"></div>
    <div class="field"><label>HP Max</label><input id="grHp" type="number" value="${r.hpMax}"></div>
    <div class="field"><label>MP Max</label><input id="grMp" type="number" value="${r.mpMax}"></div>
    <div class="field"><label>EXP Đột phá</label><input id="grExp" type="number" value="${r.expMax}"></div>
  `, async () => {
    const { data } = await api('/api/admin/gamedata/update-realm', {
      method: 'POST',
      body: JSON.stringify({ id: r.id, name: $('#grName').value, hpMax: Number($('#grHp').value), mpMax: Number($('#grMp').value), expMax: Number($('#grExp').value) }),
    });
    if (data.ok) { closeModal(); gameDataCache = null; await ensureGameData(); renderGameData(); showToast(data.message); }
  });
};

window.editGdMapById = (mapId) => {
  const m = (gameDataCache?.maps || []).find((x) => x.id === mapId);
  if (!m) return;
  openModal(`Sửa Bản Đồ ${m.id} (game_maps)`, `
    <canvas class="minimap-large" data-map-id="${esc(m.id)}" data-large="1"></canvas>
    <div class="field"><label>Tên bản đồ</label><input id="gmapName" value="${esc(m.name)}"></div>
    <div class="field"><label>Số Khu (Zones)</label><input id="gmapZones" type="number" min="1" max="20" value="${m.zones || 3}"></div>
    <div class="field"><label><input id="gmapSafe" type="checkbox" ${m.safe ? 'checked' : ''}> Vùng An Toàn (Cấm PK)</label></div>
  `, async () => {
    const { data } = await api('/api/admin/gamedata/update-map', {
      method: 'POST',
      body: JSON.stringify({ id: m.id, name: $('#gmapName').value, zones: Number($('#gmapZones').value), safe: $('#gmapSafe').checked }),
    });
    if (data.ok) { closeModal(); gameDataCache = null; await ensureGameData(); renderGameData(); showToast(data.message); }
  });
};

// Dedicated Game RES Browser (with automatic single-frame sprite cropping!)
$$('#resTabs .seg').forEach((btn) => {
  btn.onclick = () => {
    currentResCat = btn.dataset.cat;
    $$('#resTabs .seg').forEach((b) => b.classList.toggle('on', b === btn));
    loadResources();
  };
});
let resSearchTimer = null;
$('#qRes').oninput = () => {
  clearTimeout(resSearchTimer);
  resSearchTimer = setTimeout(loadResources, 160);
};

async function loadResources() {
  const q = encodeURIComponent($('#qRes').value.trim());
  const { data } = await api(`/api/admin/res?cat=${encodeURIComponent(currentResCat)}&q=${q}`);
  if (!data.ok) return;
  const cntEl = $('#cnt_res');
  if (cntEl && data.total) { cntEl.textContent = data.total; cntEl.hidden = false; }
  const catCount = (data.counts && data.counts[currentResCat]) || (data.rows || []).length;
  $('#resSummary').textContent = `Tổng ${fmtNum(data.total)} file RES · Nhóm này: ${fmtNum(catCount)} file`;

  $('#resGrid').innerHTML = (data.rows || []).map((f) => {
    const url = artUrl(f.path);
    if (f.isAudio) {
      return `
        <div class="res-card">
          <div class="res-preview"><audio controls preload="none" src="${url}"></audio></div>
          <div class="res-name" title="${esc(f.path)}">${esc(f.name)}</div>
          <div class="res-meta"><span>${esc(f.ext.toUpperCase())}</span><span>${f.sizeKb} KB</span></div>
        </div>
      `;
    }
    return `
      <div class="res-card" onclick='previewAsset(${JSON.stringify(f)})'>
        <div class="res-preview">
          <span class="res-tag" hidden>Frame 1</span>
          <img data-art-path="${esc(f.path)}" data-fw="${f.fw || 0}" data-fh="${f.fh || 0}" data-auto-crop="1" alt="${esc(f.name)}">
        </div>
        <div class="res-name" title="${esc(f.path)}">${esc(f.name)}</div>
        <div class="res-meta"><span>${esc(f.ext.toUpperCase())}</span><span>${f.sizeKb} KB</span></div>
      </div>
    `;
  }).join('') || '<div class="muted">Không có tài nguyên nào khớp bộ lọc.</div>';
  hydrateSmartImages($('#resGrid'));
}

window.previewAsset = (f) => {
  const rawUrl = artUrl(f.path);
  openModal(`Xem Tài Nguyên: ${f.file}`, `
    <div class="lightbox-stage">
      <img id="lbImg" data-art-path="${esc(f.path)}" data-fw="${f.fw || 0}" data-fh="${f.fh || 0}" data-auto-crop="1" alt="${esc(f.name)}">
    </div>
    <div class="toolbar">
      <button type="button" class="btn btn-mini btn-primary" id="btnLbFrame">Khung đơn (Frame 1)</button>
      <button type="button" class="btn btn-mini btn-ghost" id="btnLbFull">Xem toàn bộ file gốc</button>
    </div>
    <div class="field"><label>Đường dẫn trong wwwroot/assets/</label><input readonly value="${esc('assets/' + f.path)}" onclick="this.select()"></div>
    <div class="muted">Định dạng: <strong>${esc(f.ext.toUpperCase())}</strong> · Dung lượng: <strong>${f.sizeKb} KB</strong></div>
  `, null);
  $('#btnLbFull').onclick = () => { $('#lbImg').src = rawUrl; };
  $('#btnLbFrame').onclick = () => {
    const el = $('#lbImg');
    el.dataset.hydrated = '0';
    hydrateSmartImages($('#modalBody'));
  };
};

async function loadAntiCheat() {
  const [sRes, acRes] = await Promise.all([api('/api/admin/sessions'), api('/api/admin/anticheat')]);
  if (sRes.data.ok) {
    $('#tbSessions').innerHTML = (sRes.data.rows || []).map((s) => `
      <tr>
        <td>#${s.sessionId}</td>
        <td><code>${esc(s.ip)}</code></td>
        <td>${esc(s.username)} ${s.role === 1 ? '<span class="badge blue">GM</span>' : ''}</td>
        <td><strong>${esc(s.charName)}</strong></td>
        <td><code>${esc(s.mapId)}</code> K${s.zoneId}</td>
        <td class="num">${s.strikes > 0 ? `<span class="badge red">${s.strikes}</span>` : '0'}</td>
        <td class="num">${s.connectedSec}s</td>
        <td><div class="actions-wrap"><button class="btn btn-mini btn-danger" onclick="kickSession(${s.sessionId})">Kick</button></div></td>
      </tr>
    `).join('') || '<tr><td colspan="8" class="muted">Không có phiên WebSocket nào đang mở.</td></tr>';
  }
  if (acRes.data.ok) {
    $('#tbAcLogs').innerHTML = (acRes.data.logs || []).map((l) => `
      <tr>
        <td>#${l.id}</td>
        <td>#${l.userId}</td>
        <td>${esc(l.charName)}</td>
        <td><span class="badge red">${esc(l.violation)}</span></td>
        <td>${esc(l.detail)}</td>
        <td><code>${esc(l.ip)}</code></td>
        <td class="muted">${esc(l.createdAt)}</td>
      </tr>
    `).join('') || '<tr><td colspan="7" class="muted">Chưa có nhật ký vi phạm nào.</td></tr>';
  }
}

window.kickSession = async (sessionId) => {
  const { data } = await api('/api/admin/characters/kick', { method: 'POST', body: JSON.stringify({ sessionId }) });
  if (data.ok) { showToast(data.message); loadAntiCheat(); }
};
$('#btnReloadSessions').onclick = loadAntiCheat;
$('#btnClearAc').onclick = async () => {
  if (!confirm('Xóa sạch bảng nhật ký Anti-Cheat?')) return;
  const { data } = await api('/api/admin/anticheat/clear', { method: 'POST', body: '{}' });
  if (data.ok) { showToast(data.message); loadAntiCheat(); loadSnapshot(); }
};

// ============================================================
// QUẢN LÝ VÒNG QUAY & ĐẬP ĐỒ (Tàng Kinh Các, Thần Binh Luân,
// Mở Hộp / Rương, Đập Bí Tịch, Ghép Yêu Đan, Rèn Binh Khí, Đột Phá)
// ============================================================
let ratesConfigState = null;
let ratesForgeRecipes = [];
let currentRatesTab = 'gacha';
let currentGachaPoolId = 'thuong_pham';
let currentGachaTierFilter = 'all';
let currentGachaSearch = '';
let currentBoxId = 'hop_van_bao';
let ratesDirty = false;

const GACHA_TIER_OPTIONS = [
  'Chính Đạo', 'Ma Đạo', 'Thể Tu', 'Mị Tu', 'Nho Tu', 'Huyết Tu', 'Độc Tu', 'Thiền Tu',
  'Mọi đạo', 'Theo đạo', 'Trung cấp', 'Chủ động', 'Nền tảng', 'Cấp trung', 'Thường', 'Khá', 'Hiếm',
];

const EXTRA_CLASS_BOOKS_MAP = {
  // Chính Đạo
  bi_tich_kim_cuong_hoa_than: 'Chính Đạo',
  bi_tich_hoanh_tao_mac_ngan: 'Chính Đạo',
  bi_tich_son_ha_nhap_hoa: 'Chính Đạo',
  bi_tich_thanh_long_ngam: 'Chính Đạo',
  bi_tich_cuu_thien_lien_am: 'Chính Đạo',
  bi_tich_luc_tinh_truc_kiem: 'Chính Đạo',
  // Ma Đạo
  bi_tich_xich_ma_hoa_than: 'Ma Đạo',
  bi_tich_tu_van_cuong_phong: 'Ma Đạo',
  bi_tich_tu_van_ma_vuc: 'Ma Đạo',
  bi_tich_cuu_u_hac_trao: 'Ma Đạo',
  bi_tich_hac_vu_xuyen_tam: 'Ma Đạo',
  bi_tich_huyen_anh_ma_tram: 'Ma Đạo',
  // Thể Tu
  bi_tich_man_tuong_phap_than: 'Thể Tu',
  bi_tich_thien_quan_truy: 'Thể Tu',
  bi_tich_toai_nhac_chuy: 'Thể Tu',
  bi_tich_lien_hoan_bach_quyen: 'Thể Tu',
  bi_tich_toan_phong_thoi: 'Thể Tu',
  // Mị Tu
  bi_tich_kinh_hoa_thuy_nguyet: 'Mị Tu',
  bi_tich_huyet_lien_ky: 'Mị Tu',
  bi_tich_to_hong_phuoc: 'Mị Tu',
  bi_tich_nhiep_hon_linh: 'Mị Tu',
  bi_tich_mi_huong_dan: 'Mị Tu',
  // Nho Tu
  bi_tich_ngoc_luu_chan_am: 'Nho Tu',
  bi_tich_thanh_an_ho_the: 'Nho Tu',
  bi_tich_giang_son_nhu_hoa: 'Nho Tu',
  bi_tich_hoa_dia_vi_lao: 'Nho Tu',
  bi_tich_mac_truc_binh_phong: 'Nho Tu',
  bi_tich_son_ha_nhap_hoa_nho: 'Nho Tu',
  // Huyết Tu
  bi_tich_huyet_mau_xuyen_tam: 'Huyết Tu',
  bi_tich_huyet_co_phe_tam: 'Huyết Tu',
  bi_tich_huyet_anh_tam_cham: 'Huyết Tu',
  bi_tich_huyet_ti_trien_than: 'Huyết Tu',
  bi_tich_huyet_buc_chuong: 'Huyết Tu',
  bi_tich_huyet_liem_tram: 'Huyết Tu',
  bi_tich_xich_ma_hoa_than_huyet: 'Huyết Tu',
  // Độc Tu
  bi_tich_kim_thien_doc_than: 'Độc Tu',
  bi_tich_van_doc_chuong_vu: 'Độc Tu',
  bi_tich_thuc_kim_trung_trieu: 'Độc Tu',
  bi_tich_hu_kim_chuong: 'Độc Tu',
  bi_tich_bich_lan_phi_cham: 'Độc Tu',
  // Thiền Tu
  bi_tich_thanh_tam_chu: 'Thiền Tu',
  bi_tich_pham_am_su_hong: 'Thiền Tu',
  bi_tich_nhat_chi_thien: 'Thiền Tu',
  bi_tich_phan_am_tran: 'Thiền Tu',
  bi_tich_thien_hoa_loan_truy: 'Thiền Tu',
  // Mọi đạo
  bi_tich_tu_anh_phuoc_tien: 'Mọi đạo',
  bi_tich_bich_viem_doan_son: 'Mọi đạo',
};

const THAN_BINH_BAC_LABELS = [
  { id: 'hau', label: 'Hậu Kỳ (Cực hiếm)' },
  { id: 'trung', label: 'Trung Kỳ (Hiếm)' },
  { id: 'so', label: 'Sơ Kỳ (Khá)' },
  { id: 'lk', label: 'Luyện Khí (Thường)' },
];

function markRatesDirty(val = true) {
  ratesDirty = !!val;
  const b = $('#ratesDirtyBadge');
  if (b) b.hidden = !ratesDirty;
}

function getItemMeta(itemId) {
  const id = String(itemId || '');
  if (id === 'bi_an') return { id: 'bi_an', name: 'Ô Bí Ẩn (Ngẫu nhiên trong Kho Bí Ẩn)', icon: null, type: 'special' };
  const found = (gameDataCache?.items || []).find((x) => x.id === id);
  if (found) return found;
  if (id === 'linh_thach') return { id: 'linh_thach', name: 'Linh Thạch', icon: null, type: 'tien_te' };
  return { id, name: id, icon: null, type: '' };
}

function renderItemCell(itemId) {
  const meta = getItemMeta(itemId);
  return `
    <div class="rates-item-cell">
      ${artThumb(meta.icon, meta.name, false)}
      <div class="rates-item-meta">
        <div class="rates-item-name">${esc(meta.name)}</div>
        <div class="rates-item-id">${esc(meta.id)}</div>
      </div>
    </div>
  `;
}

function realmOptionsHtml(selectedId) {
  const realms = gameDataCache?.realms || [];
  if (!realms.length) return `<option value="${esc(selectedId || '')}">${esc(selectedId || '')}</option>`;
  return realms.map((r) => `<option value="${esc(r.id)}" ${r.id === selectedId ? 'selected' : ''}>Lv.${r.index} · ${esc(r.name)} (${esc(r.id)})</option>`).join('');
}

function fmtPct(weight, total) {
  if (!total || total <= 0) return '0.00%';
  return ((Math.max(0, Number(weight) || 0) * 100) / total).toFixed(2) + '%';
}

function guessBookTier(bookId) {
  if (EXTRA_CLASS_BOOKS_MAP[bookId]) return EXTRA_CLASS_BOOKS_MAP[bookId];
  const low = String(bookId || '').toLowerCase();
  if (low.includes('_huyet') || low.includes('huyet_')) return 'Huyết Tu';
  if (low.includes('doc_') || low.includes('_doc')) return 'Độc Tu';
  if (low.includes('_nho')) return 'Nho Tu';
  if (low.includes('phat') || low.includes('thien_') || low.includes('phan_am')) return 'Thiền Tu';
  return 'Mọi đạo';
}

$$('#ratesTabs .seg').forEach((btn) => {
  btn.onclick = () => {
    currentRatesTab = btn.dataset.rt;
    $$('#ratesTabs .seg').forEach((b) => b.classList.toggle('on', b === btn));
    renderRatesView();
  };
});

$('#btnReloadRatesCfg').onclick = async () => {
  await loadRatesConfig(true);
  showToast('Đã tải lại cấu hình từ server.');
};

$('#btnSaveRatesCfg').onclick = async () => {
  if (!ratesConfigState) return;
  const { data } = await api('/api/admin/rates-config/save', {
    method: 'POST',
    body: JSON.stringify({ config: ratesConfigState }),
  });
  if (data.ok) {
    ratesConfigState = data.config || ratesConfigState;
    markRatesDirty(false);
    renderRatesView();
    showToast(data.message || 'Đã lưu & áp dụng cấu hình!');
  } else {
    showToast(data.error || 'Lưu cấu hình thất bại!');
  }
};

$('#btnResetRatesCfg').onclick = async () => {
  if (!confirm('Khôi phục toàn bộ cấu hình Vòng Quay & Đập Đồ (RES/rates-config.json) về mặc định chuẩn?')) return;
  const { data } = await api('/api/admin/rates-config/reset', { method: 'POST', body: '{}' });
  if (data.ok) {
    ratesConfigState = data.config;
    markRatesDirty(false);
    renderRatesView();
    showToast(data.message || 'Đã khôi phục mặc định!');
  } else {
    showToast(data.error || 'Khôi phục thất bại!');
  }
};

async function loadRatesConfig(force = false) {
  await ensureGameData();
  if (!ratesConfigState || force) {
    const { data } = await api('/api/admin/rates-config');
    if (!data.ok) {
      $('#ratesBody').innerHTML = `<div class="adm-card"><div style="padding:16px" class="muted">Không tải được cấu hình: ${esc(data.error || 'Lỗi kết nối')}</div></div>`;
      return;
    }
    ratesConfigState = data.config;
    ratesForgeRecipes = data.forgeRecipes || [];
    markRatesDirty(false);
  }
  renderRatesView();
}

function renderRatesView() {
  const host = $('#ratesBody');
  if (!host || !ratesConfigState) return;
  if (currentRatesTab === 'gacha') renderGachaTab(host);
  else if (currentRatesTab === 'thanbinh') renderThanBinhTab(host);
  else if (currentRatesTab === 'boxes') renderBoxesTab(host);
  else if (currentRatesTab === 'upgrade') renderUpgradeTab(host);
  hydrateSmartImages(host);
}

function updateLivePctSpans(container, weights) {
  const total = weights.reduce((s, w) => s + Math.max(1, Number(w) || 1), 0);
  container.querySelectorAll('[data-pct-idx]').forEach((sp) => {
    const idx = Number(sp.dataset.pctIdx);
    if (idx >= 0 && idx < weights.length) sp.textContent = fmtPct(weights[idx], total);
  });
  const totEl = container.querySelector('[data-total-weight]');
  if (totEl) totEl.textContent = fmtNum(total);
}

function openRatesItemPickerModal({ title, filterFn, allowCurrency = false, allowBiAn = false, extraFieldsHtml = '', onPick }) {
  const items = [];
  if (allowBiAn) items.push({ id: 'bi_an', name: 'Ô Bí Ẩn (Kho Bí Ẩn)', type: 'special', icon: null });
  if (allowCurrency) items.push({ id: 'linh_thach', name: 'Linh Thạch', type: 'tien_te', icon: null });
  for (const it of (gameDataCache?.items || [])) {
    if (!filterFn || filterFn(it)) items.push(it);
  }

  let selectedId = items[0]?.id || '';
  const bodyHtml = `
    <div class="field">
      <label>Tìm kiếm vật phẩm (${items.length} mục)</label>
      <input id="rpSearch" placeholder="Gõ tên hoặc mã ID (vd: bi_tich, kiem, dan...)">
    </div>
    <div id="rpList" class="gc-pick-list" style="max-height:240px"></div>
    <div class="field" style="margin-top:6px">
      <label>Mã vật phẩm đã chọn</label>
      <input id="rpPickedId" value="${esc(selectedId)}" placeholder="Hoặc nhập trực tiếp mã item ID...">
    </div>
    ${extraFieldsHtml}
  `;

  openModal(title, bodyHtml, () => {
    const id = ($('#rpPickedId')?.value || '').trim();
    if (!id) { showToast('Vui lòng chọn hoặc nhập mã vật phẩm!'); return; }
    onPick(id);
    closeModal();
  }, 'Thêm vào danh sách');

  const box = document.querySelector('#modalBackdrop .modal-box');
  if (box) box.classList.add('modal-wide');

  const drawList = () => {
    const q = stripVi($('#rpSearch')?.value || '');
    const listEl = $('#rpList');
    if (!listEl) return;
    const filtered = items.filter((it) => !q || stripVi(it.name).includes(q) || stripVi(it.id).includes(q));
    const shown = filtered.slice(0, 80);
    listEl.innerHTML = shown.map((it) => `
      <div class="gc-pick-row" data-pick-id="${esc(it.id)}" style="cursor:pointer">
        <div class="gc-sel-info">
          ${artThumb(it.icon, it.name, false)}
          <div class="gc-sel-meta">
            <div class="gc-sel-name">${esc(it.name)}</div>
            <div class="gc-sel-id">${esc(it.id)}${it.type ? ' · ' + esc(it.type) : ''}</div>
          </div>
        </div>
        <button type="button" class="btn btn-mini btn-primary">Chọn</button>
      </div>
    `).join('') + (filtered.length > 80 ? `<div class="gc-pick-more">Còn ${filtered.length - 80} mục nữa — hãy gõ từ khóa để lọc...</div>` : '');
    if (!shown.length) listEl.innerHTML = '<div class="gc-sel-empty">Không tìm thấy vật phẩm khớp từ khóa.</div>';
    hydrateSmartImages(listEl);

    listEl.querySelectorAll('.gc-pick-row').forEach((row) => {
      row.onclick = () => {
        selectedId = row.dataset.pickId;
        const inp = $('#rpPickedId');
        if (inp) inp.value = selectedId;
        const tierEl = $('#rpTier');
        if (tierEl && selectedId.startsWith('bi_tich_')) {
          const guessed = guessBookTier(selectedId);
          if ([...tierEl.options].some((o) => o.value === guessed)) tierEl.value = guessed;
        }
        listEl.querySelectorAll('.gc-pick-row').forEach((r) => { r.style.borderColor = r === row ? 'var(--accent)' : ''; });
      };
    });
  };
  $('#rpSearch').oninput = drawList;
  drawList();
}

// ---------- SUB-TAB 1: TÀNG KINH CÁC (GACHA BÍ TỊCH) ----------
function renderGachaTab(host) {
  const pools = ratesConfigState.gachaPools || {};
  const poolOrder = ['so_cap', 'trung_cap', 'thuong_pham', 'bi_dong'].filter((k) => pools[k]);
  for (const k of Object.keys(pools)) if (!poolOrder.includes(k)) poolOrder.push(k);
  if (!pools[currentGachaPoolId] && poolOrder.length) currentGachaPoolId = poolOrder[0];
  const pool = pools[currentGachaPoolId];
  if (!pool) { host.innerHTML = '<div class="muted">Chưa có cấu hình tủ bí tịch.</div>'; return; }

  const entries = pool.entries || [];
  const totalW = entries.reduce((s, e) => s + Math.max(1, Number(e.weight) || 1), 0);

  // Count by tier/class for quick filter
  const tierCounts = {};
  entries.forEach((e) => {
    const t = e.tier || 'Thường';
    tierCounts[t] = (tierCounts[t] || 0) + 1;
  });
  const classOrder = ['Chính Đạo', 'Ma Đạo', 'Thể Tu', 'Mị Tu', 'Nho Tu', 'Huyết Tu', 'Độc Tu', 'Thiền Tu', 'Mọi đạo', 'Trung cấp'];
  const tierKeys = [...classOrder.filter((k) => tierCounts[k]), ...Object.keys(tierCounts).filter((k) => !classOrder.includes(k))];
  if (currentGachaTierFilter !== 'all' && !tierCounts[currentGachaTierFilter]) currentGachaTierFilter = 'all';

  const qNorm = stripVi(currentGachaSearch);
  const filteredIdx = entries.map((e, idx) => ({ e, idx })).filter(({ e }) => {
    if (currentGachaTierFilter !== 'all' && (e.tier || 'Thường') !== currentGachaTierFilter) return false;
    if (!qNorm) return true;
    const meta = getItemMeta(e.id);
    return stripVi(meta.name).includes(qNorm) || stripVi(e.id).includes(qNorm) || stripVi(e.tier || '').includes(qNorm);
  });

  host.innerHTML = `
    <div class="rates-pill-bar">
      ${poolOrder.map((k) => {
        const p = pools[k];
        return `<button type="button" class="cat-chip ${k === currentGachaPoolId ? 'on' : ''}" data-gpool="${esc(k)}">${esc(p.label || k)} <span class="cat-cnt">${(p.entries || []).length} cuốn</span></button>`;
      }).join('')}
    </div>

    <div class="adm-card adm-card-flush">
      <div class="adm-card-head">
        <h3>Thông số tủ: ${esc(pool.label || pool.id)}</h3>
        <span class="muted">Tổng trọng số: <strong data-total-weight="1">${fmtNum(totalW)}</strong> · ${entries.length} bí tịch</span>
      </div>
      <div class="rates-form-grid">
        <div class="rf-item"><label>Tên hiển thị</label><input type="text" id="gpLabel" value="${esc(pool.label || '')}"></div>
        <div class="rf-item"><label>Giá quay x1 (LT)</label><input type="number" id="gpCost" min="0" value="${Number(pool.cost) || 0}"></div>
        <div class="rf-item"><label>Số lượt gói Bulk</label><input type="number" id="gpBulk" min="1" max="50" value="${Number(pool.bulk) || 10}"></div>
        <div class="rf-item"><label>Giá gói Bulk (LT)</label><input type="number" id="gpBulkCost" min="0" value="${Number(pool.bulkCost) || 0}"></div>
        <div class="rf-item"><label>Hoàn khi trùng (LT)</label><input type="number" id="gpDupRefund" min="0" value="${Number(pool.dupRefund) || 0}"></div>
      </div>
      <div class="rates-chk-row">
        <label><input type="checkbox" id="gpFreeDaily" ${pool.freeDaily ? 'checked' : ''}> Miễn phí 1 lượt mỗi ngày</label>
        <label><input type="checkbox" id="gpHideRates" ${pool.hideRates ? 'checked' : ''}> Ẩn tỉ lệ % trên giao diện client</label>
      </div>
      <div class="rates-class-bar">
        <button type="button" class="cat-chip ${currentGachaTierFilter === 'all' ? 'on' : ''}" data-gtier="all">Tất cả <span class="cat-cnt">${entries.length}</span></button>
        ${tierKeys.map((t) => `<button type="button" class="cat-chip ${currentGachaTierFilter === t ? 'on' : ''}" data-gtier="${esc(t)}">${esc(t)} <span class="cat-cnt">${tierCounts[t]}</span></button>`).join('')}
      </div>
    </div>

    <div class="adm-card adm-card-flush">
      <div class="adm-card-head" style="flex-wrap:wrap;gap:8px">
        <input id="qGachaSearch" class="inp-search" style="max-width:260px" placeholder="Lọc bí tịch theo tên, ID, phái..." value="${esc(currentGachaSearch)}">
        <div class="actions-wrap">
          ${pool.id === 'thuong_pham' ? '<button type="button" id="btnAddAllClassBooks" class="btn btn-amber btn-mini">+ Bổ sung toàn bộ bí tịch Hậu Kỳ 8 phái</button>' : ''}
          <button type="button" id="btnAddGachaBook" class="btn btn-success btn-mini">+ Thêm Bí Tịch</button>
        </div>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th style="width:44px">#</th>
              <th>Bí tịch</th>
              <th style="width:165px">Phái / Bậc (Tier)</th>
              <th class="num" style="width:115px">Trọng số</th>
              <th class="num" style="width:95px">Tỉ lệ %</th>
              <th style="width:74px">Xóa</th>
            </tr>
          </thead>
          <tbody>
            ${filteredIdx.map(({ e, idx }, rowNo) => {
              const tierOpts = GACHA_TIER_OPTIONS.includes(e.tier) ? GACHA_TIER_OPTIONS : [e.tier || 'Thường', ...GACHA_TIER_OPTIONS];
              return `
                <tr>
                  <td class="muted">${rowNo + 1}</td>
                  <td>${renderItemCell(e.id)}</td>
                  <td>
                    <select class="rates-inline-sel" data-ge-tier="${idx}">
                      ${tierOpts.map((t) => `<option value="${esc(t)}" ${t === (e.tier || 'Thường') ? 'selected' : ''}>${esc(t)}</option>`).join('')}
                    </select>
                  </td>
                  <td class="num"><input type="number" min="1" max="100000" class="rates-inline-inp" data-ge-weight="${idx}" value="${Number(e.weight) || 1}"></td>
                  <td class="num"><span class="rates-pct" data-pct-idx="${idx}">${fmtPct(e.weight, totalW)}</span></td>
                  <td><button type="button" class="btn btn-mini btn-danger" data-ge-del="${idx}">Xóa</button></td>
                </tr>
              `;
            }).join('') || '<tr><td colspan="6" class="muted">Không có bí tịch nào khớp bộ lọc.</td></tr>'}
          </tbody>
        </table>
      </div>
    </div>
  `;

  host.querySelectorAll('[data-gpool]').forEach((b) => {
    b.onclick = () => { currentGachaPoolId = b.dataset.gpool; currentGachaTierFilter = 'all'; currentGachaSearch = ''; renderRatesView(); };
  });
  host.querySelectorAll('[data-gtier]').forEach((b) => {
    b.onclick = () => { currentGachaTierFilter = b.dataset.gtier; renderRatesView(); };
  });
  $('#qGachaSearch').oninput = (ev) => {
    currentGachaSearch = ev.target.value;
    renderRatesView();
    const el = $('#qGachaSearch');
    if (el) { el.focus(); el.setSelectionRange(el.value.length, el.value.length); }
  };

  $('#gpLabel').oninput = (ev) => { pool.label = ev.target.value; markRatesDirty(true); };
  $('#gpCost').oninput = (ev) => { pool.cost = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#gpBulk').oninput = (ev) => { pool.bulk = Math.max(1, Number(ev.target.value) || 10); markRatesDirty(true); };
  $('#gpBulkCost').oninput = (ev) => { pool.bulkCost = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#gpDupRefund').oninput = (ev) => { pool.dupRefund = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#gpFreeDaily').onchange = (ev) => { pool.freeDaily = ev.target.checked; markRatesDirty(true); };
  $('#gpHideRates').onchange = (ev) => { pool.hideRates = ev.target.checked; markRatesDirty(true); };

  host.querySelectorAll('[data-ge-tier]').forEach((sel) => {
    sel.onchange = () => {
      const idx = Number(sel.dataset.geTier);
      entries[idx].tier = sel.value;
      markRatesDirty(true);
    };
  });
  host.querySelectorAll('[data-ge-weight]').forEach((inp) => {
    inp.oninput = () => {
      const idx = Number(inp.dataset.geWeight);
      entries[idx].weight = Math.max(1, Number(inp.value) || 1);
      markRatesDirty(true);
      updateLivePctSpans(host, entries.map((x) => x.weight));
    };
  });
  host.querySelectorAll('[data-ge-del]').forEach((btn) => {
    btn.onclick = () => {
      if (entries.length <= 1) { showToast('Tủ phải giữ lại ít nhất 1 bí tịch!'); return; }
      entries.splice(Number(btn.dataset.geDel), 1);
      markRatesDirty(true);
      renderRatesView();
    };
  });

  $('#btnAddGachaBook').onclick = () => {
    openRatesItemPickerModal({
      title: `Thêm Bí Tịch vào ${pool.label || pool.id}`,
      filterFn: (it) => it.type === 'bi_tich' || String(it.id).startsWith('bi_tich_'),
      extraFieldsHtml: `
        <div class="form-grid-2" style="margin-top:6px">
          <div class="field">
            <label>Phái / Bậc (Tier)</label>
            <select id="rpTier">${GACHA_TIER_OPTIONS.map((t) => `<option value="${esc(t)}">${esc(t)}</option>`).join('')}</select>
          </div>
          <div class="field">
            <label>Trọng số (Weight)</label>
            <input id="rpWeight" type="number" min="1" value="15">
          </div>
        </div>
      `,
      onPick: (id) => {
        const tier = $('#rpTier')?.value || guessBookTier(id);
        const weight = Math.max(1, Number($('#rpWeight')?.value) || 15);
        const dup = entries.find((e) => e.id === id);
        if (dup) {
          dup.weight = weight;
          dup.tier = tier;
          showToast(`Đã cập nhật trọng số & phái cho ${id}.`);
        } else {
          entries.push({ id, weight, tier });
          showToast(`Đã thêm ${getItemMeta(id).name} (${tier}).`);
        }
        markRatesDirty(true);
        renderRatesView();
      },
    });
  };

  const btnAddAll = $('#btnAddAllClassBooks');
  if (btnAddAll) {
    btnAddAll.onclick = () => {
      const existing = new Set(entries.map((e) => e.id));
      const allItems = new Set((gameDataCache?.items || []).map((x) => x.id));
      let added = 0;
      for (const [bookId, tier] of Object.entries(EXTRA_CLASS_BOOKS_MAP)) {
        if (!existing.has(bookId) && allItems.has(bookId)) {
          entries.push({ id: bookId, weight: 10, tier });
          existing.add(bookId);
          added++;
        }
      }
      if (added > 0) {
        markRatesDirty(true);
        renderRatesView();
        showToast(`Đã bổ sung ${added} bí tịch Hậu Kỳ / Tông Môn của đủ 8 phái! Hãy bấm "Lưu & Áp dụng ngay".`);
      } else {
        showToast('Tủ Thượng Phẩm đã có đủ toàn bộ bí tịch 8 phái rồi!');
      }
    };
  }
}

// ---------- SUB-TAB 2: THẦN BINH LUÂN ----------
function renderThanBinhTab(host) {
  const tb = ratesConfigState.thanBinh;
  if (!tb) return;
  const entries = tb.entries || [];
  const biAn = tb.biAnPool || [];
  const totalW = entries.reduce((s, e) => s + Math.max(1, Number(e.weight) || 1), 0);
  const totalBiAnW = biAn.reduce((s, e) => s + Math.max(1, Number(e.weight) || 1), 0);

  host.innerHTML = `
    <div class="adm-card adm-card-flush">
      <div class="adm-card-head">
        <h3>Thiết lập Thần Binh Luân</h3>
        <span class="muted">${entries.length} ô trên vòng quay · ${biAn.length} vật phẩm trong Ô Bí Ẩn</span>
      </div>
      <div class="rates-form-grid">
        <div class="rf-item"><label>Giá quay / lượt (LT)</label><input type="number" id="tbCost" min="0" value="${Number(tb.cost) || 0}"></div>
        <div class="rf-item"><label>Bảo đảm Hậu Kỳ (Pity)</label><input type="number" id="tbPity" min="1" max="500" value="${Number(tb.pityMax) || 50}"></div>
        <div class="rf-item"><label>Hoàn khi trùng vũ khí (LT)</label><input type="number" id="tbDupRefund" min="0" value="${Number(tb.dupRefund) || 0}"></div>
        <div class="rf-item"><label>Hoàn trùng Ô Bí Ẩn (LT)</label><input type="number" id="tbBiAnRefund" min="0" value="${Number(tb.biAnRefund) || 0}"></div>
        <div class="rf-item"><label>Yêu cầu cảnh giới</label><select id="tbRealm">${realmOptionsHtml(tb.requireRealm)}</select></div>
      </div>
    </div>

    <div class="adm-card adm-card-flush" id="tbWheelCard">
      <div class="adm-card-head">
        <h3>Các ô trên Vòng Quay Thần Binh (Tổng trọng số: <strong data-total-weight="1">${fmtNum(totalW)}</strong>)</h3>
        <button type="button" id="btnAddTbEntry" class="btn btn-success btn-mini">+ Thêm ô Vũ Khí / Vật Phẩm</button>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th style="width:44px">#</th>
              <th>Vũ khí / Ô vòng quay</th>
              <th style="width:185px">Bậc độ hiếm</th>
              <th class="num" style="width:115px">Trọng số</th>
              <th class="num" style="width:95px">Tỉ lệ %</th>
              <th style="width:74px">Xóa</th>
            </tr>
          </thead>
          <tbody>
            ${entries.map((e, idx) => `
              <tr>
                <td class="muted">${idx + 1}</td>
                <td>${renderItemCell(e.id)}</td>
                <td>
                  <select class="rates-inline-sel" data-tb-bac="${idx}">
                    ${THAN_BINH_BAC_LABELS.map((b) => `<option value="${b.id}" ${b.id === e.bac ? 'selected' : ''}>${b.label}</option>`).join('')}
                  </select>
                </td>
                <td class="num"><input type="number" min="1" max="100000" class="rates-inline-inp" data-tb-w="${idx}" value="${Number(e.weight) || 1}"></td>
                <td class="num"><span class="rates-pct" data-pct-idx="${idx}">${fmtPct(e.weight, totalW)}</span></td>
                <td><button type="button" class="btn btn-mini btn-danger" data-tb-del="${idx}">Xóa</button></td>
              </tr>
            `).join('')}
          </tbody>
        </table>
      </div>
    </div>

    <div class="adm-card adm-card-flush" id="tbBiAnCard">
      <div class="adm-card-head">
        <h3>Kho vật phẩm trong Ô Bí Ẩn (Tổng trọng số: <strong data-total-weight="1">${fmtNum(totalBiAnW)}</strong>)</h3>
        <button type="button" id="btnAddTbBiAn" class="btn btn-success btn-mini">+ Thêm vào Ô Bí Ẩn</button>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th style="width:44px">#</th>
              <th>Vật phẩm Ô Bí Ẩn</th>
              <th class="num" style="width:115px">Trọng số</th>
              <th class="num" style="width:95px">Tỉ lệ %</th>
              <th class="num" style="width:140px">Số lượng (Min–Max)</th>
              <th style="width:74px">Xóa</th>
            </tr>
          </thead>
          <tbody>
            ${biAn.map((e, idx) => `
              <tr>
                <td class="muted">${idx + 1}</td>
                <td>${renderItemCell(e.id)}</td>
                <td class="num"><input type="number" min="1" max="100000" class="rates-inline-inp" data-ba-w="${idx}" value="${Number(e.weight) || 1}"></td>
                <td class="num"><span class="rates-pct" data-pct-idx="${idx}">${fmtPct(e.weight, totalBiAnW)}</span></td>
                <td class="num">
                  <input type="number" min="1" class="rates-inline-inp tiny" data-ba-min="${idx}" value="${Number(e.minQty) || 1}"> –
                  <input type="number" min="1" class="rates-inline-inp tiny" data-ba-max="${idx}" value="${Number(e.maxQty) || 1}">
                </td>
                <td><button type="button" class="btn btn-mini btn-danger" data-ba-del="${idx}">Xóa</button></td>
              </tr>
            `).join('')}
          </tbody>
        </table>
      </div>
    </div>
  `;

  $('#tbCost').oninput = (ev) => { tb.cost = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#tbPity').oninput = (ev) => { tb.pityMax = Math.max(1, Number(ev.target.value) || 50); markRatesDirty(true); };
  $('#tbDupRefund').oninput = (ev) => { tb.dupRefund = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#tbBiAnRefund').oninput = (ev) => { tb.biAnRefund = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#tbRealm').onchange = (ev) => { tb.requireRealm = ev.target.value; markRatesDirty(true); };

  const wheelCard = $('#tbWheelCard');
  wheelCard.querySelectorAll('[data-tb-bac]').forEach((s) => {
    s.onchange = () => { entries[Number(s.dataset.tbBac)].bac = s.value; markRatesDirty(true); };
  });
  wheelCard.querySelectorAll('[data-tb-w]').forEach((inp) => {
    inp.oninput = () => {
      entries[Number(inp.dataset.tbW)].weight = Math.max(1, Number(inp.value) || 1);
      markRatesDirty(true);
      updateLivePctSpans(wheelCard, entries.map((x) => x.weight));
    };
  });
  wheelCard.querySelectorAll('[data-tb-del]').forEach((btn) => {
    btn.onclick = () => {
      if (entries.length <= 1) { showToast('Thần Binh Luân phải có ít nhất 1 ô!'); return; }
      entries.splice(Number(btn.dataset.tbDel), 1);
      markRatesDirty(true);
      renderRatesView();
    };
  });

  $('#btnAddTbEntry').onclick = () => {
    openRatesItemPickerModal({
      title: 'Thêm Vũ Khí / Vật Phẩm vào Thần Binh Luân',
      allowBiAn: true,
      extraFieldsHtml: `
        <div class="form-grid-2" style="margin-top:6px">
          <div class="field"><label>Bậc độ hiếm</label><select id="rpBac">${THAN_BINH_BAC_LABELS.map((b) => `<option value="${b.id}">${b.label}</option>`).join('')}</select></div>
          <div class="field"><label>Trọng số</label><input id="rpWeight" type="number" min="1" value="10"></div>
        </div>
      `,
      onPick: (id) => {
        entries.push({ id, bac: $('#rpBac')?.value || 'so', weight: Math.max(1, Number($('#rpWeight')?.value) || 10) });
        markRatesDirty(true);
        renderRatesView();
      },
    });
  };

  const biAnCard = $('#tbBiAnCard');
  biAnCard.querySelectorAll('[data-ba-w]').forEach((inp) => {
    inp.oninput = () => {
      biAn[Number(inp.dataset.baW)].weight = Math.max(1, Number(inp.value) || 1);
      markRatesDirty(true);
      updateLivePctSpans(biAnCard, biAn.map((x) => x.weight));
    };
  });
  biAnCard.querySelectorAll('[data-ba-min]').forEach((inp) => {
    inp.oninput = () => {
      const idx = Number(inp.dataset.baMin);
      biAn[idx].minQty = Math.max(1, Number(inp.value) || 1);
      if (biAn[idx].maxQty < biAn[idx].minQty) biAn[idx].maxQty = biAn[idx].minQty;
      markRatesDirty(true);
    };
  });
  biAnCard.querySelectorAll('[data-ba-max]').forEach((inp) => {
    inp.oninput = () => {
      const idx = Number(inp.dataset.baMax);
      biAn[idx].maxQty = Math.max(biAn[idx].minQty || 1, Number(inp.value) || 1);
      markRatesDirty(true);
    };
  });
  biAnCard.querySelectorAll('[data-ba-del]').forEach((btn) => {
    btn.onclick = () => {
      if (biAn.length <= 1) { showToast('Ô Bí Ẩn phải giữ lại ít nhất 1 vật phẩm!'); return; }
      biAn.splice(Number(btn.dataset.baDel), 1);
      markRatesDirty(true);
      renderRatesView();
    };
  });

  $('#btnAddTbBiAn').onclick = () => {
    openRatesItemPickerModal({
      title: 'Thêm vật phẩm vào Ô Bí Ẩn (Thần Binh Luân)',
      allowCurrency: true,
      extraFieldsHtml: `
        <div class="form-grid-3" style="margin-top:6px">
          <div class="field"><label>Trọng số</label><input id="rpWeight" type="number" min="1" value="10"></div>
          <div class="field"><label>Số lượng tối thiểu</label><input id="rpMin" type="number" min="1" value="1"></div>
          <div class="field"><label>Số lượng tối đa</label><input id="rpMax" type="number" min="1" value="1"></div>
        </div>
      `,
      onPick: (id) => {
        const minQ = Math.max(1, Number($('#rpMin')?.value) || 1);
        const maxQ = Math.max(minQ, Number($('#rpMax')?.value) || minQ);
        biAn.push({ id, weight: Math.max(1, Number($('#rpWeight')?.value) || 10), minQty: minQ, maxQty: maxQ });
        markRatesDirty(true);
        renderRatesView();
      },
    });
  };
}

// ---------- SUB-TAB 3: MỞ HỘP / RƯƠNG ----------
function renderBoxesTab(host) {
  const boxes = ratesConfigState.boxes || {};
  const boxIds = Object.keys(boxes);
  if (!boxes[currentBoxId] && boxIds.length) currentBoxId = boxIds[0];
  const box = boxes[currentBoxId];
  if (!box) { host.innerHTML = '<div class="muted">Chưa có cấu hình hộp thưởng.</div>'; return; }

  const slots = box.slots || [];
  host.innerHTML = `
    <div class="rates-pill-bar">
      ${boxIds.map((id) => {
        const b = boxes[id];
        return `<button type="button" class="cat-chip ${id === currentBoxId ? 'on' : ''}" data-boxid="${esc(id)}">${esc(b.name || id)} <span class="cat-cnt">${(b.slots || []).length} ô</span></button>`;
      }).join('')}
      <button type="button" id="btnAddBoxSlot" class="btn btn-mini btn-success" style="margin-left:auto">+ Thêm ô thưởng cho hộp này</button>
    </div>

    ${slots.map((sl, si) => {
      const items = sl.items || [];
      const totalW = items.reduce((s, it) => s + Math.max(1, Number(it.weight) || 1), 0);
      return `
        <div class="adm-card adm-card-flush" data-slot-card="${si}">
          <div class="rates-slot-head">
            <div class="rates-slot-head-left">
              <span class="badge blue">Ô #${si + 1}</span>
              <input type="text" data-sl-ten="${si}" value="${esc(sl.ten || '')}" placeholder="Tên ô thưởng...">
              <label style="display:inline-flex;align-items:center;gap:5px;font-size:12px;font-weight:600;cursor:pointer">
                <input type="checkbox" data-sl-khoa="${si}" ${sl.khoa ? 'checked' : ''}> Khóa niệm
              </label>
              <span class="muted">Tổng trọng số: <strong data-total-weight="1">${fmtNum(totalW)}</strong></span>
            </div>
            <div class="actions-wrap">
              <button type="button" class="btn btn-mini btn-success" data-sl-add="${si}">+ Thêm vật phẩm</button>
              <button type="button" class="btn btn-mini btn-danger" data-sl-del="${si}">Xóa ô</button>
            </div>
          </div>
          <div class="grid-wrap">
            <table class="grid">
              <thead>
                <tr>
                  <th style="width:44px">#</th>
                  <th>Vật phẩm rơi ra</th>
                  <th class="num" style="width:115px">Trọng số</th>
                  <th class="num" style="width:95px">Tỉ lệ %</th>
                  <th class="num" style="width:150px">Số lượng (Min–Max)</th>
                  <th style="width:74px">Xóa</th>
                </tr>
              </thead>
              <tbody>
                ${items.map((it, ii) => `
                  <tr>
                    <td class="muted">${ii + 1}</td>
                    <td>${renderItemCell(it.id)}</td>
                    <td class="num"><input type="number" min="1" max="100000" class="rates-inline-inp" data-bi-w="${si}:${ii}" value="${Number(it.weight) || 1}"></td>
                    <td class="num"><span class="rates-pct" data-pct-idx="${ii}">${fmtPct(it.weight, totalW)}</span></td>
                    <td class="num">
                      <input type="number" min="1" class="rates-inline-inp tiny" data-bi-min="${si}:${ii}" value="${Number(it.minQty) || 1}"> –
                      <input type="number" min="1" class="rates-inline-inp tiny" data-bi-max="${si}:${ii}" value="${Number(it.maxQty) || 1}">
                    </td>
                    <td><button type="button" class="btn btn-mini btn-danger" data-bi-del="${si}:${ii}">Xóa</button></td>
                  </tr>
                `).join('')}
              </tbody>
            </table>
          </div>
        </div>
      `;
    }).join('')}
  `;

  host.querySelectorAll('[data-boxid]').forEach((b) => {
    b.onclick = () => { currentBoxId = b.dataset.boxid; renderRatesView(); };
  });

  $('#btnAddBoxSlot').onclick = () => {
    slots.push({ ten: `Ô thưởng ${slots.length + 1}`, khoa: true, items: [{ id: 'linh_thach', weight: 100, minQty: 100, maxQty: 500 }] });
    markRatesDirty(true);
    renderRatesView();
  };

  host.querySelectorAll('[data-sl-ten]').forEach((inp) => {
    inp.oninput = () => { slots[Number(inp.dataset.slTen)].ten = inp.value; markRatesDirty(true); };
  });
  host.querySelectorAll('[data-sl-khoa]').forEach((chk) => {
    chk.onchange = () => { slots[Number(chk.dataset.slKhoa)].khoa = chk.checked; markRatesDirty(true); };
  });
  host.querySelectorAll('[data-sl-del]').forEach((btn) => {
    btn.onclick = () => {
      if (slots.length <= 1) { showToast('Mỗi hộp phải giữ lại ít nhất 1 ô thưởng!'); return; }
      slots.splice(Number(btn.dataset.slDel), 1);
      markRatesDirty(true);
      renderRatesView();
    };
  });
  host.querySelectorAll('[data-sl-add]').forEach((btn) => {
    btn.onclick = () => {
      const si = Number(btn.dataset.slAdd);
      openRatesItemPickerModal({
        title: `Thêm vật phẩm vào ${box.name} — Ô #${si + 1}`,
        allowCurrency: true,
        extraFieldsHtml: `
          <div class="form-grid-3" style="margin-top:6px">
            <div class="field"><label>Trọng số</label><input id="rpWeight" type="number" min="1" value="10"></div>
            <div class="field"><label>Số lượng Min</label><input id="rpMin" type="number" min="1" value="1"></div>
            <div class="field"><label>Số lượng Max</label><input id="rpMax" type="number" min="1" value="1"></div>
          </div>
        `,
        onPick: (id) => {
          const minQ = Math.max(1, Number($('#rpMin')?.value) || 1);
          const maxQ = Math.max(minQ, Number($('#rpMax')?.value) || minQ);
          slots[si].items.push({ id, weight: Math.max(1, Number($('#rpWeight')?.value) || 10), minQty: minQ, maxQty: maxQ });
          markRatesDirty(true);
          renderRatesView();
        },
      });
    };
  });

  host.querySelectorAll('[data-bi-w]').forEach((inp) => {
    inp.oninput = () => {
      const [si, ii] = inp.dataset.biW.split(':').map(Number);
      slots[si].items[ii].weight = Math.max(1, Number(inp.value) || 1);
      markRatesDirty(true);
      const card = host.querySelector(`[data-slot-card="${si}"]`);
      if (card) updateLivePctSpans(card, slots[si].items.map((x) => x.weight));
    };
  });
  host.querySelectorAll('[data-bi-min]').forEach((inp) => {
    inp.oninput = () => {
      const [si, ii] = inp.dataset.biMin.split(':').map(Number);
      const it = slots[si].items[ii];
      it.minQty = Math.max(1, Number(inp.value) || 1);
      if (it.maxQty < it.minQty) it.maxQty = it.minQty;
      markRatesDirty(true);
    };
  });
  host.querySelectorAll('[data-bi-max]').forEach((inp) => {
    inp.oninput = () => {
      const [si, ii] = inp.dataset.biMax.split(':').map(Number);
      const it = slots[si].items[ii];
      it.maxQty = Math.max(it.minQty || 1, Number(inp.value) || 1);
      markRatesDirty(true);
    };
  });
  host.querySelectorAll('[data-bi-del]').forEach((btn) => {
    btn.onclick = () => {
      const [si, ii] = btn.dataset.biDel.split(':').map(Number);
      if (slots[si].items.length <= 1) { showToast('Mỗi ô thưởng phải có ít nhất 1 vật phẩm!'); return; }
      slots[si].items.splice(ii, 1);
      markRatesDirty(true);
      renderRatesView();
    };
  });
}

// ---------- SUB-TAB 4: ĐẬP ĐỒ & ĐỘT PHÁ ----------
function renderUpgradeTab(host) {
  const su = ratesConfigState.skillUpgrade;
  const brew = ratesConfigState.brewMerge || [];
  const fg = ratesConfigState.forge;
  const bt = ratesConfigState.breakthrough;

  host.innerHTML = `
    <div class="adm-card adm-card-flush">
      <div class="adm-card-head">
        <h3>1. Đập Bí Tịch / Đột Phá Kỹ Năng (Tầng 1 → 10)</h3>
        <span class="muted">Đồng bộ realtime tỉ lệ &amp; giá sang Client + Server</span>
      </div>
      <div class="rates-form-grid">
        <div class="rf-item"><label>Tầng mở tối đa (1–10)</label><input type="number" id="suMaxTier" min="1" max="10" value="${Number(su.maxOpenTier) || 6}"></div>
        <div class="rf-item"><label>Bảo đảm sau X lần xịt (Pity)</label><input type="number" id="suPity" min="1" max="100" value="${Number(su.pityMax) || 5}"></div>
        <div class="rf-item"><label>Cảnh giới mở tính năng</label><select id="suRealm">${realmOptionsHtml(su.requireRealm)}</select></div>
      </div>
      <div class="rates-chk-row">
        <label><input type="checkbox" id="suConsumeMats" ${su.consumeMaterials ? 'checked' : ''}> Bắt buộc tiêu hao nguyên liệu (ngoài Linh Thạch) khi đập bí tịch</label>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th style="width:74px">Tầng</th>
              <th class="num" style="width:140px">Giá Linh Thạch</th>
              <th class="num" style="width:125px">Tỉ lệ thành công (%)</th>
              <th style="width:205px">Cảnh giới yêu cầu</th>
              <th>Nguyên liệu kèm theo</th>
              <th style="width:82px">Sửa NL</th>
            </tr>
          </thead>
          <tbody>
            ${(su.tiers || []).map((t, idx) => `
              <tr>
                <td><strong>Tầng ${t.tier}</strong></td>
                <td class="num"><input type="number" min="0" class="rates-inline-inp" style="width:105px" data-st-cost="${idx}" value="${Number(t.costStones) || 0}"></td>
                <td class="num"><input type="number" min="1" max="100" step="0.5" class="rates-inline-inp" data-st-rate="${idx}" value="${Number(t.successRatePct) || 100}"> %</td>
                <td><select class="rates-inline-sel" style="max-width:195px" data-st-realm="${idx}">${realmOptionsHtml(t.requireRealm)}</select></td>
                <td>
                  <div class="rates-mat-wrap">
                    ${(t.materials || []).map((m) => `<span class="rates-mat-chip">${esc(getItemMeta(m.id).name)} ×${m.qty}</span>`).join('') || '<span class="muted">Chỉ tốn Linh Thạch</span>'}
                  </div>
                </td>
                <td><button type="button" class="btn btn-mini btn-ghost" data-st-mats="${idx}">Sửa NL</button></td>
              </tr>
            `).join('')}
          </tbody>
        </table>
      </div>
    </div>

    <div class="adm-card adm-card-flush">
      <div class="adm-card-head">
        <h3>2. Ghép Yêu Đan (Đan Lô)</h3>
        <span class="muted">Chỉnh tỉ lệ ghép thường &amp; ghép dùng Bảo Mệnh Phù</span>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th>Công thức ghép Yêu Đan</th>
              <th class="num" style="width:150px">Tỉ lệ thường (%)</th>
              <th class="num" style="width:185px">Tỉ lệ kèm Bảo Mệnh Phù (%)</th>
              <th class="num" style="width:140px">Số Bảo Mệnh Phù</th>
            </tr>
          </thead>
          <tbody>
            ${brew.map((row, idx) => `
              <tr>
                <td>${renderItemCell(row.outputId || row.id)}</td>
                <td class="num"><input type="number" min="1" max="100" step="1" class="rates-inline-inp" data-bm-norm="${idx}" value="${Number(row.normalRatePct) || 70}"> %</td>
                <td class="num"><input type="number" min="1" max="100" step="1" class="rates-inline-inp" data-bm-phu="${idx}" value="${Number(row.phuRatePct) || 100}"> %</td>
                <td class="num"><input type="number" min="1" max="99" class="rates-inline-inp tiny" data-bm-qty="${idx}" value="${Number(row.phuQty) || 3}"> lá</td>
              </tr>
            `).join('')}
          </tbody>
        </table>
      </div>
    </div>

    <div class="adm-card adm-card-flush">
      <div class="adm-card-head">
        <h3>3. Rèn Binh Khí (Thợ Rèn)</h3>
        <button type="button" id="btnAddForgeOverride" class="btn btn-success btn-mini">+ Tùy chỉnh công thức rèn</button>
      </div>
      <div class="rates-form-grid">
        <div class="rf-item"><label>Tỉ lệ rèn thành công mặc định (%)</label><input type="number" id="fgRate" min="1" max="100" step="1" value="${Number(fg.globalSuccessRatePct) || 100}"></div>
        <div class="rf-item"><label>Hệ số giá Linh Thạch (x)</label><input type="number" id="fgStoneMul" min="0.1" max="10" step="0.1" value="${Number(fg.stoneMultiplier) || 1}"></div>
        <div class="rf-item"><label>Hệ số Khoáng Thạch (x)</label><input type="number" id="fgOreMul" min="0.1" max="10" step="0.1" value="${Number(fg.oreMultiplier) || 1}"></div>
      </div>
      <div class="rates-chk-row">
        <label><input type="checkbox" id="fgConsumeOre" ${fg.consumeOreOnFail ? 'checked' : ''}> Trừ luôn Khoáng Thạch khi rèn thất bại (mặc định chỉ mất Linh Thạch)</label>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th>Công thức rèn tùy chỉnh riêng</th>
              <th class="num" style="width:130px">Linh Thạch</th>
              <th class="num" style="width:110px">Khoáng Thạch</th>
              <th class="num" style="width:130px">Tỉ lệ thành công (%)</th>
              <th style="width:74px">Xóa</th>
            </tr>
          </thead>
          <tbody>
            ${(fg.overrides || []).map((o, idx) => `
              <tr>
                <td>${renderItemCell(o.id)}</td>
                <td class="num"><input type="number" min="0" class="rates-inline-inp" style="width:95px" data-fo-st="${idx}" value="${Number(o.stones) || 0}"></td>
                <td class="num"><input type="number" min="0" class="rates-inline-inp tiny" data-fo-ore="${idx}" value="${Number(o.ore) || 0}"></td>
                <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" data-fo-rate="${idx}" value="${Number(o.successRatePct) || 100}"> %</td>
                <td><button type="button" class="btn btn-mini btn-danger" data-fo-del="${idx}">Xóa</button></td>
              </tr>
            `).join('') || '<tr><td colspan="5" class="muted">Chưa có công thức rèn ghi đè — tất cả dùng thiết lập chung ở trên.</td></tr>'}
          </tbody>
        </table>
      </div>
    </div>

    <div class="adm-card adm-card-flush">
      <div class="adm-card-head">
        <h3>4. Đột Phá Cảnh Giới (Trúc Cơ / Hậu Kỳ / Kết Đan)</h3>
        <span class="muted">Tỉ lệ thành công khi bấm Đột phá trong game</span>
      </div>
      <div class="grid-wrap">
        <table class="grid">
          <thead>
            <tr>
              <th>Mốc Đột Phá</th>
              <th class="num" style="width:150px">Tỉ lệ thường (%)</th>
              <th class="num" style="width:185px">Tỉ lệ kèm Bảo Mệnh Phù (%)</th>
              <th class="num" style="width:140px">Số Bảo Mệnh Phù</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <td><strong>Luyện Khí 13 → Trúc Cơ Sơ Kỳ</strong></td>
              <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" id="btTcNorm" value="${Number(bt.trucCoNormalPct) || 70}"> %</td>
              <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" id="btTcPhu" value="${Number(bt.trucCoPhuPct) || 100}"> %</td>
              <td class="num"><input type="number" min="0" max="99" class="rates-inline-inp tiny" id="btTcQty" value="${Number(bt.trucCoPhuQty) || 5}"> lá</td>
            </tr>
            <tr>
              <td><strong>Trúc Cơ Trung Kỳ → Trúc Cơ Hậu Kỳ</strong></td>
              <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" id="btHkNorm" value="${Number(bt.hauKyNormalPct) || 70}"> %</td>
              <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" id="btHkPhu" value="${Number(bt.hauKyPhuPct) || 100}"> %</td>
              <td class="num"><input type="number" min="0" max="99" class="rates-inline-inp tiny" id="btHkQty" value="${Number(bt.hauKyPhuQty) || 10}"> lá</td>
            </tr>
            <tr>
              <td><strong>Trúc Cơ Hậu Kỳ / Giả Đan → Kết Đan Sơ Kỳ</strong></td>
              <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" id="btKdNorm" value="${Number(bt.ketDanNormalPct) || 60}"> %</td>
              <td class="num"><input type="number" min="1" max="100" class="rates-inline-inp" id="btKdPhu" value="${Number(bt.ketDanPhuPct) || 100}"> %</td>
              <td class="num"><input type="number" min="0" max="99" class="rates-inline-inp tiny" id="btKdQty" value="${Number(bt.ketDanPhuQty) || 10}"> lá</td>
            </tr>
          </tbody>
        </table>
      </div>
      <div class="rates-note">Lưu ý: Mọi thay đổi được lưu riêng tại <code>RES/rates-config.json</code> (không đụng tới <code>config.json</code>) và áp dụng trực tiếp cho toàn bộ người chơi ngay khi bấm <strong>Lưu &amp; Áp dụng ngay</strong>.</div>
    </div>
  `;

  // Bind 1. Skill Upgrade
  $('#suMaxTier').oninput = (ev) => { su.maxOpenTier = Math.max(1, Math.min(10, Number(ev.target.value) || 6)); markRatesDirty(true); };
  $('#suPity').oninput = (ev) => { su.pityMax = Math.max(1, Number(ev.target.value) || 5); markRatesDirty(true); };
  $('#suRealm').onchange = (ev) => { su.requireRealm = ev.target.value; markRatesDirty(true); };
  $('#suConsumeMats').onchange = (ev) => { su.consumeMaterials = ev.target.checked; markRatesDirty(true); };
  host.querySelectorAll('[data-st-cost]').forEach((inp) => {
    inp.oninput = () => { su.tiers[Number(inp.dataset.stCost)].costStones = Math.max(0, Number(inp.value) || 0); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-st-rate]').forEach((inp) => {
    inp.oninput = () => { su.tiers[Number(inp.dataset.stRate)].successRatePct = Math.max(1, Math.min(100, Number(inp.value) || 1)); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-st-realm]').forEach((sel) => {
    sel.onchange = () => { su.tiers[Number(sel.dataset.stRealm)].requireRealm = sel.value; markRatesDirty(true); };
  });
  host.querySelectorAll('[data-st-mats]').forEach((btn) => {
    btn.onclick = () => openSkillTierMatsModal(su.tiers[Number(btn.dataset.stMats)]);
  });

  // Bind 2. Brew Merge
  host.querySelectorAll('[data-bm-norm]').forEach((inp) => {
    inp.oninput = () => { brew[Number(inp.dataset.bmNorm)].normalRatePct = Math.max(1, Math.min(100, Number(inp.value) || 1)); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-bm-phu]').forEach((inp) => {
    inp.oninput = () => { brew[Number(inp.dataset.bmPhu)].phuRatePct = Math.max(1, Math.min(100, Number(inp.value) || 1)); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-bm-qty]').forEach((inp) => {
    inp.oninput = () => { brew[Number(inp.dataset.bmQty)].phuQty = Math.max(1, Number(inp.value) || 1); markRatesDirty(true); };
  });

  // Bind 3. Forge
  $('#fgRate').oninput = (ev) => { fg.globalSuccessRatePct = Math.max(1, Math.min(100, Number(ev.target.value) || 100)); markRatesDirty(true); };
  $('#fgStoneMul').oninput = (ev) => { fg.stoneMultiplier = Math.max(0.1, Number(ev.target.value) || 1); markRatesDirty(true); };
  $('#fgOreMul').oninput = (ev) => { fg.oreMultiplier = Math.max(0.1, Number(ev.target.value) || 1); markRatesDirty(true); };
  $('#fgConsumeOre').onchange = (ev) => { fg.consumeOreOnFail = ev.target.checked; markRatesDirty(true); };
  host.querySelectorAll('[data-fo-st]').forEach((inp) => {
    inp.oninput = () => { fg.overrides[Number(inp.dataset.foSt)].stones = Math.max(0, Number(inp.value) || 0); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-fo-ore]').forEach((inp) => {
    inp.oninput = () => { fg.overrides[Number(inp.dataset.foOre)].ore = Math.max(0, Number(inp.value) || 0); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-fo-rate]').forEach((inp) => {
    inp.oninput = () => { fg.overrides[Number(inp.dataset.foRate)].successRatePct = Math.max(1, Math.min(100, Number(inp.value) || 100)); markRatesDirty(true); };
  });
  host.querySelectorAll('[data-fo-del]').forEach((btn) => {
    btn.onclick = () => { fg.overrides.splice(Number(btn.dataset.foDel), 1); markRatesDirty(true); renderRatesView(); };
  });

  $('#btnAddForgeOverride').onclick = () => {
    const recipes = ratesForgeRecipes || [];
    if (!recipes.length) { showToast('Không có công thức rèn nào trong dữ liệu server.'); return; }
    openModal('Tùy chỉnh riêng Công Thức Rèn Binh Khí', `
      <div class="field">
        <label>Chọn công thức rèn</label>
        <select id="foRecSel">${recipes.map((r) => `<option value="${esc(r.id)}">${esc(r.name)} (${esc(r.id)}) — mặc định ${fmtNum(r.stones)} LT / ${r.ore} khoáng</option>`).join('')}</select>
      </div>
      <div class="form-grid-3">
        <div class="field"><label>Linh Thạch</label><input id="foRecSt" type="number" min="0" value="${recipes[0].stones}"></div>
        <div class="field"><label>Khoáng Thạch</label><input id="foRecOre" type="number" min="0" value="${recipes[0].ore}"></div>
        <div class="field"><label>Tỉ lệ (%)</label><input id="foRecRate" type="number" min="1" max="100" value="${Number(fg.globalSuccessRatePct) || 100}"></div>
      </div>
    `, () => {
      const rid = $('#foRecSel').value;
      const rec = recipes.find((r) => r.id === rid) || { id: rid, name: rid };
      const obj = {
        id: rid,
        name: rec.name,
        stones: Math.max(0, Number($('#foRecSt').value) || 0),
        ore: Math.max(0, Number($('#foRecOre').value) || 0),
        successRatePct: Math.max(1, Math.min(100, Number($('#foRecRate').value) || 100)),
      };
      const ex = fg.overrides.findIndex((o) => o.id === rid);
      if (ex >= 0) fg.overrides[ex] = obj;
      else fg.overrides.push(obj);
      markRatesDirty(true);
      closeModal();
      renderRatesView();
    }, 'Lưu công thức');
    $('#foRecSel').onchange = () => {
      const rec = recipes.find((r) => r.id === $('#foRecSel').value);
      if (rec) { $('#foRecSt').value = rec.stones; $('#foRecOre').value = rec.ore; }
    };
  };

  // Bind 4. Breakthrough
  $('#btTcNorm').oninput = (ev) => { bt.trucCoNormalPct = Math.max(1, Math.min(100, Number(ev.target.value) || 70)); markRatesDirty(true); };
  $('#btTcPhu').oninput = (ev) => { bt.trucCoPhuPct = Math.max(1, Math.min(100, Number(ev.target.value) || 100)); markRatesDirty(true); };
  $('#btTcQty').oninput = (ev) => { bt.trucCoPhuQty = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#btHkNorm').oninput = (ev) => { bt.hauKyNormalPct = Math.max(1, Math.min(100, Number(ev.target.value) || 70)); markRatesDirty(true); };
  $('#btHkPhu').oninput = (ev) => { bt.hauKyPhuPct = Math.max(1, Math.min(100, Number(ev.target.value) || 100)); markRatesDirty(true); };
  $('#btHkQty').oninput = (ev) => { bt.hauKyPhuQty = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
  $('#btKdNorm').oninput = (ev) => { bt.ketDanNormalPct = Math.max(1, Math.min(100, Number(ev.target.value) || 60)); markRatesDirty(true); };
  $('#btKdPhu').oninput = (ev) => { bt.ketDanPhuPct = Math.max(1, Math.min(100, Number(ev.target.value) || 100)); markRatesDirty(true); };
  $('#btKdQty').oninput = (ev) => { bt.ketDanPhuQty = Math.max(0, Number(ev.target.value) || 0); markRatesDirty(true); };
}

function openSkillTierMatsModal(tierObj) {
  const draft = (tierObj.materials || []).map((m) => ({ id: m.id, qty: Number(m.qty) || 1 }));
  const allItems = gameDataCache?.items || [];

  const drawModal = () => {
    const listHtml = draft.map((m, idx) => `
      <div class="gc-sel-row">
        <div class="gc-sel-info">
          ${artThumb(getItemMeta(m.id).icon, getItemMeta(m.id).name, false)}
          <div class="gc-sel-meta">
            <div class="gc-sel-name">${esc(getItemMeta(m.id).name)}</div>
            <div class="gc-sel-id">${esc(m.id)}</div>
          </div>
        </div>
        <input type="number" min="1" class="gc-qty-inp" data-tm-qty="${idx}" value="${m.qty}">
        <button type="button" class="btn btn-mini btn-danger" data-tm-del="${idx}">×</button>
      </div>
    `).join('') || '<div class="gc-sel-empty">Chưa có nguyên liệu nào (chỉ tốn Linh Thạch).</div>';

    const el = $('#tmDraftList');
    if (el) {
      el.innerHTML = listHtml;
      hydrateSmartImages(el);
      el.querySelectorAll('[data-tm-qty]').forEach((inp) => {
        inp.oninput = () => { draft[Number(inp.dataset.tmQty)].qty = Math.max(1, Number(inp.value) || 1); };
      });
      el.querySelectorAll('[data-tm-del]').forEach((btn) => {
        btn.onclick = () => { draft.splice(Number(btn.dataset.tmDel), 1); drawModal(); };
      });
    }
  };

  openModal(`Nguyên liệu Đập Bí Tịch — Tầng ${tierObj.tier}`, `
    <div id="tmDraftList" class="gc-sel-list"></div>
    <div class="gc-picker-box">
      <div class="gc-picker-bar">
        <input id="tmSearch" class="gc-pick-search" placeholder="Tìm nguyên liệu để thêm...">
        <span class="gc-pick-qty-wrap">SL: <input id="tmAddQty" type="number" min="1" value="1" class="gc-pick-qty"></span>
      </div>
      <div id="tmPickList" class="gc-pick-list" style="max-height:175px"></div>
    </div>
  `, () => {
    tierObj.materials = draft.filter((m) => m.id && m.qty > 0);
    markRatesDirty(true);
    closeModal();
    renderRatesView();
  }, 'Xong');

  const box = document.querySelector('#modalBackdrop .modal-box');
  if (box) box.classList.add('modal-wide');
  drawModal();

  const drawPicker = () => {
    const q = stripVi($('#tmSearch')?.value || '');
    const list = allItems.filter((it) => !q || stripVi(it.name).includes(q) || stripVi(it.id).includes(q)).slice(0, 50);
    const pEl = $('#tmPickList');
    if (!pEl) return;
    pEl.innerHTML = list.map((it) => `
      <div class="gc-pick-row">
        <div class="gc-sel-info">
          ${artThumb(it.icon, it.name, false)}
          <div class="gc-sel-meta"><div class="gc-sel-name">${esc(it.name)}</div><div class="gc-sel-id">${esc(it.id)}</div></div>
        </div>
        <button type="button" class="btn btn-mini btn-primary" data-tm-add="${esc(it.id)}">+ Thêm</button>
      </div>
    `).join('');
    hydrateSmartImages(pEl);
    pEl.querySelectorAll('[data-tm-add]').forEach((b) => {
      b.onclick = () => {
        const id = b.dataset.tmAdd;
        const qty = Math.max(1, Number($('#tmAddQty')?.value) || 1);
        const ex = draft.find((d) => d.id === id);
        if (ex) ex.qty += qty; else draft.push({ id, qty });
        drawModal();
      };
    });
  };
  $('#tmSearch').oninput = drawPicker;
  drawPicker();
}

async function bootConnected() {
  gameDataCache = null;
  await ensureGameData();
  await refreshCurrentView();
  const resMeta = await api('/api/admin/res?cat=items&q=');
  if (resMeta.data && resMeta.data.total) {
    $('#cnt_res').textContent = resMeta.data.total;
    $('#cnt_res').hidden = false;
  }
}

(async function boot() {
  const ping = await api('/api/admin/ping');
  if (ping.data && ping.data.ok) {
    setServerOffline(false);
    await bootConnected();
  } else {
    setServerOffline(true);
  }
})();

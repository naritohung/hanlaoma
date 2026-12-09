/* trang-chu.js — tương tác trang chủ (CSP script-src 'self' chặn script inline). */
(function () {
  'use strict';

  var $ = function (sel, root) { return (root || document).querySelector(sel); };
  var $$ = function (sel, root) { return Array.prototype.slice.call((root || document).querySelectorAll(sel)); };

  /* ---- Menu điện thoại ---- */
  var menu = $('.menu-toggle');
  var nav = $('#site-nav');
  if (menu && nav) {
    menu.addEventListener('click', function () {
      var open = menu.getAttribute('aria-expanded') === 'true';
      menu.setAttribute('aria-expanded', String(!open));
      nav.classList.toggle('is-open', !open);
    });
    nav.addEventListener('click', function (event) {
      if (event.target.closest('a')) {
        menu.setAttribute('aria-expanded', 'false');
        nav.classList.remove('is-open');
      }
    });
  }

  /* ---- Tablist dùng chung: mũi tên đổi tab ---- */
  function tablist(group, pick) {
    var tabs = $$('[role="tab"]', group);
    function chon(i, focus) {
      tabs.forEach(function (tab, k) {
        var on = k === i;
        tab.classList.toggle('is-active', on);
        tab.setAttribute('aria-selected', String(on));
        tab.tabIndex = on ? 0 : -1;
      });
      if (focus) tabs[i].focus();
      pick(tabs[i], i, tabs.length);
    }
    tabs.forEach(function (tab, i) { tab.addEventListener('click', function () { chon(i, false); }); });
    group.addEventListener('keydown', function (event) {
      var i = tabs.indexOf(document.activeElement);
      if (i < 0) return;
      var k = event.key, next = -1;
      if (k === 'ArrowRight' || k === 'ArrowDown') next = (i + 1) % tabs.length;
      else if (k === 'ArrowLeft' || k === 'ArrowUp') next = (i - 1 + tabs.length) % tabs.length;
      else if (k === 'Home') next = 0;
      else if (k === 'End') next = tabs.length - 1;
      if (next < 0) return;
      event.preventDefault();
      chon(next, true);
    });
    return { chon: chon, tabs: tabs, hienTai: function () { return tabs.indexOf(group.querySelector('.is-active')); } };
  }

  /* ---- Bản đồ ---- */
  var atlas = $('[data-atlas]');
  if (atlas) {
    var imgA = $('[data-atlas-a]', atlas), imgB = $('[data-atlas-b]', atlas);
    var tag = $('[data-atlas-tag]', atlas), name = $('[data-atlas-name]', atlas), line = $('[data-atlas-line]', atlas);
    var count = $('[data-atlas-count]', atlas);
    var front = imgA, back = imgB, token = 0;
    var ctl = tablist($('.atlas-list', atlas), function (btn, i, n) {
      var my = ++token;
      var src = 'landing-assets/maps/' + btn.getAttribute('data-map') + '.webp';
      var pre = new Image();
      pre.onload = pre.onerror = function () {
        if (my !== token) return;
        back.src = src;
        back.alt = btn.getAttribute('data-name');
        back.classList.add('is-on');
        front.classList.remove('is-on');
        var t = front; front = back; back = t;
      };
      pre.src = src;
      tag.textContent = btn.getAttribute('data-tag');
      tag.className = 'chip chip-' + btn.getAttribute('data-cls');
      name.textContent = btn.getAttribute('data-name');
      line.textContent = btn.getAttribute('data-line');
      count.textContent = ('0' + (i + 1)).slice(-2) + ' / ' + ('0' + n).slice(-2);
      if (btn.scrollIntoView && window.matchMedia('(max-width:900px)').matches) {
        var list = btn.parentNode;
        list.scrollTo({ left: btn.offsetLeft - (list.clientWidth - btn.clientWidth) / 2, behavior: 'smooth' });
      }
    });
    $('[data-atlas-prev]', atlas).addEventListener('click', function () { ctl.chon((ctl.hienTai() - 1 + ctl.tabs.length) % ctl.tabs.length, false); });
    $('[data-atlas-next]', atlas).addEventListener('click', function () { ctl.chon((ctl.hienTai() + 1) % ctl.tabs.length, false); });
  }

  /* ---- Bí tịch: lưới chiêu + thẻ chi tiết (dữ liệu sinh bởi tools/trang-chu-bi-tich.mjs) ---- */
  var tk = $('[data-tk]');
  var tkJson = $('#bi-tich-du-lieu');
  if (tk && tkJson) {
    var DS = JSON.parse(tkJson.textContent);
    var theoId = {};
    var TEN_PHAM = { so: 'Sơ Cấp', trung: 'Trung Cấp', thuong: 'Thượng Phẩm' };
    var TEN_DAO = { chinh: 'Chính Đạo', ma: 'Ma Đạo' };
    var boDau = function (s) {
      return s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').toLowerCase();
    };
    DS.forEach(function (x) {
      theoId[x.id] = x;
      x.q = boDau([x.n, x.h, x.p, x.l, x.y, x.c, TEN_PHAM[x.t], TEN_DAO[x.d] || '']
        .concat(x.tg, x.k, x.s.map(function (r) { return r[1]; })).join(' '));
    });
    var grid = $('[data-tk-grid]', tk);
    var tiles = $$('.tk-o', grid);
    var spot = $('[data-tk-spot]', tk);
    var sp = function (k) { return $('[data-sp="' + k + '"]', spot); };
    var nutPham = $$('[data-tk-pham]', tk), nutDao = $$('[data-tk-dao]', tk), nutLoi = $$('[data-tk-loi]', tk);
    var tim = $('[data-tk-tim]', tk);
    var loc = { pham: '', dao: '', loi: '', tim: '' };
    var hien = tiles.slice();
    var chon = '';
    var token = 0;
    var dt = matchMedia('(max-width:700px)');

    var anhLon = function (id) { return 'landing-assets/bi-tich/lon/' + id + '.webp'; };
    var the = function (tag, text, d) {
      var el = document.createElement(tag);
      el.textContent = text;
      if (d) el.setAttribute('data-d', d);
      return el;
    };
    var khop = function (x, boPham) {
      return (boPham || !loc.pham || x.t === loc.pham) && (!loc.dao || x.d === loc.dao) &&
        (!loc.loi || x.f.indexOf(loc.loi) >= 0) && (!loc.tim || x.q.indexOf(loc.tim) >= 0);
    };

    var veThe = function (id) {
      var x = theoId[id], my = ++token;
      chon = id;
      tiles.forEach(function (o) {
        var on = o.getAttribute('data-id') === id;
        o.classList.toggle('is-on', on);
        o.setAttribute('aria-selected', String(on));
        o.tabIndex = on ? 0 : -1;
      });
      spot.style.setProperty('--g', x.g);
      spot.setAttribute('data-t', x.t);
      if (x.d) spot.setAttribute('data-d', x.d); else spot.removeAttribute('data-d');
      var img = sp('anh');
      if (img.getAttribute('src') !== anhLon(id)) {
        var pre = new Image();
        pre.onload = pre.onerror = function () {
          if (my !== token) return;
          img.src = anhLon(id);
          img.alt = 'Biểu tượng ' + x.n;
        };
        pre.src = anhLon(id);
      }
      sp('pham').textContent = TEN_PHAM[x.t];
      sp('he').textContent = x.h ? 'Hệ ' + x.h : '';
      sp('cap').textContent = x.p;
      sp('ten').textContent = x.n;
      sp('gon').textContent = x.l;
      var tags = sp('the');
      tags.textContent = '';
      if (x.d) tags.appendChild(the('li', TEN_DAO[x.d], x.d));
      x.tg.forEach(function (t) { tags.appendChild(the('li', t)); });
      var so = sp('so');
      so.textContent = '';
      x.s.concat([['Yêu cầu', x.y || 'Không yêu cầu']]).forEach(function (r) {
        var o = document.createElement('div'), phan = r[1].split(' · ');
        var dd = the('dd', r[0] === 'Yêu cầu' ? phan.shift() : r[1]);
        /* "Trúc Cơ Trung Kỳ · mang Kiếm Hạp": cảnh giới đậm, điều kiện kèm theo xuống dòng nhỏ. */
        if (r[0] === 'Yêu cầu' && phan.length) dd.appendChild(the('small', phan.join(' · ')));
        o.appendChild(the('dt', r[0]));
        o.appendChild(dd);
        so.appendChild(o);
      });
      var cong = sp('cong');
      cong.hidden = !x.c;
      if (x.c) {
        cong.textContent = '';
        cong.appendChild(document.createTextNode('Mang '));
        cong.appendChild(the('b', x.c));
        cong.appendChild(document.createTextNode(': đủ sát thương. Thiếu: còn 50%.'));
      }
      var nguon = sp('nguon');
      nguon.textContent = '';
      x.k.forEach(function (k) { nguon.appendChild(the('li', k)); });
      var du = sp('du'), y = theoId[x.du];
      du.hidden = !y;
      if (y) {
        du.setAttribute('data-id', y.id);
        $('img', du).src = 'landing-assets/bi-tich/' + y.id + '.webp';
        $('small', du).textContent = 'Đối ứng ' + TEN_DAO[y.d];
        $('b', du).textContent = y.n;
      }
      demLai();
      spot.classList.remove('is-doi');
      void spot.offsetWidth;
      spot.classList.add('is-doi');
    };
    var demLai = function () {
      var i = hien.map(function (o) { return o.getAttribute('data-id'); }).indexOf(chon);
      sp('dem').textContent = (i < 0 ? '–' : i + 1) + ' / ' + hien.length;
    };
    var tileOf = function (id) {
      for (var i = 0; i < tiles.length; i++) if (tiles[i].getAttribute('data-id') === id) return tiles[i];
      return null;
    };
    var hienO = function (o) {
      if (grid.scrollWidth <= grid.clientWidth + 1) return;
      grid.scrollTo({ left: o.offsetLeft - (grid.clientWidth - o.offsetWidth) / 2, behavior: 'smooth' });
    };
    var chonO = function (o, focus) {
      if (!o) return;
      veThe(o.getAttribute('data-id'));
      hienO(o);
      if (focus) o.focus({ preventScroll: true });
    };

    var locLai = function () {
      hien = tiles.filter(function (o) {
        var ok = khop(theoId[o.getAttribute('data-id')]);
        o.hidden = !ok;
        return ok;
      });
      nutPham.forEach(function (b) {
        var p = b.getAttribute('data-tk-pham');
        var n = DS.filter(function (x) { return khop(x, true) && (!p || x.t === p); }).length;
        $('i', b).textContent = n;
        b.classList.toggle('is-rong', !n);
      });
      $('[data-tk-rong]', tk).hidden = hien.length > 0;
      if (hien.length && hien.indexOf(tileOf(chon)) < 0) chonO(hien[0], false);
      else demLai();
      if (!hien.length) tiles.forEach(function (o) { o.tabIndex = -1; });
    };
    var nhomNut = function (list, key, attr, boChon) {
      list.forEach(function (b) {
        b.addEventListener('click', function () {
          var v = b.getAttribute(attr);
          loc[key] = boChon && loc[key] === v ? '' : v;
          list.forEach(function (n) { n.setAttribute('aria-pressed', String(n.getAttribute(attr) === loc[key])); });
          locLai();
        });
      });
    };
    nhomNut(nutPham, 'pham', 'data-tk-pham', false);
    nhomNut(nutDao, 'dao', 'data-tk-dao', true);
    nhomNut(nutLoi, 'loi', 'data-tk-loi', true);
    tim.addEventListener('input', function () { loc.tim = boDau(tim.value.trim()); locLai(); });
    tim.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && tim.value) { tim.value = ''; loc.tim = ''; locLai(); }
      else if (e.key === 'Enter' && hien.length) { e.preventDefault(); chonO(tileOf(chon) || hien[0], true); }
    });
    var boLoc = function () {
      loc = { pham: '', dao: '', loi: '', tim: '' };
      tim.value = '';
      nutPham.forEach(function (n) { n.setAttribute('aria-pressed', String(!n.getAttribute('data-tk-pham'))); });
      nutDao.concat(nutLoi).forEach(function (n) { n.setAttribute('aria-pressed', 'false'); });
      locLai();
    };
    $('[data-tk-xoa]', tk).addEventListener('click', boLoc);

    grid.addEventListener('click', function (e) {
      var o = e.target.closest('.tk-o');
      if (!o) return;
      chonO(o, false);
      if (dt.matches) {
        var r = spot.getBoundingClientRect();
        if (r.top > innerHeight * 0.62) spot.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }
    });
    var daTai = {};
    grid.addEventListener('pointerover', function (e) {
      var o = e.target.closest('.tk-o'), id = o && o.getAttribute('data-id');
      if (id && !daTai[id]) { daTai[id] = 1; new Image().src = anhLon(id); }
    });
    /* Mũi tên đi theo vị trí thật trên màn hình: lưới 8 cột trên máy tính, dải cuộn ngang ba hàng trên điện thoại. */
    var ganNhat = function (from, dx, dy) {
      var a = from.getBoundingClientRect(), best = null, bd = Infinity;
      hien.forEach(function (o) {
        if (o === from) return;
        var b = o.getBoundingClientRect();
        var x = b.left - a.left, y = b.top - a.top;
        var tien = dx ? x * dx : y * dy, lech = dx ? Math.abs(y) : Math.abs(x);
        if (tien < 2) return;
        var d = tien + lech * 4;
        if (d < bd) { bd = d; best = o; }
      });
      return best;
    };
    grid.addEventListener('keydown', function (e) {
      var o = e.target.closest('.tk-o');
      if (!o) return;
      var k = e.key, toi = null;
      if (k === 'ArrowRight') toi = ganNhat(o, 1, 0);
      else if (k === 'ArrowLeft') toi = ganNhat(o, -1, 0);
      else if (k === 'ArrowDown') toi = ganNhat(o, 0, 1);
      else if (k === 'ArrowUp') toi = ganNhat(o, 0, -1);
      else if (k === 'Home') toi = hien[0];
      else if (k === 'End') toi = hien[hien.length - 1];
      else return;
      e.preventDefault();
      chonO(toi, true);
    });
    var buoc = function (n) {
      if (!hien.length) return;
      var i = hien.indexOf(tileOf(chon));
      chonO(hien[(i + n + hien.length) % hien.length], false);
    };
    $('[data-tk-lui]', spot).addEventListener('click', function () { buoc(-1); });
    $('[data-tk-toi]', spot).addEventListener('click', function () { buoc(1); });
    sp('du').addEventListener('click', function () {
      var o = tileOf(sp('du').getAttribute('data-id'));
      if (!o) return;
      if (o.hidden) boLoc();
      chonO(o, false);
    });
    veThe(theoId.phi_long_tai_thien ? 'phi_long_tai_thien' : DS[0].id);
  }

  /* ---- Nền hero: chuyển mượt giữa các ảnh gameplay ---- */
  var bgImgs = $$('[data-hero-bg] img');
  if (bgImgs.length > 1) {
    var bgNow = 0;
    var bgLoad = function () { bgImgs.forEach(function (im) { if (im.dataset.src) { im.src = im.dataset.src; delete im.dataset.src; } }); };
    if (document.readyState === 'complete') bgLoad(); else window.addEventListener('load', bgLoad);
    {
      setInterval(function () {
        if (document.hidden) return;
        var nx = (bgNow + 1) % bgImgs.length;
        if (!bgImgs[nx].complete || !bgImgs[nx].naturalWidth) return;
        bgImgs[bgNow].classList.remove('is-active');
        bgImgs[nx].classList.add('is-active');
        bgNow = nx;
      }, 6000);
    }
  }

  /* ---- Nút Tải game nổi (điện thoại) + hiện dần khi cuộn ---- */
  var floating = $('.floating-cta');
  var hero = $('#trang-chu');
  if (floating && hero && 'IntersectionObserver' in window) {
    new IntersectionObserver(function (entries) {
      floating.classList.toggle('is-visible', !entries[0].isIntersecting);
    }, { threshold: 0.1 }).observe(hero);
  }
  var rev = $$('.reveal');
  if ('IntersectionObserver' in window) {
    var seen = new IntersectionObserver(function (entries) {
      entries.forEach(function (e) { if (e.isIntersecting) { e.target.classList.add('is-visible'); seen.unobserve(e.target); } });
    }, { threshold: 0.12 });
    rev.forEach(function (el) { seen.observe(el); });
  } else {
    rev.forEach(function (el) { el.classList.add('is-visible'); });
  }
}());

/* ---- Popup iOS: App Store · Chơi web (kèm hướng dẫn Thêm vào Màn hình chính) ---- */
(function () {
  'use strict';

  var $ = function (sel, root) { return (root || document).querySelector(sel); };
  var $$ = function (sel, root) { return Array.prototype.slice.call((root || document).querySelectorAll(sel)); };
  var modal = $('#ios-modal');
  if (!modal) return;
  var views = $$('[data-ios-view]', modal);
  var opener = null;

  function view(name) {
    views.forEach(function (v) { v.hidden = v.getAttribute('data-ios-view') !== name; });
    var first = $('[data-ios-view="' + name + '"]:not([hidden]) a, [data-ios-view="' + name + '"]:not([hidden]) button', modal);
    if (first) first.focus();
  }
  function open(from) {
    opener = from;
    modal.hidden = false;
    document.body.classList.add('ios-open');
    view('chon');
  }
  function close() {
    modal.hidden = true;
    document.body.classList.remove('ios-open');
    if (opener) opener.focus();
  }

  $$('[data-ios-open]').forEach(function (b) { b.addEventListener('click', function () { open(b); }); });
  modal.addEventListener('click', function (event) {
    var t = event.target;
    if (t === modal || t.closest('[data-ios-close]')) close();
    else if (t.closest('[data-ios-guide]')) view('huongdan');
    else if (t.closest('[data-ios-back]')) view('chon');
  });
  document.addEventListener('keydown', function (event) {
    if (event.key === 'Escape' && !modal.hidden) close();
  });
}());


/* ---- Popup "Lưu ý dành cho người chơi": tick đồng ý rồi mới vào ---- */
(function () {
  'use strict';

  var KHOA = 'pntt-luu-y-nguoi-choi-v1';
  var hop = document.getElementById('luu-y');
  if (!hop) return;
  var tick = document.getElementById('luuy-dong-y');
  var vao = document.getElementById('luuy-vao');

  function daDongY() {
    try { return localStorage.getItem(KHOA) === '1'; } catch (e) { return false; }
  }
  function ghiNho() {
    try { localStorage.setItem(KHOA, '1'); } catch (e) { /* trình duyệt chặn lưu: sẽ hỏi lại lần sau */ }
  }
  function dong() {
    hop.hidden = true;
    document.body.classList.remove('luuy-open');
  }

  if (daDongY()) return;

  hop.hidden = false;
  document.body.classList.add('luuy-open');
  tick.addEventListener('change', function () { vao.disabled = !tick.checked; });
  vao.addEventListener('click', function () {
    if (!tick.checked) return;
    ghiNho();
    dong();
  });
  setTimeout(function () { tick.focus(); }, 0);
}());

(function () {
  'use strict';

  var nut = document.getElementById('tb-nut');
  var hop = document.getElementById('thong-bao');
  if (!nut || !hop) return;

  function mo() {
    hop.hidden = false;
    document.body.classList.add('luuy-open');
    document.getElementById('tb-dong').focus();
  }
  function dong() {
    hop.hidden = true;
    document.body.classList.remove('luuy-open');
    nut.focus();
  }

  nut.addEventListener('click', mo);
  document.getElementById('tb-dong').addEventListener('click', dong);
  hop.addEventListener('click', function (e) { if (e.target === hop) dong(); });
  document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !hop.hidden) dong(); });
}());

/* ---- Phim: bấm thẻ đổi phim, hai tab Giới thiệu / Hướng dẫn ---- */
(function () {
  'use strict';
  var khung = document.querySelector('[data-phim-khung]');
  if (!khung) return;
  var video = khung.querySelector('[data-phim-video]');
  var chu = khung.querySelector('[data-phim-chu]');
  var tabs = Array.prototype.slice.call(khung.querySelectorAll('[data-phim-tab]'));
  var muc = Array.prototype.slice.call(khung.querySelectorAll('.phim-muc'));

  function chonTab(nhom) {
    tabs.forEach(function (t) { t.setAttribute('aria-selected', String(t.getAttribute('data-phim-tab') === nhom)); });
    muc.forEach(function (m) { m.parentNode.hidden = m.getAttribute('data-nhom') !== nhom; });
  }
  tabs.forEach(function (t, i) {
    t.addEventListener('click', function () { chonTab(t.getAttribute('data-phim-tab')); });
    t.addEventListener('keydown', function (e) {
      if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
      var k = tabs[(i + (e.key === 'ArrowRight' ? 1 : tabs.length - 1)) % tabs.length];
      k.focus(); chonTab(k.getAttribute('data-phim-tab'));
    });
  });

  function chonPhim(m) {
    var goc = m.getAttribute('data-phim');
    muc.forEach(function (x) { x.classList.toggle('is-on', x === m); if (x === m) x.setAttribute('aria-current', 'true'); else x.removeAttribute('aria-current'); });
    video.pause();
    video.poster = goc + '.webp';
    video.querySelector('source').src = goc + '.mp4';
    video.load();
    var p = video.play();
    if (p && p.catch) p.catch(function () {});
    var b = m.querySelector('.phim-ten b'), s = m.querySelector('.phim-ten small');
    chu.innerHTML = '';
    var nb = document.createElement('b'); nb.textContent = b ? b.textContent : '';
    chu.appendChild(nb);
    if (s) { var ns = document.createElement('small'); ns.textContent = s.textContent; chu.appendChild(ns); }
    if (window.matchMedia('(max-width:980px)').matches) video.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }
  muc.forEach(function (m) { m.addEventListener('click', function () { chonPhim(m); }); });

  /* Phim đang chiếu hết thì sang phim kế trong cùng tab. */
  video.addEventListener('ended', function () {
    var on = muc.filter(function (m) { return m.classList.contains('is-on'); })[0];
    var cung = muc.filter(function (m) { return !m.parentNode.hidden; });
    var i = cung.indexOf(on);
    if (i >= 0 && i < cung.length - 1) chonPhim(cung[i + 1]);
  });

  chonTab('gt');
}());

/* Code tân thủ: bấm code thì chép vào bộ nhớ tạm, chữ đổi "Đã chép" một lúc. */
(function () {
  document.querySelectorAll('.ma-chep').forEach(function (nut) {
    nut.addEventListener('click', function () {
      var ma = nut.getAttribute('data-ma');
      function xong() {
        nut.textContent = 'Đã chép';
        nut.classList.add('is-chep');
        setTimeout(function () { nut.textContent = ma; nut.classList.remove('is-chep'); }, 1400);
      }
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(ma).then(xong, function () {});
      } else {
        var t = document.createElement('textarea');
        t.value = ma; document.body.appendChild(t); t.select();
        try { document.execCommand('copy'); xong(); } catch (e) {}
        t.remove();
      }
    });
  });
}());

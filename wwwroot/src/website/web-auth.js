(function () {
  'use strict';

  var EMAIL_DOMAIN = 'players.phamnhan.game';
  var supaClient = null;
  var currentUser = null;
  var currentToken = '';
  var activeAuthTab = 'login';
  var activePortalTab = 'profile';
  var cachedProfile = null;

  function getClient() {
    if (supaClient) return supaClient;
    var cfg = window.PNTT_RUNTIME_CONFIG || {};
    var url = cfg.supabaseUrl || window.location.origin;
    var key = cfg.supabaseAnonKey || 'tutien2d-csharp-server-key';
    if (window.supabase && window.supabase.createClient) {
      supaClient = window.supabase.createClient(url, key);
    }
    return supaClient;
  }

  function toEmail(username) {
    var u = String(username || '').trim().toLowerCase();
    return u.indexOf('@') >= 0 ? u : (u + '@' + EMAIL_DOMAIN);
  }

  function displayName(user) {
    if (!user) return '';
    if (user.user_metadata && user.user_metadata.username) return user.user_metadata.username;
    if (user.email) return user.email.split('@')[0];
    return 'Đạo Hữu';
  }

  function esc(s) {
    return String(s || '').replace(/[&<>"]/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c];
    });
  }

  function fmtNum(n) {
    return Number(n || 0).toLocaleString('vi-VN');
  }

  function ensureModal() {
    if (document.getElementById('waBackdrop')) return;
    var html =
      '<div id="waBackdrop" class="wa-backdrop" hidden>' +
      '  <div class="wa-modal" role="dialog" aria-modal="true" aria-labelledby="waTitle">' +
      '    <div class="wa-head">' +
      '      <h3 id="waTitle">Tài Khoản Tu Tiên</h3>' +
      '      <button type="button" class="wa-close" id="waClose" aria-label="Đóng">×</button>' +
      '    </div>' +
      '    <div class="wa-body">' +
      '      <!-- CHƯA ĐĂNG NHẬP -->' +
      '      <div id="waGuestBox">' +
      '        <div class="wa-tabs" id="waAuthTabs">' +
      '          <button type="button" class="wa-tab active" data-tab="login">Đăng nhập</button>' +
      '          <button type="button" class="wa-tab" data-tab="register">Đăng ký mới</button>' +
      '        </div>' +
      '        <form id="waForm">' +
      '          <div class="wa-field"><label for="waUser">Đạo hiệu (Tên tài khoản)</label><input id="waUser" type="text" autocomplete="username" placeholder="Ví dụ: hanlap99" required minlength="3" maxlength="32"></div>' +
      '          <div class="wa-field"><label for="waPass">Mật khẩu</label><input id="waPass" type="password" autocomplete="current-password" placeholder="Tối thiểu 6 ký tự" required minlength="6" maxlength="72"></div>' +
      '          <div class="wa-field" id="waPass2Wrap" hidden><label for="waPass2">Nhập lại mật khẩu</label><input id="waPass2" type="password" autocomplete="new-password" placeholder="Nhập lại mật khẩu"></div>' +
      '          <div id="waMsg" class="wa-msg"></div>' +
      '          <div class="wa-btn-row"><button type="submit" class="wa-submit" id="waSubmit">Đăng nhập ngay</button></div>' +
      '        </form>' +
      '      </div>' +
      '      <!-- ĐÃ ĐĂNG NHẬP: QUẢN LÝ TÀI KHOẢN -->' +
      '      <div id="waPortalBox" hidden>' +
      '        <div class="wa-tabs" id="waPortalTabs">' +
      '          <button type="button" class="wa-tab active" data-ptab="profile">Hồ Sơ Nhân Vật</button>' +
      '          <button type="button" class="wa-tab" data-ptab="giftcode">Nhập Giftcode</button>' +
      '          <button type="button" class="wa-tab" data-ptab="password">Đổi Mật Khẩu</button>' +
      '        </div>' +
      '        <!-- Tab 1: Hồ Sơ -->' +
      '        <div id="waTabProfile">' +
      '          <div id="waProfileContent">Đang tải hồ sơ đạo hữu…</div>' +
      '          <div class="wa-btn-row">' +
      '            <a href="/?choi" class="wa-btn-jade">Vào Game Ngay ▶</a>' +
      '            <button type="button" class="wa-btn-out" id="waLogoutBtn">Đăng xuất</button>' +
      '          </div>' +
      '        </div>' +
      '        <!-- Tab 2: Giftcode -->' +
      '        <div id="waTabGiftcode" hidden>' +
      '          <p class="wa-code-hint">Nhập mã Giftcode để cộng thẳng Linh Thạch, Đạo Hạnh &amp; vật phẩm vào nhân vật của bạn:</p>' +
      '          <div class="wa-code-chips">' +
      '            <button type="button" class="wa-code-chip" data-fill-code="TUTIENBEAR">TUTIENBEAR</button>' +
      '            <button type="button" class="wa-code-chip" data-fill-code="TANTHU">TANTHU</button>' +
      '            <button type="button" class="wa-code-chip" data-fill-code="TUTIEN2D">TUTIEN2D</button>' +
      '            <button type="button" class="wa-code-chip" data-fill-code="NGOAITRANG">NGOAITRANG</button>' +
      '            <button type="button" class="wa-code-chip" data-fill-code="YTBTUTIEN">YTBTUTIEN</button>' +
      '          </div>' +
      '          <form id="waGiftForm">' +
      '            <div class="wa-field"><label for="waGiftInput">Mã Giftcode</label><input id="waGiftInput" type="text" placeholder="Nhập mã (VD: TUTIENBEAR)" required maxlength="40"></div>' +
      '            <div id="waGiftMsg" class="wa-msg"></div>' +
      '            <div class="wa-btn-row"><button type="submit" class="wa-btn-gold" id="waGiftSubmit">Nhận Quà Ngay</button></div>' +
      '          </form>' +
      '        </div>' +
      '        <!-- Tab 3: Đổi mật khẩu -->' +
      '        <div id="waTabPassword" hidden>' +
      '          <form id="waPassForm">' +
      '            <div class="wa-field"><label for="waOldPass">Mật khẩu hiện tại</label><input id="waOldPass" type="password" required minlength="1" maxlength="72"></div>' +
      '            <div class="wa-field"><label for="waNewPass">Mật khẩu mới</label><input id="waNewPass" type="password" required minlength="6" maxlength="72" placeholder="Tối thiểu 6 ký tự"></div>' +
      '            <div class="wa-field"><label for="waNewPass2">Xác nhận mật khẩu mới</label><input id="waNewPass2" type="password" required minlength="6" maxlength="72"></div>' +
      '            <div id="waPassMsg" class="wa-msg"></div>' +
      '            <div class="wa-btn-row"><button type="submit" class="wa-submit" id="waPassSubmit">Cập Nhật Mật Khẩu</button></div>' +
      '          </form>' +
      '        </div>' +
      '      </div>' +
      '    </div>' +
      '  </div>' +
      '</div>';

    document.body.insertAdjacentHTML('beforeend', html);

    var bd = document.getElementById('waBackdrop');
    document.getElementById('waClose').onclick = closeModal;
    bd.addEventListener('click', function (ev) { if (ev.target === bd) closeModal(); });
    document.addEventListener('keydown', function (ev) { if (ev.key === 'Escape' && !bd.hidden) closeModal(); });

    document.querySelectorAll('#waAuthTabs .wa-tab').forEach(function (btn) {
      btn.onclick = function () { setAuthTab(btn.getAttribute('data-tab')); };
    });
    document.querySelectorAll('#waPortalTabs .wa-tab').forEach(function (btn) {
      btn.onclick = function () { setPortalTab(btn.getAttribute('data-ptab')); };
    });
    document.querySelectorAll('[data-fill-code]').forEach(function (btn) {
      btn.onclick = function () {
        var inp = document.getElementById('waGiftInput');
        if (inp) { inp.value = btn.getAttribute('data-fill-code'); inp.focus(); }
      };
    });

    document.getElementById('waForm').onsubmit = handleAuthSubmit;
    document.getElementById('waLogoutBtn').onclick = handleLogout;
    document.getElementById('waGiftForm').onsubmit = handleGiftSubmit;
    document.getElementById('waPassForm').onsubmit = handlePassSubmit;
  }

  function setMsg(id, text, isErr) {
    var el = document.getElementById(id);
    if (!el) return;
    el.textContent = text || '';
    el.className = 'wa-msg' + (text ? (isErr ? ' err' : ' ok') : '');
  }

  function setAuthTab(tab) {
    activeAuthTab = tab === 'register' ? 'register' : 'login';
    document.querySelectorAll('#waAuthTabs .wa-tab').forEach(function (b) {
      b.classList.toggle('active', b.getAttribute('data-tab') === activeAuthTab);
    });
    var p2 = document.getElementById('waPass2Wrap');
    var sub = document.getElementById('waSubmit');
    if (p2) p2.hidden = activeAuthTab !== 'register';
    if (sub) sub.textContent = activeAuthTab === 'register' ? 'Tạo tài khoản & Vào game' : 'Đăng nhập ngay';
    setMsg('waMsg', '', false);
  }

  function setPortalTab(tab) {
    activePortalTab = tab || 'profile';
    document.querySelectorAll('#waPortalTabs .wa-tab').forEach(function (b) {
      b.classList.toggle('active', b.getAttribute('data-ptab') === activePortalTab);
    });
    document.getElementById('waTabProfile').hidden = activePortalTab !== 'profile';
    document.getElementById('waTabGiftcode').hidden = activePortalTab !== 'giftcode';
    document.getElementById('waTabPassword').hidden = activePortalTab !== 'password';
    if (activePortalTab === 'profile') loadAccountProfile();
  }

  async function loadAccountProfile() {
    var box = document.getElementById('waProfileContent');
    if (!box) return;
    if (!currentToken) {
      box.innerHTML = '<div class="wa-empty-char">Không tìm thấy phiên đăng nhập. Vui lòng đăng nhập lại.</div>';
      return;
    }
    box.innerHTML = '<div class="wa-empty-char">Đang tải hồ sơ tu luyện…</div>';
    try {
      var r = await fetch('/api/account/profile', {
        headers: { 'Authorization': 'Bearer ' + currentToken }
      });
      var d = await r.json();
      if (!r.ok || !d.ok) {
        box.innerHTML = '<div class="wa-empty-char">' + esc(d.error || 'Không tải được hồ sơ.') + '</div>';
        return;
      }
      cachedProfile = d;
      renderProfile(d);
    } catch (e) {
      box.innerHTML = '<div class="wa-empty-char">Lỗi kết nối máy chủ khi tải hồ sơ.</div>';
    }
  }

  function renderProfile(d) {
    var box = document.getElementById('waProfileContent');
    if (!box) return;
    var acc = d.account || {};
    var ch = d.character;
    var roleText = acc.role >= 2 ? 'Quản Trị Viên' : (acc.role === 1 ? 'Cộng Tác Viên' : 'Đạo Hữu');

    if (!ch) {
      box.innerHTML =
        '<div class="wa-acc-banner">' +
        '  <div><b>' + esc(acc.username || displayName(currentUser)) + '</b><small>UID #' + esc(acc.uid) + ' · ' + roleText + '</small></div>' +
        '  <span class="wa-pill-state off">Chưa tạo nhân vật</span>' +
        '</div>' +
        '<div class="wa-empty-char">Tài khoản chưa tạo nhân vật trong thế giới Tu Tiên.<br>Bấm <strong>Vào Game Ngay ▶</strong> bên dưới để khởi tạo tu sĩ!</div>';
      return;
    }

    var pct = ch.expMax > 0 ? Math.min(100, Math.round((ch.exp / ch.expMax) * 100)) : 100;
    box.innerHTML =
      '<div class="wa-acc-banner">' +
      '  <div><b>' + esc(ch.name) + '</b><small>Tài khoản: ' + esc(acc.username) + ' · ' + esc(ch.realmName) + ' · ' + roleText + '</small></div>' +
      '  <span class="wa-pill-state ' + (ch.online ? 'on' : 'off') + '">' + (ch.online ? '● Đang Online' : 'Ngoại tuyến') + '</span>' +
      '</div>' +
      '<div class="wa-exp-wrap">' +
      '  <div class="wa-exp-top"><span>Đạo Hạnh (' + esc(ch.realmName) + ')</span><span>' + fmtNum(ch.exp) + ' / ' + fmtNum(ch.expMax) + ' (' + pct + '%)</span></div>' +
      '  <div class="wa-exp-bar"><div class="wa-exp-fill" style="width:' + pct + '%"></div></div>' +
      '</div>' +
      '<div class="wa-stats-grid">' +
      '  <div class="wa-stat-box"><span>Linh Thạch</span><strong>💎 ' + fmtNum(ch.stones) + '</strong></div>' +
      '  <div class="wa-stat-box"><span>Khí Huyết / Linh Lực</span><strong>' + fmtNum(ch.hpMax) + ' / ' + fmtNum(ch.mpMax) + '</strong></div>' +
      '  <div class="wa-stat-box"><span>Thần Thức / Giáp</span><strong>' + fmtNum(ch.spMax) + ' / ' + fmtNum(ch.bpMax) + '</strong></div>' +
      '  <div class="wa-stat-box"><span>Vị Trí Hiện Tại</span><strong>' + esc(ch.mapName) + '</strong></div>' +
      '  <div class="wa-stat-box"><span>Nhiệm Vụ Chính</span><strong>Giai đoạn ' + (ch.stage || 0) + '</strong></div>' +
      '  <div class="wa-stat-box"><span>Hành Trang · Hạ Quái</span><strong>' + ch.bagUsed + '/' + ch.bagCap + ' ô · ' + fmtNum(ch.kills) + '</strong></div>' +
      '</div>';
  }

  function renderModalState() {
    var guestBox = document.getElementById('waGuestBox');
    var portalBox = document.getElementById('waPortalBox');
    var title = document.getElementById('waTitle');
    if (currentUser) {
      guestBox.hidden = true;
      portalBox.hidden = false;
      title.textContent = 'Quản Lý Tài Khoản · ' + displayName(currentUser);
      setPortalTab(activePortalTab);
    } else {
      guestBox.hidden = false;
      portalBox.hidden = true;
      title.textContent = 'Tài Khoản Tu Tiên Origin';
      setAuthTab(activeAuthTab);
    }
  }

  function openModal(tab) {
    ensureModal();
    if (currentUser) {
      activePortalTab = (tab === 'giftcode' || tab === 'password') ? tab : 'profile';
    } else if (tab === 'login' || tab === 'register') {
      activeAuthTab = tab;
    }
    renderModalState();
    document.getElementById('waBackdrop').hidden = false;
    if (!currentUser) {
      setTimeout(function () {
        var inp = document.getElementById('waUser');
        if (inp) inp.focus();
      }, 40);
    }
  }

  function closeModal() {
    var el = document.getElementById('waBackdrop');
    if (el) el.hidden = true;
  }

  function updateButtons() {
    var navBtn = document.getElementById('waNavAccount');
    var heroRegBtn = document.getElementById('waHeroAuth');
    if (currentUser) {
      var name = displayName(currentUser);
      if (navBtn) {
        navBtn.textContent = '✦ ' + name + ' (Quản lý)';
        navBtn.classList.add('logged');
      }
      if (heroRegBtn) {
        heroRegBtn.textContent = 'Quản lý tài khoản (' + name + ')';
      }
    } else {
      if (navBtn) {
        navBtn.textContent = 'Đăng ký / Đăng nhập';
        navBtn.classList.remove('logged');
      }
      if (heroRegBtn) {
        heroRegBtn.textContent = 'Đăng ký tài khoản';
      }
    }
  }

  async function handleAuthSubmit(ev) {
    ev.preventDefault();
    setMsg('waMsg', '', false);
    var client = getClient();
    if (!client) {
      setMsg('waMsg', 'Không tải được thư viện đăng nhập. Vui lòng tải lại trang.', true);
      return;
    }

    var username = document.getElementById('waUser').value.trim();
    var password = document.getElementById('waPass').value;
    var pass2 = document.getElementById('waPass2').value;

    if (username.length < 3) { setMsg('waMsg', 'Tên tài khoản cần tối thiểu 3 ký tự.', true); return; }
    if (password.length < 6) { setMsg('waMsg', 'Mật khẩu cần tối thiểu 6 ký tự.', true); return; }
    if (activeAuthTab === 'register' && password !== pass2) { setMsg('waMsg', 'Mật khẩu nhập lại không khớp.', true); return; }

    var btn = document.getElementById('waSubmit');
    btn.disabled = true;
    try {
      var res = activeAuthTab === 'register'
        ? await client.auth.signUp({ email: toEmail(username), password: password, options: { data: { username: username } } })
        : await client.auth.signInWithPassword({ email: toEmail(username), password: password });

      if (res.error) {
        setMsg('waMsg', res.error.message || 'Thao tác thất bại, vui lòng thử lại.', true);
        return;
      }

      // Xóa cache nhân vật/nhiệm vụ cũ của trình duyệt để không trộn dữ liệu giữa các tài khoản
      try {
        localStorage.removeItem('pntt_progress_v1');
        localStorage.removeItem('pntt_character_v1');
        localStorage.removeItem('pntt_local_owner');
      } catch (e) { }
      currentUser = (res.data && res.data.user) || null;
      currentToken = (res.data && res.data.session && res.data.session.access_token) || '';
      activePortalTab = 'profile';
      updateButtons();
      renderModalState();
    } catch (e) {
      setMsg('waMsg', 'Lỗi kết nối máy chủ: ' + (e && e.message ? e.message : e), true);
    } finally {
      btn.disabled = false;
    }
  }

  async function handleGiftSubmit(ev) {
    ev.preventDefault();
    setMsg('waGiftMsg', '', false);
    var inp = document.getElementById('waGiftInput');
    var btn = document.getElementById('waGiftSubmit');
    var code = (inp && inp.value || '').trim();
    if (!code) return;
    btn.disabled = true;
    try {
      var r = await fetch('/api/account/giftcode', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + currentToken },
        body: JSON.stringify({ code: code })
      });
      var d = await r.json();
      if (!r.ok || !d.ok) {
        setMsg('waGiftMsg', d.error || 'Không nhận được Giftcode.', true);
      } else {
        setMsg('waGiftMsg', '✓ ' + (d.message || 'Nhận quà thành công!'), false);
        inp.value = '';
        cachedProfile = null;
      }
    } catch (e) {
      setMsg('waGiftMsg', 'Lỗi kết nối máy chủ.', true);
    } finally {
      btn.disabled = false;
    }
  }

  async function handlePassSubmit(ev) {
    ev.preventDefault();
    setMsg('waPassMsg', '', false);
    var oldP = document.getElementById('waOldPass').value;
    var newP = document.getElementById('waNewPass').value;
    var newP2 = document.getElementById('waNewPass2').value;
    if (newP.length < 6) { setMsg('waPassMsg', 'Mật khẩu mới cần tối thiểu 6 ký tự.', true); return; }
    if (newP !== newP2) { setMsg('waPassMsg', 'Mật khẩu xác nhận không khớp.', true); return; }

    var btn = document.getElementById('waPassSubmit');
    btn.disabled = true;
    try {
      var r = await fetch('/api/account/change-password', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'Authorization': 'Bearer ' + currentToken },
        body: JSON.stringify({ oldPassword: oldP, newPassword: newP })
      });
      var d = await r.json();
      if (!r.ok || !d.ok) {
        setMsg('waPassMsg', d.error || 'Đổi mật khẩu thất bại.', true);
      } else {
        setMsg('waPassMsg', '✓ ' + (d.message || 'Đổi mật khẩu thành công!'), false);
        document.getElementById('waPassForm').reset();
      }
    } catch (e) {
      setMsg('waPassMsg', 'Lỗi kết nối máy chủ.', true);
    } finally {
      btn.disabled = false;
    }
  }

  async function handleLogout() {
    var client = getClient();
    if (client) {
      try { await client.auth.signOut(); } catch (e) { }
    }
    try {
      localStorage.removeItem('pntt_session_v1');
      localStorage.removeItem('pntt_progress_v1');
      localStorage.removeItem('pntt_character_v1');
      localStorage.removeItem('pntt_local_owner');
    } catch (e) { }
    currentUser = null;
    currentToken = '';
    cachedProfile = null;
    updateButtons();
    renderModalState();
  }

  async function loadServerStatus() {
    var el = document.getElementById('waServerStatus');
    if (!el) return;
    try {
      var r = await fetch('/api/server/status');
      var d = await r.json();
      if (d && d.ok) {
        el.innerHTML = '<i></i> ' + esc(d.server) + ' · Đang mở · ' + (d.online || 0) + ' đạo hữu online';
        el.hidden = false;
      }
    } catch (e) { }
  }

  async function init() {
    var navBtn = document.getElementById('waNavAccount');
    var heroRegBtn = document.getElementById('waHeroAuth');
    if (navBtn) navBtn.onclick = function () { openModal(currentUser ? 'profile' : 'login'); };
    if (heroRegBtn) heroRegBtn.onclick = function () { openModal(currentUser ? 'profile' : 'register'); };

    document.querySelectorAll('[data-open-account]').forEach(function (el) {
      el.addEventListener('click', function (ev) {
        ev.preventDefault();
        openModal(el.getAttribute('data-open-account') || 'profile');
      });
    });

    loadServerStatus();

    var client = getClient();
    if (client) {
      try {
        var s = await client.auth.getSession();
        if (s && s.data && s.data.session && s.data.session.user) {
          currentUser = s.data.session.user;
          currentToken = s.data.session.access_token || '';
          updateButtons();
        }
      } catch (e) { }
    }
  }

  window.PNTT_WebAuth = { openModal: openModal };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', init);
  } else {
    init();
  }
})();

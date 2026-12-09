(function () {
  "use strict";

  // 1) Tối ưu đồng bộ cho Android APK (chạy TRƯỚC game.js để áp dụng ngay từ khung hình đầu tiên, không làm nóng/nổ máy yếu)
  try {
    var ua = (navigator && navigator.userAgent) || "";
    if (/TuTienOriginAPK/i.test(ua) && !window.localStorage.getItem("tto_apk_opt_v3")) {
      window.localStorage.setItem("pntt_gfx_quality", "sieu_lo");
      window.localStorage.setItem("pntt_weather", "off");
      window.localStorage.setItem("pntt_fps_khoa", "30");
      window.localStorage.setItem("tto_apk_opt_v3", "1");
    }
  } catch (_) {}

  // 2) Chống zoom nhầm trên iOS Safari / Mobile (chặn pinch gesture & double-tap zoom nhưng KHÔNG chặn 2 ngón đánh + di chuyển)
  (function lockMobileZoom() {
    var preventGesture = function (ev) {
      if (ev && ev.cancelable) ev.preventDefault();
    };
    document.addEventListener("gesturestart", preventGesture, { passive: false });
    document.addEventListener("gesturechange", preventGesture, { passive: false });
    document.addEventListener("gestureend", preventGesture, { passive: false });

    var lastTapTime = 0;
    var lastTapX = 0;
    var lastTapY = 0;
    document.addEventListener("touchend", function (ev) {
      if (!ev || ev.touches.length > 0 || !ev.changedTouches || ev.changedTouches.length !== 1) return;
      var t = ev.target;
      if (t && (t.tagName === "INPUT" || t.tagName === "TEXTAREA" || t.tagName === "SELECT" || t.isContentEditable)) return;
      if (t && t.closest && t.closest("#joystick, #dpad, #btn-attack, #btn-sprint, .skill-btn, .hotbar, .phu-bar, .scroll-panel, .modal")) return;
      var now = Date.now();
      var touch = ev.changedTouches[0];
      var dx = touch.clientX - lastTapX;
      var dy = touch.clientY - lastTapY;
      if (now - lastTapTime < 300 && (dx * dx + dy * dy) < 900) {
        if (ev.cancelable) ev.preventDefault();
      }
      lastTapTime = now;
      lastTapX = touch.clientX;
      lastTapY = touch.clientY;
    }, { passive: false });

    function snapViewport() {
      var ae = document.activeElement;
      if (ae && (ae.tagName === "INPUT" || ae.tagName === "TEXTAREA" || ae.tagName === "SELECT" || ae.isContentEditable)) return;
      if (window.scrollX || window.scrollY) window.scrollTo(0, 0);
    }
    if (window.visualViewport) {
      window.visualViewport.addEventListener("resize", snapViewport, { passive: true });
    }
    window.addEventListener("orientationchange", function () { setTimeout(snapViewport, 160); }, { passive: true });

    // Theo dõi thay đổi Windows DPI (kéo cửa sổ PC giữa 2 màn hình hoặc đổi scale) -> kích hoạt resize canvas sạch
    function watchDpr() {
      if (typeof window.matchMedia !== "function") return;
      var mq = window.matchMedia("(resolution: " + window.devicePixelRatio + "dppx)");
      var onChange = function () {
        window.dispatchEvent(new Event("resize"));
        watchDpr();
      };
      if (mq.addEventListener) mq.addEventListener("change", onChange, { once: true });
      else if (mq.addListener) mq.addListener(onChange);
    }
    watchDpr();
  })();

  var PHRASES = [
    "Chào đạo hữu!",
    "Lập tổ đội đi!",
    "Có Boss kìa!",
    "Cứu với!",
    "Cảm ơn đạo hữu!",
    "Đi săn quái chung!",
    "Tỉ thí không?"
  ];

  var lastSentAt = 0;
  var dcTimer = null;
  var overlayEl = null;
  var msgEl = null;
  var kickedMsg = null;

  function ensureDisconnectOverlay() {
    if (overlayEl) return overlayEl;
    overlayEl = document.createElement("div");
    overlayEl.id = "tto-maint-overlay";
    overlayEl.className = "tto-maint-hidden";
    overlayEl.setAttribute("role", "alertdialog");
    overlayEl.setAttribute("aria-modal", "true");
    overlayEl.innerHTML =
      '<div class="tto-maint-card">' +
        '<div class="tto-maint-kicker">TU TIÊN ORIGIN · THÔNG BÁO HỆ THỐNG</div>' +
        '<h2 class="tto-maint-title">Máy Chủ Đang Bảo Trì</h2>' +
        '<p id="tto-maint-msg" class="tto-maint-msg">Mất kết nối tới máy chủ. Dữ liệu của đạo hữu đã được lưu an toàn, vui lòng thử lại sau ít phút.</p>' +
        '<div class="tto-maint-actions">' +
          '<button id="tto-maint-retry" type="button" class="tto-maint-btn">Tải lại &amp; Kết nối</button>' +
          '<a href="/trang-chu" class="tto-maint-btn secondary">Về Trang Chủ</a>' +
        '</div>' +
      '</div>';
    document.body.appendChild(overlayEl);
    msgEl = document.getElementById("tto-maint-msg");
    var retry = document.getElementById("tto-maint-retry");
    if (retry) {
      retry.addEventListener("click", function () {
        window.location.reload();
      });
    }
    return overlayEl;
  }

  function showMaintenanceOverlay(reason) {
    var hud = document.getElementById("hud");
    // Chỉ chặn màn hình khi đang ở trong game (hoặc nhận lệnh kick trực tiếp)
    if (!kickedMsg && (!hud || hud.classList.contains("hidden"))) return;
    ensureDisconnectOverlay();
    if (msgEl && reason) msgEl.textContent = reason;
    overlayEl.classList.remove("tto-maint-hidden");
  }

  function hideMaintenanceOverlay() {
    if (dcTimer) {
      clearTimeout(dcTimer);
      dcTimer = null;
    }
    kickedMsg = null;
    if (overlayEl) overlayEl.classList.add("tto-maint-hidden");
  }

  // Tự kiểm tra phiên bản server -> nếu server vừa cập nhật/khởi động lại thì tự tải bản mới (không cần Ctrl+F5)
  function checkServerVersion() {
    if (typeof window.fetch !== "function") return;
    window.fetch("/api/version?t=" + Date.now(), { cache: "no-store" })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (d) {
        if (!d || !d.v) return;
        var cur = String(d.v);
        var prev = null;
        try { prev = window.sessionStorage.getItem("tto_sv_ver"); } catch (_) {}
        if (prev && prev !== cur) {
          try { window.sessionStorage.setItem("tto_sv_ver", cur); } catch (_) {}
          window.location.reload();
          return;
        }
        try { window.sessionStorage.setItem("tto_sv_ver", cur); } catch (_) {}
      })
      .catch(function () {});
  }

  // Theo dõi WebSocket để hiện bảng bảo trì ngay khi server đóng hoặc kick bảo trì
  var OrigWS = window.WebSocket;
  if (typeof OrigWS === "function" && !OrigWS.__ttoMaintPatched) {
    var PatchedWS = function (url, protocols) {
      var ws = protocols !== undefined ? new OrigWS(url, protocols) : new OrigWS(url);
      ws.addEventListener("open", function () {
        hideMaintenanceOverlay();
        checkServerVersion();
      });
      ws.addEventListener("message", function (ev) {
        if (typeof ev.data !== "string" || ev.data.charCodeAt(0) !== 123) return;
        try {
          var pkt = JSON.parse(ev.data);
          if (pkt && pkt.op === "err" && (pkt.code === "kicked" || pkt.code === "maintenance")) {
            kickedMsg = pkt.msg || "Máy chủ đang bảo trì. Vui lòng quay lại sau ít phút!";
            showMaintenanceOverlay(kickedMsg);
          }
        } catch (_) {}
      });
      ws.addEventListener("close", function () {
        if (kickedMsg) {
          showMaintenanceOverlay(kickedMsg);
          return;
        }
        if (dcTimer) clearTimeout(dcTimer);
        dcTimer = setTimeout(function () {
          showMaintenanceOverlay("Máy chủ đang bảo trì hoặc tạm ngắt kết nối. Vui lòng chờ giây lát rồi bấm Tải lại.");
        }, 3500);
      });
      return ws;
    };
    PatchedWS.prototype = OrigWS.prototype;
    PatchedWS.CONNECTING = OrigWS.CONNECTING;
    PatchedWS.OPEN = OrigWS.OPEN;
    PatchedWS.CLOSING = OrigWS.CLOSING;
    PatchedWS.CLOSED = OrigWS.CLOSED;
    PatchedWS.__ttoMaintPatched = true;
    window.WebSocket = PatchedWS;
  }

  function sendMapChat(text) {
    text = String(text || "").trim();
    if (!text) return false;
    var now = Date.now();
    if (now - lastSentAt < 450) return false;
    lastSentAt = now;

    var qMap = document.getElementById("quick-chat-map");
    var qInput = document.getElementById("quick-chat-input");
    var qSend = document.getElementById("quick-chat-send");
    if (qMap && qInput && qSend) {
      qMap.click();
      qInput.value = text;
      qSend.click();
      return true;
    }
    return false;
  }

  function mountQuickPhrases() {
    var quickChat = document.getElementById("quick-chat");
    if (!quickChat || document.getElementById("qmc-phrases")) return;

    var wrap = document.createElement("div");
    wrap.id = "qmc-phrases";
    wrap.setAttribute("aria-label", "Câu chat nhanh Bản Đồ");

    for (var i = 0; i < PHRASES.length; i++) {
      (function (phrase) {
        var btn = document.createElement("button");
        btn.type = "button";
        btn.className = "qmc-chip";
        btn.textContent = phrase;
        btn.addEventListener("click", function (ev) {
          ev.stopPropagation();
          sendMapChat(phrase);
          var qClose = document.getElementById("quick-chat-close");
          if (qClose) qClose.click();
        });
        wrap.appendChild(btn);
      })(PHRASES[i]);
    }

    quickChat.insertBefore(wrap, quickChat.firstChild);
  }

  // Fix Truyền Tống Trận (#tt-btn): chỉ chặn propagation của pointerdown/mousedown để không chạm canvas,
  // TUYỆT ĐỐI KHÔNG gọi preventDefault() để sự kiện click gốc của #tt-btn kích hoạt TruyenTongUI.go() bình thường!
  function stopTtPointerBubble(ev) {
    var btn = ev.target && ev.target.closest && ev.target.closest("#tt-btn");
    if (!btn || btn.disabled) return;
    ev.stopPropagation();
  }
  document.addEventListener("pointerdown", stopTtPointerBubble, false);
  document.addEventListener("mousedown", stopTtPointerBubble, false);

  // Tiện ích: khi đang đứng trên đài Truyền Tống Trận (#tt-btn đang hiện), bấm phím E hoặc nút Tương Tác cũng tự kích hoạt truyền tống luôn!
  function tryTriggerVisibleTruyenTong() {
    var btn = document.getElementById("tt-btn");
    if (!btn || btn.disabled || btn.style.display === "none") return false;
    btn.click();
    return true;
  }
  document.addEventListener("keydown", function (ev) {
    if (ev.repeat || ev.code !== "KeyE") return;
    var el = ev.target;
    if (el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.isContentEditable)) return;
    tryTriggerVisibleTruyenTong();
  }, false);
  document.addEventListener("click", function (ev) {
    var atk = ev.target && ev.target.closest && ev.target.closest("#btn-attack");
    if (!atk) return;
    var label = atk.querySelector(".skill-name");
    if (label && /tương tác/i.test(label.textContent || "")) {
      tryTriggerVisibleTruyenTong();
    }
  }, false);

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", mountQuickPhrases);
  } else {
    mountQuickPhrases();
  }
})();

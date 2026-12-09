(function () {
  'use strict';

  function esc(s) {
    return String(s || '').replace(/[&<>"]/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c];
    });
  }

  function applySiteConfig(w) {
    if (!w) return;
    var brand = w.brandName || 'Tu Tiên Origin';
    var tagline = w.brandTagline || 'ONLINE MMORPG PIXEL';

    if (document.title && /Tu Tiên/i.test(document.title)) {
      document.title = document.title.replace(/Tu Tiên[^|]*/i, brand + ' ');
    }

    var brandB = document.querySelector('.brand span b');
    if (brandB) brandB.textContent = brand;
    var brandSmall = document.querySelector('.brand span small');
    if (brandSmall) brandSmall.textContent = tagline;

    var authTitle = document.getElementById('auth-title');
    if (authTitle) authTitle.textContent = brand;
    var loadTitle = document.querySelector('#loading h1');
    if (loadTitle) loadTitle.textContent = brand;

    var noticeP = document.querySelector('.bao-dau p');
    if (noticeP && w.noticeBanner) noticeP.textContent = w.noticeBanner;

    if (w.communityGroupUrl) {
      document.querySelectorAll('a.social-nhom').forEach(function (a) {
        a.href = w.communityGroupUrl;
      });
    }
    if (w.fanpageUrl) {
      document.querySelectorAll('a.social-fb').forEach(function (a) {
        a.href = w.fanpageUrl;
      });
    }
    if (w.discordUrl) {
      document.querySelectorAll('a.social-dc').forEach(function (a) {
        a.href = w.discordUrl;
      });
    }

    if (Array.isArray(w.zaloBoxes) && w.zaloBoxes.length > 0) {
      var heroZalo = document.querySelector('.zalo-row-links');
      if (heroZalo) {
        heroZalo.innerHTML = w.zaloBoxes.map(function (b) {
          return '<a href="' + esc(b.url) + '" target="_blank" rel="noopener noreferrer">' + esc(b.name) + ' <b aria-hidden="true">↗</b></a>';
        }).join('');
      }
      var codeZalo = document.querySelector('.zalo-grid');
      if (codeZalo) {
        codeZalo.innerHTML = w.zaloBoxes.map(function (b) {
          return '<a class="btn primary zalo-btn" href="' + esc(b.url) + '" target="_blank" rel="noopener noreferrer">' + esc(b.name) + ' ↗</a>';
        }).join('');
      }
      var authZalo = document.querySelector('.auth-zalo-ds');
      if (authZalo) {
        authZalo.innerHTML = w.zaloBoxes.map(function (b) {
          return '<a href="' + esc(b.url) + '" target="_blank" rel="noopener noreferrer">' + esc(b.name) + '</a>';
        }).join('');
      }
    }
  }

  fetch('/api/site-config', { cache: 'no-store' })
    .then(function (r) { return r.json(); })
    .then(function (d) { if (d && d.ok && d.website) applySiteConfig(d.website); })
    .catch(function () { });
})();

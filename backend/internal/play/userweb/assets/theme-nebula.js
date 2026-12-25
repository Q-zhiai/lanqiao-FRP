/* 岚桥 · 粉蓝云朵主题动态层（动态背景 / 新 Logo 注入 / 图片轮换 / 视差）
   只增强外观，不改任何业务逻辑；支持 prefers-reduced-motion。 */
(function () {
  'use strict';
  var LOGO = '<svg viewBox="0 0 120 120" aria-hidden="true"><defs><linearGradient id="nfLg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#FFD4E4"/><stop offset=".55" stop-color="#FFEEF5"/><stop offset="1" stop-color="#C9E6FF"/></linearGradient></defs><circle cx="60" cy="60" r="54" fill="url(#nfLg)" stroke="#fff" stroke-width="6"/><circle cx="60" cy="60" r="53" fill="none" stroke="#F7D3E3" stroke-width="1.5"/><g fill="#fff" stroke="#7FB8E5" stroke-width="2.4" stroke-linejoin="round"><path d="M37 42 C32 24 38 14 45 18 C52 22 52 34 49 44Z"/><path d="M71 44 C68 34 68 22 75 18 C82 14 88 24 83 42Z"/></g><path d="M39.5 40 C36.5 27 41 21 44.5 24 C47.5 27 47.5 34 46.5 41Z" fill="#FFB8D0"/><path d="M73.5 41 C72.5 34 72.5 27 75.5 24 C79 21 83.5 27 80.5 40Z" fill="#FFB8D0"/><path d="M22 87 C36 65 84 65 98 87 L98 93 C84 73 36 73 22 93Z" fill="#8AC5EE" stroke="#4A8DCB" stroke-width="2.2"/><path d="M34 76 C21 76 21 62 32 60 C30 47 46 43 52 54 C60 43 77 49 75 62 C89 62 87 78 74 78Z" fill="#fff" stroke="#7FB8E5" stroke-width="2.6" stroke-linejoin="round"/><circle cx="47" cy="67" r="2.2" fill="#4A3B55"/><circle cx="61" cy="66.5" r="2.2" fill="#4A3B55"/><ellipse cx="40.5" cy="72" rx="3.2" ry="1.9" fill="#FFAFC9"/><ellipse cx="67.5" cy="71.5" rx="3.2" ry="1.9" fill="#FFAFC9"/><path d="M51 71.2 Q54 74 57 71.2" fill="none" stroke="#4A3B55" stroke-width="1.6" stroke-linecap="round"/><path d="M91 24 L94 31 L101 34 L94 37 L91 44 L88 37 L81 34 L88 31Z" fill="#F7C97A" stroke="#fff" stroke-width="2" stroke-linejoin="round"/></svg>';
  var PHOTOS = ['/assets/anime-chibi2.jpg', '/assets/anime-chibi.jpg', '/assets/anime-hero.jpg', '/assets/anime-room.jpg'];
  var reduce = false;
  var studioUser = null, studioLoaded = false;
  var STUDIO_API = 'https://frp.fmjj.top/api/studio/public/user';
  function studioVal(path, def) { var v = studioUser; var ks = path.split('.'); for (var i = 0; i < ks.length; i++) { if (v == null) return def; v = v[ks[i]]; } return v == null || v === '' ? def : v; }
  function studioCaptions() { var raw = studioVal('sidebar.captions', ''); if (!raw) return null; var arr = String(raw).split(/[,，]/).map(function (x) { return x.trim(); }).filter(Boolean); return arr.length >= 2 ? arr : null; }
  function loadStudio() {
    if (studioLoaded || typeof fetch !== 'function') return; studioLoaded = true;
    fetch(STUDIO_API, { cache: 'no-store', credentials: 'omit' }).then(function (r) { return r.ok ? r.json() : null; }).then(function (c) { if (c && typeof c === 'object') { studioUser = c; applyStudioUser(); } }).catch(function () { });
  }
  function applyStudioUser() {
    if (!studioUser) return;
    var title = studioVal('brand.title', ''), sub = studioVal('brand.subtitle', '');
    var topName = document.querySelector('.c-top .brand .bname strong'); if (topName && title) topName.textContent = title;
    if (sub) { var ts = document.querySelector('.c-top .brand .bname small'); if (ts) ts.textContent = sub; }
    if (sub) { var ls = document.querySelector('#landing .brand .bname small'); if (ls) ls.textContent = sub; }
    var h2 = document.querySelector('.ov-banner h2');
    if (h2) { var cur = h2.textContent || ''; var m = cur.match(/[，,](.*)$/); var namePart = m ? m[0] : ''; var g = studioVal('hero.greeting', ''); if (g) h2.textContent = g + namePart; }
    var hp = document.querySelector('.ov-banner p'); var hs = studioVal('hero.subtitle', ''); if (hp && hs) hp.textContent = hs;
    var img = document.querySelector('.ov-banner img'); var hi = studioVal('hero.image', ''); if (img && hi) img.src = hi.indexOf('http') === 0 ? hi : 'https://frp.fmjj.top' + hi;
    var tag = document.querySelector('.nf-ss-tag'); var st = studioVal('sidebar.stickyTag', ''); if (tag && st) tag.textContent = st;
    var note = document.querySelector('.nf-mb-note'); var mn = studioVal('music.note', ''); if (note && mn) note.textContent = mn;
    var say = document.querySelector('.nf-mb-say'); var mb = studioVal('music.bubble', ''); if (say && mb) say.textContent = '☁ ' + mb;
    var root = document.documentElement;
    if (studioVal('decor.collageEnabled', true) === false) root.classList.add('nf-no-collage'); else root.classList.remove('nf-no-collage');
    if (studioVal('decor.musicBoxEnabled', true) === false) root.classList.add('nf-no-musicbox'); else root.classList.remove('nf-no-musicbox');
    var a = studioVal('theme.accent', ''), b = studioVal('theme.accent2', '');
    if (a) root.style.setProperty('--pink', a); if (b) root.style.setProperty('--pink-deep', b);
    if (a && b) { var stEl = document.getElementById('nfStudioTheme'); if (!stEl) { stEl = document.createElement('style'); stEl.id = 'nfStudioTheme'; document.head.appendChild(stEl); } stEl.textContent = '.c-nav button.on,.primary-btn{background:linear-gradient(120deg,' + a + ',' + b + ')!important}.nf-mb-box{background:' + a + '!important}.c-nav button.on{box-shadow:0 4px 0 ' + b + ',0 0 0 2px ' + a + '!important}'; }
  }
  try { reduce = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches; } catch (e) { }

  function brandify() {
    var marks = document.querySelectorAll('.brand .mark');
    for (var i = 0; i < marks.length; i++) {
      var m = marks[i];
      if (!m.getAttribute('data-nf-logo')) { m.innerHTML = LOGO; m.setAttribute('data-nf-logo','1'); }
      if (!reduce) m.classList.add('nf-logo-float');
    }
    var subs = document.querySelectorAll('.brand .bname small');
    for (var j = 0; j < subs.length; j++) {
      var s = subs[j], card = s.closest ? s.closest('.c-top') : null;
      if (card) { if (s.textContent.indexOf('手账星球') < 0) s.textContent = '手账星球 · LANQIAO HOME'; }
      else if (s.closest && s.closest('.c-side')) { if (s.textContent.indexOf('手账星球') < 0) s.textContent = '手账星球 · MY DIARY'; }
      else if (s.closest && s.closest('#landing')) { if (s.textContent.indexOf('手账星球') < 0) s.textContent = '手账星球 · LANQIAO HOME'; }
    }
    var pill = document.querySelector('#landing .hero .pill');
    if (pill && pill.textContent.indexOf('翠绿') >= 0) pill.textContent = '☁ 粉蓝云朵 · 一个平台，两种连接';
  }

  /* 动态层跟着当前视图走：未登录时挂到 #landing（登录页也要有云/花瓣/星星/波浪），登录后挂回 #console */
  function fxHost() {
    if (document.body && document.body.classList.contains('on-landing')) return document.getElementById('landing') || document.body;
    return document.getElementById('console') || document.body;
  }
  function buildFx() {
    var host = fxHost();
    if (!host) return;
    var old = document.querySelector('.nebula-fx');
    if (old) {
      if (old.parentNode !== host) {
        try {
          host.insertBefore(old, host.firstChild);
          var mbx = document.querySelector('.nf-musicbox'); // 音乐盒是 fx 的兄弟节点，跟着一起搬家
          if (mbx && mbx.parentNode !== host) host.appendChild(mbx);
        } catch (e) { }
      }
      return;
    }
    var fx = document.createElement('div');
    fx.className = 'nebula-fx'; fx.setAttribute('aria-hidden', 'true');
    var far = document.createElement('div'); far.className = 'far';
    var mid = document.createElement('div'); mid.className = 'mid';
    var near = document.createElement('div'); near.className = 'near';
    // 远处云朵
    var clouds = [[-8, 7, 180, 54, .62, 130, -30], [58, 12, 130, 40, .5, 170, -80], [30, 44, 110, 34, .42, 150, -55], [-14, 62, 200, 58, .55, 190, -110]];
    for (var c = 0; c < clouds.length; c++) {
      var q = clouds[c], cl = document.createElement('i'); cl.className = 'nf-cloud';
      cl.style.cssText = 'left:' + q[0] + 'vw;top:' + q[1] + 'vh;width:' + q[2] + 'px;height:' + q[3] + 'px;opacity:' + q[4] + ';animation-duration:' + q[5] + 's;animation-delay:' + q[6] + 's';
      far.appendChild(cl);
    }
    // 花瓣
    for (var p = 0; p < 14; p++) {
      var pt = document.createElement('i'); pt.className = 'nf-petal';
      var sz = 8 + (p % 5) * 2.4, dur = 15 + (p % 6) * 3.4, delay = -(p * 2.7), left = (p * 7.4 + 3) % 96, op = .35 + (p % 4) * .1;
      pt.style.cssText = 'left:' + left + 'vw;width:' + sz + 'px;height:' + sz + 'px;opacity:' + op + ';animation-duration:' + dur + 's;animation-delay:' + delay + 's';
      mid.appendChild(pt);
    }
    // 泡泡
    for (var b = 0; b < 9; b++) {
      var bb = document.createElement('i'); bb.className = 'nf-bubble';
      var bs = 12 + (b % 4) * 9, bd = 16 + (b % 5) * 4, bdelay = -(b * 3.6);
      bb.style.cssText = 'left:' + ((b * 11.3 + 5) % 92) + 'vw;bottom:-8vh;width:' + bs + 'px;height:' + bs + 'px;animation-duration:' + bd + 's;animation-delay:' + bdelay + 's';
      near.appendChild(bb);
    }
    // 星星爱心
    var stars = ['✦', '✧', '♡', '✦', '✧', '✦', '♡', '✧', '✦', '✧'];
    for (var k = 0; k < stars.length; k++) {
      var st = document.createElement('span'); st.className = 'nf-star' + (k % 3 === 1 ? ' b' : (k % 3 === 2 ? ' p' : ''));
      st.textContent = stars[k];
      st.style.cssText = 'left:' + ((k * 9.7 + 4) % 93) + 'vw;top:' + (6 + (k * 9.3) % 78) + 'vh;font-size:' + (13 + (k % 4) * 5) + 'px;animation-duration:' + (2.6 + (k % 5) * .7) + 's;animation-delay:' + (-(k * .9)) + 's';
      (k % 2 ? near : far).appendChild(st);
    }
    // 底部波浪
    var w1 = document.createElement('div'); w1.className = 'nf-wave w1';
    w1.innerHTML = '<svg viewBox="0 0 2880 150" preserveAspectRatio="none"><path d="M0 80 Q90 40 180 80 T360 80 T540 80 T720 80 T900 80 T1080 80 T1260 80 T1440 80 T1620 80 T1800 80 T1980 80 T2160 80 T2340 80 T2520 80 T2700 80 T2880 80 V150 H0Z" fill="#FFE3EF"/><path d="M0 104 Q100 68 200 104 T400 104 T600 104 T800 104 T1000 104 T1200 104 T1400 104 T1600 104 T1800 104 T2000 104 T2200 104 T2400 104 T2600 104 T2800 104 T2880 104 V150 H0Z" fill="#E3F2FF"/></svg>';
    var w2 = document.createElement('div'); w2.className = 'nf-wave w2';
    w2.innerHTML = w1.innerHTML;
    near.appendChild(w1); near.appendChild(w2);
    fx.appendChild(far); fx.appendChild(mid); fx.appendChild(near);
    // 左下角「兔耳云朵音乐盒」
    var mb = document.createElement('div'); mb.className = 'nf-musicbox'; mb.setAttribute('aria-hidden', 'true');
    mb.innerHTML = '<div class="nf-mb-fly">♪</div><div class="nf-mb-fly f2">♪</div>'
      + '<div class="nf-mb-cloud"><i></i><i></i><i></i><b></b><em></em><s></s></div>'
      + '<span class="nf-mb-ear l"></span><span class="nf-mb-ear r"></span>'
      + '<div class="nf-mb-box"><span class="nf-mb-disc"></span></div>'
      + '<div class="nf-mb-note">今夜も再生 ♪</div><div class="nf-mb-say">☁ <b>做个好梦</b> ♪</div>';
    host.appendChild(mb);
    host.insertBefore(fx, host.firstChild);
    if (!reduce) {
      window.addEventListener('mousemove', function (e) {
        var x = (e.clientX / Math.max(1, window.innerWidth) - .5) * 2;
        var y = (e.clientY / Math.max(1, window.innerHeight) - .5) * 2;
        fx.style.setProperty('--px', x.toFixed(3));
        fx.style.setProperty('--py', y.toFixed(3));
      }, { passive: true });
    }
  }

  var cycleSel = ['.bg-scrap .bs-photo img', '.lz-face img', '.bs-photo img', '.side-portrait img', '.side-mascot img'];
  var touched = 0;
  function cyclers() {
    if (reduce) return;
    for (var s = 0; s < cycleSel.length; s++) {
      var imgs = document.querySelectorAll(cycleSel[s]);
      for (var i = 0; i < imgs.length; i++) {
        var img = imgs[i];
        if (img.getAttribute('data-nf-cyc')) continue;
        img.setAttribute('data-nf-cyc', '1'); touched++;
        img.classList.add('nf-cycle');
        (function (el, seed) {
          var k = seed;
          setInterval(function () {
            try {
              if (!el.parentNode) return;
              el.classList.add('out');
              setTimeout(function () {
                k = (k + 1 + (seed % 2)) % PHOTOS.length;
                el.src = PHOTOS[k];
                setTimeout(function () { el.classList.remove('out'); }, 120);
              }, 420);
            } catch (e) { }
          }, 5200 + (seed % 3) * 700);
        })(img, (touched + i) % PHOTOS.length);
      }
    }
  }

  var stickyData = [['/assets/anime-chibi2.jpg', '今日もかわいい ♡'], ['/assets/anime-chibi.jpg', 'おつかれさま ♡'], ['/assets/anime-hero.jpg', 'がんばって！'], ['/assets/anime-room.jpg', '今日も元気 ♪']];
  function sideSticky() {
    var side = document.querySelector('.c-side');
    if (!side || side.getAttribute('data-nf-ss')) return;
    side.setAttribute('data-nf-ss', '1');
    var box = document.createElement('div'); box.className = 'nf-side-sticky';
    var imgs = ''; for (var i = 0; i < stickyData.length; i++) imgs += '<img src="' + stickyData[i][0] + '" class="' + (i === 0 ? 'on' : '') + '" alt="" loading="lazy">';
    var caps0 = studioCaptions();
    box.innerHTML = '<span class="nf-ss-tag">' + studioVal('sidebar.stickyTag', '今日の一枚') + '</span><span class="nf-ss-star">✦</span><span class="nf-ss-pin">✿</span><div class="nf-ss-card"><div class="nf-ss-art">' + imgs + '</div><div class="nf-ss-cap">' + ((caps0 && caps0[0]) || stickyData[0][1]) + '</div></div>';
    var nav = side.querySelector('.c-nav');
    if (nav && nav.parentNode === side) side.insertBefore(box, nav); else side.insertBefore(box, side.firstChild);
    var pic = box.querySelectorAll('.nf-ss-art img'), cap = box.querySelector('.nf-ss-cap'), k = 0;
    setInterval(function () {
      try {
        if (!document.body.contains(box)) return;
        pic[k].classList.remove('on'); k = (k + 1) % pic.length; pic[k].classList.add('on');
        var caps = studioCaptions(); var capText = caps ? (caps[k % caps.length] || caps[0]) : stickyData[k][1];
        cap.style.opacity = '0'; setTimeout(function () { cap.textContent = capText; cap.style.opacity = '1'; }, 420);
      } catch (e) { }
    }, 4600);
  }
  function boot() { buildFx(); brandify(); sideSticky(); cyclers(); loadStudio(); if (studioUser) applyStudioUser(); }

  var timer = null;
  function schedule() { if (timer) return; timer = setTimeout(function () { timer = null; boot(); }, 120); }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot); else boot();
  try {
    var mo = new MutationObserver(function () { schedule(); });
    mo.observe(document.documentElement, { childList: true, subtree: true });
    // 登录 / 退出只切换 body.on-landing 与 #landing/#console 的 hidden 类，不产生 childList 变化，单独监听这几个节点的 class
    var moCls = new MutationObserver(function () { schedule(); });
    [document.body, document.getElementById('landing'), document.getElementById('console')].forEach(function (el) {
      if (el) moCls.observe(el, { attributes: true, attributeFilter: ['class'] });
    });
  } catch (e) { setInterval(boot, 1800); }
})();

/* 岚桥 · 用户端（play.<域名>）— handbook-v2 手账工作台 × 生产功能
   登录/注册 + 工作台（概览 / FRP 隧道 / 游戏房间 / 摸鱼电台 / 追番 B 站 / 个人资料 / 流量检测）
   设计来源：_archive/lanqiao-dev/direction-previews/handbook-v2.html（已通过设计评审的静态预览） */
(function () {
  'use strict';
  var TOKEN_KEY = 'lq_user_token';
  var state = { token: localStorage.getItem(TOKEN_KEY) || '', user: null, profile: null, tunnels: null, friends: null, room: null, tab: 'overview', configModal: '', trafficTimer: null, bg: 0, sideTpl: 3, music: { playing: false, list: [], cur: null, idx: -1, now: null, q: '', page: 1, hasMore: false, loading: false, isRandom: false, seen: {}, lastRand: '' }, bili: { list: [], mode: 'popular', bvid: '', q: '', page: 1, pages: 1, total: 0, hasMore: false, loading: false } };
  var reduced = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : null;

  function $(id) { return document.getElementById(id); }
  function $$(sel, root) { return Array.prototype.slice.call((root || document).querySelectorAll(sel)); }
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]; }); }
  function fixUrl(u) { u = String(u || ''); if (u.indexOf('//') === 0) u = 'https:' + u; return u.replace(/^http:\/\//, 'https://'); }
  function toast(msg) { var t = $('toast'); if (!t) return; t.textContent = msg; t.classList.add('show'); clearTimeout(window.__tt); window.__tt = setTimeout(function () { t.classList.remove('show'); }, 2300); }
  function bubble(x, y, text) {
    var el = $('bubble'); if (!el) return;
    el.textContent = text;
    el.style.left = Math.max(8, Math.min(x - 60, window.innerWidth - 198)) + 'px';
    el.style.top = Math.max(8, y - 52) + 'px';
    el.classList.add('show');
    clearTimeout(window.__bt); window.__bt = setTimeout(function () { el.classList.remove('show'); }, 2400);
  }
  function authMsg(msg, ok) { var el = $('authMsg'); el.textContent = msg || ''; el.className = 'auth-msg' + (ok ? ' ok' : ''); }
  function fmtBytes(n) { n = Number(n || 0); if (n >= 1073741824) return (n / 1073741824).toFixed(2) + ' GB'; if (n >= 1048576) return (n / 1048576).toFixed(2) + ' MB'; if (n >= 1024) return (n / 1024).toFixed(1) + ' KB'; return n + ' B'; }
  function fmtCount(n) { n = Number(n || 0); if (n >= 10000) return (n / 10000).toFixed(1) + ' 万'; return String(n); }

  function api(path, opts) {
    opts = opts || {};
    var headers = opts.headers || {};
    if (state.token) headers['Authorization'] = 'Bearer ' + state.token;
    if (opts.body && !(opts.body instanceof FormData)) { headers['Content-Type'] = 'application/json'; opts.body = JSON.stringify(opts.body); }
    return fetch(path, { method: opts.method || 'GET', headers: headers, body: opts.body }).then(function (r) {
      return r.text().then(function (t) {
        var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { d = { error: t || ('HTTP ' + r.status) }; }
        if (!r.ok) { var err = new Error((d && (d.error || d.message)) || ('HTTP ' + r.status)); err.status = r.status; throw err; }
        return d || {};
      });
    });
  }

  /* ============ handbook-v2：7 套侧栏模板（1–4 + 5 糖果 / 6 牛皮纸 / 7 夜光星空） ============ */
  var TPL_IDS = [1, 2, 3, 4, 5, 6, 7];
  var TPL_NAMES = { 1: '春日档案', 2: '大立绘', 3: '手账贴纸 · 深化版', 4: '暗夜星河', 5: '糖果手账', 6: '旅行牛皮纸', 7: '夜光星空' };
  var TPL_EMOJI = { 1: ['🌸', '✿', '★'], 2: ['🌸', '✿', '★'], 3: ['🌸', '✿', '★'], 4: ['✦', '🌙', '☆'], 5: ['🍬', '🍭', '🧁'], 6: ['✈️', '📮', '🧭'], 7: ['🌙', '⭐', '💫'] };
  function applyTpl(n) {
    n = parseInt(n, 10); if (isNaN(n) || n < 1 || n > 7) n = 3;
    state.sideTpl = n;
    var side = $('cSide'); if (side) side.setAttribute('data-tpl', String(n));
    TPL_IDS.forEach(function (k) { document.body.classList.remove('tpl-' + k); });
    document.body.classList.add('handbook', 'tpl-' + n);
    var st = $$('#cSide .scrap-sticker'); var em = TPL_EMOJI[n] || TPL_EMOJI[3];
    for (var i = 0; i < st.length && i < 3; i++) st[i].textContent = em[i];
    var num = $('sideTplNum'); if (num) num.textContent = n + '/7';
  }
  function nextTpl() {
    var n = ((state.sideTpl || 3) % 7) + 1;
    localStorage.setItem('lq_side_tpl', String(n));
    applyTpl(n);
    toast('已换模板：' + TPL_NAMES[n] + '（' + n + '/7）');
  }
  $('sideTplBtn').onclick = nextTpl;
  $('topTplBtn').onclick = nextTpl;
  (function () { var saved = parseInt(localStorage.getItem('lq_side_tpl') || '3', 10); applyTpl(saved); })();

  /* ============ 换背景：轮换 anime-* 插画（沿用旧版 20 张与 lq_console_bg） ============ */
  var BGS = ['/assets/anime-room.jpg', '/assets/anime-hero.jpg', '/assets/anime-bg3.jpg', '/assets/anime-bg4.jpg', '/assets/anime-bg5.jpg', '/assets/anime-bg6.jpg', '/assets/anime-bg7.jpg', '/assets/anime-bg8.jpg', '/assets/anime-bg9.jpg', '/assets/anime-bg10.jpg', '/assets/anime-bg11.jpg', '/assets/anime-bg12.jpg', '/assets/anime-bg13.jpg', '/assets/anime-bg14.jpg', '/assets/anime-bg15.jpg', '/assets/anime-bg16.jpg', '/assets/anime-bg17.jpg', '/assets/anime-bg18.jpg', '/assets/anime-bg19.jpg', '/assets/anime-bg20.jpg'];
  function applyBg() {
    var i = parseInt(localStorage.getItem('lq_console_bg') || '0', 10); if (isNaN(i) || i < 0 || i >= BGS.length) i = 0;
    state.bg = i; var c = $('console'); if (c) c.style.setProperty('--bg', 'url("' + BGS[i] + '")');
  }
  $('bgBtn').onclick = function () {
    var next = ((state.bg || 0) + 1) % BGS.length;
    localStorage.setItem('lq_console_bg', String(next)); applyBg();
    toast('已换背景：' + BGS[next].replace('/assets/', '').replace('.jpg', '') + '（' + (next + 1) + '/' + BGS.length + '）');
  };

  /* ============ 轻量装饰：飘瓣 / 樱花星拖尾 / 视差（handbook-v2，尊重 reduced-motion） ============ */
  (function seedPetals() {
    if (reduced && reduced.matches) return;
    var EM = ['🌸', '🍃', '☆'];
    for (var i = 0; i < 8; i++) {
      var sp = document.createElement('span'); sp.className = 'petal'; sp.setAttribute('aria-hidden', 'true'); sp.textContent = EM[i % EM.length];
      sp.style.left = (3 + Math.random() * 92).toFixed(1) + 'vw';
      sp.style.fontSize = (12 + Math.random() * 15).toFixed(1) + 'px';
      sp.style.animationDuration = (13 + Math.random() * 9).toFixed(2) + 's';
      sp.style.animationDelay = (-Math.random() * 16).toFixed(2) + 's';
      document.body.appendChild(sp);
    }
  })();

  (function fairy() {
    var f = document.createElement('div'); f.className = 'cursor-fairy'; f.setAttribute('aria-hidden', 'true');
    f.innerHTML = '<svg viewBox="0 0 24 24"><use href="#i-spark"/></svg>';
    document.body.appendChild(f);
    var fx = window.innerWidth / 2, fy = window.innerHeight / 2, tx = fx, ty = fy, shown = false;
    document.addEventListener('pointermove', function (e) { tx = e.clientX; ty = e.clientY; if (!shown) { shown = true; f.classList.add('show'); } }, { passive: true });
    (function loop() {
      if (!(reduced && reduced.matches) && getComputedStyle(f).display !== 'none') {
        fx += (tx - fx) * 0.22; fy += (ty - fy) * 0.22;
        f.style.transform = 'translate3d(' + (fx - 9).toFixed(1) + 'px,' + (fy - 9).toFixed(1) + 'px,0) rotate(' + ((fx * 0.6) % 360).toFixed(1) + 'deg)';
      }
      requestAnimationFrame(loop);
    })();
  })();

  (function parallax() {
    var landingEl = $('landing'), consoleEl = $('console');
    var followEls = $$('.bs[data-depth]');
    var raf = 0, mx = 0, my = 0;
    function apply() {
      raf = 0;
      if (reduced && reduced.matches) return;
      if (landingEl && !landingEl.classList.contains('hidden')) {
        landingEl.style.setProperty('--mx', (-mx * 20).toFixed(1) + 'px');
        landingEl.style.setProperty('--my', (-my * 13).toFixed(1) + 'px');
      }
      if (consoleEl) {
        consoleEl.style.setProperty('--mx', (mx * 5).toFixed(1) + 'px');
        consoleEl.style.setProperty('--my', (my * 3).toFixed(1) + 'px');
      }
      followEls.forEach(function (el) {
        var d = parseFloat(el.getAttribute('data-depth')) || 3;
        el.style.setProperty('--px', (mx * d).toFixed(1) + 'px');
        el.style.setProperty('--py', (my * d).toFixed(1) + 'px');
      });
    }
    document.addEventListener('mousemove', function (e) {
      if (reduced && reduced.matches) return;
      mx = e.clientX / window.innerWidth - 0.5; my = e.clientY / window.innerHeight - 0.5;
      if (!raf) raf = requestAnimationFrame(apply);
    }, { passive: true });
  })();

  /* ============ landing ============ */
  function hideModal() { $('modal').classList.add('hidden'); }
  function showLanding() {
    $('landing').classList.remove('hidden'); $('console').classList.add('hidden'); hideModal(); stopTraffic();
    document.body.classList.add('on-landing');
    TPL_IDS.forEach(function (k) { document.body.classList.remove('tpl-' + k); });
  }
  function syncNav(t) {
    $$('.c-nav button, .m-nav button').forEach(function (b) { b.classList.toggle('on', b.getAttribute('data-tab') === t); });
  }
  function showConsole() {
    $('landing').classList.add('hidden'); $('console').classList.remove('hidden');
    document.body.classList.remove('on-landing');
    applyTpl(state.sideTpl); applyBg(); syncNav(state.tab); renderMe(); renderTab(state.tab); startTraffic();
    window.scrollTo(0, 0);
  }

  function switchAuth(tab) {
    var isLogin = tab === 'login' || tab === 'codelogin' || tab === 'forgot';
    $('tabLogin').classList.toggle('on', isLogin); $('tabRegister').classList.toggle('on', tab === 'register');
    $('loginForm').classList.toggle('hidden', tab !== 'login'); $('registerForm').classList.toggle('hidden', tab !== 'register');
    var cf = $('codeLoginForm'), ff = $('forgotForm');
    if (cf) cf.classList.toggle('hidden', tab !== 'codelogin');
    if (ff) ff.classList.toggle('hidden', tab !== 'forgot');
    authMsg('');
  }
  $('toLogin').onclick = function () { switchAuth('login'); $('authCard').scrollIntoView({ behavior: 'smooth' }); };
  $('tabLogin').onclick = function () { switchAuth('login'); };
  $('tabRegister').onclick = function () { switchAuth('register'); };

  /* ============ 多种登录：邮箱验证码登录 / 忘记密码 ============ */
  $('toCodeLogin').onclick = function () { switchAuth('codelogin'); };
  $('toForgot').onclick = function () { switchAuth('forgot'); };
  $('backToPwdFromCode').onclick = function () { switchAuth('login'); };
  $('backToPwdFromForgot').onclick = function () { switchAuth('login'); };
  function sendCodeTo(btn, email, endpoint, okText) {
    if (!email) { authMsg('先填邮箱再发验证码'); return; }
    btn.disabled = true; btn.textContent = '发送中…';
    api(endpoint, { method: 'POST', body: { email: email } }).then(function (d) {
      authMsg(d.dev_code ? ('验证码已发送（开发模式：' + d.dev_code + '）') : (okText || '验证码已发送，请查收邮箱（10 分钟内有效）'), true);
      startCountdown(btn);
    }).catch(function (e) { authMsg(e.message || '发送失败'); btn.disabled = false; btn.textContent = '发送验证码'; });
  }
  $('sendLoginCodeBtn').onclick = function () { sendCodeTo(this, $('codeEmail').value.trim(), '/api/auth/send-login-code'); };
  $('sendForgotCodeBtn').onclick = function () { sendCodeTo(this, $('forgotEmail').value.trim(), '/api/auth/forgot-code'); };
  $('codeLoginForm').onsubmit = function (ev) {
    ev.preventDefault();
    var b = $('codeLoginBtn'); b.disabled = true; b.textContent = '登录中…';
    api('/api/auth/login-code', { method: 'POST', body: { email: $('codeEmail').value.trim(), code: $('loginCode').value.trim() } }).then(function (d) {
      state.token = d.token; localStorage.setItem(TOKEN_KEY, d.token);
      b.disabled = false; b.textContent = '验证码登录';
      return bootConsole();
    }).catch(function (e) { authMsg(e.message || '登录失败'); b.disabled = false; b.textContent = '验证码登录'; });
  };
  $('forgotForm').onsubmit = function (ev) {
    ev.preventDefault();
    var p1 = $('forgotPassword').value, p2 = $('forgotPassword2').value;
    if (p1 !== p2) { authMsg('两次输入的新密码不一致'); return; }
    if (p1.length < 8) { authMsg('密码长度需为 8–72 位'); return; }
    var b = $('resetBtn'); b.disabled = true; b.textContent = '重置中…';
    api('/api/auth/reset-password', { method: 'POST', body: { email: $('forgotEmail').value.trim(), code: $('forgotCode').value.trim(), password: p1 } }).then(function (d) {
      state.token = d.token; localStorage.setItem(TOKEN_KEY, d.token);
      b.disabled = false; b.textContent = '重置密码并登录';
      authMsg('密码已重置，已为你自动登录', true);
      return bootConsole();
    }).catch(function (e) { authMsg(e.message || '重置失败'); b.disabled = false; b.textContent = '重置密码并登录'; });
  };

  $('sendCodeBtn').onclick = function () {
    var email = $('regEmail').value.trim();
    if (!email) { authMsg('先填邮箱再发验证码'); return; }
    var b = $('sendCodeBtn'); b.disabled = true; b.textContent = '发送中…';
    api('/api/auth/send-code', { method: 'POST', body: { email: email } }).then(function (d) {
      authMsg(d.dev_code ? ('验证码已发送（开发模式：' + d.dev_code + '）') : '验证码已发送，请查收邮箱', true);
      startCountdown(b);
    }).catch(function (e) { authMsg(e.message || '发送失败'); b.disabled = false; b.textContent = '发送验证码'; });
  };
  function startCountdown(b) { var n = 60; b.textContent = n + 's 后重发'; window.__cd = setInterval(function () { n--; if (n <= 0) { clearInterval(window.__cd); b.disabled = false; b.textContent = '发送验证码'; } else b.textContent = n + 's 后重发'; }, 1000); }

  $('loginForm').onsubmit = function (ev) {
    ev.preventDefault();
    var b = $('loginBtn'); b.disabled = true; b.textContent = '登录中…';
    api('/api/auth/login', { method: 'POST', body: { email: $('loginEmail').value.trim(), password: $('loginPassword').value } }).then(function (d) {
      state.token = d.token; localStorage.setItem(TOKEN_KEY, d.token);
      b.disabled = false; b.textContent = '登录';
      return bootConsole();
    }).catch(function (e) { authMsg(e.message || '登录失败'); b.disabled = false; b.textContent = '登录'; });
  };

  $('registerForm').onsubmit = function (ev) {
    ev.preventDefault();
    var p1 = $('regPassword').value, p2 = $('regPassword2').value;
    if (p1 !== p2) { authMsg('两次密码不一致'); return; }
    var body = { email: $('regEmail').value.trim(), nickname: $('regNickname').value.trim(), password: p1, code: $('regCode').value.trim(), invite_code: $('regInvite').value.trim() };
    var b = $('registerBtn'); b.disabled = true; b.textContent = '注册中…';
    api('/api/auth/register', { method: 'POST', body: body }).then(function (d) {
      state.token = d.token; localStorage.setItem(TOKEN_KEY, d.token);
      b.disabled = false; b.textContent = '注册并进入';
      return bootConsole();
    }).catch(function (e) { authMsg(e.message || '注册失败'); b.disabled = false; b.textContent = '注册并进入'; });
  };

  $('logoutBtn').onclick = function () {
    api('/api/auth/logout', { method: 'POST' }).catch(function () {});
    state.token = ''; localStorage.removeItem(TOKEN_KEY);
    state.user = null; state.profile = null; state.tunnels = null; state.friends = null; state.room = null;
    state.tab = 'overview'; syncNav('overview');
    try { var au = $('audioEl'); if (au) { au.pause(); au.removeAttribute('src'); } } catch (e) {}
    state.music.playing = false; var mp = $('miniplayer'); if (mp) mp.classList.add('hidden');
    stopTraffic(); showLanding(); switchAuth('login'); authMsg('已退出登录', true);
  };

  function renderMe() {
    var u = state.user || {}; var p = state.profile || {};
    var av = p.avatar_url || '';
    var html = av ? '<img src="' + esc(av) + '" alt="" />' : '<span class="letter">' + esc((u.nickname || '?').slice(0, 1)) + '</span>';
    html += '<span>' + esc(u.nickname || u.email || '') + '</span>';
    $('meChip').innerHTML = html;
    var sn = $('sideName'), sa = $('sideAvatar'), sq = $('sideQuote');
    if (sn) sn.textContent = (u.nickname || '岚桥居民');
    if (sa && av) sa.src = av;
    if (sq) { var qs = ['今天也要元气满满哦～', '在小小的屏幕里挖呀挖呀挖～', '别忘了喝水呀 💧', '你的服务器也在等你哦～', '摸摸头，辛苦啦 ✿']; sq.textContent = qs[(new Date().getDate() + (u.friend_code || '').length) % qs.length]; }
    var sn2 = $('sideName2'); if (sn2) sn2.textContent = (u.nickname || '岚桥居民');
    var sq2 = $('sideQuote2'); if (sq2) sq2.textContent = (u.nickname || '小樱') + ' 的日常 ♡';
    var sp = $('sidePolaroid'); if (sp) { var simg = sp.querySelector('img'); if (simg) simg.alt = (u.nickname || '岚桥居民') + ' 的手账照片'; }
  }

  /* ============ 流量检测（侧栏，4 秒轮询） ============ */
  function startTraffic() { stopTraffic(); pollTraffic(); state.trafficTimer = setInterval(pollTraffic, 4000); }
  function stopTraffic() { if (state.trafficTimer) { clearInterval(state.trafficTimer); state.trafficTimer = null; } }
  function pollTraffic() {
    if (!state.token || $('console').classList.contains('hidden')) return;
    api('/api/user/traffic').then(function (d) {
      $('tcIn').textContent = fmtBytes(d.today_in); $('tcOut').textContent = fmtBytes(d.today_out);
      $('tcTotal').textContent = fmtBytes(Number(d.today_in || 0) + Number(d.today_out || 0));
      $('tcOnline').textContent = (d.online || 0) + ' / ' + (d.rules_total || 0);
      $('tcConns').textContent = d.cur_conns || 0;
      $('tcDot').className = 'tc-dot ' + (d.ok ? 'on' : 'off');
      $('tcHint').textContent = d.ok ? '每 4 秒自动刷新 · 统计今日用量' : '流量检测暂未接入（frps 管理 API 不可用）';
      var tot = Number(d.today_in || 0) + Number(d.today_out || 0);
      $('tcBar').style.width = Math.max(2, Math.min(100, tot / (50 * 1048576) * 100)) + '%';
    }).catch(function () { var dot = $('tcDot'); if (dot) dot.className = 'tc-dot off'; });
  }

  /* ============ console：view 渲染 + handbook-v2 tab 过渡 ============ */
  var view = $('view');
  function indexChildren() {
    var kids = view.children;
    for (var k = 0; k < kids.length; k++) kids[k].style.setProperty('--i', String(k));
  }
  function setView(html) {
    view.innerHTML = html;
    if (view.classList.contains('stagger')) indexChildren();
  }
  function paintTab(tab, html) { if (state.tab !== tab) return; setView(html); }

  function bootConsole() {
    return Promise.all([api('/api/me'), api('/api/user/profile')]).then(function (res) {
      state.user = res[0].user || res[0]; state.profile = res[1].profile || null;
      showConsole();
    });
  }

  /* 带过渡的切换：旧页 170ms 淡出上移 → 渲染新页 → 子块 32ms stagger 依次浮现。
     switchToken 保证快速连点可打断：旧的超时/清理作废，最终停在最后一次点击的 tab。
     异步数据回来后用 paintTab(tab, html) 写入，若已切走则丢弃，避免旧请求覆盖新页面。 */
  var switchToken = 0, enterT = 0;
  function switchTab(name) {
    if (name !== 'overview' && name !== 'frp' && name !== 'game' && name !== 'music' && name !== 'bili' && name !== 'profile') return;
    state.tab = name;
    syncNav(name);
    var my = ++switchToken;
    clearTimeout(enterT);
    view.classList.remove('stagger');
    view.classList.remove('tab-leave');
    if (reduced && reduced.matches) { renderTab(name); window.scrollTo(0, 0); return; }
    void view.offsetWidth; /* 重启出场动画（连点打断时从头淡出） */
    view.classList.add('tab-leave');
    setTimeout(function () {
      if (my !== switchToken) return; /* 已被更新的点击取代，丢弃本次渲染 */
      renderTab(name);
      window.scrollTo(0, 0);
      view.classList.remove('tab-leave');
      indexChildren();
      view.classList.add('stagger');
      enterT = setTimeout(function () {
        if (my !== switchToken) return;
        view.classList.remove('stagger');
        for (var k2 = 0; k2 < view.children.length; k2++) view.children[k2].style.removeProperty('--i');
      }, 750);
    }, 170);
  }
  $$('.c-nav button, .m-nav button').forEach(function (b) {
    b.addEventListener('click', function () { switchTab(b.getAttribute('data-tab')); });
  });

  function renderTab(t) {
    if (t === 'overview') { setView('<div class="empty">加载中…</div>'); loadOverview(); return; }
    if (t === 'frp') { setView('<div class="empty">加载中…</div>'); loadTunnels(); return; }
    if (t === 'game') { setView('<div class="empty">加载中…</div>'); loadGame(); return; }
    if (t === 'music') { renderMusic(); return; }
    if (t === 'bili') { renderBili(); return; }
    if (t === 'profile') { renderProfile(); return; }
  }

  /* ============ 概览（真实数据） ============ */

  /* ============ 红框信息明信片（uptime / 时钟 / 仓库 / B站） ============ */
  function postcardHTML() {
    return '<div class="postcard-info" id="postcardInfo">'
      + '<span class="pc-tape" aria-hidden="true"></span><span class="pc-stamp" aria-hidden="true">LANQIAO<br>POST</span>'
      + '<div class="pc-left"><div class="pc-label">已陪伴你</div><div class="pc-uptime" id="pcUptime">——</div><div class="pc-clock" id="pcClock">--<i>:</i>--<i>:</i>--</div></div>'
      + '<span class="pc-sep" aria-hidden="true"></span>'
      + '<div class="pc-right">'
      + '<a class="pc-link" href="https://github.com/Q-zhiai/lanqiao-FRP" target="_blank" rel="noopener noreferrer"><span class="pc-ico"><svg class="ic" aria-hidden="true"><use href="#i-globe"/></svg></span><span class="pc-ltxt"><b>GitHub</b><i>Q-zhiai/lanqiao-FRP</i></span></a>'
      + '<a class="pc-link" href="https://space.bilibili.com/1819596639?spm_id_from=333.788.0.0" target="_blank" rel="noopener noreferrer"><span class="pc-ico"><svg class="ic" aria-hidden="true"><use href="#i-tv"/></svg></span><span class="pc-ltxt"><b>哔哩哔哩</b><i>岚桥 LANQIAO</i></span></a>'
      + '</div></div>';
  }
  function fmtUptime(sec) {
    sec = Math.max(0, Math.floor(sec));
    var d = Math.floor(sec / 86400), h = Math.floor(sec % 86400 / 3600), m = Math.floor(sec % 3600 / 60);
    if (d > 0) return d + ' 天 ' + h + ' 小时';
    if (h > 0) return h + ' 小时 ' + m + ' 分';
    return m + ' 分钟';
  }
  var pcTimer = 0;
  function initPostcard() {
    var clock = document.getElementById('pcClock'); if (!clock) return;
    if (pcTimer) { clearInterval(pcTimer); pcTimer = 0; }
    var up = document.getElementById('pcUptime');
    var uptimeBase = null, baseAt = Date.now();
    function tick() {
      if (!document.getElementById('pcClock')) { clearInterval(pcTimer); pcTimer = 0; return; }
      var d = new Date();
      var hh = String(d.getHours()); if (hh.length < 2) hh = '0' + hh;
      var mm = String(d.getMinutes()); if (mm.length < 2) mm = '0' + mm;
      var ss = String(d.getSeconds()); if (ss.length < 2) ss = '0' + ss;
      clock.innerHTML = hh + '<i>:</i>' + mm + '<i>:</i>' + ss;
      if (uptimeBase != null && up) up.textContent = fmtUptime(uptimeBase + Math.floor((Date.now() - baseAt) / 1000));
    }
    tick();
    api('/api/health').then(function (h) {
      if (h && typeof h.uptime_sec === 'number') { uptimeBase = h.uptime_sec; baseAt = Date.now(); tick(); }
    }).catch(function () {});
    pcTimer = setInterval(tick, 1000);
  }

  /* ============ 手账主题拖尾：丝带线条（canvas，平滑淡出，跟手） ============ */
  (function ribbonTrail() {
    if (reduced && reduced.matches) return;
    if (window.matchMedia && !window.matchMedia('(pointer:fine)').matches) return;
    var cv = document.createElement('canvas'); cv.className = 'trail-canvas'; cv.setAttribute('aria-hidden', 'true');
    document.body.appendChild(cv);
    var ctx = cv.getContext('2d');
    var dpr = Math.min(window.devicePixelRatio || 1, 2), W = 0, H = 0;
    function resize() { W = window.innerWidth; H = window.innerHeight; cv.width = Math.round(W * dpr); cv.height = Math.round(H * dpr); ctx.setTransform(dpr, 0, 0, dpr, 0, 0); }
    resize(); window.addEventListener('resize', resize);
    var pts = [], raf = 0, LIFE = 460;
    function add(x, y) {
      var t = performance.now();
      var last = pts[pts.length - 1];
      if (last && Math.hypot(x - last.x, y - last.y) < 2.5) { last.x = x; last.y = y; last.t = t; return; }
      pts.push({ x: x, y: y, t: t });
      if (pts.length > 70) pts.shift();
      if (!raf) raf = requestAnimationFrame(frame);
    }
    document.addEventListener('pointermove', function (e) { add(e.clientX, e.clientY); }, { passive: true });
    document.addEventListener('pointerdown', function (e) { add(e.clientX, e.clientY); }, { passive: true });
    function frame() {
      raf = 0;
      var now = performance.now();
      while (pts.length && now - pts[0].t > LIFE) pts.shift();
      ctx.clearRect(0, 0, W, H);
      if (pts.length < 2) return;
      ctx.lineCap = 'round'; ctx.lineJoin = 'round';
      for (var i = 1; i < pts.length; i++) {
        var p0 = pts[i - 1], p1 = pts[i];
        var pos = i / (pts.length - 1);
        var age = Math.max(0, 1 - (now - p1.t) / LIFE);
        var hue = 332 - pos * 172; /* 樱粉 → 薄荷绿 */
        ctx.strokeStyle = 'hsla(' + hue.toFixed(0) + ',84%,64%,' + Math.min(1, (0.12 + 0.88 * age) * (0.25 + 0.75 * pos)).toFixed(3) + ')';
        ctx.lineWidth = 1 + pos * 5.2;
        ctx.beginPath();
        var mx = (p0.x + p1.x) / 2, my = (p0.y + p1.y) / 2;
        ctx.moveTo(p0.x, p0.y);
        ctx.quadraticCurveTo(p0.x, p0.y, mx, my);
        ctx.quadraticCurveTo(p1.x, p1.y, p1.x, p1.y);
        ctx.stroke();
      }
      /* 笔尖一点高光 */
      var h = pts[pts.length - 1];
      ctx.beginPath(); ctx.fillStyle = 'rgba(255,255,255,.9)'; ctx.arc(h.x, h.y, 2.2, 0, 6.2832); ctx.fill();
      raf = requestAnimationFrame(frame);
    }
  })();

  function viewScrapHTML() {
    return '<div class="view-scrap">'
      + '<span class="vs-tape" aria-hidden="true"></span>'
      + '<div class="polaroid mini v1"><img src="/assets/anime-chibi2.jpg" alt="工作伙伴拍立得"><span>工作伙伴 ♡</span></div>'
      + '<div class="polaroid mini v2"><img src="/assets/anime-bg12.jpg" alt="风景拍立得"><span>今日份风景 ♡</span></div>'
      + '<div class="vs-ticket" aria-hidden="true"><b>LANQIAO EXPRESS · 单程</b><span>好朋友的服务器 → 我的世界</span></div>'
      + '<div class="scrap-note vn">明日计划：把隧道挂到 NAS ☁<br>点点旁边的贴纸，有惊喜 ✧</div>'
      + '<div class="vs-stamp" aria-hidden="true">60</div>'
      + '<button class="vs-sticker" type="button" data-line="叮～发现一枚隐藏贴纸！" aria-label="贴纸彩蛋"><svg class="ic" aria-hidden="true"><use href="#i-spark"/></svg></button>'
      + '<button class="vs-sticker" type="button" data-line="今日运势：大吉！" aria-label="贴纸彩蛋"><svg class="ic" aria-hidden="true"><use href="#i-flower"/></svg></button>'
      + '<button class="vs-sticker" type="button" data-line="连到一块儿啦 ♡" aria-label="贴纸彩蛋"><svg class="ic" aria-hidden="true"><use href="#i-heart"/></svg></button>'
      + '<div class="vs-doodle" aria-hidden="true">今日も がんばる ✎</div>'
      + '</div>';
  }
  function loadOverview() {
    Promise.all([api('/api/user/tunnels'), api('/api/friends'), api('/api/rooms/mine').catch(function () { return {}; }), api('/api/user/traffic').catch(function () { return {}; })]).then(function (r) {
      if (state.tab !== 'overview') return;
      state.tunnels = r[0]; state.friends = r[1]; state.room = (r[2] && (r[2].room || r[2])) || null;
      var tuns = state.tunnels.tunnels || []; var rc = 0; tuns.forEach(function (x) { rc += (x.rules || []).length; });
      var lim = state.tunnels.limits || { tunnels: 2, rules_per_tunnel: 10 };
      var maxT = Number(lim.tunnels || 2), maxR = Number(lim.tunnels || 2) * Number(lim.rules_per_tunnel || 10);
      var fr = (state.friends.friends || []).length; var name = (state.user && state.user.nickname) || '朋友';
      var tr = r[3] || {};
      var html = '<div class="ov-banner">'
        + '<div class="ov-banner-copy"><h2>你好，' + esc(name) + '</h2><p>这里是你自己的岚桥手账工作台：FRP 隧道、游戏房间、摸鱼电台、个人资料都贴在这一页～</p></div>'
        + '<div class="ov-sticker"><span class="ovs-tape" aria-hidden="true"></span><img src="/assets/anime-hero.jpg" alt="欢迎横幅贴纸照片"></div>'
        + '</div>'
        + '<div class="stats">'
        + '<div class="stat"><span>我的隧道</span><strong>' + tuns.length + '<em> / ' + maxT + '</em></strong></div>'
        + '<div class="stat"><span>映射总数</span><strong>' + rc + '<em> / ' + maxR + '</em></strong></div>'
        + '<div class="stat"><span>今日流量</span><strong>' + fmtBytes(Number(tr.today_in || 0) + Number(tr.today_out || 0)) + '</strong></div>'
        + '<div class="stat"><span>好友</span><strong>' + fr + '</strong></div>'
        + '</div>'
        + '<div class="card"><h3>快速开始</h3><p class="sub">两种玩法都贴在手账里：</p><div class="row">'
        + '<button class="ghost-btn" type="button" onclick="__lq.tab(\'frp\')">＋ 新建 FRP 隧道</button>'
        + '<button class="ghost-btn" type="button" onclick="__lq.tab(\'game\')">进入游戏房间</button>'
        + '<button class="ghost-btn" type="button" onclick="__lq.tab(\'music\')">去摸鱼听歌</button>'
        + '<button class="ghost-btn" type="button" onclick="__lq.tab(\'bili\')">刷会儿 B 站</button>'
        + '<button class="ghost-btn" type="button" onclick="__lq.tab(\'profile\')">完善头像和简介</button>'
        + '</div></div>'
        + '<div class="card"><h3>小提示</h3><p class="sub">· FRP 隧道：在「我的 FRP 隧道」里创建隧道和映射，把生成的 <code>frpc.toml</code> 放到你自己的电脑/服务器上运行。<br>· 游戏联机：在「游戏房间」建房或输房间码加入，配合 Windows 客户端 <a href="/download">LanqiaoPlay.exe</a> 使用。<br>· 左侧「流量检测」每 4 秒自动刷新今日上行/下行与在线映射数；侧栏和页面上的小贴纸都可以点一点 ✧</p></div>'
        + viewScrapHTML() + postcardHTML();
      paintTab('overview', html); initPostcard();
    }).catch(function (e) { paintTab('overview', '<div class="card"><div class="empty">加载失败：' + esc(e.message) + '</div></div>'); });
  }

  /* ============ FRP tunnels（API 路径与旧版完全一致） ============ */
  function loadTunnels() {
    api('/api/user/tunnels').then(function (d) {
      state.tunnels = d;
      if (state.tab !== 'frp') return;
      renderTunnels();
    }).catch(function (e) { paintTab('frp', '<div class="card"><div class="empty">加载失败：' + esc(e.message) + '</div></div>'); });
  }

  function renderTunnels() {
    var d = state.tunnels || {}; var tuns = d.tunnels || []; var lim = d.limits || { tunnels: 2, rules_per_tunnel: 10 };
    var html = '<div class="v-head"><div><h2>我的 FRP 隧道</h2><p>每个用户最多 ' + esc(lim.tunnels) + ' 个主隧道，每个隧道最多 ' + esc(lim.rules_per_tunnel) + ' 条映射 · 节点：' + esc(d.node || '主节点') + ' · 服务端 ' + esc(d.server || '') + (d.server_port ? ':' + esc(d.server_port) : '') + '</p></div><button class="ghost-btn" type="button" onclick="__lq.newTunnel()" ' + (tuns.length >= lim.tunnels ? 'disabled' : '') + '><svg class="ic" aria-hidden="true"><use href="#i-plus"/></svg>新建隧道</button></div>';
    if (!tuns.length) html += '<div class="card"><div class="empty">还没有隧道呀～ 点右上角「新建隧道」开始；建好后添加映射，再把「frpc 配置」复制到你自己的机器上运行。</div></div>';
    tuns.forEach(function (t) {
      html += '<div class="tunnel"><div class="tunnel-head"><h4>' + esc(t.name) + '</h4><span class="tag">' + esc(t.node || d.node || '主节点') + '</span><span class="tag pink">' + (t.rules || []).length + ' 条映射</span><span class="grow"></span><span class="tunnel-acts"><button class="ghost-btn small-btn" type="button" onclick="__lq.cfg(' + t.id + ')">查看 frpc 配置</button><button class="ghost-btn small-btn danger-btn" type="button" onclick="__lq.delTunnel(' + t.id + ')">删除隧道</button></span></div>';
      (t.rules || []).forEach(function (r) {
        var pub = r.type === 'http' ? ('https://' + r.domain) : ((d.server || location.hostname) + ':' + r.remote_port + '（' + String(r.type || '').toUpperCase() + '）');
        html += '<div class="rule"><span class="type">' + esc(r.type) + '</span><div class="main"><b>' + esc(r.name) + '</b><span>' + esc(pub) + ' → ' + esc(r.local_ip) + ':' + esc(r.local_port) + '</span></div><button class="ghost-btn small-btn danger-btn" type="button" onclick="__lq.delRule(' + r.id + ')">删除</button></div>';
      });
      html += '<div class="add-rule"><div><label for="rt' + t.id + '">类型</label><select id="rt' + t.id + '" onchange="__lq.ruleType(' + t.id + ')"><option value="http">HTTP 域名</option><option value="tcp">TCP 端口</option><option value="udp">UDP 端口</option></select></div><div><label for="rn' + t.id + '">名称</label><input id="rn' + t.id + '" placeholder="如：我的世界服 / NAS" /></div><div><label for="ri' + t.id + '">本机地址</label><input id="ri' + t.id + '" value="127.0.0.1" /></div><div><label for="rp' + t.id + '">本机端口</label><input id="rp' + t.id + '" type="number" placeholder="25565" /></div><div><label id="rl' + t.id + '" for="rd' + t.id + '">子域名（平台根域下）</label><input id="rd' + t.id + '" placeholder="mygame" /></div><div><button class="primary-btn" type="button" onclick="__lq.newRule(' + t.id + ')">＋ 添加映射</button></div></div></div>';
    });
    html += '<div class="card"><h3>怎么用 frpc？</h3><p class="sub">1. 在隧道里添加映射（HTTP 填子域名，如 <code>mygame</code> → <code>mygame.example.com</code>；TCP/UDP 选远程端口，留空自动分配 20000–29999）。<br>2. 点击「查看 frpc 配置」→ 复制 → 保存为 <code>frpc.toml</code>。<br>3. 到 <a href="https://github.com/fatedier/frp/releases" target="_blank" rel="noreferrer">frp Releases</a> 下载 frpc，运行 <code>frpc -c frpc.toml</code> → 映射生效，流量直接到你本机的端口。</p></div>';
    paintTab('frp', html);
  }

  window.__lq = {
    tab: function (t) { switchTab(t); },
    newTunnel: function () { var name = prompt('给隧道起个名字（例如：家里的 NAS）', '我的隧道'); if (name === null) return; api('/api/user/tunnels', { method: 'POST', body: { name: name } }).then(function (d) { state.tunnels = d; renderTunnels(); toast('隧道已创建'); }).catch(function (e) { toast(e.message); }); },
    delTunnel: function (id) { if (!confirm('删除隧道会同时删除它下面的所有映射，确定？')) return; api('/api/user/tunnels/' + id, { method: 'DELETE' }).then(function (d) { state.tunnels = d; renderTunnels(); toast('已删除'); }).catch(function (e) { toast(e.message); }); },
    delRule: function (id) { if (!confirm('删除这条映射？')) return; api('/api/user/rules/' + id, { method: 'DELETE' }).then(function (d) { state.tunnels = d; renderTunnels(); toast('已删除'); }).catch(function (e) { toast(e.message); }); },
    ruleType: function (tid) { var typ = $('rt' + tid).value; $('rl' + tid).textContent = typ === 'http' ? '子域名（平台根域下）' : '远程端口（留空自动）'; $('rd' + tid).placeholder = typ === 'http' ? 'mygame' : '自动'; },
    newRule: function (tid) {
      var typ = $('rt' + tid).value; var body = { type: typ, name: $('rn' + tid).value.trim(), local_ip: $('ri' + tid).value.trim() || '127.0.0.1', local_port: Number($('rp' + tid).value) };
      if (typ === 'http') { body.domain = $('rd' + tid).value.trim(); } else { var rv = $('rd' + tid).value.trim(); if (rv) body.remote_port = Number(rv); }
      if (!body.local_port) { toast('请填写本机端口'); return; }
      api('/api/user/tunnels/' + tid + '/rules', { method: 'POST', body: body }).then(function (d) { state.tunnels = d; renderTunnels(); toast('映射已添加'); }).catch(function (e) { toast(e.message); });
    },
    cfg: function (id) { api('/api/user/tunnels/' + id + '/config').then(function (d) { state.configModal = d.config; $('modalTitle').textContent = 'frpc 配置 · ' + d.name; $('modalBody').textContent = d.config; $('modal').classList.remove('hidden'); }).catch(function (e) { toast(e.message); }); }
  };

  $('modalClose').onclick = hideModal;
  $('modal').onclick = function (ev) { if (ev.target === $('modal')) hideModal(); };
  $('modalCopy').onclick = function () { if (navigator.clipboard) navigator.clipboard.writeText(state.configModal || '').then(function () { toast('已复制 frpc 配置'); }).catch(function () { toast('复制失败，请手动选择文本复制'); }); else toast('当前环境不支持一键复制，请手动选择文本复制'); };
  document.addEventListener('keydown', function (ev) { if (ev.key === 'Escape' && !$('modal').classList.contains('hidden')) hideModal(); });

  /* ============ game ============ */
  function loadGame() {
    Promise.all([api('/api/friends'), api('/api/rooms/mine').catch(function () { return {}; })]).then(function (r) {
      state.friends = r[0] || {}; var room = r[1] && (r[1].room || r[1]); state.room = room && room.code ? room : null;
      if (state.tab !== 'game') return;
      renderGame();
    }).catch(function (e) { paintTab('game', '<div class="card"><div class="empty">加载失败：' + esc(e.message) + '</div></div>'); });
  }
  function renderGame() {
    var f = state.friends || {}; var fr = f.friends || []; var incoming = f.incoming || []; var room = state.room;
    var html = '<div class="v-head"><div><h2>游戏房间</h2><p>《我的世界》联机：建房间 → 发 6 位房间码给朋友 → 一起玩。需要 Windows 客户端。</p></div><a class="ghost-btn" href="/download"><svg class="ic" aria-hidden="true"><use href="#i-download"/></svg>下载 LanqiaoPlay.exe</a></div>';
    html += '<div class="card"><h3>我的房间</h3>';
    if (room && !room.closed) {
      html += '<p class="sub">房间码：<b class="room-code">' + esc(room.code || '') + '</b> · ' + esc(room.name || '我的房间') + ' · 成员 ' + esc(room.members || 0) + '/' + esc(room.max_players || 8) + ' · 开放中</p><div class="row"><button class="ghost-btn" type="button" onclick="__lq.leaveRoom()">离开房间</button><button class="ghost-btn danger-btn" type="button" onclick="__lq.closeRoom()">关闭房间</button></div>';
    } else {
      html += '<p class="sub">你还没有开放中的房间。创建时选一个最多人数；或用朋友给的房间码加入。</p><div class="row"><input id="roomName" placeholder="房间名称（如：周末生存）" aria-label="房间名称" style="max-width:220px" /><input id="roomMax" type="number" value="8" aria-label="房间最大人数" style="max-width:90px" /><button class="primary-btn btn-inline" type="button" onclick="__lq.createRoom()">创建房间</button></div><div class="row"><input id="joinCode" placeholder="输入 6 位房间码" aria-label="房间码" maxlength="8" style="max-width:180px;text-transform:uppercase" /><button class="ghost-btn" type="button" onclick="__lq.joinRoom()">加入房间</button></div>';
    }
    html += '</div>';
    html += '<div class="card"><h3>好友（' + fr.length + '）</h3>';
    if (!fr.length) html += '<div class="empty">还没有好友。在 Windows 客户端「好友」里用好友码互相添加；好友申请会显示在这里。' + (incoming.length ? '（有 ' + incoming.length + ' 个待处理申请）' : '') + '</div>';
    else html += '<div class="row">' + fr.map(function (x) { return '<span class="tag">' + esc(x.nickname || x.email || '') + (x.online ? ' · 在线' : '') + '</span>'; }).join('') + '</div>';
    html += '</div>';
    html += '<div class="card"><h3>联机步骤</h3><p class="sub">1. 下载并打开 <b>LanqiaoPlay.exe</b> → 登录（同一个账号）→ 记下好友码，加好友。<br>2. 房主：客户端里创建/查看房间 → 在 Minecraft「对局域网开放」或开专用服（25565）→ 填端口 → 开启中转。好友：用房间码加入 → 连接房间 → 复制 <code>127.0.0.1:端口</code> → Minecraft 多人游戏 → 直接连接。<br>3. 更多说明见客户端内「怎么联机？」。</p></div>';
    paintTab('game', html);
  }
  window.__lq.createRoom = function () { var name = ($('roomName') && $('roomName').value.trim()) || '我的房间'; var max = Number(($('roomMax') && $('roomMax').value) || 8); api('/api/rooms', { method: 'POST', body: { name: name, max_players: max } }).then(function () { toast('房间已创建'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.joinRoom = function () { var c = ($('joinCode') && $('joinCode').value.trim().toUpperCase()); if (!c) { toast('请输入房间码'); return; } api('/api/rooms/join', { method: 'POST', body: { code: c } }).then(function () { toast('已加入房间'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.leaveRoom = function () { api('/api/rooms/leave', { method: 'POST', body: {} }).then(function () { toast('已离开'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.closeRoom = function () { api('/api/rooms/close', { method: 'POST', body: {} }).then(function () { toast('已关闭'); loadGame(); }).catch(function (e) { toast(e.message); }); };

  /* ============ 音乐电台（列表式 · 无图片 · 多页加载） ============ */
  var MUSIC_RANDS = ['周杰伦','林俊杰','邓紫棋','陈奕迅','薛之谦','五月天','孙燕姿','王菲','毛不易','周深','张韶涵','汪苏泷','许嵩','蔡依林','陶喆','王力宏','张学友','刘德华','Beyond','李荣浩','田馥甄','吴青峰','徐佳莹','A-Lin','张杰','华晨宇','单依纯','莫文蔚','梁静茹','张惠妹','林宥嘉','李健','朴树','赵雷','宋冬野','陈粒','房东的猫','告五人','八三夭','G.E.M.','Taylor Swift','Adele','Ed Sheeran','久石让','坂本龙一','轻音乐','钢琴曲','纯音乐','ACG','动漫歌曲','初音未来','粤语经典','华语流行','经典老歌','民谣','古风','说唱','爵士','R&B'];
  function musicMix() {
    var pool = MUSIC_RANDS.slice(), kws = [], K = Math.min(18, pool.length);
    for (var k = 0; k < K; k++) { var ix = Math.floor(Math.random() * pool.length); kws.push(pool.splice(ix, 1)[0]); }
    state.music.lastRand = kws.join(',');
    var mi = $('musicQ'); if (mi) mi.value = '随机混合：' + kws.slice(0, 3).join('、') + ' 等 ' + K + ' 位';
    var bq = $('mballQ'); if (bq) bq.value = '';
    state.music.loading = true; state.music.q = ''; state.music.isRandom = true; state.music.page = 1; state.music.hasMore = false;
    var box = $('musicResult'); if (box) box.innerHTML = '<div class="empty">正在随机挑歌中～</div>';
    paintMusicMore();
    Promise.all(kws.map(function (kw) {
      return api('/api/user/music/search?q=' + encodeURIComponent(kw) + '&num=10&page=1').then(function (d) { return d.items || []; }).catch(function () { return []; });
    })).then(function (results) {
      var picked = [], leftovers = [], seenSong = {}, seenArtist = {};
      results.forEach(function (items) {
        for (var i = 0; i < items.length; i++) {
          var m = items[i]; var sk = normSong(m.song); var ar = String(m.singer || '').toLowerCase().replace(/\s+/g, '');
          if (!sk || seenSong[sk]) continue;
          if (ar && seenArtist[ar]) { leftovers.push(m); continue; }
          seenSong[sk] = 1; if (ar) seenArtist[ar] = 1; picked.push(m);
          if (picked.length >= 40) break;
        }
      });
      // 歌名绝对不重复；不足 24 首时才从 leftovers 补（此时只保证 Song 不重名）
      for (var j = 0; j < leftovers.length && picked.length < 24; j++) { var m2 = leftovers[j]; var sk2 = normSong(m2.song); if (seenSong[sk2]) continue; seenSong[sk2] = 1; picked.push(m2); }
      for (var s = picked.length - 1; s > 0; s--) { var r = Math.floor(Math.random() * (s + 1)); var t = picked[s]; picked[s] = picked[r]; picked[r] = t; }
      state.music.loading = false; state.music.list = picked; state.music.idx = -1; state.music.isRandom = true; state.music.hasMore = false;
      paintMusic(); paintMusicMore(); renderBallList(); updateBallUI();
      if (!picked.length) { if (box) box.innerHTML = '<div class="empty">随机失败，稍后再试～</div>'; toast('随机失败，稍后再试～'); return; }
      var artists = {}; picked.forEach(function (x) { var a = String(x.singer || '').trim(); if (a) artists[a.toLowerCase()] = 1; });
      toast('随机混合 ' + Object.keys(artists).length + ' 位歌手 · ' + picked.length + ' 首');
    });
  }
  function musicRandom() { musicMix(); }
  function renderMusic() {
    var html = '<div class="v-head"><div><h2>摸鱼电台</h2><p>打开就有随机歌单～ 搜歌名 / 歌手，一页 30 首，可加载更多，点歌单直接听。版权归原作者所有，仅供个人试听。</p></div></div>'
      + '<div class="card"><div class="search-bar"><input id="musicQ" placeholder="搜索歌名 / 歌手，例如：晴天 周杰伦" onkeydown="if(event.key===\'Enter\')__lq.musicSearch()" /><button class="primary-btn" type="button" onclick="__lq.musicSearch()"><svg class="ic" aria-hidden="true"><use href="#i-search"/></svg>搜歌</button><button class="ghost-btn" type="button" onclick="__lq.musicRandom()"><svg class="ic" aria-hidden="true"><use href="#i-refresh"/></svg>随机听歌</button></div>'
      + '<div id="musicResult" class="music-list">' + (state.music.list.length ? '' : '<div class="empty">正在为你挑几首歌～</div>') + '</div><div id="musicMore" class="music-more"></div></div>';
    setView(html);
    if (state.music.list.length) paintMusic();
    else musicRandom();
  }
  function musicRowsHTML() {
    var list = state.music.list || [];
    return list.map(function (m, i) {
      var on = i === state.music.idx;
      return '<button type="button" class="ml-row' + (on ? ' on' : '') + '" onclick="__lq.playMusic(' + i + ')"><span class="ml-num">' + (on ? '♪' : String(i + 1).padStart(2, '0')) + '</span><span class="ml-main"><b class="ml-song">' + esc(m.song || '') + '</b><span class="ml-sub">' + esc(m.singer || '') + (m.album ? ' · ' + esc(m.album) : '') + '</span></span><span class="ml-time">' + esc(m.duration || '') + '</span><span class="ml-play">' + (on ? (state.music.playing ? '在放' : '暂停') : '▶') + '</span></button>';
    }).join('');
  }
  function paintMusic() {
    var box = $('musicResult');
    if (box) {
      if (!state.music.list.length) box.innerHTML = '<div class="empty">没搜到结果，换个关键词试试～</div>';
      else box.innerHTML = musicRowsHTML();
    }
    paintMusicMore();
    renderBallList();
  }
  function paintMusicMore() {
    var m = $('musicMore'); if (!m) return;
    if (!state.music.list.length) { m.innerHTML = ''; return; }
    var info = '第 ' + state.music.page + ' 页 · 已显示 ' + state.music.list.length + ' 首' + (state.music.hasMore ? '' : ' · 到底啦');
    m.innerHTML = '<span class="mm-info">' + info + '</span>' + (state.music.hasMore ? '<button type="button" class="ghost-btn ml-more-btn" onclick="__lq.musicLoadMore()" ' + (state.music.loading ? 'disabled' : '') + '>' + (state.music.loading ? '加载中…' : '加载更多 ↓') + '</button>' : '');
  }
  function normSong(name) { return String(name || '').toLowerCase().replace(/[\s\u3000]+/g, '').replace(/[（(【\[].*?[)）】\]]/g, ''); }
  function musicFetch(q, page, isRandom) {
    state.music.loading = true; state.music.q = q;
    var box = $('musicResult');
    if (page <= 1) {
      state.music.list = []; state.music.idx = -1; state.music.page = 1; state.music.hasMore = false;
      if (box) box.innerHTML = '<div class="empty">搜歌中…</div>';
    }
    paintMusicMore();
    api('/api/user/music/search?q=' + encodeURIComponent(q) + '&page=' + page + '&num=30').then(function (d) {
      var items = d.items || [];
      state.music.loading = false;
      if (page <= 1) { state.music.isRandom = !!isRandom; state.music.seen = {}; }
      if (state.music.isRandom) {
        var seen = state.music.seen || (state.music.seen = {});
        items = items.filter(function (m) { var k = normSong(m.song); if (!k || seen[k]) return false; seen[k] = 1; return true; });
      }
      state.music.list = page <= 1 ? items : state.music.list.concat(items);
      state.music.page = d.page || page;
      state.music.hasMore = !!d.has_more;
      if (page <= 1 && !state.music.list.length) {
        if (box) box.innerHTML = '<div class="empty">没搜到结果，换个关键词试试～</div>';
        paintMusicMore(); renderBallList(); updateBallUI();
        toast('没搜到结果，换个关键词试试～'); return;
      }
      paintMusic(); paintMusicMore(); renderBallList(); updateBallUI();
      if (page > 1) toast('又加了 ' + items.length + ' 首，共 ' + state.music.list.length + ' 首');
    }).catch(function (e) {
      state.music.loading = false;
      if (page <= 1) { if (box) box.innerHTML = '<div class="empty">搜索失败：' + esc(e.message) + '</div>'; renderBallList(); }
      toast('搜歌失败：' + (e.message || '网络错误'));
      paintMusicMore();
    });
  }
  window.__lq.musicSearch = function () {
    var q = ($('musicQ') && $('musicQ').value.trim()); if (!q) { toast('先输入歌名或歌手'); return; }
    musicFetch(q, 1, false);
  };
  window.__lq.musicLoadMore = function () { if (state.music.loading || !state.music.hasMore || !state.music.q) return; musicFetch(state.music.q, state.music.page + 1, state.music.isRandom); };
  window.__lq.musicRandom = musicRandom;
  window.__lq.playMusic = function (i) {
    var m = state.music.list[i]; if (!m) return;
    state.music.idx = i; updateBallUI();
    api('/api/user/music/url?id=' + encodeURIComponent(m.id)).then(function (d) {
      var url = d.url || '';
      if (!url) { url = 'https://music.163.com/song/media/outer/url?id=' + encodeURIComponent(m.id) + '.mp3'; }
      playAudio(url, m.song || d.song || '', m.singer || d.singer || '', fixUrl(m.cover || d.cover || ''));
    }).catch(function (e) { toast('取播放地址失败：' + e.message); });
  };
  function playAudio(url, title, singer, cover) {
    var au = $('audioEl');
    au.src = url;
    var pr = au.play();
    if (pr && pr.then) { pr.then(function () { state.music.playing = true; $('mpPlay').textContent = '⏸'; updateBallUI(); }).catch(function () { toast('这首歌暂时放不了（可能版权受限），换一首试试～'); updateBallUI(); }); }
    state.music.now = { title: title || '正在播放', singer: singer || '', cover: '' };
    $('mpTitle').textContent = title || '正在播放'; $('mpSinger').textContent = singer || '';
    $('miniplayer').classList.remove('hidden'); updateBallUI();
  }
  $('mpPlay').onclick = function () { var au = $('audioEl'); if (au.paused) { var p = au.play(); if (p && p.then) p.then(function () { $('mpPlay').textContent = '⏸'; state.music.playing = true; updateBallUI(); }).catch(function () {}); } else { au.pause(); $('mpPlay').textContent = '▶'; state.music.playing = false; updateBallUI(); } };
  $('mpClose').onclick = function () { var au = $('audioEl'); au.pause(); $('miniplayer').classList.add('hidden'); };
  $('audioEl').addEventListener('ended', function () { state.music.playing = false; $('mpPlay').textContent = '▶'; updateBallUI(); if (state.music.list.length > 1) { var ni = (state.music.idx + 1) % state.music.list.length; if (ni >= 0) setTimeout(function () { if (state.music.list[ni]) window.__lq.playMusic(ni); }, 350); } });


  /* ============ 左下角 · 音乐球（手账小团子）+ 播放列表 ============ */
  function updateBallUI() {
    var ball = $('musicBall'); if (!ball) return;
    var playing = state.music.playing && !$('audioEl').paused;
    ball.classList.toggle('is-playing', !!state.music.playing);
    var now = state.music.now || {};
    var t = $('mballTitle'), sg = $('mballSinger'), cv = $('mballCover');
    if (t) t.textContent = now.title || (state.music.list.length ? '点下面的歌单点歌吧～' : '还没在放歌～');
    if (sg) sg.textContent = now.title ? (now.singer || '') : (state.music.list.length ? '共 ' + state.music.list.length + ' 首 · 点一首播放' : '先去搜首歌或随机换一批');
    if (cv) { cv.style.backgroundImage = ''; cv.textContent = '♪'; }
    var pb = $('mballPlay'); if (pb) pb.textContent = (state.music.playing && $('audioEl') && !$('audioEl').paused) ? '⏸' : '▶';
    renderBallList();
  }
  function renderBallList() {
    var box = $('mballList'); if (!box) return;
    var list = state.music.list || [];
    if (!list.length) { box.innerHTML = '<div class="mp-empty">还没有歌单～ 点「随机换一批」或在上方搜一首吧 ♪</div>'; return; }
    box.innerHTML = list.map(function (m, i) {
      var on = i === state.music.idx;
      return '<button type="button" class="mp-row' + (on ? ' on' : '') + '" onclick="__lq.playMusic(' + i + ')"><span class="mp-num">' + (on ? '♪' : String(i + 1).padStart(2, '0')) + '</span><b>' + esc(m.song || '') + '</b><i>' + esc(m.singer || '') + '</i>' + (on ? '<span class="mp-eq">' + (state.music.playing ? '在放' : '已暂停') + '</span>' : '') + '</button>';
    }).join('') + (state.music.hasMore ? '<button type="button" class="mp-more" onclick="__lq.musicLoadMore()">' + (state.music.loading ? '加载中…' : '加载更多 ↓（第 ' + state.music.page + ' 页）') + '</button>' : '');
  }
  window.__lq.musicNext = function () { if (!state.music.list.length) { toast('还没有歌单，先随机换一批～'); return; } var ni = (state.music.idx + 1) % state.music.list.length; window.__lq.playMusic(ni); };
  window.__lq.musicPrev = function () { if (!state.music.list.length) { toast('还没有歌单，先随机换一批～'); return; } var ni = state.music.idx <= 0 ? state.music.list.length - 1 : state.music.idx - 1; window.__lq.playMusic(ni); };
  window.__lq.musicBallSearch = function () {
    var q = ($('mballQ') && $('mballQ').value.trim()); if (!q) { toast('先输入歌名或歌手'); return; }
    var mq = $('musicQ'); if (mq) mq.value = q;
    musicFetch(q, 1, false);
  };
  if ($('musicBall')) {
    $('musicBall').onclick = function () { var p = $('musicPanel'); if (!p) return; p.classList.toggle('hidden'); if (!p.classList.contains('hidden')) updateBallUI(); };
    $('musicBall').onkeydown = function (ev) { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); this.click(); } };
    $('musicPanelClose').onclick = function () { $('musicPanel').classList.add('hidden'); };
    $('mballPlay').onclick = function () {
      var au = $('audioEl');
      if (!state.music.now) { if (state.music.list.length) { window.__lq.playMusic(state.music.idx >= 0 ? state.music.idx : 0); } else { window.__lq.musicRandom && (function () { var kw = MUSIC_RANDS[Math.floor(Math.random() * MUSIC_RANDS.length)]; var q = $('musicQ'); if (q) q.value = kw; window.__lq.musicBallSearch && (q ? ($('mballQ') && ($('mballQ').value = kw), window.__lq.musicBallSearch()) : null); })(); } return; }
      if (au.paused) { var pr = au.play(); if (pr && pr.then) pr.then(function () { state.music.playing = true; $('mpPlay').textContent = '⏸'; updateBallUI(); }).catch(function () { toast('播放失败，换一首试试～'); }); }
      else { au.pause(); state.music.playing = false; $('mpPlay').textContent = '▶'; updateBallUI(); }
    };
    $('mballPrev').onclick = function () { window.__lq.musicPrev(); };
    $('mballNext').onclick = function () { window.__lq.musicNext(); };
    $('mballShuffle').onclick = function () { musicRandom(); };
    $('mballSearchBtn').onclick = function () { window.__lq.musicBallSearch(); };
  }

  /* ============ 追番 / B 站 ============ */
  function renderBili() {
    var html = '<div class="v-head"><div><h2>追番 / B 站</h2><p>站内搜 B 站视频直接看，或输入 BV 号 / 链接开播～ 支持名字 / 关键词模糊搜索，一页 30 条，可加载更多。</p></div></div>'
      + '<div class="card"><div class="search-bar"><input id="biliQ" placeholder="搜索 B 站视频（名字 / 关键词），或粘贴 BV 号 / 链接" onkeydown="if(event.key===\'Enter\')__lq.biliGo()" /><button class="primary-btn" type="button" onclick="__lq.biliGo()"><svg class="ic" aria-hidden="true"><use href="#i-search"/></svg>搜索 / 播放</button><button class="ghost-btn" type="button" onclick="__lq.biliPopular()"><svg class="ic" aria-hidden="true"><use href="#i-refresh"/></svg>热门</button></div>'
      + '<div id="biliPlayer"></div><div id="biliStatus" class="bili-status"></div><div id="biliResult" class="media-grid"></div><div id="biliMore" class="bili-more"></div></div>';
    setView(html);
    if (state.bili.bvid) paintBiliPlayer();
    if (state.bili.list.length) paintBili();
    else window.__lq.biliPopular();
  }
  function paintBiliPlayer() {
    var box = $('biliPlayer'); if (!box) return;
    box.innerHTML = '<iframe class="bili-frame" src="https://player.bilibili.com/player.html?bvid=' + encodeURIComponent(state.bili.bvid) + '&autoplay=0&danmaku=1&high_quality=1" allowfullscreen="true" scrolling="no" frameborder="0" referrerpolicy="no-referrer" title="B 站视频播放器"></iframe>';
  }
  function paintBiliMore() {
    var m = $('biliMore'); if (!m) return;
    if (state.bili.mode !== 'search' || !state.bili.list.length) { m.innerHTML = ''; return; }
    var st = '第 ' + state.bili.page + ' / ' + state.bili.pages + ' 页' + (state.bili.total ? ' · 共约 ' + state.bili.total + ' 条' : '');
    if (state.bili.hasMore) m.innerHTML = '<span class="bm-info">' + st + '</span><button class="ghost-btn" type="button" onclick="__lq.biliMore()" ' + (state.bili.loading ? 'disabled' : '') + '>' + (state.bili.loading ? '加载中…' : '加载更多 ↓') + '</button>';
    else m.innerHTML = '<span class="bm-info">已到最后一页 · ' + st + '</span>';
  }
  function paintBili() {
    var box = $('biliResult'); if (!box) return;
    var st = $('biliStatus'); if (st) st.textContent = state.bili.mode === 'search' ? (state.bili.q ? '「' + state.bili.q + '」的搜索结果' : '') : '热门视频';
    if (!state.bili.list.length) { box.innerHTML = '<div class="empty">没有结果～</div>'; paintBiliMore(); return; }
    box.innerHTML = state.bili.list.map(function (v) {
      return '<div class="media-card" role="button" tabindex="0" onclick="__lq.biliPlay(\'' + esc(v.bvid) + '\')" onkeydown="if(event.key===\'Enter\'||event.key===\' \'){event.preventDefault();this.click();}">' + (v.pic ? '<img src="' + esc(fixUrl(v.pic)) + '" loading="lazy" alt="" />' : '') + '<div class="mc-body"><b>' + esc(v.title || '') + '</b><span>UP：' + esc(v.author || '') + ' · ' + esc(v.duration || '') + '</span><span class="mc-play">▶ 播放</span></div></div>';
    }).join('');
    paintBiliMore();
  }
  window.__lq.biliPlay = function (bvid) { state.bili.bvid = bvid; paintBiliPlayer(); var p = $('biliPlayer'); if (p) p.scrollIntoView({ behavior: 'smooth', block: 'start' }); };
  function biliSearch(q, page) {
    state.bili.mode = 'search'; state.bili.q = q; state.bili.loading = true;
    if (page <= 1) { state.bili.list = []; var box = $('biliResult'); if (box) box.innerHTML = '<div class="empty">搜索中…</div>'; var mm = $('biliMore'); if (mm) mm.innerHTML = ''; var stt = $('biliStatus'); if (stt) stt.textContent = ''; }
    api('/api/user/bili/search?q=' + encodeURIComponent(q) + '&page=' + page + '&page_size=30').then(function (d) {
      var items = d.items || [];
      state.bili.list = page <= 1 ? items : state.bili.list.concat(items);
      state.bili.page = d.page || page;
      state.bili.pages = Math.max(1, d.num_pages || 1);
      state.bili.total = d.num_results || state.bili.list.length;
      state.bili.hasMore = !!d.has_more && items.length > 0;
      state.bili.loading = false;
      paintBili();
      if (page <= 1 && !state.bili.list.length) { var b2 = $('biliResult'); if (b2) b2.innerHTML = '<div class="empty">没有搜到相关视频～ 换个更短的名字 / 关键词试试</div>'; var mm2 = $('biliMore'); if (mm2) mm2.innerHTML = ''; }
    }).catch(function (e) {
      state.bili.loading = false;
      if (page <= 1) { var b = $('biliResult'); if (b) b.innerHTML = '<div class="empty">搜索失败：' + esc(e.message) + '</div>'; }
      else { toast('加载更多失败：' + e.message); }
      paintBiliMore();
    });
  }
  window.__lq.biliGo = function () {
    var q = ($('biliQ') && $('biliQ').value.trim()); if (!q) { toast('输入关键词或 BV 号'); return; }
    var m = q.match(/BV[0-9A-Za-z]{10}/); if (m) { window.__lq.biliPlay(m[0]); return; }
    if (/^bv/i.test(q) && q.length >= 12) { window.__lq.biliPlay(q.slice(0, 12)); return; }
    biliSearch(q, 1);
  };
  window.__lq.biliMore = function () { if (state.bili.loading || !state.bili.hasMore || !state.bili.q) return; biliSearch(state.bili.q, state.bili.page + 1); };
  window.__lq.biliPopular = function () {
    state.bili.mode = 'popular'; state.bili.q = ''; state.bili.page = 1; state.bili.pages = 1; state.bili.total = 0; state.bili.hasMore = false; state.bili.loading = false;
    var box = $('biliResult'); if (box) box.innerHTML = '<div class="empty">加载热门中…</div>';
    var mm = $('biliMore'); if (mm) mm.innerHTML = '';
    api('/api/user/bili/popular').then(function (d) { state.bili.list = d.items || []; paintBili(); }).catch(function (e) { var b = $('biliResult'); if (b) b.innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; });
  };

  /* ============ profile ============ */
  function renderProfile() {
    var p = state.profile || {}; var u = state.user || {};
    var av = p.avatar_url ? '<img class="avatar-big" src="' + esc(p.avatar_url) + '?t=' + Date.now() + '" alt="当前头像" />' : '<div class="avatar-big">' + esc((u.nickname || '?').slice(0, 1)) + '</div>';
    var html = '<div class="v-head"><div><h2>个人资料</h2><p>头像、昵称、简介会显示在用户端和游戏好友列表里。</p></div></div>'
      + '<div class="card"><div class="avatar-row">' + av + '<div><b>头像</b><p class="sub" style="margin:4px 0 8px">png / jpg / webp，≤ 512KB</p><input type="file" id="avatarFile" accept="image/png,image/jpeg,image/webp" aria-label="选择头像图片" style="max-width:260px" /><button class="ghost-btn small-btn" type="button" style="margin-left:8px" onclick="__lq.uploadAvatar()">上传头像</button></div></div></div>'
      + '<div class="card"><h3>基本信息</h3><label for="pfEmail">邮箱</label><input id="pfEmail" value="' + esc(u.email || '') + '" disabled /><label for="pfFriend">好友码</label><input id="pfFriend" value="' + esc(u.friend_code || '') + '" disabled /><label for="pfNick">昵称</label><input id="pfNick" maxlength="20" value="' + esc(u.nickname || '') + '" /><label for="pfBio">简介（≤100 字）</label><textarea id="pfBio" maxlength="100" placeholder="介绍一下你自己 / 你的服务器…">' + esc(p.bio || '') + '</textarea><button class="primary-btn" type="button" style="margin-top:16px;max-width:200px" onclick="__lq.saveProfile()">保存资料</button></div>';
    paintTab('profile', html);
  }
  window.__lq.saveProfile = function () { api('/api/user/profile', { method: 'POST', body: { nickname: $('pfNick').value.trim(), bio: $('pfBio').value.trim() } }).then(function (d) { state.profile = d.profile; if (state.user) state.user.nickname = d.profile.nickname; renderMe(); renderProfile(); toast('资料已保存'); }).catch(function (e) { toast(e.message); }); };
  window.__lq.uploadAvatar = function () { var f = $('avatarFile') && $('avatarFile').files && $('avatarFile').files[0]; if (!f) { toast('先选择图片'); return; } if (f.size > 512 * 1024) { toast('图片不能超过 512KB'); return; } var fd = new FormData(); fd.append('file', f); api('/api/user/avatar', { method: 'POST', body: fd }).then(function (d) { state.profile = d.profile; renderMe(); renderProfile(); toast('头像已更新'); }).catch(function (e) { toast(e.message); }); };

  /* ============ handbook-v2 贴纸 / 拍立得 / 印章互动：弹跳 + 台词气泡 ============ */
  var LINES = ['贴纸被点醒了！', '喵呜～', '今天也是好日子 ✧', '连到一块儿啦 ♡', '贴纸收集 +1'];
  document.addEventListener('click', function (e) {
    var t = e.target; if (!t || !t.closest) return;
    function at(el) { var r = el.getBoundingClientRect(); return { x: e.clientX || (r.left + r.width / 2), y: e.clientY || (r.top + r.height / 2) }; }
    var lzPola = t.closest('.lz-pola');
    if (lzPola) { lzPola.classList.toggle('flipped'); return; }
    var lzStamp = t.closest('.lz-stamp');
    if (lzStamp) { lzStamp.classList.remove('inked'); void lzStamp.offsetWidth; lzStamp.classList.add('inked'); var a = at(lzStamp); bubble(a.x, a.y, '已盖章♡'); return; }
    var p = t.closest('.polaroid');
    if (p) { p.classList.remove('shake'); void p.offsetWidth; p.classList.add('shake'); var b = at(p); bubble(b.x, b.y, '咔嚓～贴进手账里了 📸'); return; }
    var s = t.closest('.scrap-sticker, .vs-sticker, .pin-sticker');
    if (s) { s.classList.remove('pop'); void s.offsetWidth; s.classList.add('pop'); var line = s.getAttribute('data-line') || LINES[Math.floor(Math.random() * LINES.length)]; var c = at(s); bubble(c.x, c.y, line); }
  });

  /* ============ boot ============ */
  applyBg();
  if (state.token) { bootConsole().catch(function () { state.token = ''; localStorage.removeItem(TOKEN_KEY); showLanding(); }); } else { showLanding(); }
})();

/* 音乐伙伴头像：每 5.2 秒淡入淡出轮换照片 */
(function(){try{var ball=document.getElementById('musicBall');if(!ball)return;var ph=[].slice.call(ball.querySelectorAll('.mb-photo'));if(ph.length<2)return;var k=0;setInterval(function(){ph[k].classList.remove('on');k=(k+1)%ph.length;ph[k].classList.add('on');},5200);}catch(e){}})();

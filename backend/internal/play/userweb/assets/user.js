/* 岚桥 · 用户端（play.<域名>）— 翠绿可爱风：登录/注册 + 工作台（FRP 隧道 / 游戏房间 / 摸鱼电台 / B 站 / 资料 / 流量检测） */
(function () {
  'use strict';
  var TOKEN_KEY = 'lq_user_token';
  var state = { token: localStorage.getItem(TOKEN_KEY) || '', user: null, profile: null, tunnels: null, friends: null, room: null, tab: 'overview', configModal: '', trafficTimer: null, music: { playing: false, list: [], cur: null }, bili: { list: [], mode: 'popular', bvid: '' } };

  function $(id) { return document.getElementById(id); }
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]; }); }
  function fixUrl(u) { u = String(u || ''); if (u.indexOf('//') === 0) u = 'https:' + u; return u.replace(/^http:\/\//, 'https://'); }
  function toast(msg) { var t = $('toast'); t.textContent = msg; t.classList.add('show'); clearTimeout(window.__tt); window.__tt = setTimeout(function () { t.classList.remove('show'); }, 2300); }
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

  /* ============ 鼠标视差（背景插画随鼠标轻轻移动） ============ */
  (function parallax() {
    var raf = 0;
    addEventListener('mousemove', function (e) {
      if (raf) return;
      raf = requestAnimationFrame(function () {
        raf = 0;
        var x = (e.clientX / innerWidth - .5), y = (e.clientY / innerHeight - .5);
        var dx = (-x * 20).toFixed(1) + 'px', dy = (-y * 13).toFixed(1) + 'px';
        var l = $('landing'), c = $('console');
        if (l) { l.style.setProperty('--mx', dx); l.style.setProperty('--my', dy); }
        if (c) { c.style.setProperty('--mx', dx); c.style.setProperty('--my', dy); }
      });
    }, { passive: true });
  })();

  /* ============ 鼠标拖尾（爱心/星星粒子） ============ */
  (function trail() {
    var cv = $('trail'), ctx = cv.getContext('2d'), parts = [], last = 0;
    function resize() { cv.width = innerWidth; cv.height = innerHeight; }
    resize(); addEventListener('resize', resize);
    var glyphs = ['♡', '✦', '✧', '🌸', '💚', '⭐', '💗']; var colors = ['#ff8fbd', '#2fd39a', '#ffcf66', '#8fd6ff', '#c9a7ff'];
    addEventListener('mousemove', function (e) {
      var now = Date.now(); if (now - last < 28) return; last = now;
      parts.push({ x: e.clientX + (Math.random() * 10 - 5), y: e.clientY + (Math.random() * 10 - 5), vx: (Math.random() - .5) * 1.2, vy: -.6 - Math.random() * 1.2, life: 1, size: 11 + Math.random() * 8, g: glyphs[Math.floor(Math.random() * glyphs.length)], c: colors[Math.floor(Math.random() * colors.length)], rot: Math.random() * 6 - 3 });
      if (parts.length > 160) parts.splice(0, parts.length - 160);
    });
    function loop() {
      ctx.clearRect(0, 0, cv.width, cv.height);
      for (var i = parts.length - 1; i >= 0; i--) {
        var p = parts[i]; p.x += p.vx; p.y += p.vy; p.vy += .012; p.life -= .016; p.rot += .03;
        if (p.life <= 0) { parts.splice(i, 1); continue; }
        ctx.save(); ctx.globalAlpha = Math.max(0, p.life); ctx.translate(p.x, p.y); ctx.rotate(p.rot);
        ctx.font = p.size + 'px "Segoe UI Emoji","Apple Color Emoji",sans-serif'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
        ctx.fillStyle = p.c; ctx.fillText(p.g, 0, 0); ctx.restore();
      }
      requestAnimationFrame(loop);
    }
    loop();
  })();

  /* ============ landing ============ */
  function showLanding() { $('landing').classList.remove('hidden'); $('console').classList.add('hidden'); hideModal(); stopTraffic(); }
  /* 控制台背景：多张可选 + 飘落花瓣 */
  var BGS = ['/assets/anime-room.jpg', '/assets/anime-hero.jpg', '/assets/anime-bg3.jpg', '/assets/anime-bg4.jpg', '/assets/anime-bg5.jpg', '/assets/anime-bg6.jpg', '/assets/anime-bg7.jpg', '/assets/anime-bg8.jpg', '/assets/anime-bg9.jpg', '/assets/anime-bg10.jpg', '/assets/anime-bg11.jpg', '/assets/anime-bg12.jpg', '/assets/anime-bg13.jpg', '/assets/anime-bg14.jpg', '/assets/anime-bg15.jpg', '/assets/anime-bg16.jpg', '/assets/anime-bg17.jpg', '/assets/anime-bg18.jpg', '/assets/anime-bg19.jpg', '/assets/anime-bg20.jpg'];
  function applyBg() {
    var i = parseInt(localStorage.getItem('lq_console_bg') || '0', 10); if (isNaN(i) || i < 0 || i >= BGS.length) i = 0;
    state.bg = i; $('console').style.setProperty('--bg', 'url("' + BGS[i] + '")');
  }
  function seedPetals() {
    if (document.querySelector('.petal')) return;
    var em = ['🌸', '🍃', '✨', '💮', '🌺', '☆'];
    for (var i = 0; i < 14; i++) {
      var sp = document.createElement('span'); sp.className = 'petal'; sp.textContent = em[i % em.length];
      sp.style.left = (Math.random() * 100) + 'vw'; sp.style.animationDelay = (Math.random() * 14) + 's';
      sp.style.animationDuration = (11 + Math.random() * 12) + 's'; sp.style.fontSize = (13 + Math.random() * 14) + 'px';
      document.getElementById('console').appendChild(sp);
    }
  }
  $('bgBtn').onclick = function () {
    var next = ((state.bg || 0) + 1) % BGS.length;
    localStorage.setItem('lq_console_bg', String(next)); applyBg();
    toast('已换背景 🎨 ' + (next + 1) + '/' + BGS.length);
  };
  applyBg();
  function showConsole() { $('landing').classList.add('hidden'); $('console').classList.remove('hidden'); renderMe(); renderTab(state.tab); startTraffic(); seedPetals(); applyBg(); }

  function switchAuth(tab) {
    $('tabLogin').classList.toggle('on', tab === 'login'); $('tabRegister').classList.toggle('on', tab === 'register');
    $('loginForm').classList.toggle('hidden', tab !== 'login'); $('registerForm').classList.toggle('hidden', tab !== 'register');
    authMsg('');
  }
  $('toLogin').onclick = function () { switchAuth('login'); $('authCard').scrollIntoView({ behavior: 'smooth' }); };
  $('tabLogin').onclick = function () { switchAuth('login'); };
  $('tabRegister').onclick = function () { switchAuth('register'); };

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
      return bootConsole();
    }).catch(function (e) { authMsg(e.message || '注册失败'); b.disabled = false; b.textContent = '注册并进入'; });
  };

  $('logoutBtn').onclick = function () {
    api('/api/auth/logout', { method: 'POST' }).catch(function () {});
    state.token = ''; localStorage.removeItem(TOKEN_KEY); state.user = null; state.profile = null; state.tunnels = null;
    stopTraffic(); showLanding(); authMsg('已退出登录', true);
  };

  /* 侧栏模板（1 名片 / 2 大立绘 / 3 手账 / 4 暗夜星河） */
  function applySideTpl() {
    var n = parseInt(localStorage.getItem('lq_side_tpl') || '1', 10); if (isNaN(n) || n < 1 || n > 4) n = 1;
    state.sideTpl = n; var el = $('cSide'); if (el) el.setAttribute('data-tpl', String(n));
    var num = $('sideTplNum'); if (num) num.textContent = n + '/4';
  }
  $('sideTplBtn').onclick = function () {
    var n = ((state.sideTpl || 1) % 4) + 1;
    localStorage.setItem('lq_side_tpl', String(n)); applySideTpl();
    toast('侧栏模板已切换 🎨 ' + n + '/4');
  };
  applySideTpl();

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
  }

  /* ============ 流量检测（侧栏） ============ */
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
    }).catch(function () { $('tcDot').className = 'tc-dot off'; });
  }

  /* ============ console tabs ============ */
  function bootConsole() {
    return Promise.all([api('/api/me'), api('/api/user/profile')]).then(function (res) {
      state.user = res[0].user || res[0]; state.profile = res[1].profile || null;
      showConsole();
    });
  }
  var nav = document.querySelectorAll('.c-nav button');
  Array.prototype.forEach.call(nav, function (b) { b.onclick = function () { setTab(b.getAttribute('data-tab')); }; });
  function setTab(t) {
    state.tab = t;
    Array.prototype.forEach.call(nav, function (b) { b.classList.toggle('on', b.getAttribute('data-tab') === t); });
    renderTab(t);
  }

  function renderTab(t) {
    var v = $('view');
    if (t === 'overview') {
      v.innerHTML = '<div class="empty">加载中…</div>';
      Promise.all([api('/api/user/tunnels'), api('/api/friends'), api('/api/rooms/mine').catch(function () { return {}; }), api('/api/user/traffic').catch(function () { return {}; })]).then(function (r) {
        state.tunnels = r[0]; state.friends = r[1]; state.room = (r[2] && (r[2].room || r[2])) || null;
        var tuns = state.tunnels.tunnels || []; var rc = 0; tuns.forEach(function (x) { rc += (x.rules || []).length; });
        var fr = (state.friends.friends || []).length; var name = (state.user && state.user.nickname) || '朋友';
        var tr = r[3] || {};
        v.innerHTML = '<div class="ov-banner"><div class="ov-banner-copy"><h2>你好，' + esc(name) + ' 👋</h2><p>这里是你自己的岚桥工作台：FRP 隧道、游戏房间、摸鱼电台、个人资料都在这儿～</p></div><img src="/assets/anime-hero.jpg" alt="" /></div>'
          + '<div class="stats"><div class="stat"><span>我的隧道</span><strong>' + tuns.length + '<em> / 2</em></strong></div><div class="stat"><span>映射总数</span><strong>' + rc + '<em> / 20</em></strong></div><div class="stat"><span>今日流量</span><strong>' + fmtBytes(Number(tr.today_in || 0) + Number(tr.today_out || 0)) + '</strong></div><div class="stat"><span>好友</span><strong>' + fr + '</strong></div></div>'
          + '<div class="card"><h3>🎀 快速开始</h3><p class="sub">两种玩法都在这里：</p><div class="row"><button class="ghost-btn" onclick="__lq.tab(\'frp\')">＋ 新建 FRP 隧道</button><button class="ghost-btn" onclick="__lq.tab(\'game\')">进入游戏房间</button><button class="ghost-btn" onclick="__lq.tab(\'music\')">去摸鱼听歌 🎵</button><button class="ghost-btn" onclick="__lq.tab(\'bili\')">刷会儿 B 站 📺</button><button class="ghost-btn" onclick="__lq.tab(\'profile\')">完善头像和简介</button></div></div>'
          + '<div class="card"><h3>💡 小提示</h3><p class="sub">· FRP 隧道：在「我的 FRP 隧道」里创建隧道和映射，把生成的 <code>frpc.toml</code> 放到你自己的电脑/服务器上运行。<br/>· 游戏联机：在「游戏房间」建房或输房间码加入，配合 Windows 客户端 <a href="/download">LanqiaoPlay.exe</a> 使用。<br/>· 左边「📶 流量检测」每 4 秒自动刷新今日上行/下行与在线映射数。</p></div>';
      }).catch(function (e) { v.innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; });
      return;
    }
    if (t === 'frp') { v.innerHTML = '<div class="empty">加载中…</div>'; loadTunnels(); return; }
    if (t === 'game') { v.innerHTML = '<div class="empty">加载中…</div>'; loadGame(); return; }
    if (t === 'music') { renderMusic(); return; }
    if (t === 'bili') { renderBili(); return; }
    if (t === 'profile') { renderProfile(); return; }
  }

  /* ============ FRP tunnels ============ */
  function loadTunnels() { api('/api/user/tunnels').then(function (d) { state.tunnels = d; renderTunnels(); }).catch(function (e) { $('view').innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; }); }

  function renderTunnels() {
    var d = state.tunnels || {}; var tuns = d.tunnels || []; var lim = d.limits || { tunnels: 2, rules_per_tunnel: 10 };
    var html = '<div class="v-head"><div><h2>🌐 我的 FRP 隧道</h2><p>每个用户最多 ' + lim.tunnels + ' 个主隧道，每个隧道最多 ' + lim.rules_per_tunnel + ' 条映射 · 节点：' + esc(d.node || '主节点') + ' · 服务端 ' + esc(d.server || '') + ':' + esc(d.server_port || '') + '</p></div><button class="ghost-btn" onclick="__lq.newTunnel()" ' + (tuns.length >= lim.tunnels ? 'disabled' : '') + '>＋ 新建隧道</button></div>';
    if (!tuns.length) html += '<div class="card"><div class="empty">还没有隧道呀～ 点右上角「＋ 新建隧道」开始；建好后添加映射，再把「frpc 配置」复制到你自己的机器上运行。</div></div>';
    tuns.forEach(function (t) {
      html += '<div class="tunnel"><div class="tunnel-head"><h4>🌸 ' + esc(t.name) + '</h4><span class="tag">' + esc(t.node || d.node || '主节点') + '</span><span class="tag pink">' + (t.rules || []).length + ' 条映射</span><span class="grow"></span><button class="ghost-btn small-btn" onclick="__lq.cfg(' + t.id + ')">查看 frpc 配置</button><button class="ghost-btn small-btn danger-btn" onclick="__lq.delTunnel(' + t.id + ')">删除隧道</button></div>';
      (t.rules || []).forEach(function (r) {
        var pub = r.type === 'http' ? ('https://' + r.domain) : ((d.server || 'frp.fmjj.top') + ':' + r.remote_port + '（' + r.type.toUpperCase() + '）');
        html += '<div class="rule"><span class="type">' + esc(r.type) + '</span><div class="main"><b>' + esc(r.name) + '</b><span>' + esc(pub) + ' → ' + esc(r.local_ip) + ':' + esc(r.local_port) + '</span></div><button class="ghost-btn small-btn danger-btn" onclick="__lq.delRule(' + r.id + ')">删除</button></div>';
      });
      html += '<div class="add-rule"><div><label>类型</label><select id="rt' + t.id + '" onchange="__lq.ruleType(' + t.id + ')"><option value="http">HTTP 域名</option><option value="tcp">TCP 端口</option><option value="udp">UDP 端口</option></select></div><div><label>名称</label><input id="rn' + t.id + '" placeholder="如：我的世界服 / NAS" /></div><div><label>本机地址</label><input id="ri' + t.id + '" value="127.0.0.1" /></div><div><label>本机端口</label><input id="rp' + t.id + '" type="number" placeholder="25565" /></div><div><label id="rl' + t.id + '">子域名（fmjj.top 下）</label><input id="rd' + t.id + '" placeholder="mygame" /></div><div><button class="primary-btn" style="padding:8px 14px;white-space:nowrap" onclick="__lq.newRule(' + t.id + ')">＋ 添加映射</button></div></div></div>';
    });
    html += '<div class="card"><h3>🐾 怎么用 frpc？</h3><p class="sub">1. 在隧道里添加映射（HTTP 填子域名，如 <code>mygame</code> → <code>mygame.fmjj.top</code>；TCP/UDP 选远程端口，留空自动分配 20000–29999）。<br/>2. 点击「查看 frpc 配置」→ 复制 → 保存为 <code>frpc.toml</code>。<br/>3. 到 <a href="https://github.com/fatedier/frp/releases" target="_blank" rel="noreferrer">frp Releases</a> 下载 frpc，运行 <code>frpc -c frpc.toml</code> → 映射生效，流量直接到你本机的端口。</p></div>';
    $('view').innerHTML = html;
  }

  window.__lq = {
    tab: function (t) { setTab(t); },
    newTunnel: function () { var name = prompt('给隧道起个名字（例如：家里的 NAS）', '我的隧道'); if (name === null) return; api('/api/user/tunnels', { method: 'POST', body: { name: name } }).then(function (d) { state.tunnels = d; renderTunnels(); toast('隧道已创建'); }).catch(function (e) { toast(e.message); }); },
    delTunnel: function (id) { if (!confirm('删除隧道会同时删除它下面的所有映射，确定？')) return; api('/api/user/tunnels/' + id, { method: 'DELETE' }).then(function (d) { state.tunnels = d; renderTunnels(); toast('已删除'); }).catch(function (e) { toast(e.message); }); },
    delRule: function (id) { if (!confirm('删除这条映射？')) return; api('/api/user/rules/' + id, { method: 'DELETE' }).then(function (d) { state.tunnels = d; renderTunnels(); toast('已删除'); }).catch(function (e) { toast(e.message); }); },
    ruleType: function (tid) { var typ = $('rt' + tid).value; $('rl' + tid).textContent = typ === 'http' ? '子域名（fmjj.top 下）' : '远程端口（留空自动）'; $('rd' + tid).placeholder = typ === 'http' ? 'mygame' : '自动'; },
    newRule: function (tid) {
      var typ = $('rt' + tid).value; var body = { type: typ, name: $('rn' + tid).value.trim(), local_ip: $('ri' + tid).value.trim() || '127.0.0.1', local_port: Number($('rp' + tid).value) };
      if (typ === 'http') { body.domain = $('rd' + tid).value.trim(); } else { var rv = $('rd' + tid).value.trim(); if (rv) body.remote_port = Number(rv); }
      if (!body.local_port) { toast('请填写本机端口'); return; }
      api('/api/user/tunnels/' + tid + '/rules', { method: 'POST', body: body }).then(function (d) { state.tunnels = d; renderTunnels(); toast('映射已添加'); }).catch(function (e) { toast(e.message); });
    },
    cfg: function (id) { api('/api/user/tunnels/' + id + '/config').then(function (d) { state.configModal = d.config; $('modalTitle').textContent = 'frpc 配置 · ' + d.name; $('modalBody').textContent = d.config; $('modal').classList.remove('hidden'); }).catch(function (e) { toast(e.message); }); }
  };

  function hideModal() { $('modal').classList.add('hidden'); }
  $('modalClose').onclick = hideModal;
  $('modal').onclick = function (ev) { if (ev.target === $('modal')) hideModal(); };
  $('modalCopy').onclick = function () { if (navigator.clipboard) navigator.clipboard.writeText(state.configModal || '').then(function () { toast('已复制 frpc 配置'); }); };

  /* ============ game ============ */
  function loadGame() {
    Promise.all([api('/api/friends'), api('/api/rooms/mine').catch(function () { return {}; })]).then(function (r) {
      state.friends = r[0] || {}; var room = r[1] && (r[1].room || r[1]); state.room = room && room.code ? room : null; renderGame();
    }).catch(function (e) { $('view').innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; });
  }
  function renderGame() {
    var f = state.friends || {}; var fr = f.friends || []; var incoming = f.incoming || []; var room = state.room;
    var html = '<div class="v-head"><div><h2>🎮 游戏房间</h2><p>《我的世界》联机：建房间 → 发 6 位房间码给朋友 → 一起玩。需要 Windows 客户端。</p></div><a class="ghost-btn" href="/download">下载 LanqiaoPlay.exe</a></div>';
    html += '<div class="card"><h3>我的房间</h3>';
    if (room && !room.closed) {
      html += '<p class="sub">房间码：<b class="mono" style="font-size:20px;letter-spacing:2px;color:#0b7a56">' + esc(room.code || '') + '</b> · ' + esc(room.name || '我的房间') + ' · 成员 ' + esc(room.members || 0) + '/' + esc(room.max_players || 8) + ' · 开放中</p><div class="row"><button class="ghost-btn" onclick="__lq.leaveRoom()">离开房间</button><button class="ghost-btn danger-btn" onclick="__lq.closeRoom()">关闭房间</button></div>';
    } else {
      html += '<p class="sub">你还没有开放中的房间。创建时选一个最多人数；或用朋友给的房间码加入。</p><div class="row"><input id="roomName" placeholder="房间名称（如：周末生存）" style="max-width:220px" /><input id="roomMax" type="number" value="8" style="max-width:90px" /><button class="primary-btn" style="width:auto;padding:10px 18px" onclick="__lq.createRoom()">创建房间</button></div><div class="row" style="margin-top:10px"><input id="joinCode" placeholder="输入 6 位房间码" maxlength="8" style="max-width:180px;text-transform:uppercase" /><button class="ghost-btn" onclick="__lq.joinRoom()">加入房间</button></div>';
    }
    html += '</div>';
    html += '<div class="card"><h3>好友（' + fr.length + '）</h3>';
    if (!fr.length) html += '<div class="empty">还没有好友。在 Windows 客户端「好友」里用好友码互相添加；好友申请会显示在这里。' + (incoming.length ? '（有 ' + incoming.length + ' 个待处理申请）' : '') + '</div>';
    else html += '<div class="row">' + fr.map(function (x) { return '<span class="tag">' + esc(x.nickname || x.email || '') + (x.online ? ' · 在线' : '') + '</span>'; }).join('') + '</div>';
    html += '</div>';
    html += '<div class="card"><h3>🐾 联机步骤</h3><p class="sub">1. 下载并打开 <b>LanqiaoPlay.exe</b> → 登录（同一个账号）→ 记下好友码，加好友。<br/>2. 房主：客户端里创建/查看房间 → 在 Minecraft「对局域网开放」或开专用服（25565）→ 填端口 → 开启中转。好友：用房间码加入 → 连接房间 → 复制 <code>127.0.0.1:端口</code> → Minecraft 多人游戏 → 直接连接。<br/>3. 更多说明见客户端内「怎么联机？」。</p></div>';
    $('view').innerHTML = html;
  }
  window.__lq.createRoom = function () { var name = ($('roomName') && $('roomName').value.trim()) || '我的房间'; var max = Number(($('roomMax') && $('roomMax').value) || 8); api('/api/rooms', { method: 'POST', body: { name: name, max_players: max } }).then(function () { toast('房间已创建'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.joinRoom = function () { var c = ($('joinCode') && $('joinCode').value.trim().toUpperCase()); if (!c) { toast('请输入房间码'); return; } api('/api/rooms/join', { method: 'POST', body: { code: c } }).then(function () { toast('已加入房间'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.leaveRoom = function () { api('/api/rooms/leave', { method: 'POST', body: {} }).then(function () { toast('已离开'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.closeRoom = function () { api('/api/rooms/close', { method: 'POST', body: {} }).then(function () { toast('已关闭'); loadGame(); }).catch(function (e) { toast(e.message); }); };

  /* ============ 音乐电台 ============ */
  function renderMusic() {
    var html = '<div class="v-head"><div><h2>🎵 摸鱼电台</h2><p>全网搜歌（网易云曲库 · 公共接口）→ 点歌直接在线听～ 版权归原作者所有，仅供个人试听。</p></div></div>'
      + '<div class="card"><div class="search-bar"><input id="musicQ" placeholder="搜索歌名 / 歌手，例如：晴天 周杰伦" onkeydown="if(event.key===\'Enter\')__lq.musicSearch()" /><button class="primary-btn" onclick="__lq.musicSearch()">🔍 搜歌</button></div>'
      + '<div id="musicResult" class="media-grid">' + (state.music.list.length ? '' : '<div class="empty">还没搜过歌～ 输入歌名点搜歌试试看 🎧</div>') + '</div></div>';
    $('view').innerHTML = html;
    if (state.music.list.length) paintMusic();
  }
  function paintMusic() {
    var box = $('musicResult'); if (!box) return;
    if (!state.music.list.length) { box.innerHTML = '<div class="empty">没搜到结果，换个关键词试试～</div>'; return; }
    box.innerHTML = state.music.list.map(function (m, i) {
      var cv = fixUrl(m.cover || '');
      return '<div class="media-card" onclick="__lq.playMusic(' + i + ')">' + (cv ? '<img src="' + esc(cv) + '" loading="lazy" alt="" />' : '<div style="aspect-ratio:1/1;display:grid;place-items:center;font-size:40px">🎵</div>') + '<div class="mc-body"><b>' + esc(m.song || '') + '</b><span>' + esc(m.singer || '') + '</span><span class="mc-play">▶ 播放</span></div></div>';
    }).join('');
  }
  window.__lq.musicSearch = function () {
    var q = ($('musicQ') && $('musicQ').value.trim()); if (!q) { toast('先输入歌名或歌手'); return; }
    var box = $('musicResult'); if (box) box.innerHTML = '<div class="empty">搜歌中…</div>';
    api('/api/user/music/search?q=' + encodeURIComponent(q)).then(function (d) { state.music.list = d.items || []; paintMusic(); if (!state.music.list.length) { if (box) box.innerHTML = '<div class="empty">没搜到结果，换个关键词试试～</div>'; } }).catch(function (e) { if (box) box.innerHTML = '<div class="empty">搜索失败：' + esc(e.message) + '</div>'; });
  };
  window.__lq.playMusic = function (i) {
    var m = state.music.list[i]; if (!m) return;
    api('/api/user/music/url?id=' + encodeURIComponent(m.id)).then(function (d) {
      var url = d.url || '';
      if (!url) { url = 'https://music.163.com/song/media/outer/url?id=' + encodeURIComponent(m.id) + '.mp3'; }
      playAudio(url, m.song || d.song || '', m.singer || d.singer || '', fixUrl(m.cover || d.cover || ''));
    }).catch(function (e) { toast('取播放地址失败：' + e.message); });
  };
  function playAudio(url, title, singer, cover) {
    var au = $('audioEl');
    au.src = url; au.play().then(function () { state.music.playing = true; $('mpPlay').textContent = '⏸'; }).catch(function () { toast('这首歌暂时放不了（可能版权受限），换一首试试～'); });
    $('mpTitle').textContent = title || '正在播放'; $('mpSinger').textContent = singer || '';
    if (cover) $('mpCover').src = cover; else $('mpCover').removeAttribute('src');
    $('miniplayer').classList.remove('hidden');
  }
  $('mpPlay').onclick = function () { var au = $('audioEl'); if (au.paused) { au.play(); $('mpPlay').textContent = '⏸'; } else { au.pause(); $('mpPlay').textContent = '▶'; } };
  $('mpClose').onclick = function () { var au = $('audioEl'); au.pause(); $('miniplayer').classList.add('hidden'); };

  /* ============ 追番 / B 站 ============ */
  function renderBili() {
    var html = '<div class="v-head"><div><h2>📺 追番 / B 站</h2><p>站内搜 B 站视频直接看，或输入 BV 号 / 链接开播～ 也可以看看热门。</p></div></div>'
      + '<div class="card"><div class="search-bar"><input id="biliQ" placeholder="搜索 B 站视频，或粘贴 BV 号 / 链接" onkeydown="if(event.key===\'Enter\')__lq.biliGo()" /><button class="primary-btn" onclick="__lq.biliGo()">🔍 搜索 / 播放</button><button class="ghost-btn" onclick="__lq.biliPopular()">🔥 热门</button></div>'
      + '<div id="biliPlayer"></div><div id="biliResult" class="media-grid"></div></div>';
    $('view').innerHTML = html;
    if (state.bili.bvid) paintBiliPlayer();
    if (state.bili.list.length) paintBili();
    else window.__lq.biliPopular();
  }
  function paintBiliPlayer() {
    var box = $('biliPlayer'); if (!box) return;
    box.innerHTML = '<iframe class="bili-frame" src="https://player.bilibili.com/player.html?bvid=' + encodeURIComponent(state.bili.bvid) + '&autoplay=0&danmaku=1&high_quality=1" allowfullscreen="true" scrolling="no" frameborder="0" referrerpolicy="no-referrer"></iframe>';
  }
  function paintBili() {
    var box = $('biliResult'); if (!box) return;
    if (!state.bili.list.length) { box.innerHTML = '<div class="empty">没有结果～</div>'; return; }
    box.innerHTML = state.bili.list.map(function (v) {
      return '<div class="media-card" onclick="__lq.biliPlay(\'' + esc(v.bvid) + '\')">' + (v.pic ? '<img src="' + esc(fixUrl(v.pic)) + '" loading="lazy" alt="" />' : '') + '<div class="mc-body"><b>' + esc(v.title || '') + '</b><span>UP：' + esc(v.author || '') + ' · ' + esc(v.duration || '') + '</span><span class="mc-play">▶ 播放</span></div></div>';
    }).join('');
  }
  window.__lq.biliPlay = function (bvid) { state.bili.bvid = bvid; paintBiliPlayer(); $('biliPlayer').scrollIntoView({ behavior: 'smooth', block: 'start' }); };
  window.__lq.biliGo = function () {
    var q = ($('biliQ') && $('biliQ').value.trim()); if (!q) { toast('输入关键词或 BV 号'); return; }
    var m = q.match(/BV[0-9A-Za-z]{10}/); if (m) { window.__lq.biliPlay(m[0]); return; }
    if (/^bv/i.test(q) && q.length >= 12) { window.__lq.biliPlay(q.slice(0, 12)); return; }
    var box = $('biliResult'); if (box) box.innerHTML = '<div class="empty">搜索中…</div>';
    api('/api/user/bili/search?q=' + encodeURIComponent(q)).then(function (d) { state.bili.list = d.items || []; paintBili(); }).catch(function (e) { if (box) box.innerHTML = '<div class="empty">搜索失败：' + esc(e.message) + '</div>'; });
  };
  window.__lq.biliPopular = function () {
    var box = $('biliResult'); if (box) box.innerHTML = '<div class="empty">加载热门中…</div>';
    api('/api/user/bili/popular').then(function (d) { state.bili.list = d.items || []; paintBili(); }).catch(function (e) { if (box) box.innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; });
  };

  /* ============ profile ============ */
  function renderProfile() {
    var p = state.profile || {}; var u = state.user || {};
    var av = p.avatar_url ? '<img class="avatar-big" src="' + esc(p.avatar_url) + '?t=' + Date.now() + '" />' : '<div class="avatar-big">' + esc((u.nickname || '?').slice(0, 1)) + '</div>';
    $('view').innerHTML = '<div class="v-head"><div><h2>🎀 个人资料</h2><p>头像、昵称、简介会显示在用户端和游戏好友列表里。</p></div></div>'
      + '<div class="card"><div class="avatar-row">' + av + '<div><b>头像</b><p class="sub" style="margin:4px 0 8px">png / jpg / webp，≤ 512KB</p><input type="file" id="avatarFile" accept="image/png,image/jpeg,image/webp" style="max-width:260px" /><button class="ghost-btn small-btn" style="margin-left:8px" onclick="__lq.uploadAvatar()">上传头像</button></div></div></div>'
      + '<div class="card"><h3>基本信息</h3><label>邮箱</label><input value="' + esc(u.email || '') + '" disabled /><label>好友码</label><input value="' + esc(u.friend_code || '') + '" disabled /><label>昵称</label><input id="pfNick" maxlength="20" value="' + esc(u.nickname || '') + '" /><label>简介（≤100 字）</label><textarea id="pfBio" maxlength="100" placeholder="介绍一下你自己 / 你的服务器…">' + esc(p.bio || '') + '</textarea><button class="primary-btn" style="margin-top:16px;max-width:200px" onclick="__lq.saveProfile()">保存资料</button></div>';
  }
  window.__lq.saveProfile = function () { api('/api/user/profile', { method: 'POST', body: { nickname: $('pfNick').value.trim(), bio: $('pfBio').value.trim() } }).then(function (d) { state.profile = d.profile; state.user.nickname = d.profile.nickname; renderMe(); renderProfile(); toast('资料已保存'); }).catch(function (e) { toast(e.message); }); };
  window.__lq.uploadAvatar = function () { var f = $('avatarFile') && $('avatarFile').files && $('avatarFile').files[0]; if (!f) { toast('先选择图片'); return; } if (f.size > 512 * 1024) { toast('图片不能超过 512KB'); return; } var fd = new FormData(); fd.append('file', f); api('/api/user/avatar', { method: 'POST', body: fd }).then(function (d) { state.profile = d.profile; renderMe(); renderProfile(); toast('头像已更新'); }).catch(function (e) { toast(e.message); }); };

  /* ============ boot ============ */
  if (state.token) { bootConsole().catch(function () { state.token = ''; localStorage.removeItem(TOKEN_KEY); showLanding(); }); } else { showLanding(); }
})();

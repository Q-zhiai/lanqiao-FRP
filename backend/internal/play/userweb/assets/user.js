/* 岚桥 · 用户端（play.<域名>）— 登录/注册 + 用户工作台（FRP 隧道 / 游戏房间 / 个人资料） */
(function () {
  'use strict';
  var TOKEN_KEY = 'lq_user_token';
  var state = { token: localStorage.getItem(TOKEN_KEY) || '', user: null, profile: null, tunnels: null, friends: null, room: null, tab: 'overview', configModal: null };

  function $(id) { return document.getElementById(id); }
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]; }); }
  function toast(msg) { var t = $('toast'); t.textContent = msg; t.classList.add('show'); clearTimeout(window.__tt); window.__tt = setTimeout(function () { t.classList.remove('show'); }, 2200); }
  function authMsg(msg, ok) { var el = $('authMsg'); el.textContent = msg || ''; el.className = 'auth-msg' + (ok ? ' ok' : ''); }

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

  /* ---------------- landing ---------------- */
  function showLanding() { $('landing').classList.remove('hidden'); $('console').classList.add('hidden'); hideModal(); }
  function showConsole() { $('landing').classList.add('hidden'); $('console').classList.remove('hidden'); renderMe(); renderTab(state.tab); }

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
    showLanding(); authMsg('已退出登录', true);
  };

  function renderMe() {
    var u = state.user || {}; var p = state.profile || {};
    var av = p.avatar_url || '';
    var html = av ? '<img src="' + esc(av) + '" alt="" />' : '<span class="letter">' + esc((u.nickname || '?').slice(0, 1)) + '</span>';
    html += '<span>' + esc(u.nickname || u.email || '') + '</span>';
    $('meChip').innerHTML = html;
  }

  /* ---------------- console ---------------- */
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
    if (t === 'overview') { v.innerHTML = '<div class="empty">加载中…</div>'; Promise.all([api('/api/user/tunnels'), api('/api/friends'), api('/api/rooms/mine').catch(function () { return {}; })]).then(function (r) {
      state.tunnels = r[0]; state.friends = r[1]; state.room = (r[2] && (r[2].room || r[2])) || null;
      var tuns = state.tunnels.tunnels || []; var rc = 0; tuns.forEach(function (x) { rc += (x.rules || []).length; });
      var fr = (state.friends.friends || []).length;
      var name = (state.user && state.user.nickname) || '朋友';
      v.innerHTML = '<div class="v-head"><div><h2>你好，' + esc(name) + ' 👋</h2><p>这里是你自己的岚桥工作台：FRP 隧道、游戏房间、个人资料。</p></div><a class="ghost-btn" href="/download">下载游戏客户端</a></div>'
        + '<div class="stats"><div class="stat"><span>我的隧道</span><strong>' + tuns.length + '<em> / 2</em></strong></div><div class="stat"><span>映射总数</span><strong>' + rc + '<em> / 20</em></strong></div><div class="stat"><span>好友</span><strong>' + fr + '</strong></div><div class="stat"><span>当前房间</span><strong>' + (state.room && !state.room.closed ? esc(state.room.code) : '—') + '</strong></div></div>'
        + '<div class="card"><h3>快速开始</h3><p class="sub">两种玩法都在这里：</p><div class="row"><button class="ghost-btn" onclick="__lq.tab(\'frp\')">＋ 新建 FRP 隧道</button><button class="ghost-btn" onclick="__lq.tab(\'game\')">进入游戏房间</button><button class="ghost-btn" onclick="__lq.tab(\'profile\')">完善头像和简介</button></div></div>'
        + '<div class="card"><h3>提示</h3><p class="sub">· FRP 隧道：在「我的 FRP 隧道」里创建隧道和映射，把生成的 <code>frpc.toml</code> 放到你自己的电脑/服务器上运行。<br/>· 游戏联机：在「游戏房间」建房或输房间码加入，配合 Windows 客户端 <a href="/download">LanqiaoPlay.exe</a> 使用。</p></div>';
    }).catch(function (e) { v.innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; }); return; }

    if (t === 'frp') { v.innerHTML = '<div class="empty">加载中…</div>'; loadTunnels(); return; }
    if (t === 'game') { v.innerHTML = '<div class="empty">加载中…</div>'; loadGame(); return; }
    if (t === 'profile') { renderProfile(); return; }
  }

  function loadTunnels() {
    api('/api/user/tunnels').then(function (d) { state.tunnels = d; renderTunnels(); }).catch(function (e) { $('view').innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; });
  }

  function renderTunnels() {
    var d = state.tunnels || {}; var tuns = d.tunnels || []; var lim = d.limits || { tunnels: 2, rules_per_tunnel: 10 };
    var html = '<div class="v-head"><div><h2>我的 FRP 隧道</h2><p>每个用户最多 ' + lim.tunnels + ' 个主隧道，每个隧道最多 ' + lim.rules_per_tunnel + ' 条映射 · 节点：' + esc(d.node || '主节点') + ' · 服务端 ' + esc(d.server || '') + ':' + esc(d.server_port || '') + '</p></div><button class="ghost-btn" onclick="__lq.newTunnel()" ' + (tuns.length >= lim.tunnels ? 'disabled' : '') + '>＋ 新建隧道</button></div>';
    if (!tuns.length) html += '<div class="card"><div class="empty">还没有隧道。点右上角「＋ 新建隧道」开始；建好后添加映射，再把「frpc 配置」复制到你自己的机器上运行。</div></div>';
    tuns.forEach(function (t) {
      html += '<div class="tunnel"><div class="tunnel-head"><h4>' + esc(t.name) + '</h4><span class="tag">' + esc(t.node || d.node || '主节点') + '</span><span class="tag off">' + (t.rules || []).length + ' 条映射</span><span class="grow"></span><button class="ghost-btn small-btn" onclick="__lq.cfg(' + t.id + ')">查看 frpc 配置</button><button class="ghost-btn small-btn danger-btn" onclick="__lq.delTunnel(' + t.id + ')">删除隧道</button></div>';
      (t.rules || []).forEach(function (r) {
        var pub = r.type === 'http' ? ('https://' + r.domain) : ((d.server || 'frp.fmjj.top') + ':' + r.remote_port + '（' + r.type.toUpperCase() + '）');
        html += '<div class="rule"><span class="type">' + esc(r.type) + '</span><div class="main"><b>' + esc(r.name) + '</b><span>' + esc(pub) + ' → ' + esc(r.local_ip) + ':' + esc(r.local_port) + '</span></div><button class="ghost-btn small-btn danger-btn" onclick="__lq.delRule(' + r.id + ')">删除</button></div>';
      });
      html += '<div class="add-rule"><div><label>类型</label><select id="rt' + t.id + '" onchange="__lq.ruleType(' + t.id + ')"><option value="http">HTTP 域名</option><option value="tcp">TCP 端口</option><option value="udp">UDP 端口</option></select></div><div><label>名称</label><input id="rn' + t.id + '" placeholder="如：我的世界服 / NAS" /></div><div><label>本机地址</label><input id="ri' + t.id + '" value="127.0.0.1" /></div><div><label>本机端口</label><input id="rp' + t.id + '" type="number" placeholder="25565" /></div><div><label id="rl' + t.id + '">子域名（fmjj.top 下）</label><input id="rd' + t.id + '" placeholder="mygame" /></div><div><button class="primary-btn" style="padding:8px 14px" onclick="__lq.newRule(' + t.id + ')">＋ 添加映射</button></div></div></div>';
    });
    html += '<div class="card"><h3>怎么用 frpc？</h3><p class="sub">1. 在隧道里添加映射（HTTP 填子域名，如 <code>mygame</code> → <code>mygame.fmjj.top</code>；TCP/UDP 选远程端口，留空自动分配 20000–29999）。<br/>2. 点击「查看 frpc 配置」→ 复制 → 保存为 <code>frpc.toml</code>。<br/>3. 到 <a href="https://github.com/fatedier/frp/releases" target="_blank" rel="noreferrer">frp Releases</a> 下载 frpc，运行 <code>frpc -c frpc.toml</code> → 映射生效，流量直接到你本机的端口。</p></div>';
    $('view').innerHTML = html;
  }

  window.__lq = {
    tab: function (t) { setTab(t); },
    newTunnel: function () {
      var name = prompt('给隧道起个名字（例如：家里的 NAS）', '我的隧道');
      if (name === null) return;
      api('/api/user/tunnels', { method: 'POST', body: { name: name } }).then(function (d) { state.tunnels = d; renderTunnels(); toast('隧道已创建'); }).catch(function (e) { toast(e.message); });
    },
    delTunnel: function (id) { if (!confirm('删除隧道会同时删除它下面的所有映射，确定？')) return; api('/api/user/tunnels/' + id, { method: 'DELETE' }).then(function (d) { state.tunnels = d; renderTunnels(); toast('已删除'); }).catch(function (e) { toast(e.message); }); },
    delRule: function (id) { if (!confirm('删除这条映射？')) return; api('/api/user/rules/' + id, { method: 'DELETE' }).then(function (d) { state.tunnels = d; renderTunnels(); toast('已删除'); }).catch(function (e) { toast(e.message); }); },
    ruleType: function (tid) {
      var typ = $('rt' + tid).value; $('rl' + tid).textContent = typ === 'http' ? '子域名（fmjj.top 下）' : '远程端口（留空自动）';
      $('rd' + tid).placeholder = typ === 'http' ? 'mygame' : '自动';
    },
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

  /* ---------------- game ---------------- */
  function loadGame() {
    Promise.all([api('/api/friends'), api('/api/rooms/mine').catch(function () { return {}; })]).then(function (r) {
      state.friends = r[0] || {}; var room = r[1] && (r[1].room || r[1]); state.room = room && room.id ? room : null; renderGame();
    }).catch(function (e) { $('view').innerHTML = '<div class="empty">加载失败：' + esc(e.message) + '</div>'; });
  }

  function renderGame() {
    var f = state.friends || {}; var fr = f.friends || []; var incoming = f.incoming || []; var room = state.room;
    var html = '<div class="v-head"><div><h2>游戏房间</h2><p>《我的世界》联机：建房间 → 发 6 位房间码给朋友 → 一起玩。需要 Windows 客户端。</p></div><a class="ghost-btn" href="/download">下载 LanqiaoPlay.exe</a></div>';
    html += '<div class="card"><h3>我的房间</h3>';
    if (room && !room.closed) {
      html += '<p class="sub">房间码：<b class="mono" style="font-size:20px;letter-spacing:2px;color:#0b7a56">' + esc(room.code || room_id(room)) + '</b> · ' + esc(room.name || '我的房间') + ' · 成员 ' + esc(room.members || 0) + '/' + esc(room.max_players || 8) + ' · ' + (room.closed ? '已关闭' : '开放中') + '</p><div class="row"><button class="ghost-btn" onclick="__lq.leaveRoom()">离开房间</button><button class="ghost-btn danger-btn" onclick="__lq.closeRoom()">关闭房间</button></div>';
    } else {
      html += '<p class="sub">你还没有开放中的房间。创建时选一个最多人数；或用朋友给的房间码加入。</p><div class="row"><input id="roomName" placeholder="房间名称（如：周末生存）" style="max-width:220px" /><input id="roomMax" type="number" value="8" style="max-width:90px" /><button class="primary-btn" style="width:auto;padding:10px 18px" onclick="__lq.createRoom()">创建房间</button></div><div class="row" style="margin-top:10px"><input id="joinCode" placeholder="输入 6 位房间码" maxlength="8" style="max-width:180px;text-transform:uppercase" /><button class="ghost-btn" onclick="__lq.joinRoom()">加入房间</button></div>';
    }
    html += '</div>';
    html += '<div class="card"><h3>好友（' + fr.length + '）</h3>';
    if (!fr.length) html += '<div class="empty">还没有好友。在 Windows 客户端「好友」里用好友码互相添加；好友申请会显示在这里。' + (incoming.length ? '（有 ' + incoming.length + ' 个待处理申请）' : '') + '</div>';
    else html += '<div class="row">' + fr.map(function (x) { return '<span class="tag">' + esc(x.nickname || x.email || '') + (x.online ? ' · 在线' : '') + '</span>'; }).join('') + '</div>';
    html += '</div>';
    html += '<div class="card"><h3>联机步骤</h3><p class="sub">1. 下载并打开 <b>LanqiaoPlay.exe</b> → 登录（同一个账号）→ 记下好友码，加好友。<br/>2. 房主：客户端里创建/查看房间 → 在 Minecraft 「对局域网开放」或开专用服（25565）→ 填端口 → 开启中转。好友：用房间码加入 → 连接房间 → 复制 <code>127.0.0.1:端口</code> → Minecraft 多人游戏 → 直接连接。<br/>3. 更多说明见客户端内「怎么联机？」。</p></div>';
    $('view').innerHTML = html;
  }
  function room_id(r) { return r.code || ''; }

  window.__lq.createRoom = function () {
    var name = ($('roomName') && $('roomName').value.trim()) || '我的房间';
    var max = Number(($('roomMax') && $('roomMax').value) || 8);
    api('/api/rooms', { method: 'POST', body: { name: name, max_players: max } }).then(function () { toast('房间已创建'); loadGame(); }).catch(function (e) { toast(e.message); });
  };
  window.__lq.joinRoom = function () { var c = ($('joinCode') && $('joinCode').value.trim().toUpperCase()); if (!c) { toast('请输入房间码'); return; } api('/api/rooms/join', { method: 'POST', body: { code: c } }).then(function () { toast('已加入房间'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.leaveRoom = function () { api('/api/rooms/leave', { method: 'POST', body: {} }).then(function () { toast('已离开'); loadGame(); }).catch(function (e) { toast(e.message); }); };
  window.__lq.closeRoom = function () { api('/api/rooms/close', { method: 'POST', body: {} }).then(function () { toast('已关闭'); loadGame(); }).catch(function (e) { toast(e.message); }); };

  /* ---------------- profile ---------------- */
  function renderProfile() {
    var p = state.profile || {}; var u = state.user || {};
    var av = p.avatar_url ? '<img class="avatar-big" src="' + esc(p.avatar_url) + '?t=' + Date.now() + '" />' : '<div class="avatar-big">' + esc((u.nickname || '?').slice(0, 1)) + '</div>';
    $('view').innerHTML = '<div class="v-head"><div><h2>个人资料</h2><p>头像、昵称、简介会显示在用户端和游戏好友列表里。</p></div></div>'
      + '<div class="card"><div class="avatar-row">' + av + '<div><b>头像</b><p class="sub" style="margin:4px 0 8px">png / jpg / webp，≤ 512KB</p><input type="file" id="avatarFile" accept="image/png,image/jpeg,image/webp" style="max-width:260px" /><button class="ghost-btn small-btn" style="margin-left:8px" onclick="__lq.uploadAvatar()">上传头像</button></div></div></div>'
      + '<div class="card"><h3>基本信息</h3><label>邮箱</label><input value="' + esc(u.email || '') + '" disabled /><label>好友码</label><input value="' + esc(u.friend_code || '') + '" disabled /><label>昵称</label><input id="pfNick" maxlength="20" value="' + esc(u.nickname || '') + '" /><label>简介（≤100 字）</label><textarea id="pfBio" maxlength="100" placeholder="介绍一下你自己 / 你的服务器…">' + esc(p.bio || '') + '</textarea><button class="primary-btn" style="margin-top:16px;max-width:200px" onclick="__lq.saveProfile()">保存资料</button></div>';
  }
  window.__lq.saveProfile = function () {
    api('/api/user/profile', { method: 'POST', body: { nickname: $('pfNick').value.trim(), bio: $('pfBio').value.trim() } }).then(function (d) {
      state.profile = d.profile; state.user.nickname = d.profile.nickname; renderMe(); renderProfile(); toast('资料已保存');
    }).catch(function (e) { toast(e.message); });
  };
  window.__lq.uploadAvatar = function () {
    var f = $('avatarFile') && $('avatarFile').files && $('avatarFile').files[0];
    if (!f) { toast('先选择图片'); return; }
    if (f.size > 512 * 1024) { toast('图片不能超过 512KB'); return; }
    var fd = new FormData(); fd.append('file', f);
    api('/api/user/avatar', { method: 'POST', body: fd }).then(function (d) { state.profile = d.profile; renderMe(); renderProfile(); toast('头像已更新'); }).catch(function (e) { toast(e.message); });
  };

  /* ---------------- boot ---------------- */
  if (state.token) {
    bootConsole().catch(function () { state.token = ''; localStorage.removeItem(TOKEN_KEY); showLanding(); });
  } else { showLanding(); }
})();

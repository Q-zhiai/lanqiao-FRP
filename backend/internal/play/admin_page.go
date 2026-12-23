package play

// adminPage 是内嵌的单页管理端（无外部依赖，原生 JS）。
const adminPage = `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>岚桥联机 · 管理端</title>
<style>
  :root { --paper:#f3f1ea; --card:#fbfaf6; --ink:#14231d; --green:#1f6f54; --green-dark:#17543f; --lime:#c6f16d; --muted:#65736b; --line:rgba(20,35,29,.12); --danger:#c0392b; }
  * { box-sizing: border-box; }
  body { margin:0; background:var(--paper); color:var(--ink); font-family:"Microsoft YaHei","Segoe UI",system-ui,sans-serif; font-size:14px; }
  .wrap { max-width: 1120px; margin: 0 auto; padding: 26px 20px 60px; }
  header { display:flex; align-items:center; justify-content:space-between; margin-bottom: 18px; }
  h1 { font-size: 21px; margin:0; letter-spacing: .5px; }
  h1 small { font-weight: 400; color: var(--muted); font-size: 12px; margin-left: 8px; }
  .muted { color: var(--muted); font-size: 12px; }
  .card { background: var(--card); border:1px solid var(--line); border-radius: 14px; padding: 18px 20px; margin-bottom: 16px; }
  .card h2 { font-size: 15px; margin: 0 0 12px; display:flex; align-items:center; gap:8px; }
  .grid { display:grid; grid-template-columns: repeat(auto-fit,minmax(140px,1fr)); gap: 10px; }
  .stat { background: rgba(31,111,84,.06); border-radius: 11px; padding: 12px 14px; }
  .stat strong { display:block; font-size: 24px; }
  .stat span { font-size: 11px; color: var(--muted); }
  input, button, textarea { font: inherit; }
  input[type=text], input[type=password], textarea { width:100%; padding: 9px 11px; border:1px solid var(--line); border-radius: 9px; background:#fff; outline:none; }
  input:focus, textarea:focus { border-color: var(--green); }
  button { cursor:pointer; border:1px solid var(--line); background:#fff; border-radius: 8px; padding: 7px 13px; color: var(--ink); }
  button.primary { background: var(--green); border-color: var(--green); color:#fff; }
  button.primary:hover { background: var(--green-dark); }
  button.danger { color: var(--danger); border-color: rgba(192,57,43,.35); }
  button:disabled { opacity:.5; cursor:not-allowed; }
  table { width:100%; border-collapse: collapse; font-size: 13px; }
  th, td { text-align:left; padding: 8px 8px; border-bottom: 1px solid var(--line); vertical-align: middle; }
  th { font-size: 11px; color: var(--muted); font-weight: 600; white-space: nowrap; }
  tr:last-child td { border-bottom: 0; }
  .mono { font-family: Consolas, ui-monospace, monospace; font-size: 12px; }
  .pill { display:inline-block; padding: 1px 7px; border-radius: 999px; font-size: 11px; background: rgba(31,111,84,.1); color: var(--green-dark); }
  .pill.off { background: rgba(20,35,29,.07); color: var(--muted); }
  .pill.danger { background: rgba(192,57,43,.1); color: var(--danger); }
  .row { display:flex; gap: 10px; align-items:center; flex-wrap: wrap; }
  .spacer { flex:1; }
  .login-card { max-width: 420px; margin: 80px auto; }
  .toast { position: fixed; left: 50%; bottom: 26px; transform: translateX(-50%); background:#14231d; color:#fff; padding: 10px 18px; border-radius: 10px; font-size: 13px; opacity: 0; transition: opacity .2s; pointer-events:none; z-index: 50; }
  .toast.show { opacity: 1; }
  .hidden { display: none !important; }
  .upd-form { display:grid; grid-template-columns: 160px 1fr; gap: 10px 12px; align-items: start; margin-bottom: 14px; }
  .upd-form textarea { min-height: 58px; resize: vertical; }
  .tabs { display:flex; gap:6px; margin: 0 0 14px; flex-wrap: wrap; }
  .tabs button { border-radius: 999px; padding: 6px 14px; font-size: 12px; }
  .tabs button.on { background: var(--ink); color:#fff; border-color: var(--ink); }
  @media (max-width: 640px) { .upd-form { grid-template-columns: 1fr; } th:nth-child(3), td:nth-child(3) { display:none; } }
</style>
</head>
<body>
<div class="wrap">
  <header>
    <h1>岚桥联机 <small>LANQIAO PLAY · 管理端</small></h1>
    <div class="row" id="topbar" style="display:none">
      <a class="muted" href="https://frp.fmjj.top" target="_blank" rel="noreferrer">返回岚桥面板</a>
      <button id="refreshBtn" type="button">刷新</button>
      <button id="logoutBtn" type="button">退出登录</button>
    </div>
  </header>

  <div class="card login-card" id="loginView">
    <h2>管理员登录</h2>
    <p class="muted" style="margin:0 0 12px">使用联机服务端管理密码登录（与岚桥面板管理密码相同）。</p>
    <input id="pw" type="password" placeholder="管理密码" autocomplete="current-password" />
    <div class="row" style="margin-top:12px">
      <button id="loginBtn" class="primary" type="button">登录</button>
      <span class="muted" id="loginErr" style="color:var(--danger)"></span>
    </div>
  </div>

  <div id="mainView" class="hidden">
    <div class="card">
      <h2>概览</h2>
      <div class="grid">
        <div class="stat"><strong id="sUsers">–</strong><span>注册用户</span></div>
        <div class="stat"><strong id="sOnline">–</strong><span>当前在线</span></div>
        <div class="stat"><strong id="sRooms">–</strong><span>开放房间</span></div>
        <div class="stat"><strong id="sRelays">–</strong><span>中转中房间</span></div>
        <div class="stat"><strong id="sBanned">–</strong><span>已封禁</span></div>
        <div class="stat"><strong id="sConns">–</strong><span>累计联机连接</span></div>
        <div class="stat"><strong id="sTraffic">–</strong><span>累计中转流量</span></div>
      </div>
      <p class="muted" style="margin:12px 0 0" id="sUpdate">最新客户端版本：—</p>
    </div>

    <div class="tabs">
      <button data-tab="users" class="on" type="button">用户</button>
      <button data-tab="rooms" type="button">房间</button>
      <button data-tab="updates" type="button">客户端更新 / 推送</button>
    </div>

    <div class="card" id="tab-users">
      <div class="row" style="margin-bottom:10px">
        <h2 style="margin:0">用户</h2>
        <span class="spacer"></span>
        <input id="uq" type="text" placeholder="搜索邮箱 / 昵称 / 好友码" style="max-width:260px" />
        <button id="uSearch" type="button">搜索</button>
      </div>
      <div style="overflow-x:auto"><table>
        <thead><tr><th>ID</th><th>邮箱</th><th>昵称</th><th>好友码</th><th>状态</th><th>连接</th><th>中转流量</th><th>建房</th><th>最后活跃</th><th>注册时间</th><th></th></tr></thead>
        <tbody id="userRows"></tbody>
      </table></div>
    </div>

    <div class="card hidden" id="tab-rooms">
      <h2>房间</h2>
      <p class="muted" style="margin-top:-4px">房间码 6 位。中继在线 = 房主的客户端已连上中转服务；关闭房间会断开房内所有连接。</p>
      <div style="overflow-x:auto"><table>
        <thead><tr><th>房间码</th><th>名称</th><th>房主</th><th>人数</th><th>中继</th><th>状态</th><th>创建时间</th><th></th></tr></thead>
        <tbody id="roomRows"></tbody>
      </table></div>
    </div>

    <div class="card hidden" id="tab-updates">
      <h2>上传客户端新版本</h2>
      <p class="muted" style="margin-top:-4px">上传后，点击「推送给在线客户端」——所有在线的客户端会立刻收到更新提示（也可只上传，客户端下次启动时会自动检查到）。</p>
      <div class="upd-form">
        <label class="muted" for="uver">版本号 *</label>
        <input id="uver" type="text" placeholder="例如 v0.1.1" />
        <label class="muted" for="unotes">更新说明</label>
        <textarea id="unotes" placeholder="本次更新内容（可选）"></textarea>
        <label class="muted" for="ufile">客户端文件 *</label>
        <input id="ufile" type="file" accept=".exe,.zip" />
      </div>
      <div class="row">
        <button id="uploadBtn" class="primary" type="button">上传版本</button>
        <span class="muted" id="uploadMsg"></span>
      </div>
      <hr style="border:0;border-top:1px solid var(--line);margin:16px 0" />
      <h2>已上传版本</h2>
      <div style="overflow-x:auto"><table>
        <thead><tr><th>版本</th><th>文件</th><th>大小</th><th>SHA256</th><th>上传时间</th><th></th></tr></thead>
        <tbody id="updRows"></tbody>
      </table></div>
    </div>
  </div>
</div>
<div class="toast" id="toast"></div>
<script>
(function () {
  var TOKEN_KEY = 'lq_play_admin_token';
  var token = sessionStorage.getItem(TOKEN_KEY) || '';
  var tab = 'users';
  var timer = null;

  function $(id) { return document.getElementById(id); }
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
  function toast(msg) { var t = $('toast'); t.textContent = msg; t.classList.add('show'); clearTimeout(t._h); t._h = setTimeout(function () { t.classList.remove('show'); }, 2200); }
  function fmtTime(s) { try { var d = new Date(s); return d.toLocaleString('zh-CN', { hour12: false }); } catch (e) { return s || ''; } }
  function fmtSize(n) { n = Number(n || 0); if (n > 1048576) return (n / 1048576).toFixed(1) + ' MB'; if (n > 1024) return (n / 1024).toFixed(1) + ' KB'; return n + ' B'; }

  async function api(path, opts) {
    opts = opts || {};
    var headers = opts.headers || {};
    if (token) headers['Authorization'] = 'Bearer ' + token;
    if (opts.body && typeof opts.body === 'string') headers['Content-Type'] = 'application/json';
    var res = await fetch(path, { method: opts.method || 'GET', headers: headers, body: opts.body });
    var data = null;
    try { data = await res.json(); } catch (e) { data = null; }
    if (res.status === 401) { token = ''; sessionStorage.removeItem(TOKEN_KEY); showLogin(); throw new Error((data && data.error) || '请重新登录'); }
    if (!res.ok) throw new Error((data && data.error) || ('请求失败 ' + res.status));
    return data;
  }

  function showLogin() { $('loginView').classList.remove('hidden'); $('mainView').classList.add('hidden'); $('topbar').style.display = 'none'; if (timer) { clearInterval(timer); timer = null; } }
  function showMain() { $('loginView').classList.add('hidden'); $('mainView').classList.remove('hidden'); $('topbar').style.display = 'flex'; if (!timer) timer = setInterval(function () { if (document.visibilityState === 'visible') refreshAll(true); }, 15000); refreshAll(); }

  function setTab(t) {
    tab = t;
    Array.prototype.forEach.call(document.querySelectorAll('.tabs button'), function (b) { b.classList.toggle('on', b.getAttribute('data-tab') === t); });
    ['users', 'rooms', 'updates'].forEach(function (k) { $('tab-' + k).classList.toggle('hidden', k !== t); });
    if (t === 'users') loadUsers(); else if (t === 'rooms') loadRooms(); else loadUpdates();
  }

  async function loadOverview() {
    var d = await api('/api/admin/overview');
    $('sUsers').textContent = d.users; $('sOnline').textContent = d.online; $('sRooms').textContent = d.open_rooms;
    $('sRelays').textContent = d.active_relays; $('sBanned').textContent = d.banned;
    $('sConns').textContent = d.connections_total; $('sTraffic').textContent = fmtSize(d.bytes_total);
    $('sUpdate').textContent = d.latest_update ? ('最新客户端版本：' + d.latest_update.version + '（' + fmtTime(d.latest_update.created_at) + '）') : '最新客户端版本：还没有上传过';
  }

  async function loadUsers() {
    var q = $('uq').value.trim();
    var d = await api('/api/admin/users?q=' + encodeURIComponent(q));
    var html = '';
    d.users.forEach(function (u) {
      html += '<tr><td class="mono">' + u.id + '</td><td class="mono">' + esc(u.email) + '</td><td>' + esc(u.nickname) + '</td><td class="mono">' + esc(u.friend_code) + '</td><td>' +
        (u.banned ? '<span class="pill danger">已封禁</span>' : (u.online ? '<span class="pill">在线</span>' : '<span class="pill off">离线</span>')) +
        '</td><td title="联机连接 ' + u.connections + ' 次 / 作为房主被连 ' + u.connections_served + ' 次">' + u.connections + ' <span class="muted">/ ' + u.connections_served + '</span></td>' +
        '<td title="上传 ' + fmtSize(u.bytes_up) + ' · 下载 ' + fmtSize(u.bytes_down) + (u.bytes_served ? ' · 作为房主转发 ' + fmtSize(u.bytes_served) : '') + '">' + fmtSize(u.bytes_total) + '</td>' +
        '<td>' + u.rooms_created + '</td><td class="muted">' + (u.last_seen ? esc(fmtTime(u.last_seen)) : '—') + '</td>' +
        '<td class="muted">' + esc(fmtTime(u.created_at)) + '</td><td><button type="button" class="' + (u.banned ? '' : 'danger') + '" onclick="window.__lqBan(' + u.id + ',' + (!u.banned) + ')">' + (u.banned ? '解封' : '封禁') + '</button></td></tr>';
    });
    $('userRows').innerHTML = html || '<tr><td colspan="11" class="muted">暂无用户</td></tr>';
  }

  async function loadRooms() {
    var d = await api('/api/admin/rooms');
    var html = '';
    d.rooms.forEach(function (r) {
      html += '<tr><td class="mono"><b>' + esc(r.code) + '</b></td><td>' + esc(r.name) + '</td><td>' + esc(r.host_nickname || '') + ' <span class="muted">' + esc(r.host_email || '') + '</span></td><td>' + r.members + '/' + r.max_players + '</td><td>' +
        (r.relay_online ? '<span class="pill">在线</span>' : '<span class="pill off">离线</span>') +
        '</td><td>' + (r.closed ? '<span class="pill off">已关闭</span>' : '<span class="pill">开放中</span>') + '</td><td class="muted">' + esc(fmtTime(r.created_at)) + '</td><td>' +
        (r.closed ? '' : '<button type="button" class="danger" onclick="window.__lqCloseRoom(\'' + esc(r.code) + '\')">关闭</button>') + '</td></tr>';
    });
    $('roomRows').innerHTML = html || '<tr><td colspan="8" class="muted">暂无房间</td></tr>';
  }

  async function loadUpdates() {
    var d = await api('/api/admin/updates');
    var html = '';
    d.updates.forEach(function (u, i) {
      html += '<tr><td><b>' + esc(u.version) + '</b>' + (i === 0 ? ' <span class="pill">最新</span>' : '') + '</td><td class="mono">' + esc(u.file_name) + '</td><td>' + fmtSize(u.size) + '</td><td class="mono" title="' + esc(u.sha256) + '">' + esc((u.sha256 || '').slice(0, 12)) + '…</td><td class="muted">' + esc(fmtTime(u.created_at)) + '</td><td><button type="button" class="primary" onclick="window.__lqPush()">推送给在线客户端</button></td></tr>';
    });
    $('updRows').innerHTML = html || '<tr><td colspan="6" class="muted">还没有上传过客户端版本</td></tr>';
  }

  window.__lqBan = async function (id, ban) {
    try { await api('/api/admin/users/' + id + '/ban', { method: 'POST', body: JSON.stringify({ banned: ban }) }); toast(ban ? '已封禁' : '已解封'); loadUsers(); loadOverview(); } catch (e) { toast(e.message); }
  };
  window.__lqCloseRoom = async function (code) {
    if (!confirm('确定关闭房间 ' + code + ' 吗？房内所有连接会被断开。')) return;
    try { await api('/api/admin/rooms/' + encodeURIComponent(code) + '/close', { method: 'POST' }); toast('房间已关闭'); loadRooms(); loadOverview(); } catch (e) { toast(e.message); }
  };
  window.__lqPush = async function () {
    if (!confirm('把最新版本推送给所有在线客户端？')) return;
    try { var r = await api('/api/admin/updates/push', { method: 'POST' }); toast('已推送给 ' + r.pushed + ' 个在线连接（' + r.version + '）'); } catch (e) { toast(e.message); }
  };

  async function refreshAll(silent) {
    try { await loadOverview(); if (tab === 'users') await loadUsers(); else if (tab === 'rooms') await loadRooms(); else await loadUpdates(); }
    catch (e) { if (!silent) toast(e.message); }
  }

  $('loginBtn').onclick = async function () {
    $('loginErr').textContent = '';
    try {
      var r = await fetch('/api/admin/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ password: $('pw').value }) });
      var d = await r.json().catch(function () { return {}; });
      if (!r.ok) { $('loginErr').textContent = d.error || '登录失败'; return; }
      token = d.token; sessionStorage.setItem(TOKEN_KEY, token); $('pw').value = ''; showMain(); setTab('users');
    } catch (e) { $('loginErr').textContent = '网络错误：' + e.message; }
  };
  $('pw').addEventListener('keydown', function (e) { if (e.key === 'Enter') $('loginBtn').click(); });
  $('logoutBtn').onclick = function () { token = ''; sessionStorage.removeItem(TOKEN_KEY); showLogin(); };
  $('refreshBtn').onclick = function () { refreshAll(); };
  Array.prototype.forEach.call(document.querySelectorAll('.tabs button'), function (b) { b.onclick = function () { setTab(b.getAttribute('data-tab')); }; });
  $('uSearch').onclick = loadUsers;
  $('uq').addEventListener('keydown', function (e) { if (e.key === 'Enter') loadUsers(); });

  $('uploadBtn').onclick = async function () {
    var f = $('ufile').files[0];
    var ver = $('uver').value.trim();
    $('uploadMsg').textContent = '';
    if (!ver) { $('uploadMsg').textContent = '请填写版本号'; return; }
    if (!f) { $('uploadMsg').textContent = '请选择客户端文件'; return; }
    var fd = new FormData();
    fd.append('version', ver); fd.append('notes', $('unotes').value); fd.append('file', f);
    $('uploadBtn').disabled = true; $('uploadMsg').textContent = '上传中…';
    try {
      var r = await fetch('/api/admin/updates', { method: 'POST', headers: { 'Authorization': 'Bearer ' + token }, body: fd });
      var d = await r.json().catch(function () { return {}; });
      if (!r.ok) throw new Error(d.error || ('上传失败 ' + r.status));
      $('uploadMsg').textContent = '上传成功：' + d.version + '（' + fmtSize(d.size) + '）';
      $('uver').value = ''; $('unotes').value = ''; $('ufile').value = '';
      toast('新版本已上传');
      loadUpdates(); loadOverview();
    } catch (e) { $('uploadMsg').textContent = e.message; }
    finally { $('uploadBtn').disabled = false; }
  };

  if (token) { showMain(); setTab('users'); } else { showLogin(); }
})();
</script>
</body>
</html>`

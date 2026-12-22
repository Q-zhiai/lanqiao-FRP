/* 岚桥联机 Windows 客户端 · 渲染进程逻辑（原生 JS） */
let BASE = 'https://play.fmjj.top';
const $ = (id) => document.getElementById(id);
const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

let token = localStorage.getItem('lq_play_token') || '';
let me = null;
let friendsData = { friends: [], incoming: [], outgoing: [] };
let room = null;
let currentTab = 'friends';
let relayEvt = { state: 'stopped' };
let pendingUpdate = null;
let appVersion = '0.1.0';
let pollTimer = null;
let presenceState = 'offline';
let busy = false;

function toast(msg) {
  const t = $('toast');
  t.textContent = msg;
  t.classList.add('show');
  clearTimeout(t._h);
  t._h = setTimeout(() => t.classList.remove('show'), 2600);
}

async function api(path, opts = {}) {
  const headers = {};
  if (token) headers.Authorization = 'Bearer ' + token;
  if (opts.body && typeof opts.body === 'string') headers['Content-Type'] = 'application/json';
  let res;
  try {
    res = await fetch(BASE + path, { method: opts.method || 'GET', headers, body: opts.body });
  } catch (e) {
    throw new Error('网络连接失败，请检查网络后重试');
  }
  let data = null;
  try { data = await res.json(); } catch (e) { data = null; }
  if (res.status === 401 && token) {
    // 会话失效
    doLogout();
    throw new Error((data && data.error) || '登录已失效，请重新登录');
  }
  if (!res.ok) throw new Error((data && data.error) || ('请求失败（' + res.status + '）'));
  return data;
}

function setAuthMsg(msg, ok) {
  const el = $('authMsg');
  el.textContent = msg || '';
  el.classList.toggle('ok', Boolean(ok));
}

function showAuth() {
  $('mainView').classList.add('hidden');
  $('authView').classList.remove('hidden');
  clearInterval(pollTimer); pollTimer = null;
  window.lq.presenceDisconnect().catch(() => {});
}

function showMain() {
  $('authView').classList.add('hidden');
  $('mainView').classList.remove('hidden');
}

function doLogout() {
  token = '';
  localStorage.removeItem('lq_play_token');
  me = null; room = null; friendsData = { friends: [], incoming: [], outgoing: [] };
  relayEvt = { state: 'stopped' };
  window.lq.roomStop().catch(() => {});
  window.lq.presenceDisconnect().catch(() => {});
  showAuth();
  setAuthMsg('', false);
  $('loginPassword').value = '';
}

/* ---------------- auth ---------------- */

$('tabLogin').onclick = () => {
  $('tabLogin').classList.add('on'); $('tabRegister').classList.remove('on');
  $('loginForm').classList.remove('hidden'); $('registerForm').classList.add('hidden');
  setAuthMsg('', false);
};
$('tabRegister').onclick = () => {
  $('tabRegister').classList.add('on'); $('tabLogin').classList.remove('on');
  $('registerForm').classList.remove('hidden'); $('loginForm').classList.add('hidden');
  setAuthMsg('', false);
};

$('loginForm').addEventListener('submit', async (e) => {
  e.preventDefault();
  const email = $('loginEmail').value.trim();
  const password = $('loginPassword').value;
  setAuthMsg('', false);
  $('loginBtn').disabled = true; $('loginBtn').textContent = '登录中…';
  try {
    const d = await api('/api/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) });
    token = d.token; localStorage.setItem('lq_play_token', token);
    await startSession();
  } catch (err) { setAuthMsg(err.message); }
  finally { $('loginBtn').disabled = false; $('loginBtn').textContent = '登录'; }
});

$('registerForm').addEventListener('submit', async (e) => {
  e.preventDefault();
  const email = $('regEmail').value.trim();
  const nickname = $('regNickname').value.trim();
  const password = $('regPassword').value;
  const password2 = $('regPassword2').value;
  const code = $('regCode').value.trim();
  setAuthMsg('', false);
  if (password !== password2) { setAuthMsg('两次输入的密码不一致'); return; }
  if (password.length < 8) { setAuthMsg('密码长度至少 8 位'); return; }
  $('registerBtn').disabled = true; $('registerBtn').textContent = '注册中…';
  try {
    const d = await api('/api/auth/register', { method: 'POST', body: JSON.stringify({ email, password, nickname, code }) });
    token = d.token; localStorage.setItem('lq_play_token', token);
    await startSession();
  } catch (err) { setAuthMsg(err.message); }
  finally { $('registerBtn').disabled = false; $('registerBtn').textContent = '注册并登录'; }
});

$('sendCodeBtn').onclick = async () => {
  const email = $('regEmail').value.trim();
  if (!email) { setAuthMsg('先填写邮箱，再点发送验证码'); return; }
  $('sendCodeBtn').disabled = true; $('sendCodeBtn').textContent = '发送中…';
  try {
    await api('/api/auth/send-code', { method: 'POST', body: JSON.stringify({ email }) });
    setAuthMsg('验证码已发送到邮箱，请查收（10 分钟内有效）', true);
  } catch (err) { setAuthMsg(err.message); }
  finally { $('sendCodeBtn').disabled = false; $('sendCodeBtn').textContent = '发送验证码'; }
};

/* ---------------- session ---------------- */

async function startSession() {
  const d = await api('/api/me');
  me = d.user;
  $('meBox').innerHTML = '<b>' + esc(me.nickname) + '</b><span class="code">' + esc(me.friend_code) + '</span>';
  $('myCode').textContent = me.friend_code;
  showMain();
  await refreshFriends();
  await refreshRoom();
  window.lq.presenceConnect(token).then(() => {}).catch(() => {});
  if (!pollTimer) pollTimer = setInterval(() => { if (token) { refreshFriends().catch(() => {}); refreshRoom().catch(() => {}); } }, 5000);
  await checkUpdate();
}

async function refreshFriends() {
  friendsData = await api('/api/friends');
  renderFriends();
}

function renderFriends() {
  const d = friendsData;
  $('friendCount').textContent = d.friends.length;
  $('myCode').textContent = me ? me.friend_code : '------';
  // incoming
  if (d.incoming.length) {
    $('incomingBox').innerHTML = '<div class="requests-title">收到的好友申请</div>' + d.incoming.map((r) =>
      '<div class="request-item"><div class="who"><div class="nick">' + esc(r.user.nickname) + '</div><div class="meta">' + esc(r.user.email) + ' · 好友码 ' + esc(r.user.friend_code) + '</div></div>' +
      '<button class="btn primary small" data-accept="' + r.request_id + '">接受</button>' +
      '<button class="btn ghost small" data-reject="' + r.request_id + '">拒绝</button></div>').join('');
  } else $('incomingBox').innerHTML = '';
  if (d.outgoing.length) {
    $('outgoingBox').innerHTML = '<div class="requests-title">我发出的申请（等待对方同意）</div>' + d.outgoing.map((r) =>
      '<div class="request-item"><div class="who"><div class="nick">' + esc(r.user.nickname) + '</div><div class="meta">' + esc(r.user.email) + ' · 好友码 ' + esc(r.user.friend_code) + '</div></div></div>').join('');
  } else $('outgoingBox').innerHTML = '';
  // friends
  if (!d.friends.length) {
    $('friendsList').innerHTML = '<div class="empty">还没有好友。把你的好友码发给朋友，或者在上面输入对方的好友码添加。</div>';
  } else {
    $('friendsList').innerHTML = d.friends.map((f) =>
      '<div class="friend-item"><span class="dot' + (f.online ? ' on' : '') + '"></span><div class="who"><div class="nick">' + esc(f.nickname) + '</div><div class="meta">' + esc(f.email) + ' · 好友码 ' + esc(f.friend_code) + '</div></div>' +
      '<span class="badge' + (f.online ? '' : ' off') + '">' + (f.online ? '在线' : '离线') + '</span>' +
      '<button class="btn ghost small danger" data-unfriend="' + f.id + '" data-name="' + esc(f.nickname) + '">删除</button></div>').join('');
  }
}

$('friendsList').addEventListener('click', async (e) => {
  const b = e.target.closest('[data-unfriend]');
  if (!b) return;
  if (!confirm('确定删除好友「' + b.dataset.name + '」吗？')) return;
  try { await api('/api/friends/' + b.dataset.unfriend, { method: 'DELETE' }); toast('已删除好友'); await refreshFriends(); }
  catch (err) { toast(err.message); }
});

$('incomingBox').addEventListener('click', async (e) => {
  const acc = e.target.closest('[data-accept]');
  const rej = e.target.closest('[data-reject]');
  if (!acc && !rej) return;
  try {
    await api('/api/friends/respond', { method: 'POST', body: JSON.stringify({ request_id: Number((acc || rej).dataset.accept || (acc || rej).dataset.reject), accept: Boolean(acc) }) });
    toast(acc ? '已添加好友' : '已拒绝');
    await refreshFriends();
  } catch (err) { toast(err.message); }
});

$('addFriendBtn').onclick = async () => {
  const code = $('friendCodeInput').value.trim();
  if (!code) { toast('请输入好友码或邮箱'); return; }
  try {
    const r = await api('/api/friends/request', { method: 'POST', body: JSON.stringify({ code }) });
    $('friendCodeInput').value = '';
    toast(r.auto_accepted ? '对方也向你发过申请，已直接成为好友' : '好友申请已发送');
    await refreshFriends();
  } catch (err) { toast(err.message); }
};
$('friendCodeInput').addEventListener('keydown', (e) => { if (e.key === 'Enter') $('addFriendBtn').click(); });

/* ---------------- room ---------------- */

async function refreshRoom() {
  const d = await api('/api/rooms/mine');
  const wasIn = Boolean(room);
  room = d.room || null;
  if (!room && wasIn) {
    window.lq.roomStop().catch(() => {});
    relayEvt = { state: 'stopped' };
  }
  renderRoom();
}

function relayLabel() {
  switch (relayEvt.state) {
    case 'online': return { text: relayEvt.mode === 'host' ? '中转已开启，等待好友连接…' : '已连接房间中转，可以把上面的地址填进 Minecraft 了', cls: 'ok' };
    case 'host_ready': return { text: '已连接房间中转（房主中转在线）', cls: 'ok' };
    case 'host_gone': return { text: '房主的中转还没开（或已断线），等房主点“开启中转”…', cls: 'err' };
    case 'connecting': return { text: '正在连接中转服务器…', cls: '' };
    case 'ended': return { text: '房间已结束：' + (relayEvt.reason || ''), cls: 'err' };
    case 'error': return { text: relayEvt.message || '中继出错', cls: 'err' };
    default: return { text: '', cls: '' };
  }
}

function renderRelay() {
  if (!room) return;
  const isHost = me && room.host_id === me.id;
  const st = relayLabel();
  if (isHost) {
    $('hostRelayBox').classList.remove('hidden'); $('memberRelayBox').classList.add('hidden');
    $('relayTitle').textContent = '联机中转（房主）';
    $('hostRelayStatus').textContent = st.text;
    $('hostRelayStatus').className = 'relay-status ' + st.cls;
    const on = relayEvt.state === 'online' || relayEvt.state === 'connecting';
    $('hostStartBtn').classList.toggle('hidden', on);
    $('hostStopBtn').classList.toggle('hidden', !on);
    $('hostStartBtn').disabled = relayEvt.state === 'connecting';
    $('hostPortInput').disabled = on;
  } else {
    $('hostRelayBox').classList.add('hidden'); $('memberRelayBox').classList.remove('hidden');
    $('relayTitle').textContent = '联机中转（成员）';
    $('memberRelayStatus').textContent = st.text;
    $('memberRelayStatus').className = 'relay-status ' + st.cls;
    const started = relayEvt.state === 'online' || relayEvt.state === 'host_ready' || relayEvt.state === 'host_gone' || relayEvt.state === 'connecting';
    $('memberStartBtn').classList.toggle('hidden', started);
    $('memberStopBtn').classList.toggle('hidden', !started);
    $('memberPortInput').disabled = started;
    if (relayEvt.port) {
      $('connectBox').classList.remove('hidden');
      $('connectAddr').textContent = '127.0.0.1:' + relayEvt.port;
    } else {
      $('connectBox').classList.add('hidden');
    }
    if (relayEvt.state === 'host_gone') {
      $('connectBox').classList.add('hidden');
    }
  }
}

function renderRoom() {
  if (!room) {
    $('noRoomBox').classList.remove('hidden');
    $('inRoomBox').classList.add('hidden');
    return;
  }
  $('noRoomBox').classList.add('hidden');
  $('inRoomBox').classList.remove('hidden');
  $('roomCode').textContent = room.code;
  $('roomMeta').textContent = '「' + room.name + '」· ' + room.members.length + '/' + room.max_players + ' 人 · 游戏：Minecraft Java 版';
  const isHost = me && room.host_id === me.id;
  $('copyRoomCodeBtn').classList.remove('hidden');
  $('closeRoomBtn').classList.toggle('hidden', !isHost);
  // members
  $('memberCount').textContent = room.members.length;
  $('membersList').innerHTML = room.members.map((m) =>
    '<div class="member-item"><span class="dot' + (m.online ? ' on' : '') + '"></span><div class="who"><div class="nick">' + esc(m.nickname || m.email) + (m.is_host ? '<span class="badge">房主</span>' : '') + '</div><div class="meta">' + esc(m.email) + ' · ' + (m.online ? '在线' : '离线') + '</div></div>' +
    (isHost && !m.is_host ? '<button class="btn ghost small danger" data-kick="' + m.id + '" data-name="' + esc(m.nickname || m.email) + '">移出</button>' : '') + '</div>').join('');
  renderRelay();
}

$('membersList').addEventListener('click', async (e) => {
  const b = e.target.closest('[data-kick]');
  if (!b || !room) return;
  if (!confirm('把「' + b.dataset.name + '」移出房间？')) return;
  try { await api('/api/rooms/kick', { method: 'POST', body: JSON.stringify({ code: room.code, user_id: Number(b.dataset.kick) }) }); toast('已移出'); await refreshRoom(); }
  catch (err) { toast(err.message); }
});

$('createRoomBtn').onclick = async () => {
  try {
    const name = $('roomNameInput').value.trim();
    const max = Number($('roomMaxSelect').value) || 8;
    const d = await api('/api/rooms', { method: 'POST', body: JSON.stringify({ name, max_players: max }) });
    room = d.room; relayEvt = { state: 'stopped' }; renderRoom();
    toast('房间已创建：' + room.code);
  } catch (err) { toast(err.message); }
};
$('joinRoomBtn').onclick = async () => {
  const code = $('joinCodeInput').value.trim().toUpperCase();
  if (!code) { toast('请输入房间码'); return; }
  try {
    const d = await api('/api/rooms/join', { method: 'POST', body: JSON.stringify({ code }) });
    room = d.room; relayEvt = { state: 'stopped' }; $('joinCodeInput').value = ''; renderRoom();
    toast('已加入房间');
  } catch (err) { toast(err.message); }
};
$('joinCodeInput').addEventListener('keydown', (e) => { if (e.key === 'Enter') $('joinRoomBtn').click(); });

$('leaveRoomBtn').onclick = async () => {
  if (!room) return;
  if (!confirm('确定离开房间吗？')) return;
  try { await api('/api/rooms/leave', { method: 'POST', body: JSON.stringify({ code: room.code }) }); window.lq.roomStop().catch(() => {}); relayEvt = { state: 'stopped' }; room = null; renderRoom(); toast('已离开房间'); }
  catch (err) { toast(err.message); }
};
$('closeRoomBtn').onclick = async () => {
  if (!room) return;
  if (!confirm('解散房间？房内所有成员都会被断开。')) return;
  try { await api('/api/rooms/close', { method: 'POST', body: JSON.stringify({ code: room.code }) }); window.lq.roomStop().catch(() => {}); relayEvt = { state: 'stopped' }; room = null; renderRoom(); toast('房间已解散'); }
  catch (err) { toast(err.message); }
};

$('hostStartBtn').onclick = async () => {
  if (!room) return;
  const port = Number($('hostPortInput').value);
  if (!port || port < 1 || port > 65535) { toast('请输入正确的 Minecraft 端口（1–65535）'); return; }
  localStorage.setItem('lq_play_host_port', String(port));
  relayEvt = { state: 'connecting', mode: 'host' }; renderRelay();
  await window.lq.hostStart({ token, room: room.code, port });
};
$('hostStopBtn').onclick = async () => { await window.lq.roomStop(); relayEvt = { state: 'stopped' }; renderRelay(); };

$('memberStartBtn').onclick = async () => {
  if (!room) return;
  const port = Number($('memberPortInput').value) || 25565;
  localStorage.setItem('lq_play_member_port', String(port));
  relayEvt = { state: 'connecting', mode: 'member' }; renderRelay();
  await window.lq.memberStart({ token, room: room.code, port });
};
$('memberStopBtn').onclick = async () => { await window.lq.roomStop(); relayEvt = { state: 'stopped' }; renderRelay(); };

$('copyRoomCodeBtn').onclick = () => { if (room) copy(room.code, '已复制房间码'); };
$('copyCodeBtn').onclick = () => { if (me) copy(me.friend_code, '已复制好友码'); };
$('copyAddrBtn').onclick = () => { if (relayEvt.port) copy('127.0.0.1:' + relayEvt.port, '已复制地址'); };

async function copy(text, okMsg) {
  try { await navigator.clipboard.writeText(text); toast(okMsg || '已复制'); }
  catch (e) {
    const ta = document.createElement('textarea'); ta.value = text; document.body.appendChild(ta); ta.select();
    try { document.execCommand('copy'); toast(okMsg || '已复制'); } catch (_) { toast('复制失败，请手动选择复制'); }
    ta.remove();
  }
}

/* ---------------- tabs ---------------- */

function setTab(tab) {
  currentTab = tab;
  document.querySelectorAll('.sidenav button[data-tab]').forEach((b) => b.classList.toggle('on', b.dataset.tab === tab));
  $('friendsSection').classList.toggle('hidden', tab !== 'friends');
  $('roomSection').classList.toggle('hidden', tab !== 'room');
  if (tab === 'room') refreshRoom().catch(() => {});
  if (tab === 'friends') refreshFriends().catch(() => {});
}
document.querySelectorAll('.sidenav button[data-tab]').forEach((b) => { b.onclick = () => setTab(b.dataset.tab); });

/* ---------------- update ---------------- */

function cmpVersion(a, b) {
  const pa = String(a || '').replace(/^v/i, '').split('.').map((x) => parseInt(x, 10) || 0);
  const pb = String(b || '').replace(/^v/i, '').split('.').map((x) => parseInt(x, 10) || 0);
  for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
    const x = pa[i] || 0, y = pb[i] || 0;
    if (x !== y) return x > y ? 1 : -1;
  }
  return 0;
}

function showUpdateModal(info) {
  pendingUpdate = info;
  $('updateVer').textContent = info.version || '';
  $('updateNotes').textContent = info.notes || '（本次更新没有写说明）';
  $('updateStatus').textContent = '';
  $('updateNowBtn').disabled = false;
  $('updateModal').classList.remove('hidden');
}

function handleUpdate(info) {
  if (!info) return;
  if (cmpVersion(info.version, appVersion) <= 0) return; // 已是最新
  pendingUpdate = info;
  $('updateBannerText').textContent = '发现新版本 ' + info.version + '，建议更新后获得更稳定的联机体验。';
  $('updateBanner').classList.remove('hidden');
  showUpdateModal(info);
}

async function checkUpdate() {
  try {
    const r = await window.lq.checkUpdate();
    if (r && r.ok && r.update) handleUpdate(r.update);
  } catch (e) {}
}

$('updateLaterBtn').onclick = () => { $('updateModal').classList.add('hidden'); };
$('updateBannerBtn').onclick = () => { if (pendingUpdate) showUpdateModal(pendingUpdate); };
$('updateBannerDismiss').onclick = () => { $('updateBanner').classList.add('hidden'); };
$('updateNowBtn').onclick = async () => {
  if (!pendingUpdate) return;
  const btn = $('updateNowBtn'); btn.disabled = true;
  $('updateStatus').textContent = '正在下载更新（约十几 MB，请稍候）…';
  try {
    const r = await window.lq.applyUpdate(pendingUpdate);
    if (r && r.ok) {
      if (r.applied) { $('updateStatus').textContent = '下载完成，正在安装并重启客户端…'; }
      else { $('updateStatus').textContent = '已下载到：' + r.file + '，已为你打开，按提示安装即可。'; }
    } else { $('updateStatus').textContent = '更新失败：' + (r && r.error ? r.error : '未知错误'); btn.disabled = false; }
  } catch (e) { $('updateStatus').textContent = '更新失败：' + e.message; btn.disabled = false; }
};

/* ---------------- help ---------------- */

$('linkHelp').onclick = (e) => { e.preventDefault(); $('helpModal').classList.remove('hidden'); };
$('helpCloseBtn').onclick = () => $('helpModal').classList.add('hidden');
$('linkPanel').onclick = (e) => { e.preventDefault(); window.lq.openUrl('https://frp.fmjj.top'); };

/* ---------------- events from main ---------------- */

window.lq.onEvent((evt) => {
  if (!evt) return;
  if (evt.type === 'presence') {
    presenceState = evt.state;
    $('presencePill').classList.toggle('on', presenceState === 'online');
    $('presenceText').textContent = presenceState === 'online' ? '在线' : (presenceState === 'offline' ? '离线' : '连接中…');
  } else if (evt.type === 'presence-event') {
    const m = evt.event || {};
    if (m.t === 'update') { handleUpdate(m.update); }
    else if (['friend_request', 'friend_accepted', 'friend_presence'].includes(m.t)) { if (token) refreshFriends().catch(() => {}); }
    else if (['room_updated', 'room_closed', 'kicked'].includes(m.t)) {
      if (m.t === 'kicked') toast(m.reason || '你已被移出房间');
      if (m.t === 'room_closed') toast('房间已关闭');
      if (token) refreshRoom().catch(() => {});
    }
  } else if (evt.type === 'relay') {
    relayEvt = evt;
    if (token) renderRelay();
    if (evt.state === 'ended') { toast('房间已结束：' + (evt.reason || '')); refreshRoom().catch(() => {}); }
  }
});

/* ---------------- boot ---------------- */

(async () => {
  try {
    const info = await window.lq.info();
    appVersion = info.version || '0.1.0';
    if (info.base) BASE = info.base;
    $('verAuth').textContent = appVersion; $('verMain').textContent = appVersion;
  } catch (e) {}
  $('hostPortInput').value = localStorage.getItem('lq_play_host_port') || '25565';
  $('memberPortInput').value = localStorage.getItem('lq_play_member_port') || '25565';
  if (token) {
    try { await startSession(); } catch (e) { doLogout(); }
  } else {
    showAuth();
  }
})();

// 岚桥联机 Windows 客户端 · Electron 主进程
// 负责：在线状态/更新通知（WebSocket）、房间流量中转（房主/成员）、客户端自更新。
const { app, BrowserWindow, ipcMain, dialog, shell, net } = require('electron');
const path = require('node:path');
const fs = require('node:fs');
const crypto = require('node:crypto');
const netlib = require('node:net');
const { spawn } = require('node:child_process');
const WebSocket = require('ws');

const BASE = (process.env.LQ_PLAY_BASE || 'https://play.fmjj.top').replace(/\/$/, '');
const WS_BASE = BASE.replace(/^http/, 'ws');

let win = null;
let quitting = false;

function emit(evt) {
  if (win && !win.isDestroyed()) win.webContents.send('lq-event', evt);
}

function createWindow() {
  win = new BrowserWindow({
    width: 1120, height: 780, minWidth: 900, minHeight: 620,
    title: '岚桥联机', icon: path.join(__dirname, 'assets', 'icon.png'),
    backgroundColor: '#0f211b', show: false,
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true, nodeIntegration: false, sandbox: true },
  });
  win.setMenuBarVisibility(false);
  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));
  win.once('ready-to-show', () => win.show());
  win.webContents.setWindowOpenHandler(({ url }) => { if (/^https?:/i.test(url)) shell.openExternal(url); return { action: 'deny' }; });
  win.on('closed', () => { win = null; });
}

// ---------- presence / notifications ----------
let presenceToken = null;
let presenceWS = null;
let presenceTimer = null;

function openPresence() {
  if (!presenceToken) return;
  try {
    const ws = new WebSocket(WS_BASE + '/ws?token=' + encodeURIComponent(presenceToken));
    presenceWS = ws;
    ws.on('open', () => emit({ type: 'presence', state: 'online' }));
    ws.on('message', (data) => {
      let m; try { m = JSON.parse(data.toString()); } catch { return; }
      if (m.t === 'hello') return;
      emit({ type: 'presence-event', event: m });
    });
    ws.on('close', () => {
      if (presenceWS === ws) {
        presenceWS = null;
        emit({ type: 'presence', state: 'offline' });
        if (presenceToken) { clearTimeout(presenceTimer); presenceTimer = setTimeout(openPresence, 4000); }
      }
    });
    ws.on('error', () => {});
  } catch { /* ignore */ }
}
function closePresence() {
  presenceToken = null;
  clearTimeout(presenceTimer);
  if (presenceWS) { try { presenceWS.close(); } catch {} presenceWS = null; }
}

// ---------- relay ----------
let relay = null; // { mode:'host'|'member'|'pending', ws, targetPort, conns:Map, server, sockets:Map, nextSid, localPort }

function stopRelay(silent) {
  const r = relay;
  relay = null;
  if (!r) return;
  try { if (r.ws) r.ws.close(); } catch {}
  if (r.server) { try { r.server.close(); } catch {} }
  if (r.conns) { for (const c of r.conns.values()) { try { c.destroy(); } catch {} } r.conns.clear(); }
  if (r.sockets) { for (const c of r.sockets.values()) { try { c.destroy(); } catch {} } r.sockets.clear(); }
  if (!silent) emit({ type: 'relay', state: 'stopped' });
}

function startHostRelay(token, room, targetPort) {
  stopRelay(true);
  const ws = new WebSocket(WS_BASE + '/relay?token=' + encodeURIComponent(token) + '&room=' + encodeURIComponent(room) + '&role=host');
  relay = { mode: 'host', ws, targetPort, conns: new Map() };
  emit({ type: 'relay', state: 'connecting', mode: 'host' });
  ws.on('open', () => emit({ type: 'relay', state: 'online', mode: 'host', targetPort }));
  ws.on('message', (data, isBinary) => {
    const r = relay;
    if (!r || r.ws !== ws) return;
    if (isBinary) {
      if (data.length < 4) return;
      const gid = data.readUInt32BE(0);
      const c = r.conns.get(gid);
      if (c && !c.destroyed) c.write(data.subarray(4));
      return;
    }
    let m; try { m = JSON.parse(data.toString()); } catch { return; }
    if (m.t === 'open') {
      const c = netlib.connect({ host: '127.0.0.1', port: r.targetPort });
      r.conns.set(m.gid, c);
      c.on('data', (d) => {
        if (relay !== r || ws.readyState !== 1) return;
        const b = Buffer.alloc(4); b.writeUInt32BE(m.gid, 0);
        ws.send(Buffer.concat([b, d]));
      });
      c.on('error', () => {
        if (r.conns.get(m.gid) === c) r.conns.delete(m.gid);
        try { ws.send(JSON.stringify({ t: 'openfail', gid: m.gid })); } catch {}
      });
      c.on('close', () => {
        if (r.conns.get(m.gid) === c) r.conns.delete(m.gid);
        try { ws.send(JSON.stringify({ t: 'close', gid: m.gid })); } catch {}
      });
    } else if (m.t === 'close') {
      const c = r.conns.get(m.gid);
      if (c) { r.conns.delete(m.gid); c.destroy(); }
    } else if (m.t === 'room_closed' || m.t === 'kicked' || m.t === 'replaced' || m.t === 'room_closed') {
      emit({ type: 'relay', state: 'ended', reason: m.reason || m.t });
      stopRelay(true);
    }
  });
  ws.on('close', () => {
    if (relay && relay.ws === ws) { relay = null; emit({ type: 'relay', state: 'stopped', reason: 'connection_closed' }); }
  });
  ws.on('error', () => {});
}

function startMemberRelay(token, room, wantedPort) {
  stopRelay(true);
  const ws = new WebSocket(WS_BASE + '/relay?token=' + encodeURIComponent(token) + '&room=' + encodeURIComponent(room) + '&role=member');
  const r = { mode: 'member', ws, sockets: new Map(), nextSid: 1, server: null, localPort: 0 };
  relay = r;
  emit({ type: 'relay', state: 'connecting', mode: 'member' });
  ws.on('open', () => {
    r.server = netlib.createServer((sock) => {
      if (relay !== r || ws.readyState !== 1) { sock.destroy(); return; }
      const sid = r.nextSid++;
      r.sockets.set(sid, sock);
      const b = Buffer.alloc(4); b.writeUInt32BE(sid, 0);
      try { ws.send(JSON.stringify({ t: 'open', sid })); } catch {}
      sock.on('data', (d) => { if (relay === r && ws.readyState === 1) { try { ws.send(Buffer.concat([b, d])); } catch {} } });
      const drop = () => {
        if (r.sockets.get(sid) === sock) r.sockets.delete(sid);
        try { if (ws.readyState === 1) ws.send(JSON.stringify({ t: 'close', sid })); } catch {}
      };
      sock.on('error', drop); sock.on('close', drop);
    });
    r.server.on('error', (e) => { emit({ type: 'relay', state: 'error', mode: 'member', message: '本地端口监听失败：' + e.message }); });
    const tryListen = (port, tries) => {
      r.server.listen(port, '127.0.0.1', () => {
        r.localPort = r.server.address().port;
        emit({ type: 'relay', state: 'online', mode: 'member', port: r.localPort, requested: wantedPort });
      });
      r.server.once('error', () => {
        if (tries > 0) { try { r.server.close(); } catch {} setTimeout(() => tryListen(0, tries - 1), 100); }
      });
    };
    tryListen(wantedPort || 0, 1);
  });
  ws.on('message', (data, isBinary) => {
    if (relay !== r) return;
    if (isBinary) {
      if (data.length < 4) return;
      const sid = data.readUInt32BE(0);
      const sock = r.sockets.get(sid);
      if (sock && !sock.destroyed) sock.write(data.subarray(4));
      return;
    }
    let m; try { m = JSON.parse(data.toString()); } catch { return; }
    if (m.t === 'host_ready') emit({ type: 'relay', state: 'host_ready', mode: 'member', port: r.localPort });
    else if (m.t === 'host_gone') emit({ type: 'relay', state: 'host_gone', mode: 'member', port: r.localPort });
    else if (m.t === 'close') { const s = r.sockets.get(m.sid); if (s) { r.sockets.delete(m.sid); try { s.destroy(); } catch {} } }
    else if (m.t === 'kicked' || m.t === 'room_closed') { emit({ type: 'relay', state: 'ended', reason: m.reason || m.t }); stopRelay(true); }
  });
  ws.on('close', () => {
    if (relay === r) { relay = null; emit({ type: 'relay', state: 'stopped', mode: 'member' }); }
  });
  ws.on('error', () => {});
}

// ---------- self update ----------
function sha256File(p) {
  return new Promise((resolve, reject) => {
    const h = crypto.createHash('sha256');
    const s = fs.createReadStream(p);
    s.on('data', (d) => h.update(d));
    s.on('end', () => resolve(h.digest('hex')));
    s.on('error', reject);
  });
}

async function downloadUpdate(info) {
  const dir = path.join(app.getPath('userData'), 'updates');
  fs.mkdirSync(dir, { recursive: true });
  const fileName = path.basename(new URL(info.url).pathname);
  const dest = path.join(dir, fileName);
  const res = await net.fetch(info.url);
  if (!res.ok) throw new Error('下载失败 HTTP ' + res.status);
  const buf = Buffer.from(await res.arrayBuffer());
  fs.writeFileSync(dest, buf);
  const sum = crypto.createHash('sha256').update(buf).digest('hex');
  if (info.sha256 && sum !== info.sha256) throw new Error('文件校验失败（SHA256 不匹配）');
  return dest;
}

async function applyUpdate(info) {
  const file = await downloadUpdate(info);
  const dir = path.dirname(file);
  const exeDir = path.dirname(app.getPath('exe'));
  if (file.toLowerCase().endsWith('.zip') && !app.isPackaged === false) {
    // 解压到 updates/<version>/ 并生成一个替换脚本，退出后执行
    const extractDir = path.join(dir, 'extract-' + (info.version || 'new'));
    fs.rmSync(extractDir, { recursive: true, force: true });
    fs.mkdirSync(extractDir, { recursive: true });
    const ps = 'Expand-Archive -LiteralPath ' + JSON.stringify(file) + ' -DestinationPath ' + JSON.stringify(extractDir) + ' -Force';
    await new Promise((resolve, reject) => {
      const p = spawn('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', ps], { windowsHide: true });
      p.on('exit', (code) => (code === 0 ? resolve() : reject(new Error('解压失败 ' + code))));
      p.on('error', reject);
    });
    const bat = path.join(dir, 'apply-update.bat');
    const exeName = path.basename(app.getPath('exe'));
    fs.writeFileSync(bat, '@echo off\r\n' +
      'timeout /t 2 /nobreak >nul\r\n' +
      'robocopy "' + extractDir + '" "' + exeDir + '" /MIR /NFL /NDL /NJH /NJS /NP >nul\r\n' +
      'start "" "' + path.join(exeDir, exeName) + '"\r\n' +
      'del "%~f0"\r\n', 'utf8');
    const child = spawn('cmd.exe', ['/c', 'start', '', '/min', bat], { detached: true, stdio: 'ignore', windowsHide: true });
    child.unref();
    setTimeout(() => { quitting = true; app.quit(); }, 600);
    return { ok: true, applied: true, file };
  }
  // .exe 安装包：直接运行，用户按安装向导完成
  shell.openPath(file);
  return { ok: true, applied: false, file };
}

function registerIpc() {
  ipcMain.handle('app:info', () => ({ version: app.getVersion(), platform: process.platform, url: BASE, base: BASE }));
  ipcMain.handle('presence:connect', (_e, token) => { presenceToken = token; if (presenceWS && presenceWS.readyState === 1) return { ok: true }; openPresence(); return { ok: true }; });
  ipcMain.handle('presence:disconnect', () => { closePresence(); return { ok: true }; });
  ipcMain.handle('room:host-start', (_e, p) => { try { startHostRelay(p.token, p.room, p.port); return { ok: true }; } catch (e) { return { ok: false, error: e.message }; } });
  ipcMain.handle('room:member-start', (_e, p) => { try { startMemberRelay(p.token, p.room, p.port); return { ok: true }; } catch (e) { return { ok: false, error: e.message }; } });
  ipcMain.handle('room:stop', () => { stopRelay(); return { ok: true }; });
  ipcMain.handle('update:check', async () => {
    try {
      const r = await net.fetch(BASE + '/api/client/update/latest', { cache: 'no-store' });
      const j = await r.json();
      return { ok: true, update: j.update || null, current: app.getVersion() };
    } catch (e) { return { ok: false, error: e.message }; }
  });
  ipcMain.handle('update:apply', async (_e, info) => {
    try { return await applyUpdate(info); } catch (e) { return { ok: false, error: e.message }; }
  });
  ipcMain.handle('shell:open', (_e, url) => { if (/^https?:/i.test(url)) shell.openExternal(url); return { ok: true }; });
  ipcMain.handle('dialog:message', async (_e, opts) => {
    const r = await dialog.showMessageBox(win, { type: opts.type || 'info', title: opts.title || '岚桥联机', message: opts.message || '', detail: opts.detail || '', buttons: opts.buttons || ['好'], defaultId: 0 });
    return { response: r.response };
  });
}

app.setAppUserModelId('com.lanqiao.play');
app.whenReady().then(() => { registerIpc(); createWindow(); });
app.on('before-quit', () => { quitting = true; });
app.on('window-all-closed', () => { app.quit(); });
app.on('activate', () => { if (!win) createWindow(); });

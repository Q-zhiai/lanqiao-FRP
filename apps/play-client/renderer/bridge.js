/* 岚桥联机原生客户端桥（WebView2）：把原 Electron preload 暴露的 window.lq 接口，
   用 window.chrome.webview.postMessage（调原生中转/更新） + 浏览器 WebSocket（在线状态/通知）实现。 */
(function () {
  var params = new URLSearchParams(location.search);
  var version = params.get('v') || '0.1.1';
  var wv = window.chrome && window.chrome.webview;
  var listeners = [];
  var pending = new Map();
  var nextId = 1;

  function emit(evt) { listeners.forEach(function (fn) { try { fn(evt); } catch (e) {} }); }
  function post(msg) { try { wv.postMessage(msg); } catch (e) {} }

  if (wv) {
    wv.addEventListener('message', function (e) {
      var d = e.data;
      if (!d) return;
      if (d.type === 'reply') {
        var p = pending.get(d.id);
        if (p) { pending.delete(d.id); if (d.ok) p.resolve(d.result); else p.reject(new Error(d.error || 'native error')); }
      } else if (d.type === 'event') { emit(d.evt); }
    });
  }

  function call(method, args) {
    return new Promise(function (resolve, reject) {
      if (!wv) { reject(new Error('不在岚桥联机原生窗口中')); return; }
      var id = nextId++;
      pending.set(id, { resolve: resolve, reject: reject });
      post({ type: 'call', id: id, method: method, args: args || {} });
      setTimeout(function () { if (pending.has(id)) { pending.delete(id); reject(new Error('native call timeout: ' + method)); } }, 180000);
    });
  }

  /* presence WS（在线状态 / 好友申请 / 更新推送）—— 浏览器 WebSocket 直接连服务端 */
  var pws = null, ptoken = null, ptimer = null;
  function openPresence() {
    if (!ptoken) return;
    try {
      var ws = new WebSocket('wss://play.fmjj.top/ws?token=' + encodeURIComponent(ptoken));
      pws = ws;
      ws.onopen = function () { emit({ type: 'presence', state: 'online' }); };
      ws.onmessage = function (ev) { var m; try { m = JSON.parse(ev.data); } catch (e) { return; } if (m.t === 'hello') return; emit({ type: 'presence-event', event: m }); };
      ws.onclose = function () { if (pws === ws) { pws = null; emit({ type: 'presence', state: 'offline' }); if (ptoken) ptimer = setTimeout(openPresence, 4000); } };
      ws.onerror = function () {};
    } catch (e) {}
  }

  window.lq = {
    info: function () { return Promise.resolve({ version: version, platform: 'win32' }); },
    presenceConnect: function (token) { ptoken = token; clearTimeout(ptimer); if (pws && pws.readyState <= 1) return Promise.resolve({ ok: true }); openPresence(); return Promise.resolve({ ok: true }); },
    presenceDisconnect: function () { ptoken = null; clearTimeout(ptimer); try { if (pws) pws.close(); } catch (e) {} pws = null; return Promise.resolve({ ok: true }); },
    hostStart: function (p) { return call('hostStart', p); },
    memberStart: function (p) { return call('memberStart', p); },
    roomStop: function () { return call('roomStop'); },
    checkUpdate: function () { return call('checkUpdate'); },
    applyUpdate: function (info) { return call('applyUpdate', info); },
    openUrl: function (url) { return call('openUrl', { url: url }); },
    message: function (opts) { return call('message', opts || {}); },
    onEvent: function (cb) { listeners.push(cb); }
  };
})();

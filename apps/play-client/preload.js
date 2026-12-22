const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('lq', {
  info: () => ipcRenderer.invoke('app:info'),
  presenceConnect: (token) => ipcRenderer.invoke('presence:connect', token),
  presenceDisconnect: () => ipcRenderer.invoke('presence:disconnect'),
  hostStart: (p) => ipcRenderer.invoke('room:host-start', p),
  memberStart: (p) => ipcRenderer.invoke('room:member-start', p),
  roomStop: () => ipcRenderer.invoke('room:stop'),
  checkUpdate: () => ipcRenderer.invoke('update:check'),
  applyUpdate: (info) => ipcRenderer.invoke('update:apply', info),
  openUrl: (url) => ipcRenderer.invoke('shell:open', url),
  message: (opts) => ipcRenderer.invoke('dialog:message', opts),
  onEvent: (cb) => { ipcRenderer.on('lq-event', (_e, evt) => cb(evt)); },
});

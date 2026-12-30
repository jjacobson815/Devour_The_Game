// What the game may ask of the program (THE APP and SAVING in web/src.html)
const { contextBridge, ipcRenderer } = require('electron');
const ask = (what, ...a) => { const r = ipcRenderer.sendSync(what, ...a); if (r.bad) throw new Error(r.bad); return r.ok; };
contextBridge.exposeInMainWorld('accretionDisk', { read: key => ask('read', key), write: (key, text) => { ask('write', key, text); } });
contextBridge.exposeInMainWorld('accretionApp', { quit: () => ipcRenderer.send('quit'), full: () => ipcRenderer.send('full?'), onFull: tell => ipcRenderer.on('full', (e, on) => tell(on)) });

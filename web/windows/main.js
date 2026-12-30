// The Windows program round the web game: one window, no menu bar, nothing from the internet. The page is www/index.html, made by build.py
const { app, BrowserWindow, ipcMain, session } = require('electron'), fs = require('fs'), path = require('path');
if (!app.requestSingleInstanceLock()) app.quit();
app.commandLine.appendSwitch('force_high_performance_gpu'); // a laptop with two graphics chips: the fast one
app.commandLine.appendSwitch('autoplay-policy', 'no-user-gesture-required');

// What the game keeps: one small file for each name, in the user's own folder. Written beside the old one first, so that a power cut never leaves half a file
const folder = () => path.join(app.getPath('userData'), 'saved'), file = key => { if (!/^[a-z-]{1,60}$/.test(key)) throw new Error('No such name: ' + key); return path.join(folder(), key + '.json'); };
const read = key => { try { return fs.readFileSync(file(key), 'utf8'); } catch (e) { if (e.code === 'ENOENT') return null; throw e; } };
const write = (key, text) => { fs.mkdirSync(folder(), { recursive: true }); const f = file(key), next = f + '.new', d = fs.openSync(next, 'w'); try { fs.writeSync(d, String(text)); fs.fsyncSync(d); } finally { fs.closeSync(d); } fs.renameSync(next, f); };
const answer = (name, does) => ipcMain.on(name, (e, ...a) => { try { e.returnValue = { ok: does(...a) ?? null }; } catch (err) { e.returnValue = { bad: String(err.message) }; } });
answer('read', read); answer('write', write);

let win = null;
const windowState = () => { try { return JSON.parse(read('window')) || {}; } catch { return {}; } };
function open() {
  const was = windowState();
  win = new BrowserWindow({ width: 1280, height: 760, minWidth: 720, minHeight: 480, fullscreen: was.full !== false, backgroundColor: '#0b0710', show: false, autoHideMenuBar: true, title: 'Accretion test', icon: path.join(__dirname, 'icon.png'),
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true, sandbox: true, nodeIntegration: false, devTools: !app.isPackaged, spellcheck: false } });
  win.removeMenu(); win.once('ready-to-show', () => win.show());
  const full = on => { try { write('window', JSON.stringify({ full: on })); } catch { /* the disk is full: it only forgets this */ } win.webContents.send('full', on); };
  win.on('enter-full-screen', () => full(true)); win.on('leave-full-screen', () => full(false)); win.webContents.on('did-finish-load', () => win.webContents.send('full', win.isFullScreen()));
  win.webContents.on('before-input-event', (e, k) => { if (k.type === 'keyDown' && !k.isAutoRepeat && (k.key === 'F11' || k.key === 'Enter' && k.alt)) { e.preventDefault(); win.setFullScreen(!win.isFullScreen()); } });
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' })); win.webContents.on('will-navigate', e => e.preventDefault()); win.webContents.on('zoom-changed', () => win.webContents.setZoomFactor(1));
  let again = 0; win.webContents.on('render-process-gone', (e, d) => { if (d.reason !== 'clean-exit' && Date.now() - again > 60e3) { again = Date.now(); win.reload(); } }); // the page died: it starts again where the game was saved
  win.on('closed', () => { win = null; }); win.loadFile(path.join(__dirname, 'www', 'index.html'));
}
ipcMain.on('full?', () => win && win.setFullScreen(!win.isFullScreen())); ipcMain.on('quit', () => app.quit());
app.on('second-instance', () => { if (win) { if (win.isMinimized()) win.restore(); win.focus(); } });
app.on('window-all-closed', () => app.quit());
app.whenReady().then(() => {
  session.defaultSession.webRequest.onBeforeRequest((d, done) => done({ cancel: !/^(file|data|blob|devtools):/.test(d.url) })); // the game needs no internet, so it gets none
  session.defaultSession.setPermissionRequestHandler((w, what, done) => done(false)); open();
});

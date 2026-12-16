const { app, BrowserWindow, Menu, dialog, ipcMain, screen, session, shell } = require('electron')
const fs = require('node:fs')
const { join } = require('node:path')
const Backend = require('./backend.cjs')
const storage = require('./storage.cjs')
const { isBiliUrl, webLogin } = require('./auth.cjs')

// Enable Chromium's Linux VA-API/GL hardware video decode when a DRM GPU node
// is present, while keeping headless/CI environments untouched.
if (process.platform === 'linux' && !process.env.BILIDESK_DISABLE_VAAPI && fs.existsSync('/dev/dri')) {
  app.commandLine.appendSwitch('enable-features', 'AcceleratedVideoDecodeLinuxGL')
}

let win, backend, quitting = false
let normal, fullscreen = false
const mode = () => ({ mini: Boolean(normal), fullscreen })
const send = (channel, value) => {
  if (win && !win.isDestroyed()) win.webContents.send(channel, value)
}

function windowCommand(action) {
  switch (action) {
    case 'close': win.close(); return
    case 'minimize': win.minimize(); break
    case 'maximize': win.isMaximized() ? win.unmaximize() : win.maximize(); break
    case 'fullscreen':
    case 'exitFullscreen':
      fullscreen = action === 'fullscreen'
      win.setFullScreen(fullscreen)
      break
    case 'mini': {
      if (normal) break
      fullscreen = false
      win.setFullScreen(false)
      normal = { bounds: win.getNormalBounds(), maximized: win.isMaximized() }
      if (normal.maximized) win.unmaximize()
      const area = screen.getDisplayMatching(normal.bounds).workArea
      win.setMinimumSize(320, 210)
      win.setAlwaysOnTop(true)
      win.setBounds({ x: area.x + area.width - 500, y: area.y + area.height - 325, width: 480, height: 304 })
      break
    }
    case 'restore':
      if (!normal) break
      win.setAlwaysOnTop(false)
      win.setMinimumSize(840, 540)
      win.setBounds(normal.bounds)
      if (normal.maximized) win.maximize()
      normal = null
      break
    case 'openData': return shell.openPath(storage.root)
    case 'openExtension': {
      // AppImage mounts are temporary. Chrome needs a stable extension directory.
      const dir = join(storage.root, 'browser-extension')
      fs.cpSync(join(__dirname, 'browser-extension'), dir, { recursive: true })
      return shell.openPath(dir)
    }
    default: throw Error('未知窗口操作')
  }
  send('desk-mode', mode())
  return mode()
}

let persistFailed = false
async function api(method, args) {
  switch (method) {
    case 'Restore': case 'OfficialSession': throw Error('私有方法')
    case 'WebLogin':
      await backend.call('CancelQr')
      await backend.call('CancelExtension')
      return webLogin(win, backend)
    case 'PersistentLogin': return !persistFailed && storage.persistent()
    case 'Logout':
      await backend.call('Logout')
      storage.save(null)
      storage.clear()
      return true
    case 'LoadSettings': return { ...await backend.call('Defaults'), ...storage.settings() }
    case 'SaveSettings': storage.saveSettings(args); return true
    case 'ReadCache': return storage.readCache(args.key)
    case 'WriteCache': return storage.cache(args.key, args.value)
    case 'ClearCache': storage.clear(); return true
    default: return backend.call(method, args)
  }
}

function configureSession(desktop, origin, token) {
  desktop.setPermissionRequestHandler((_, permission, done) => done(permission === 'clipboard-sanitized-write'))
  desktop.setPermissionCheckHandler((_, permission) => permission === 'clipboard-sanitized-write')
  desktop.webRequest.onBeforeSendHeaders((details, done) => {
    const headers = details.requestHeaders
    const url = new URL(details.url)
    if (url.origin === origin) headers['X-BiliDesk'] = token
    if (url.protocol === 'https:' && url.hostname.endsWith('.hdslb.com')) headers.Referer = 'https://www.bilibili.com/'
    done({ requestHeaders: headers })
  })
  desktop.webRequest.onHeadersReceived((details, done) => {
    const headers = details.responseHeaders
    if (new URL(details.url).origin === origin && ['mainFrame', 'subFrame'].includes(details.resourceType)) {
      headers['Content-Security-Policy'] = [
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https://*.hdslb.com https://*.bilibili.com; media-src 'self' blob:; frame-src 'self'; connect-src 'self'; frame-ancestors 'self'; base-uri 'none'; form-action 'none'"
      ]
    }
    done({ responseHeaders: headers })
  })
}

async function start() {
  Menu.setApplicationMenu(null)
  backend = new Backend(join(__dirname, 'service'))
  const { origin, token } = await backend.ready
  backend.on('stopped', () => {
    if (!quitting) {
      dialog.showErrorBox('BiliDesk', '本地服务异常退出，请重新打开客户端。')
      app.quit()
    }
  })
  backend.on('save', data => {
    try { storage.save(data); persistFailed = false } catch { persistFailed = true }
  })
  backend.on('login', user => send('desk-login', user))
  const saved = storage.restore()
  if (saved) await backend.call('Restore', saved)

  const url = origin + '/player/index.html'
  const desktop = session.fromPartition('desktop')
  configureSession(desktop, origin, token)
  win = new BrowserWindow({
    width: 1340, height: 850, minWidth: 840, minHeight: 540,
    title: 'BiliDesk', backgroundColor: '#0C0D12', frame: false, show: false,
    icon: join(__dirname, 'browser-extension/icons/icon128.png'),
    webPreferences: {
      session: desktop, preload: join(__dirname, 'preload.cjs'), contextIsolation: true,
      nodeIntegration: false, sandbox: true, backgroundThrottling: false, autoplayPolicy: 'no-user-gesture-required'
    }
  })
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }))
  win.webContents.on('before-input-event', (event, input) => {
    if (input.code !== 'F12') return
    event.preventDefault()
    if (input.type === 'keyDown' && !input.isAutoRepeat && !input.isComposing &&
        !input.alt && !input.control && !input.meta && !input.shift) send('desk-fullscreen-key')
  })
  win.webContents.on('will-navigate', event => event.preventDefault())
  win.webContents.on('will-redirect', event => event.preventDefault())
  win.on('leave-full-screen', () => { fullscreen = false; send('desk-mode', mode()) })
  win.on('enter-full-screen', () => { fullscreen = true; send('desk-mode', mode()) })
  win.once('ready-to-show', () => win.show())

  function expose(channel, handler) {
    ipcMain.handle(channel, (event, ...args) => {
      if (event.senderFrame !== win.webContents.mainFrame || event.senderFrame.url !== url)
        throw Error('来源无效')
      return handler(...args)
    })
  }
  expose('api', api)
  expose('window', windowCommand)
  expose('external', value => {
    if (!isBiliUrl(value)) throw Error('只能打开哔哩哔哩链接')
    return shell.openExternal(value)
  })
  await win.loadURL(url)
}

app.on('before-quit', () => { quitting = true; backend?.close() })
app.on('window-all-closed', () => app.quit())
if (!app.requestSingleInstanceLock()) app.quit()
else {
  app.on('second-instance', () => {
    if (win && !win.isDestroyed()) { win.restore(); win.focus() }
  })
  app.whenReady().then(start).catch(error => {
    console.error(error.message)
    dialog.showErrorBox('BiliDesk 启动失败', error.message)
    app.quit()
  })
}

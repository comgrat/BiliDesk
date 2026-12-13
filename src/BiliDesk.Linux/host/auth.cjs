const { BrowserWindow, session } = require('electron')
const { randomUUID } = require('node:crypto')

function isBiliUrl(value) {
  try {
    const url = new URL(value)
    return url.protocol === 'https:' && !url.port && !url.username && !url.password &&
      (url.hostname === 'bilibili.com' || url.hostname.endsWith('.bilibili.com'))
  } catch { return false }
}

// The official login page has its own temporary partition, no preload and no desktop IPC.
function webLogin(parent, backend) {
  const partition = session.fromPartition('login-' + randomUUID(), { cache: false })
  partition.setPermissionRequestHandler((_, __, callback) => callback(false))
  partition.setPermissionCheckHandler(() => false)
  const login = new BrowserWindow({
    parent, modal: true, title: '哔哩哔哩 · 官方登录', width: 1024, height: 720,
    webPreferences: { session: partition, sandbox: true, contextIsolation: true, nodeIntegration: false }
  })
  login.webContents.setWindowOpenHandler(() => ({ action: 'deny' }))
  login.webContents.on('will-navigate', (event, url) => { if (!isBiliUrl(url)) event.preventDefault() })
  login.webContents.on('will-redirect', (event, url) => { if (!isBiliUrl(url)) event.preventDefault() })
  return new Promise((resolve, reject) => {
    let checking = false
    const fail = error => {
      reject(error)
      if (!login.isDestroyed()) login.close()
    }
    const timer = setInterval(async () => {
      if (checking) return
      checking = true
      try {
        const cookies = await partition.cookies.get({ url: 'https://www.bilibili.com/' })
        const values = Object.fromEntries(cookies.map(c => [c.name, c.value]))
        if (!values.SESSDATA || !values.bili_jct || login.isDestroyed()) return
        resolve(await backend.call('OfficialSession', values))
        if (!login.isDestroyed()) login.close()
      } catch (error) { fail(error) }
      finally { checking = false }
    }, 900)
    login.once('closed', () => {
      clearInterval(timer)
      partition.clearStorageData().catch(() => {})
      resolve(null)
    })
    login.loadURL('https://passport.bilibili.com/login').catch(fail)
  })
}

module.exports = { webLogin, isBiliUrl }

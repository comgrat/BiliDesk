const { app, safeStorage } = require('electron')
const { join } = require('node:path')
const fs = require('node:fs')
const root = app.getPath('userData')
const vault = join(root, 'session.bin')
const feeds = join(root, 'feeds')
const prefs = join(root, 'settings.json')

function write(path, value) {
  fs.writeFileSync(path + '.tmp', value, { mode: 0o600 })
  fs.renameSync(path + '.tmp', path)
}

function read(path) {
  try { return fs.readFileSync(path, 'utf8') } catch { return null }
}

function cachePath(key) {
  if (typeof key !== 'string' || !/^[a-f0-9]{64}$/i.test(key)) throw Error('无效缓存键')
  return join(feeds, key)
}

function clear() {
  fs.rmSync(feeds, { recursive: true, force: true })
}

function cache(key, value) {
  const path = cachePath(key)
  if (typeof value !== 'string' || value.length > 1024 * 1024) return false
  fs.mkdirSync(feeds, { recursive: true, mode: 0o700 })
  write(path, value)
  const entries = fs.readdirSync(feeds).filter(file => /^[a-f0-9]{64}$/i.test(file))
  if (entries.length > 120) {
    const files = entries.map(name => ({ name, time: fs.statSync(cachePath(name)).mtimeMs }))
    for (const item of files.sort((a, b) => a.time - b.time).slice(0, 20)) fs.unlinkSync(cachePath(item.name))
  }
  return true
}

function settings() {
  try { return JSON.parse(read(prefs)) || {} } catch { return {} }
}

function persistent() {
  return safeStorage.isEncryptionAvailable() &&
    ['gnome_libsecret', 'kwallet', 'kwallet5', 'kwallet6'].includes(safeStorage.getSelectedStorageBackend())
}

function restore() {
  if (!fs.existsSync(vault) || !persistent()) return null
  try { return JSON.parse(safeStorage.decryptString(fs.readFileSync(vault))) } catch { return null }
}

function save(session) {
  fs.rmSync(vault, { force: true })
  if (session && persistent()) write(vault, safeStorage.encryptString(JSON.stringify(session)))
}

module.exports = {
  root, persistent, save, restore, clear, cache, settings,
  readCache: key => read(cachePath(key)),
  saveSettings: value => write(prefs, JSON.stringify(value))
}

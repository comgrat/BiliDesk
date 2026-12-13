const { spawn } = require('node:child_process')
const { createInterface } = require('node:readline')
const { EventEmitter } = require('node:events')
const { join } = require('node:path')

// Only the trusted main process talks to the worker, including for session restore.
class Backend extends EventEmitter {
  pending = new Map()
  sequence = 0

  constructor(directory) {
    super()
    const executable = process.platform === 'win32' ? 'BiliDesk.Linux.exe' : 'BiliDesk.Linux'
    const child = this.child = spawn(join(directory, executable), [], { stdio: ['pipe', 'pipe', 'inherit'] })
    this.ready = new Promise((resolve, reject) => {
      const timeout = setTimeout(() => reject(Error('启动本地服务超时')), 15000)
      const failed = () => {
        clearTimeout(timeout)
        const error = Error('本地服务已停止')
        reject(error)
        for (const task of this.pending.values()) task.reject(error)
        this.pending.clear()
        this.emit('stopped')
      }
      child.once('error', failed)
      child.once('exit', failed)
      child.stdin.on('error', () => child.kill())
      createInterface({ input: child.stdout }).on('line', line => {
        const msg = JSON.parse(line)
        if (msg.origin) {
          clearTimeout(timeout)
          return resolve(msg)
        }
        if (msg.save) return this.emit('save', msg.save)
        if (msg.login) return this.emit('login', msg.login)
        const task = this.pending.get(msg.id)
        if (!task) return
        this.pending.delete(msg.id)
        if (msg.error) task.reject(Error(msg.error))
        else task.resolve(msg.result)
      })
    })
  }

  call(method, args = {}) {
    if (this.child.exitCode !== null || !this.child.stdin.writable) return Promise.reject(Error('服务不可用'))
    const id = ++this.sequence
    const line = JSON.stringify({ id, method, args })
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject })
      this.child.stdin.write(line + '\n')
    })
  }

  close() {
    this.child.stdin.end()
  }
}

module.exports = Backend

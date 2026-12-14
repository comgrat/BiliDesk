const { contextBridge, ipcRenderer } = require('electron')

if (process.isMainFrame) {
  contextBridge.exposeInMainWorld('desk', {
    api: (method, args = {}) => ipcRenderer.invoke('api', method, args),
    window: action => ipcRenderer.invoke('window', action),
    openExternal: url => ipcRenderer.invoke('external', url)
  })
  for (const name of ['desk-mode', 'desk-login', 'desk-fullscreen-key']) {
    ipcRenderer.on(name, (_, detail) => {
      window.dispatchEvent(new CustomEvent(name, { detail }))
    })
  }
}

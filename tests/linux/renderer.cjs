// Run the desktop renderer checks on Windows with the same local DASH/HLS
// fixtures as desktop.sh. No Electron process, credentials or remote API.
module.exports = async function createRenderer(browser) {
  const page = await browser.newPage({ viewport: { width: 1340, height: 850 } })
  const origin = 'http://127.0.0.1:9876'
  await page.route('**/*', route => {
    const url = new URL(route.request().url())
    const asset = url.pathname.split('/').pop()
    if (url.origin !== origin || !/^\w+\.(html|js|css)$/.test(asset)) return route.abort()
    const base = asset.startsWith('player.') ? 'src/BiliDesk/Assets/Player/' : 'src/BiliDesk.Linux/ui/'
    return route.fulfill({ path: base + asset })
  })
  await page.addInitScript(() => {
    const cache = new Map()
    const mode = { fullscreen: false, mini: false }
    let settings = { defaultVolume: 0.85 }
    window.desk = {
      async api(name, args) {
        switch (name) {
          case 'LoadSettings': return structuredClone(settings)
          case 'SaveSettings': settings = structuredClone(args); return true
          case 'ReadCache': return cache.get(args.key) ?? null
          case 'WriteCache': cache.set(args.key, args.value); return true
          case 'ClearCache': cache.clear(); return true
          default: throw Error('Unexpected local API: ' + name)
        }
      },
      async window(action) {
        if (action === 'close') return
        mode.fullscreen = action === 'fullscreen'
        mode.mini = action === 'mini'
        window.dispatchEvent(new CustomEvent('desk-mode', { detail: mode }))
        return mode
      }
    }
  })
  // Start the renderer only after desktop.cjs has installed its mock bridge.
  await page.route(origin + '/player/index.html', r => r.fulfill({ body: '<!doctype html>', contentType: 'text/html' }), { times: 1 })
  await page.goto(origin + '/player/index.html')
  return page
}

const { chromium } = require('playwright-core')
const fs = require('node:fs')
const assert = require('node:assert/strict')
const { setTimeout: delay } = require('node:timers/promises')
let page, browser

function dash(type, codecs) {
  const file = fs.readFileSync('dist/media/' + type + '.mp4')
  const start = file.indexOf('sidx') - 4
  assert(start > 0)
  const end = start + file.readUInt32BE(start) - 1
  return { mimeType: type + '/mp4', codecs, proxyUrl: '/test/' + type,
    initRange: '0-' + (start - 1), indexRange: start + '-' + end }
}

async function test() {
  for (let i = 0; i < 90 && !page; i++) {
    await delay(500)
    try {
      browser ??= await chromium.connectOverCDP('http://127.0.0.1:9222', { timeout: 2000 })
      page = browser.contexts().flatMap(c => c.pages()).find(p => p.url().endsWith('/player/index.html'))
    } catch {}
  }
  assert(page, 'AppImage did not open the main window')
  page.setDefaultTimeout(12000)
  const errors = []
  page.on('pageerror', e => { errors.push(e.message); console.error(e) })
  page.on('console', e => { if (['warning', 'error'].includes(e.type())) console.log(e.text().slice(0, 200)) })
  await page.waitForFunction(() => window.desk)
  const local = await page.evaluate(async () => {
    const api = window.desk.api
    const settings = await api('LoadSettings')
    const id = await api('ResolveVideoIdentifier', { rawInput: 'https://www.bilibili.com/video/BV1xx411c7mD' })
    const key = 'a'.repeat(64)
    await api('WriteCache', { key, value: 'test' })
    const cache = await api('ReadCache', { key })
    await api('ClearCache')
    const cleared = await api('ReadCache', { key })
    return { id, volume: settings.defaultVolume, cache, cleared }
  })
  assert.deepEqual(local, { id: 'BV1xx411c7mD', volume: 0.85, cache: 'test', cleared: null })
  assert.equal((await fetch(page.url())).status, 403)
  await assert.rejects(page.evaluate(() => window.desk.api('ExportSession')))
  console.log('Native IPC, settings, cache, private port and API permissions OK')

  // GitHub-hosted runners can be geoblocked. Record a real guest playback
  // separately from the reproducible, network-independent release checks.
  if (process.env.CHECK_PUBLIC_VIDEO === '1') {
    const decoded = async live => page.waitForFunction(expected => {
      const doc = document.querySelector('#player iframe')?.contentDocument
      const v = doc?.querySelector('video')
      return doc?.getElementById('stage')?.classList.contains('live-mode') === expected &&
        v?.currentTime > 1 && v.getVideoPlaybackQuality().totalVideoFrames > 0 && v.webkitAudioDecodedByteCount > 0
    }, live, { timeout: 25000 })
    try {
      await page.fill('#searchInput', 'BV1xx411c7mD')
      await page.press('#searchInput', 'Enter')
      await decoded(false)
      console.log('Online guest playback on Linux: decoded video and audio')
    } catch {
      const status = await page.evaluate(() => [
        document.querySelector('.watch-status')?.textContent,
        document.querySelector('#player iframe')?.contentDocument?.querySelector('#loadingText')?.textContent
      ].filter(Boolean).join(' '))
      console.warn('Online guest playback not confirmed:', status.slice(0, 160))
    }
    try {
      await page.click('#sidebar [data-page=live]')
      await page.locator('#grid .card .cover').first().click()
      await decoded(true)
      console.log('Online guest live room on Linux: decoded video and audio')
    } catch {
      console.warn('Online live playback not confirmed')
    }
    // Only fixture-account screenshots may be uploaded.
    await page.locator('#sidebar [data-page=home]').click()
  }
  await page.evaluate(() => window.desk.api('ClearCache'))

  await page.addInitScript(tracks => { window.tracks = tracks }, {
    video: dash('video', 'avc1.640028'), audio: dash('audio', 'mp4a.40.2')
  })
  await page.route('**/player/bridge.js', route => route.fulfill({
    path: 'tests/linux/fixture.js', contentType: 'application/javascript'
  }))
  await page.route('https://i0.hdslb.com/test.png', r => r.fulfill({ path: 'browser-extension/icons/icon128.png' }))
  await page.route('**/test/*', route => {
    const request = route.request()
    const type = new URL(request.url()).pathname.split('/').pop()
    const buf = fs.readFileSync('dist/media/' + type + '.mp4')
    const [first, last] = request.headers().range.slice(6).split('-').map(Number)
    return route.fulfill({ status: 206, body: buf.subarray(first, last + 1),
      headers: { 'Content-Range': 'bytes ' + first + '-' + last + '/' + buf.length } })
  })
  await page.route('**/proxy?ref=live*', route => {
    const target = new URL(new URL(route.request().url()).searchParams.get('url'))
    assert.equal(target.hostname, 'fixture.invalid')
    return route.fulfill({ path: 'dist/media' + target.pathname })
  })
  await page.reload()
  const click = selector => page.locator(selector).first().click()
  const see = selector => page.locator(selector).first().waitFor({ state: 'visible' })
  const shot = name => page.screenshot({ path: 'dist/checks/' + name + '.png' })
  const nav = name => click('#sidebar [data-page="' + name + '"]')
  const cover = '#grid .card .cover'
  const frame = page.frameLocator('#player iframe')
  const playing = async () => {
    await page.waitForFunction(() => {
      const video = document.querySelector('#player iframe')?.contentDocument?.querySelector('video')
      return video && !video.paused && video.currentTime > 0.4 && video.videoWidth === 480 &&
        video.getVideoPlaybackQuality().totalVideoFrames > 0 && video.webkitAudioDecodedByteCount > 0
    })
  }
  await see(cover)
  await shot('home')
  await click('[data-tab="popular"]')
  await see('#grid :text("独立游戏试玩")')
  await click('#account')
  await see('#login')
  await click('#closeLogin')
  await nav('settings')
  await click('input[name=theme][value="1"]')
  await page.waitForFunction(async () => (await window.desk.api('LoadSettings')).themeMode === 1)
  await shot('preferences')
  await click('input[name=theme][value="0"]')
  await page.keyboard.press('Control+k')
  await page.fill('#searchInput', 'Linux')
  await page.press('#searchInput', 'Enter')
  await see('#grid :text("Linux 开发")')
  await click(cover)
  await playing()
  await shot('video')
  await click('#player [data-tab="comments"]')
  await see('.watch-comments :text("测试评论")')
  await click('#player [data-tab="danmaku"]')
  await see('.watch-danmaku :text("测试弹幕")')
  await click('#player [data-tab="parts"]')
  await click('.watch-parts button:nth-child(2)')
  await frame.locator('#videoTitle').filter({ hasText: '第二集' }).waitFor({state:'attached'})
  await playing()
  // Keep focus on the selected part, as after a real mouse click.
  await page.keyboard.press('Space')
  await page.waitForFunction(() => document.querySelector('#player iframe').contentDocument.querySelector('video').paused)
  await frame.locator('#video').press('Space')
  await playing()
  await frame.locator('#video').press('f')
  await see('body.fullscreen')
  await frame.locator('#video').press('Escape')
  await see('body:not(.fullscreen)')
  await frame.locator('#video').press('t')
  await page.locator('.watch-side').waitFor({ state: 'hidden' })
  await frame.locator('#video').press('t')
  await see('.watch-side')
  await frame.locator('#video').press('p')
  await see('#miniBar')
  await shot('mini')
  await click('#miniBar [data-window=restore]')
  await nav('home')
  await see('#dock')
  await click('#return')
  await playing()
  console.log('Home, search, login dialog, theme, DASH A/V, playback controls, parts, comments, danmaku and mini mode OK')
  await nav('bangumi')
  await click('[data-tab=popular]')
  await see('#grid :text("番剧测试")')
  await click(cover)
  await page.locator('.watch-title').filter({ hasText: '番剧测试' }).first().waitFor()
  await playing()
  await nav('live')
  await see('#grid :text("直播测试")')
  await click(cover)
  await see('.watch-chat :text("直播弹幕")')
  await playing()
  await shot('live')
  console.log('Series, HLS-fMP4 A/V and live chat OK')
  await require('./interactions.cjs')(page)
  assert.deepEqual(errors, [])
  await page.evaluate(() => window.desk.window('close')).catch(() => {})
}

test().catch(async e => {
  console.error(e)
  if (page) {
    await page.screenshot({ path: 'dist/checks/failure.png', timeout: 4000 }).catch(() => {})
    console.error(await page.evaluate(() => document.body.innerText.slice(0, 1100)).catch(() => ''))
  }
  process.exitCode = 1
}).finally(async () => { await browser?.close() })

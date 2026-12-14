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

const errors = []
function observePage() {
  page.setDefaultTimeout(12000)
  page.on('pageerror', e => { errors.push(e.message); console.error(e) })
  page.on('console', e => { if (['warning', 'error'].includes(e.type())) console.log(e.text().slice(0, 200)) })
}

async function connectAppImage() {
  for (let i = 0; i < 90 && !page; i++) {
    await delay(500)
    try {
      browser ??= await chromium.connectOverCDP('http://127.0.0.1:9222', { timeout: 2000 })
      page = browser.contexts().flatMap(c => c.pages()).find(p => p.url().endsWith('/player/index.html'))
    } catch {}
  }
  assert(page, 'AppImage did not open the main window')
  observePage()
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
  assert.equal(await page.evaluate(async () => (await window.desk.api('LoadSettings')).autoPlayCountdownSeconds), 5)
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
    if (await page.locator('#floatStop').isVisible()) await page.locator('#floatStop').click()
    await page.locator('#player iframe').waitFor({ state: 'detached' })
  }
  await page.evaluate(() => window.desk.api('ClearCache'))
}

async function test() {
  if (process.argv.includes('--renderer-only')) {
    browser = await chromium.launch({
      channel: process.platform === 'win32' ? 'msedge' : undefined,
      args: ['--autoplay-policy=no-user-gesture-required']
    })
    page = await require('./renderer.cjs')(browser)
    observePage()
  } else {
    await connectAppImage()
  }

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
    // A request from the previous real room may still be in flight at reload.
    if (target.hostname !== 'fixture.invalid') return route.abort()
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
  // Retain references in the renderer so replacing either the frame, its
  // document or its media source cannot pass as uninterrupted playback.
  const rememberPlayback = () => page.evaluate(() => {
    const iframe = document.querySelector('#player iframe')
    const video = iframe.contentDocument.querySelector('video')
    window.fixturePlayback = { iframe, video, source: video.currentSrc, time: video.currentTime }
  })
  const samePlayback = async () => {
    assert(await page.evaluate(() => {
      const { iframe, video, source, time } = window.fixturePlayback
      return document.querySelector('#player iframe') === iframe &&
        iframe.contentDocument.querySelector('video') === video &&
        video.currentSrc === source && video.currentTime >= time && !video.paused
    }), 'Browsing must preserve the same player, media source and position')
  }
  const floating = async () => {
    await see('#dock')
    await see('#floatBar')
    await page.waitForFunction(() => {
      const { iframe } = window.fixturePlayback
      return iframe.contentDocument.querySelector('#stage').classList.contains('mini-mode')
    })
    const box = await page.locator('#player iframe').boundingBox()
    assert.equal(box.width, 320)
    assert.equal(box.height, 180)
    assert(box.y + box.height <= (await page.locator('#dock').boundingBox()).y)
    assert(await page.locator('#player .watch-side').isHidden())
    await samePlayback()
    await page.evaluate(() => {
      const state = window.fixturePlayback
      state.time = state.video.currentTime
      state.frames = state.video.getVideoPlaybackQuality().totalVideoFrames
    })
    await page.waitForFunction(() => {
      const { video, time, frames } = window.fixturePlayback
      return video.currentTime > time + 0.12 && video.getVideoPlaybackQuality().totalVideoFrames > frames
    })
  }
  const closeFloating = async () => {
    await click('#floatStop')
    assert(await page.locator('#player').isHidden())
    assert(await page.locator('#dock').isHidden())
    assert.equal(await page.locator('#player iframe').count(), 0)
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
  await rememberPlayback()
  await click('#back')
  await see('#grid :text("Linux 开发")')
  await floating()
  await nav('home')
  await floating()
  await shot('floating-video')
  const right = await page.locator('#player').boundingBox()
  await click('#floatSide')
  assert((await page.locator('#player').boundingBox()).x < right.x)
  await click('#floatSide')
  await frame.locator('#video').press('Control+k')
  await see('#searchInput:focus')
  await frame.locator('#video').press('p')
  await see('#miniBar')
  await click('#miniBar [data-window=restore]')
  await see('#floatBar')
  await frame.locator('#video').press('f')
  await see('body.fullscreen')
  await frame.locator('#video').press('Escape')
  await see('#floatBar')
  await frame.locator('#video').dblclick({ position: { x: 160, y: 50 } })
  await see('body.fullscreen')
  await frame.locator('#video').press('Escape')
  await see('#floatBar')
  await nav('settings')
  await floating()
  await click('#floatReturn')
  await see('.watch-side')
  await samePlayback()
  await nav('home')
  await click('#floatTitle')
  await playing()
  await samePlayback()
  await nav('home')
  await closeFloating()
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
  await rememberPlayback()
  await nav('home')
  await floating()
  await shot('floating-live')
  await click('#floatReturn')
  await see('.watch-chat')
  await samePlayback()
  await nav('home')
  await closeFloating()
  console.log('Video and live floating playback, uninterrupted progress, position, shortcuts, return and stop OK')
  console.log('Series, HLS-fMP4 A/V and live chat OK')
  await require('./interactions.cjs')(page)
  await require('./playback.cjs')(page)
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

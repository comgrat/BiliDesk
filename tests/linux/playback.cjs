const assert = require('node:assert/strict')
const { setTimeout: delay } = require('node:timers/promises')

// The same checks run in the packaged Electron client and the Edge renderer.
module.exports = async function playback(page) {
  assert(await page.evaluate(() => Array.isArray(window.fixtureCalls)))
  const frame = page.frameLocator('#player iframe')
  const stage = frame.locator('#stage')
  const video = frame.locator('#video')
  const press = key => video.press(key)
  const read = fn => video.evaluate(fn)
  const finishVideo = async () => {
    await page.waitForFunction(() => {
      const v = document.querySelector('#player iframe').contentDocument.querySelector('video')
      return Number.isFinite(v.duration) && v.duration > 1 && !v.seeking &&
        v.buffered.length && v.buffered.end(v.buffered.length - 1) > v.duration - 0.2
    })
    await read(v => { v.currentTime = v.duration - 0.4; return v.play() })
    await frame.locator('#endOverlay').waitFor()
    assert(await read(v => v.ended), 'countdown starts at the actual end of the video')
    assert(await stage.evaluate(s => s.querySelector('.end-panel').getBoundingClientRect().bottom <=
      s.querySelector('#progressWrap').getBoundingClientRect().top), 'scrollable cards end above the player controls')
  }
  const ready = async title => {
    await frame.locator('#videoTitle').filter({ hasText: title }).waitFor({ state: 'attached' })
    await page.waitForFunction(() => {
      const video = document.querySelector('#player iframe')?.contentDocument?.querySelector('video')
      return video?.readyState >= 2 && video.videoWidth === 480
    })
  }
  const search = async input => {
    await page.fill('#searchInput', input)
    await page.press('#searchInput', 'Enter')
  }
  const see = selector => page.locator(selector).first().waitFor()
  const waitHud = visible => frame.locator(visible ? '#stage.show-hud' : '#stage:not(.show-hud)').waitFor()
  const send = msg => page.evaluate(msg => {
    document.querySelector('#player iframe').contentWindow.postMessage(msg, location.origin)
  }, msg)
  const start = await page.evaluate(() => {
    window.playerMessages = []
    window.addEventListener('message', e => {
      if (e.source === document.querySelector('#player iframe')?.contentWindow) window.playerMessages.push(e.data)
    })
    return window.fixtureCalls.length
  })
  const actions = () => page.evaluate(() => window.playerMessages.filter(m => m.type === 'videoAction').map(m => m.action))
  await search('Linux')
  await page.locator('#grid .card .cover').first().click()
  await ready('第一集')
  const navPositions = async () => page.locator('#back,#forward').evaluateAll(buttons =>
    buttons.map(b => b.getBoundingClientRect().x))
  const arrowPositions = await navPositions()
  assert.match(await page.locator('#back').getAttribute('title'), /搜索 · Linux/)
  assert.equal(await page.locator('[data-action=mini], #mini').count(), 0)
  assert(await frame.locator('#btnMini').isVisible())
  await read(v => v.pause())
  assert(await frame.locator('#topBar').isHidden())
  assert(await frame.locator('#btnPrevEp').isDisabled())
  assert.match(await frame.locator('#btnNextEp').getAttribute('title'), /第二集/)
  await checkControls(page)
  await send({ type: 'setFullscreenMode', enabled: false })
  await frame.locator('#topBar').waitFor({ state: 'hidden' })
  await stage.hover()
  await page.mouse.move(1, 1)
  await delay(200)
  await waitHud(true)
  await read(v => v.play())
  await stage.hover()
  await page.mouse.move(1, 1)
  await delay(250)
  assert(await stage.evaluate(s => !s.matches('.show-hud,.hide-cursor')), 'leaving a playing video hides the controls')
  await stage.hover()
  await waitHud(true)
  await delay(1850)
  assert(await stage.evaluate(s => s.matches('.hide-cursor:not(.show-hud)')), 'idle inside hides the cursor')
  await stage.hover()
  await frame.locator('#btnSpeed').click()
  await page.mouse.move(1, 1)
  await delay(250)
  assert(await stage.evaluate(s => s.matches('.show-hud')))
  await press('Escape')
  await video.focus()
  await page.keyboard.press('/')
  await frame.locator('#dmComposeInput:focus').waitFor()
  await page.mouse.move(1, 1)
  await delay(230)
  assert(await stage.evaluate(s => s.matches('.show-hud')))
  for (const key of ['q', 'w', 'e', 'F12', 'Shift+/', 'ArrowRight']) await page.keyboard.press(key)
  await delay(150)
  assert.deepEqual(await actions(), [])
  assert(!await page.locator('body.fullscreen').count())
  assert(await frame.locator('#shortcutHelp').isHidden())
  await page.keyboard.press('Escape')
  await press('Shift+/')
  await frame.locator('#shortcutHelp[open]').waitFor()
  await page.keyboard.press('Escape')
  await frame.locator('#shortcutHelp').waitFor({ state: 'hidden' })
  await press('F12')
  await see('body.fullscreen')
  await frame.locator('#topBar').waitFor()
  await press('F12')
  await see('body:not(.fullscreen)')

  await read(v => { v.pause(); v.currentTime = 1 })
  await press('ArrowRight')
  assert(Math.abs(await read(v => v.currentTime) - 6) < 0.1)
  await press('Shift+.')
  assert.equal(await read(v => v.defaultPlaybackRate), 1.25)
  // Drain the intentional speed change before isolating temporary 3x input.
  await page.waitForFunction(() => window.playerMessages.some(m => m.type === 'settingsChanged' && m.playbackRate === 1.25))
  await page.evaluate(() => { window.playerMessages.length = 0 })
  for (const trigger of ['keyup', 'blur', 'outer']) {
    if (trigger === 'outer') await page.locator('[data-action=sidebar]').focus()
    else await video.focus()
    await page.keyboard.down('ArrowRight')
    await delay(320)
    await page.keyboard.down('ArrowRight')
    assert.equal(await read(v => v.playbackRate), 3)
    assert.equal(await read(v => v.defaultPlaybackRate), 1.25)
    assert(await frame.locator('#boostOsd').isVisible())
    if (trigger === 'blur') {
      await page.locator('[data-action=sidebar]').focus()
      assert.equal(await read(v => v.playbackRate), 1.25)
    }
    await page.keyboard.up('ArrowRight')
    await frame.locator('#boostOsd').waitFor({ state: 'hidden' })
    assert.equal(await read(v => v.playbackRate), 1.25)
    assert(Math.abs(await read(v => v.currentTime) - 6) < 0.1)
  }
  await read(v => v.play())
  await video.focus()
  await page.keyboard.down('ArrowRight')
  await frame.locator('#boostOsd').waitFor()
  const position = await read(v => v.currentTime)
  await delay(350)
  const elapsed = await read(v => v.currentTime) - position
  assert(elapsed > 0.65 && elapsed < 3, '3x advances the real media clock')
  await read(v => v.ownerDocument.dispatchEvent(new Event('visibilitychange')))
  await frame.locator('#boostOsd').waitFor({ state: 'hidden' })
  await page.keyboard.up('ArrowRight')
  assert.equal(await read(v => v.playbackRate), 1.25)
  await read(v => v.pause())
  assert.deepEqual(await page.evaluate(() => window.playerMessages.filter(m => m.type === 'settingsChanged')), [])
  await press('Shift+,')
  await video.focus()
  await page.keyboard.down('q')
  await page.locator('#searchInput').focus()
  await delay(650)
  await page.keyboard.up('q')
  assert.deepEqual(await actions(), [], 'focus loss cancels a pending triple')
  await press('q')
  await see('#login')
  await page.click('#webLogin')
  await see('#logout')
  await page.waitForFunction(start => window.fixtureCalls.slice(start).some(c => c.name === 'GetVideoRelationStatus'), start)
  await press('q')
  await see('[data-action=like][aria-pressed=true]')
  await page.locator('[data-action=sidebar]').focus()
  await page.keyboard.down('q')
  await delay(680)
  await page.keyboard.up('q')
  await press('w')
  await press('e')
  await see('.watch-picker')
  await press('e')
  await page.locator('.watch-picker').waitFor({ state: 'hidden' })
  assert.deepEqual(await actions(), ['like', 'like', 'triple', 'coin', 'favorite', 'favorite'])
  const calls = await page.evaluate(start => window.fixtureCalls.slice(start).map(c => c.name), start)
  for (const name of ['LikeVideo', 'TripleVideo', 'CoinVideo', 'GetFavoriteFolders'])
    assert.equal(calls.filter(n => n === name).length, 1, name)
  await press('s')
  await see('.watch-share')
  await press('Escape')
  await page.locator('.watch-share').waitFor({ state: 'hidden' })
  await press('a')
  await frame.locator('#audioOnlyOverlay').waitFor()
  await press('a')
  await press('l')
  assert.equal(await frame.locator('#btnAutoPlay').getAttribute('aria-checked'), 'false')
  await press('l')
  console.log('HUD, focus, short/held keys, temporary speed, mock actions, F12 and shortcut help OK')

  await press(']')
  await ready('第二集')
  assert(await frame.locator('#btnNextEp').isDisabled())
  assert(await frame.locator('#btnPrevEp').isEnabled())
  await press(']')
  await press('Alt+ArrowLeft')
  await see('#grid :text("Linux 开发")')
  await see('#floatBar')
  await frame.locator('#stage.mini-mode').waitFor()
  assert.deepEqual(await navPositions(), arrowPositions, 'the arrows stay in place across pages')
  assert.equal(await page.locator('#dock button').count(), 3, 'only swap, expand and stop in the preview')
  assert(await frame.locator('#btnMini').isHidden())
  assert(await frame.locator('#btnPrevEp').isHidden())
  await page.evaluate(() => {
    const iframe = document.querySelector('#player iframe')
    const video = iframe.contentDocument.querySelector('video')
    window.kept = { iframe, video, src: video.currentSrc }
  })
  await press('Alt+ArrowRight')
  await see('#minimizePlayer')
  await ready('第二集')
  assert(await page.evaluate(() => window.kept.iframe === document.querySelector('#player iframe') &&
    window.kept.video.currentSrc === window.kept.src && !window.kept.video.paused))
  await frame.locator('#btnPrevEp').click()
  await ready('第一集')
  await press('Shift+n')
  await ready('第二集')
  await finishVideo()
  await frame.locator('#endCountdownLabel').filter({ hasText: '5 秒' }).waitFor()
  await page.click('#sidebar [data-page=settings]')
  const slider = page.locator('#autoPlayCountdownSeconds')
  assert.equal(await slider.inputValue(), '5')
  await slider.press('ArrowRight')
  await page.waitForFunction(async () => (await window.desk.api('LoadSettings')).autoPlayCountdownSeconds === 6)
  await frame.locator('#endCountdownLabel').filter({ hasText: '6 秒' }).waitFor({ state: 'attached' })
  await page.click('#floatReturn')
  await frame.locator('#btnEndCancelAuto').click()
  await send({ type: 'updateSettings', settings: { autoPlayCountdownSeconds: 10 } })
  await delay(200)
  assert(await frame.locator('#btnEndCancelAuto').isHidden(), 'cancel must survive a settings change')
  await press('r')
  await frame.locator('#endOverlay').waitFor({ state: 'hidden' })
  await finishVideo()
  await frame.locator('#endCountdownLabel').filter({ hasText: '10 秒' }).waitFor()
  await frame.locator('#btnEndPlayNow').click()
  await ready('独立游戏试玩')
  assert(await frame.locator('#btnPrevEp').isHidden() && await frame.locator('#btnNextEp').isHidden())
  await page.click('#back')
  await ready('第二集')
  await page.click('#forward')
  await ready('独立游戏试玩')
  for (let i = 0; i < 3; i++) {
    await page.click('#minimizePlayer')
    await see('#preferences')
    assert.match(await page.locator('#forward').getAttribute('title'), /独立游戏试玩/)
    assert.doesNotMatch(await page.locator('#back').getAttribute('title'), /独立游戏试玩/)
    await page.click(i === 0 ? '#forward' : '#floatReturn')
    await see('#minimizePlayer')
    await ready('独立游戏试玩')
    assert.match(await page.locator('#back').getAttribute('title'), /第二集/)
  }
  await page.click('#back')
  await ready('第二集')
  await page.click('#minimizePlayer')
  await page.click('#floatReturn')
  await page.click('#forward')
  await ready('独立游戏试玩')
  await page.click('#minimizePlayer')
  await see('#preferences')
  await slider.press('ArrowLeft')
  await page.click('#floatReturn')
  await search('BV1col000001')
  await ready('合集视频 1')
  assert(await frame.locator('#btnPrevEp').isDisabled())
  await frame.locator('#btnNextEp').click()
  await ready('合集视频 2')
  assert(await frame.locator('#btnNextEp').isDisabled())
  await page.keyboard.press('Alt+ArrowLeft')
  await ready('合集视频 1')
  await send({ type: 'updateSettings', settings: { autoPlayCountdownSeconds: 1 } })
  await finishVideo()
  await frame.locator('#endCountdownLabel').filter({ hasText: '3 秒' }).waitFor()
  await page.click('#minimizePlayer')
  await see('#preferences')
  await ready('合集视频 2')
  await see('#floatBar')
  assert.match(await page.locator('#forward').getAttribute('title'), /合集视频 2/)
  await page.click('#forward')
  await see('#minimizePlayer')
  await ready('合集视频 2')
  await page.click('#back')
  await ready('合集视频 1')
  await search('ep1221')
  await ready('第 1 话')
  assert(await page.locator('#forward').isDisabled())
  await press(']')
  await ready('第 2 话')
  await page.click('#back')
  await ready('第 1 话')
  await search('live:95')
  await ready('直播测试')
  assert(await frame.locator('#btnPrevEp').isHidden() && await frame.locator('#btnNextEp').isHidden())
  const before = await actions()
  for (const key of ['q', 'w', 'e', 'ArrowRight']) await press(key)
  assert.deepEqual(await actions(), before)
  await page.click('#minimizePlayer')
  await see('#preferences')
  await see('#floatBar')
  await page.click('#floatStop')
  await page.click('#logout')
  console.log('Part, series, collection, related video, live, history, floating continuity and countdown sync OK')
}

async function checkControls(page) {
  const failures = await page.evaluate(async () => {
    const iframe = document.querySelector('#player iframe')
    const doc = iframe.contentDocument
    const win = iframe.contentWindow
    const rect = selector => doc.querySelector(selector).getBoundingClientRect()
    const nextPaint = () => new Promise(resolve => win.requestAnimationFrame(() => win.requestAnimationFrame(resolve)))
    const failures = []
    const oldStyle = iframe.style.cssText
    const quality = doc.querySelector('#btnQuality')
    const label = quality.textContent
    quality.textContent = '1080P 高码率 高清'
    const total = doc.querySelector('#timeTotal')
    const oldTime = total.textContent
    const current = doc.querySelector('#timeCurrent')
    const speed = doc.querySelector('#btnSpeed')
    const oldSpeed = speed.textContent
    const oldCurrent = current.textContent
    current.textContent = total.textContent = '11:23:45'
    speed.textContent = '1.25x'
    for (const fullscreen of [false, true]) {
      win.postMessage({ type: 'setFullscreenMode', enabled: fullscreen }, location.origin)
      for (const width of [1280, 1110, 960, 940, 914, 870, 800, 760, 720, 716, 690, 600, 560, 521, 480, 447, 420, 400, 394, 360, 355, 320]) {
        iframe.style.width = width + 'px'
        iframe.style.height = (width === 400 ? 680 : Math.round(width * 9 / 16)) + 'px'
        await nextPaint()
        const left = rect('.ctrl-left'), right = rect('.ctrl-right'), dm = rect('#dmComposerWrap')
        const inline = fullscreen && width >= 1110
        const bad = rect('#stage').width !== width ||
          Math.abs(left.y - right.y) > 5 || left.right > right.left || left.left < 0 || right.right > width ||
          !rect('#btnPrevEp').width || !rect('#btnNextEp').width || !rect('#dmComposeInput').width ||
          (inline ? left.right > dm.left || dm.right > right.left : dm.top < Math.max(left.bottom, right.bottom)) ||
          rect('#dmComposeForm').right > rect('#btnShortcuts').left || rect('#btnShortcuts').right > width ||
          (rect('#topBar').height > 0) !== fullscreen
        if (bad) failures.push({ width, fullscreen, left: left.toJSON(), right: right.toJSON(), dm: dm.toJSON() })
      }
    }
    iframe.style.cssText = oldStyle
    current.textContent = oldCurrent
    speed.textContent = oldSpeed
    total.textContent = oldTime
    quality.textContent = label
    return failures
  })
  assert.equal(failures.length, 0, JSON.stringify(failures.slice(0, 3)))
  console.log('44 windowed and fullscreen layouts: controls aligned, composer clear of buttons and volume')
}

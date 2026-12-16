import { createPlayer } from './watch.js'
import { desk } from './bridge.js'

const api = (method, args) => desk.api(method, args)
const $ = selector => document.querySelector(selector)
const $$ = selector => document.querySelectorAll(selector)
const viewport = $('#viewport')
const grid = $('#grid')
const status = $('#status')
const toolbar = $('#toolbar')
const loginDialog = $('#login')
const menu = $('#menu')
const systemLight = matchMedia('(prefers-color-scheme: light)')
const themes = ['深色剧场风', '清爽浅色风', '跟随系统']
const mediaPages = new Set(['watchlater', 'history', 'favorites'])
const sessionLists = new Map()
const backStack = []
const forwardStack = []
const lastRoute = new Map()
const defaults = { home: 'rcmd', live: 'discover', bangumi: 'my_anime', search: 'totalrank', space: 'pubdate' }

let user = null
let settings = { themeMode: 0, blockedAuthors: [], blockedKeywords: [], preferredQuality: 80,
  defaultVolume: 0.85, defaultMuted: false, defaultPlaybackRate: 1,
  danmakuEnabled: true, advancedDanmakuEnabled: true, danmakuScale: 1, danmakuSpeed: 1, danmakuOpacity: .85, danmakuAreaRatio: .65, danmakuStroke: 'heavy',
  subtitleEnabled: true, subtitleScale: 1, subtitleBgOpacity: .62,
  autoPlayNext: true, loopSingle: false, autoPlayCountdownSeconds: 5,
  panelPlacementComments: 'side', panelPlacementDescription: 'bottom',
  panelPlacementRelated: 'side', panelPlacementDanmaku: 'side', panelPlacementPlaylist: 'side' }
let route = {}
let currentList = null
let nowPlaying = null
let toastTimer, searchGeneration = 0, sessionGeneration = 0
let sessionKnown = false

const player = createPlayer($('#player'), {
  user: () => user, settings: () => settings, saveSettings, toast, login, space, play, back, forward, focusSearch, updateMedia, image,
  playFromPlayer: item => route.media ? play(item) : run(() => player.play(mediaTarget(item))),
  nowPlaying: updateDock, invalidate, invalidateBangumi: () => invalidate('bangumi'),
  fullscreen: on => document.body.classList.toggle('fullscreen', on),
  mini: on => document.body.classList.toggle('mini', on)
})

function el(tag, cls, text) {
  const node = document.createElement(tag)
  if (cls) node.className = cls
  if (text != null) node.textContent = text
  return node
}

function icon(name) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
  svg.setAttribute('aria-hidden', 'true')
  const use = document.createElementNS(svg.namespaceURI, 'use')
  use.setAttribute('href', '#i' + name)
  svg.append(use)
  return svg
}

function image(url) {
  if (!url) return ''
  return url.startsWith('//') ? 'https:' + url : url.replace(/^http:/i, 'https:')
}

function img(url, lazy = true) {
  const node = el('img')
  node.alt = ''
  node.draggable = false
  if (lazy) node.loading = 'lazy'
  if (url) node.src = image(url)
  return node
}

function button(text, click, cls = '') {
  const node = el('button', cls, text)
  node.type = 'button'
  node.onclick = click
  return node
}

function errorText(error) {
  return (error?.message || '操作失败，请稍后重试').replace(/^Error invoking remote method '[^']+': (Error: )?/, '')
}

function toast(text) {
  clearTimeout(toastTimer)
  $('#toast').textContent = text
  $('#toast').hidden = false
  toastTimer = setTimeout(() => { $('#toast').hidden = true }, 3000)
}

async function run(action, control) {
  if (control) control.disabled = true
  try { return await action() }
  catch (error) {
    if (loginDialog.open) $('#loginNotice').textContent = errorText(error)
    else toast(errorText(error))
  } finally {
    if (control) control.disabled = false
  }
}

// Keep the same frame in the page when switching between playback and
// browsing. Moving the iframe into another container would restart it.
function placePlayer() {
  const floating = !!nowPlaying && route.page !== 'player'
  $('#player').hidden = !nowPlaying && route.page !== 'player'
  player.setFloating(floating)
}

function updateDock(track) {
  // Keep an immediately resumable preview in sync when a part ends or
  // auto-play selects another video. Never navigate away from a list here.
  if (!route.media && track && nowPlaying && sameRoute(nextForward()?.route.media, nowPlaying.media)) {
    const group = forwardStack.at(-1)
    const step = { route: { page: 'player', media: track.media }, title: track.title }
    if (track.newVideo || track.changedEpisode) {
      forwardStack.splice(0, forwardStack.length - 1)
      pushRoute(group, step)
    } else group[group.length - 1] = step
    updateHistoryButtons()
  }
  nowPlaying = track
  placePlayer()
  if (!track) return
  const title = track.title || 'BiliDesk'
  $('#miniTitle').textContent = title
  $('#floatTitle').textContent = $('#floatTitle').title = title
}

async function restore() {
  if (document.body.matches('.mini')) await run(() => desk.window('restore'))
  if (document.body.matches('.fullscreen')) await run(() => desk.window('exitFullscreen'))
}

function pushRoute(stack, entry) {
  stack.push(entry)
  if (stack.length > 100) stack.shift()
}

function currentStep() {
  let title
  if (route.media) title = nowPlaying?.title || '播放页'
  else if (route.page === 'search') title = '搜索 · ' + route.keyword
  else if (route.page === 'space') title = currentList?.profile?.name ? currentList.profile.name + '的空间' : '个人空间'
  else title = $('#sidebar [data-page="' + route.page + '"]')?.title
  return { route, title }
}

const sameRoute = (a, b) => JSON.stringify(a) === JSON.stringify(b)
const nextForward = () => forwardStack.at(-1)?.at(-1)

function updateHistoryButtons() {
  for (const [id, step, verb, arrow] of [
    ['#back', backStack.at(-1), '后退', '←'], ['#forward', nextForward(), '前进', '→']
  ]) {
    $(id).disabled = !step
    $(id).title = verb + (step?.title ? '到「' + step.title + '」' : '') + ' (Alt+' + arrow + ')'
  }
  $('#minimizePlayer').hidden = route.page !== 'player'
}

function navigate(next, push = true, refresh = false) {
  if (next.page !== 'player') restore()
  searchGeneration++
  if (currentList) currentList.scroll = viewport.scrollTop
  const sameVideo = route.media?.bvid && route.media.bvid === next.media?.bvid
  if (route.page && push && !sameVideo && !sameRoute(route, next)) {
    if (!route.media && next.media && sameRoute(nextForward()?.route, next)) {
      takeForward()
    } else {
      pushRoute(backStack, currentStep())
      forwardStack.length = 0
    }
  }
  route = next
  currentList = null
  lastRoute.set(route.page, route)
  if (route.page === 'search') $('#searchInput').value = route.keyword
  updateHistoryButtons()
  placePlayer()
  $('#preferences').hidden = route.page !== 'settings'
  $('#browse').hidden = route.page === 'player' || !$('#preferences').hidden
  for (const node of $$('[data-page]')) node.classList.toggle('selected', node.dataset.page === route.page)
  $('.accountBox').classList.toggle('selected', route.page === 'space' && user?.mid === route.mid)
  if (route.page === 'settings') renderSettings()
  if (!$('#browse').hidden) showList(route, refresh)
}

function openPage(page) {
  const next = lastRoute.get(page) || { page, tab: defaults[page] }
  navigate(next)
}

function restoreStep(step) {
  if (step.route.media) play(step.route.media, false)
  else navigate(step.route, false)
}

function back() {
  if (!backStack.length) return
  pushRoute(forwardStack, [currentStep()])
  restoreStep(backStack.pop())
}

function takeForward() {
  const group = forwardStack.pop()
  pushRoute(backStack, currentStep())
  const target = group.pop()
  for (const step of group) pushRoute(backStack, step)
  return target
}

function forward() {
  if (forwardStack.length) restoreStep(takeForward())
}

function minimizePlayer() {
  if (!route.media) return
  $('#player').classList.remove('float-left')
  // Fold this run of videos into one forward action. Expanding restores
  // the intervening entries without loading their streams.
  const start = backStack.findLastIndex(step => !step.route.media) + 1
  const group = backStack.splice(start)
  group.push(currentStep())
  pushRoute(forwardStack, group)
  navigate(backStack.pop()?.route || { page: 'home', tab: 'rcmd' }, false)
}

function space(mid) {
  if (Number(mid) > 0) navigate({ page: 'space', mid, tab: 'pubdate' })
}

function mediaTarget(item) {
  if (item.roomId > 0) return { roomId: item.roomId }
  if (item.seasonId > 0 || item.epId > 0) return { seasonId: item.seasonId, epId: item.epId }
  return { bvid: item.bvid, cid: item.cid, ...(item.page > 0 ? { page: item.page } : {}) }
}

// Resolve aliases and capture the selected part without adding a history
// step. Switching a series to a different episode is a new media visit.
function updateMedia(media, changedEpisode = false) {
  if (route.page !== 'player') return
  if (changedEpisode) {
    pushRoute(backStack, currentStep())
    forwardStack.length = 0
  }
  route = { page: 'player', media }
  lastRoute.set('player', route)
  updateHistoryButtons()
}

function play(item, push = true) {
  const media = player.matches(item) ? player.current() : mediaTarget(item)
  navigate({ page: 'player', media }, push)
  return run(() => player.play(media))
}

async function search(rawInput) {
  if (!rawInput) return
  const request = ++searchGeneration
  const resolved = await api('ResolveInput', { rawInput })
  if (request !== searchGeneration) return
  if (resolved) {
    if (resolved.kind === 'live' && Number(resolved.roomId) > 0) return play({ roomId: resolved.roomId })
    if (resolved.kind === 'bangumi' && (Number(resolved.seasonId) > 0 || Number(resolved.epId) > 0)) {
      return play({
        seasonId: Number(resolved.seasonId) > 0 ? resolved.seasonId : undefined,
        epId: Number(resolved.epId) > 0 ? resolved.epId : undefined
      })
    }
    if (resolved.kind === 'video' && resolved.bvidOrAid) {
      return play({
        bvid: resolved.bvidOrAid,
        cid: Number(resolved.cid) > 0 ? resolved.cid : undefined,
        page: Number(resolved.page) > 0 ? Number(resolved.page) : undefined
      })
    }
    if (resolved.kind === 'space' && Number(resolved.mid) > 0) return openSpace(resolved.mid)
  }
  navigate({ page: 'search', keyword: rawInput, tab: 'totalrank' })
}

$('#searchInput').addEventListener('paste', event => {
  const text = event.clipboardData?.getData('text/plain')
  if (!text || (!text.includes('\r') && !text.includes('\n'))) return
  event.preventDefault()
  const flattened = text.replace(/\r\n|\r|\n/g, ' ')
  const input = $('#searchInput')
  const start = input.selectionStart ?? input.value.length
  const end = input.selectionEnd ?? input.value.length
  input.setRangeText(flattened, start, end, 'end')
})

$('#search').onsubmit = event => {
  event.preventDefault()
  $('#searchInput').blur()
  run(() => search($('#searchInput').value.trim()))
}
for (const node of $$('[data-page]')) node.onclick = () => openPage(node.dataset.page)
for (const node of $$('[data-window]')) node.onclick = () => run(async () => {
  const result = await desk.window(node.dataset.window)
  if (typeof result === 'string' && result) throw Error(result)
})
$('#back').onclick = back
$('#forward').onclick = forward
$('#minimizePlayer').onclick = minimizePlayer
document.addEventListener('mouseup', event => {
  if (event.button !== 3 && event.button !== 4) return
  event.preventDefault()
  if (event.button === 3) back()
  else forward()
})
$('#collapse').onclick = () => saveSettings({ sidebarCollapsed: !settings.sidebarCollapsed })
$('#theme').onclick = () => {
  saveSettings({ themeMode: (settings.themeMode + 1) % 3 })
  toast('已切换至' + themes[settings.themeMode])
}
$('#floatTitle').onclick = $('#floatReturn').onclick = () => play(player.current())
$('#floatStop').onclick = () => { player.stop(); updateDock(null) }
$('#floatSide').onclick = () => $('#player').classList.toggle('float-left')

window.addEventListener('desk-mode', ({ detail }) => {
  document.body.classList.toggle('mini', detail.mini)
  document.body.classList.toggle('fullscreen', detail.fullscreen)
})
async function focusSearch() {
  await restore()
  $('#searchInput').focus()
  $('#searchInput').select()
}

function handleKey(event) {
  if (event.isComposing || document.querySelector('dialog[open],:popover-open')) return
  if (event.ctrlKey && event.code === 'KeyK') {
    event.preventDefault()
    return focusSearch()
  }
  if (event.code !== 'Escape' && (event.target?.isContentEditable ||
      event.target?.matches?.('input,select,textarea'))) return
  if (event.altKey && ['ArrowLeft', 'ArrowRight'].includes(event.code)) {
    event.preventDefault()
    if (!event.repeat) (event.code === 'ArrowLeft' ? back : forward)()
  } else if (route.page === 'player' || (nowPlaying &&
      (document.body.matches('.mini,.fullscreen') || ['KeyP', 'KeyF', 'F12'].includes(event.code)))) {
    player.key(event)
  }
}

document.addEventListener('keydown', handleKey)
document.addEventListener('keyup', event => {
  if (['ArrowRight', 'KeyQ'].includes(event.code)) player.releaseKey(event)
})
window.addEventListener('blur', () => player.cancelKeys())
document.addEventListener('focusin', e => {
  if (e.target.isContentEditable || e.target.matches('input,textarea,select')) player.cancelKeys()
})
window.addEventListener('desk-fullscreen-key', () => {
  // The main process consumes F12 before Chromium. Keep editing focus intact
  // even when the active element lives inside the same-origin player frame.
  const active = document.activeElement
  const target = active?.contentDocument?.activeElement || active
  handleKey({ code: 'F12', target, preventDefault() {} })
})

// Route-specific controls. A filter change always starts a new pagination
// cursor. Restoring a previous route restores its original scroll position.
function tabs(pairs, selected, choose, cls = 'tabs') {
  const group = el('div', cls)
  for (const [value, text] of pairs) {
    const tab = button(text, () => choose(value), value === selected ? 'selected' : '')
    tab.dataset.tab = value
    tab.setAttribute('aria-pressed', String(value === selected))
    group.append(tab)
  }
  return group
}

function renderToolbar(r, list) {
  const { page, tab, filter } = r
  const row = el('div', 'row')
  toolbar.replaceChildren(row)
  const setTab = tab => navigate({ ...r, tab, filter: undefined, day: undefined }, false)
  const setFilter = filter => navigate({ ...r, filter, day: undefined }, false)
  const refresh = button(({ home: '换一批', dynamic: '刷新动态', live: '刷新直播' })[page] || '刷新',
    () => navigate(r, false, true))
  refresh.id = 'refresh'
  refresh.prepend(icon('Refresh'))
  refresh.disabled = !!list.loading
  switch (page) {
    case 'home':
      row.append(tabs([['rcmd', '个性推荐'], ['popular', '全站热门']], tab, setTab),
        el('span', 'hint', '下滑自动续载 · 点击 UP 主名称直达主页'))
      break
    case 'dynamic':
      row.append(el('h2', '', '关注动态'), el('span', 'hint', '你关注的 UP 主最新投稿'))
      break
    case 'search':
      row.append(el('h2', '', '搜索　' + r.keyword), tabs([['totalrank', '综合排序'], ['click', '播放最多'],
        ['pubdate', '最新发布'], ['dm', '弹幕最多']], tab, setTab))
      return
    case 'space':
      row.append(el('h2', '', '投稿视频'), tabs([['pubdate', '最新发布'], ['click', '最多播放'], ['stow', '最多收藏']], tab, setTab))
      return
    case 'live':
      row.append(tabs([['discover', '热门直播'], ['following', '关注正在播']], tab, setTab),
        el('span', 'hint', '粘贴 live.bilibili.com/房间号 直接进入直播间'))
      if (tab === 'discover') toolbar.append(tabs([[0, '热门全部'], [2, '网游'], [3, '手游'], [6, '单机游戏'],
        [9, '虚拟主播'], [1, '娱乐'], [5, '电台'], [11, '知识'], [10, '生活']], filter ?? 0, setFilter, 'filters'))
      break
    case 'bangumi':
      row.append(tabs([['my_anime', '我的追番'], ['my_cinema', '我的追剧'], ['timeline', '新番时间表'],
        ['popular', '热门索引']], tab, setTab))
      if (list.total) row.append(el('span', 'hint', '共 ' + list.total + ' 部'))
      if (tab === 'timeline') {
        toolbar.append(tabs([[1, '番剧放送表'], [4, '国创放送表']], filter ?? 1, setFilter, 'filters'))
        if (list.days?.length) toolbar.append(tabs(list.days.map((d, i) => [i, d.dayLabel]), list.day,
          day => { list.day = day; list.scroll = 0; renderList(list) }, 'filters'))
      } else if (tab === 'popular') {
        toolbar.append(tabs([[1, '番剧'], [4, '国创'], [3, '纪录片'], [2, '电影'], [5, '电视剧']], filter ?? 1, setFilter, 'filters'))
      } else {
        toolbar.append(tabs([[0, '全部'], [2, '在看'], [1, '想看'], [3, '看过']], filter ?? 0, setFilter, 'filters'))
      }
      break
    default:
      row.append(tabs([['watchlater', '稍后再看'], ['history', '历史记录'], ['favorites', '我的收藏夹']], page, openPage))
      if (list.folders?.length) {
        const picker = el('select')
        picker.setAttribute('aria-label', '选择收藏夹')
        for (const folder of list.folders) picker.add(new Option(folder.displayTitle, folder.id))
        picker.value = list.folder
        picker.onchange = () => setFilter(picker.value)
        row.append(picker)
      }
  }
  row.append(refresh)
}

function renderProfile(list) {
  const profile = list.profile
  const root = $('#profile')
  root.replaceChildren()
  if (!profile) {
    if (list.profileError) root.append(el('p', '', list.profileError))
    return
  }
  const row = el('div', 'profileRow')
  const bio = el('div')
  bio.append(el('strong', '', profile.name), el('b', '', profile.level ? 'LV' + profile.level : ''),
    el('small', '', profile.verifyTitle || profile.vipLabel), el('p', '', profile.sign))
  if (profile.followerText != null) bio.append(el('p', '', '粉丝 ' + profile.followerText + '　关注 ' + profile.followingText))
  if (list.profileError) bio.append(el('p', '', list.profileError))
  if (profile.faceUrl) row.append(img(profile.faceUrl))
  row.append(bio)
  if (profile.mid === user?.mid) row.append(el('b', '', '我的主页'))
  else row.append(button(profile.isFollowing ? '已关注' : '＋ 关注 UP', event => {
    if (!user) return login()
    run(async () => {
      const follow = !profile.isFollowing
      const result = await api('ModifyFollow', { targetMid: profile.mid, follow })
      if (!result.ok) throw Error(result.message)
      profile.isFollowing = follow
      for (const page of ['space', 'dynamic', 'live']) invalidate(page)
      if (list === currentList) renderProfile(list)
      toast(result.message || (follow ? '已关注' : '已取消关注'))
    }, event.currentTarget)
  }, 'primary'))
  row.append(button('浏览器打开主页', () => run(() => desk.openExternal('https://space.bilibili.com/' + profile.mid))))
  root.append(row)
}

function context(event, entries) {
  event.preventDefault()
  menu.replaceChildren()
  for (const [label, action] of entries) {
    menu.append(button(label, () => { menu.hidePopover(); run(action) }))
  }
  menu.showPopover()
  menu.style.left = Math.max(0, Math.min(event.clientX, innerWidth - menu.offsetWidth)) + 'px'
  menu.style.top = Math.max(0, Math.min(event.clientY, innerHeight - menu.offsetHeight)) + 'px'
}

function card(item, page) {
  const live = page === 'live'
  const show = page === 'bangumi'
  const video = !live && !show
  const mid = live ? item.uid : item.authorMid
  const target = live ? { roomId: item.roomId }
    : show ? { seasonId: Number(item.seasonId) ? item.seasonId : undefined,
      epId: Number(item.episodeId) ? item.episodeId : undefined }
      : { bvid: item.bvid, cid: Number(item.cid) ? item.cid : undefined }
  const url = live ? 'https://live.bilibili.com/' + item.roomId
    : show ? 'https://www.bilibili.com/bangumi/play/' + (target.epId ? 'ep' + target.epId : 'ss' + target.seasonId)
      : 'https://www.bilibili.com/video/' + item.bvid
  const open = () => play(target)
  const visit = () => space(mid)
  const later = async () => {
    if (!user) return login()
    const result = await api('AddWatchLater', { bvid: item.bvid })
    if (result.ok) invalidate('watchlater')
    toast(result.message || (result.ok ? '已加入稍后再看' : '添加失败'))
  }
  const root = el('article', 'card')
  const cover = button('', open, 'cover')
  cover.setAttribute('aria-label', '播放 ' + item.title)
  cover.append(img(item.coverUrl))
  const badge = live ? 'LIVE' : show ? item.badge : item.reason || item.badge
  if (badge) cover.append(el('span', 'badge', badge))
  const info = el('span', 'info')
  if (live) info.append(el('span', 'ellipsis', item.areaName), el('b', '', item.displayViewerText))
  else if (show) info.append(el('span', 'ellipsis', item.indexShow), el('strong', '', item.scoreText))
  else info.append(icon('Play'), item.viewCountText || '0', '　弹 ' + (item.danmakuCountText || '0'), el('b', '', item.durationText))
  cover.append(info)
  const title = button(item.title, open, 'title')
  title.title = item.title
  const meta = el('div', 'meta')
  if (show) meta.append(el('span', 'ellipsis', item.secondaryLine))
  else {
    const author = button('', visit, 'author')
    author.title = '点击进入个人主页'
    author.append(live ? img(item.anchorFace) : el('b', '', 'UP'), el('span', 'ellipsis', live ? item.anchorName : item.authorName))
    meta.append(author)
    if (video) meta.append(el('time', '', item.pubDateText))
  }
  root.append(cover, title, meta)
  if (video) root.append(button('＋ 稍后再看', event => run(later, event.currentTarget), 'later'))
  root.oncontextmenu = event => {
    const entries = [['立即播放', open]]
    if (video) entries.push(['加入稍后再看', later])
    if (Number(mid)) entries.push([live ? '进入主播个人空间' : '访问 UP 主个人空间', visit])
    entries.push(['复制链接', async () => { await navigator.clipboard.writeText(url); toast('已复制链接') }],
      ['在外部浏览器中打开', () => desk.openExternal(url)])
    if (video && item.authorName) entries.push(['在本地屏蔽该 UP 主', () => addBlock('blockedAuthors', item.authorName)])
    context(event, entries)
  }
  return root
}

// Keep paging state and filters together so late replies cannot append
// to another tab. Disk snapshots are limited to the first page.
const bypassDisk = new Set()
function invalidate(page) {
  for (const [key, list] of sessionLists) if (list.route.page === page) sessionLists.delete(key)
  bypassDisk.add(page)
}

async function diskKey(key) {
  const hash = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(key))
  return Array.from(new Uint8Array(hash), byte => byte.toString(16).padStart(2, '0')).join('')
}

function gated({ page, tab }) {
  return !user && (mediaPages.has(page) || page === 'dynamic' ||
    (page === 'live' && tab === 'following') || (page === 'bangumi' && tab.startsWith('my_')))
}

function showList(r, refresh) {
  const key = JSON.stringify([user?.mid ?? 'guest', r])
  const previous = sessionLists.get(key)
  if (previous && !refresh) {
    currentList = previous
    renderList(previous)
    return
  }
  const list = { route: r, items: [], scroll: 0, more: true, page: 0, generation: sessionGeneration,
    freshIdx: r.page === 'home' && r.tab === 'rcmd' ? previous?.freshIdx || 0 : 0 }
  currentList = list
  sessionLists.set(key, list)
  if (sessionLists.size > 30) sessionLists.delete(sessionLists.keys().next().value)
  if (gated(r)) return renderList(list)
  load(list, !refresh && !bypassDisk.has(r.page) ? key : null)
}

function blocked(item) {
  return settings.blockedAuthors.some(name => name.toLowerCase() === item.authorName?.toLowerCase()) ||
    settings.blockedKeywords.some(word => item.title?.toLowerCase().includes(word.toLowerCase()))
}

function appendCards(list, items) {
  const fragment = document.createDocumentFragment()
  for (const item of items) {
    if (list.route.page !== 'home' || !blocked(item)) fragment.append(card(item, list.route.page))
  }
  grid.append(fragment)
}

function renderList(list) {
  if (currentList !== list) return
  renderToolbar(list.route, list)
  renderProfile(list)
  grid.replaceChildren()
  grid.classList.toggle('posters', list.route.page === 'bangumi')
  status.replaceChildren()
  if (gated(list.route)) {
    status.append(icon('User'), el('h2', '', '登录后即可查看' + ({
      dynamic: '关注动态', live: '关注的直播间', bangumi: '追番与追剧', history: '观看历史',
      watchlater: '稍后再看', favorites: '收藏夹'
    })[list.route.page]), button('立即登录 B 站', login, 'primary'))
    return
  }
  if (list.loading && !list.page) {
    for (let i = 0; i < 12; i++) grid.append(el('div', 'skeleton'))
  } else appendCards(list, list.days?.[list.day]?.episodes || list.items)
  viewport.scrollTop = list.scroll
  renderStatus(list)
}

function renderStatus(list) {
  status.replaceChildren()
  if ($('#refresh')) $('#refresh').disabled = list.loading
  if (list.loading) {
    if (list.page) status.textContent = '正在加载更多…'
  } else if (list.error) {
    status.append(el('p', '', list.error), button('重试', () => load(list)))
  } else {
    if (!grid.children.length) status.append(el('p', '', '暂无内容'))
    if (list.more) status.append(button('加载更多', () => load(list)))
  }
}

async function fetchPage(list) {
  const { page: section, keyword, filter, tab, mid } = list.route
  const page = list.page + 1
  const paging = { page, pageSize: 24 }
  switch (section) {
    case 'home':
      if (tab === 'rcmd') return api('GetRecommendedFeed', { freshIdx: list.freshIdx + 1, pageSize: 24 })
      return api('GetPopular', paging)
    case 'search': return api('SearchVideos', { ...paging, keyword, order: tab })
    case 'dynamic': return api('GetDynamicVideos', { offset: list.offset })
    case 'history': return api('GetHistory', { max: list.max, viewAt: list.viewAt })
    case 'watchlater': return { items: await api('GetWatchLater'), hasMore: false }
    case 'favorites':
      if (!list.folders) list.folders = await api('GetFavoriteFolders', { mid: user.mid })
      list.folder = list.folders.find(f => f.id === filter)?.id || list.folders[0]?.id
      if (!list.folder) return { items: [], hasMore: false }
      return api('GetFavoriteResources', { ...paging, mediaId: list.folder })
    case 'space':
      if (!list.profile) {
        const [items, profile] = await Promise.all([
          api('GetUserSpaceVideos', { ...paging, mid, order: tab }),
          api('GetUserSpaceProfile', { mid }).catch(error => { list.profileError = errorText(error) })
        ])
        const self = user?.mid === mid ? user : null
        const author = items.items.find(i => i.authorMid === mid)
        list.profile = {
          ...profile, mid, name: profile?.name || self?.userName || author?.authorName || 'UID ' + mid,
          faceUrl: profile?.faceUrl || self?.faceUrl || author?.authorFace,
          level: profile?.level || self?.level, vipLabel: profile?.vipLabel || self?.vipLabel
        }
        return items
      }
      return api('GetUserSpaceVideos', { ...paging, mid, order: tab })
    case 'live':
      if (tab === 'following') return { items: await api('GetFollowedLiveRooms', { pageSize: 30 }), hasMore: false }
      return api('GetRecommendedLiveRooms', { ...paging, parentAreaId: filter ?? 0 })
    case 'bangumi':
      if (tab === 'timeline') {
        list.days = await api('GetBangumiTimeline', { types: filter ?? 1 })
        list.day = Math.max(0, list.days.findIndex(d => d.isToday))
        return { items: [], hasMore: false }
      }
      if (tab === 'popular') return api('GetBangumiIndex', { ...paging, seasonType: filter ?? 1 })
      return api('GetMyBangumiFollowList', { ...paging, mid: user.mid, type: tab === 'my_anime' ? 1 : 2,
        followStatus: filter ?? 0 })
  }
}

async function load(list, readKey) {
  if (list.loading || !list.more || gated(list.route)) return
  list.loading = true
  list.error = null
  const first = !list.page
  let additions = []
  if (first) renderList(list)
  else if (list === currentList) renderStatus(list)
  try {
    const section = list.route.page
    if (first && !['search', 'live', 'bangumi'].includes(section)) {
      const key = readKey || JSON.stringify([user?.mid ?? 'guest', list.route])
      list.diskKey = await diskKey(key)
      if (readKey) {
        try {
          const saved = JSON.parse(await api('ReadCache', { key: list.diskKey }))
          if (saved && saved.until > Date.now() && saved.data?.page === 1 && Array.isArray(saved.data.items)) {
            Object.assign(list, saved.data)
            return
          }
        } catch { /* A missing or obsolete cache is not a network failure. */ }
      }
    }
    if (list.generation !== sessionGeneration) return
    const result = await fetchPage(list)
    const batch = Array.isArray(result) ? result : result.items
    if (section === 'home') {
      const seen = new Set(list.items.map(i => i.bvid))
      additions = batch.filter(item => !seen.has(item.bvid) && seen.add(item.bvid))
    } else additions = batch
    list.items.push(...additions)
    list.more = Boolean(additions.length && (result.hasMore ?? true))
    list.page++
    list.freshIdx++
    list.offset = result.nextOffset
    list.max = result.nextMax
    list.viewAt = result.nextViewAt
    list.total = result.total
    if (first && list.diskKey && list.items.length && !list.profileError && sessionKnown && list.generation === sessionGeneration) {
      const { items, page, more, freshIdx, max, viewAt, offset, folders, folder, profile } = list
      const value = JSON.stringify({ until: Date.now() + 5 * 60 * 1000,
        data: { items, page, more, freshIdx, max, viewAt, offset, folders, folder, profile } })
      api('WriteCache', { key: list.diskKey, value }).catch(() => {})
    }
  } catch (error) {
    list.error = errorText(error)
  } finally {
    list.loading = false
    if (list === currentList) {
      if (first) renderList(list)
      else {
        appendCards(list, additions)
        renderStatus(list)
      }
    }
  }
}

viewport.addEventListener('scroll', () => {
  const list = currentList
  if (list && !list.error && viewport.scrollTop > 0 && viewport.scrollHeight - viewport.scrollTop - viewport.clientHeight < 300) {
    load(list)
  }
})

// Preferences are shared with the player, including in-session adjustments.
let writing = Promise.resolve()
function applyAppearance() {
  const light = settings.themeMode === 1 || (settings.themeMode === 2 && systemLight.matches)
  document.documentElement.classList.toggle('light', light)
  document.body.classList.toggle('collapsed', !!settings.sidebarCollapsed)
}
systemLight.onchange = applyAppearance

const placementKeys = ['panelPlacementComments', 'panelPlacementDescription', 'panelPlacementRelated', 'panelPlacementDanmaku', 'panelPlacementPlaylist']
const playbackSettingKeys = ['defaultVolume', 'defaultMuted', 'defaultPlaybackRate', 'danmakuEnabled', 'advancedDanmakuEnabled', 'danmakuOpacity', 'danmakuScale', 'danmakuSpeed', 'danmakuAreaRatio', 'danmakuStroke', 'subtitleEnabled', 'subtitleScale', 'subtitleBgOpacity', 'autoPlayNext', 'loopSingle', 'autoPlayCountdownSeconds']

function saveSettings(partial, { syncPlayer = true } = {}) {
  settings = { ...settings, ...partial }
  applyAppearance()
  if (placementKeys.some(k => k in partial)) player.applyLayoutSettings?.()
  if (syncPlayer && playbackSettingKeys.some(k => k in partial)) player.syncPlaybackSettings?.()
  const snapshot = settings
  writing = writing.then(() => api('SaveSettings', snapshot)).catch(error => toast(errorText(error)))
  if (route.page === 'settings') renderSettings()
  return writing
}

function addBlock(key, value) {
  const name = value.trim()
  if (!name || settings[key].some(v => v.toLowerCase() === name.toLowerCase())) return
  saveSettings({ [key]: [...settings[key], name] })
  if (currentList?.route.page === 'home') {
    currentList.scroll = viewport.scrollTop
    renderList(currentList)
  }
  toast('已屏蔽「' + name + '」')
}

function output(slider) {
  if (slider.id === 'autoPlayCountdownSeconds') {
    slider.nextElementSibling.value = slider.value + ' 秒'
    return
  }
  slider.nextElementSibling.value = (slider.id === 'danmakuScale' || slider.id === 'danmakuSpeed' || slider.id === 'subtitleScale')
    ? Number(slider.value).toFixed(1) + 'x' : Math.round(slider.value * 100) + '%'
}

function renderSettings() {
  for (const radio of $$('[name=theme]')) radio.checked = Number(radio.value) === settings.themeMode
  for (const key of placementKeys) {
    const val = settings[key] === 'bottom' ? 'bottom' : settings[key] === 'side' ? 'side' : (key === 'panelPlacementDescription' ? 'bottom' : 'side')
    for (const radio of $$(`[name=${key}]`)) radio.checked = radio.value === val
  }
  $('#preferredQuality').value = settings.preferredQuality
  $('#danmakuEnabled').checked = settings.danmakuEnabled !== false
  $('#advancedDanmakuEnabled').checked = settings.advancedDanmakuEnabled !== false
  $('#subtitleEnabled').checked = settings.subtitleEnabled !== false
  $('#autoPlayNext').checked = settings.autoPlayNext !== false
  $('#loopSingle').checked = Boolean(settings.loopSingle)
  for (const slider of $$('#preferences [type=range]')) {
    const val = settings[slider.id]
    slider.value = val ?? (slider.id === 'danmakuOpacity' ? 0.85 : slider.id === 'subtitleBgOpacity' ? 0.62 : 1)
    output(slider)
  }
  for (const key of ['blockedAuthors', 'blockedKeywords']) {
    const tags = $('#' + key).nextElementSibling
    tags.replaceChildren()
    for (const value of settings[key]) {
      const remove = button(value + '　×', () => saveSettings({ [key]: settings[key].filter(v => v !== value) }))
      remove.title = '取消屏蔽'
      tags.append(remove)
    }
  }
}
for (const radio of $$('[name=theme]')) radio.onchange = () => saveSettings({ themeMode: Number(radio.value) })
for (const key of placementKeys) {
  for (const radio of $$(`[name=${key}]`)) radio.onchange = () => saveSettings({ [key]: radio.value })
}
for (const btn of $$('[data-layout-preset]')) {
  btn.onclick = () => {
    const yt = btn.dataset.layoutPreset === 'youtube'
    saveSettings({
      panelPlacementComments: yt ? 'bottom' : 'side',
      panelPlacementDescription: 'bottom',
      panelPlacementRelated: 'side',
      panelPlacementDanmaku: 'side',
      panelPlacementPlaylist: 'side'
    })
    player.applyLayoutSettings?.(yt ? 'related' : 'comments')
    toast(yt ? '已切换为「底栏长评（YouTube 风）」布局' : '已切换为「侧栏刷评（推荐）」布局')
  }
}
$('#preferredQuality').onchange = e => saveSettings({ preferredQuality: Number(e.target.value) })
$('#danmakuEnabled').onchange = e => saveSettings({ danmakuEnabled: e.target.checked })
$('#advancedDanmakuEnabled').onchange = e => saveSettings({ advancedDanmakuEnabled: e.target.checked })
$('#subtitleEnabled').onchange = e => saveSettings({ subtitleEnabled: e.target.checked })
$('#autoPlayNext').onchange = e => saveSettings({ autoPlayNext: e.target.checked })
$('#loopSingle').onchange = e => saveSettings({ loopSingle: e.target.checked })
for (const slider of $$('#preferences [type=range]')) {
  slider.oninput = () => {
    output(slider)
    if (slider.id === 'autoPlayCountdownSeconds') saveSettings({ [slider.id]: Number(slider.value) })
  }
  slider.onchange = () => {
    if (settings[slider.id] !== Number(slider.value)) saveSettings({ [slider.id]: Number(slider.value) })
  }
}
for (const form of $$('#preferences form')) {
  form.onsubmit = event => {
    event.preventDefault()
    addBlock(form.id, form.querySelector('input').value)
    form.reset()
  }
}

// Login methods all converge on the same session transition.
let qrGeneration = 0
let extensionPending = false

function setUser(nav) {
  user = nav?.isLogin ? nav : null
  sessionKnown = nav !== undefined
  sessionGeneration++
  sessionLists.clear()
  lastRoute.delete('favorites')
  $('#logout').hidden = !user
  $('#account').title = user ? '进入我的主页 · 右键退出登录' : '登录 B 站账号'
  $('#avatar').replaceChildren(user?.faceUrl ? img(user.faceUrl) : icon('User'))
  $('#name').textContent = user?.userName || '点击登录 B 站'
  $('#level').textContent = user ? ['LV' + user.level, user.vipLabel || user.coins + ' 硬币'].join(' · ') : '扫码或网页登录'
}

async function signedIn(nav) {
  if (!nav?.isLogin) throw Error('登录未完成，请重试')
  setUser(nav)
  if (loginDialog.open) loginDialog.close()
  run(() => player.refreshUser())
  if (!$('#browse').hidden) navigate(route, false, true)
  const persistent = await api('PersistentLogin')
  toast('已登录 ' + nav.userName + (persistent ? '' : '，本次登录仅在应用运行期间有效'))
}

async function logout() {
  await api('Logout')
  player.stop()
  updateDock(null)
  setUser(null)
  backStack.length = forwardStack.length = 0
  lastRoute.clear()
  navigate({ page: 'home', tab: 'rcmd' }, false, true)
  toast('已退出登录')
}

function login() {
  if (loginDialog.open) return
  $('#loginNotice').textContent = ''
  $('#login details').open = false
  loginDialog.showModal()
  api('PersistentLogin').then(ok => {
    $('#persistence').textContent = ok ? '凭据由系统密钥环加密保存在本机。' : '系统密钥环不可用，关闭客户端后需重新登录。'
  }).catch(() => {})
  refreshQr()
}

async function refreshQr() {
  const generation = ++qrGeneration
  const active = () => loginDialog.open && generation === qrGeneration
  const qr = $('#refreshQr')
  const label = $('#qrStatus')
  qr.textContent = '正在加载…'
  label.textContent = ''
  try {
    const result = await api('GenerateQrCode')
    if (!active()) return
    qr.replaceChildren(img(result.image, false))
    label.textContent = '请使用哔哩哔哩客户端扫码'
    while (active()) {
      await new Promise(resolve => setTimeout(resolve, 2000))
      if (!active()) return
      const poll = await api('PollQrCode', { qrcodeKey: result.qrCodeKey })
      if (!active()) return
      if (poll.state === 3) {
        await signedIn(await api('GetNav'))
        return
      }
      if (poll.state === 2 || poll.state === 4) throw Error(poll.message || '二维码已过期')
      if (poll.state === 1) label.textContent = '已扫码，请在手机上确认'
    }
  } catch (error) {
    if (!active()) return
    qr.textContent = '点击刷新'
    label.textContent = errorText(error)
  }
}

$('#account').onclick = () => user ? space(user.mid) : login()
$('#account').oncontextmenu = event => context(event, user
  ? [['进入我的主页', () => space(user.mid)], ['退出登录', logout]] : [['登录 B 站账号', login]])
$('#logout').onclick = event => run(logout, event.currentTarget)
$('#closeLogin').onclick = () => loginDialog.close()
loginDialog.onclose = () => {
  qrGeneration++
  api('CancelQr').catch(() => {})
  $('#refreshQr').replaceChildren()
  $('#importCookie').reset()
  if (extensionPending) api('CancelExtension').catch(() => {})
  extensionPending = false
}
$('#refreshQr').onclick = refreshQr
$('#webLogin').onclick = event => run(async () => {
  qrGeneration++
  $('#refreshQr').textContent = '点击刷新'
  $('#qrStatus').textContent = '扫码登录已暂停'
  const nav = await api('WebLogin')
  if (nav) await signedIn(nav)
  else if (loginDialog.open) refreshQr()
}, event.currentTarget)
$('#importCookie').onsubmit = event => {
  event.preventDefault()
  const input = $('#importCookie input')
  const cookie = input.value.trim()
  input.value = ''
  if (cookie) {
    qrGeneration++
    $('#refreshQr').textContent = '点击刷新'
    $('#qrStatus').textContent = '扫码登录已暂停'
  }
  if (cookie) run(async () => signedIn(await api('ManualLogin', { cookie })), $('#importCookie button'))
}
$('#extension').onclick = event => run(async () => {
  qrGeneration++
  $('#refreshQr').textContent = '点击刷新'
  $('#qrStatus').textContent = '扫码登录已暂停'
  extensionPending = true
  const port = await api('BeginExtension')
  $('#loginNotice').textContent = '请在浏览器扩展中确认授权，端口 ' + port + '，8 分钟内有效。'
}, event.currentTarget)
window.addEventListener('desk-login', event => run(() => signedIn(event.detail)))

async function start() {
  settings = { ...settings, ...await run(() => api('LoadSettings')) }
  settings.autoPlayCountdownSeconds = Number.isFinite(settings.autoPlayCountdownSeconds)
    ? Math.max(3, Math.min(15, Math.round(settings.autoPlayCountdownSeconds))) : 5
  applyAppearance()
  setUser()
  const initialSession = sessionGeneration
  // A slow navigation check must not block the first screen.
  api('GetNav').then(nav => {
    if (initialSession !== sessionGeneration) return
    sessionKnown = true
    if (nav?.isLogin) {
      setUser(nav)
      run(() => player.refreshUser())
      if (!$('#browse').hidden) navigate(route, false)
    }
  }).catch(() => {})
  openPage('home')
}

start()

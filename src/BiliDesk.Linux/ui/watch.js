import { desk } from './bridge.js';

// A single player frame stays mounted when the user browses another section.
async function api(name, args) {
  try {
    return await desk.api(name, args);
  } catch (error) {
    throw Error(error.message.replace(/^Error invoking remote method '[^']+': (Error: )?/, ''));
  }
}

function el(tag, cls, ...children) {
  const node = document.createElement(tag);
  node.className = cls;
  node.append(...children.filter(x => x != null));
  return node;
}

function button(text, click, cls = '', title = '') {
  const node = el('button', cls, text);
  node.type = 'button';
  node.title = title;
  node.onclick = click;
  return node;
}

// Paths shared with Styles/Icons.xaml.
const paths = {
  like: 'M23,10C23,8.89 22.1,8 21,8H14.68L15.64,3.43C15.66,3.33 15.67,3.22 15.67,3.11C15.67,2.7 15.5,2.32 15.23,2.05L14.17,1L7.59,7.58C7.22,7.95 7,8.45 7,9V19A2,2 0 0,0 9,21H18C18.83,21 19.54,20.5 19.84,19.78L22.86,12.73C22.95,12.5 23,12.26 23,12V10M1,21H5V9H1V21Z',
  heart: 'M12,21.35L10.55,20.03C5.4,15.36 2,12.27 2,8.5C2,5.41 4.42,3 7.5,3C9.24,3 10.91,3.81 12,5.08C13.09,3.81 14.76,3 16.5,3C19.58,3 22,5.41 22,8.5C22,12.27 18.6,15.36 13.45,20.03L12,21.35Z',
  coin: 'M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M12,4A8,8 0 0,1 20,12A8,8 0 0,1 12,20A8,8 0 0,1 4,12A8,8 0 0,1 12,4M11,7V9H9V11H11V17H13V11H15V9H13V7H11Z',
  favorite: 'M12,17.27L18.18,21L16.54,13.97L22,9.24L14.81,8.62L12,2L9.19,8.62L2,9.24L7.45,13.97L5.82,21L12,17.27Z',
  share: 'M18,16.08C17.24,16.08 16.56,16.38 16.04,16.85L8.91,12.7C8.96,12.47 9,12.24 9,12C9,11.76 8.96,11.53 8.91,11.3L15.96,7.19C16.5,7.69 17.21,8 18,8A3,3 0 0,0 21,5A3,3 0 0,0 18,2A3,3 0 0,0 15,5C15,5.24 15.04,5.47 15.09,5.7L8.04,9.81C7.5,9.31 6.79,9 6,9A3,3 0 0,0 3,12A3,3 0 0,0 6,15C6.79,15 7.5,14.69 8.04,14.19L15.16,18.34C15.11,18.55 15.08,18.77 15.08,19C15.08,20.61 16.39,21.91 18,21.91C19.61,21.91 20.92,20.61 20.92,19A2.92,2.92 0 0,0 18,16.08Z',
  triple: 'M11,21H10L11,14H7.5C6.92,14 6.67,13.68 6.86,13.2L13,3H14L13,10H16.5C17.08,10 17.33,10.32 17.14,10.8L11,21Z',
  check: 'M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z',
  mini: 'M19,11H11V17H19V11M23,19V5C23,3.88 22.1,3 21,3H3A2,2 0 0,0 1,5V19A2,2 0 0,0 3,21H21A2,2 0 0,0 23,19M21,19H3V5H21V19Z',
  reload: 'M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z',
  later: 'M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M12,4A8,8 0 0,1 20,12A8,8 0 0,1 12,20A8,8 0 0,1 4,12A8,8 0 0,1 12,4M11,7V13L16.2,16.1L17,14.9L12.5,12.2V7H11Z',
  description: 'M11,9H13V7H11M12,20C7.59,20 4,16.41 4,12C4,7.59 7.59,4 12,4C16.41,4 20,7.59 20,12C20,16.41 16.41,20 12,20M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M11,17H13V11H11V17Z',
  sidebar: 'M4,5H20A1,1 0 0,1 21,6V18A1,1 0 0,1 20,19H4A1,1 0 0,1 3,18V6A1,1 0 0,1 4,5M15,7V17H19V7H15M5,7V17H13V7H5Z',
  copy: 'M19,21H8V7H19M19,5H8A2,2 0 0,0 6,7V21A2,2 0 0,0 8,23H19A2,2 0 0,0 21,21V7A2,2 0 0,0 19,5M16,1H4A2,2 0 0,0 2,3V17H4V3H16V1Z',
  open: 'M14,3V5H17.59L7.76,14.83L9.17,16.24L19,6.41V10H21V3M19,19H5V5H12V3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V12H19V19Z'
};

function icon(name) {
  const ns = 'http://www.w3.org/2000/svg';
  const svg = document.createElementNS(ns, 'svg');
  const path = document.createElementNS(ns, 'path');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('aria-hidden', 'true');
  path.setAttribute('d', paths[name]);
  svg.append(path);
  return svg;
}

function count(n) {
  n = Math.max(0, Number(n) || 0);
  if (n >= 1e8) return +(n / 1e8).toFixed(1) + '亿';
  if (n >= 1e4) return +(n / 1e4).toFixed(1) + '万';
  return String(n);
}

function duration(seconds) {
  const n = Math.floor(seconds);
  const pad = x => String(x).padStart(2, '0');
  return (n >= 3600 ? Math.floor(n / 3600) + ':' : '') + pad(Math.floor(n / 60) % 60) + ':' + pad(n % 60);
}

function chips(...items) {
  return items.filter(Boolean).join(' · ');
}

function form(placeholder, label, send) {
  const input = el('input', '');
  input.placeholder = placeholder;
  input.setAttribute('aria-label', placeholder);
  const submit = el('button', 'primary', label);
  const node = el('form', 'watch-form', input, submit);
  node.onsubmit = async event => {
    event.preventDefault();
    const message = input.value.trim();
    if (!message || submit.disabled) return;
    submit.disabled = input.readOnly = true;
    try {
      if (await send(message)) input.value = '';
    } finally {
      submit.disabled = input.readOnly = false;
    }
  };
  return { node, input };
}

function requireLogin(ctx) {
  if (ctx.user()?.isLogin) return true;
  ctx.login();
  return false;
}

async function change(ctx, method, params, quiet = false) {
  if (!requireLogin(ctx)) return;
  try {
    const result = await api(method, params);
    if (!result.ok || !quiet) ctx.toast(result.message || (result.ok ? '操作成功' : '操作失败'));
    return result.ok ? result : undefined;
  } catch (error) {
    ctx.toast(error.message);
  }
}

function portrait(ctx, url) {
  const img = el('img', 'watch-avatar');
  img.alt = '';
  img.loading = 'lazy';
  if (url) img.src = ctx.image(url);
  return img;
}

const keyboard = new Set([
  'Space', 'KeyK', 'KeyM', 'KeyD', 'KeyT', 'KeyF', 'KeyP', 'Escape',
  'ArrowLeft', 'ArrowRight', 'ArrowDown', 'ArrowUp'
]);

export function createPlayer(root, ctx) {
  let session;
  let mode = { mini: false, fullscreen: false };
  function compact() {
    return mode.mini || (!mode.fullscreen && root.classList.contains('floating'));
  }
  function updateMode(next) {
    if (!next) return;
    mode = next;
    ctx.fullscreen(next.fullscreen);
    ctx.mini(next.mini);
    session?.send({ type: 'setMiniMode', enabled: compact() });
    session?.send({ type: 'setFullscreenMode', enabled: next.fullscreen });
  }

  async function switchMode(command) {
    try {
      if (command === 'fullscreen' && mode.mini) await desk.window('restore');
      updateMode(await desk.window(command));
    } catch (error) {
      ctx.toast(error.message);
    }
  }
  function toggleMini() {
    if (session) return switchMode(mode.mini ? 'restore' : 'mini');
  }
  function handleMessage(msg) {
    switch (msg.type) {
      case 'ready':
        session.ready();
        updateMode(mode);
        return;
      case 'toggleMiniPlayer':
        return toggleMini();
      case 'toggleFullscreen':
        return switchMode(mode.fullscreen ? 'exitFullscreen' : 'fullscreen');
      case 'exitFullscreen':
        if (mode.fullscreen) return switchMode('exitFullscreen');
        if (mode.mini) return switchMode('restore');
        return;
      default:
        session.message(msg);
    }
  }
  window.addEventListener('desk-mode', e => updateMode(e.detail));
  window.addEventListener('message', event => {
    if (!session || event.origin !== location.origin || event.source !== session.frame.contentWindow) return;
    if (event.data?.type) handleMessage(event.data);
  });

  return {
    setFloating(enabled) {
      if (root.classList.contains('floating') === enabled) return;
      root.classList.toggle('floating', enabled);
      session?.send({ type: 'setMiniMode', enabled: compact() });
    },
    play(item) {
      if (session?.matches(item)) return;
      session?.dispose();
      session = new WatchSession(root, ctx, item, toggleMini);
      return session.load();
    },
    stop() {
      session?.dispose();
      session = null;
      if (mode.fullscreen || mode.mini) switchMode(mode.mini ? 'restore' : 'exitFullscreen');
    },
    toggleMini,
    refreshUser() { return session?.refreshUser(); },
    togglePlay() { session?.send({ type: 'togglePlay' }); },
    key(event) {
      if (!session || event.isComposing || event.ctrlKey || event.metaKey || event.altKey ||
          !keyboard.has(event.code) || event.target?.matches?.('input,select,textarea,[contenteditable=true]')) return false;
      // A clicked episode button keeps focus. Space must still control playback.
      event.preventDefault();
      const frame = session.frame.contentWindow;
      frame.dispatchEvent(new frame.KeyboardEvent('keydown', { code: event.code, key: event.key }));
      return true;
    }
  };
}

class WatchSession {
  constructor(root, ctx, item, toggleMini) {
    this.ctx = ctx;
    this.item = item;
    this.toggleMini = toggleMini;
    this.live = item.roomId > 0;
    this.series = item.epId > 0 || item.seasonId > 0;
    this.frame = el('iframe', '');
    this.frame.title = 'BiliDesk 播放器';
    this.frame.allow = 'autoplay; fullscreen';
    this.frame.src = '/player/player.html';
    this.frame.onload = () => {
      // Keep app shortcuts working while the embedded player has focus.
      this.frame.contentWindow.addEventListener('keydown', e => {
        if ((e.ctrlKey && e.code === 'KeyK') || (e.altKey && e.code === 'ArrowLeft')) {
          e.stopImmediatePropagation();
          e.preventDefault();
          document.dispatchEvent(new KeyboardEvent('keydown', {
            bubbles: true, key: e.key, code: e.code, ctrlKey: e.ctrlKey, altKey: e.altKey
          }));
        }
      }, true);
    };
    this.status = el('div', 'watch-status', '正在加载…');
    this.status.setAttribute('role', 'status');
    this.info = el('div', 'watch-info');
    this.commentsHost = el('div', 'watch-comments');
    this.commentsHost.hidden = this.live;
    this.side = el('div', 'watch-side');
    this.stage = el('div', 'watch-stage', this.frame, this.status);
    // Keep ONLY stage + danmaku form inside .watch-main (preserves .watch-main .watch-form uniqueness)
    this.main = el('div', 'watch-main', this.stage);
    this.below = el('div', 'watch-below', this.info, this.commentsHost);
    this.primary = el('div', 'watch-primary', this.main, this.below);
    this.layout = el('div', 'watch-layout' + (this.live ? ' is-live' : ''), this.primary, this.side);
    root.append(this.layout);
    this.playerReady = new Promise(resolve => {
      this.ready = () => {
        clearTimeout(this.frameDeadline);
        this.loaded = true;
        resolve();
      };
    });
    this.waitForFrame();
    this.quality = this.live ? 10000 : ctx.settings().preferredQuality || 80;
    this.position = 0;
    this.streamId = 0;
    this.playing = false;
    this.relations = {};
    this.recentSelfChat = [];
    this.notify();
  }

  waitForFrame() {
    this.frameDeadline = setTimeout(() => {
      this.fail(Error('播放器初始化失败'), () => {
        this.status.textContent = '正在加载…';
        this.waitForFrame();
        this.frame.src = '/player/player.html';
      });
    }, 12000);
  }

  matches(item) {
    if (this.live) return String(this.item.roomId) === String(item.roomId);
    if (this.series) return item.epId > 0
      ? String(this.page?.epId) === String(item.epId)
      : item.seasonId > 0 && String(this.detail?.seasonId) === String(item.seasonId);
    return item.bvid && item.bvid === this.item.bvid && (!(item.cid > 0) || String(item.cid) === String(this.page?.cid));
  }

  notify() {
    if (this.disposed) return;
    const d = this.detail || this.item;
    const subtitle = this.live ? chips(d.anchorName, '房间 ' + d.roomId)
      : this.series ? chips(this.page?.displayTitle, d.seasonTypeName) : chips(d.ownerName || d.authorName, d.bvid);
    this.ctx.nowPlaying({ title: d.title || '正在加载…', subtitle, coverUrl: d.coverUrl || '', playing: this.playing });
  }

  send(msg) {
    if (!this.disposed && this.loaded) this.frame.contentWindow?.postMessage(msg, location.origin);
  }

  updateSidebarButton() {
    const btn = this.actions?.sidebar;
    if (!btn) return;
    const open = !this.side.hidden;
    btn.setAttribute('aria-pressed', String(open));
    btn.replaceChildren(icon('sidebar'), open
      ? (this.live ? '收起聊天室' : '收起侧栏')
      : (this.live ? '展开聊天室' : '展开侧栏'));
  }

  toggleSidebar() {
    this.side.hidden = !this.side.hidden;
    this.layout.classList.toggle('side-collapsed', this.side.hidden);
    this.updateSidebarButton();
  }

  dispose() {
    this.send({ type: 'stop' });
    this.disposed = true;
    this.ready();
    this.layout.remove();
    clearTimeout(this.pollTimer);
    if (this.live && this.detail?.isLive) {
      api('StopLiveChat', { realRoomId: this.detail.roomId }).catch(() => {});
    }
  }

  fail(error, retry) {
    this.status.replaceChildren(error.message || String(error), button('重试', retry));
  }

  async load() {
    this.status.textContent = '正在加载…';
    const { roomId, epId, seasonId, bvid, cid } = this.item;
    try {
      const detail = this.live ? await api('GetLiveRoomDetail', { roomId })
        : this.series ? await api('GetBangumiSeasonDetail', { seasonId, epId })
          : await api('GetVideoDetail', { bvidOrAid: bvid });
      if (this.disposed) return;
      if (!detail || (this.series && !detail.episodes?.length)) throw Error('未找到可播放的内容');
      this.detail = detail;
      if (this.live) {
        this.relations.isFollowingOwner = detail.isFollowing;
        this.notify();
        this.renderInfo();
        this.chat();
        if (!detail.isLive) {
          this.status.textContent = '主播「' + detail.anchorName + '」当前' + detail.statusText;
          return;
        }
        this.loadStream();
        return;
      }
      this.relations.isFollowingOwner = detail.isFollowed;
      this.pages = this.series ? detail.episodes : detail.pages?.length ? detail.pages : [detail];
      const index = this.series
        ? this.pages.findIndex(p => String(p.epId) === String(epId > 0 ? epId : detail.lastWatchedEpId))
        : this.pages.findIndex(p => String(p.cid) === String(cid));
      this.tabs();
      const page = this.pages[Math.max(0, index)];
      const resume = this.series && !(epId > 0) && page.epId === detail.lastWatchedEpId &&
        detail.lastWatchedSeconds > 5 && (!page.durationSeconds || detail.lastWatchedSeconds < page.durationSeconds - 15);
      this.select(page, resume ? detail.lastWatchedSeconds : 0);
    } catch (error) {
      this.fail(error, () => this.load());
    }
  }

  select(page, startTime = 0) {
    if (!page || page === this.page) return;
    const d = this.detail;
    this.send({ type: 'stop' });
    this.page = page;
    this.position = startTime;
    this.refreshedAt = 0;
    this.aid = this.series ? page.aid : d.aid;
    this.bvid = this.series ? page.bvid : d.bvid;
    this.notify();
    this.renderInfo();
    this.partButtons.forEach((b, index) => b.classList.toggle('selected', this.pages[index] === page));
    this.partButtons[this.pages.indexOf(page)]?.scrollIntoView({ block: 'nearest' });
    this.quality = this.ctx.settings().preferredQuality || 80;
    this.loadStream(startTime);
    this.loadDanmaku(page);
    if (this.commentsAid !== this.aid) {
      this.commentsAid = this.aid;
      if (this.series) {
        this.relations = { isFollowingOwner: this.relations.isFollowingOwner };
        this.renderStats();
      }
      this.commentsHost.replaceChildren(discussion(this.ctx, this.aid, this.detail?.replyCount, () => {
        this.commentsHost.scrollIntoView({ block: 'start' });
      }));
      this.loadRelated();
      this.loadRelations();
    }
  }

  async loadStream(startTime = 0) {
    const request = ++this.streamId;
    const { detail, bvid, page, quality, ctx } = this;
    this.status.textContent = '正在获取播放地址…';
    try {
      const stream = this.live ? await api('GetLivePlayInfo', { realRoomId: detail.roomId, quality })
        : this.series ? await api('GetBangumiPlayUrl', { epId: page.epId, bvid, cid: page.cid, quality })
          : await api('GetPlayUrl', { bvid, cid: page.cid, quality });
      await this.playerReady;
      if (request !== this.streamId || this.disposed) return;
      const settings = ctx.settings();
      const title = this.live ? detail.title + ' - ' + detail.anchorName
        : this.pages.length > 1 ? detail.title + ' - ' + page.displayTitle : detail.title;
      this.status.replaceChildren();
      this.send({
        type: this.live ? 'loadLive' : 'load',
        payload: {
          ...stream, startTime, title, coverUrl: detail.coverUrl ? ctx.image(detail.coverUrl) : null,
          settings: {
            volume: settings.defaultVolume, playbackRate: this.live ? 1 : settings.defaultPlaybackRate,
            danmakuEnabled: settings.danmakuEnabled, danmakuOpacity: settings.danmakuOpacity,
            danmakuScale: settings.danmakuScale, danmakuArea: settings.danmakuAreaRatio,
            danmakuStroke: settings.danmakuStroke || 'heavy'
          }
        }
      });
    } catch (error) {
      if (request === this.streamId) this.fail(error, () => this.loadStream(startTime));
    }
  }

  message(msg) {
    switch (msg.type) {
      case 'playState':
        this.playing = msg.isPlaying;
        this.notify();
        break;
      case 'timeTick':
        this.position = msg.currentTime;
        break;
      case 'heartbeat':
        if (this.ctx.user()?.isLogin && this.page) {
          api('ReportHeartbeat', { aid: this.aid, cid: this.page.cid, playedSeconds: msg.playedSeconds,
            epId: this.series ? this.page.epId : null, seasonId: this.series ? this.detail.seasonId : null }).catch(() => {});
        }
        break;
      case 'settingsChanged': {
        const map = { volume: 'defaultVolume', playbackRate: 'defaultPlaybackRate', danmakuArea: 'danmakuAreaRatio',
          danmakuEnabled: 'danmakuEnabled', danmakuScale: 'danmakuScale', danmakuOpacity: 'danmakuOpacity',
          danmakuStroke: 'danmakuStroke' };
        const patch = {};
        for (const [key, setting] of Object.entries(map)) {
          if (key in msg && !(this.live && key === 'playbackRate')) patch[setting] = msg[key];
        }
        this.ctx.saveSettings(patch);
        break;
      }
      case 'streamExpired':
        if (Date.now() - this.refreshedAt < 15000) break;
        this.refreshedAt = Date.now();
        this.loadStream(msg.currentTime);
        break;
      case 'qualityChange':
        this.quality = msg.qualityId;
        if (!this.live) this.ctx.saveSettings({ preferredQuality: this.quality });
        this.loadStream(msg.currentTime);
        break;
      case 'reloadLive':
        this.loadStream();
        break;
      case 'toggleSidebar':
        this.toggleSidebar();
        break;
      case 'ended':
        if (this.page) this.select(this.pages[this.pages.indexOf(this.page) + 1]);
        break;
    }
  }

  tabs() {
    const track = el('div', 'watch-tabs-track');
    const bar = el('div', 'watch-tabs', track);
    this.panels = {};
    const labels = {
      parts: '选集 (' + this.pages.length + ')',
      related: '相关推荐',
      danmaku: '弹幕列表'
    };
    this.side.replaceChildren(bar);
    const activate = key => {
      for (const tab of track.children) tab.setAttribute('aria-pressed', String(tab.dataset.tab === key));
      for (const [name, panel] of Object.entries(this.panels)) panel.hidden = name !== key;
    };
    for (const [key, label] of Object.entries(labels)) {
      const tab = button(label, () => activate(key));
      tab.dataset.tab = key;
      tab.hidden = key === 'parts' && this.pages.length <= 1;
      track.append(tab);
      const panel = el('div', 'watch-panel watch-' + key);
      this.panels[key] = panel;
      this.side.append(panel);
    }
    this.partButtons = this.pages.map(page => {
      const title = page.displayTitle || page.partTitle || this.detail.title;
      const entry = button(el('span', 'watch-ellipsis', title), () => this.select(page), 'watch-part', title);
      if (page.badge) entry.append(el('span', 'watch-badge', page.badge));
      if (page.durationSeconds) entry.append(el('small', '', duration(page.durationSeconds)));
      this.panels.parts.append(entry);
      return entry;
    });
    activate(this.pages.length > 1 ? 'parts' : 'related');
  }

  danmakuRow(seconds, text) {
    const row = button(el('small', '', duration(seconds)), () => this.send({ type: 'seek', seconds }), 'watch-dm', text);
    row.append(el('span', 'watch-ellipsis', text));
    return row;
  }

  async loadDanmaku(page) {
    const panel = this.panels.danmaku;
    const hint = el('small', '', '正在加载弹幕…');
    panel.replaceChildren(hint);
    try {
      const rows = await api('GetDanmaku', { cid: page.cid, durationSeconds: page.durationSeconds || this.detail.durationSeconds });
      await this.playerReady;
      if (page !== this.page || this.disposed) return;
      const items = rows.map(d => ({ t: d.timeSeconds, m: d.mode, s: d.fontSize, c: d.hexColor, text: d.content }));
      this.send({ type: 'danmaku', items });
      if (this.dmBadge) this.dmBadge.textContent = items.length ? '已装填 ' + items.length + ' 条弹幕' : '实时弹幕';
      hint.textContent = items.length ? '点击任意弹幕可跳转到对应时间点' : '暂无弹幕';
      for (const d of items.slice(0, 400)) panel.append(this.danmakuRow(d.t, d.text));
    } catch (error) {
      hint.replaceChildren(error.message, button('重试', () => this.loadDanmaku(page)));
    }
  }

  async sendDanmaku(message) {
    const { aid, page, position } = this;
    const result = await change(this.ctx, 'SendDanmaku', {
      aid, cid: page.cid, message, progressMs: Math.round(position * 1000)
    });
    if (!result || page !== this.page) return false;
    this.send({ type: 'appendLocalDanmaku', text: message, color: '#FFFFFF' });
    const hint = this.panels.danmaku.firstElementChild;
    hint.textContent = '点击任意弹幕可跳转到对应时间点';
    hint.after(this.danmakuRow(position, message));
    return true;
  }

  async loadRelated() {
    const panel = this.panels.related;
    panel.textContent = '正在加载…';
    const bvid = this.bvid;
    try {
      const videos = bvid ? await api('GetRelatedVideos', { bvid }) : [];
      if (bvid !== this.bvid || this.disposed) return;
      panel.textContent = videos.length ? '' : '暂无相关推荐';
      for (const video of videos.slice(0, 20)) {
        const img = el('img', '');
        img.alt = '';
        img.loading = 'lazy';
        if (video.coverUrl) img.src = this.ctx.image(video.coverUrl);
        const thumb = el('span', 'watch-thumb', img, el('small', '', video.durationText));
        const entry = button(thumb, () => this.ctx.play(video), 'watch-related-entry', video.title);
        entry.append(el('span', '', el('strong', '', video.title),
          el('small', 'watch-ellipsis', chips(video.authorName, video.viewCountText + ' 播放'))));
        panel.append(entry);
      }
    } catch (error) {
      if (bvid === this.bvid) panel.replaceChildren(error.message, button('重试', () => this.loadRelated()));
    }
  }

  async loadRelations() {
    const { aid, bvid, detail } = this;
    if (!(aid > 0) || !bvid || !this.ctx.user()?.isLogin) return;
    const revision = this.revision;
    try {
      const status = await api('GetVideoRelationStatus', { aid, bvid, ownerMid: detail.ownerMid });
      if (aid !== this.aid || this.disposed || revision !== this.revision) return;
      if (this.series) status.isFollowingOwner = this.relations.isFollowingOwner;
      this.relations = status;
      this.renderStats();
    } catch {
      // The stream and comments can still be used without relationship data.
    }
  }

  async refreshUser() {
    const { detail, page } = this;
    if (!detail) return;
    if (this.live || this.series) {
      try {
        const updated = this.live
          ? await api('GetLiveRoomDetail', { roomId: detail.roomId })
          : await api('GetBangumiSeasonDetail', { seasonId: detail.seasonId });
        if (this.disposed) return;
        this.relations.isFollowingOwner = this.live ? updated.isFollowing : updated.isFollowed;
        this.renderStats();
      } catch {
        // Account updates shouldn't interrupt playback.
      }
    }
    if (this.live && detail.isLive && this.reconnectChat) {
      // Reconnect live danmaku WebSocket with the newly authenticated UID
      this.reconnectChat();
    }
    if (!this.live) await this.loadRelations();
    // Retry unavailable login-gated streams, leaving playing media uninterrupted.
    if (!this.disposed && this.page === page && this.status.childElementCount && (!this.live || detail.isLive)) {
      this.loadStream(this.position);
    }
  }

  async act(name) {
    const { ctx, detail: d, aid, bvid, relations: r } = this;
    const follow = !r.isFollowingOwner;
    const like = !r.isLiked;
    const actions = {
      follow: this.series ? ['ModifyBangumiFollow', { seasonId: d.seasonId, follow }]
        : ['ModifyFollow', { targetMid: this.live ? d.uid : d.ownerMid, follow }],
      like: ['LikeVideo', { bvid, like }],
      coin: ['CoinVideo', { aid, multiply: 2, selectLike: true }],
      triple: ['TripleVideo', { bvid }],
      later: ['AddWatchLater', { bvid }]
    };
    if (this.pendingAction) return;
    this.pendingAction = true;
    this.revision = (this.revision || 0) + 1;
    const result = await change(ctx, ...actions[name]);
    this.pendingAction = false;
    if (!result || this.disposed || this.aid !== aid) return;
    if (name === 'follow') {
      r.isFollowingOwner = follow;
      if (this.series) ctx.invalidateBangumi?.();
      else {
        ctx.invalidate?.('dynamic');
        ctx.invalidate?.('space');
        ctx.invalidate?.('live');
      }
    }
    if (name === 'later') ctx.invalidate?.('watchlater');
    if (name === 'like' || name === 'coin' || result.liked) {
      const liked = name === 'like' ? like : true;
      if (!!r.isLiked !== liked) d.likeCount = Number(d.likeCount) + (liked ? 1 : -1);
      r.isLiked = liked;
    }
    if (name === 'coin' || result.coined) {
      if (!r.coinsGiven) d.coinCount = Number(d.coinCount) + 2;
      r.coinsGiven = 2;
    }
    if (result.favorited && !r.isFavorited) {
      d.favoriteCount = Number(d.favoriteCount) + 1;
      r.isFavorited = true;
      ctx.invalidate?.('favorites');
    }
    this.renderStats();
  }

  closeDrawers(except = null) {
    for (const key of ['picker', 'shareDrawer']) {
      if (this[key] && this[key] !== except) this[key].hidden = true;
    }
    if (this.actions?.share) this.actions.share.setAttribute('aria-pressed', String(!!(this.shareDrawer && !this.shareDrawer.hidden)));
  }

  async favorite() {
    const { ctx, aid, picker } = this;
    if (!requireLogin(ctx)) return;
    if (!picker.hidden) {
      picker.hidden = true;
      return;
    }
    this.closeDrawers(picker);
    picker.hidden = false;
    picker.textContent = '正在加载收藏夹…';
    try {
      const folders = await api('GetFavoriteFolders', { mid: ctx.user().mid, checkAid: aid });
      const fields = folders.map(folder => {
        const check = el('input', '');
        check.type = 'checkbox';
        check.checked = folder.isSelected;
        return { folder, check };
      });
      const save = button('保存收藏', async () => {
        const addFolderIds = [], delFolderIds = [];
        for (const { folder, check } of fields) {
          if (check.checked !== folder.isSelected) (check.checked ? addFolderIds : delFolderIds).push(folder.id);
        }
        if (addFolderIds.length || delFolderIds.length) {
          save.disabled = true;
          for (const field of fields) field.check.disabled = true;
          const result = await change(ctx, 'UpdateVideoFavorites', { aid, addFolderIds, delFolderIds });
          save.disabled = false;
          for (const field of fields) field.check.disabled = false;
          if (!result || this.aid !== aid) return;
          const selected = fields.some(f => f.check.checked);
          if (!!this.relations.isFavorited !== selected) {
            this.detail.favoriteCount = Number(this.detail.favoriteCount) + (selected ? 1 : -1);
          }
          this.relations.isFavorited = selected;
          ctx.invalidate?.('favorites');
          this.renderStats();
        }
        picker.hidden = true;
      }, 'primary');
      const head = el('div', 'watch-drawer-head',
        el('strong', '', fields.length ? '选择要加入的收藏夹' : '暂无收藏夹'),
        el('div', 'watch-drawer-actions', save, button('取消', () => { picker.hidden = true; })));
      const grid = el('div', 'watch-picker-grid', ...fields.map(({ folder, check }) => el('label', '', check, folder.displayTitle)));
      picker.replaceChildren(head, grid);
    } catch (error) {
      picker.hidden = true;
      ctx.toast(error.message);
    }
  }

  renderStats() {
    const { detail: d, actions: buttons, relations: rel } = this;
    const followText = rel.isFollowingOwner ? (this.series ? '✓ 已追番' : '✓ 已关注')
      : this.series ? '＋ 追番' : this.live ? '＋ 关注主播' : '＋ 关注';
    if (buttons.follow) {
      buttons.follow.textContent = followText;
      buttons.follow.setAttribute('aria-pressed', String(!!rel.isFollowingOwner));
    }
    if (this.live) return;
    const likeOn = !!rel.isLiked;
    const coinOn = !!rel.coinsGiven;
    const favOn = !!rel.isFavorited;
    const tripled = likeOn && coinOn && favOn;

    buttons.like.setAttribute('aria-pressed', String(likeOn));
    buttons.like.title = likeOn ? '已点赞（再次点击取消）' : '点赞';
    buttons.like.replaceChildren(icon('like'), count(d.likeCount));

    buttons.coin.setAttribute('aria-pressed', String(coinOn));
    buttons.coin.title = coinOn ? '已投币' : '投 2 枚硬币并点赞';
    buttons.coin.replaceChildren(icon('coin'), count(d.coinCount));

    buttons.favorite.setAttribute('aria-pressed', String(favOn));
    buttons.favorite.title = favOn ? '已收藏（点击管理收藏夹）' : '选择收藏夹';
    buttons.favorite.replaceChildren(icon('favorite'), count(d.favoriteCount));

    if (buttons.share) {
      buttons.share.replaceChildren(icon('share'), d.shareCount > 0 ? count(d.shareCount) : '分享');
    }
    if (buttons.triple) {
      buttons.triple.setAttribute('aria-pressed', String(tripled));
      buttons.triple.replaceChildren(icon(tripled ? 'check' : 'triple'), tripled ? '已三连' : '一键三连');
    }
  }

  meta() {
    const d = this.detail;
    if (this.live) return chips(d.areaBadge, '房间号 ' + d.roomId, this.watched?.textContent);
    return chips(count(d.viewCount) + ' 播放', count(d.danmakuCount) + ' 弹幕', d.ratingScore,
      this.series ? d.seasonTypeName : d.pubDate > 0 && new Date(d.pubDate * 1000).toLocaleDateString('zh-CN'),
      this.series ? 'ss' + d.seasonId : d.bvid);
  }

  renderInfo() {
    const { ctx, detail: d } = this;
    const url = this.live ? 'https://live.bilibili.com/' + d.roomId
      : this.series ? 'https://www.bilibili.com/bangumi/play/ep' + this.page.epId
        : 'https://www.bilibili.com/video/' + d.bvid;
    const shortId = this.live ? String(d.roomId) : this.series ? 'ep' + this.page.epId : d.bvid;
    this.actions = {};
    const action = (id, label, run, title = '', extraCls = '') => {
      const btn = button(label, async () => {
        btn.disabled = true;
        try { await run(); }
        catch (error) { ctx.toast(error.message); }
        finally { btn.disabled = false; }
      }, (id === 'triple' ? 'primary ' : '') + extraCls, title || label);
      btn.dataset.action = id;
      if (paths[id]) btn.prepend(icon(id));
      this.actions[id] = btn;
      return btn;
    };

    const ownerId = this.live ? d.uid : d.ownerMid;
    const ownerName = this.series ? chips(d.seasonTypeName, d.followText) : this.live ? d.anchorName : d.ownerName;
    const ownerSub = this.live ? d.areaBadge : (!this.series ? d.typeName : '');
    const avatarUrl = this.series ? d.coverUrl : this.live ? d.anchorFace : d.ownerFace;
    const ownerBtn = button(
      el('span', 'watch-owner-meta',
        el('span', 'watch-ellipsis', ownerName),
        ownerSub ? el('small', 'watch-ellipsis', ownerSub) : null),
      () => ctx.space(ownerId), 'watch-owner', ownerName);
    ownerBtn.disabled = !(ownerId > 0);
    ownerBtn.prepend(portrait(ctx, avatarUrl));

    const title = el('strong', 'watch-title', d.title);
    title.title = d.title;
    const titleRow = el('div', 'watch-title-row',
      this.live && d.statusText ? el('span', 'watch-live-pill', d.statusText) : null,
      title);

    const follow = action('follow', this.series ? '追番' : this.live ? '关注主播' : '关注', () => this.act('follow'));
    const mini = action('mini', '小窗', this.toggleMini, '置顶迷你小窗 (P)');
    const sidebar = action('sidebar', this.live ? '聊天室' : '侧栏',
      () => this.toggleSidebar(), this.live ? '折叠 / 展开聊天室 (T)' : '折叠 / 展开右侧推荐栏 (T)');
    const channelRow = el('div', 'watch-channel',
      el('div', 'watch-channel-left', ownerBtn, follow),
      el('div', 'watch-channel-tools', mini, sidebar));

    const copyText = async (text, toastMsg) => {
      await navigator.clipboard.writeText(text);
      this.closeDrawers();
      ctx.toast(toastMsg);
    };
    const copy = action('copy', this.live ? '复制直播间链接' : '复制链接',
      () => copyText(url, '已复制链接'), '', 'primary');
    const copySummary = button('复制标题 + 链接', () => {
      const summary = this.live ? `【${d.anchorName} 的直播间】${d.title} ${url}` : `【${d.title}】${url}`;
      return copyText(summary, '已复制标题与分享链接');
    });
    const copyId = button(this.live ? '复制房间号' : '复制 BV / 剧集号',
      () => copyText(shortId, '已复制 ' + shortId));
    const open = action('open', '浏览器打开', () => {
      this.closeDrawers();
      return desk.openExternal(url);
    });

    const shareDrawer = el('div', 'watch-share');
    const shareHead = el('div', 'watch-drawer-head',
      el('strong', '', icon('share'), this.live ? '分享直播间' : '分享当前视频'),
      button('关闭', () => this.closeDrawers()));
    const shareActions = el('div', 'watch-drawer-actions', copy, copySummary);
    if (!this.live) {
      shareActions.append(button('复制当前进度链接', () => {
        const sec = Math.max(0, Math.floor(this.position || 0));
        const timed = sec > 0 ? `${url}?t=${sec}` : url;
        return copyText(timed, sec > 0 ? `已复制当前进度链接 (${duration(sec)})` : '已复制链接');
      }));
    }
    shareActions.append(copyId, open);
    shareDrawer.append(shareHead, shareActions);
    shareDrawer.hidden = true;
    this.shareDrawer = shareDrawer;

    const shareBtn = action('share', '分享', () => {
      const willOpen = shareDrawer.hidden;
      this.closeDrawers(willOpen ? shareDrawer : null);
      shareDrawer.hidden = !willOpen;
      shareBtn.setAttribute('aria-pressed', String(willOpen));
    }, this.live ? '分享直播间' : '分享视频（复制链接 / 当前进度 / BV号）');

    this.summary = el('div', 'watch-desc-meta watch-ellipsis', this.meta());

    if (this.live) {
      const openQuick = button('浏览器打开', () => desk.openExternal(url));
      openQuick.prepend(icon('open'));
      const engage = el('div', 'watch-engage',
        action('reload', '刷新直播流', () => d.isLive ? this.loadStream() : this.load()),
        shareBtn,
        openQuick);

      const liveDescCard = el('div', 'watch-desc-card expanded',
        el('div', 'watch-desc-head', this.summary),
        d.description ? el('p', 'watch-desc-body', d.description) : null);

      this.info.replaceChildren(titleRow, channelRow, engage, shareDrawer, liveDescCard);
    } else {
      // Seamless attached Bilibili danmaku bar right under 16:9 video stage
      const composer = form('发一条友善的弹幕见证当下（回车直接发送并实时上屏）…', '发送弹幕', message => this.sendDanmaku(message));
      this.dmBadge = el('span', 'watch-dm-badge', '实时弹幕');
      composer.node.prepend(this.dmBadge);
      this.composer?.remove();
      this.composer = composer.node;
      this.main.append(this.composer);

      this.picker = el('div', 'watch-picker');
      this.picker.hidden = true;

      const engage = el('div', 'watch-engage',
        action('like', '点赞', () => this.act('like')),
        action('coin', '投币', () => this.act('coin'), '投 2 枚硬币并点赞'),
        action('favorite', '收藏', () => this.favorite(), '选择收藏夹'),
        action('triple', '一键三连', () => this.act('triple'), '一键点赞 + 投币 + 收藏'),
        shareBtn,
        action('later', '稍后再看', () => this.act('later'), '加入稍后再看'));

      // YouTube-style rounded collapsible description box
      const descCard = el('div', 'watch-desc-card');
      const descBtn = button('展开全部', () => {
        const expanded = descCard.classList.toggle('expanded');
        descBtn.textContent = expanded ? '收起简介' : '展开全部';
        descBtn.setAttribute('aria-pressed', String(expanded));
      }, '', '展开 / 收起视频简介');
      descBtn.dataset.action = 'description';
      descBtn.setAttribute('aria-pressed', 'false');
      this.actions.description = descBtn;

      const descText = d.description || d.evaluate || '';
      descCard.append(
        el('div', 'watch-desc-head', this.summary, descBtn),
        el('p', 'watch-desc-body', descText || '暂无简介'));

      this.info.replaceChildren(titleRow, channelRow, engage, this.picker, shareDrawer, descCard);
    }
    this.renderStats();
    this.updateSidebarButton();
  }

  chat() {
    const { detail: d, ctx } = this;
    const realRoomId = d.roomId;
    this.watched = el('small', '', d.onlineCount > 0 ? count(d.onlineCount) + ' 人气' : '');
    this.summary.textContent = this.meta();

    const dot = el('span', 'watch-chat-dot');
    dot.dataset.state = d.isLive ? 'connecting' : 'disconnected';
    const statusLabel = el('span', 'watch-chat-meta', d.isLive ? '正在连接弹幕服务器…' : '当前未开播');
    const setConnState = state => {
      dot.dataset.state = state;
      const map = { connected: '弹幕已连接', connecting: '正在连接…', reconnecting: '正在重连…', disconnected: '连接已断开' };
      statusLabel.textContent = chips(map[state] || state, this.watched.textContent);
    };

    const reconnectBtn = button('重连', () => this.reconnectChat?.(), 'watch-chat-reconnect', '重新连接弹幕服务器');
    reconnectBtn.prepend(icon('reload'));
    reconnectBtn.hidden = !d.isLive;

    const heading = el('div', 'watch-chat-head',
      el('div', 'watch-chat-title', el('strong', '', dot, '实时弹幕聊天室'), statusLabel),
      reconnectBtn);

    const log = el('div', 'watch-chat');
    const appendBubble = m => {
      const follow = log.scrollHeight - log.scrollTop - log.clientHeight < 60;
      const bubble = el('div', 'watch-bubble');
      if (m.isSystem) bubble.classList.add('system');
      else {
        const author = el('strong', '', m.userName || '观众');
        if (m.isSelf) {
          bubble.classList.add('self');
          author.prepend(el('span', 'watch-self-tag', '我'));
        }
        if (m.hasMedal) author.prepend(el('span', 'watch-badge', m.medalBadge));
        if (m.isSuperChat) {
          bubble.classList.add('super');
          author.prepend(el('span', 'watch-price', 'SC ¥' + m.superChatPrice));
        }
        bubble.append(author);
      }
      bubble.append(m.content);
      log.append(bubble);
      while (log.childElementCount > 240) log.firstElementChild.remove();
      if (follow) log.scrollTop = log.scrollHeight;
    };

    const compose = form('发一条直播弹幕（回车发送）…', '发送', async message => {
      if (!await change(ctx, 'SendLiveDanmaku', { realRoomId, message }, true)) return false;
      this.recentSelfChat.push({ text: message, at: Date.now() });
      appendBubble({
        userName: ctx.user()?.userName || '我',
        content: message,
        isSelf: true
      });
      this.send({ type: 'pushLiveDanmaku', text: message, color: '#FFFFFF', isSelf: true });
      return true;
    });
    compose.node.hidden = !d.isLive;
    this.side.replaceChildren(heading, log, compose.node);
    if (!d.isLive) return;

    const poll = async (start = false) => {
      if (this.disposed) return;
      clearTimeout(this.pollTimer);
      try {
        if (start) {
          setConnState('connecting');
          await api('StartLiveChat', { realRoomId });
        }
        if (this.disposed) return;
        const rows = await api('ReadLiveChat', { realRoomId });
        if (this.disposed) return;
        const now = Date.now();
        this.recentSelfChat = this.recentSelfChat.filter(x => now - x.at < 6000);
        for (const m of rows) {
          if (m.connectionState) {
            setConnState(m.connectionState);
            continue;
          }
          if (m.watchedText) {
            this.watched.textContent = m.watchedText;
            this.summary.textContent = this.meta();
            setConnState(dot.dataset.state || 'connected');
            continue;
          }
          if (!m.isSystem && !m.isSuperChat && this.recentSelfChat.length) {
            const idx = this.recentSelfChat.findIndex(x => x.text === m.content);
            if (idx >= 0) {
              this.recentSelfChat.splice(idx, 1);
              continue;
            }
          }
          appendBubble(m);
          if (!m.isSystem) {
            this.send({ type: 'pushLiveDanmaku', text: m.content, color: m.colorHex });
          }
        }
        this.pollTimer = setTimeout(poll, 500);
      } catch (error) {
        setConnState('disconnected');
        appendBubble({ isSystem: true, content: error.message || '弹幕连接失败' });
      }
    };
    this.reconnectChat = () => poll(true);
    poll(true);
  }
}

// Keep the parent list mounted while reading replies so the scroll position,
// draft and pagination survive a trip into a thread.
function discussion(ctx, aid, replyCount = 0, onJump = null) {
  const area = el('div', 'watch-discussion');
  if (!(aid > 0)) {
    area.textContent = '暂无评论';
    return area;
  }
  const main = el('div', 'watch-thread-list');
  const thread = el('div', 'watch-thread');
  thread.hidden = true;
  area.append(main, thread);
  let mode = 3;

  function showThread(root) {
    main.hidden = true;
    thread.hidden = false;
    const back = button('‹  返回全部评论', () => {
      main.hidden = false;
      thread.hidden = true;
      thread.replaceChildren();
    }, 'watch-back');
    build(thread, back, root);
  }

  function build(container, head, root = null) {
    let target = root, page = 1;
    const seen = new Set();
    const banner = el('div', 'watch-reply-target');
    const { node: composer, input } = form('发一条友善的评论…', root ? '回复' : '发布评论', post);
    const list = el('div', 'watch-replies');
    const more = button('', load, 'watch-more');
    const feed = el('div', 'watch-comment-feed', list, more);
    const fields = el('div', 'watch-fields', banner, composer);
    if (root) {
      const rootWrap = el('div', 'watch-thread-root', card(root, true));
      container.replaceChildren(head, rootWrap, fields, el('small', 'watch-thread-label', '全部回复'), feed);
    } else {
      container.replaceChildren(head, fields, feed);
    }
    replyTo(root);
    load();

    function replyTo(next, focus = false) {
      target = next;
      banner.hidden = !target;
      if (target) {
        const label = (next === root ? '回复楼主 @' : '正在回复 @') + target.authorName;
        banner.replaceChildren(el('span', 'watch-ellipsis', label));
        if (next !== root) banner.append(button(root ? '改为回复楼主' : '取消', () => replyTo(root)));
      }
      input.placeholder = target ? '回复 @' + target.authorName + '…' : '发一条友善的评论…';
      if (focus) {
        (target ? banner : input).scrollIntoView({ block: 'nearest' });
        input.focus();
      }
    }

    async function load() {
      if (more.disabled) return;
      more.textContent = '正在加载…';
      more.disabled = true;
      try {
        const result = root
          ? await api('GetSubReplies', { aid, rootRpid: root.rpid, page })
          : await api('GetComments', { aid, mode, page });
        const rows = root ? result.replies : result;
        for (const row of rows) {
          if (seen.has(row.rpid)) continue;
          seen.add(row.rpid);
          list.append(card(row));
        }
        more.hidden = root ? !result.hasMore || !rows.length : rows.length < 15;
        more.textContent = root ? '加载更多回复' : '加载更多评论';
        if (!seen.size) list.textContent = root ? '暂无回复' : '暂无评论';
        page++;
      } catch (error) {
        more.textContent = '加载失败，点击重试';
        more.title = error.message;
      } finally {
        more.disabled = false;
      }
    }

    async function post(raw) {
      const to = target;
      const parentRpid = to?.rpid;
      const rootRpid = to?.rootRpid > 0 ? to.rootRpid : parentRpid;
      const message = parentRpid !== rootRpid && !raw.startsWith('回复 @')
        ? '回复 @' + to.authorName + ' :' + raw : raw;
      const result = await change(ctx, 'SendComment', { aid, message, rootRpid, parentRpid });
      if (!result) return false;
      if (to === target) replyTo(root);
      const user = ctx.user();
      const created = {
        message, parentRpid, rootRpid, rpid: result.rpid, authorName: user?.userName || '我',
        authorMid: user?.mid, authorFace: user?.faceUrl, authorLevel: user?.level, metaLine: '刚刚',
        likeCount: 0, isLiked: false, previewReplies: [], replyCount: 0
      };
      if (!seen.size) list.replaceChildren();
      if (rootRpid) {
        const original = root || roots.get(rootRpid);
        if (original) {
          original.replyCount++;
          (original.previewReplies ??= []).push(created);
          refresh.get(original)?.();
        }
      }
      if (root || !rootRpid) {
        seen.add(created.rpid);
        if (root) list.append(card(created));
        else list.prepend(card(created));
        feed.scrollTop = root ? feed.scrollHeight : 0;
      }
      return true;
    }

    function card(comment, pinned = false) {
      const avatar = portrait(ctx, comment.authorFace);
      const author = button(comment.authorName, () => ctx.space(comment.authorMid), 'watch-author');
      if (comment.authorLevel) author.append(el('span', 'watch-badge', 'LV' + comment.authorLevel));
      if (pinned) author.append(el('span', 'watch-badge', '楼主'));
      const by = el('div', 'watch-comment-by', author, el('small', '', comment.metaLine || comment.createdAtText));
      const like = button('', async () => {
        like.disabled = true;
        const next = !comment.isLiked;
        const result = await change(ctx, 'LikeComment', { aid, rpid: comment.rpid, like: next }, true);
        if (result) {
          comment.isLiked = next;
          comment.likeCount = Math.max(0, Number(comment.likeCount) + (next ? 1 : -1));
          renderLike();
          if (pinned) refresh.get(comment)?.();
        }
        like.disabled = false;
      }, 'watch-like', '点赞评论');
      function renderLike() {
        like.replaceChildren(icon('heart'), count(comment.likeCount));
        like.setAttribute('aria-pressed', String(comment.isLiked));
      }
      renderLike();
      const actions = el('div', 'watch-comment-actions', like, button('回复', () => replyTo(comment, true)));
      const body = el('div', 'watch-comment-body', el('div', 'watch-author-line', avatar, by),
        el('p', '', comment.message), actions);
      if (!root) {
        roots.set(comment.rpid, comment);
        const previews = el('div', 'watch-preview');
        body.append(previews);
        const paint = () => {
          renderLike();
          previews.replaceChildren();
          for (const sub of (comment.previewReplies || []).slice(0, 3)) {
            const name = button(sub.authorName, () => ctx.space(sub.authorMid), 'watch-author');
            previews.append(el('div', '', name, '：', sub.message, button('回复', () => replyTo(sub, true))));
          }
          if (comment.replyCount) {
            previews.append(button('共 ' + comment.replyCount + ' 条回复，点击查看全部 ›', () => showThread(comment), 'watch-expand'));
          }
        };
        refresh.set(comment, paint);
        paint();
      }
      return body;
    }
  }

  const roots = new Map(), refresh = new WeakMap();
  const titleBtn = button('评论', () => onJump?.(), 'watch-comments-title');
  titleBtn.dataset.tab = 'comments';
  const order = el('div', 'watch-order');
  const header = el('div', 'watch-comments-head',
    titleBtn,
    replyCount > 0 ? el('small', 'watch-comments-count', count(replyCount) + ' 条') : null,
    order);
  for (const [key, label] of [[3, '按热度'], [2, '按最新']]) {
    const option = button(label, () => {
      if (mode === key) return;
      mode = key;
      roots.clear();
      for (const node of order.children) node.setAttribute('aria-pressed', String(node === option));
      build(main, header);
    });
    option.setAttribute('aria-pressed', String(mode === key));
    order.append(option);
  }
  build(main, header);
  return area;
}

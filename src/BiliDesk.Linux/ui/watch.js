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

function clamp(v, min, max) {
  return Math.max(min, Math.min(max, v));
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
  'Space', 'KeyK', 'KeyM', 'KeyD', 'KeyC', 'KeyI', 'KeyO', 'KeyT', 'KeyF', 'KeyP', 'Escape',
  'ArrowLeft', 'ArrowRight', 'ArrowDown', 'ArrowUp', 'F12',
  'KeyQ', 'KeyW', 'KeyE', 'KeyA', 'KeyL', 'KeyS', 'KeyG', 'KeyR',
  'BracketLeft', 'BracketRight', 'Slash', 'Comma', 'Period', 'KeyN'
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
    session?.updateAdaptiveLayout();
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
      case 'goBack': return ctx.back();
      case 'goForward': return ctx.forward();
      case 'focusSearch': return ctx.focusSearch();
      case 'toggleMiniPlayer':
        return toggleMini();
      case 'toggleFullscreen':
        return switchMode(mode.fullscreen ? 'exitFullscreen' : 'fullscreen');
      case 'exitFullscreen':
        if (session.closeOpenDrawer()) return;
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
      session?.updateAdaptiveLayout();
    },
    current() { return session?.current(); },
    matches(item) { return session?.matches(item); },
    play(item) {
      if (session?.matches(item)) return;
      if (session && !session.live && session.detail) {
        const part = session.series && item.epId > 0
          ? session.pages.find(p => String(p.epId) === String(item.epId))
          : !session.series && session.bvid === item.bvid && (item.cid > 0 || item.page > 0) &&
            (item.cid > 0
              ? session.pages.find(p => String(p.cid) === String(item.cid))
              : session.pages.find((p, i) => Number(p.page || i + 1) === Number(item.page)));
        if (part) return session.select(part, 0, true);
      }
      session?.dispose();
      session = new WatchSession(root, ctx, item);
      return session.load();
    },
    stop() {
      session?.dispose();
      session = null;
      if (mode.fullscreen || mode.mini) switchMode(mode.mini ? 'restore' : 'exitFullscreen');
    },
    applyLayoutSettings(preferredSideTab = null) { session?.arrangeModules(false, preferredSideTab); },
    syncPlaybackSettings() { session?.syncPlaybackSettings(); },
    refreshUser() { return session?.refreshUser(); },
    // Focus moves into the iframe synchronously. Queuing blur/keyup via
    // postMessage could cancel the next physical keydown in the frame.
    cancelKeys() {
      const frame = session?.frame.contentWindow;
      if (frame) frame.dispatchEvent(new frame.Event('cancelShortcuts'));
    },
    releaseKey(event) {
      const frame = session?.frame.contentWindow;
      if (frame) frame.dispatchEvent(new frame.KeyboardEvent('keyup', { code: event.code }));
    },
    key(event) {
      if (!session || event.isComposing || event.ctrlKey || event.metaKey || event.altKey ||
          !keyboard.has(event.code)) return false;
      if (event.shiftKey && !['KeyP', 'KeyN', 'Slash', 'Comma', 'Period'].includes(event.code)) return false;
      if (!event.shiftKey && ['KeyN', 'Comma', 'Period'].includes(event.code)) return false;
      event.preventDefault();
      if (event.code === 'Escape' && session.closeOpenDrawer()) return true;
      // Keep the clicked part focused. The shared player also owns both hold timers.
      const frame = session.frame.contentWindow;
      frame.dispatchEvent(new frame.KeyboardEvent('keydown', {
        code: event.code, key: event.key, shiftKey: event.shiftKey, repeat: event.repeat
      }));
      return true;
    }
  };
}

class WatchSession {
  constructor(root, ctx, item) {
    this.root = root;
    this.ctx = ctx;
    this.item = item;
    this.live = item.roomId > 0;
    this.series = item.epId > 0 || item.seasonId > 0;
    this.aspectRatio = 16 / 9;
    this.sideOpen = true;
    this.activeSideTab = 'comments';
    this.activeBottomTab = '';
    this.totalDanmakuCount = 0;
    this.pages = [];
    this.collectionEpisodes = [];
    this.collectionTitle = '';
    this.partButtons = [];
    this.relatedVideos = [];
    this.autoPlayInputs = [];

    this.frame = el('iframe', '');
    this.frame.title = 'BiliDesk 播放器';
    this.frame.allow = 'autoplay; fullscreen';
    this.frame.src = '/player/player.html';

    this.status = el('div', 'watch-status', '正在加载…');
    this.status.setAttribute('role', 'status');
    this.info = el('div', 'watch-info');
    this.descSlot = el('div', 'watch-desc-slot');
    this.bottomTabsBar = el('div', 'watch-tabs watch-bottom-tabs');
    this.bottomTabsBar.hidden = true;
    this.bottomFeedSlot = el('div', 'watch-bottom-feed');
    this.sideTabsBar = el('div', 'watch-tabs');
    this.sideBody = el('div', 'watch-side-body');
    this.side = el('div', 'watch-side');
    if (!this.live) this.side.append(this.sideTabsBar, this.sideBody);

    // Modular panels (created once and mounted dynamically into Bottom or Side)
    this.modules = {
      playlist: el('div', 'watch-panel watch-parts'),
      comments: el('div', 'watch-panel watch-comments'),
      description: el('div', 'watch-panel watch-description'),
      related: el('div', 'watch-panel watch-related'),
      danmaku: el('div', 'watch-panel watch-danmaku')
    };

    this.stage = el('div', 'watch-stage', this.frame, this.status);
    this.main = el('div', 'watch-main', this.stage);
    this.below = el('div', 'watch-below', this.info, this.descSlot, this.bottomTabsBar, this.bottomFeedSlot);
    this.primary = el('div', 'watch-primary', this.main, this.below);
    this.layout = el('div', 'watch-layout' + (this.live ? ' is-live' : ''), this.primary, this.side);
    root.append(this.layout);

    this.resizeObserver = typeof ResizeObserver !== 'undefined'
      ? new ResizeObserver(() => this.updateAdaptiveLayout())
      : null;
    this.resizeObserver?.observe(this.layout);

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
    this.relations = {};
    this.recentSelfChat = [];
    this.notify({ newVideo: true });
    this.updateAdaptiveLayout();
  }

  getPlacement(key) {
    const s = this.ctx.settings() || {};
    const map = {
      comments: ['panelPlacementComments', 'side'],
      description: ['panelPlacementDescription', 'bottom'],
      related: ['panelPlacementRelated', 'side'],
      danmaku: ['panelPlacementDanmaku', 'side'],
      playlist: ['panelPlacementPlaylist', 'side'],
      parts: ['panelPlacementPlaylist', 'side']
    };
    const [prop, fallback] = map[key] || ['', 'side'];
    const v = s[prop];
    return v === 'bottom' || v === 'side' ? v : fallback;
  }

  hasPlaylist() {
    return this.pages.length > 1 || this.collectionEpisodes.length > 1;
  }

  tabLabel(key) {
    switch (key) {
      case 'playlist':
        if (this.pages.length > 1 && this.collectionEpisodes.length > 1) return '分P / 合集';
        if (this.collectionEpisodes.length > 1) return `合集 (${this.collectionEpisodes.length})`;
        return this.series ? `选集 (${this.pages.length})` : `分P (${this.pages.length})`;
      case 'comments':
        return this.detail?.replyCount > 0 ? `评论 ${count(this.detail.replyCount)}` : '评论';
      case 'description':
        return '简介';
      case 'related':
        return '相关推荐';
      case 'danmaku':
        return this.totalDanmakuCount > 0 ? `弹幕 (${count(this.totalDanmakuCount)})` : '弹幕列表';
      default:
        return key;
    }
  }

  getBottomMinHeight() {
    if (this.live) return 172;
    const hasBottomFeed = (this.bottomKeys?.length || 0) > 0;
    const descBottom = this.getPlacement('description') === 'bottom';
    return hasBottomFeed ? 236 : (descBottom ? 176 : 112);
  }

  updateVideoDimensions(width, height) {
    if (!(width > 0 && height > 0)) return;
    const ratio = clamp(width / height, 0.42, 2.5);
    if (Math.abs(ratio - this.aspectRatio) > 0.005) {
      this.aspectRatio = ratio;
      this.updateAdaptiveLayout();
    }
  }

  updateAdaptiveLayout() {
    if (this.disposed) return;
    const compact = document.body.matches('.mini,.fullscreen') || this.root.classList.contains('floating');
    if (compact) {
      this.layout.classList.remove('portrait-mode');
      this.layout.style.removeProperty('--stage-w');
      this.layout.style.removeProperty('--stage-h');
      this.layout.style.removeProperty('--side-w');
      this.layout.style.removeProperty('--left-w');
      return;
    }

    const rect = this.layout.getBoundingClientRect();
    const w = rect.width;
    const h = rect.height;
    if (w <= 0 || h <= 0) return;

    // Narrow mobile-like viewport falls back to stacked CSS container query
    if (w < 820) {
      this.layout.classList.remove('portrait-mode');
      this.layout.style.setProperty('--stage-w', '100%');
      this.layout.style.setProperty('--stage-h', 'auto');
      this.layout.style.setProperty('--stage-aspect', String(this.aspectRatio));
      return;
    }

    const ratio = clamp(this.aspectRatio || (16 / 9), 0.42, 2.5);
    const sideOn = !this.side.hidden;
    const sideMin = Math.min(348, w * 0.44);
    const bottomMin = Math.min(this.getBottomMinHeight(), h * 0.48);

    // Portrait 3-column mode (aspect < 0.85 and width >= 900): Left (Bottom) | Center (Portrait video) | Right (Side)
    if (ratio < 0.85 && w >= 900) {
      this.layout.classList.add('portrait-mode');
      const pad = 12;
      const maxStageH = Math.max(180, h - pad * 2);
      const leftMin = Math.min(300, w * 0.34);
      const rightMin = sideOn ? Math.min(348, w * 0.36) : 0;
      const maxStageW = Math.max(180, w - leftMin - rightMin - pad * 2);

      let stageH = maxStageH;
      let stageW = stageH * ratio;
      if (stageW > maxStageW) {
        stageW = maxStageW;
        stageH = stageW / ratio;
      }

      const remW = Math.max(0, w - (stageW + pad * 2));
      let leftW, sideW;
      if (sideOn) {
        const extra = Math.max(0, remW - leftMin - rightMin);
        leftW = Math.floor(leftMin + extra * 0.46);
        sideW = Math.max(rightMin, Math.floor(w - leftW - (stageW + pad * 2)));
      } else {
        leftW = Math.floor(clamp(remW * 0.48, leftMin, Math.min(remW, 480)));
        sideW = 0;
      }

      this.layout.style.setProperty('--stage-w', Math.floor(stageW) + 'px');
      this.layout.style.setProperty('--stage-h', Math.floor(stageH) + 'px');
      this.layout.style.setProperty('--left-w', leftW + 'px');
      if (sideOn) this.layout.style.setProperty('--side-w', sideW + 'px');
      return;
    }

    // Landscape / Standard adaptive zero-black-bar layout
    this.layout.classList.remove('portrait-mode');
    const padX = 30; // 16 left + 14 right
    const padT = 12;
    const availStageH = Math.max(140, h - bottomMin - padT);

    if (sideOn) {
      const availStageW = Math.max(180, w - sideMin - padX);
      let stageW, stageH, sideW;
      if (availStageW / availStageH > ratio) {
        // Height hits min first -> Side expands horizontally to absorb remaining width (zero side black bars)
        stageH = availStageH;
        stageW = stageH * ratio;
        sideW = Math.max(sideMin, w - (stageW + padX));
      } else {
        // Width hits min first -> Bottom expands vertically to absorb remaining height (zero top/bottom black bars)
        stageW = availStageW;
        stageH = stageW / ratio;
        sideW = sideMin;
      }
      sideW = Math.floor(sideW);
      const leftColW = Math.max(0, w - sideW);
      stageW = Math.min(stageW, Math.max(0, leftColW - padX));
      stageH = stageW / ratio;
      this.layout.style.setProperty('--stage-w', Math.floor(stageW) + 'px');
      this.layout.style.setProperty('--stage-h', Math.floor(stageH) + 'px');
      this.layout.style.setProperty('--side-w', sideW + 'px');
    } else {
      const availStageW = Math.max(180, w - padX);
      let stageW, stageH;
      if (availStageW / availStageH > ratio) {
        stageH = availStageH;
        stageW = stageH * ratio;
      } else {
        stageW = availStageW;
        stageH = stageW / ratio;
      }
      this.layout.style.setProperty('--stage-w', Math.floor(stageW) + 'px');
      this.layout.style.setProperty('--stage-h', Math.floor(stageH) + 'px');
    }
  }

  arrangeModules(preferPlaylist = false, preferredSideTab = null) {
    if (this.live) {
      this.updateAdaptiveLayout();
      return;
    }

    const sideOrder = ['playlist', 'comments', 'related', 'danmaku', 'description'];
    const bottomOrder = ['playlist', 'comments', 'related', 'danmaku'];
    const showPlaylist = this.hasPlaylist();

    const sideKeys = sideOrder.filter(k => (k !== 'playlist' || showPlaylist) && this.getPlacement(k) === 'side');
    const bottomKeys = bottomOrder.filter(k => (k !== 'playlist' || showPlaylist) && this.getPlacement(k) === 'bottom');
    const descInBottom = this.getPlacement('description') === 'bottom';

    this.sideKeys = sideKeys;
    this.bottomKeys = bottomKeys;

    if (preferredSideTab && sideKeys.includes(preferredSideTab)) {
      this.activeSideTab = preferredSideTab;
    } else if (preferPlaylist && showPlaylist) {
      if (sideKeys.includes('playlist')) this.activeSideTab = 'playlist';
      else if (bottomKeys.includes('playlist')) this.activeBottomTab = 'playlist';
    }

    if (!sideKeys.includes(this.activeSideTab)) {
      this.activeSideTab = sideKeys.includes('comments') ? 'comments' : (sideKeys[0] || '');
    }
    if (!bottomKeys.includes(this.activeBottomTab)) {
      this.activeBottomTab = bottomKeys.includes('comments') ? 'comments' : (bottomKeys[0] || '');
    }

    // Mount description inline in bottom if configured for bottom
    this.descSlot.hidden = !descInBottom;
    if (descInBottom) {
      this.descSlot.replaceChildren(this.modules.description);
    } else if (this.modules.description.parentElement === this.descSlot) {
      this.modules.description.remove();
    }

    // Bottom tabs & active bottom feed module
    this.bottomTabsBar.hidden = bottomKeys.length <= 1;
    this.bottomFeedSlot.hidden = bottomKeys.length === 0;
    if (bottomKeys.length > 1) {
      const track = el('div', 'watch-tabs-track');
      for (const k of bottomKeys) {
        const tabBtn = button(this.tabLabel(k), () => this.activateTab(k, 'bottom'));
        tabBtn.dataset.tab = k === 'playlist' ? 'parts' : k;
        tabBtn.dataset.module = k;
        tabBtn.setAttribute('aria-pressed', String(k === this.activeBottomTab));
        track.append(tabBtn);
      }
      this.bottomTabsBar.replaceChildren(track);
    } else {
      this.bottomTabsBar.replaceChildren();
    }
    if (this.activeBottomTab && this.modules[this.activeBottomTab]) {
      this.bottomFeedSlot.replaceChildren(this.modules[this.activeBottomTab]);
    } else {
      this.bottomFeedSlot.replaceChildren();
    }

    // Side tabs & active side module
    const hasSide = sideKeys.length > 0;
    this.side.hidden = !hasSide || !this.sideOpen;
    if (hasSide) {
      const track = el('div', 'watch-tabs-track');
      for (const k of sideKeys) {
        const tabBtn = button(this.tabLabel(k), () => this.activateTab(k, 'side'));
        tabBtn.dataset.tab = k === 'playlist' ? 'parts' : k;
        tabBtn.dataset.module = k;
        tabBtn.setAttribute('aria-pressed', String(k === this.activeSideTab));
        track.append(tabBtn);
      }
      this.sideTabsBar.replaceChildren(track);
      if (this.activeSideTab && this.modules[this.activeSideTab]) {
        this.sideBody.replaceChildren(this.modules[this.activeSideTab]);
      }
    } else {
      this.sideTabsBar.replaceChildren();
      this.sideBody.replaceChildren();
    }

    this.updateSidebarButton();
    this.updateAdaptiveLayout();
    if (this.activeSideTab === 'playlist' || this.activeBottomTab === 'playlist') {
      this.scrollActivePlaylistIntoView(this.collectionEpisodes.length > 1 && this.pages.length <= 1);
    }
  }

  activateTab(key, region = null) {
    const norm = key === 'parts' ? 'playlist' : key;
    if ((region === 'side' || (!region && this.sideKeys?.includes(norm))) && this.sideKeys?.includes(norm)) {
      this.activeSideTab = norm;
      this.sideOpen = true;
    } else if ((region === 'bottom' || (!region && this.bottomKeys?.includes(norm))) && this.bottomKeys?.includes(norm)) {
      this.activeBottomTab = norm;
    }
    this.arrangeModules(false);
  }

  refreshTabLabels() {
    for (const bar of [this.sideTabsBar, this.bottomTabsBar]) {
      for (const btn of bar.querySelectorAll('button[data-module]')) {
        btn.textContent = this.tabLabel(btn.dataset.module);
      }
    }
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

  current() {
    if (this.live) return { roomId: this.detail?.roomId || this.item.roomId };
    if (this.series) return {
      seasonId: this.detail?.seasonId || this.item.seasonId, epId: this.page?.epId || this.item.epId
    };
    return { bvid: this.bvid || this.item.bvid, cid: this.page?.cid || this.item.cid };
  }

  matches(item) {
    const current = this.current();
    if (this.live) return item.roomId > 0 && [this.item.roomId, current.roomId, this.detail?.shortId]
      .some(id => String(id) === String(item.roomId));
    if (this.series) return item.epId > 0
      ? String(current.epId) === String(item.epId)
      : item.seasonId > 0 && String(current.seasonId) === String(item.seasonId);
    const currentPageNum = Number(this.page?.page || (this.pages.indexOf(this.page) + 1) || this.item.page || 0);
    return item.bvid && [current.bvid, this.item.bvid].includes(item.bvid) &&
      (!(item.cid > 0) || String(item.cid) === String(current.cid)) &&
      (!(item.page > 0) || Number(item.page) === currentPageNum);
  }

  notify(change = {}) {
    if (this.disposed) return;
    const d = this.detail || this.item;
    const part = this.pages?.length > 1 && this.page?.displayTitle;
    const title = part ? chips(d.title, part) : d.title;
    this.ctx.nowPlaying({ title: title || '正在加载…', media: this.current(), ...change });
  }

  send(msg) {
    if (!this.disposed && this.loaded) this.frame.contentWindow?.postMessage(msg, location.origin);
  }

  updateSidebarButton() {
    const btn = this.actions?.sidebar;
    if (!btn) return;
    const hasSide = this.live || (this.sideKeys?.length || 0) > 0;
    btn.hidden = !hasSide;
    const open = !this.side.hidden;
    btn.setAttribute('aria-pressed', String(open));
    btn.replaceChildren(icon('sidebar'), open
      ? (this.live ? '收起聊天室' : '收起侧栏')
      : (this.live ? '展开聊天室' : '展开侧栏'));
  }

  toggleSidebar() {
    this.sideOpen = !this.sideOpen;
    if (this.live) {
      this.side.hidden = !this.sideOpen;
    } else {
      this.side.hidden = !this.sideOpen || !(this.sideKeys?.length > 0);
    }
    this.layout.classList.toggle('side-collapsed', this.side.hidden);
    this.updateSidebarButton();
    this.updateAdaptiveLayout();
    if (this.activeSideTab === 'playlist' || this.activeBottomTab === 'playlist') {
      this.scrollActivePlaylistIntoView(this.collectionEpisodes.length > 1 && this.pages.length <= 1);
    }
  }

  dispose() {
    this.resizeObserver?.disconnect();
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
    const { roomId, epId, seasonId, bvid, cid, page: preferredPage } = this.item;
    try {
      const detail = this.live ? await api('GetLiveRoomDetail', { roomId })
        : this.series ? await api('GetBangumiSeasonDetail', { seasonId, epId })
          : await api('GetVideoDetail', { bvidOrAid: bvid });
      if (this.disposed) return;
      if (!detail || (this.series && !detail.episodes?.length)) throw Error('未找到可播放的内容');
      this.detail = detail;
      if (this.live) {
        this.ctx.updateMedia(this.current());
        this.relations.isFollowingOwner = detail.isFollowing;
        this.notify();
        this.renderInfo();
        this.chat();
        this.updateAdaptiveLayout();
        if (!detail.isLive) {
          this.status.textContent = '主播「' + detail.anchorName + '」当前' + detail.statusText;
          return;
        }
        this.loadStream();
        return;
      }
      this.relations.isFollowingOwner = detail.isFollowed;
      this.pages = this.series ? detail.episodes : detail.pages?.length ? detail.pages : [detail];
      this.relatedVideos = [];
      this.collectionTitle = detail.collection?.title || '';
      this.collectionEpisodes = (detail.collection?.sections || []).flatMap(sec => sec.episodes || []);
      const index = this.series
        ? this.pages.findIndex(p => String(p.epId) === String(epId > 0 ? epId : detail.lastWatchedEpId))
        : cid > 0
          ? this.pages.findIndex(p => String(p.cid) === String(cid))
          : preferredPage > 0
            ? this.pages.findIndex((p, i) => Number(p.page || i + 1) === Number(preferredPage))
            : 0;
      const page = this.pages[Math.max(0, index)];
      this.page = null;
      this.renderPlaylistModule();
      const resume = this.series && !(epId > 0) && page.epId === detail.lastWatchedEpId &&
        detail.lastWatchedSeconds > 5 && (!page.durationSeconds || detail.lastWatchedSeconds < page.durationSeconds - 15);
      this.select(page, resume ? detail.lastWatchedSeconds : 0);
      this.arrangeModules(this.hasPlaylist());
    } catch (error) {
      this.fail(error, () => this.load());
    }
  }

  applyInitialDimension(page) {
    const d = this.detail;
    if (page?.dimensionWidth > 0 && page?.dimensionHeight > 0) {
      this.updateVideoDimensions(page.dimensionWidth, page.dimensionHeight);
    } else if (d?.dimensionWidth > 0 && d?.dimensionHeight > 0) {
      this.updateVideoDimensions(d.dimensionWidth, d.dimensionHeight);
    } else {
      this.aspectRatio = 16 / 9;
      this.updateAdaptiveLayout();
    }
  }

  select(page, startTime = 0, restoring = false) {
    if (!page || page === this.page) return;
    const d = this.detail;
    this.send({ type: 'stop' });
    const changedEpisode = this.series && !!this.page && !restoring;
    this.page = page;
    this.position = startTime;
    this.refreshedAt = 0;
    this.aid = this.series ? page.aid : d.aid;
    this.bvid = this.series ? page.bvid : d.bvid;
    this.ctx.updateMedia(this.current(), changedEpisode);
    this.applyInitialDimension(page);
    this.notify({ changedEpisode });
    this.renderInfo();
    this.partButtons.forEach((b, index) => b.classList.toggle('selected', this.pages[index] === page));
    this.syncCollectionSelection();
    this.scrollActivePlaylistIntoView(this.collectionEpisodes.length > 1 && this.pages.length <= 1);
    this.quality = this.ctx.settings().preferredQuality || 80;
    this.loadStream(startTime);
    this.loadDanmaku(page);
    this.loadSubtitles(page);
    if (this.commentsAid !== this.aid) {
      this.commentsAid = this.aid;
      if (this.series) {
        this.relations = { isFollowingOwner: this.relations.isFollowingOwner };
        this.renderStats();
      }
      this.modules.comments.replaceChildren(discussion(this.ctx, this.aid, this.detail?.replyCount, () => {
        this.activateTab('comments');
      }));
      this.loadRelated();
      this.loadRelations();
    }
    this.refreshTabLabels();
  }

  findCurrentPageIndex() {
    if (!this.page || !this.pages.length) return -1;
    const direct = this.pages.indexOf(this.page);
    if (direct >= 0) return direct;
    return this.pages.findIndex(p =>
      String(p.cid) === String(this.page.cid) && (!this.series || String(p.epId) === String(this.page.epId)));
  }

  findCurrentCollectionEpisodeIndex() {
    if (!(this.collectionEpisodes.length > 1) || !this.detail) return -1;
    const curBvid = (this.detail.bvid || '').toLowerCase();
    const curAid = String(this.detail.aid || '');
    const curCid = String(this.page?.cid || this.detail.cid || '');

    const sameVideo = ep =>
      (ep.bvid && curBvid && ep.bvid.toLowerCase() === curBvid) ||
      (ep.aid && curAid && String(ep.aid) === curAid);

    if (curCid && curCid !== '0') {
      const exact = this.collectionEpisodes.findIndex(ep => sameVideo(ep) && ep.cid && String(ep.cid) === curCid);
      if (exact >= 0) return exact;
    }
    return this.collectionEpisodes.findIndex(sameVideo);
  }

  syncCollectionSelection() {
    if (!this.collectionButtons?.length) return;
    const curIdx = this.findCurrentCollectionEpisodeIndex();
    this.collectionButtons.forEach((btn, i) => btn.classList.toggle('selected', i === curIdx));
  }

  scrollActivePlaylistIntoView(preferCollection = false) {
    if (this.disposed || this.live || !this.hasPlaylist()) return;
    requestAnimationFrame(() => {
      if (this.disposed) return;
      const colIdx = this.findCurrentCollectionEpisodeIndex();
      const pageIdx = this.findCurrentPageIndex();
      const colBtn = colIdx >= 0 ? this.collectionButtons?.[colIdx] : null;
      const partBtn = pageIdx >= 0 ? this.partButtons?.[pageIdx] : null;
      const target = preferCollection ? (colBtn || partBtn) : (partBtn || colBtn);
      if (!target || !target.isConnected) return;

      const scroller = target.closest('.watch-side-body, .watch-below');
      if (scroller && scroller.clientHeight > 0 && target.offsetHeight > 0) {
        const scRect = scroller.getBoundingClientRect();
        const tRect = target.getBoundingClientRect();
        const desiredTop = scroller.scrollTop + (tRect.top - scRect.top) - (scroller.clientHeight - tRect.height) / 2;
        scroller.scrollTop = Math.max(0, Math.min(desiredTop, Math.max(0, scroller.scrollHeight - scroller.clientHeight)));
        return;
      }
      target.scrollIntoView({ block: 'center' });
    });
  }

  neighbor(direction) {
    const part = this.findCurrentPageIndex();
    const page = part >= 0 && this.pages[part + direction];
    if (page) return { title: page.displayTitle || page.partTitle, play: () => this.select(page) };
    const index = this.findCurrentCollectionEpisodeIndex();
    const ep = index >= 0 && this.collectionEpisodes[index + direction];
    if (ep && (ep.bvid || ep.aid)) return {
      title: ep.title,
      play: () => this.ctx.playFromPlayer({ bvid: ep.bvid || 'av' + ep.aid, cid: Number(ep.cid) ? ep.cid : undefined })
    };
    return null;
  }

  pushPlaylistNav() {
    const prev = this.neighbor(-1);
    const next = this.neighbor(1);
    this.send({ type: 'playlistNav', visible: !this.live && this.hasPlaylist(),
      hasPrev: !!prev, hasNext: !!next, prevTitle: prev?.title, nextTitle: next?.title });
  }

  playNext() {
    const next = this.neighbor(1);
    if (next) return next.play();
    // Priority 3: First related video only after multi-P & collection finish
    const nextRelated = (this.relatedVideos || []).find(v => v?.bvid && v.bvid !== this.bvid);
    if (nextRelated) {
      this.ctx.playFromPlayer(nextRelated);
    }
  }

  buildPlayerSettingsPayload(settings) {
    const s = settings || {};
    return {
      volume: typeof s.defaultVolume === 'number' && Number.isFinite(s.defaultVolume) ? s.defaultVolume : 0.85,
      muted: Boolean(s.defaultMuted),
      playbackRate: this.live ? 1 : (typeof s.defaultPlaybackRate === 'number' && Number.isFinite(s.defaultPlaybackRate) ? s.defaultPlaybackRate : 1),
      danmakuEnabled: s.danmakuEnabled !== false,
      advancedDanmakuEnabled: s.advancedDanmakuEnabled !== false,
      danmakuOpacity: typeof s.danmakuOpacity === 'number' && Number.isFinite(s.danmakuOpacity) ? s.danmakuOpacity : 0.85,
      danmakuScale: typeof s.danmakuScale === 'number' && Number.isFinite(s.danmakuScale) ? s.danmakuScale : 1,
      danmakuSpeed: typeof s.danmakuSpeed === 'number' && Number.isFinite(s.danmakuSpeed) ? s.danmakuSpeed : 1,
      danmakuArea: typeof s.danmakuAreaRatio === 'number' && Number.isFinite(s.danmakuAreaRatio) ? s.danmakuAreaRatio : 0.65,
      danmakuStroke: s.danmakuStroke || 'heavy',
      subtitleEnabled: s.subtitleEnabled !== false,
      subtitleScale: typeof s.subtitleScale === 'number' && Number.isFinite(s.subtitleScale) ? s.subtitleScale : 1,
      subtitleBgOpacity: typeof s.subtitleBgOpacity === 'number' && Number.isFinite(s.subtitleBgOpacity) ? s.subtitleBgOpacity : 0.62,
      autoPlayNext: s.autoPlayNext !== false,
      loopSingle: Boolean(s.loopSingle),
      autoPlayCountdownSeconds: s.autoPlayCountdownSeconds ?? 5
    };
  }

  syncAutoPlayControls() {
    const enabled = this.ctx.settings()?.autoPlayNext !== false;
    for (const input of this.autoPlayInputs || []) {
      input.checked = enabled;
    }
  }

  syncPlaybackSettings() {
    this.syncAutoPlayControls();
    this.send({ type: 'updateSettings', settings: this.buildPlayerSettingsPayload(this.ctx.settings()) });
  }

  pushRelatedToPlayer() {
    if (this.live || this.disposed) return;
    const pageIdx = this.findCurrentPageIndex();
    const epIdx = this.findCurrentCollectionEpisodeIndex();
    const curBvidLower = (this.bvid || '').toLowerCase();

    const relatedPool = (this.relatedVideos || [])
      .filter(v => v?.bvid && v.bvid.toLowerCase() !== curBvidLower);

    let nextItem = null;
    let nextKind = null;
    let nextBvid = '';

    // Priority 1: Next P / Bangumi episode
    if (this.pages.length > 1 && pageIdx >= 0 && pageIdx + 1 < this.pages.length) {
      const nextPage = this.pages[pageIdx + 1];
      nextKind = 'page';
      nextBvid = nextPage.bvid || '';
      nextItem = {
        kind: 'page',
        badge: this.series
          ? `下一集 (${pageIdx + 2}/${this.pages.length})`
          : `下一P (P${pageIdx + 2}/${this.pages.length})`,
        title: nextPage.displayTitle || nextPage.partTitle || this.detail?.title || '',
        subtitle: this.detail?.title || '',
        coverUrl: this.detail?.coverUrl ? this.ctx.image(this.detail.coverUrl) : '',
        durationText: nextPage.durationSeconds ? duration(nextPage.durationSeconds) : '',
        bvid: nextPage.bvid || '',
        cid: Number(nextPage.cid) || 0
      };
    }

    // Priority 2: Next episode inside current UGC collection (合集内连播优先)
    if (!nextItem && this.collectionEpisodes.length > 1 && this.detail && epIdx >= 0 && epIdx + 1 < this.collectionEpisodes.length) {
      const nextEp = this.collectionEpisodes[epIdx + 1];
      const cover = nextEp.coverUrl || this.detail.coverUrl;
      nextKind = 'collection';
      nextBvid = nextEp.bvid || '';
      nextItem = {
        kind: 'collection',
        badge: `合集下一集 (${epIdx + 2}/${this.collectionEpisodes.length})`,
        title: nextEp.displayTitle || nextEp.title || '',
        subtitle: this.collectionTitle || '视频合集',
        coverUrl: cover ? this.ctx.image(cover) : '',
        durationText: nextEp.durationSeconds ? duration(nextEp.durationSeconds) : '',
        bvid: nextEp.bvid || (nextEp.aid ? 'av' + nextEp.aid : ''),
        cid: Number(nextEp.cid) || 0
      };
    }

    // Priority 3: First related video only after multi-P & collection finish
    const collectionFinished = this.collectionEpisodes.length > 1 && epIdx >= 0 && epIdx === this.collectionEpisodes.length - 1;
    if (!nextItem && relatedPool.length > 0) {
      const first = relatedPool[0];
      nextKind = 'related';
      nextBvid = first.bvid || '';
      nextItem = {
        kind: 'related',
        badge: collectionFinished ? '合集已播完 · 相关推荐' : '即将播放 · 相关推荐',
        title: first.title || '',
        subtitle: chips(first.authorName, first.viewCountText ? first.viewCountText + ' 播放' : ''),
        coverUrl: first.coverUrl ? this.ctx.image(first.coverUrl) : '',
        durationText: first.durationText || '',
        bvid: first.bvid || '',
        cid: Number(first.cid) || 0
      };
    }

    // Build end-screen cards: prioritize remaining collection episodes before related recommendations
    const items = [];
    const seen = new Set(curBvidLower ? [curBvidLower] : []);
    let collectionCardCount = 0;

    if (this.collectionEpisodes.length > 1 && this.detail && epIdx >= 0) {
      const startEp = nextKind === 'collection' ? epIdx + 2 : epIdx + 1;
      for (let i = startEp; i < this.collectionEpisodes.length && items.length < 6; i++) {
        const ep = this.collectionEpisodes[i];
        const targetId = ep.bvid || (ep.aid ? 'av' + ep.aid : '');
        if (!targetId) continue;
        seen.add(targetId.toLowerCase());
        const cover = ep.coverUrl || this.detail.coverUrl;
        items.push({
          bvid: targetId,
          cid: Number(ep.cid) || 0,
          badge: `合集 ${i + 1}/${this.collectionEpisodes.length}`,
          title: ep.displayTitle || ep.title || `第 ${i + 1} 集`,
          authorName: this.collectionTitle || '视频合集',
          coverUrl: cover ? this.ctx.image(cover) : '',
          durationText: ep.durationSeconds ? duration(ep.durationSeconds) : '',
          viewCountText: ''
        });
        collectionCardCount++;
      }
    }

    let relatedCardCount = 0;
    const skipNextRelated = nextKind === 'related' && relatedPool.length > 6 && nextBvid;
    for (const v of relatedPool) {
      if (items.length >= 6) break;
      const lower = v.bvid.toLowerCase();
      if (skipNextRelated && lower === nextBvid.toLowerCase()) continue;
      if (seen.has(lower)) continue;
      seen.add(lower);
      items.push({
        bvid: v.bvid,
        cid: Number(v.cid) || 0,
        badge: '',
        title: v.title || '',
        authorName: v.authorName || '',
        coverUrl: v.coverUrl ? this.ctx.image(v.coverUrl) : '',
        durationText: v.durationText || '',
        viewCountText: v.viewCountText || ''
      });
      relatedCardCount++;
    }

    let sectionTitle = collectionFinished ? '合集已播完 · 相关推荐' : '接下来看什么 · 相关推荐';
    if (collectionCardCount > 0 && relatedCardCount === 0) {
      sectionTitle = this.collectionTitle ? `合集后续 · ${this.collectionTitle}` : '合集后续内容';
    } else if (collectionCardCount > 0 && relatedCardCount > 0) {
      sectionTitle = '合集后续 · 相关推荐';
    }

    this.send({ type: 'relatedVideos', sectionTitle, items, nextItem });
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
          settings: this.buildPlayerSettingsPayload(settings)
        }
      });
      this.pushPlaylistNav();
      if (!this.live) this.pushRelatedToPlayer();
    } catch (error) {
      if (request === this.streamId) this.fail(error, () => this.loadStream(startTime));
    }
  }

  async handlePlayerDanmakuSend(msg) {
    const text = (msg.text || '').trim();
    const requestId = msg.requestId || 0;
    if (!text) {
      this.send({ type: 'danmakuSendResult', requestId, ok: false, message: '弹幕内容不能为空' });
      return;
    }
    if (this.live) {
      const ok = await this.sendLiveDanmakuText?.(text);
      this.send({ type: 'danmakuSendResult', requestId, ok: Boolean(ok), message: ok ? '弹幕已发送' : '' });
      return;
    }
    const ok = await this.sendDanmaku(text, Number.isFinite(msg.currentTime) ? msg.currentTime : this.position);
    this.send({ type: 'danmakuSendResult', requestId, ok: Boolean(ok), message: ok ? '弹幕已发送' : '' });
  }

  message(msg) {
    switch (msg.type) {
      case 'timeTick':
        this.position = msg.currentTime;
        break;
      case 'videoDimensions':
        this.updateVideoDimensions(msg.width, msg.height);
        break;
      case 'sendDanmaku':
        this.handlePlayerDanmakuSend(msg);
        break;
      case 'heartbeat':
        if (this.ctx.user()?.isLogin && this.page) {
          api('ReportHeartbeat', { aid: this.aid, cid: this.page.cid, playedSeconds: msg.playedSeconds,
            epId: this.series ? this.page.epId : null, seasonId: this.series ? this.detail.seasonId : null }).catch(() => {});
        }
        break;
      case 'settingsChanged': {
        const map = {
          volume: 'defaultVolume',
          muted: 'defaultMuted',
          playbackRate: 'defaultPlaybackRate',
          danmakuArea: 'danmakuAreaRatio',
          danmakuEnabled: 'danmakuEnabled',
          advancedDanmakuEnabled: 'advancedDanmakuEnabled',
          danmakuScale: 'danmakuScale',
          danmakuSpeed: 'danmakuSpeed',
          danmakuOpacity: 'danmakuOpacity',
          danmakuStroke: 'danmakuStroke',
          subtitleEnabled: 'subtitleEnabled',
          subtitleScale: 'subtitleScale',
          subtitleBgOpacity: 'subtitleBgOpacity',
          loopSingle: 'loopSingle',
          autoPlayNext: 'autoPlayNext'
        };
        const patch = {};
        for (const [key, setting] of Object.entries(map)) {
          if (key in msg && !(this.live && key === 'playbackRate')) patch[setting] = msg[key];
        }
        this.ctx.saveSettings(patch, { syncPlayer: false });
        if ('autoPlayNext' in patch) this.syncAutoPlayControls();
        break;
      }
      case 'streamExpired':
        if (Date.now() - this.refreshedAt < 15000) break;
        this.refreshedAt = Date.now();
        this.loadStream(msg.currentTime);
        break;
      case 'qualityChange':
        this.quality = msg.qualityId;
        if (!this.live) this.ctx.saveSettings({ preferredQuality: this.quality }, { syncPlayer: false });
        this.loadStream(msg.currentTime);
        break;
      case 'reloadLive':
        this.loadStream();
        break;
      case 'toggleSidebar':
        this.toggleSidebar();
        break;
      case 'ended':
        // Player end-screen overlay coordinates auto-play countdown and emits playNext / playVideo.
        break;
      case 'playPrevEpisode':
      case 'playNextEpisode':
        if (!this.live) this.neighbor(msg.type === 'playPrevEpisode' ? -1 : 1)?.play();
        break;
      case 'videoAction':
        if (!['like', 'coin', 'triple', 'favorite', 'share', 'follow'].includes(msg.action)) break;
        if (['share', 'favorite'].includes(msg.action)) {
          if (this.root.classList.contains('floating')) this.ctx.play(this.current());
          if (document.body.matches('.fullscreen')) desk.window('exitFullscreen');
          if (document.body.matches('.mini')) desk.window('restore');
        }
        this.actions?.[msg.action]?.click();
        break;
      case 'playNext':
        this.playNext();
        break;
      case 'playVideo':
        if (msg.bvid) this.ctx.playFromPlayer({ bvid: msg.bvid, cid: Number(msg.cid) ? msg.cid : undefined });
        break;
      case 'selectSubtitle':
        if (msg.url) this.loadSubtitleCues(this.page, msg.trackId, msg.url);
        break;
    }
  }

  createAutoPlayToggle(labelText = '自动连播') {
    const checkbox = el('input', '');
    checkbox.type = 'checkbox';
    checkbox.checked = this.ctx.settings()?.autoPlayNext !== false;
    checkbox.onchange = () => {
      this.ctx.saveSettings({ autoPlayNext: checkbox.checked });
      this.syncAutoPlayControls();
    };
    this.autoPlayInputs.push(checkbox);
    const track = el('span', 'ui-switch-track', el('span', 'ui-switch-thumb'));
    const label = el('label', 'ui-switch watch-autoplay-toggle', checkbox, track, el('span', '', labelText));
    label.title = '播完自动连播：优先分P / 合集内连播，再连播相关推荐';
    return label;
  }

  renderPlaylistModule() {
    const panel = this.modules.playlist;
    panel.replaceChildren();
    this.partButtons = [];
    this.collectionButtons = [];
    this.autoPlayInputs = [];

    if (this.pages.length > 1) {
      const head = el('div', 'watch-section-head',
        el('strong', '', this.series ? `选集 (${this.pages.length})` : `分P (${this.pages.length})`),
        this.createAutoPlayToggle('自动连播'));
      const partList = el('div', 'watch-part-list');
      this.partButtons = this.pages.map(page => {
        const title = page.displayTitle || page.partTitle || this.detail.title;
        const entry = button(el('span', 'watch-ellipsis', title), () => this.select(page), 'watch-part', title);
        if (page.badge) entry.append(el('span', 'watch-badge', page.badge));
        if (page.durationSeconds) entry.append(el('small', '', duration(page.durationSeconds)));
        partList.append(entry);
        return entry;
      });
      panel.append(head, partList);
    }

    if (this.collectionEpisodes.length > 1) {
      const right = el('div', 'watch-collection-right',
        this.pages.length <= 1 ? this.createAutoPlayToggle('自动连播') : null,
        el('span', 'watch-collection-badge', `合集 (${this.collectionEpisodes.length})`));
      const header = el('div', 'watch-collection-card',
        el('div', 'watch-collection-meta',
          el('strong', 'watch-ellipsis', this.collectionTitle || '视频合集'),
          el('small', '', '视频合集 · 点击切换合集内视频')),
        right);
      const colList = el('div', 'watch-collection-list');
      for (let i = 0; i < this.collectionEpisodes.length; i++) {
        const ep = this.collectionEpisodes[i];
        const isCurrent = (ep.bvid && ep.bvid === this.detail.bvid)
          || (ep.aid && String(ep.aid) === String(this.detail.aid));
        const title = ep.displayTitle || ep.title || `第 ${i + 1} 集`;
        const entry = button(
          el('span', 'watch-part-num', String(ep.index || (i + 1)).padStart(2, '0')),
          () => {
            if (i !== this.findCurrentCollectionEpisodeIndex()) {
              this.ctx.play({ bvid: ep.bvid || (ep.aid ? 'av' + ep.aid : undefined), cid: Number(ep.cid) ? ep.cid : undefined });
            }
          },
          'watch-part' + (isCurrent ? ' selected' : ''),
          title);
        entry.append(el('span', 'watch-ellipsis', title));
        if (ep.durationSeconds) entry.append(el('small', '', duration(ep.durationSeconds)));
        colList.append(entry);
        this.collectionButtons.push(entry);
      }
      panel.append(header, colList);
    }
  }

  danmakuRow(seconds, text) {
    const row = button(el('small', '', duration(seconds)), () => this.send({ type: 'seek', seconds }), 'watch-dm', text);
    row.append(el('span', 'watch-ellipsis', text));
    return row;
  }

  renderDanmakuHeader(hintText) {
    const badgeText = this.totalDanmakuCount > 0 ? `已装填 ${this.totalDanmakuCount} 条弹幕` : '暂无弹幕';
    this.dmBadge = el('span', 'watch-dm-badge', badgeText);
    this.dmHint = el('small', '', hintText);
    return el('div', 'watch-dm-header', this.dmBadge, this.dmHint);
  }

  async loadDanmaku(page) {
    const panel = this.modules.danmaku;
    this.totalDanmakuCount = 0;
    const head = this.renderDanmakuHeader('正在加载弹幕…');
    panel.replaceChildren(head);
    this.refreshTabLabels();
    try {
      const rows = await api('GetDanmaku', { aid: this.aid, cid: page.cid, durationSeconds: page.durationSeconds || this.detail.durationSeconds });
      await this.playerReady;
      if (page !== this.page || this.disposed) return;
      const items = rows.map(d => ({
        t: d.timeSeconds, m: d.mode, s: d.fontSize, c: d.hexColor, p: d.pool || 0,
        text: d.content, display: d.displayContent || d.content
      }));
      this.totalDanmakuCount = items.length;
      this.send({ type: 'danmaku', items });
      this.dmBadge.textContent = items.length ? `已装填 ${items.length} 条弹幕` : '暂无弹幕';
      this.dmHint.textContent = items.length ? '点击任意弹幕可跳转到对应时间点' : '暂无弹幕';
      for (const d of items.slice(0, 600)) panel.append(this.danmakuRow(d.t, d.display));
      this.refreshTabLabels();
    } catch (error) {
      this.dmHint.replaceChildren(error.message, button('重试', () => this.loadDanmaku(page)));
    }
  }

  async loadSubtitles(page) {
    try {
      const tracks = await api('GetPlayerSubtitles', { aid: this.aid, bvid: this.bvid, cid: page.cid });
      await this.playerReady;
      if (page !== this.page || this.disposed) return;
      this.send({
        type: 'subtitles',
        tracks: Array.isArray(tracks) ? tracks.map(t => ({
          id: t.id ? String(t.id) : (t.lan || ''),
          lan: t.lan || '',
          lanDoc: t.lanDoc || t.lan || '字幕',
          subtitleUrl: t.subtitleUrl || '',
          isAi: Boolean(t.isAi)
        })) : [],
        isLoggedIn: Boolean(this.ctx.user()?.isLogin)
      });
    } catch {
      // Non-fatal
    }
  }

  async loadSubtitleCues(page, trackId, url) {
    try {
      const cues = await api('GetSubtitleCues', { url });
      if (page !== this.page || this.disposed) return;
      this.send({ type: 'subtitleCues', trackId, cues: Array.isArray(cues) ? cues : [] });
    } catch {
      // Non-fatal
    }
  }

  async sendDanmaku(message, progressSec = this.position) {
    const { aid, page } = this;
    const result = await change(this.ctx, 'SendDanmaku', {
      aid, cid: page.cid, message, progressMs: Math.round(Math.max(0, progressSec || 0) * 1000)
    });
    if (!result || page !== this.page) return false;
    this.send({ type: 'appendLocalDanmaku', text: message, color: '#FFFFFF' });
    this.totalDanmakuCount++;
    if (this.dmBadge) this.dmBadge.textContent = `已装填 ${this.totalDanmakuCount} 条弹幕`;
    if (this.dmHint) this.dmHint.textContent = '点击任意弹幕可跳转到对应时间点';
    const header = this.modules.danmaku.firstElementChild;
    const row = this.danmakuRow(progressSec || 0, message);
    if (header) header.after(row);
    else this.modules.danmaku.prepend(row);
    this.refreshTabLabels();
    return true;
  }

  async loadRelated() {
    const panel = this.modules.related;
    panel.textContent = '正在加载…';
    const bvid = this.bvid;
    try {
      const videos = bvid ? await api('GetRelatedVideos', { bvid }) : [];
      if (bvid !== this.bvid || this.disposed) return;
      this.relatedVideos = (videos || []).slice(0, 20);
      this.pushRelatedToPlayer();
      if (!this.relatedVideos.length) {
        panel.textContent = '暂无相关推荐';
        return;
      }
      const grid = el('div', 'watch-related-grid');
      for (const video of this.relatedVideos) {
        const img = el('img', '');
        img.alt = '';
        img.loading = 'lazy';
        if (video.coverUrl) img.src = this.ctx.image(video.coverUrl);
        const thumb = el('span', 'watch-thumb', img, el('small', '', video.durationText));
        const entry = button(thumb, () => this.ctx.play(video), 'watch-related-entry', video.title);
        entry.append(el('span', '', el('strong', '', video.title),
          el('small', 'watch-ellipsis', chips(video.authorName, video.viewCountText + ' 播放'))));
        grid.append(entry);
      }
      panel.replaceChildren(grid);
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
      this.reconnectChat();
    }
    if (!this.live) await this.loadRelations();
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

  closeOpenDrawer() {
    if (this.picker?.hidden !== false && this.shareDrawer?.hidden !== false) return false;
    this.closeDrawers();
    return true;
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

  getCanonicalUrl() {
    const d = this.detail;
    if (this.live) return 'https://live.bilibili.com/' + d.roomId;
    if (this.series) return 'https://www.bilibili.com/bangumi/play/ep' + this.page.epId;
    const base = 'https://www.bilibili.com/video/' + d.bvid;
    return this.pages.length > 1 && this.page?.page > 1 ? `${base}?p=${this.page.page}` : base;
  }

  renderInfo() {
    const { ctx, detail: d } = this;
    const url = this.getCanonicalUrl();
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
    // Compact Row 1: Title (left) + UP Avatar & Follow (right)
    const headerRow1 = el('div', 'watch-header-row1',
      titleRow,
      el('div', 'watch-channel-left', ownerBtn, follow));

    const sidebar = action('sidebar', this.live ? '聊天室' : '侧栏',
      () => this.toggleSidebar(), this.live ? '折叠 / 展开聊天室 (T)' : '折叠 / 展开右侧栏 (T)');
    const tools = el('div', 'watch-channel-tools', sidebar);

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
        const timed = sec > 0 ? `${url}${url.includes('?') ? '&' : '?'}t=${sec}` : url;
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
      const headerRow2 = el('div', 'watch-header-row2', engage, tools);

      const liveDescCard = el('div', 'watch-desc-card expanded',
        el('div', 'watch-desc-head', this.summary),
        d.description ? el('p', 'watch-desc-body', d.description) : null);
      this.descSlot.hidden = false;
      this.descSlot.replaceChildren(liveDescCard);
      this.info.replaceChildren(headerRow1, headerRow2, shareDrawer);
    } else {
      this.picker = el('div', 'watch-picker');
      this.picker.hidden = true;

      const engage = el('div', 'watch-engage',
        action('like', '点赞', () => this.act('like')),
        action('coin', '投币', () => this.act('coin'), '投 2 枚硬币并点赞'),
        action('favorite', '收藏', () => this.favorite(), '选择收藏夹'),
        action('triple', '一键三连', () => this.act('triple'), '一键点赞 + 投币 + 收藏'),
        shareBtn,
        action('later', '稍后再看', () => this.act('later'), '加入稍后再看'));
      const headerRow2 = el('div', 'watch-header-row2', engage, tools);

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
      this.modules.description.replaceChildren(descCard);

      this.info.replaceChildren(headerRow1, headerRow2, this.picker, shareDrawer);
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

    const sendLiveText = async message => {
      if (!await change(ctx, 'SendLiveDanmaku', { realRoomId, message }, true)) return false;
      this.recentSelfChat.push({ text: message, at: Date.now() });
      appendBubble({
        userName: ctx.user()?.userName || '我',
        content: message,
        isSelf: true
      });
      this.send({ type: 'pushLiveDanmaku', text: message, color: '#FFFFFF', isSelf: true });
      return true;
    };
    this.sendLiveDanmakuText = sendLiveText;

    const compose = form('发一条直播弹幕（回车发送）…', '发送', sendLiveText);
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
    const { node: composer, input } = form('发一条友善的评论…', root ? '回复' : '发布', post);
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

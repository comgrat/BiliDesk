(function () {
  "use strict";

  const stage = document.getElementById("stage");
  const video = document.getElementById("video");
  const canvas = document.getElementById("danmakuCanvas");
  const ctx = canvas.getContext("2d");

  const loadingOverlay = document.getElementById("loadingOverlay");
  const loadingText = document.getElementById("loadingText");
  const osdToast = document.getElementById("osdToast");
  const endOverlay = document.getElementById("endOverlay");
  const endStatusText = document.getElementById("endStatusText");
  const btnEndReplay = document.getElementById("btnEndReplay");
  const endAutoPlayToggle = document.getElementById("endAutoPlayToggle");
  const btnEndClose = document.getElementById("btnEndClose");
  const endNextCard = document.getElementById("endNextCard");
  const endNextCover = document.getElementById("endNextCover");
  const endNextDuration = document.getElementById("endNextDuration");
  const endNextBadge = document.getElementById("endNextBadge");
  const endCountdownLabel = document.getElementById("endCountdownLabel");
  const endNextTitle = document.getElementById("endNextTitle");
  const endNextSub = document.getElementById("endNextSub");
  const endCountdownTrack = document.getElementById("endCountdownTrack");
  const endCountdownFill = document.getElementById("endCountdownFill");
  const btnEndPlayNow = document.getElementById("btnEndPlayNow");
  const btnEndCancelAuto = document.getElementById("btnEndCancelAuto");
  const endRelatedSection = document.getElementById("endRelatedSection");
  const endSectionTitle = document.getElementById("endSectionTitle");
  const endRelatedGrid = document.getElementById("endRelatedGrid");
  const audioOnlyOverlay = document.getElementById("audioOnlyOverlay");
  const audioCover = document.getElementById("audioCover");
  const audioTitle = document.getElementById("audioTitle");
  const videoTitle = document.getElementById("videoTitle");

  const btnPlay = document.getElementById("btnPlay");
  const iconPlay = document.getElementById("iconPlay");
  const iconPause = document.getElementById("iconPause");
  const btnMute = document.getElementById("btnMute");
  const iconVol = document.getElementById("iconVol");
  const iconMute = document.getElementById("iconMute");
  const volumeSlider = document.getElementById("volumeSlider");
  const timeCurrent = document.getElementById("timeCurrent");
  const timeTotal = document.getElementById("timeTotal");

  const progressWrap = document.getElementById("progressWrap");
  const bufferedBar = document.getElementById("bufferedBar");
  const playedBar = document.getElementById("playedBar");
  const scrubber = document.getElementById("scrubber");
  const hoverTip = document.getElementById("hoverTip");

  const btnDanmaku = document.getElementById("btnDanmaku");
  const dmComposerWrap = document.getElementById("dmComposerWrap");
  const btnDmComposeToggle = document.getElementById("btnDmComposeToggle");
  const dmComposeForm = document.getElementById("dmComposeForm");
  const dmComposeInput = document.getElementById("dmComposeInput");
  const btnDmSend = document.getElementById("btnDmSend");
  const danmakuPopover = document.getElementById("danmakuPopover");
  const dmEnabled = document.getElementById("dmEnabled");
  const dmAdvancedEnabled = document.getElementById("dmAdvancedEnabled");
  const dmOpacity = document.getElementById("dmOpacity");
  const dmOpacityVal = document.getElementById("dmOpacityVal");
  const dmScale = document.getElementById("dmScale");
  const dmScaleVal = document.getElementById("dmScaleVal");
  const dmSpeed = document.getElementById("dmSpeed");
  const dmSpeedVal = document.getElementById("dmSpeedVal");
  const dmStroke = document.getElementById("dmStroke");
  const dmArea = document.getElementById("dmArea");
  const btnToggleStats = document.getElementById("btnToggleStats");

  const subtitleLayer = document.getElementById("subtitleLayer");
  const subtitleTop = document.getElementById("subtitleTop");
  const subtitleBottom = document.getElementById("subtitleBottom");
  const btnSubtitle = document.getElementById("btnSubtitle");
  const subtitlePopover = document.getElementById("subtitlePopover");
  const subTrackCount = document.getElementById("subTrackCount");
  const subtitleTrackList = document.getElementById("subtitleTrackList");
  const subtitleEmptyHint = document.getElementById("subtitleEmptyHint");
  const subScale = document.getElementById("subScale");
  const subScaleVal = document.getElementById("subScaleVal");
  const subBgOpacity = document.getElementById("subBgOpacity");
  const subBgVal = document.getElementById("subBgVal");

  const statsPanel = document.getElementById("statsPanel");
  const statsList = document.getElementById("statsList");
  const btnCloseStats = document.getElementById("btnCloseStats");

  const btnAudioOnly = document.getElementById("btnAudioOnly");
  const btnLoop = document.getElementById("btnLoop");
  const btnAutoPlay = document.getElementById("btnAutoPlay");
  const btnSpeed = document.getElementById("btnSpeed");
  const speedMenu = document.getElementById("speedMenu");
  const btnQuality = document.getElementById("btnQuality");
  const qualityMenu = document.getElementById("qualityMenu");
  const topBar = document.getElementById("topBar");
  const controls = document.getElementById("controls");
  const btnMini = document.getElementById("btnMini");
  const btnExitFullscreenTop = document.getElementById("btnExitFullscreenTop");
  const btnReloadLive = document.getElementById("btnReloadLive");
  const btnTheater = document.getElementById("btnTheater");
  const btnFullscreen = document.getElementById("btnFullscreen");
  const iconFsEnter = document.getElementById("iconFsEnter");
  const iconFsExit = document.getElementById("iconFsExit");

  const btnPrevEp = document.getElementById("btnPrevEp");
  const btnNextEp = document.getElementById("btnNextEp");
  const shortcutHelp = document.getElementById("shortcutHelp");
  const boostOsd = document.getElementById("boostOsd");
  let playlistNav = {};
  let hudTimer = null;
  let pointerOutside = false;
  let boostHold = null;
  let likeHold = null;
  let osdTimer = null;
  let isDraggingSeek = false;
  let isAdjustingVolume = false;
  let isHoveringHud = false;
  let isTypingDanmaku = false;
  let isSendingDanmaku = false;
  let dmSendReqSeq = 0;
  let dmSendResetTimer = null;
  let isFullscreenMode = false;
  let audioOnlyMode = false;
  let isLiveMode = false;
  let autoPlayNext = true;
  let loopSingle = false;
  let autoPlayCountdownSeconds = 5;
  let lastNonZeroVolume = 0.85;
  let relatedItems = [];
  let nextUpItem = null;
  let endSectionHeading = "接下来看什么 · 相关推荐";
  let endOverlayVisible = false;
  let endCountdownCancelledByUser = false;
  let endCountdownTimer = null;
  let endCountdownDeadlineMs = 0;
  let endCountdownTotalMs = 0;
  let pendingSettingsPatch = null;
  let settingsPersistTimer = null;
  let activeDashController = null;
  let activeLiveController = null;
  let loadGeneration = 0;
  let lastHeartbeatSent = -1;
  let lastTimeTickSent = -1;
  let lastReportedVideoW = 0;
  let lastReportedVideoH = 0;
  let activeStreamMeta = null;

  function postToHost(type, payload = {}) {
    if (window.chrome && window.chrome.webview) {
      window.chrome.webview.postMessage({ type, ...payload });
    } else if (window.parent !== window) {
      window.parent.postMessage({ type, ...payload }, location.origin);
    }
  }

  function formatTime(sec) {
    if (!Number.isFinite(sec) || sec < 0) return "00:00";
    sec = Math.floor(sec);
    const h = Math.floor(sec / 3600);
    const m = Math.floor((sec % 3600) / 60);
    const s = sec % 60;
    const mm = String(m).padStart(2, "0");
    const ss = String(s).padStart(2, "0");
    return h > 0 ? `${h}:${mm}:${ss}` : `${mm}:${ss}`;
  }

  function showLoading(show, text = "正在加载视频流...") {
    loadingText.textContent = text;
    loadingOverlay.classList.toggle("hidden", !show);
  }

  function showOsd(text) {
    osdToast.textContent = text;
    osdToast.classList.remove("hidden");
    clearTimeout(osdTimer);
    osdTimer = setTimeout(() => osdToast.classList.add("hidden"), 900);
  }

  function scheduleHudHide() {
    clearTimeout(hudTimer);
    if (video.paused || endOverlayVisible) return;
    hudTimer = setTimeout(() => {
      if (video.paused || isAnyMenuOpen() || isHoveringHud || isDraggingSeek ||
          isAdjustingVolume || endOverlayVisible) return;
      stage.classList.remove("show-hud");
      stage.classList.toggle("hide-cursor", !pointerOutside);
    }, pointerOutside ? 120 : 1600);
  }

  function wakeHud() {
    stage.classList.add("show-hud");
    stage.classList.remove("hide-cursor");
    scheduleHudHide();
  }

  function leaveStage() {
    pointerOutside = true;
    isHoveringHud = false;
    stage.classList.remove("hide-cursor");
    scheduleHudHide();
  }

  function isAnyMenuOpen() {
    return (
      shortcutHelp.open ||
      !danmakuPopover.classList.contains("hidden") ||
      (subtitlePopover && !subtitlePopover.classList.contains("hidden")) ||
      !speedMenu.classList.contains("hidden") ||
      !qualityMenu.classList.contains("hidden") ||
      isTypingDanmaku ||
      stage.classList.contains("dm-pop-open")
    );
  }

  function closeAllMenus() {
    danmakuPopover.classList.add("hidden");
    if (subtitlePopover) subtitlePopover.classList.add("hidden");
    speedMenu.classList.add("hidden");
    qualityMenu.classList.add("hidden");
    stage.classList.remove("dm-pop-open");
    scheduleHudHide();
  }

  function syncResponsiveControls() {
    const w = stage.clientWidth;
    if (w <= 0) return;
    const episodes = !btnPrevEp.classList.contains("hidden");
    const subReserve = isLiveMode ? 0 : 94;
    // Reserve space for hour-long timestamps, subtitle + loop buttons, a 1.25x speed label and
    // different system fonts on the two desktop hosts.
    const isCompact = w < (episodes ? 914 : 834) + subReserve;
    const isUltraCompact = w < (episodes ? 716 : 650) + subReserve;
    const isNarrowFullscreen = isFullscreenMode && w < (episodes ? 1110 : 1040);
    stage.classList.toggle("compact-controls", isCompact);
    stage.classList.toggle("ultra-compact-controls", isUltraCompact);
    stage.classList.toggle("narrow-fullscreen", isNarrowFullscreen);
    if (!isCompact) {
      stage.classList.remove("dm-pop-open");
    }
    if (subtitleLayer) {
      const basePx = clamp(Math.round(w * 0.023), 14, 30);
      subtitleLayer.style.setProperty("--sub-base-size", `${basePx}px`);
    }
  }

  function reportVideoDimensions() {
    const vw = video.videoWidth || 0;
    const vh = video.videoHeight || 0;
    if (vw > 0 && vh > 0 && (vw !== lastReportedVideoW || vh !== lastReportedVideoH)) {
      lastReportedVideoW = vw;
      lastReportedVideoH = vh;
      postToHost("videoDimensions", { width: vw, height: vh });
    }
  }

  // =========================================================================
  // 1. Pure Native MSE + ISO BMFF sidx DASH Controller (Zero External CDN)
  // =========================================================================

  function parseRangePair(rangeStr) {
    if (!rangeStr || !rangeStr.includes("-")) return null;
    const [a, b] = rangeStr.split("-").map((x) => parseInt(x.trim(), 10));
    if (!Number.isFinite(a) || !Number.isFinite(b) || b < a) return null;
    return [a, b];
  }

  function parseSidxBox(arrayBuffer, indexRangeEnd) {
    const view = new DataView(arrayBuffer);
    const len = view.byteLength;
    let offset = 0;

    while (offset + 8 <= len) {
      const boxSize = view.getUint32(offset);
      const boxType =
        String.fromCharCode(view.getUint8(offset + 4)) +
        String.fromCharCode(view.getUint8(offset + 5)) +
        String.fromCharCode(view.getUint8(offset + 6)) +
        String.fromCharCode(view.getUint8(offset + 7));

      if (boxType === "sidx") {
        const version = view.getUint8(offset + 8);
        const timescale = view.getUint32(offset + 16);
        let pos = offset + 20;
        let earliestPts = 0;
        let firstOffset = 0;

        if (version === 0) {
          earliestPts = view.getUint32(pos);
          firstOffset = view.getUint32(pos + 4);
          pos += 8;
        } else {
          earliestPts = Number(view.getBigUint64(pos));
          firstOffset = Number(view.getBigUint64(pos + 8));
          pos += 16;
        }

        pos += 2; // reserved
        const refCount = view.getUint16(pos);
        pos += 2;

        const segments = [];
        let curByte = indexRangeEnd + 1 + firstOffset;
        let curTicks = earliestPts;

        for (let i = 0; i < refCount && pos + 12 <= len; i++) {
          const word0 = view.getUint32(pos);
          const subDur = view.getUint32(pos + 4);
          pos += 12;

          const size = word0 & 0x7fffffff;
          const startSec = curTicks / timescale;
          const durSec = subDur / timescale;

          segments.push({
            index: i,
            start: startSec,
            end: startSec + durSec,
            duration: durSec,
            byteStart: curByte,
            byteEnd: curByte + size - 1
          });

          curByte += size;
          curTicks += subDur;
        }
        return segments;
      }

      if (boxSize < 8) break;
      offset += boxSize;
    }

    return null;
  }

  async function fetchWithTimeout(url, options, timeoutMs, outerSignal) {
    const localCtrl = new AbortController();
    let timedOut = false;
    const onOuterAbort = () => localCtrl.abort();
    if (outerSignal) {
      if (outerSignal.aborted) {
        const err = new DOMException("Aborted", "AbortError");
        throw err;
      }
      outerSignal.addEventListener("abort", onOuterAbort, { once: true });
    }
    const timer = setTimeout(() => {
      timedOut = true;
      localCtrl.abort();
    }, timeoutMs);

    try {
      const resp = await fetch(url, { ...options, signal: localCtrl.signal });
      return {
        resp,
        finish: () => {
          clearTimeout(timer);
          if (outerSignal) outerSignal.removeEventListener("abort", onOuterAbort);
        },
        isTimedOut: () => timedOut
      };
    } catch (err) {
      clearTimeout(timer);
      if (outerSignal) outerSignal.removeEventListener("abort", onOuterAbort);
      if (timedOut) throw new Error("请求超时");
      throw err;
    }
  }

  async function fetchRangeWithFallback(urls, startUrlIndex, byteStart, byteEnd, signal) {
    if (!urls.length) throw new Error("No media URLs available");
    const expectedBytes = byteEnd - byteStart + 1;
    const timeoutMs = Math.min(28000, Math.max(12000, Math.ceil(expectedBytes / 100000) * 1000));
    let lastErr = null;
    let expiredCount = 0;

    for (let offset = 0; offset < urls.length; offset++) {
      const idx = (startUrlIndex + offset) % urls.length;
      const url = urls[idx];
      let handle = null;
      try {
        handle = await fetchWithTimeout(
          url,
          { headers: { Range: `bytes=${byteStart}-${byteEnd}` } },
          timeoutMs,
          signal
        );
        const { resp } = handle;
        if (resp.status === 403 || resp.status === 410) {
          expiredCount++;
          lastErr = new Error(`HTTP ${resp.status}`);
          handle.finish();
          continue;
        }
        if (resp.ok || resp.status === 206) {
          const buf = await resp.arrayBuffer();
          handle.finish();
          if (buf.byteLength === 0 || (resp.status === 206 && buf.byteLength < expectedBytes)) {
            lastErr = new Error(`Truncated segment (${buf.byteLength}/${expectedBytes})`);
            continue;
          }
          return { buffer: buf, usedIndex: idx };
        }
        lastErr = new Error(`HTTP ${resp.status}`);
        handle.finish();
      } catch (err) {
        if (handle) {
          const wasTimeout = handle.isTimedOut();
          handle.finish();
          if (wasTimeout) {
            lastErr = new Error("分片传输超时");
            continue;
          }
        }
        if (signal && signal.aborted) throw err;
        lastErr = err;
      }
    }

    const finalErr = lastErr || new Error("Failed to fetch media segment");
    if (expiredCount === urls.length) {
      finalErr.isStreamExpired = true;
    }
    throw finalErr;
  }

  class DashTrack {
    constructor(mediaSource, streamInfo, defaultMime, videoEl, onEnded, onStreamExpired) {
      this.mediaSource = mediaSource;
      this.stream = streamInfo;
      this.videoEl = videoEl;
      this.onEnded = onEnded;
      this.onStreamExpired = onStreamExpired;
      this.urls = [streamInfo.proxyUrl, ...(streamInfo.backupProxyUrls || [])].filter(Boolean);
      this.preferredUrlIndex = 0;
      const mime = streamInfo.mimeType || defaultMime;
      this.mimeCodec = streamInfo.codecs ? `${mime}; codecs="${streamInfo.codecs}"` : mime;

      this.sb = null;
      this.initBuf = null;
      this.segments = [];
      this.recentAppends = new Map();
      this.pumpToken = 0;
      this.activeToken = 0;
      this.activeStartedAt = 0;
      this.consecutiveErrors = 0;
      this.isFinished = false;
      this.aborted = false;
      this.fetchAbort = new AbortController();
      this.opQueue = Promise.resolve();
      this.pumpTimer = null;
    }

    isMediaSourceUsable() {
      return Boolean(this.mediaSource && this.mediaSource.readyState !== "closed");
    }

    attachSourceBuffer() {
      if (this.aborted || this.mediaSource.readyState !== "open") {
        throw new Error("MediaSource is not open");
      }
      this.sb = this.mediaSource.addSourceBuffer(this.mimeCodec);
    }

    async loadInitAndIndex() {
      const initPair = parseRangePair(this.stream.initRange);
      const indexPair = parseRangePair(this.stream.indexRange);
      if (!initPair || !indexPair) {
        throw new Error("Missing SegmentBase range");
      }

      const [initRes, indexRes] = await Promise.all([
        fetchRangeWithFallback(this.urls, this.preferredUrlIndex, initPair[0], initPair[1], this.fetchAbort.signal),
        fetchRangeWithFallback(this.urls, this.preferredUrlIndex, indexPair[0], indexPair[1], this.fetchAbort.signal)
      ]);

      if (this.aborted) return;
      this.preferredUrlIndex = indexRes.usedIndex;
      this.initBuf = initRes.buffer;

      const parsed = parseSidxBox(indexRes.buffer, indexPair[1]);
      if (!parsed || parsed.length === 0) {
        throw new Error("Unable to parse sidx box");
      }
      this.segments = parsed;

      if (!this.isMediaSourceUsable() || !this.sb) return;
      await this.enqueueOp(() => this.sb.appendBuffer(this.initBuf));
    }

    enqueueOp(fn) {
      const run = () => {
        if (this.aborted || !this.sb || !this.isMediaSourceUsable()) {
          return Promise.resolve();
        }
        return new Promise((resolve, reject) => {
          const execute = () => {
            if (this.aborted || !this.sb || !this.isMediaSourceUsable()) {
              resolve();
              return;
            }
            const onEnd = () => {
              cleanup();
              resolve();
            };
            const onErr = (ev) => {
              cleanup();
              reject(ev?.error || new Error("SourceBuffer error"));
            };
            const cleanup = () => {
              this.sb.removeEventListener("updateend", onEnd);
              this.sb.removeEventListener("error", onErr);
              this.sb.removeEventListener("abort", onEnd);
            };
            this.sb.addEventListener("updateend", onEnd);
            this.sb.addEventListener("error", onErr);
            this.sb.addEventListener("abort", onEnd);
            try {
              fn();
            } catch (err) {
              cleanup();
              reject(err);
            }
          };

          if (this.sb.updating) {
            this.sb.addEventListener("updateend", execute, { once: true });
          } else {
            execute();
          }
        });
      };

      const next = this.opQueue.then(run, run);
      this.opQueue = next.catch(() => {});
      return next;
    }

    isTimeBuffered(timeSec, tolerance = 0.15) {
      if (!this.sb || this.aborted) return false;
      try {
        const b = this.sb.buffered;
        for (let i = 0; i < b.length; i++) {
          if (b.start(i) - tolerance <= timeSec && b.end(i) + tolerance >= timeSec) {
            return true;
          }
        }
      } catch {}
      return false;
    }

    isSegmentBuffered(seg) {
      if (!this.sb || this.aborted) return false;
      let b;
      try {
        b = this.sb.buffered;
      } catch {
        return false;
      }
      const margin = Math.min(0.3, seg.duration * 0.22);
      const checkStart = seg.start + margin;
      const checkEnd = Math.max(checkStart, seg.end - margin);
      let partialOverlap = false;

      for (let i = 0; i < b.length; i++) {
        const bs = b.start(i);
        const be = b.end(i);
        if (bs <= checkStart && be >= checkEnd) {
          return true;
        }
        if (be > seg.start - 0.5 && bs < seg.end + 0.5) {
          partialOverlap = true;
        }
      }

      // Guard against rare muxers whose sidx timestamps drift >0.3s from decoded moof tfdt
      const rec = this.recentAppends.get(seg.index);
      if (rec && rec.count >= 2 && performance.now() - rec.timeMs < 15000 && partialOverlap) {
        return true;
      }
      return false;
    }

    findSegmentAt(timeSec) {
      let lo = 0;
      let hi = this.segments.length - 1;
      let ans = 0;
      while (lo <= hi) {
        const mid = (lo + hi) >> 1;
        if (this.segments[mid].start <= timeSec) {
          ans = mid;
          lo = mid + 1;
        } else {
          hi = mid - 1;
        }
      }
      return ans;
    }

    findNextMissingSegment(cur, aheadLimit) {
      if (!this.segments.length) return -1;
      const startIdx = this.findSegmentAt(cur);

      // If cur falls just inside startIdx and decoded frames start slightly later (ctts/B-frame offset),
      // fetch startIdx - 1 when startIdx is already buffered but cur itself isn't covered yet.
      if (
        startIdx > 0 &&
        cur - this.segments[startIdx].start < 0.45 &&
        !this.isTimeBuffered(cur, 0.05) &&
        this.isSegmentBuffered(this.segments[startIdx]) &&
        !this.isSegmentBuffered(this.segments[startIdx - 1])
      ) {
        return startIdx - 1;
      }

      for (let i = startIdx; i < this.segments.length; i++) {
        const seg = this.segments[i];
        if (seg.start > aheadLimit) return -1;
        if (!this.isSegmentBuffered(seg)) return i;
      }
      return this.segments.length;
    }

    async evictBuffer(cur, aheadTarget, level = 0) {
      if (!this.sb || this.aborted || !this.isMediaSourceUsable()) return;
      let b;
      try {
        b = this.sb.buffered;
      } catch {
        return;
      }
      if (b.length === 0) return;

      const behindKeep = level === 0 ? 45 : level === 1 ? 8 : 2;
      const behindTrigger = level === 0 ? 70 : level === 1 ? 14 : 4;
      const firstStart = b.start(0);
      if (cur - firstStart > behindTrigger && cur - behindKeep > firstStart + 1) {
        try {
          await this.enqueueOp(() => this.sb.remove(firstStart, cur - behindKeep));
        } catch {}
      }

      try {
        b = this.sb.buffered;
      } catch {
        return;
      }
      if (b.length === 0) return;

      const lastEnd = b.end(b.length - 1);
      const aheadKeep = level === 0 ? aheadTarget + 60 : level === 1 ? 30 : 12;
      const aheadTrigger = level === 0 ? aheadTarget + 95 : level === 1 ? 45 : 18;
      if (lastEnd > cur + aheadTrigger) {
        try {
          await this.enqueueOp(() => this.sb.remove(cur + aheadKeep, lastEnd + 1));
        } catch {}
      }
    }

    async appendWithQuotaRecovery(chunk, cur, aheadTarget) {
      try {
        await this.enqueueOp(() => this.sb.appendBuffer(chunk));
        return;
      } catch (err) {
        if (!err || err.name !== "QuotaExceededError") throw err;
      }

      // QuotaExceededError recovery pass 1
      await this.evictBuffer(cur, aheadTarget, 1);
      if (this.aborted) return;
      try {
        await this.enqueueOp(() => this.sb.appendBuffer(chunk));
        return;
      } catch (err) {
        if (!err || err.name !== "QuotaExceededError") throw err;
      }

      // QuotaExceededError recovery pass 2 (tight eviction for 4K / high-bitrate streams)
      await this.evictBuffer(cur, aheadTarget, 2);
      if (this.aborted) return;
      await this.enqueueOp(() => this.sb.appendBuffer(chunk));
    }

    onSeek(targetTime) {
      if (this.aborted || !this.segments.length) return;
      clearTimeout(this.pumpTimer);
      this.pumpToken++;
      this.activeToken = 0;
      this.fetchAbort.abort();
      this.fetchAbort = new AbortController();
      this.isFinished = false;
      this.consecutiveErrors = 0;
      this.recentAppends.clear();
      this.pump();
    }

    recoverAt(targetTime) {
      if (this.aborted || !this.segments.length) return;
      const idx = this.findSegmentAt(targetTime);
      this.recentAppends.delete(idx);
      if (idx > 0) this.recentAppends.delete(idx - 1);
      this.isFinished = false;

      if (this.activeToken !== 0 && performance.now() - this.activeStartedAt > 10000) {
        this.forceRetryAt(targetTime);
        return;
      }
      this.pump();
    }

    forceRetryAt(targetTime) {
      if (this.aborted || !this.segments.length) return;
      if (this.urls.length > 1) {
        this.preferredUrlIndex = (this.preferredUrlIndex + 1) % this.urls.length;
      }
      this.onSeek(targetTime);
    }

    schedulePump(delayMs) {
      clearTimeout(this.pumpTimer);
      if (this.aborted) return;
      this.pumpTimer = setTimeout(() => this.pump(), delayMs);
    }

    async pump() {
      if (this.aborted || this.activeToken !== 0 || !this.sb || !this.segments.length) return;
      if (!this.isMediaSourceUsable()) return;

      const cur = this.videoEl.currentTime || 0;
      const rate = Math.max(1, this.videoEl.playbackRate || 1);
      const aheadTarget = Math.max(30, 24 * rate);
      const aheadLimit = cur + aheadTarget;

      const targetIdx = this.findNextMissingSegment(cur, aheadLimit);
      if (targetIdx === this.segments.length) {
        if (!this.isFinished) {
          this.isFinished = true;
          this.onEnded();
        }
        return;
      }

      this.isFinished = false;
      if (targetIdx < 0) {
        // Buffer ahead target already satisfied; still keep stale history trimmed
        await this.evictBuffer(cur, aheadTarget, 0);
        return;
      }

      const myToken = ++this.pumpToken;
      this.activeToken = myToken;
      this.activeStartedAt = performance.now();
      const signal = this.fetchAbort.signal;
      const seg = this.segments[targetIdx];
      let hadError = false;

      try {
        await this.evictBuffer(cur, aheadTarget, 0);
        if (this.aborted || signal.aborted || this.activeToken !== myToken) return;

        const res = await fetchRangeWithFallback(
          this.urls,
          this.preferredUrlIndex,
          seg.byteStart,
          seg.byteEnd,
          signal
        );
        if (this.aborted || signal.aborted || this.activeToken !== myToken) return;

        this.preferredUrlIndex = res.usedIndex;
        await this.appendWithQuotaRecovery(res.buffer, this.videoEl.currentTime || 0, aheadTarget);
        if (this.aborted || signal.aborted || this.activeToken !== myToken) return;

        const prev = this.recentAppends.get(targetIdx);
        this.recentAppends.set(targetIdx, {
          count: (prev ? prev.count : 0) + 1,
          timeMs: performance.now()
        });
        this.consecutiveErrors = 0;
      } catch (err) {
        if (!signal.aborted && !this.aborted) {
          hadError = true;
          this.consecutiveErrors++;
          console.warn("Segment load error:", err);
          if (err && err.isStreamExpired && typeof this.onStreamExpired === "function") {
            this.onStreamExpired();
          } else if (this.urls.length > 1) {
            this.preferredUrlIndex = (this.preferredUrlIndex + 1) % this.urls.length;
          }
        }
      } finally {
        if (this.activeToken === myToken) {
          this.activeToken = 0;
        }
      }

      if (!this.aborted && !signal.aborted) {
        const retryDelay = hadError ? Math.min(3000, 450 * this.consecutiveErrors) : 15;
        this.schedulePump(retryDelay);
      }
    }

    destroy() {
      this.aborted = true;
      clearTimeout(this.pumpTimer);
      this.pumpToken++;
      this.activeToken = 0;
      this.fetchAbort.abort();
    }
  }

  class DashPlaybackSession {
    constructor(payload) {
      this.payload = payload;
      this.mediaSource = null;
      this.objectUrl = null;
      this.tracks = [];
      this.timer = null;
      this.destroyed = false;
      this.lastObservedTime = -1;
      this.stalledSinceMs = 0;
      this.lastNudgeMs = 0;
      this.expiredNotified = false;
    }

    async start() {
      let vStream = this.pickSupportedStream(this.payload.videoStreams, "video/mp4");
      if (!vStream && Array.isArray(this.payload.fallbackVideoStreams)) {
        vStream = this.pickSupportedStream(this.payload.fallbackVideoStreams, "video/mp4");
      }
      const aStream = this.pickSupportedStream(this.payload.audioStreams, "audio/mp4");

      if (!vStream || !window.MediaSource) {
        if (this.payload.fallbackMp4Url) {
          video.src = this.payload.fallbackMp4Url;
          this.applyStartTimeAndPlay();
          return;
        }
        throw new Error("当前视频没有可兼容的播放流");
      }

      this.mediaSource = new MediaSource();
      this.objectUrl = URL.createObjectURL(this.mediaSource);
      video.src = this.objectUrl;

      await new Promise((resolve) => {
        this.mediaSource.addEventListener("sourceopen", resolve, { once: true });
      });
      if (this.destroyed) return;

      const onTrackDone = () => {
        if (this.destroyed || !this.mediaSource || this.mediaSource.readyState !== "open") return;
        if (this.tracks.length > 0 && this.tracks.every((t) => t.isFinished && t.sb && !t.sb.updating)) {
          try {
            this.mediaSource.endOfStream();
          } catch {}
        }
      };

      const onStreamExpired = () => {
        if (this.destroyed || this.expiredNotified) return;
        this.expiredNotified = true;
        showOsd("视频链接已过期，正在自动续期...");
        postToHost("streamExpired", { currentTime: video.currentTime || 0 });
      };

      activeStreamMeta = {
        codecId: vStream.codecId || 0,
        codecs: vStream.codecs || "",
        mimeType: vStream.mimeType || "video/mp4",
        mode: "DASH"
      };
      probeActiveStreamDecode();

      const vTrack = new DashTrack(this.mediaSource, vStream, "video/mp4", video, onTrackDone, onStreamExpired);
      this.tracks.push(vTrack);
      if (aStream) {
        const aTrack = new DashTrack(this.mediaSource, aStream, "audio/mp4", video, onTrackDone, onStreamExpired);
        this.tracks.push(aTrack);
      }

      try {
        // CRITICAL: Attach ALL SourceBuffers synchronously BEFORE appending any init segment!
        // Otherwise Chromium's ChunkDemuxer finalizes metadata after the first moov and throws
        // QuotaExceededError ("reached the limit of SourceBuffer objects") on the second track.
        for (const t of this.tracks) {
          t.attachSourceBuffer();
        }
        await Promise.all(this.tracks.map((t) => t.loadInitAndIndex()));
      } catch (err) {
        console.warn("DASH init failed, trying fallback:", err);
        if (this.payload.fallbackMp4Url && !this.destroyed) {
          this.destroy();
          video.src = this.payload.fallbackMp4Url;
          this.applyStartTimeAndPlay();
          return;
        }
        throw err;
      }

      if (this.destroyed) return;

      // Set duration from sidx segments
      const maxEnd = Math.max(
        ...this.tracks.map((t) => (t.segments.length ? t.segments[t.segments.length - 1].end : 0))
      );
      if (maxEnd > 0 && this.mediaSource.readyState === "open") {
        try {
          this.mediaSource.duration = maxEnd;
        } catch {}
      }

      if (this.payload.startTime && this.payload.startTime > 1) {
        video.currentTime = this.payload.startTime;
        this.tracks.forEach((t) => t.onSeek(this.payload.startTime));
      } else {
        this.tracks.forEach((t) => t.pump());
      }

      this.timer = setInterval(() => this.tickWatchdog(), 400);

      video.play().catch(() => {});
    }

    tickWatchdog() {
      if (this.destroyed) return;
      this.tracks.forEach((t) => t.pump());

      if (video.paused || video.ended || isDraggingSeek) {
        this.stalledSinceMs = 0;
        return;
      }

      const cur = video.currentTime || 0;
      const now = performance.now();

      if (Math.abs(cur - this.lastObservedTime) > 0.02) {
        this.lastObservedTime = cur;
        this.stalledSinceMs = 0;
        if (!loadingOverlay.classList.contains("hidden") && video.readyState >= 3) {
          showLoading(false);
        }
        return;
      }

      if (!this.stalledSinceMs) {
        this.stalledSinceMs = now;
        return;
      }

      const stalledMs = now - this.stalledSinceMs;

      // 1. Jump non-zero initial PTS or micro-gaps between buffered ranges
      if (stalledMs >= 650 && now - this.lastNudgeMs > 1200) {
        const b = video.buffered;
        let insideValidRange = false;
        let nextRangeStart = -1;
        for (let i = 0; i < b.length; i++) {
          const bs = b.start(i);
          const be = b.end(i);
          if (bs <= cur + 0.02 && be >= cur + 0.15) {
            insideValidRange = true;
            break;
          }
          if (bs > cur && bs - cur <= 1.8) {
            nextRangeStart = bs;
            break;
          }
        }
        if (!insideValidRange && nextRangeStart > cur) {
          this.lastNudgeMs = now;
          this.stalledSinceMs = now;
          try {
            video.currentTime = nextRangeStart + 0.02;
            video.play().catch(() => {});
          } catch {}
          return;
        }
      }

      // 2. Verify every track actually has cur buffered; if buffered yet wedged, nudge decoder
      if (stalledMs >= 2200) {
        let missingAnyTrack = false;
        for (const t of this.tracks) {
          if (!t.isTimeBuffered(cur, 0.1)) {
            missingAnyTrack = true;
            t.recoverAt(cur);
          }
        }

        if (!missingAnyTrack && now - this.lastNudgeMs > 2500) {
          const b = video.buffered;
          for (let i = 0; i < b.length; i++) {
            if (b.start(i) <= cur + 0.05 && b.end(i) >= cur + 0.4) {
              this.lastNudgeMs = now;
              this.stalledSinceMs = now;
              try {
                video.currentTime = cur + 0.04;
                video.play().catch(() => {});
              } catch {}
              break;
            }
          }
        }
      }

      // 3. Severe stall (>10s): rotate CDN and force clean re-fetch on lagging tracks
      if (stalledMs >= 10000) {
        this.stalledSinceMs = now;
        for (const t of this.tracks) {
          if (!t.isTimeBuffered(cur + 0.5, 0.1)) {
            t.forceRetryAt(cur);
          }
        }
      }
    }

    pickSupportedStream(streams, defaultMime) {
      if (!Array.isArray(streams) || streams.length === 0) return null;
      if (!window.MediaSource || !MediaSource.isTypeSupported) return streams[0];

      // Prefer H.264/AVC (codecId 7) for universal low-power hardware decode, then HEVC/AV1 if supported
      const sorted = [...streams].sort((a, b) => {
        const rank = (c) => (c === 7 ? 0 : c === 12 ? 1 : c === 13 ? 2 : 3);
        return rank(a.codecId) - rank(b.codecId);
      });

      for (const s of sorted) {
        const mime = s.mimeType || defaultMime;
        const full = s.codecs ? `${mime}; codecs="${s.codecs}"` : mime;
        if (MediaSource.isTypeSupported(full)) return s;
      }
      return null;
    }

    applyStartTimeAndPlay() {
      if (this.payload.startTime && this.payload.startTime > 1) {
        video.addEventListener(
          "loadedmetadata",
          () => {
            video.currentTime = this.payload.startTime;
          },
          { once: true }
        );
      }
      video.play().catch(() => {});
    }

    handleSeek(targetTime) {
      this.stalledSinceMs = 0;
      this.lastObservedTime = targetTime;
      this.tracks.forEach((t) => t.onSeek(targetTime));
    }

    destroy() {
      this.destroyed = true;
      clearInterval(this.timer);
      this.tracks.forEach((t) => t.destroy());
      this.tracks = [];
      if (this.objectUrl) {
        URL.revokeObjectURL(this.objectUrl);
        this.objectUrl = null;
      }
    }
  }

  // =========================================================================
  // 1B. Pure Native MSE HLS-fMP4 Live Stream Engine (Zero External CDN)
  // =========================================================================

  class HlsLivePlaybackSession {
    constructor(payload) {
      this.payload = payload;
      this.streams = Array.isArray(payload.liveStreams) ? payload.liveStreams : [];
      this.streamIdx = 0;
      this.mediaSource = null;
      this.objectUrl = null;
      this.sb = null;
      this.opQueue = Promise.resolve();
      this.seenSegments = new Set();
      this.seenOrder = [];
      this.lastInitUri = null;
      this.startedPlayback = false;
      this.destroyed = false;
      this.pollTimer = null;
      this.consecutiveErrors = 0;
      this.abortController = new AbortController();
      this.resolvedPlaylistUrl = null;
    }

    buildLiveProxy(rawUrl) {
      return `${window.location.origin}/proxy?ref=live&url=${encodeURIComponent(rawUrl)}`;
    }

    pickCodecMime(codecName) {
      const candidates =
        codecName === "hevc"
          ? ['video/mp4; codecs="hev1.1.6.L120.90, mp4a.40.2"', 'video/mp4; codecs="hvc1.1.6.L120.90, mp4a.40.2"']
          : ['video/mp4; codecs="avc1.640028, mp4a.40.2"', 'video/mp4; codecs="avc1.4d4028, mp4a.40.2"', 'video/mp4; codecs="avc1.42e01e, mp4a.40.2"'];
      for (const m of candidates) {
        if (window.MediaSource && MediaSource.isTypeSupported(m)) return m;
      }
      return null;
    }

    async start() {
      if (!this.streams.length) {
        throw new Error("当前直播间没有可用的 HLS-fMP4 播放流");
      }

      // Select first stream whose codec is supported by MediaSource
      let chosen = null;
      let chosenMime = null;
      for (let i = this.streamIdx; i < this.streams.length; i++) {
        const mime = this.pickCodecMime(this.streams[i].codec);
        if (mime) {
          this.streamIdx = i;
          chosen = this.streams[i];
          chosenMime = mime;
          break;
        }
      }

      if (!chosen || !chosenMime) {
        throw new Error("当前直播间编码暂不兼容");
      }
      activeStreamMeta = {
        codecId: chosen.codec === "hevc" ? 12 : 7,
        codecs: (chosenMime.match(/codecs="([^"]+)"/) || [])[1] || chosen.codec || "avc1",
        mimeType: "video/mp4",
        mode: "HLS-fMP4"
      };
      probeActiveStreamDecode();

      this.resolvedPlaylistUrl = chosen.rawUrl;
      this.mediaSource = new MediaSource();
      this.objectUrl = URL.createObjectURL(this.mediaSource);
      video.src = this.objectUrl;

      await new Promise((resolve) => {
        this.mediaSource.addEventListener("sourceopen", resolve, { once: true });
      });
      if (this.destroyed) return;

      this.sb = this.mediaSource.addSourceBuffer(chosenMime);
      await this.pollOnce(true);

      if (!this.destroyed) {
        this.scheduleNextPoll(1300);
      }
    }

    scheduleNextPoll(delayMs) {
      clearTimeout(this.pollTimer);
      if (this.destroyed) return;
      this.pollTimer = setTimeout(async () => {
        if (this.destroyed) return;
        await this.pollOnce(false);
        this.scheduleNextPoll(1400);
      }, delayMs);
    }

    enqueueOp(fn) {
      this.opQueue = this.opQueue.then(() => {
        if (this.destroyed || !this.sb || this.mediaSource.readyState !== "open") return;
        return new Promise((resolve) => {
          const done = () => {
            this.sb.removeEventListener("updateend", done);
            this.sb.removeEventListener("error", done);
            resolve();
          };
          this.sb.addEventListener("updateend", done);
          this.sb.addEventListener("error", done);
          try {
            fn();
          } catch {
            done();
          }
        });
      });
      return this.opQueue;
    }

    parseM3u8(text, baseUrl) {
      const lines = text.split(/\r?\n/).map((l) => l.trim()).filter(Boolean);
      let initUri = null;
      let masterVariant = null;
      let nextIsKeyframe = false;
      const segments = [];

      for (let i = 0; i < lines.length; i++) {
        const line = lines[i];
        if (line.startsWith("#EXT-X-STREAM-INF")) {
          if (i + 1 < lines.length && !lines[i + 1].startsWith("#")) {
            masterVariant = new URL(lines[i + 1], baseUrl).href;
            break;
          }
        } else if (line.startsWith("#EXT-X-MAP:")) {
          const match = /URI="([^"]+)"/.exec(line);
          if (match) {
            initUri = new URL(match[1], baseUrl).href;
          }
        } else if (line.startsWith("#EXT-BILI-AUX:")) {
          nextIsKeyframe = line.includes("|K|");
        } else if (!line.startsWith("#")) {
          segments.push({ url: new URL(line, baseUrl).href, isKey: nextIsKeyframe });
          nextIsKeyframe = false;
        }
      }
      return { initUri, masterVariant, segments };
    }

    async fetchBuffer(rawUrl) {
      const handle = await fetchWithTimeout(this.buildLiveProxy(rawUrl), {}, 10000, this.abortController.signal);
      try {
        if (!handle.resp.ok) throw new Error(`HTTP ${handle.resp.status}`);
        return await handle.resp.arrayBuffer();
      } finally {
        handle.finish();
      }
    }

    async fetchText(rawUrl) {
      const handle = await fetchWithTimeout(
        this.buildLiveProxy(rawUrl),
        { cache: "no-store" },
        10000,
        this.abortController.signal
      );
      try {
        if (!handle.resp.ok) throw new Error(`Playlist HTTP ${handle.resp.status}`);
        return await handle.resp.text();
      } finally {
        handle.finish();
      }
    }

    async pollOnce(isFirst) {
      if (this.destroyed || !this.resolvedPlaylistUrl) return;

      try {
        const text = await this.fetchText(this.resolvedPlaylistUrl);
        if (this.destroyed) return;

        let parsed = this.parseM3u8(text, this.resolvedPlaylistUrl);
        if (parsed.masterVariant) {
          this.resolvedPlaylistUrl = parsed.masterVariant;
          const subText = await this.fetchText(this.resolvedPlaylistUrl);
          if (this.destroyed) return;
          parsed = this.parseM3u8(subText, this.resolvedPlaylistUrl);
        }

        this.consecutiveErrors = 0;

        // Append fMP4 init segment (EXT-X-MAP) if new
        if (parsed.initUri && parsed.initUri !== this.lastInitUri) {
          const initBuf = await this.fetchBuffer(parsed.initUri);
          if (this.destroyed) return;
          await this.enqueueOp(() => this.sb.appendBuffer(initBuf));
          this.lastInitUri = parsed.initUri;
        }

        // On first poll, start cleanly at the latest keyframe segment within the tail window
        let candidates = parsed.segments;
        if (isFirst && parsed.segments.length > 2) {
          let startIdx = Math.max(0, parsed.segments.length - 4);
          for (let i = parsed.segments.length - 2; i >= startIdx; i--) {
            if (parsed.segments[i].isKey) {
              startIdx = i;
              break;
            }
          }
          candidates = parsed.segments.slice(startIdx);
        }

        for (const seg of candidates) {
          const segUrl = seg.url;
          if (this.destroyed) return;
          if (this.seenSegments.has(segUrl)) continue;

          const segBuf = await this.fetchBuffer(segUrl);
          if (this.destroyed) return;

          await this.enqueueOp(() => this.sb.appendBuffer(segBuf));
          this.seenSegments.add(segUrl);
          this.seenOrder.push(segUrl);
          if (this.seenOrder.length > 80) {
            this.seenSegments.delete(this.seenOrder.shift());
          }

          this.syncLiveEdgeAndEvict();
        }
      } catch (err) {
        if (this.destroyed || this.abortController.signal.aborted) return;
        this.consecutiveErrors++;
        console.warn("Live poll error:", err);

        if (this.consecutiveErrors >= 3 && this.streamIdx + 1 < this.streams.length) {
          // Failover to next live CDN host automatically
          this.streamIdx++;
          this.consecutiveErrors = 0;
          this.resolvedPlaylistUrl = this.streams[this.streamIdx].rawUrl;
          this.lastInitUri = null;
          showOsd("已自动切换备用直播线路");
        } else if (isFirst && this.streamIdx + 1 >= this.streams.length) {
          throw err;
        }
      }
    }

    syncLiveEdgeAndEvict() {
      if (!this.sb || this.sb.buffered.length === 0) return;

      const lastRangeIdx = this.sb.buffered.length - 1;
      const rangeStart = this.sb.buffered.start(lastRangeIdx);
      const rangeEnd = this.sb.buffered.end(lastRangeIdx);

      if (!this.startedPlayback) {
        this.startedPlayback = true;
        // Live fMP4 tfdt rarely starts at 0; jump straight into the live buffer!
        const target = Math.max(rangeStart, rangeEnd - 1.8);
        try {
          video.currentTime = target;
        } catch {}
        video.play().catch(() => {});
        showLoading(false);
        return;
      }

      const cur = video.currentTime || 0;
      // Jump over tiny discontinuities or catch up if drifted > 7s behind live edge
      if (cur < rangeStart - 0.5 || rangeEnd - cur > 7.5) {
        try {
          video.currentTime = Math.max(rangeStart, rangeEnd - 2.0);
        } catch {}
      }

      // Evict stale live buffer > 25s behind playhead to keep memory flat forever
      const firstStart = this.sb.buffered.start(0);
      const removeEnd = cur - 25;
      if (removeEnd > firstStart + 6) {
        this.enqueueOp(() => this.sb.remove(firstStart, removeEnd));
      }
    }

    destroy() {
      this.destroyed = true;
      clearTimeout(this.pollTimer);
      this.abortController.abort();
      if (this.objectUrl) {
        URL.revokeObjectURL(this.objectUrl);
        this.objectUrl = null;
      }
    }
  }

  // =========================================================================
  // 2. 60fps High-DPI Canvas Danmaku Engine (Exact Interval Anti-Overlap + Crisp Stroke)
  // =========================================================================

  const DM_FONT_STACK = '"Microsoft YaHei UI", "PingFang SC", "Noto Sans CJK SC", "Segoe UI", sans-serif';

  // ---- Advanced Danmaku Parsers (Mode 7 JSON & Mode 9 BAS, zero-eval) ----

  function parseHexRgb(val, fallback = "#FFFFFF") {
    if (typeof val === "number" && Number.isFinite(val)) {
      return "#" + (val & 0xFFFFFF).toString(16).padStart(6, "0").toUpperCase();
    }
    if (typeof val === "string") {
      const s = val.trim();
      if (/^0x[0-9a-fA-F]{1,6}$/.test(s)) {
        return "#" + parseInt(s, 16).toString(16).padStart(6, "0").toUpperCase();
      }
      if (/^#[0-9a-fA-F]{6}$/.test(s)) return s.toUpperCase();
      if (/^#[0-9a-fA-F]{3}$/.test(s)) {
        return ("#" + s[1] + s[1] + s[2] + s[2] + s[3] + s[3]).toUpperCase();
      }
      if (/^\d+$/.test(s)) {
        return "#" + (parseInt(s, 10) & 0xFFFFFF).toString(16).padStart(6, "0").toUpperCase();
      }
    }
    return fallback;
  }

  function hexToRgbTuple(hex) {
    const clean = parseHexRgb(hex).slice(1);
    return [
      parseInt(clean.slice(0, 2), 16),
      parseInt(clean.slice(2, 4), 16),
      parseInt(clean.slice(4, 6), 16)
    ];
  }

  function lerpColor(hexA, hexB, u) {
    if (hexA === hexB) return hexA;
    const a = hexToRgbTuple(hexA);
    const b = hexToRgbTuple(hexB);
    const r = Math.round(a[0] + (b[0] - a[0]) * u);
    const g = Math.round(a[1] + (b[1] - a[1]) * u);
    const bl = Math.round(a[2] + (b[2] - a[2]) * u);
    return "#" + ((r << 16) | (g << 8) | bl).toString(16).padStart(6, "0").toUpperCase();
  }

  function parseMode7Path(pathStr) {
    if (typeof pathStr !== "string" || !pathStr.trim()) return null;
    const tokens = pathStr.match(/[MLCQZmlcqz]|-?\d*\.?\d+(?:e[+-]?\d+)?/g);
    if (!tokens || tokens.length < 3) return null;
    const pts = [];
    let i = 0;
    let cmd = "M";
    let cx = 0;
    let cy = 0;
    const readNum = () => (i < tokens.length && !/^[A-Za-z]$/.test(tokens[i]) ? parseFloat(tokens[i++]) : NaN);

    while (i < tokens.length) {
      if (/^[A-Za-z]$/.test(tokens[i])) {
        cmd = tokens[i++];
        if (cmd === "Z" || cmd === "z") {
          if (pts.length > 0) pts.push([pts[0][0], pts[0][1]]);
          continue;
        }
      }
      if (cmd === "M" || cmd === "L") {
        const x = readNum();
        const y = readNum();
        if (!Number.isFinite(x) || !Number.isFinite(y)) break;
        cx = x;
        cy = y;
        pts.push([cx, cy]);
        if (cmd === "M") cmd = "L";
      } else if (cmd === "m" || cmd === "l") {
        const dx = readNum();
        const dy = readNum();
        if (!Number.isFinite(dx) || !Number.isFinite(dy)) break;
        cx += dx;
        cy += dy;
        pts.push([cx, cy]);
        if (cmd === "m") cmd = "l";
      } else if (cmd === "Q" || cmd === "q") {
        let x1 = readNum(), y1 = readNum(), x2 = readNum(), y2 = readNum();
        if (!Number.isFinite(x2) || !Number.isFinite(y2)) break;
        if (cmd === "q") { x1 += cx; y1 += cy; x2 += cx; y2 += cy; }
        for (let s = 1; s <= 12; s++) {
          const t = s / 12;
          const it = 1 - t;
          pts.push([it * it * cx + 2 * it * t * x1 + t * t * x2, it * it * cy + 2 * it * t * y1 + t * t * y2]);
        }
        cx = x2;
        cy = y2;
      } else if (cmd === "C" || cmd === "c") {
        let x1 = readNum(), y1 = readNum(), x2 = readNum(), y2 = readNum(), x3 = readNum(), y3 = readNum();
        if (!Number.isFinite(x3) || !Number.isFinite(y3)) break;
        if (cmd === "c") { x1 += cx; y1 += cy; x2 += cx; y2 += cy; x3 += cx; y3 += cy; }
        for (let s = 1; s <= 16; s++) {
          const t = s / 16;
          const it = 1 - t;
          pts.push([
            it * it * it * cx + 3 * it * it * t * x1 + 3 * it * t * t * x2 + t * t * t * x3,
            it * it * it * cy + 3 * it * it * t * y1 + 3 * it * t * t * y2 + t * t * t * y3
          ]);
        }
        cx = x3;
        cy = y3;
      } else {
        i++;
      }
    }
    if (pts.length < 2) return null;
    const cum = [0];
    let total = 0;
    for (let k = 1; k < pts.length; k++) {
      total += Math.hypot(pts[k][0] - pts[k - 1][0], pts[k][1] - pts[k - 1][1]);
      cum.push(total);
    }
    return { pts, cum, total };
  }

  function sampleMode7Path(path, u) {
    if (!path || path.pts.length === 0) return [0, 0];
    if (path.total <= 0) return path.pts[0];
    const dist = clamp(u, 0, 1) * path.total;
    for (let k = 1; k < path.pts.length; k++) {
      if (path.cum[k] >= dist) {
        const seg = path.cum[k] - path.cum[k - 1];
        const f = seg > 0 ? (dist - path.cum[k - 1]) / seg : 0;
        return [
          path.pts[k - 1][0] + (path.pts[k][0] - path.pts[k - 1][0]) * f,
          path.pts[k - 1][1] + (path.pts[k][1] - path.pts[k - 1][1]) * f
        ];
      }
    }
    return path.pts[path.pts.length - 1];
  }

  function parseMode7Item(item) {
    if (!item || typeof item.text !== "string") return null;
    let arr;
    try {
      arr = JSON.parse(item.text);
    } catch {
      return null;
    }
    if (!Array.isArray(arr) || arr.length < 5) return null;

    const startX = Number(arr[0]);
    const startY = Number(arr[1]);
    if (!Number.isFinite(startX) || !Number.isFinite(startY)) return null;

    const alphaParts = String(arr[2] ?? "1-1").split("-");
    const alphaStart = Number.isFinite(parseFloat(alphaParts[0])) ? clamp(parseFloat(alphaParts[0]), 0, 1) : 1;
    const alphaEnd = alphaParts.length > 1 && Number.isFinite(parseFloat(alphaParts[1]))
      ? clamp(parseFloat(alphaParts[1]), 0, 1) : alphaStart;

    const lifetime = clamp(Number(arr[3]) || 4.0, 0.1, 60);
    const rawText = String(arr[4] ?? "").replace(/\/n/g, "\n").replace(/\r\n/g, "\n");
    if (!rawText) return null;
    const lines = rawText.split("\n");

    const rotateZ = Number(arr[5]) || 0;
    const rotateY = Number(arr[6]) || 0;
    const hasEndX = arr.length > 7 && arr[7] !== "" && arr[7] !== null && arr[7] !== undefined && Number.isFinite(Number(arr[7]));
    const hasEndY = arr.length > 8 && arr[8] !== "" && arr[8] !== null && arr[8] !== undefined && Number.isFinite(Number(arr[8]));
    const endX = hasEndX ? Number(arr[7]) : startX;
    const endY = hasEndY ? Number(arr[8]) : startY;

    const rawMoveDur = arr.length > 9 ? Number(arr[9]) : NaN;
    const moveDuration = Number.isFinite(rawMoveDur) && rawMoveDur > 0 ? rawMoveDur / 1000 : lifetime;
    const rawMoveDelay = arr.length > 10 ? Number(arr[10]) : 0;
    const moveDelay = Number.isFinite(rawMoveDelay) && rawMoveDelay > 0 ? rawMoveDelay / 1000 : 0;

    const outlineRaw = arr.length > 11 ? arr[11] : true;
    const outline = !(outlineRaw === false || outlineRaw === 0 || outlineRaw === "0" || String(outlineRaw).toLowerCase() === "false");
    const fontFamily = arr.length > 12 && arr[12] ? String(arr[12]).replace(/["']/g, "").trim() : "";
    const linearRaw = arr.length > 13 ? arr[13] : true;
    const linear = !(linearRaw === false || linearRaw === 0 || linearRaw === "0" || String(linearRaw).toLowerCase() === "false");
    const path = arr.length > 14 && typeof arr[14] === "string" ? parseMode7Path(arr[14]) : null;

    const relative = Math.abs(startX) <= 1 && Math.abs(startY) <= 1 && Math.abs(endX) <= 1 && Math.abs(endY) <= 1;

    return {
      t: Number(item.t) || 0,
      endT: (Number(item.t) || 0) + lifetime,
      lifetime,
      startX,
      startY,
      endX,
      endY,
      relative,
      alphaStart,
      alphaEnd,
      lines,
      rotateZ,
      rotateY,
      moveDuration,
      moveDelay,
      outline,
      fontFamily,
      linear,
      path,
      rawSize: Number(item.s) || 25,
      color: parseHexRgb(item.c || "#FFFFFF")
    };
  }

  function parseBasTimeSec(raw) {
    if (typeof raw === "number" && Number.isFinite(raw)) return raw;
    const s = String(raw || "").trim().toLowerCase();
    if (!s) return 0;
    const compound = s.match(/^(?:(\d+(?:\.\d+)?)m)?(?:(\d+(?:\.\d+)?)s)?(?:(\d+(?:\.\d+)?)ms)?$/);
    if (compound && (compound[1] || compound[2] || compound[3])) {
      return (parseFloat(compound[1] || "0") * 60) + parseFloat(compound[2] || "0") + (parseFloat(compound[3] || "0") / 1000);
    }
    const n = parseFloat(s);
    return Number.isFinite(n) ? n : 0;
  }

  function parseBasValue(raw) {
    const s = String(raw || "").trim();
    if (!s) return "";
    if ((s.startsWith('"') && s.endsWith('"')) || (s.startsWith("'") && s.endsWith("'"))) {
      return s.slice(1, -1)
        .replace(/\\n/g, "\n")
        .replace(/\\"/g, '"')
        .replace(/\\'/g, "'")
        .replace(/\\\\/g, "\\");
    }
    if (/^-?\d+(?:\.\d+)?%$/.test(s)) {
      return { unit: "%", value: parseFloat(s.slice(0, -1)) };
    }
    if (/^0x[0-9a-fA-F]{1,6}$/.test(s)) {
      return parseHexRgb(s);
    }
    if (/^\d+(?:\.\d+)?(?:ms|s|m)$/.test(s)) {
      return { unit: "time", value: parseBasTimeSec(s) };
    }
    if (s === "true") return 1;
    if (s === "false") return 0;
    const num = Number(s);
    if (Number.isFinite(num)) return num;
    return s;
  }

  function stripBasComments(src) {
    let out = "";
    let quote = null;
    for (let i = 0; i < src.length; i++) {
      const ch = src[i];
      if (quote) {
        out += ch;
        if (ch === "\\" && i + 1 < src.length) {
          out += src[++i];
        } else if (ch === quote) {
          quote = null;
        }
        continue;
      }
      if (ch === '"' || ch === "'") {
        quote = ch;
        out += ch;
        continue;
      }
      if (ch === "#" || (ch === "/" && src[i + 1] === "/")) {
        while (i < src.length && src[i] !== "\n") i++;
        out += "\n";
        continue;
      }
      out += ch;
    }
    return out;
  }

  function readBracedBlock(src, openIdx) {
    let depth = 0;
    let quote = null;
    for (let i = openIdx; i < src.length; i++) {
      const ch = src[i];
      if (quote) {
        if (ch === "\\" && i + 1 < src.length) i++;
        else if (ch === quote) quote = null;
        continue;
      }
      if (ch === '"' || ch === "'") { quote = ch; continue; }
      if (ch === "{") depth++;
      else if (ch === "}") {
        depth--;
        if (depth === 0) return { body: src.slice(openIdx + 1, i), end: i };
      }
    }
    return null;
  }

  function parseBasProps(body) {
    const props = {};
    let i = 0;
    const len = body.length;
    while (i < len) {
      while (i < len && /[\s,;]/.test(body[i])) i++;
      if (i >= len) break;
      const keyStart = i;
      while (i < len && /[A-Za-z0-9_]/.test(body[i])) i++;
      const key = body.slice(keyStart, i).trim();
      while (i < len && /\s/.test(body[i])) i++;
      if (!key || body[i] !== "=") {
        while (i < len && body[i] !== "\n" && body[i] !== ";") i++;
        continue;
      }
      i++; // skip '='
      while (i < len && /\s/.test(body[i])) i++;
      if (i >= len) break;

      let rawVal = "";
      if (body[i] === '"' || body[i] === "'") {
        const q = body[i];
        const start = i++;
        while (i < len) {
          if (body[i] === "\\" && i + 1 < len) { i += 2; continue; }
          if (body[i] === q) { i++; break; }
          i++;
        }
        rawVal = body.slice(start, i);
      } else {
        const start = i;
        while (i < len && !/[\r\n;,]/.test(body[i])) {
          if (body[i] === "{") {
            const nested = readBracedBlock(body, i);
            if (nested) { i = nested.end + 1; break; }
          }
          i++;
        }
        rawVal = body.slice(start, i).trim();
      }
      props[key] = parseBasValue(rawVal);
    }
    return props;
  }

  function parseBasScript(item) {
    if (!item || typeof item.text !== "string" || !item.text.trim()) return [];
    const src = stripBasComments(item.text);
    const objects = new Map();
    const baseTime = Number(item.t) || 0;
    let pos = 0;
    const len = src.length;

    const skipWs = () => { while (pos < len && /[\s;,]/.test(src[pos])) pos++; };
    const readWord = () => {
      skipWs();
      const s = pos;
      while (pos < len && /[A-Za-z0-9_-]/.test(src[pos])) pos++;
      return src.slice(s, pos);
    };

    while (pos < len) {
      skipWs();
      if (pos >= len) break;
      const kw = readWord();
      if (kw === "def") {
        const kind = readWord().toLowerCase();
        const name = readWord();
        skipWs();
        if (pos < len && src[pos] === "{") {
          const blk = readBracedBlock(src, pos);
          if (!blk) break;
          pos = blk.end + 1;
          if (name && (kind === "text" || kind === "path" || kind === "button")) {
            const props = parseBasProps(blk.body);
            objects.set(name, {
              kind,
              name,
              t: baseTime,
              props,
              tracks: [],
              duration: props.duration?.unit === "time" ? props.duration.value
                : (typeof props.duration === "number" && props.duration > 0 ? props.duration : 0)
            });
          }
        }
      } else if (kw === "set") {
        let cursorSec = 0;
        let stepGuard = 0;
        while (stepGuard++ < 64) {
          const targetName = readWord();
          skipWs();
          if (pos >= len || src[pos] !== "{") break;
          const blk = readBracedBlock(src, pos);
          if (!blk) break;
          pos = blk.end + 1;
          const props = parseBasProps(blk.body);

          // Optional duration and optional easing: "1000ms" or "3s, linear"
          skipWs();
          const durStart = pos;
          while (pos < len && /[0-9.a-zA-Z]/.test(src[pos])) pos++;
          const durTok = src.slice(durStart, pos);
          let durSec = 0;
          if (/^\d+(?:\.\d+)?(?:ms|s|m)?$/i.test(durTok)) {
            durSec = parseBasTimeSec(durTok);
          } else {
            pos = durStart;
          }

          let easing = "linear";
          const saveAfterDur = pos;
          while (pos < len && /[ \t]/.test(src[pos])) pos++;
          if (src[pos] === ",") {
            pos++;
            while (pos < len && /[ \t]/.test(src[pos])) pos++;
            const eStart = pos;
            while (pos < len && /[A-Za-z0-9_-]/.test(src[pos])) pos++;
            const eTok = src.slice(eStart, pos).toLowerCase();
            if (eTok) easing = eTok;
          } else {
            pos = saveAfterDur;
          }

          const obj = objects.get(targetName);
          if (obj) {
            if (!obj._curTrack) {
              obj._curTrack = [];
              obj.tracks.push(obj._curTrack);
            }
            obj._curTrack.push({ startSec: cursorSec, durationSec: durSec, props, easing });
          }
          cursorSec += durSec;

          const beforeThen = pos;
          const nextWord = readWord();
          if (nextWord === "then") {
            const afterThen = readWord();
            if (afterThen !== "set") {
              pos = beforeThen;
              break;
            }
            continue;
          }
          pos = beforeThen;
          break;
        }
        for (const obj of objects.values()) delete obj._curTrack;
      } else {
        // Advance past unrecognized statement safely
        if (pos < len && src[pos] === "{") {
          const blk = readBracedBlock(src, pos);
          pos = blk ? blk.end + 1 : len;
        } else {
          while (pos < len && src[pos] !== "\n" && src[pos] !== ";") pos++;
          pos++;
        }
      }
    }

    const result = [];
    for (const obj of objects.values()) {
      let maxTrackEnd = 0;
      for (const track of obj.tracks) {
        if (track.length) {
          const last = track[track.length - 1];
          maxTrackEnd = Math.max(maxTrackEnd, last.startSec + last.durationSec);
        }
      }
      const totalDur = clamp(obj.duration > 0 ? Math.max(obj.duration, maxTrackEnd) : (maxTrackEnd > 0 ? maxTrackEnd : 4.0), 0.1, 180);
      obj.totalDuration = totalDur;
      obj.endT = baseTime + totalDur;
      if (obj.kind === "path" && typeof obj.props.d === "string" && typeof Path2D !== "undefined") {
        try { obj.path2d = new Path2D(obj.props.d); } catch {}
      }
      result.push(obj);
    }
    return result;
  }

  function applyBasEasing(u, easing) {
    const t = clamp(u, 0, 1);
    if (easing === "ease-in") return t * t;
    if (easing === "ease-out") return 1 - (1 - t) * (1 - t);
    if (easing === "ease-in-out" || easing === "ease") return t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
    return t;
  }

  function resolveBasCoord(val, axisPx, refAxis = 682) {
    if (val && typeof val === "object" && val.unit === "%") {
      return (val.value / 100) * axisPx;
    }
    const n = Number(val);
    if (!Number.isFinite(n)) return 0;
    return n * (axisPx / refAxis);
  }

  function evalBasObject(obj, elapsed, w, h) {
    const p = obj.props;
    const state = {
      content: typeof p.content === "string" ? p.content : (typeof p.text === "string" ? p.text : ""),
      x: resolveBasCoord(p.x ?? 0, w, 682),
      y: resolveBasCoord(p.y ?? 0, h, 438),
      fontSize: p.fontSize && p.fontSize.unit === "%" ? (p.fontSize.value / 100) * w : Math.max(10, (Number(p.fontSize) || 25) * (w / 682)),
      fontFamily: typeof p.fontFamily === "string" ? p.fontFamily.replace(/["']/g, "") : "",
      alpha: p.alpha !== undefined ? clamp(Number(p.alpha), 0, 1) : 1,
      color: parseHexRgb(p.color ?? p.textColor ?? "#FFFFFF"),
      fillColor: parseHexRgb(p.fillColor ?? "#FFFFFF"),
      fillAlpha: p.fillAlpha !== undefined ? clamp(Number(p.fillAlpha), 0, 1) : 1,
      borderColor: parseHexRgb(p.borderColor ?? "#FFFFFF"),
      borderAlpha: p.borderAlpha !== undefined ? clamp(Number(p.borderAlpha), 0, 1) : 1,
      borderWidth: Number(p.borderWidth) || 0,
      strokeWidth: Number(p.strokeWidth) || 0,
      strokeColor: parseHexRgb(p.strokeColor ?? "#000000"),
      textShadow: p.textShadow === undefined ? 1 : Number(p.textShadow),
      bold: Number(p.bold) ? 1 : 0,
      anchorX: Number.isFinite(Number(p.anchorX)) ? Number(p.anchorX) : 0,
      anchorY: Number.isFinite(Number(p.anchorY)) ? Number(p.anchorY) : 0,
      rotateX: Number(p.rotateX) || 0,
      rotateY: Number(p.rotateY) || 0,
      rotateZ: Number(p.rotateZ) || 0,
      scale: Number.isFinite(Number(p.scale)) ? Number(p.scale) : 1,
      zIndex: Number(p.zIndex) || 0
    };

    const resolveTargetVal = (key, raw) => {
      if (key === "x") return resolveBasCoord(raw, w, 682);
      if (key === "y") return resolveBasCoord(raw, h, 438);
      if (key === "fontSize") return raw && raw.unit === "%" ? (raw.value / 100) * w : Math.max(10, (Number(raw) || 25) * (w / 682));
      if (key === "color" || key === "textColor" || key === "strokeColor" || key === "fillColor" || key === "borderColor") return parseHexRgb(raw);
      return raw;
    };

    for (const track of obj.tracks) {
      for (const step of track) {
        if (elapsed < step.startSec) break;
        const finished = step.durationSec <= 0 || elapsed >= step.startSec + step.durationSec;
        const u = finished ? 1 : applyBasEasing((elapsed - step.startSec) / step.durationSec, step.easing);
        for (const [k, raw] of Object.entries(step.props)) {
          const stateKey = k === "textColor" ? "color" : (k === "text" ? "content" : k);
          if (!(stateKey in state)) continue;
          const target = resolveTargetVal(stateKey, raw);
          if (typeof state[stateKey] === "number" && typeof target === "number" && Number.isFinite(target)) {
            state[stateKey] = state[stateKey] + (target - state[stateKey]) * u;
          } else if (stateKey.toLowerCase().includes("color") && typeof target === "string") {
            state[stateKey] = lerpColor(state[stateKey], target, u);
          } else if (typeof target === "string" && (finished || u > 0)) {
            state[stateKey] = target;
          }
        }
        if (!finished) break;
      }
    }

    return state;
  }

  function isDarkHexColor(hex) {
    if (typeof hex !== "string") return false;
    const raw = hex.startsWith("#") ? hex.slice(1) : hex;
    if (raw.length !== 6) return false;
    const r = parseInt(raw.slice(0, 2), 16);
    const g = parseInt(raw.slice(2, 4), 16);
    const b = parseInt(raw.slice(4, 6), 16);
    if (!Number.isFinite(r) || !Number.isFinite(g) || !Number.isFinite(b)) return false;
    return 0.299 * r + 0.587 * g + 0.114 * b < 48;
  }

  function findFreeVerticalSlot(blocked, minY, maxY, height, fromBottom = false) {
    if (maxY - minY < height) return -1;
    if (!fromBottom) {
      blocked.sort((a, b) => a[0] - b[0]);
      let cursor = minY;
      for (let i = 0; i < blocked.length; i++) {
        const [start, end] = blocked[i];
        if (end <= cursor) continue;
        if (start >= cursor + height) return cursor;
        cursor = Math.max(cursor, end);
        if (cursor + height > maxY) return -1;
      }
      return cursor + height <= maxY ? cursor : -1;
    }

    blocked.sort((a, b) => b[1] - a[1]);
    let cursor = maxY;
    for (let i = 0; i < blocked.length; i++) {
      const [start, end] = blocked[i];
      if (start >= cursor) continue;
      if (end <= cursor - height) return cursor - height;
      cursor = Math.min(cursor, start);
      if (cursor - height < minY) return -1;
    }
    return cursor - height >= minY ? cursor - height : -1;
  }

  const dmEngine = {
    enabled: true,
    advancedEnabled: true,
    opacity: 0.85,
    scale: 1.0,
    speedScale: 1.0,
    areaRatio: 0.65,
    strokeMode: "heavy", // heavy | standard | shadow
    items: [],
    mode7Items: [],
    basItems: [],
    mode8Count: 0,
    cursor: 0,
    activeScroll: [],
    activeReverse: [],
    activeFixed: [],
    lastFrameMs: 0,
    viewW: 0,
    viewH: 0,
    dpr: 1,
    canvasHasContent: false,
    needsStaticRedraw: false,
    scratchCanvas: null,
    scratchCtx: null,

    syncOpacity() {
      canvas.style.opacity = String(clamp(this.opacity, 0.05, 1));
    },

    ensureScratch(pixW, pixH) {
      if (!this.scratchCanvas) {
        this.scratchCanvas = document.createElement("canvas");
        this.scratchCtx = this.scratchCanvas.getContext("2d");
      }
      if (this.scratchCanvas.width < pixW) this.scratchCanvas.width = pixW;
      if (this.scratchCanvas.height < pixH) this.scratchCanvas.height = pixH;
      return this.scratchCtx;
    },

    getStrokeSpec(fontSize) {
      if (this.strokeMode === "shadow") {
        return {
          strokeWidth: Math.max(2.0, fontSize * 0.09),
          dropX: 1.5,
          dropY: 1.5,
          dropAlpha: 0.58,
          mainAlpha: 0.86
        };
      }
      if (this.strokeMode === "standard") {
        return {
          strokeWidth: Math.max(2.8, fontSize * 0.13),
          dropX: 0,
          dropY: 0,
          dropAlpha: 0,
          mainAlpha: 1.0
        };
      }
      // Default "heavy" (重墨描边): unified flattened silhouette outline + subtle flattened drop shadow
      return {
        strokeWidth: Math.max(3.6, fontSize * 0.17),
        dropX: 1.0,
        dropY: 1.5,
        dropAlpha: 0.45,
        mainAlpha: 1.0
      };
    },

    buildSprite(d) {
      const dpr = this.dpr || window.devicePixelRatio || 1;
      const fontSize = Math.round(clamp((d.rawSize || 25) * 0.88 * this.scale, 14, 44));
      const fontStr = `700 ${fontSize}px ${DM_FONT_STACK}`;
      const spec = this.getStrokeSpec(fontSize);

      ctx.font = fontStr;
      const textWidth = Math.ceil(ctx.measureText(d.text).width);
      const textHeight = Math.ceil(fontSize * 1.24);
      const strokePad = Math.ceil(Math.max(2, spec.strokeWidth * 0.55));
      const selfPadX = d.isSelf ? 7 : 0;
      const selfPadY = d.isSelf ? 2 : 0;
      const padX = strokePad + selfPadX + 2;
      const padY = strokePad + selfPadY + 2;
      const extraR = Math.ceil(spec.dropX) + 2;
      const extraB = Math.ceil(spec.dropY) + 3;
      const spriteW = Math.max(1, textWidth + padX * 2 + extraR);
      const spriteH = Math.max(1, textHeight + padY * 2 + extraB);
      const pixW = Math.ceil(spriteW * dpr);
      const pixH = Math.ceil(spriteH * dpr);

      // Step 1: Render a 100% opaque flattened stroke silhouette on scratchCanvas.
      // Because alpha is 1.0, adjacent glyphs' overlapping strokes merge seamlessly
      // (1.0 over 1.0 = 1.0) with zero double-darkened seams.
      const sctx = this.ensureScratch(pixW, pixH);
      sctx.setTransform(1, 0, 0, 1, 0, 0);
      sctx.clearRect(0, 0, pixW, pixH);
      sctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      sctx.globalAlpha = 1.0;
      sctx.font = fontStr;
      sctx.textBaseline = "top";
      sctx.lineJoin = "round";
      sctx.lineCap = "round";
      sctx.miterLimit = 2;
      sctx.lineWidth = spec.strokeWidth;
      sctx.strokeStyle = d.isDark ? "#FFFFFF" : "#000000";
      sctx.strokeText(d.text, padX, padY);

      // Step 2: Composite the flattened silhouette + solid fill onto the item's offscreen sprite.
      const sprite = document.createElement("canvas");
      sprite.width = pixW;
      sprite.height = pixH;
      const g = sprite.getContext("2d");
      g.setTransform(dpr, 0, 0, dpr, 0, 0);

      if (d.isSelf) {
        g.save();
        g.strokeStyle = "#fb7299";
        g.fillStyle = "rgba(251, 114, 153, 0.22)";
        g.lineWidth = 1.6;
        const rx = 2;
        const ry = 2;
        const rw = textWidth + (padX - 2) * 2;
        const rh = textHeight + (padY - 2) * 2;
        if (g.roundRect) {
          g.beginPath();
          g.roundRect(rx, ry, rw, rh, 6);
          g.fill();
          g.stroke();
        } else {
          g.fillRect(rx, ry, rw, rh);
          g.strokeRect(rx, ry, rw, rh);
        }
        g.restore();
      }

      if (spec.dropAlpha > 0) {
        g.save();
        g.globalAlpha = spec.dropAlpha;
        g.drawImage(this.scratchCanvas, 0, 0, pixW, pixH, spec.dropX, spec.dropY, spriteW, spriteH);
        g.restore();
      }

      g.save();
      g.globalAlpha = spec.mainAlpha;
      g.drawImage(this.scratchCanvas, 0, 0, pixW, pixH, 0, 0, spriteW, spriteH);
      g.restore();

      g.globalAlpha = 1.0;
      g.font = fontStr;
      g.textBaseline = "top";
      g.fillStyle = d.color;
      g.fillText(d.text, padX, padY);

      d.fontSize = fontSize;
      d.fontStr = fontStr;
      d.strokePad = strokePad;
      d.width = textWidth;
      d.boxHeight = textHeight + strokePad * 2;
      d.padX = padX;
      d.padY = padY;
      d.spriteW = spriteW;
      d.spriteH = spriteH;
      d.sprite = sprite;
    },

    rebuildSprites() {
      const w = this.viewW || stage.clientWidth;
      for (const d of this.activeScroll) {
        this.buildSprite(d);
      }
      for (const d of this.activeReverse) {
        this.buildSprite(d);
      }
      for (const f of this.activeFixed) {
        this.buildSprite(f);
        if (w > 0) f.x = Math.max(10, (w - f.width) / 2);
      }
      this.needsStaticRedraw = this.activeScroll.length > 0 || this.activeReverse.length > 0 || this.activeFixed.length > 0
        || (this.advancedEnabled && (this.mode7Items.length > 0 || this.basItems.length > 0));
    },

    setItems(list) {
      const raw = Array.isArray(list) ? list : [];
      const normal = [];
      const mode7 = [];
      const bas = [];
      let mode8 = 0;

      for (const item of raw) {
        if (!item) continue;
        const m = Number(item.m) || 1;
        if (m === 7) {
          const parsed = parseMode7Item(item);
          if (parsed) mode7.push(parsed);
        } else if (m === 9) {
          const parsedObjs = parseBasScript(item);
          for (const obj of parsedObjs) bas.push(obj);
        } else if (m === 8) {
          mode8++;
        } else if (item.text) {
          normal.push(item);
        }
      }

      normal.sort((a, b) => (a.t || 0) - (b.t || 0));
      mode7.sort((a, b) => a.t - b.t);
      bas.sort((a, b) => a.t - b.t);

      this.items = normal;
      this.mode7Items = mode7;
      this.basItems = bas;
      this.mode8Count = mode8;
      this.reset(video.currentTime || 0);
      if (this.advancedEnabled && (mode7.length > 0 || bas.length > 0)) {
        this.needsStaticRedraw = true;
      }
    },

    reset(currentTime) {
      this.activeScroll = [];
      this.activeReverse = [];
      this.activeFixed = [];
      // Binary search cursor to currentTime
      let lo = 0;
      let hi = this.items.length;
      while (lo < hi) {
        const mid = (lo + hi) >> 1;
        if (this.items[mid].t < currentTime) lo = mid + 1;
        else hi = mid;
      }
      this.cursor = lo;
      this.clearCanvas();
      if (this.advancedEnabled && (this.mode7Items.length > 0 || this.basItems.length > 0)) {
        this.needsStaticRedraw = true;
      }
    },

    resize() {
      const dpr = window.devicePixelRatio || 1;
      const w = stage.clientWidth;
      const h = stage.clientHeight;
      if (w <= 0 || h <= 0) return;
      const targetW = Math.floor(w * dpr);
      const targetH = Math.floor(h * dpr);
      const dprChanged = this.dpr !== dpr;
      if (canvas.width !== targetW || canvas.height !== targetH || this.viewW !== w || this.viewH !== h || dprChanged) {
        this.viewW = w;
        this.viewH = h;
        this.dpr = dpr;
        canvas.width = targetW;
        canvas.height = targetH;
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        this.canvasHasContent = false;
        if (dprChanged) {
          this.rebuildSprites();
        } else {
          for (const f of this.activeFixed) {
            f.x = Math.max(10, (w - f.width) / 2);
          }
          this.needsStaticRedraw = this.activeScroll.length > 0 || this.activeReverse.length > 0 || this.activeFixed.length > 0
            || (this.advancedEnabled && (this.mode7Items.length > 0 || this.basItems.length > 0));
        }
      }
    },

    clearCanvas() {
      if (!this.canvasHasContent) return;
      ctx.clearRect(0, 0, this.viewW || stage.clientWidth, this.viewH || stage.clientHeight);
      this.canvasHasContent = false;
      this.needsStaticRedraw = false;
    },

    spawn(item) {
      const w = this.viewW || stage.clientWidth;
      const h = this.viewH || stage.clientHeight;
      if (w <= 0 || h <= 0 || !item || !item.text) return;

      const rawSize = Number(item.s) || 25;
      const fontSize = Math.round(clamp(rawSize * 0.88 * this.scale, 14, 44));
      const fontStr = `700 ${fontSize}px ${DM_FONT_STACK}`;
      ctx.font = fontStr;
      const textWidth = Math.ceil(ctx.measureText(item.text).width);
      const spec = this.getStrokeSpec(fontSize);
      const strokePad = Math.ceil(Math.max(2, spec.strokeWidth * 0.55));
      const boxHeight = Math.ceil(fontSize * 1.24) + strokePad * 2;
      const gapY = Math.max(6, Math.round(fontSize * 0.24));
      const gapX = Math.max(28, Math.round(fontSize * 1.1));

      const areaTop = 12;
      const areaBottom = Math.min(h - 52, Math.max(areaTop + boxHeight, Math.floor(h * this.areaRatio)));
      const color = item.c || "#FFFFFF";
      const isDark = isDarkHexColor(color);

      if (item.m === 4 || item.m === 5) {
        // Top (5) or bottom (4) fixed: exact vertical-interval placement prevents mixed-size overlap
        const isBottom = item.m === 4;
        const blocked = [];
        for (const f of this.activeFixed) {
          if (f.isBottom !== isBottom) continue;
          const pad = Math.max(gapY, f.gapY);
          blocked.push([f.y - pad, f.y + f.boxHeight + pad]);
        }

        const bottomMargin = subtitleEngine.hasVisibleBottomCue ? 116 : 56;
        const y = isBottom
          ? findFreeVerticalSlot(blocked, areaTop, Math.max(areaTop + boxHeight, h - bottomMargin), boxHeight, true)
          : findFreeVerticalSlot(blocked, areaTop, areaBottom, boxHeight, false);
        if (y < 0) return;

        const entry = {
          text: item.text,
          rawSize,
          color,
          isDark,
          fontSize,
          fontStr,
          strokePad,
          boxHeight,
          gapY,
          width: textWidth,
          x: Math.max(10, (w - textWidth) / 2),
          y,
          isBottom,
          isSelf: Boolean(item.self),
          ttl: 4.0
        };
        this.buildSprite(entry);
        entry.x = Math.max(10, (w - entry.width) / 2);
        this.activeFixed.push(entry);
        return;
      }

      // Reverse scrolling danmaku (Mode 6: Left -> Right)
      if (item.m === 6) {
        const baseSpeed = (w + textWidth) / 8.5;
        const speedScale = clamp(this.speedScale || 1.0, 0.5, 2.0);
        const speed = baseSpeed * speedScale;
        const spawnX = -textWidth - 10;
        const blocked = [];
        for (const d of this.activeReverse) {
          const horizGap = Math.max(gapX, d.gapX);
          let horizConflict = d.x - horizGap < 0;
          if (!horizConflict) {
            const prevSpeed = Math.max(1, (d.baseSpeed || d.speed) * speedScale);
            const timePrevExit = (w - (d.x - horizGap)) / prevSpeed;
            const timeNewReachRight = (w - spawnX) / Math.max(1, speed);
            if (timeNewReachRight < timePrevExit) horizConflict = true;
          }
          if (horizConflict) {
            const pad = Math.max(gapY, d.gapY);
            blocked.push([d.y - pad, d.y + d.boxHeight + pad]);
          }
        }
        const y = findFreeVerticalSlot(blocked, areaTop, areaBottom, boxHeight, false);
        if (y < 0) return;
        const entry = {
          text: item.text,
          rawSize,
          color,
          isDark,
          fontSize,
          fontStr,
          strokePad,
          boxHeight,
          gapY,
          gapX,
          width: textWidth,
          x: spawnX,
          y,
          baseSpeed,
          speed,
          isSelf: Boolean(item.self)
        };
        this.buildSprite(entry);
        this.activeReverse.push(entry);
        return;
      }

      // Scrolling danmaku: find all active items that would horizontally collide or be caught up
      const baseSpeed = (w + textWidth) / 8.5; // pixels/sec at 1.0x speed
      const speedScale = clamp(this.speedScale || 1.0, 0.5, 2.0);
      const speed = baseSpeed * speedScale;
      const spawnX = w + 10;
      const blocked = [];
      for (const d of this.activeScroll) {
        const horizGap = Math.max(gapX, d.gapX);
        const tailX = d.x + d.width + horizGap;
        let horizConflict = tailX > w;
        if (!horizConflict) {
          const prevSpeed = Math.max(1, (d.baseSpeed || d.speed) * speedScale);
          const timePrevExit = (d.x + d.width + horizGap) / prevSpeed;
          const timeNewReachLeft = spawnX / Math.max(1, speed);
          if (timeNewReachLeft < timePrevExit) {
            horizConflict = true;
          }
        }
        if (horizConflict) {
          const pad = Math.max(gapY, d.gapY);
          blocked.push([d.y - pad, d.y + d.boxHeight + pad]);
        }
      }

      const y = findFreeVerticalSlot(blocked, areaTop, areaBottom, boxHeight, false);
      if (y < 0) return;

      const entry = {
        text: item.text,
        rawSize,
        color,
        isDark,
        fontSize,
        fontStr,
        strokePad,
        boxHeight,
        gapY,
        gapX,
        width: textWidth,
        x: spawnX,
        y,
        baseSpeed,
        speed,
        isSelf: Boolean(item.self)
      };
      this.buildSprite(entry);
      this.activeScroll.push(entry);
    },

    drawItem(d) {
      if (!d.sprite) this.buildSprite(d);
      const drawX = Math.round(d.x - d.padX);
      const drawY = Math.round(d.y + d.strokePad - d.padY);
      ctx.drawImage(d.sprite, drawX, drawY, d.spriteW, d.spriteH);
    },

    spawnSelf(text, color = "#FFFFFF") {
      if (!text) return;
      this.spawn({ text, c: color, s: 25, m: 1, self: true });
      this.needsStaticRedraw = true;
    },

    spawnLive(text, color = "#FFFFFF", isSelf = false) {
      if (!text || !this.enabled || audioOnlyMode) return;
      this.spawn({ text, c: color, s: 24, m: 1, self: isSelf });
      this.needsStaticRedraw = true;
    },

    drawMode7Item(entry, elapsed, w, h) {
      const u = clamp(elapsed / entry.lifetime, 0, 1);
      const alpha = clamp(entry.alphaStart + (entry.alphaEnd - entry.alphaStart) * u, 0, 1);
      if (alpha <= 0.005) return;

      let m = 0;
      if (elapsed > entry.moveDelay) {
        const rawM = entry.moveDuration > 0 ? clamp((elapsed - entry.moveDelay) / entry.moveDuration, 0, 1) : 1;
        m = entry.linear ? rawM : (1 - (1 - rawM) * (1 - rawM));
      }

      let x, y;
      if (entry.path) {
        const [px, py] = sampleMode7Path(entry.path, m);
        x = entry.relative ? px * w : px * (w / 682);
        y = entry.relative ? py * h : py * (h / 438);
      } else {
        const sx = entry.relative ? entry.startX * w : entry.startX * (w / 682);
        const sy = entry.relative ? entry.startY * h : entry.startY * (h / 438);
        const ex = entry.relative ? entry.endX * w : entry.endX * (w / 682);
        const ey = entry.relative ? entry.endY * h : entry.endY * (h / 438);
        x = sx + (ex - sx) * m;
        y = sy + (ey - sy) * m;
      }

      const stageScale = clamp(h / 438, 0.55, 2.4);
      const fontSize = Math.round(clamp(entry.rawSize * stageScale, 10, 160));
      const family = entry.fontFamily ? `"${entry.fontFamily}", ${DM_FONT_STACK}` : DM_FONT_STACK;

      ctx.save();
      ctx.globalAlpha = alpha;
      ctx.translate(x, y);
      if (entry.rotateZ) ctx.rotate((entry.rotateZ * Math.PI) / 180);
      if (entry.rotateY) ctx.scale(Math.cos((entry.rotateY * Math.PI) / 180), 1);
      ctx.font = `700 ${fontSize}px ${family}`;
      ctx.textBaseline = "top";
      ctx.lineJoin = "round";
      ctx.lineCap = "round";

      const lineHeight = fontSize * 1.18;
      const strokeColor = isDarkHexColor(entry.color) ? "#FFFFFF" : "#000000";
      for (let i = 0; i < entry.lines.length; i++) {
        const line = entry.lines[i];
        const ly = i * lineHeight;
        if (entry.outline) {
          ctx.lineWidth = Math.max(1.8, fontSize * 0.08);
          ctx.strokeStyle = strokeColor;
          ctx.strokeText(line, 0, ly);
        }
        ctx.fillStyle = entry.color;
        ctx.fillText(line, 0, ly);
      }
      ctx.restore();
    },

    drawBasItem(obj, elapsed, w, h) {
      const s = evalBasObject(obj, elapsed, w, h);
      const alpha = clamp(s.alpha, 0, 1);
      if (alpha <= 0.005) return;

      ctx.save();
      ctx.globalAlpha = alpha;
      ctx.translate(s.x, s.y);
      if (s.rotateZ) ctx.rotate((s.rotateZ * Math.PI) / 180);
      const scaleX = s.scale * (s.rotateY ? Math.cos((s.rotateY * Math.PI) / 180) : 1);
      const scaleY = s.scale * (s.rotateX ? Math.cos((s.rotateX * Math.PI) / 180) : 1);
      if (scaleX !== 1 || scaleY !== 1) ctx.scale(scaleX, scaleY);

      if (obj.kind === "path" && obj.path2d) {
        if (s.fillAlpha > 0) {
          ctx.save();
          ctx.globalAlpha = alpha * s.fillAlpha;
          ctx.fillStyle = s.fillColor;
          ctx.fill(obj.path2d);
          ctx.restore();
        }
        if (s.borderWidth > 0 && s.borderAlpha > 0) {
          ctx.save();
          ctx.globalAlpha = alpha * s.borderAlpha;
          ctx.strokeStyle = s.borderColor;
          ctx.lineWidth = s.borderWidth;
          ctx.stroke(obj.path2d);
          ctx.restore();
        }
        ctx.restore();
        return;
      }

      const content = s.content;
      if (!content) {
        ctx.restore();
        return;
      }

      const fontSize = clamp(s.fontSize, 10, 180);
      const family = s.fontFamily ? `"${s.fontFamily}", ${DM_FONT_STACK}` : DM_FONT_STACK;
      const weight = s.bold ? "700" : "500";
      ctx.font = `${weight} ${fontSize}px ${family}`;
      ctx.textBaseline = "top";
      ctx.lineJoin = "round";
      ctx.lineCap = "round";

      const lines = content.split("\n");
      const lineHeight = fontSize * 1.22;
      let maxW = 0;
      for (const l of lines) maxW = Math.max(maxW, ctx.measureText(l).width);
      const totalH = lines.length * lineHeight;

      if (obj.kind === "button") {
        const padX = Math.max(10, fontSize * 0.55);
        const padY = Math.max(5, fontSize * 0.28);
        const bw = maxW + padX * 2;
        const bh = totalH + padY * 2;
        const ox = -s.anchorX * bw;
        const oy = -s.anchorY * bh;
        ctx.fillStyle = s.fillColor;
        ctx.globalAlpha = alpha * clamp(s.fillAlpha, 0.25, 1);
        if (ctx.roundRect) {
          ctx.beginPath();
          ctx.roundRect(ox, oy, bw, bh, 8);
          ctx.fill();
        } else {
          ctx.fillRect(ox, oy, bw, bh);
        }
        ctx.globalAlpha = alpha;
        ctx.fillStyle = s.color;
        for (let i = 0; i < lines.length; i++) {
          ctx.fillText(lines[i], ox + padX, oy + padY + i * lineHeight);
        }
        ctx.restore();
        return;
      }

      const ox = -s.anchorX * maxW;
      const oy = -s.anchorY * totalH;
      if (s.textShadow) {
        ctx.shadowColor = "rgba(0, 0, 0, 0.72)";
        ctx.shadowBlur = Math.max(2, fontSize * 0.1);
        ctx.shadowOffsetX = 1;
        ctx.shadowOffsetY = 1;
      }
      for (let i = 0; i < lines.length; i++) {
        const ly = oy + i * lineHeight;
        if (s.strokeWidth > 0) {
          ctx.lineWidth = Math.max(1, s.strokeWidth * 2);
          ctx.strokeStyle = s.strokeColor;
          ctx.strokeText(lines[i], ox, ly);
        }
        ctx.fillStyle = s.color;
        ctx.fillText(lines[i], ox, ly);
      }
      ctx.restore();
    },

    tick(nowMs) {
      requestAnimationFrame((t) => this.tick(t));
      const dt = this.lastFrameMs ? Math.min(0.1, (nowMs - this.lastFrameMs) / 1000) : 0.016;
      this.lastFrameMs = nowMs;

      const cur = video.currentTime || 0;
      subtitleEngine.renderAt(cur);

      if (!this.enabled || audioOnlyMode) {
        this.clearCanvas();
        return;
      }

      const playing = !video.paused && !video.ended;

      if (playing) {
        // Spawn new items up to current playhead
        let spawnedThisFrame = 0;
        while (this.cursor < this.items.length && this.items[this.cursor].t <= cur) {
          const item = this.items[this.cursor++];
          if (cur - item.t < 1.2 && spawnedThisFrame < 12) {
            this.spawn(item);
            spawnedThisFrame++;
          }
        }
      }

      // Collect deterministic active Mode 7 & Mode 9 BAS advanced danmaku at current timestamp
      const activeMode7 = [];
      const activeBas = [];
      if (this.advancedEnabled) {
        for (let i = 0; i < this.mode7Items.length; i++) {
          const m7 = this.mode7Items[i];
          if (m7.t > cur) break;
          if (m7.endT >= cur) activeMode7.push(m7);
        }
        for (let i = 0; i < this.basItems.length; i++) {
          const b = this.basItems[i];
          if (b.t > cur) break;
          if (b.endT >= cur) activeBas.push(b);
        }
      }

      const hasItems = this.activeScroll.length > 0 || this.activeReverse.length > 0 || this.activeFixed.length > 0
        || activeMode7.length > 0 || activeBas.length > 0;
      if (!hasItems) {
        this.clearCanvas();
        return;
      }

      // When paused and nothing changed, avoid redrawing the identical frame over the video surface
      if (!playing && !this.needsStaticRedraw) {
        return;
      }
      this.needsStaticRedraw = false;

      if (this.viewW <= 0 || this.viewH <= 0) this.resize();
      const w = this.viewW || stage.clientWidth;
      const h = this.viewH || stage.clientHeight;
      ctx.clearRect(0, 0, w, h);

      const speedScale = clamp(this.speedScale || 1.0, 0.5, 2.0);
      for (let i = this.activeScroll.length - 1; i >= 0; i--) {
        const d = this.activeScroll[i];
        if (playing) d.x -= (d.baseSpeed || d.speed) * speedScale * dt * (video.playbackRate || 1);
        if (d.x + d.width < -16) {
          this.activeScroll.splice(i, 1);
          continue;
        }
        this.drawItem(d);
      }

      for (let i = this.activeReverse.length - 1; i >= 0; i--) {
        const d = this.activeReverse[i];
        if (playing) d.x += (d.baseSpeed || d.speed) * speedScale * dt * (video.playbackRate || 1);
        if (d.x > w + 16) {
          this.activeReverse.splice(i, 1);
          continue;
        }
        this.drawItem(d);
      }

      for (let i = this.activeFixed.length - 1; i >= 0; i--) {
        const f = this.activeFixed[i];
        if (playing) f.ttl -= dt;
        if (f.ttl <= 0) {
          this.activeFixed.splice(i, 1);
          continue;
        }
        this.drawItem(f);
      }

      for (let i = 0; i < activeMode7.length; i++) {
        this.drawMode7Item(activeMode7[i], cur - activeMode7[i].t, w, h);
      }

      if (activeBas.length > 1) {
        activeBas.sort((a, b) => (Number(a.props.zIndex) || 0) - (Number(b.props.zIndex) || 0));
      }
      for (let i = 0; i < activeBas.length; i++) {
        this.drawBasItem(activeBas[i], cur - activeBas[i].t, w, h);
      }

      this.canvasHasContent = this.activeScroll.length > 0 || this.activeReverse.length > 0 || this.activeFixed.length > 0
        || activeMode7.length > 0 || activeBas.length > 0;
    }
  };

  // =========================================================================
  // 2B. CC / AI Subtitle Engine & Hardware Rendering Stats Panel
  // =========================================================================

  const subtitleEngine = {
    enabled: true,
    scale: 1.0,
    bgOpacity: 0.62,
    tracks: [],
    isLoggedIn: false,
    activeTrackKey: null,
    lastSelectedTrackKey: null,
    cueCache: new Map(),
    activeCues: [],
    lastRenderSignature: "",
    hasVisibleBottomCue: false,

    trackKey(track) {
      if (!track) return "";
      return String(track.id || track.lan || track.subtitleUrl || "");
    },

    applyStyle() {
      if (!subtitleLayer) return;
      subtitleLayer.style.setProperty("--sub-scale", String(clamp(this.scale, 0.7, 1.6)));
      subtitleLayer.style.setProperty("--sub-bg-alpha", String(clamp(this.bgOpacity, 0, 0.95)));
      if (subScale) subScale.value = String(this.scale);
      if (subScaleVal) subScaleVal.textContent = `${Number(this.scale).toFixed(1)}x`;
      if (subBgOpacity) subBgOpacity.value = String(this.bgOpacity);
      if (subBgVal) subBgVal.textContent = `${Math.round(this.bgOpacity * 100)}%`;
    },

    clear() {
      this.tracks = [];
      this.activeTrackKey = null;
      this.activeCues = [];
      this.cueCache.clear();
      this.lastRenderSignature = "";
      this.hasVisibleBottomCue = false;
      if (subtitleTop) subtitleTop.textContent = "";
      if (subtitleBottom) subtitleBottom.textContent = "";
      if (subtitleLayer) subtitleLayer.classList.add("hidden");
      this.renderTrackMenu();
    },

    pickPreferredTrack(tracks) {
      if (!Array.isArray(tracks) || tracks.length === 0) return null;
      if (this.lastSelectedTrackKey) {
        const prev = tracks.find((t) => this.trackKey(t) === this.lastSelectedTrackKey || t.lan === this.lastSelectedTrackKey);
        if (prev) return prev;
      }
      const manualZh = tracks.find((t) => !t.isAi && /^zh(?:[-_]|$)/i.test(t.lan || ""));
      if (manualZh) return manualZh;
      const aiZh = tracks.find((t) => /^ai-zh/i.test(t.lan || ""));
      if (aiZh) return aiZh;
      return tracks[0];
    },

    setTracks(tracks, isLoggedIn = false) {
      this.tracks = Array.isArray(tracks) ? tracks.filter((t) => t && t.subtitleUrl) : [];
      this.isLoggedIn = Boolean(isLoggedIn);
      this.cueCache.clear();
      this.activeCues = [];
      this.activeTrackKey = null;
      this.lastRenderSignature = "";
      this.hasVisibleBottomCue = false;
      if (subtitleTop) subtitleTop.textContent = "";
      if (subtitleBottom) subtitleBottom.textContent = "";

      if (this.tracks.length > 0 && this.enabled) {
        const chosen = this.pickPreferredTrack(this.tracks);
        if (chosen) {
          this.selectTrack(chosen, { persist: false, showToast: false });
          return;
        }
      }
      this.renderTrackMenu();
      this.renderAt(video.currentTime || 0, true);
    },

    selectTrack(track, { persist = true, showToast = false } = {}) {
      if (!track) {
        this.activeTrackKey = null;
        this.activeCues = [];
        this.enabled = false;
        this.renderTrackMenu();
        this.renderAt(video.currentTime || 0, true);
        if (persist) postToHost("settingsChanged", { subtitleEnabled: false });
        if (showToast) showOsd("字幕：关");
        return;
      }

      const key = this.trackKey(track);
      this.activeTrackKey = key;
      this.lastSelectedTrackKey = track.lan || key;
      this.enabled = true;
      if (persist) postToHost("settingsChanged", { subtitleEnabled: true });
      if (showToast) showOsd(`字幕：${track.lanDoc || track.lan || "已开启"}`);

      if (this.cueCache.has(key)) {
        this.activeCues = this.cueCache.get(key) || [];
        this.renderTrackMenu();
        this.renderAt(video.currentTime || 0, true);
        return;
      }

      this.activeCues = [];
      this.renderTrackMenu();
      this.renderAt(video.currentTime || 0, true);
      postToHost("selectSubtitle", {
        trackId: key,
        url: track.subtitleUrl,
        lan: track.lan || ""
      });
    },

    setCues(trackId, cues) {
      const key = String(trackId || "");
      const list = Array.isArray(cues) ? cues : [];
      if (key) this.cueCache.set(key, list);
      if (this.activeTrackKey === key) {
        this.activeCues = list;
        this.renderAt(video.currentTime || 0, true);
      }
    },

    toggle(showToast = true) {
      if (isLiveMode) return;
      if (this.tracks.length === 0) {
        if (showToast) showOsd(this.isLoggedIn ? "当前视频暂无字幕" : "当前视频暂无字幕（AI 字幕需登录获取）");
        return;
      }
      if (this.activeTrackKey) {
        this.selectTrack(null, { persist: true, showToast });
      } else {
        const chosen = this.pickPreferredTrack(this.tracks);
        if (chosen) this.selectTrack(chosen, { persist: true, showToast });
      }
    },

    activeTrackLabel() {
      if (!this.tracks.length) return "当前视频无字幕";
      if (!this.activeTrackKey) return "已关闭";
      const t = this.tracks.find((x) => this.trackKey(x) === this.activeTrackKey);
      return t ? `${t.lanDoc || t.lan}${t.isAi ? " (AI)" : ""}` : "已开启";
    },

    renderTrackMenu() {
      if (btnSubtitle) {
        const active = Boolean(this.activeTrackKey) && this.tracks.length > 0;
        btnSubtitle.classList.toggle("active", active);
        btnSubtitle.title = this.tracks.length > 0
          ? `字幕：${this.activeTrackLabel()} (C)`
          : "字幕：当前视频暂无字幕 (C)";
      }
      if (subTrackCount) {
        subTrackCount.textContent = this.tracks.length ? `${this.tracks.length} 轨` : "无";
      }
      if (!subtitleTrackList) return;
      subtitleTrackList.textContent = "";

      if (this.tracks.length === 0) {
        if (subtitleEmptyHint) {
          subtitleEmptyHint.textContent = this.isLoggedIn
            ? "当前视频暂无 CC 或 AI 字幕"
            : "当前视频暂无可用字幕（部分 AI 自动字幕需登录 B 站账号后获取）";
          subtitleEmptyHint.classList.remove("hidden");
        }
        return;
      }

      if (subtitleEmptyHint) subtitleEmptyHint.classList.add("hidden");

      const offBtn = document.createElement("button");
      offBtn.type = "button";
      offBtn.className = "sub-track-item" + (!this.activeTrackKey ? " active" : "");
      offBtn.textContent = "关闭字幕";
      offBtn.addEventListener("click", () => {
        this.selectTrack(null, { persist: true, showToast: true });
        closeAllMenus();
      });
      subtitleTrackList.appendChild(offBtn);

      for (const track of this.tracks) {
        const key = this.trackKey(track);
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "sub-track-item" + (this.activeTrackKey === key ? " active" : "");
        const label = document.createElement("span");
        label.textContent = track.lanDoc || track.lan || "字幕";
        btn.appendChild(label);
        if (track.isAi) {
          const badge = document.createElement("span");
          badge.className = "sub-ai-badge";
          badge.textContent = "AI";
          btn.appendChild(badge);
        }
        btn.addEventListener("click", () => {
          this.selectTrack(track, { persist: true, showToast: true });
          closeAllMenus();
        });
        subtitleTrackList.appendChild(btn);
      }
    },

    renderAt(currentTime, force = false) {
      if (!subtitleLayer || !subtitleTop || !subtitleBottom) return;
      if (isLiveMode || audioOnlyMode || !this.activeTrackKey || this.activeCues.length === 0) {
        if (force || this.lastRenderSignature !== "") {
          this.lastRenderSignature = "";
          this.hasVisibleBottomCue = false;
          subtitleTop.textContent = "";
          subtitleBottom.textContent = "";
          subtitleLayer.classList.add("hidden");
        }
        return;
      }

      const topLines = [];
      const bottomLines = [];
      for (let i = 0; i < this.activeCues.length; i++) {
        const c = this.activeCues[i];
        if (c.from > currentTime) break;
        if (c.to >= currentTime) {
          if (c.location >= 7 && c.location <= 9) topLines.push(c.content);
          else bottomLines.push(c.content);
        }
      }

      const sig = topLines.join("\u0001") + "\u0002" + bottomLines.join("\u0001");
      if (!force && sig === this.lastRenderSignature) return;
      this.lastRenderSignature = sig;
      this.hasVisibleBottomCue = bottomLines.length > 0;

      if (topLines.length === 0 && bottomLines.length === 0) {
        subtitleTop.textContent = "";
        subtitleBottom.textContent = "";
        subtitleLayer.classList.add("hidden");
        return;
      }

      subtitleTop.textContent = "";
      for (const text of topLines) {
        const div = document.createElement("div");
        div.className = "subtitle-cue";
        div.textContent = text;
        subtitleTop.appendChild(div);
      }
      subtitleBottom.textContent = "";
      for (const text of bottomLines) {
        const div = document.createElement("div");
        div.className = "subtitle-cue";
        div.textContent = text;
        subtitleBottom.appendChild(div);
      }
      subtitleLayer.classList.remove("hidden");
    }
  };

  let cachedGpuRenderer = null;
  let cachedDecodeStatus = "检测中...";
  let statsTimer = null;

  function detectGpuRenderer() {
    if (cachedGpuRenderer !== null) return cachedGpuRenderer;
    try {
      const c = document.createElement("canvas");
      const gl = c.getContext("webgl2") || c.getContext("webgl");
      if (gl) {
        const ext = gl.getExtension("WEBGL_debug_renderer_info");
        const raw = ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
        cachedGpuRenderer = String(raw || "未知渲染器");
        try { gl.getExtension("WEBGL_lose_context")?.loseContext(); } catch {}
      } else {
        cachedGpuRenderer = "软件渲染 / WebGL 不可用";
      }
    } catch {
      cachedGpuRenderer = "无法检测";
    }
    return cachedGpuRenderer;
  }

  function isSoftwareGpuRenderer(name) {
    return /SwiftShader|Microsoft Basic Render|llvmpipe|Software/i.test(name || "");
  }

  function formatCodecName(meta) {
    if (!meta) return "待加载";
    const id = meta.codecId;
    const raw = meta.codecs || "";
    const label = id === 13 || /^av01/i.test(raw) ? "AV1"
      : id === 12 || /^(hev1|hvc1)/i.test(raw) ? "H.265 (HEVC)"
      : "H.264 (AVC)";
    return raw ? `${label} (${raw})` : label;
  }

  async function probeActiveStreamDecode() {
    if (!activeStreamMeta || !navigator.mediaCapabilities?.decodingInfo) {
      cachedDecodeStatus = "跟随浏览器/显卡默认硬解";
      return;
    }
    const rawVideoCodec = (activeStreamMeta.codecs || "").split(",")[0].trim();
    const ct = rawVideoCodec
      ? `${activeStreamMeta.mimeType || "video/mp4"}; codecs="${rawVideoCodec}"`
      : (activeStreamMeta.mimeType || "video/mp4");
    try {
      const info = await navigator.mediaCapabilities.decodingInfo({
        type: "media-source",
        video: {
          contentType: ct,
          width: video.videoWidth || 1920,
          height: video.videoHeight || 1080,
          bitrate: 8000000,
          framerate: 60
        }
      });
      if (!info.supported) cachedDecodeStatus = "浏览器报告不支持此流";
      else if (info.powerEfficient) cachedDecodeStatus = "GPU 硬件解码（高效）";
      else cachedDecodeStatus = "常规解码（可能为 CPU 软解）";
    } catch {
      cachedDecodeStatus = "跟随浏览器/显卡默认硬解";
    }
    if (statsPanel && !statsPanel.classList.contains("hidden")) renderStatsPanel();
  }

  function renderStatsPanel() {
    if (!statsList) return;
    const gpu = detectGpuRenderer();
    const hwGpu = !isSoftwareGpuRenderer(gpu);
    const q = video.getVideoPlaybackQuality ? video.getVideoPlaybackQuality() : null;
    const decoded = q ? q.totalVideoFrames : 0;
    const dropped = q ? q.droppedVideoFrames : 0;
    const vw = video.videoWidth || 0;
    const vh = video.videoHeight || 0;
    const rows = [
      ["GPU 渲染", gpu, hwGpu ? "stats-ok" : "stats-warn"],
      ["视频解码", cachedDecodeStatus, cachedDecodeStatus.includes("硬件") ? "stats-ok" : ""],
      ["视频编码", formatCodecName(activeStreamMeta), ""],
      ["画面分辨率", vw > 0 ? `${vw} × ${vh} · ${activeStreamMeta?.mode || "HTML5"}` : "加载中", ""],
      ["帧渲染质量", `已解码 ${decoded} 帧 / 丢帧 ${dropped}`, dropped > 20 ? "stats-warn" : ""],
      ["弹幕装填", `普通 ${dmEngine.items.length} · 高级 ${dmEngine.mode7Items.length} · BAS ${dmEngine.basItems.length}`, ""],
      ["字幕状态", subtitleEngine.activeTrackLabel(), ""]
    ];
    statsList.textContent = "";
    for (const [label, value, cls] of rows) {
      const dt = document.createElement("dt");
      dt.textContent = label;
      const dd = document.createElement("dd");
      dd.textContent = value;
      if (cls) dd.className = cls;
      statsList.append(dt, dd);
    }
  }

  function toggleStatsPanel(forceOpen = null) {
    if (!statsPanel) return;
    const willOpen = forceOpen === null ? statsPanel.classList.contains("hidden") : Boolean(forceOpen);
    statsPanel.classList.toggle("hidden", !willOpen);
    clearInterval(statsTimer);
    statsTimer = null;
    if (willOpen) {
      probeActiveStreamDecode();
      renderStatsPanel();
      statsTimer = setInterval(renderStatsPanel, 600);
    }
  }

  if (btnCloseStats) {
    btnCloseStats.addEventListener("click", (e) => {
      e.stopPropagation();
      toggleStatsPanel(false);
    });
  }
  if (btnToggleStats) {
    btnToggleStats.addEventListener("click", (e) => {
      e.stopPropagation();
      closeAllMenus();
      toggleStatsPanel(true);
    });
  }

  subtitleEngine.applyStyle();

  dmEngine.syncOpacity();

  function onStageResize() {
    syncResponsiveControls();
    dmEngine.resize();
  }

  onStageResize();
  if (typeof ResizeObserver !== "undefined") {
    new ResizeObserver(onStageResize).observe(stage);
  }
  window.addEventListener("resize", onStageResize);
  requestAnimationFrame((t) => dmEngine.tick(t));

  // =========================================================================
  // 3. Player UI Wiring & Host Bridge
  // =========================================================================

  function renderQualityMenu(qualities, currentQuality) {
    qualityMenu.innerHTML = "";
    let currentLabel = "清晰度";
    for (const q of qualities || []) {
      const div = document.createElement("div");
      div.className = "menu-item";
      if (q.id === currentQuality) {
        div.classList.add("active");
        currentLabel = q.label;
      }
      if (!q.available) div.classList.add("disabled");
      div.textContent = q.label;
      if (q.available) {
        div.addEventListener("click", () => {
          closeAllMenus();
          if (q.id !== currentQuality) {
            postToHost("qualityChange", { qualityId: q.id, currentTime: video.currentTime || 0 });
          }
        });
      }
      qualityMenu.appendChild(div);
    }
    btnQuality.textContent = currentLabel;
    btnQuality.title = "清晰度：" + currentLabel;
  }

  function syncPlaylistNav(nav = playlistNav) {
    playlistNav = nav;
    const visible = nav.visible && !isLiveMode && !stage.classList.contains("mini-mode");
    for (const [button, label, enabled, title] of [
      [btnPrevEp, "上一集", nav.hasPrev, nav.prevTitle],
      [btnNextEp, "下一集", nav.hasNext, nav.nextTitle]
    ]) {
      button.classList.toggle("hidden", !visible);
      button.disabled = !visible || !enabled;
      button.title = enabled && title ? label + "：" + title : label;
    }
    syncResponsiveControls();
  }

  function changeEpisode(direction) {
    const prev = direction < 0;
    if ((prev ? btnPrevEp : btnNextEp).disabled) return;
    hideEndOverlay();
    cancelHolds();
    postToHost(prev ? "playPrevEpisode" : "playNextEpisode");
  }

  btnPrevEp.addEventListener("click", () => changeEpisode(-1));
  btnNextEp.addEventListener("click", () => changeEpisode(1));

  function stopAllSessions() {
    cancelHolds();
    closeAllMenus();
    shortcutHelp.close();
    syncPlaylistNav({});
    if (activeDashController) {
      activeDashController.destroy();
      activeDashController = null;
    }
    if (activeLiveController) {
      activeLiveController.destroy();
      activeLiveController = null;
    }
    video.pause();
    video.removeAttribute("src");
    video.load();
    lastReportedVideoW = 0;
    lastReportedVideoH = 0;
  }

  function flushSettingsPersist() {
    clearTimeout(settingsPersistTimer);
    settingsPersistTimer = null;
    if (!pendingSettingsPatch) return;
    const patch = pendingSettingsPatch;
    pendingSettingsPatch = null;
    postToHost("settingsChanged", patch);
  }

  function queueSettingsPersist(patch, immediate = false) {
    if (!patch || typeof patch !== "object") return;
    pendingSettingsPatch = Object.assign(pendingSettingsPatch || {}, patch);
    if (immediate) {
      flushSettingsPersist();
      return;
    }
    clearTimeout(settingsPersistTimer);
    settingsPersistTimer = setTimeout(flushSettingsPersist, 100);
  }

  window.addEventListener("pagehide", flushSettingsPersist);
  window.addEventListener("beforeunload", flushSettingsPersist);

  function syncSpeedMenuActive(rate) {
    const label = `${Number(rate).toFixed(rate % 1 === 0 ? 1 : 2)}x`;
    btnSpeed.textContent = label;
    speedMenu.querySelectorAll(".menu-item").forEach((m) => {
      const r = parseFloat(m.dataset.rate);
      m.classList.toggle("active", Math.abs(r - rate) < 0.01);
    });
  }

  function syncLoopUI() {
    if (btnLoop) {
      btnLoop.classList.toggle("active", loopSingle);
      btnLoop.setAttribute("aria-checked", String(loopSingle));
      btnLoop.title = loopSingle
        ? "单集循环：开（播完自动从头重播，O / Shift+L）"
        : "单集循环：关 (O / Shift+L)";
    }
    syncAutoPlayUI();
  }

  function syncAutoPlayUI() {
    if (btnAutoPlay) {
      btnAutoPlay.classList.toggle("active", autoPlayNext && !loopSingle);
      btnAutoPlay.classList.toggle("overridden", autoPlayNext && loopSingle);
      btnAutoPlay.setAttribute("aria-checked", String(autoPlayNext && !loopSingle));
      btnAutoPlay.title = loopSingle
        ? "自动连播（当前已开启单集循环，点击将改为自动连播）"
        : autoPlayNext
          ? "自动连播：开（优先分P / 合集，再连播相关推荐）"
          : "自动连播：关（点击开启）";
    }
    if (endAutoPlayToggle) {
      endAutoPlayToggle.checked = autoPlayNext;
    }
  }

  function setLoopSingle(enabled, { persist = true, showToast = false } = {}) {
    loopSingle = Boolean(enabled);
    try { localStorage.setItem("bilidesk_loop_single", loopSingle ? "1" : "0"); } catch {}
    syncLoopUI();
    if (persist) {
      queueSettingsPersist({ loopSingle }, true);
    }
    if (showToast) {
      showOsd(loopSingle ? "单集循环：开" : "单集循环：关");
    }
    if (loopSingle && endOverlayVisible && !isLiveMode) {
      replayCurrentVideo();
    }
  }

  function setAutoPlayNext(enabled, { persist = true, showToast = false } = {}) {
    autoPlayNext = Boolean(enabled);
    try { localStorage.setItem("bilidesk_autoplay", autoPlayNext ? "1" : "0"); } catch {}
    syncAutoPlayUI();
    if (persist) {
      queueSettingsPersist({ autoPlayNext }, true);
    }
    if (showToast) {
      showOsd(autoPlayNext ? "自动连播：开" : "自动连播：关");
    }
    if (endOverlayVisible) {
      if (autoPlayNext && nextUpItem) {
        endCountdownCancelledByUser = false;
        startEndCountdown();
      } else {
        cancelEndCountdown(true);
      }
    }
  }

  function applyUserVolume(nextVol, nextMuted, { showToast = true, immediate = false } = {}) {
    const v = Math.round(clamp(Number.isFinite(nextVol) ? nextVol : 0.85, 0, 1) * 100) / 100;
    const m = Boolean(nextMuted);
    if (v > 0) lastNonZeroVolume = v;
    video.volume = v;
    video.muted = m;
    volumeSlider.value = String(v);
    volumeSlider.title = m || v === 0 ? "已静音" : `音量 ${Math.round(v * 100)}%`;
    syncMuteState();
    try {
      localStorage.setItem("bilidesk_volume", String(v));
      localStorage.setItem("bilidesk_muted", m ? "1" : "0");
    } catch {}
    if (showToast) {
      showOsd(m ? "已静音" : `音量 ${Math.round(v * 100)}%`);
    }
    wakeHud();
    queueSettingsPersist({ volume: v, muted: m }, immediate);
  }

  function toggleMute(showToast = true) {
    if (video.muted || video.volume === 0) {
      const restored = video.volume > 0 ? video.volume : (lastNonZeroVolume > 0 ? lastNonZeroVolume : 0.85);
      applyUserVolume(restored, false, { showToast, immediate: true });
    } else {
      applyUserVolume(video.volume, true, { showToast, immediate: true });
    }
  }

  function applySettings(s, isInitialLoad = false) {
    if (!s || typeof s !== "object") return;

    if (typeof s.volume === "number" && Number.isFinite(s.volume)) {
      const v = Math.round(clamp(s.volume, 0, 1) * 100) / 100;
      if (v > 0) lastNonZeroVolume = v;
      video.volume = v;
      volumeSlider.value = String(v);
      try { localStorage.setItem("bilidesk_volume", String(v)); } catch {}
    } else if (isInitialLoad) {
      const savedVol = parseFloat(localStorage.getItem("bilidesk_volume"));
      const v = Number.isFinite(savedVol) ? Math.round(clamp(savedVol, 0, 1) * 100) / 100 : 0.85;
      if (v > 0) lastNonZeroVolume = v;
      video.volume = v;
      volumeSlider.value = String(v);
    }

    if (typeof s.muted === "boolean") {
      video.muted = s.muted;
      try { localStorage.setItem("bilidesk_muted", s.muted ? "1" : "0"); } catch {}
    } else if (isInitialLoad) {
      video.muted = localStorage.getItem("bilidesk_muted") === "1";
    }
    volumeSlider.title = video.muted || video.volume === 0 ? "已静音" : `音量 ${Math.round(video.volume * 100)}%`;
    syncMuteState();

    if (isLiveMode) {
      video.defaultPlaybackRate = 1.0;
      video.playbackRate = 1.0;
      syncSpeedMenuActive(1.0);
    } else if (typeof s.playbackRate === "number" && Number.isFinite(s.playbackRate)) {
      const rate = clamp(s.playbackRate, 0.5, 2.0);
      video.defaultPlaybackRate = rate;
      if (boostHold?.active) boostHold.previousRate = rate;
      else video.playbackRate = rate;
      syncSpeedMenuActive(rate);
    } else if (isInitialLoad) {
      video.defaultPlaybackRate = 1.0;
      video.playbackRate = 1.0;
      syncSpeedMenuActive(1.0);
    }

    let needRebuild = false;
    if (typeof s.danmakuEnabled === "boolean") {
      dmEngine.enabled = s.danmakuEnabled;
      btnDanmaku.classList.toggle("active", dmEngine.enabled);
      dmEnabled.checked = dmEngine.enabled;
      if (!dmEngine.enabled) dmEngine.clearCanvas();
      else dmEngine.needsStaticRedraw = true;
    } else if (isInitialLoad) {
      dmEngine.enabled = true;
      btnDanmaku.classList.toggle("active", true);
      dmEnabled.checked = true;
    }

    if (typeof s.danmakuOpacity === "number" && Number.isFinite(s.danmakuOpacity)) {
      dmEngine.opacity = clamp(s.danmakuOpacity, 0.2, 1.0);
      dmEngine.syncOpacity();
      dmOpacity.value = String(dmEngine.opacity);
      if (dmOpacityVal) dmOpacityVal.textContent = `${Math.round(dmEngine.opacity * 100)}%`;
    }

    if (typeof s.danmakuScale === "number" && Number.isFinite(s.danmakuScale)) {
      const nextScale = clamp(s.danmakuScale, 0.7, 1.4);
      if (Math.abs(dmEngine.scale - nextScale) > 0.001) needRebuild = true;
      dmEngine.scale = nextScale;
      dmScale.value = String(dmEngine.scale);
      if (dmScaleVal) dmScaleVal.textContent = `${Number(dmEngine.scale).toFixed(1)}x`;
    }

    if (typeof s.danmakuSpeed === "number" && Number.isFinite(s.danmakuSpeed)) {
      dmEngine.speedScale = Math.round(clamp(s.danmakuSpeed, 0.5, 2.0) * 10) / 10;
      if (dmSpeed) dmSpeed.value = String(dmEngine.speedScale);
      if (dmSpeedVal) dmSpeedVal.textContent = `${dmEngine.speedScale.toFixed(1)}x`;
    } else if (isInitialLoad) {
      const savedSpeed = parseFloat(localStorage.getItem("bilidesk_dm_speed"));
      dmEngine.speedScale = Number.isFinite(savedSpeed) ? Math.round(clamp(savedSpeed, 0.5, 2.0) * 10) / 10 : 1.0;
      if (dmSpeed) dmSpeed.value = String(dmEngine.speedScale);
      if (dmSpeedVal) dmSpeedVal.textContent = `${dmEngine.speedScale.toFixed(1)}x`;
    }

    if (typeof s.danmakuArea === "number" && Number.isFinite(s.danmakuArea)) {
      dmEngine.areaRatio = clamp(s.danmakuArea, 0.2, 1.0);
      dmArea.value = String(dmEngine.areaRatio);
    }

    if (typeof s.danmakuStroke === "string" && s.danmakuStroke) {
      if (dmEngine.strokeMode !== s.danmakuStroke) needRebuild = true;
      dmEngine.strokeMode = s.danmakuStroke;
      if (dmStroke) dmStroke.value = dmEngine.strokeMode;
    } else if (isInitialLoad) {
      dmEngine.strokeMode = localStorage.getItem("bilidesk_dm_stroke") || "heavy";
      if (dmStroke) dmStroke.value = dmEngine.strokeMode;
      needRebuild = true;
    }

    if (typeof s.advancedDanmakuEnabled === "boolean") {
      dmEngine.advancedEnabled = s.advancedDanmakuEnabled;
      if (dmAdvancedEnabled) dmAdvancedEnabled.checked = dmEngine.advancedEnabled;
      dmEngine.needsStaticRedraw = true;
    } else if (isInitialLoad) {
      dmEngine.advancedEnabled = true;
      if (dmAdvancedEnabled) dmAdvancedEnabled.checked = true;
    }

    if (typeof s.subtitleEnabled === "boolean") {
      const prevSubEnabled = subtitleEngine.enabled;
      subtitleEngine.enabled = s.subtitleEnabled;
      if (!isInitialLoad && prevSubEnabled !== s.subtitleEnabled && subtitleEngine.tracks.length > 0) {
        if (s.subtitleEnabled && !subtitleEngine.activeTrackKey) {
          const chosen = subtitleEngine.pickPreferredTrack(subtitleEngine.tracks);
          if (chosen) subtitleEngine.selectTrack(chosen, { persist: false, showToast: false });
        } else if (!s.subtitleEnabled && subtitleEngine.activeTrackKey) {
          subtitleEngine.selectTrack(null, { persist: false, showToast: false });
        }
      }
    } else if (isInitialLoad) {
      subtitleEngine.enabled = true;
    }

    if (typeof s.subtitleScale === "number" && Number.isFinite(s.subtitleScale)) {
      subtitleEngine.scale = Math.round(clamp(s.subtitleScale, 0.7, 1.6) * 10) / 10;
      subtitleEngine.applyStyle();
    } else if (isInitialLoad) {
      subtitleEngine.scale = 1.0;
      subtitleEngine.applyStyle();
    }

    if (typeof s.subtitleBgOpacity === "number" && Number.isFinite(s.subtitleBgOpacity)) {
      subtitleEngine.bgOpacity = Math.round(clamp(s.subtitleBgOpacity, 0, 0.95) * 100) / 100;
      subtitleEngine.applyStyle();
    } else if (isInitialLoad) {
      subtitleEngine.bgOpacity = 0.62;
      subtitleEngine.applyStyle();
    }

    if (needRebuild) {
      dmEngine.rebuildSprites();
    }

    if (Number.isFinite(s.autoPlayCountdownSeconds) || isInitialLoad) {
      const seconds = Number.isFinite(s.autoPlayCountdownSeconds)
        ? clamp(Math.round(s.autoPlayCountdownSeconds), 3, 15) : 5;
      if (seconds !== autoPlayCountdownSeconds) {
        autoPlayCountdownSeconds = seconds;
        if (endCountdownTimer && !endCountdownCancelledByUser && s.autoPlayNext !== false) startEndCountdown();
      }
    }
    if (typeof s.loopSingle === "boolean") {
      loopSingle = s.loopSingle;
      try { localStorage.setItem("bilidesk_loop_single", loopSingle ? "1" : "0"); } catch {}
      syncLoopUI();
    } else if (isInitialLoad) {
      loopSingle = localStorage.getItem("bilidesk_loop_single") === "1";
      syncLoopUI();
    }
    if (typeof s.autoPlayNext === "boolean") {
      if (!autoPlayNext && s.autoPlayNext) endCountdownCancelledByUser = false;
      autoPlayNext = s.autoPlayNext;
      try { localStorage.setItem("bilidesk_autoplay", autoPlayNext ? "1" : "0"); } catch {}
      syncAutoPlayUI();
      if (endOverlayVisible) {
        if (autoPlayNext && nextUpItem && !endCountdownCancelledByUser && !endCountdownTimer) {
          startEndCountdown();
        } else if (!autoPlayNext) {
          cancelEndCountdown(true);
        }
      }
    } else if (isInitialLoad) {
      const savedAuto = localStorage.getItem("bilidesk_autoplay");
      autoPlayNext = savedAuto === null ? true : savedAuto === "1";
      syncAutoPlayUI();
    }
  }

  // Post-playback End Screen & Related Videos Overlay
  function cancelEndCountdown(updateUi = true) {
    clearInterval(endCountdownTimer);
    endCountdownTimer = null;
    endCountdownDeadlineMs = 0;
    endCountdownTotalMs = 0;
    if (updateUi) {
      if (endCountdownLabel) endCountdownLabel.textContent = "";
      if (endCountdownTrack) endCountdownTrack.classList.add("hidden");
      if (btnEndCancelAuto) btnEndCancelAuto.classList.add("hidden");
      if (endStatusText) {
        endStatusText.textContent = nextUpItem
          ? (autoPlayNext ? "自动连播已暂停，点击卡片或按钮继续观看" : "自动连播已关闭，可手动选择下一个视频")
          : "点击重播或选择下方推荐视频";
      }
    }
  }

  function hideEndOverlay() {
    cancelEndCountdown(false);
    endOverlayVisible = false;
    if (endOverlay) endOverlay.classList.add("hidden");
  }

  function triggerPlayNext() {
    const target = nextUpItem;
    hideEndOverlay();
    if (!target) return;
    if (target.kind === "related" && target.bvid) {
      postToHost("playVideo", { bvid: target.bvid });
    } else {
      postToHost("playNext");
    }
  }

  function replayCurrentVideo({ keepHudHidden = false } = {}) {
    hideEndOverlay();
    dmEngine.reset(0);
    try { video.currentTime = 0; } catch {}
    video.play().catch(() => {});
    if (!keepHudHidden) wakeHud();
  }

  function startEndCountdown() {
    cancelEndCountdown(false);
    if (!endOverlayVisible || isLiveMode || !autoPlayNext || !nextUpItem) {
      cancelEndCountdown(true);
      return;
    }
    endCountdownTotalMs = autoPlayCountdownSeconds * 1000;
    endCountdownDeadlineMs = performance.now() + endCountdownTotalMs;
    if (endCountdownTrack) endCountdownTrack.classList.remove("hidden");
    if (btnEndCancelAuto) btnEndCancelAuto.classList.remove("hidden");

    const updateTick = () => {
      if (!endOverlayVisible || !autoPlayNext || !nextUpItem) {
        cancelEndCountdown(true);
        return;
      }
      const remainingMs = Math.max(0, endCountdownDeadlineMs - performance.now());
      const remainingSec = Math.ceil(remainingMs / 1000);
      const pct = clamp((remainingMs / endCountdownTotalMs) * 100, 0, 100);
      if (endCountdownFill) endCountdownFill.style.width = `${pct}%`;
      if (endCountdownLabel) endCountdownLabel.textContent = `${remainingSec} 秒后自动播放`;
      if (endStatusText) endStatusText.textContent = `${remainingSec} 秒后即将播放下一项`;
      if (remainingMs <= 0) {
        triggerPlayNext();
      }
    };

    updateTick();
    endCountdownTimer = setInterval(updateTick, 100);
  }

  function renderEndOverlay() {
    if (!endOverlay) return;
    syncAutoPlayUI();

    if (endNextCard) {
      if (nextUpItem) {
        endNextCard.classList.remove("hidden");
        const badgeText = nextUpItem.kind === "page"
          ? (nextUpItem.badge || "下一集 / 下一P")
          : nextUpItem.kind === "collection"
            ? "合集下一集"
            : "即将播放 · 相关推荐";
        if (endNextBadge) endNextBadge.textContent = badgeText;
        if (endNextTitle) endNextTitle.textContent = nextUpItem.title || "下一个视频";
        if (endNextSub) endNextSub.textContent = nextUpItem.subtitle || "";
        if (endNextCover) {
          if (nextUpItem.coverUrl) {
            endNextCover.src = nextUpItem.coverUrl;
            endNextCover.classList.remove("hidden");
          } else {
            endNextCover.removeAttribute("src");
            endNextCover.classList.add("hidden");
          }
        }
        if (endNextDuration) {
          if (nextUpItem.durationText) {
            endNextDuration.textContent = nextUpItem.durationText;
            endNextDuration.classList.remove("hidden");
          } else {
            endNextDuration.classList.add("hidden");
          }
        }
      } else {
        endNextCard.classList.add("hidden");
      }
    }

    if (endRelatedSection && endRelatedGrid) {
      if (endSectionTitle) endSectionTitle.textContent = endSectionHeading || "接下来看什么 · 相关推荐";
      endRelatedGrid.textContent = "";
      if (relatedItems.length > 0) {
        endRelatedSection.classList.remove("hidden");
        for (const item of relatedItems.slice(0, 6)) {
          const card = document.createElement("button");
          card.type = "button";
          card.className = "end-card";
          card.dataset.bvid = item.bvid || "";
          card.title = item.title || "";

          const thumb = document.createElement("div");
          thumb.className = "end-card-thumb";
          if (item.coverUrl) {
            const img = document.createElement("img");
            img.alt = "";
            img.loading = "lazy";
            img.src = item.coverUrl;
            thumb.appendChild(img);
          }
          if (item.badge) {
            const badge = document.createElement("span");
            badge.className = "end-card-badge";
            badge.textContent = item.badge;
            thumb.appendChild(badge);
          }
          if (item.durationText) {
            const dur = document.createElement("span");
            dur.className = "end-card-dur";
            dur.textContent = item.durationText;
            thumb.appendChild(dur);
          }

          const body = document.createElement("div");
          body.className = "end-card-body";
          const titleEl = document.createElement("div");
          titleEl.className = "end-card-title";
          titleEl.textContent = item.title || "";
          const metaEl = document.createElement("div");
          metaEl.className = "end-card-meta";
          const metaParts = [item.authorName, item.viewCountText ? `${item.viewCountText} 播放` : ""].filter(Boolean);
          metaEl.textContent = metaParts.join(" · ");

          body.appendChild(titleEl);
          body.appendChild(metaEl);
          card.appendChild(thumb);
          card.appendChild(body);
          card.addEventListener("click", () => {
            if (!item.bvid) return;
            hideEndOverlay();
            postToHost("playVideo", { bvid: item.bvid, cid: item.cid || 0 });
          });
          endRelatedGrid.appendChild(card);
        }
      } else {
        endRelatedSection.classList.add("hidden");
      }
    }

    if (!endCountdownTimer) {
      cancelEndCountdown(true);
    }
  }

  function showEndOverlay() {
    if (isLiveMode || !endOverlay) return;
    closeAllMenus();
    endOverlayVisible = true;
    endCountdownCancelledByUser = shortcutHelp.open;
    renderEndOverlay();
    endOverlay.classList.remove("hidden");
    endOverlay.querySelector(".end-panel").scrollTop = 0;
    wakeHud();
    if (autoPlayNext && nextUpItem && !endCountdownCancelledByUser) {
      startEndCountdown();
    } else {
      cancelEndCountdown(true);
    }
  }

  function setRelatedVideos(items, nextItem, sectionTitle) {
    relatedItems = Array.isArray(items)
      ? items.filter((it) => it && it.bvid).slice(0, 6)
      : [];
    endSectionHeading = typeof sectionTitle === "string" && sectionTitle.trim()
      ? sectionTitle.trim()
      : "接下来看什么 · 相关推荐";
    if (nextItem && typeof nextItem === "object" && nextItem.title) {
      nextUpItem = nextItem;
    } else if (relatedItems.length > 0) {
      const first = relatedItems[0];
      nextUpItem = {
        kind: "related",
        bvid: first.bvid,
        title: first.title,
        subtitle: [first.authorName, first.viewCountText ? `${first.viewCountText} 播放` : ""].filter(Boolean).join(" · "),
        coverUrl: first.coverUrl || "",
        durationText: first.durationText || ""
      };
    } else {
      nextUpItem = null;
    }

    if (endOverlayVisible) {
      renderEndOverlay();
      if (autoPlayNext && nextUpItem && !endCountdownCancelledByUser && !endCountdownTimer) {
        startEndCountdown();
      }
    }
  }

  function applyCommonPayloadUI(payload) {
    videoTitle.textContent = payload.title || "";
    audioTitle.textContent = payload.title || "纯音频播放中";
    if (payload.coverUrl) audioCover.src = payload.coverUrl;
    if (dmComposeInput) {
      dmComposeInput.placeholder = isLiveMode ? "发条直播弹幕（回车发送）..." : "发条友善弹幕见证当下...";
    }

    applySettings(payload.settings || {}, true);
    renderQualityMenu(payload.qualities, payload.currentQuality);
  }

  async function loadMedia(payload) {
    const myGen = ++loadGeneration;
    isLiveMode = false;
    stage.classList.remove("live-mode");
    hideEndOverlay();
    relatedItems = [];
    nextUpItem = null;
    activeStreamMeta = null;
    stopAllSessions();
    subtitleEngine.clear();
    syncResponsiveControls();

    showLoading(true, "正在缓冲视频...");
    applyCommonPayloadUI(payload);
    if (payload.danmaku) dmEngine.setItems(payload.danmaku);
    if (payload.subtitles) subtitleEngine.setTracks(payload.subtitles, Boolean(payload.isLoggedIn));

    lastHeartbeatSent = -1;
    const session = new DashPlaybackSession(payload);
    activeDashController = session;
    try {
      await session.start();
    } catch (err) {
      if (myGen === loadGeneration && !session.destroyed) {
        showLoading(true, `加载失败: ${err.message}`);
      }
    }
  }

  async function loadLive(payload) {
    const myGen = ++loadGeneration;
    isLiveMode = true;
    stage.classList.add("live-mode");
    hideEndOverlay();
    relatedItems = [];
    nextUpItem = null;
    activeStreamMeta = null;
    stopAllSessions();
    dmEngine.setItems([]);
    subtitleEngine.clear();
    syncResponsiveControls();

    showLoading(true, "正在连接直播流...");
    applyCommonPayloadUI(payload);

    const session = new HlsLivePlaybackSession(payload);
    activeLiveController = session;
    try {
      await session.start();
    } catch (err) {
      if (myGen === loadGeneration && !session.destroyed) {
        showLoading(true, `直播流加载失败: ${err.message}`);
      }
    }
  }

  function clamp(v, min, max) {
    return Math.max(min, Math.min(max, v));
  }

  function syncPlayState() {
    const paused = video.paused;
    iconPlay.classList.toggle("hidden", !paused);
    iconPause.classList.toggle("hidden", paused);
    if (paused) wakeHud();
    postToHost("playState", { isPlaying: !paused });
  }

  function syncMuteState() {
    const muted = video.muted || video.volume === 0;
    iconVol.classList.toggle("hidden", muted);
    iconMute.classList.toggle("hidden", !muted);
  }

  function togglePlay() {
    if (video.paused) {
      video.play().catch(() => {});
    } else {
      video.pause();
    }
    wakeHud();
  }

  video.addEventListener("play", () => {
    hideEndOverlay();
    syncPlayState();
    scheduleHudHide();
  });
  video.addEventListener("pause", syncPlayState);
  video.addEventListener("loadedmetadata", () => {
    if (!isLiveMode && !boostHold?.active && video.defaultPlaybackRate && Math.abs(video.playbackRate - video.defaultPlaybackRate) > 0.01) {
      video.playbackRate = video.defaultPlaybackRate;
    }
    reportVideoDimensions();
  });
  video.addEventListener("resize", reportVideoDimensions);
  video.addEventListener("waiting", () => showLoading(true, "正在缓冲..."));
  video.addEventListener("playing", () => {
    hideEndOverlay();
    showLoading(false);
    reportVideoDimensions();
  });
  video.addEventListener("canplay", () => {
    showLoading(false);
    reportVideoDimensions();
  });
  video.addEventListener("ended", () => {
    cancelHolds();
    if (!isLiveMode && loopSingle) {
      replayCurrentVideo({ keepHudHidden: true });
      return;
    }
    wakeHud();
    if (!isLiveMode) {
      showEndOverlay();
    }
    postToHost("ended");
  });

  video.addEventListener("timeupdate", () => {
    const cur = video.currentTime || 0;
    const dur = video.duration || 0;
    if (!isDraggingSeek) {
      timeCurrent.textContent = formatTime(cur);
    }
    timeTotal.textContent = formatTime(dur);

    if (!isDraggingSeek && dur > 0) {
      const pct = clamp((cur / dur) * 100, 0, 100);
      playedBar.style.width = `${pct}%`;
      scrubber.style.left = `${pct}%`;
    }

    if (video.buffered.length > 0 && dur > 0) {
      let activeBufEnd = cur;
      for (let i = 0; i < video.buffered.length; i++) {
        if (video.buffered.start(i) <= cur + 0.5 && video.buffered.end(i) >= activeBufEnd) {
          activeBufEnd = video.buffered.end(i);
        }
      }
      bufferedBar.style.width = `${clamp((activeBufEnd / dur) * 100, 0, 100)}%`;
    }

    const secInt = Math.floor(cur);
    if (secInt !== lastTimeTickSent) {
      lastTimeTickSent = secInt;
      postToHost("timeTick", { currentTime: cur });
    }
    if (!isLiveMode && secInt > 0 && Math.abs(secInt - lastHeartbeatSent) >= 15) {
      lastHeartbeatSent = secInt;
      postToHost("heartbeat", { playedSeconds: secInt });
    }
  });

  video.addEventListener("seeking", () => {
    hideEndOverlay();
    const cur = video.currentTime || 0;
    dmEngine.reset(cur);
    if (activeDashController) activeDashController.handleSeek(cur);
  });

  // Progress bar scrubbing (visual preview on drag, single clean seek commit on release)
  let pendingSeekRatio = null;

  function previewSeekFromPointer(e) {
    const rect = progressWrap.getBoundingClientRect();
    const ratio = clamp((e.clientX - rect.left) / rect.width, 0, 1);
    const dur = video.duration || 0;
    if (dur > 0) {
      pendingSeekRatio = ratio;
      playedBar.style.width = `${ratio * 100}%`;
      scrubber.style.left = `${ratio * 100}%`;
      timeCurrent.textContent = formatTime(ratio * dur);
    }
  }

  progressWrap.addEventListener("mousedown", (e) => {
    isDraggingSeek = true;
    progressWrap.classList.add("dragging");
    previewSeekFromPointer(e);
  });

  window.addEventListener("mousemove", (e) => {
    if (isDraggingSeek) previewSeekFromPointer(e);
  });

  window.addEventListener("mouseup", () => {
    if (isAdjustingVolume) {
      isAdjustingVolume = false;
      flushSettingsPersist();
    }
    if (isDraggingSeek) {
      isDraggingSeek = false;
      progressWrap.classList.remove("dragging");
      const dur = video.duration || 0;
      if (pendingSeekRatio !== null && dur > 0) {
        video.currentTime = pendingSeekRatio * dur;
      }
      pendingSeekRatio = null;
    }
    wakeHud();
  });

  progressWrap.addEventListener("mousemove", (e) => {
    const rect = progressWrap.getBoundingClientRect();
    const ratio = clamp((e.clientX - rect.left) / rect.width, 0, 1);
    const dur = video.duration || 0;
    if (dur > 0) {
      hoverTip.textContent = formatTime(ratio * dur);
      hoverTip.style.left = `${ratio * 100}%`;
      hoverTip.classList.remove("hidden");
    }
  });

  progressWrap.addEventListener("mouseleave", () => hoverTip.classList.add("hidden"));

  // Stage hover, click, wheel volume & double click
  function enterStage() {
    pointerOutside = false;
    wakeHud();
  }
  stage.addEventListener("mouseenter", enterStage);
  stage.addEventListener("mouseleave", leaveStage);
  document.documentElement.addEventListener("mouseleave", leaveStage);
  window.addEventListener("blur", () => { cancelHolds(); leaveStage(); });
  document.addEventListener("visibilitychange", cancelHolds);
  window.addEventListener("cancelShortcuts", cancelHolds);
  document.addEventListener("focusin", e => {
    if (isEditable(e.target)) cancelHolds();
  });
  window.addEventListener("mousemove", enterStage);
  window.addEventListener("pointermove", enterStage);
  controls.addEventListener("mouseenter", () => {
    isHoveringHud = true;
    wakeHud();
  });
  controls.addEventListener("mouseleave", () => {
    isHoveringHud = false;
    wakeHud();
  });
  topBar.addEventListener("mouseenter", () => {
    isHoveringHud = true;
    wakeHud();
  });
  topBar.addEventListener("mouseleave", () => {
    isHoveringHud = false;
    wakeHud();
  });
  stage.addEventListener(
    "wheel",
    (e) => {
      if (e.target && e.target.closest && e.target.closest(".menu, .popover, .end-overlay, dialog")) return;
      e.preventDefault();
      const delta = e.deltaY < 0 ? 0.05 : -0.05;
      applyUserVolume(video.volume + delta, false, { showToast: true, immediate: false });
    },
    { passive: false }
  );
  video.addEventListener("click", () => {
    if (isAnyMenuOpen()) {
      closeAllMenus();
      return;
    }
    togglePlay();
  });
  video.addEventListener("dblclick", () => postToHost("toggleFullscreen"));

  btnPlay.addEventListener("click", togglePlay);
  btnMute.addEventListener("click", () => toggleMute(true));

  volumeSlider.addEventListener("mousedown", () => {
    isAdjustingVolume = true;
    wakeHud();
  });
  volumeSlider.addEventListener("input", () => {
    applyUserVolume(parseFloat(volumeSlider.value), false, { showToast: false, immediate: false });
  });
  volumeSlider.addEventListener("change", () => {
    applyUserVolume(parseFloat(volumeSlider.value), false, { showToast: false, immediate: true });
  });

  // Danmaku button + popover
  btnDanmaku.addEventListener("click", (e) => {
    e.stopPropagation();
    const open = danmakuPopover.classList.contains("hidden");
    closeAllMenus();
    if (open) danmakuPopover.classList.remove("hidden");
  });

  btnDanmaku.addEventListener("dblclick", (e) => {
    e.stopPropagation();
    dmEngine.enabled = !dmEngine.enabled;
    btnDanmaku.classList.toggle("active", dmEngine.enabled);
    if (!dmEngine.enabled) dmEngine.clearCanvas();
    showOsd(dmEngine.enabled ? "弹幕：开" : "弹幕：关");
    postToHost("settingsChanged", { danmakuEnabled: dmEngine.enabled });
  });

  // Add right-click on Danmaku button to quick-toggle too
  btnDanmaku.addEventListener("contextmenu", (e) => {
    e.preventDefault();
    dmEngine.enabled = !dmEngine.enabled;
    btnDanmaku.classList.toggle("active", dmEngine.enabled);
    if (!dmEngine.enabled) dmEngine.clearCanvas();
    showOsd(dmEngine.enabled ? "弹幕：开" : "弹幕：关");
    postToHost("settingsChanged", { danmakuEnabled: dmEngine.enabled });
  });

  dmEnabled.addEventListener("change", () => {
    dmEngine.enabled = dmEnabled.checked;
    btnDanmaku.classList.toggle("active", dmEngine.enabled);
    if (!dmEngine.enabled) dmEngine.clearCanvas();
    else dmEngine.needsStaticRedraw = true;
    showOsd(dmEngine.enabled ? "弹幕：开" : "弹幕：关");
    postToHost("settingsChanged", { danmakuEnabled: dmEngine.enabled });
  });

  if (dmAdvancedEnabled) {
    dmAdvancedEnabled.addEventListener("change", () => {
      dmEngine.advancedEnabled = dmAdvancedEnabled.checked;
      dmEngine.needsStaticRedraw = true;
      showOsd(dmEngine.advancedEnabled ? "高级弹幕：开" : "高级弹幕：关");
      postToHost("settingsChanged", { advancedDanmakuEnabled: dmEngine.advancedEnabled });
    });
  }

  if (btnSubtitle && subtitlePopover) {
    btnSubtitle.addEventListener("click", (e) => {
      e.stopPropagation();
      const open = subtitlePopover.classList.contains("hidden");
      closeAllMenus();
      if (open) subtitlePopover.classList.remove("hidden");
    });
    btnSubtitle.addEventListener("contextmenu", (e) => {
      e.preventDefault();
      subtitleEngine.toggle(true);
    });
    subtitlePopover.addEventListener("click", (e) => e.stopPropagation());
  }
  if (subScale) {
    subScale.addEventListener("input", () => {
      subtitleEngine.scale = Math.round(clamp(parseFloat(subScale.value), 0.7, 1.6) * 10) / 10;
      subtitleEngine.applyStyle();
      queueSettingsPersist({ subtitleScale: subtitleEngine.scale }, false);
    });
    subScale.addEventListener("change", () => {
      queueSettingsPersist({ subtitleScale: subtitleEngine.scale }, true);
    });
  }
  if (subBgOpacity) {
    subBgOpacity.addEventListener("input", () => {
      subtitleEngine.bgOpacity = Math.round(clamp(parseFloat(subBgOpacity.value), 0, 0.95) * 100) / 100;
      subtitleEngine.applyStyle();
      queueSettingsPersist({ subtitleBgOpacity: subtitleEngine.bgOpacity }, false);
    });
    subBgOpacity.addEventListener("change", () => {
      queueSettingsPersist({ subtitleBgOpacity: subtitleEngine.bgOpacity }, true);
    });
  }

  dmOpacity.addEventListener("input", () => {
    dmEngine.opacity = parseFloat(dmOpacity.value);
    if (dmOpacityVal) dmOpacityVal.textContent = `${Math.round(dmEngine.opacity * 100)}%`;
    dmEngine.syncOpacity();
    queueSettingsPersist({ danmakuOpacity: dmEngine.opacity }, false);
  });
  dmOpacity.addEventListener("change", () => {
    queueSettingsPersist({ danmakuOpacity: dmEngine.opacity }, true);
  });
  dmScale.addEventListener("input", () => {
    dmEngine.scale = parseFloat(dmScale.value);
    if (dmScaleVal) dmScaleVal.textContent = `${dmEngine.scale.toFixed(1)}x`;
    dmEngine.rebuildSprites();
    queueSettingsPersist({ danmakuScale: dmEngine.scale }, false);
  });
  dmScale.addEventListener("change", () => {
    queueSettingsPersist({ danmakuScale: dmEngine.scale }, true);
  });
  if (dmSpeed) {
    dmSpeed.addEventListener("input", () => {
      dmEngine.speedScale = Math.round(clamp(parseFloat(dmSpeed.value), 0.5, 2.0) * 10) / 10;
      if (dmSpeedVal) dmSpeedVal.textContent = `${dmEngine.speedScale.toFixed(1)}x`;
      try { localStorage.setItem("bilidesk_dm_speed", String(dmEngine.speedScale)); } catch {}
      queueSettingsPersist({ danmakuSpeed: dmEngine.speedScale }, false);
    });
    dmSpeed.addEventListener("change", () => {
      queueSettingsPersist({ danmakuSpeed: dmEngine.speedScale }, true);
    });
  }
  if (dmStroke) {
    dmStroke.addEventListener("change", () => {
      dmEngine.strokeMode = dmStroke.value || "heavy";
      try { localStorage.setItem("bilidesk_dm_stroke", dmEngine.strokeMode); } catch {}
      dmEngine.rebuildSprites();
      postToHost("settingsChanged", { danmakuStroke: dmEngine.strokeMode });
    });
  }
  dmArea.addEventListener("change", () => {
    dmEngine.areaRatio = parseFloat(dmArea.value);
    postToHost("settingsChanged", { danmakuArea: dmEngine.areaRatio });
  });

  // Integrated HUD danmaku composer (works in windowed, portrait & fullscreen modes)
  function setDmSendingState(sending) {
    isSendingDanmaku = sending;
    if (btnDmSend) btnDmSend.disabled = sending;
    if (dmComposeInput) dmComposeInput.readOnly = sending;
  }

  if (btnDmComposeToggle && dmComposeForm && dmComposeInput) {
    btnDmComposeToggle.addEventListener("click", (e) => {
      e.stopPropagation();
      const willOpen = !stage.classList.contains("dm-pop-open");
      closeAllMenus();
      if (willOpen) {
        stage.classList.add("dm-pop-open");
        wakeHud();
        dmComposeInput.focus();
      }
    });

    dmComposeInput.addEventListener("focus", () => {
      isTypingDanmaku = true;
      wakeHud();
    });

    dmComposeInput.addEventListener("blur", () => {
      isTypingDanmaku = false;
      wakeHud();
    });

    dmComposeInput.addEventListener("keydown", (e) => {
      if (e.code === "Escape") {
        e.preventDefault();
        e.stopPropagation();
        dmComposeInput.blur();
        stage.classList.remove("dm-pop-open");
        wakeHud();
      }
    });

    dmComposeForm.addEventListener("submit", (e) => {
      e.preventDefault();
      if (isSendingDanmaku) return;
      const text = dmComposeInput.value.trim();
      if (!text) return;
      const requestId = ++dmSendReqSeq;
      setDmSendingState(true);
      clearTimeout(dmSendResetTimer);
      dmSendResetTimer = setTimeout(() => setDmSendingState(false), 10000);
      postToHost("sendDanmaku", { text, requestId, currentTime: video.currentTime || 0 });
    });
  }

  btnAudioOnly.addEventListener("click", () => {
    audioOnlyMode = !audioOnlyMode;
    btnAudioOnly.classList.toggle("active", audioOnlyMode);
    audioOnlyOverlay.classList.toggle("hidden", !audioOnlyMode);
    showOsd(audioOnlyMode ? "已切换至纯音频模式" : "已恢复视频画面");
  });

  if (btnLoop) {
    btnLoop.addEventListener("click", () => {
      setLoopSingle(!loopSingle, { persist: true, showToast: true });
    });
  }

  if (btnAutoPlay) {
    btnAutoPlay.addEventListener("click", () => {
      if (loopSingle) {
        setLoopSingle(false, { persist: true, showToast: false });
        setAutoPlayNext(true, { persist: true, showToast: false });
        showOsd("已关闭单集循环 · 自动连播：开");
        return;
      }
      setAutoPlayNext(!autoPlayNext, { persist: true, showToast: true });
    });
  }

  if (btnEndReplay) {
    btnEndReplay.addEventListener("click", replayCurrentVideo);
  }
  if (endAutoPlayToggle) {
    endAutoPlayToggle.addEventListener("change", () => {
      setAutoPlayNext(endAutoPlayToggle.checked, { persist: true, showToast: false });
    });
  }
  if (btnEndClose) {
    btnEndClose.addEventListener("click", hideEndOverlay);
  }
  if (btnEndPlayNow) {
    btnEndPlayNow.addEventListener("click", triggerPlayNext);
  }
  if (btnEndCancelAuto) {
    btnEndCancelAuto.addEventListener("click", () => {
      endCountdownCancelledByUser = true;
      cancelEndCountdown(true);
    });
  }

  btnSpeed.addEventListener("click", (e) => {
    e.stopPropagation();
    const open = speedMenu.classList.contains("hidden");
    closeAllMenus();
    if (open) speedMenu.classList.remove("hidden");
  });

  speedMenu.querySelectorAll(".menu-item").forEach((el) => {
    el.addEventListener("click", () => {
      const rate = parseFloat(el.dataset.rate);
      video.defaultPlaybackRate = rate;
      if (boostHold?.active) boostHold.previousRate = rate;
      else video.playbackRate = rate;
      syncSpeedMenuActive(rate);
      closeAllMenus();
      showOsd(`倍速 ${rate}x`);
      queueSettingsPersist({ playbackRate: rate }, true);
    });
  });

  btnQuality.addEventListener("click", (e) => {
    e.stopPropagation();
    const open = qualityMenu.classList.contains("hidden");
    closeAllMenus();
    if (open) qualityMenu.classList.remove("hidden");
  });

  btnReloadLive.addEventListener("click", () => postToHost("reloadLive"));
  btnMini.addEventListener("click", () => postToHost("toggleMiniPlayer"));
  btnExitFullscreenTop.addEventListener("click", () => postToHost("exitFullscreen"));
  btnTheater.addEventListener("click", () => postToHost("toggleSidebar"));
  btnFullscreen.addEventListener("click", () => postToHost("toggleFullscreen"));

  document.addEventListener("click", (e) => {
    if (!e.target.closest(".popover-anchor") && !e.target.closest("#dmComposerWrap")) {
      closeAllMenus();
    }
  });

  // Both native shells forward key transitions here. Only this frame owns
  // hold timers, so repeat events and focus changes cannot duplicate actions.
  function isEditable(target) {
    return target?.isContentEditable || target?.matches?.("input, textarea, select");
  }

  function videoAction(action) {
    if (isLiveMode && action !== "follow" && action !== "share") return;
    postToHost("videoAction", { action });
    if (action === "triple") showOsd("触发一键三连");
    if (action === "like") showOsd("正在处理点赞请求…");
    if (action === "coin") showOsd("正在投币并点赞…");
  }

  function beginBoost() {
    if (boostHold || isLiveMode) return;
    boostHold = { started: performance.now(), active: false };
    boostHold.timer = setTimeout(() => {
      boostHold.active = true;
      boostHold.previousRate = video.playbackRate;
      video.playbackRate = 3;
      boostOsd.classList.remove("hidden");
    }, 250);
  }

  function beginLike() {
    if (likeHold || isLiveMode) return;
    likeHold = { started: performance.now(), active: false };
    likeHold.timer = setTimeout(() => {
      likeHold.active = true;
      videoAction("triple");
    }, 600);
  }

  function releaseKey(code, cancelled = false) {
    if (code === "ArrowRight" && boostHold) {
      const hold = boostHold;
      boostHold = null;
      clearTimeout(hold.timer);
      if (hold.active) {
        video.playbackRate = hold.previousRate;
        boostOsd.classList.add("hidden");
      } else if (!cancelled && performance.now() - hold.started < 250) {
        video.currentTime = Math.min(video.duration || 0, (video.currentTime || 0) + 5);
        showOsd("+5 秒");
      }
    }
    if (code === "KeyQ" && likeHold) {
      const hold = likeHold;
      likeHold = null;
      clearTimeout(hold.timer);
      if (!cancelled && !hold.active) {
        videoAction(performance.now() - hold.started >= 600 ? "triple" : "like");
      }
    }
  }

  function cancelHolds() {
    releaseKey("ArrowRight", true);
    releaseKey("KeyQ", true);
  }

  function toggleHelp() {
    if (shortcutHelp.open) return shortcutHelp.close();
    cancelHolds();
    closeAllMenus();
    if (endCountdownTimer) {
      endCountdownCancelledByUser = true;
      cancelEndCountdown();
    }
    shortcutHelp.showModal();
    wakeHud();
  }
  document.getElementById("btnShortcuts").addEventListener("click", toggleHelp);
  document.getElementById("btnCloseHelp").addEventListener("click", () => shortcutHelp.close());
  shortcutHelp.addEventListener("close", wakeHud);
  shortcutHelp.addEventListener("click", e => {
    if (e.target !== shortcutHelp) return;
    const bounds = shortcutHelp.getBoundingClientRect();
    if (e.clientX < bounds.left || e.clientX > bounds.right ||
        e.clientY < bounds.top || e.clientY > bounds.bottom) shortcutHelp.close();
  });

  function stepSpeed(direction) {
    if (isLiveMode) return;
    const options = [...speedMenu.querySelectorAll("[data-rate]")]
      .sort((a, b) => direction * (a.dataset.rate - b.dataset.rate));
    const rate = video.defaultPlaybackRate;
    options.find(item => direction * (Number(item.dataset.rate) - rate) > 0.001)?.click();
  }

  function handleKey(e) {
    if (e.isComposing || e.metaKey) return;
    if (e.ctrlKey && !e.altKey && e.code === "KeyK") {
      e.preventDefault?.();
      shortcutHelp.close();
      cancelHolds();
      postToHost("focusSearch");
      return;
    }
    if (e.code !== "Escape" && isEditable(e.target)) return;
    if (e.altKey && !e.ctrlKey && ["ArrowLeft", "ArrowRight"].includes(e.code)) {
      e.preventDefault?.();
      if (e.repeat) return;
      cancelHolds();
      shortcutHelp.close();
      postToHost(e.code === "ArrowLeft" ? "goBack" : "goForward");
      return;
    }
    if (e.altKey || e.ctrlKey) return;
    const code = e.shiftKey ? "Shift+" + e.code : e.code;
    if (shortcutHelp.open && code !== "Escape" && code !== "Shift+Slash") return;
    if (e.repeat && !["ArrowLeft", "ArrowUp", "ArrowDown"].includes(code)) {
      if (code === "ArrowRight" || code === "KeyQ" || code === "Space") e.preventDefault?.();
      return;
    }
    switch (code) {
      case "Space":
      case "KeyK": togglePlay(); break;
      case "ArrowLeft":
        if (isLiveMode) return;
        video.currentTime = Math.max(0, (video.currentTime || 0) - 5);
        showOsd("-5 秒");
        break;
      case "ArrowRight": beginBoost(); break;
      case "ArrowUp":
      case "ArrowDown":
        applyUserVolume(video.volume + (code === "ArrowUp" ? 0.05 : -0.05), false,
          { showToast: true, immediate: true });
        break;
      case "KeyQ": beginLike(); break;
      case "KeyW": videoAction("coin"); break;
      case "KeyE": videoAction("favorite"); break;
      case "KeyS": videoAction("share"); break;
      case "KeyG": videoAction("follow"); break;
      case "BracketLeft":
      case "Shift+KeyP": changeEpisode(-1); break;
      case "BracketRight":
      case "Shift+KeyN": changeEpisode(1); break;
      case "Shift+Comma": stepSpeed(-1); break;
      case "Shift+Period": stepSpeed(1); break;
      case "KeyA": btnAudioOnly.click(); break;
      case "KeyL": if (!isLiveMode) btnAutoPlay.click(); break;
      case "KeyO":
      case "Shift+KeyL":
        if (!isLiveMode) setLoopSingle(!loopSingle, { persist: true, showToast: true });
        break;
      case "KeyR":
        cancelHolds();
        if (isLiveMode) postToHost("reloadLive");
        else replayCurrentVideo();
        break;
      case "Slash":
        if (!stage.classList.contains("mini-mode")) {
          closeAllMenus();
          wakeHud();
          dmComposeInput.focus();
        }
        break;
      case "Shift+Slash": toggleHelp(); break;
      case "KeyM": toggleMute(true); break;
      case "KeyD":
        dmEnabled.checked = !dmEngine.enabled;
        dmEnabled.dispatchEvent(new Event("change"));
        break;
      case "KeyC":
        subtitleEngine.toggle(true);
        break;
      case "KeyI":
        toggleStatsPanel();
        break;
      case "F12":
      case "KeyF": postToHost("toggleFullscreen"); break;
      case "KeyP": postToHost("toggleMiniPlayer"); break;
      case "KeyT": postToHost("toggleSidebar"); break;
      case "Escape":
        cancelHolds();
        if (shortcutHelp.open) shortcutHelp.close();
        else if (statsPanel && !statsPanel.classList.contains("hidden")) toggleStatsPanel(false);
        else if (isAnyMenuOpen()) closeAllMenus();
        else if (endOverlayVisible) hideEndOverlay();
        else postToHost("exitFullscreen");
        break;
      default: return;
    }
    e.preventDefault?.();
  }

  window.addEventListener("keydown", handleKey);
  window.addEventListener("keyup", e => releaseKey(e.code, isEditable(e.target)));
  window.addEventListener("mouseup", e => {
    if (e.button !== 3 && e.button !== 4) return;
    e.preventDefault();
    postToHost(e.button === 3 ? "goBack" : "goForward");
  });

  // WebView2 on Windows, same-origin parent on Linux.
  const host = window.chrome?.webview;
  if (host || window.parent !== window) {
    (host || window).addEventListener("message", (event) => {
      if (!host && (event.source !== window.parent || event.origin !== location.origin)) return;
      const msg = event.data;
      if (!msg || !msg.type) return;
      switch (msg.type) {
        case "load":
          loadMedia(msg.payload);
          break;
        case "loadLive":
          loadLive(msg.payload);
          break;
        case "pushLiveDanmaku":
          dmEngine.spawnLive(msg.text, msg.color || "#FFFFFF", Boolean(msg.isSelf));
          break;
        case "danmaku":
          dmEngine.setItems(msg.items);
          break;
        case "subtitles":
          subtitleEngine.setTracks(msg.tracks, Boolean(msg.isLoggedIn));
          break;
        case "subtitleCues":
          subtitleEngine.setCues(msg.trackId, msg.cues);
          break;
        case "seek":
          if (Number.isFinite(msg.seconds)) {
            video.currentTime = msg.seconds;
          }
          break;
        case "pause":
          video.pause();
          break;
        case "togglePlay":
          togglePlay();
          break;
        case "stop":
          loadGeneration++;
          hideEndOverlay();
          relatedItems = [];
          nextUpItem = null;
          activeStreamMeta = null;
          stopAllSessions();
          dmEngine.setItems([]);
          subtitleEngine.clear();
          break;
        case "showOsd":
          if (msg.message) showOsd(msg.message);
          break;
        case "playlistNav":
          syncPlaylistNav(msg);
          break;
        case "shortcut":
          if (msg.phase === "cancel") cancelHolds();
          else if (msg.phase === "up") releaseKey(msg.code);
          else handleKey({ ...msg, target: msg.checkFocus ? document.activeElement : window });
          break;
        case "updateSettings":
          if (msg.settings) applySettings(msg.settings, false);
          break;
        case "relatedVideos":
          setRelatedVideos(msg.items, msg.nextItem, msg.sectionTitle);
          break;
        case "toggleDanmaku":
          dmEngine.enabled = Boolean(msg.enabled);
          btnDanmaku.classList.toggle("active", dmEngine.enabled);
          dmEnabled.checked = dmEngine.enabled;
          if (!dmEngine.enabled) dmEngine.clearCanvas();
          break;
        case "appendLocalDanmaku":
          dmEngine.spawnSelf(msg.text, msg.color || "#FFFFFF");
          break;
        case "danmakuSendResult":
          clearTimeout(dmSendResetTimer);
          setDmSendingState(false);
          if (msg.ok) {
            if (dmComposeInput) dmComposeInput.value = "";
            stage.classList.remove("dm-pop-open");
            showOsd(msg.message || "弹幕已发送");
          } else if (msg.message) {
            showOsd(msg.message);
          }
          break;
        case "setMiniMode":
          stage.classList.toggle("mini-mode", Boolean(msg.enabled));
          if (msg.enabled) {
            cancelHolds();
            shortcutHelp.close();
            dmComposeInput.blur();
            closeAllMenus();
          }
          syncPlaylistNav();
          wakeHud();
          break;
        case "setFullscreenMode":
          isFullscreenMode = Boolean(msg.enabled);
          stage.classList.toggle("fullscreen-mode", isFullscreenMode);
          btnExitFullscreenTop.classList.toggle("hidden", !isFullscreenMode);
          iconFsEnter.classList.toggle("hidden", isFullscreenMode);
          iconFsExit.classList.toggle("hidden", !isFullscreenMode);
          btnFullscreen.title = isFullscreenMode ? "退出全屏 (F / F12 / Esc)" : "全屏 (F / F12)";
          syncResponsiveControls();
          wakeHud();
          break;
      }
    });
  }

  wakeHud();
  postToHost("ready");
})();

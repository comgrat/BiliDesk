(function () {
  "use strict";

  const stage = document.getElementById("stage");
  const video = document.getElementById("video");
  const canvas = document.getElementById("danmakuCanvas");
  const ctx = canvas.getContext("2d");

  const loadingOverlay = document.getElementById("loadingOverlay");
  const loadingText = document.getElementById("loadingText");
  const osdToast = document.getElementById("osdToast");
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
  const danmakuPopover = document.getElementById("danmakuPopover");
  const dmEnabled = document.getElementById("dmEnabled");
  const dmOpacity = document.getElementById("dmOpacity");
  const dmOpacityVal = document.getElementById("dmOpacityVal");
  const dmScale = document.getElementById("dmScale");
  const dmScaleVal = document.getElementById("dmScaleVal");
  const dmStroke = document.getElementById("dmStroke");
  const dmArea = document.getElementById("dmArea");

  const btnAudioOnly = document.getElementById("btnAudioOnly");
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

  let hudTimer = null;
  let osdTimer = null;
  let isDraggingSeek = false;
  let isAdjustingVolume = false;
  let isHoveringHud = false;
  let isFullscreenMode = false;
  let audioOnlyMode = false;
  let isLiveMode = false;
  let activeDashController = null;
  let activeLiveController = null;
  let loadGeneration = 0;
  let lastHeartbeatSent = -1;
  let lastTimeTickSent = -1;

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

  function wakeHud() {
    stage.classList.add("show-hud");
    stage.classList.remove("hide-cursor");
    clearTimeout(hudTimer);
    if (!video.paused) {
      hudTimer = setTimeout(() => {
        if (!isAnyMenuOpen() && !isHoveringHud && !isDraggingSeek && !isAdjustingVolume) {
          stage.classList.remove("show-hud");
          stage.classList.add("hide-cursor");
        }
      }, 2800);
    }
  }

  function isAnyMenuOpen() {
    return (
      !danmakuPopover.classList.contains("hidden") ||
      !speedMenu.classList.contains("hidden") ||
      !qualityMenu.classList.contains("hidden")
    );
  }

  function closeAllMenus() {
    danmakuPopover.classList.add("hidden");
    speedMenu.classList.add("hidden");
    qualityMenu.classList.add("hidden");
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
    opacity: 0.85,
    scale: 1.0,
    areaRatio: 0.65,
    strokeMode: "heavy", // heavy | standard | shadow
    items: [],
    cursor: 0,
    activeScroll: [],
    activeFixed: [],
    lastFrameMs: 0,
    viewW: 0,
    viewH: 0,
    dpr: 1,
    canvasHasContent: false,
    needsStaticRedraw: false,

    setItems(list) {
      this.items = Array.isArray(list) ? list : [];
      this.reset(video.currentTime || 0);
    },

    reset(currentTime) {
      this.activeScroll = [];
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
    },

    resize() {
      const dpr = window.devicePixelRatio || 1;
      const w = stage.clientWidth;
      const h = stage.clientHeight;
      if (w <= 0 || h <= 0) return;
      const targetW = Math.floor(w * dpr);
      const targetH = Math.floor(h * dpr);
      if (canvas.width !== targetW || canvas.height !== targetH || this.viewW !== w || this.viewH !== h || this.dpr !== dpr) {
        this.viewW = w;
        this.viewH = h;
        this.dpr = dpr;
        canvas.width = targetW;
        canvas.height = targetH;
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        this.canvasHasContent = false;
        this.needsStaticRedraw = this.activeScroll.length > 0 || this.activeFixed.length > 0;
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
      const strokePad = Math.ceil(Math.max(2, fontSize * 0.12));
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

        const y = isBottom
          ? findFreeVerticalSlot(blocked, areaTop, h - 56, boxHeight, true)
          : findFreeVerticalSlot(blocked, areaTop, areaBottom, boxHeight, false);
        if (y < 0) return;

        this.activeFixed.push({
          text: item.text,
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
        });
        return;
      }

      // Scrolling danmaku: find all active items that would horizontally collide or be caught up
      const speed = (w + textWidth) / 8.5; // pixels/sec
      const spawnX = w + 10;
      const blocked = [];
      for (const d of this.activeScroll) {
        const horizGap = Math.max(gapX, d.gapX);
        const tailX = d.x + d.width + horizGap;
        let horizConflict = tailX > w;
        if (!horizConflict) {
          const timePrevExit = (d.x + d.width + horizGap) / d.speed;
          const timeNewReachLeft = spawnX / speed;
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

      this.activeScroll.push({
        text: item.text,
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
        speed,
        isSelf: Boolean(item.self)
      });
    },

    drawItem(d) {
      const textY = d.y + d.strokePad;
      ctx.font = d.fontStr;

      if (d.isSelf) {
        ctx.save();
        ctx.strokeStyle = "#fb7299";
        ctx.fillStyle = "rgba(251, 114, 153, 0.16)";
        ctx.lineWidth = 1.6;
        const rx = d.x - 6;
        const ry = d.y;
        const rw = d.width + 12;
        const rh = d.boxHeight;
        if (ctx.roundRect) {
          ctx.beginPath();
          ctx.roundRect(rx, ry, rw, rh, 6);
          ctx.fill();
          ctx.stroke();
        } else {
          ctx.fillRect(rx, ry, rw, rh);
          ctx.strokeRect(rx, ry, rw, rh);
        }
        ctx.restore();
      }

      const strokeRgb = d.isDark ? "255, 255, 255" : "0, 0, 0";
      if (this.strokeMode === "shadow") {
        ctx.lineWidth = Math.max(2.4, d.fontSize * 0.11);
        ctx.strokeStyle = `rgba(${strokeRgb}, 0.72)`;
        ctx.strokeText(d.text, d.x + 1.5, textY + 1.5);
        ctx.lineWidth = Math.max(2.0, d.fontSize * 0.09);
        ctx.strokeStyle = `rgba(${strokeRgb}, 0.85)`;
        ctx.strokeText(d.text, d.x, textY);
      } else if (this.strokeMode === "standard") {
        ctx.lineWidth = Math.max(3.4, d.fontSize * 0.16);
        ctx.strokeStyle = `rgba(${strokeRgb}, 0.92)`;
        ctx.strokeText(d.text, d.x, textY);
      } else {
        // Default "heavy" (重墨描边): crisp outer outline + subtle depth drop stroke for maximum legibility
        ctx.lineWidth = Math.max(4.6, d.fontSize * 0.22);
        ctx.strokeStyle = `rgba(${strokeRgb}, 0.56)`;
        ctx.strokeText(d.text, d.x + 1, textY + 1.5);
        ctx.lineWidth = Math.max(4.2, d.fontSize * 0.20);
        ctx.strokeStyle = `rgba(${strokeRgb}, 0.96)`;
        ctx.strokeText(d.text, d.x, textY);
      }

      ctx.fillStyle = d.color;
      ctx.fillText(d.text, d.x, textY);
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

    tick(nowMs) {
      requestAnimationFrame((t) => this.tick(t));
      const dt = this.lastFrameMs ? Math.min(0.1, (nowMs - this.lastFrameMs) / 1000) : 0.016;
      this.lastFrameMs = nowMs;

      if (!this.enabled || audioOnlyMode) {
        this.clearCanvas();
        return;
      }

      const cur = video.currentTime || 0;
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

      const hasItems = this.activeScroll.length > 0 || this.activeFixed.length > 0;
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
      ctx.clearRect(0, 0, this.viewW, this.viewH);

      ctx.save();
      ctx.globalAlpha = this.opacity;
      ctx.textBaseline = "top";
      ctx.lineJoin = "round";
      ctx.lineCap = "round";
      ctx.miterLimit = 2;

      for (let i = this.activeScroll.length - 1; i >= 0; i--) {
        const d = this.activeScroll[i];
        if (playing) d.x -= d.speed * dt * (video.playbackRate || 1);
        if (d.x + d.width < -16) {
          this.activeScroll.splice(i, 1);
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

      ctx.restore();
      this.canvasHasContent = this.activeScroll.length > 0 || this.activeFixed.length > 0;
    }
  };

  dmEngine.resize();
  if (typeof ResizeObserver !== "undefined") {
    new ResizeObserver(() => dmEngine.resize()).observe(stage);
  }
  window.addEventListener("resize", () => dmEngine.resize());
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
  }

  function stopAllSessions() {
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
  }

  function applyCommonPayloadUI(payload) {
    videoTitle.textContent = payload.title || "";
    audioTitle.textContent = payload.title || "纯音频播放中";
    if (payload.coverUrl) audioCover.src = payload.coverUrl;

    if (payload.settings) {
      video.volume = clamp(payload.settings.volume ?? 0.85, 0, 1);
      volumeSlider.value = String(video.volume);
      video.playbackRate = isLiveMode ? 1.0 : (payload.settings.playbackRate ?? 1.0);
      btnSpeed.textContent = `${video.playbackRate.toFixed(video.playbackRate % 1 === 0 ? 1 : 2)}x`;
      dmEngine.enabled = payload.settings.danmakuEnabled !== false;
      dmEngine.opacity = payload.settings.danmakuOpacity ?? 0.85;
      dmEngine.scale = payload.settings.danmakuScale ?? 1.0;
      dmEngine.areaRatio = payload.settings.danmakuArea ?? 0.65;
      dmEngine.strokeMode = payload.settings.danmakuStroke || localStorage.getItem("bilidesk_dm_stroke") || "heavy";
      btnDanmaku.classList.toggle("active", dmEngine.enabled);
      dmEnabled.checked = dmEngine.enabled;
      dmOpacity.value = String(dmEngine.opacity);
      if (dmOpacityVal) dmOpacityVal.textContent = `${Math.round(dmEngine.opacity * 100)}%`;
      dmScale.value = String(dmEngine.scale);
      if (dmScaleVal) dmScaleVal.textContent = `${Number(dmEngine.scale).toFixed(1)}x`;
      if (dmStroke) dmStroke.value = dmEngine.strokeMode;
      dmArea.value = String(dmEngine.areaRatio);
    }

    renderQualityMenu(payload.qualities, payload.currentQuality);
  }

  async function loadMedia(payload) {
    const myGen = ++loadGeneration;
    isLiveMode = false;
    stage.classList.remove("live-mode");
    stopAllSessions();

    showLoading(true, "正在缓冲视频...");
    applyCommonPayloadUI(payload);
    if (payload.danmaku) dmEngine.setItems(payload.danmaku);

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
    stopAllSessions();
    dmEngine.setItems([]);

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

  video.addEventListener("play", syncPlayState);
  video.addEventListener("pause", syncPlayState);
  video.addEventListener("waiting", () => showLoading(true, "正在缓冲..."));
  video.addEventListener("playing", () => showLoading(false));
  video.addEventListener("canplay", () => showLoading(false));
  video.addEventListener("ended", () => {
    wakeHud();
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
    isAdjustingVolume = false;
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
  window.addEventListener("mousemove", wakeHud);
  window.addEventListener("pointermove", wakeHud);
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
      if (e.target && e.target.closest && e.target.closest(".menu, .popover")) return;
      e.preventDefault();
      const delta = e.deltaY < 0 ? 0.05 : -0.05;
      video.muted = false;
      video.volume = clamp(Math.round((video.volume + delta) * 100) / 100, 0, 1);
      volumeSlider.value = String(video.volume);
      syncMuteState();
      showOsd(`音量 ${Math.round(video.volume * 100)}%`);
      wakeHud();
      postToHost("settingsChanged", { volume: video.volume });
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
  btnMute.addEventListener("click", () => {
    video.muted = !video.muted;
    syncMuteState();
    showOsd(video.muted ? "已静音" : `音量 ${Math.round(video.volume * 100)}%`);
    wakeHud();
  });

  volumeSlider.addEventListener("mousedown", () => {
    isAdjustingVolume = true;
    wakeHud();
  });
  volumeSlider.addEventListener("input", () => {
    video.muted = false;
    video.volume = parseFloat(volumeSlider.value);
    syncMuteState();
    wakeHud();
    postToHost("settingsChanged", { volume: video.volume });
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

  dmOpacity.addEventListener("input", () => {
    dmEngine.opacity = parseFloat(dmOpacity.value);
    if (dmOpacityVal) dmOpacityVal.textContent = `${Math.round(dmEngine.opacity * 100)}%`;
    dmEngine.needsStaticRedraw = true;
    postToHost("settingsChanged", { danmakuOpacity: dmEngine.opacity });
  });
  dmScale.addEventListener("input", () => {
    dmEngine.scale = parseFloat(dmScale.value);
    if (dmScaleVal) dmScaleVal.textContent = `${dmEngine.scale.toFixed(1)}x`;
    dmEngine.needsStaticRedraw = true;
    postToHost("settingsChanged", { danmakuScale: dmEngine.scale });
  });
  if (dmStroke) {
    dmStroke.addEventListener("change", () => {
      dmEngine.strokeMode = dmStroke.value || "heavy";
      try { localStorage.setItem("bilidesk_dm_stroke", dmEngine.strokeMode); } catch {}
      dmEngine.needsStaticRedraw = true;
      postToHost("settingsChanged", { danmakuStroke: dmEngine.strokeMode });
    });
  }
  dmArea.addEventListener("change", () => {
    dmEngine.areaRatio = parseFloat(dmArea.value);
    postToHost("settingsChanged", { danmakuArea: dmEngine.areaRatio });
  });

  btnAudioOnly.addEventListener("click", () => {
    audioOnlyMode = !audioOnlyMode;
    btnAudioOnly.classList.toggle("active", audioOnlyMode);
    audioOnlyOverlay.classList.toggle("hidden", !audioOnlyMode);
    showOsd(audioOnlyMode ? "已切换至纯音频模式" : "已恢复视频画面");
  });

  btnSpeed.addEventListener("click", (e) => {
    e.stopPropagation();
    const open = speedMenu.classList.contains("hidden");
    closeAllMenus();
    if (open) speedMenu.classList.remove("hidden");
  });

  speedMenu.querySelectorAll(".menu-item").forEach((el) => {
    el.addEventListener("click", () => {
      const rate = parseFloat(el.dataset.rate);
      video.playbackRate = rate;
      btnSpeed.textContent = `${rate}x`;
      speedMenu.querySelectorAll(".menu-item").forEach((m) => m.classList.remove("active"));
      el.classList.add("active");
      closeAllMenus();
      showOsd(`倍速 ${rate}x`);
      postToHost("settingsChanged", { playbackRate: rate });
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
    if (!e.target.closest(".popover-anchor")) closeAllMenus();
  });

  // Keyboard shortcuts
  window.addEventListener("keydown", (e) => {
    if (e.ctrlKey && e.code === "KeyK") {
      e.preventDefault();
      postToHost("focusSearch");
      return;
    }
    if (e.altKey && e.code === "ArrowLeft") {
      e.preventDefault();
      postToHost("goBack");
      return;
    }
    if (e.altKey || e.ctrlKey || e.metaKey || e.isComposing) return;
    if (e.target && (e.target.tagName === "INPUT" || e.target.tagName === "SELECT")) return;
    switch (e.code) {
      case "Space":
      case "KeyK":
        e.preventDefault();
        togglePlay();
        break;
      case "ArrowLeft":
        if (isLiveMode) break;
        e.preventDefault();
        video.currentTime = Math.max(0, (video.currentTime || 0) - 5);
        showOsd("-5 秒");
        break;
      case "ArrowRight":
        if (isLiveMode) break;
        e.preventDefault();
        video.currentTime = Math.min(video.duration || 0, (video.currentTime || 0) + 5);
        showOsd("+5 秒");
        break;
      case "ArrowUp":
        e.preventDefault();
        video.muted = false;
        video.volume = clamp(video.volume + 0.05, 0, 1);
        volumeSlider.value = String(video.volume);
        syncMuteState();
        showOsd(`音量 ${Math.round(video.volume * 100)}%`);
        break;
      case "ArrowDown":
        e.preventDefault();
        video.volume = clamp(video.volume - 0.05, 0, 1);
        volumeSlider.value = String(video.volume);
        syncMuteState();
        showOsd(`音量 ${Math.round(video.volume * 100)}%`);
        break;
      case "KeyM":
        video.muted = !video.muted;
        syncMuteState();
        showOsd(video.muted ? "已静音" : "取消静音");
        break;
      case "KeyD":
        dmEngine.enabled = !dmEngine.enabled;
        btnDanmaku.classList.toggle("active", dmEngine.enabled);
        dmEnabled.checked = dmEngine.enabled;
        if (!dmEngine.enabled) dmEngine.clearCanvas();
        showOsd(dmEngine.enabled ? "弹幕：开" : "弹幕：关");
        postToHost("settingsChanged", { danmakuEnabled: dmEngine.enabled });
        break;
      case "KeyF":
        postToHost("toggleFullscreen");
        break;
      case "KeyP":
        postToHost("toggleMiniPlayer");
        break;
      case "KeyT":
        postToHost("toggleSidebar");
        break;
      case "Escape":
        postToHost("exitFullscreen");
        break;
    }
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
          stopAllSessions();
          dmEngine.setItems([]);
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
        case "setMiniMode":
          stage.classList.toggle("mini-mode", Boolean(msg.enabled));
          wakeHud();
          break;
        case "setFullscreenMode":
          isFullscreenMode = Boolean(msg.enabled);
          stage.classList.toggle("fullscreen-mode", isFullscreenMode);
          btnExitFullscreenTop.classList.toggle("hidden", !isFullscreenMode);
          iconFsEnter.classList.toggle("hidden", isFullscreenMode);
          iconFsExit.classList.toggle("hidden", !isFullscreenMode);
          btnFullscreen.title = isFullscreenMode ? "退出全屏 (F / Esc)" : "全屏 (F)";
          wakeHud();
          break;
      }
    });
  }

  wakeHud();
  postToHost("ready");
})();

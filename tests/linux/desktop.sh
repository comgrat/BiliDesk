#!/usr/bin/env bash
set -euo pipefail
mkdir -p dist/checks dist/media
cd dist/media
# Generate audiovisual fixtures locally. No Bilibili account or remote video needed.
ffmpeg -v error -y -f lavfi -i testsrc2=size=480x270:rate=24 -f lavfi -i sine=frequency=440 \
  -t 18 -c:v libx264 -profile:v high -level 4.0 -g 48 -sc_threshold 0 -c:a aac fixture.mp4
for type in video audio; do
  ffmpeg -v error -y -i fixture.mp4 -map "0:${type:0:1}" -c copy \
    -movflags +frag_keyframe+empty_moov+dash+global_sidx -frag_duration 2000000 "$type.mp4"
done
ffmpeg -v error -y -i fixture.mp4 -c copy -hls_segment_type fmp4 -hls_time 2 -hls_list_size 0 live.m3u8
cd ../..
openbox >/dev/null 2>&1 &
wm=$!
export XDG_CONFIG_HOME="$RUNNER_TEMP/bilidesk-check"
export XDG_CACHE_HOME="$RUNNER_TEMP/bilidesk-cache"
dist/BiliDesk-linux-x86_64.AppImage --appimage-extract-and-run --remote-debugging-port=9222 --disable-gpu >dist/desktop.log 2>&1 &
pid=$!
trap 'kill "$pid" "$wm" 2>/dev/null || true; tail -40 dist/desktop.log' EXIT
timeout 150s node tests/linux/desktop.cjs

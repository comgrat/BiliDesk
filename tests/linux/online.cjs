// Optional read-only integration check. Uses a fresh guest session and never signs in.
const Backend = require('../../src/BiliDesk.Linux/host/backend.cjs')
const assert = require('node:assert/strict')
const backend = new Backend(require('node:path').resolve(process.argv[2]))

async function check(name, run) {
  try {
    const result = await run()
    assert(result, 'empty result')
    console.log(name, 'OK', result)
  } catch (e) {
    console.error(name, 'FAILED', e.message)
    process.exitCode = 1
  }
}

async function run() {
  const { origin, token } = await backend.ready
  const call = backend.call.bind(backend)
  await check('Guest', async () => !(await call('GetNav')).isLogin)
  await check('Recommendations', async () => (await call('GetRecommendedFeed')).length)
  await check('Popular', async () => (await call('GetPopular')).length)
  await check('Search', async () => (await call('SearchVideos', { keyword: '哔哩哔哩' })).length)
  await check('QR image (not scanned)', async () => {
    const qr = await call('GenerateQrCode')
    assert.equal((await call('PollQrCode', { qrcodeKey: qr.qrCodeKey })).state, 0)
    await call('CancelQr')
    await assert.rejects(call('PollQrCode', { qrcodeKey: qr.qrCodeKey }))
    return Boolean(qr.qrCodeKey && qr.image.startsWith('data:image/png;base64,iVBOR'))
  })
  await check('Bangumi timeline', async () => (await call('GetBangumiTimeline')).length)
  await check('Bangumi episodes', async () => {
    const { items } = await call('GetBangumiIndex')
    return (await call('GetBangumiSeasonDetail', { seasonId: items[0].seasonId })).episodes.length
  })
  await check('Live playlist', async () => {
    const { items } = await call('GetRecommendedLiveRooms')
    const { roomId } = await call('GetLiveRoomDetail', { roomId: items[0].roomId })
    const { liveStreams } = await call('GetLivePlayInfo', { realRoomId: roomId })
    for (const stream of liveStreams.slice(0, 3)) {
      const response = await fetch(origin + '/proxy?ref=live&url=' + encodeURIComponent(stream.rawUrl),
        { headers: { 'X-BiliDesk': token }, signal: AbortSignal.timeout(12000) })
      if (response.ok && (await response.text()).startsWith('#EXTM3U')) return true
    }
    return false
  })
  await check('Video', async () => {
    const video = await call('GetVideoDetail', { bvidOrAid: 'BV1xx411c7mD' })
    const { cid, bvid, aid } = video
    await check('Related', async () => (await call('GetRelatedVideos', { bvid })).length)
    await check('User space', async () => (await call('GetUserSpaceProfile', { mid: video.ownerMid })).mid === video.ownerMid)
    await check('Comments', async () => (await call('GetComments', { aid })).length)
    await check('Danmaku', async () => (await call('GetDanmaku', { cid })).length)
    const streams = await call('GetPlayUrl', { cid, bvid })
    for (const track of [streams.videoStreams[0], streams.audioStreams[0]]) {
      assert(track)
      const response = await fetch(track.proxyUrl, { headers: { 'X-BiliDesk': token, Range: 'bytes=0-127' } })
      assert.equal(response.status, 206)
      assert.equal((await response.arrayBuffer()).byteLength, 128)
    }
    return streams.currentQuality
  })
}
run().finally(() => backend.close())

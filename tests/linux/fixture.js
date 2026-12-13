// Intercept only the renderer's imported bridge in the isolated UI test.
const card = {
  bvid: 'BV1xx411c7mD', aid: '2', cid: '12', title: 'BiliDesk · 动画与音乐',
  authorName: '测试 UP 主', authorMid: '42', durationText: '00:18', durationSeconds: 18,
  viewCountText: '1.2万', pubDateText: '今天', coverUrl: 'https://i0.hdslb.com/test.png'
}
const cards = [card, { ...card, title: '独立游戏试玩', bvid: 'BV1GJ411x7h7' }]
const detail = {
  ...card, ownerName: card.authorName, ownerMid: card.authorMid, description: '简介',
  pages: ['第一集', '第二集'].map((displayTitle, i) => ({ cid: String(12+i), displayTitle, durationSeconds: 18 }))
}
const room = { ...card, title: '直播测试', isLive: true, roomId: '95', uid: '55', anchorName: '主播' }
const season = {
  ...card, title: '番剧测试', seasonId: '17', episodeId: '1221', seasonTypeName: '番剧',
  episodes: [{ ...card, epId: '1221', displayTitle: '第 1 话' }]
}
const list = { items: cards, hasMore: false }
const streams = {
  currentQuality: 80, qualities: [{ id: 80, label: '1080P', available: true }],
  videoStreams: [window.tracks.video], audioStreams: [window.tracks.audio]
}
const data = {
  GetNav: { isLogin: false }, GetPopular: cards.slice(1), GetRecommendedFeed: cards,
  GetVideoDetail: detail, GetRelatedVideos: cards, GetPlayUrl: streams,
  SearchVideos: [{ ...card, title: 'Linux 开发' }],
  GetDanmaku: [{ timeSeconds: 1, mode: 1, fontSize: 25, hexColor: '#FFFFFF', content: '测试弹幕' }],
  GetComments: [{ rpid: '90123456789012345', authorName: '访客', message: '测试评论', previewReplies: [] }],
  GetRecommendedLiveRooms: { items: [room], hasMore: false }, GetLiveRoomDetail: room,
  GetLivePlayInfo: { liveStreams: [{ codec: 'avc', rawUrl: 'https://fixture.invalid/live.m3u8' }] },
  StartLiveChat: {}, StopLiveChat: {}, ReadLiveChat: [{ userName: '听众', content: '直播弹幕' }],
  GetBangumiIndex: { items: [season], hasMore: false }, GetBangumiTimeline: [],
  GetBangumiSeasonDetail: season, GetBangumiPlayUrl: streams,
  GetUserSpaceProfile: { mid: '42', name: card.authorName }, GetUserSpaceVideos: list,
  GenerateQrCode: { image: card.coverUrl, qrCodeKey: 'not-a-key' },
  PollQrCode: { state: 0, message: '请扫码' }
}

export const desk = {
  ...window.desk,
  api: async (name, args) => {
    if (Object.hasOwn(data, name)) return structuredClone(data[name])
    if (['LoadSettings','SaveSettings','ReadCache','WriteCache','ClearCache','PersistentLogin',
         'CancelExtension','ResolveVideoIdentifier'].includes(name)) return window.desk.api(name, args)
    throw Error('Unexpected call: ' + name)
  }
}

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
const collection = {
  title: '测试合集',
  sections: [{ episodes: ['BV1col000001', 'BV1col000002'].map((bvid, i) => ({
    bvid, aid: String(20 + i), cid: String(30 + i), title: '合集视频 ' + (i + 1), index: i + 1
  })) }]
}
const room = { ...card, title: '直播测试', isLive: true, roomId: '95', uid: '55', anchorName: '主播' }
const season = {
  ...card, title: '番剧测试', seasonId: '17', episodeId: '1221', seasonTypeName: '番剧',
  episodes: [{ ...card, epId: '1221', displayTitle: '第 1 话' },
    { ...cards[1], cid: '33', aid: '23', epId: '1222', displayTitle: '第 2 话' }]
}
const list = { items: cards, hasMore: false }
const account = { isLogin: true, mid: '147', userName: '离线测试账号', level: 5, coins: 10 }
const comment = {
  rpid: '90123456789012345', authorName: '访客', authorMid: '77',
  message: '测试评论', previewReplies: [], replyCount: 1, likeCount: '9'
}
const reply = {
  ...comment, rootRpid: comment.rpid, rpid: '90123456789012346', authorName: '回帖者',
  message: '测试回复', replyCount: 0
}
const ok = { ok: true, message: '模拟操作成功' }
const streams = {
  currentQuality: 80, qualities: [{ id: 80, label: '1080P', available: true }],
  videoStreams: [window.tracks.video], audioStreams: [window.tracks.audio]
}
const data = {
  GetNav: { isLogin: false }, GetPopular: cards.slice(1), GetRecommendedFeed: cards,
  GetVideoDetail: detail, GetRelatedVideos: cards, GetPlayUrl: streams,
  SearchVideos: [{ ...card, title: 'Linux 开发' }],
  GetDanmaku: [{ timeSeconds: 1, mode: 1, fontSize: 25, hexColor: '#FFFFFF', content: '测试弹幕', displayContent: '测试弹幕' }],
  GetPlayerSubtitles: [{ id: '1', lan: 'ai-zh', lanDoc: '中文（自动生成）', subtitleUrl: 'https://aisubtitle.hdslb.com/test.json', isAi: true }],
  GetSubtitleCues: [{ from: 0.5, to: 4.5, location: 2, content: '离线测试字幕' }],
  GetComments: [comment], GetSubReplies: { replies: [reply], totalCount: 1, hasMore: false },
  GetVideoRelationStatus: { isLiked: false, coinsGiven: 0, isFavorited: true, isFollowingOwner: false },
  GetDynamicVideos: list, GetWatchLater: cards, GetHistory: list, GetFavoriteResources: list,
  GetFavoriteFolders: [
    { id: '91234567890123456', title: '默认收藏夹', displayTitle: '默认收藏夹 (2)', isSelected: true },
    { id: '99', title: '游戏', displayTitle: '游戏 (2)', isSelected: false }
  ],
  GetFollowedLiveRooms: [room], GetMyBangumiFollowList: { items: [season], hasMore: false },
  GetRecommendedLiveRooms: { items: [room], hasMore: false }, GetLiveRoomDetail: room,
  GetLivePlayInfo: { liveStreams: [{ codec: 'avc', rawUrl: 'https://fixture.invalid/live.m3u8' }] },
  StartLiveChat: {}, StopLiveChat: {}, ReadLiveChat: [{ userName: '听众', content: '直播弹幕' }],
  GetBangumiIndex: { items: [season], hasMore: false },
  GetBangumiTimeline: [{ dayLabel: '今天', isToday: true, episodes: [season] }, { dayLabel: '明天', episodes: [] }],
  GetBangumiSeasonDetail: season, GetBangumiPlayUrl: streams,
  GetUserSpaceProfile: { mid: '42', name: card.authorName }, GetUserSpaceVideos: list,
  GenerateQrCode: { image: card.coverUrl, qrCodeKey: 'not-a-key' },
  PollQrCode: { state: 0, message: '请扫码' },
  AddWatchLater: ok, LikeVideo: ok, CoinVideo: ok, ModifyFollow: ok, ModifyBangumiFollow: ok,
  UpdateVideoFavorites: ok, LikeComment: ok, ReportHeartbeat: ok, SendDanmaku: ok, SendLiveDanmaku: ok,
  TripleVideo: { ...ok, liked: true, coined: true, favorited: true }
}

// Do not forward account actions or speech to the real Bilibili service.
// Only the isolated runner's local cache, settings and window are exercised.
const calls = window.fixtureCalls = []
let nextReply = 90123456789012347n
export const desk = {
  window: name => window.desk.window(name),
  api: async (name, args) => {
    if (name !== 'ReadLiveChat') calls.push({ name, args: structuredClone(args) })
    if (name === 'WebLogin') return (data.GetNav = account)
    if (name === 'Logout') {
      data.GetNav = { isLogin: false }
      return window.desk.api('ClearCache')
    }
    if (name === 'ResolveInput') {
      const text = String(args.rawInput || '').trim()
      const room = text.match(/(?:live\.bilibili\.com\/(?:(?:blanc|h5|newh5)\/)?|^live[:：]\s*)(\d+)/i)
      if (room) return { kind: 'live', roomId: room[1] }
      const space = text.match(/(?:space\.bilibili\.com\/|m\.bilibili\.com\/space\/|^(?:uid|space)[:：]\s*)(\d+)/i)
      if (space) return { kind: 'space', mid: space[1] }
      const show = text.match(/(?:bangumi\/play\/|^)(ss|ep)(\d+)$/i)
      if (show) return show[1].toLowerCase() === 'ss'
        ? { kind: 'bangumi', seasonId: show[2] }
        : { kind: 'bangumi', epId: show[2] }
      const bv = text.match(/BV[a-zA-Z0-9]{10}/i)?.[0]
      if (bv) {
        const p = text.match(/[?&]p=(\d+)/i)?.[1]
        return { kind: 'video', bvidOrAid: 'BV' + bv.slice(2), ...(p ? { page: Number(p) } : {}) }
      }
      const av = text.match(/^av(\d+)$/i)
      if (av) return { kind: 'video', bvidOrAid: 'av' + av[1] }
      return null
    }
    if (name === 'ResolveVideoIdentifier') return args.rawInput.match(/BV[a-zA-Z0-9]{10}/)?.[0] || null
    if (name === 'GetVideoDetail') {
      const episode = collection.sections[0].episodes.find(ep => ep.bvid === args.bvidOrAid)
      if (episode) return structuredClone({ ...detail, ...episode, pages: [], collection })
      if (args.bvidOrAid === cards[1].bvid) return structuredClone({ ...detail, ...cards[1], pages: [] })
    }
    if (name === 'SendComment') return { ...ok, rpid: String(nextReply++) }
    if (['PersistentLogin', 'CancelExtension', 'CancelQr'].includes(name)) return false
    // Ignore pre-fixture guest feeds from the initial native smoke test.
    if (name === 'ReadCache' && !data.GetNav.isLogin) return null
    if (Object.hasOwn(data, name)) return structuredClone(data[name])
    if (['LoadSettings','SaveSettings','ReadCache','WriteCache','ClearCache'].includes(name))
      return window.desk.api(name, args)
    throw Error('Unexpected call: ' + name)
  }
}

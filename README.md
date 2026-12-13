# BiliDesk — 极简剧场风 B 站桌面客户端

从 [Releases](https://github.com/comgrat/BiliDesk/releases) 选择对应平台的文件。

**Windows 10 / 11**　解压 `BiliDesk-win-x64-Portable.zip`，双击 `BiliDesk.exe`。已内置 .NET 9，需 WebView2。

**Linux x86_64 预览版**　下载 `BiliDesk-linux-x86_64.AppImage` 和同名 `.sha256` 文件，在下载目录执行以下命令。

```sh
sha256sum -c BiliDesk-linux-x86_64.AppImage.sha256 &&
chmod +x BiliDesk-linux-x86_64.AppImage &&
./BiliDesk-linux-x86_64.AppImage
```

Linux 版内置 Electron 和 .NET 10，复用 Windows 版的 B 站接口、播放器和直播弹幕服务。无需 Wine。建议使用带中文字体的桌面环境。系统未提供 FUSE 时可加 `--appimage-extract-and-run` 启动。窗口置顶和定位取决于桌面环境。详见 [Linux 运行、构建和测试](packaging/linux/README.md)。

## 返回首页时继续看

播放视频、番剧或直播时，返回首页或切换到其他列表，原画面会留在主窗口右下角。用悬浮窗上的 ⇄ 切换到另一侧，点击“回到画面”恢复播放页，点击 × 停止播放。想让画面浮在其他应用上方时，按 `P` 或点底栏“小窗”。

## 主要特性
- **免扩展登录**：点击左下角账号区扫码，或打开官方 HTTPS 登录窗使用短信或密码登录。Windows 使用 DPAPI 加密登录凭据。Linux 使用系统密钥环加密保存，密钥环不可用时仅保留本次会话。
- **清爽剧场 UI**：极简深色剧场风 / 清爽浅色风 / 跟随系统切换；自适应铺满网格、下滑自动加载、封面悬停快捷「+稍后再看」、首页/热门/动态/收藏/历史/UP 主空间全链路内存与磁盘缓存秒切。
- **视频 & 直播全支持**：
  - 视频：原生 DASH 1080P/4K 播放、60fps Canvas 弹幕、真·一键三连、投币、指定收藏夹勾选、实时发弹幕与评论、UP 主个人空间主页；
  - 直播：热门与关注正在播、分区筛选、原生 HLS-fMP4 拉流、实时 WebSocket 弹幕聊天室与发直播弹幕。
- **桌面独占体验**：顶部 `Ctrl+K` 支持搜视频或直接粘贴 `BV号 / bilibili.com / live.bilibili.com` 链接秒开；看视频或直播时按 `P` 一键缩成**右下角置顶迷你小窗（不断流）**。

## 常用快捷键
| 快捷键 | 功能 |
| :--- | :--- |
| `Ctrl + K` | 聚焦顶部搜索 / BV 号 / 直播间直达栏 |
| `Alt + Left` | 返回上一页 |
| `P` | 切换 / 退出 置顶迷你小窗 |
| `Space` / `K` | 播放 / 暂停 |
| `←` / `→` | 快退 / 快进 5 秒（视频） |
| `↑` / `↓` | 音量 ±5% |
| `D` | 弹幕开关 |
| `M` | 静音开关 |
| `T` | 折叠 / 展开右侧栏 / 聊天室 |
| `F` / 双击画面 | 切换全屏（`Esc` 退出） |

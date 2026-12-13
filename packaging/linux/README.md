# Linux x86_64

## 运行

在 [Releases](https://github.com/comgrat/BiliDesk/releases) 下载 `BiliDesk-linux-x86_64.AppImage` 与 `BiliDesk-linux-x86_64.AppImage.sha256`。两个文件应放在同一目录。

```bash
sha256sum -c BiliDesk-linux-x86_64.AppImage.sha256 &&
chmod +x BiliDesk-linux-x86_64.AppImage &&
./BiliDesk-linux-x86_64.AppImage
```

- 面向 x86_64 桌面 Linux。包内含 .NET 10 与 Electron，仍需桌面环境、GTK 3、NSS、音频支持和中文字体。尚未提供 ARM64 构建。
- 如 FUSE 不可用，可执行 `./BiliDesk-linux-x86_64.AppImage --appimage-extract-and-run`。这会在启动时临时解包。
- 请使用普通用户运行。若系统限制无特权用户命名空间，Electron 沙箱可能无法初始化。请参考 [AppImage 沙箱说明](https://docs.appimage.org/user-guide/troubleshooting/electron-sandboxing.html)，按发行版策略配置。请保留 Chromium 沙箱。
- 按 `P` 切换置顶小窗。Wayland 下的定位和置顶由合成器控制，可能与 X11 不同。分辨率、可选清晰度和直播线路还取决于账号权限、地区、编码与上游接口。

## 账号与本地数据

点击左下角账号区域可扫码或打开官方登录页。官方登录窗口使用独立的临时浏览器会话。若系统提供 GNOME Secret Service 或 KWallet，客户端通过 [Electron safeStorage](https://www.electronjs.org/docs/latest/api/safe-storage) 加密保存登录凭证。若只能使用 `basic_text`，客户端不会保存登录凭证。

在偏好设置里可打开配置目录，查看 `settings.json` 和列表缓存。退出登录会清理本地会话和列表缓存。可选的浏览器扩展会在点击“打开配套扩展目录”时复制到配置目录，避免 AppImage 卸载后扩展路径失效。

## 从源码构建

在 x86_64 Linux 上安装 .NET 10 SDK、bash、curl、unzip、file 和 desktop-file-utils。在仓库根目录运行以下命令。

```bash
dotnet run --project tests/linux/backend -c Release
bash packaging/linux/build.sh
```

脚本使用固定版本的 Electron、appimagetool 和 AppImage runtime。每次下载后先校验 SHA-256，产物位于 `dist/`。Windows 的 WPF 项目仍独立构建，不需要 Linux 工具链。

## 测试与发布

[桌面客户端工作流](../../.github/workflows/desktop.yml) 在 Ubuntu 22.04 上构建，再由 Xvfb 和 Openbox 运行打包后的应用。桌面测试工具及依赖版本见工作流。测试生成 H.264/AAC 片段，检查 DASH 分轨和 HLS-fMP4 解码、播放控制、弹幕、侧栏、窗口切换和偏好保存。账号交互使用模拟数据，避免向真实用户发送消息或消费硬币。游客在线播放检查独立记录，网络或地区限制可能导致该项无法确认。

另可用以下命令检查真实游客接口。此命令会联网读取公开内容，不使用已有账号。

```bash
dotnet publish src/BiliDesk.Linux -c Release -r linux-x64 --self-contained true -o dist/service
node tests/linux/online.cjs dist/service
```

每次推送至 main 都会构建 Windows 和 Linux 测试包。发布时先同步两个项目版本号，并在 `packaging/notes/v版本号.md` 写好发布说明。从 main 手动运行 BiliDesk Desktop，勾选 `publish` 即可在两端测试和校验都通过后创建带附件的 Release。不勾选则仅生成测试包。若通过 GitHub 页面直接发布 Release，工作流也会构建并追加两端的包和校验文件，不覆盖已有附件。

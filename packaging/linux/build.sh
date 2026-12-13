#!/usr/bin/env bash
# Requires x86_64 Linux, .NET SDK 10, curl, unzip and file.
set -euo pipefail
cd "$(dirname "$0")/../.."
[[ $(uname -sm) == 'Linux x86_64' ]]
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
dir=$work/BiliDesk.AppDir
bin=$dir/usr/bin
app=$bin/resources/app
mkdir -p "$bin" dist

download() {
  curl -fsSL --retry 4 --retry-all-errors "$1" -o "$work/$2"
  echo "$3  $work/$2" | sha256sum --check
}

download https://github.com/electron/electron/releases/download/v45.7.0/electron-v45.7.0-linux-x64.zip electron.zip \
  12d485d751fd7b301898d7186704f8826e639d9d246be12edc7f3bb0090e768d
download https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage tool \
  ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0
download https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64 runtime \
  2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d

unzip -q "$work/electron.zip" -d "$bin"
mv "$bin/electron" "$bin/BiliDesk"
rm -f "$bin/resources/default_app.asar"
cp -R src/BiliDesk.Linux/host "$app"
cp -R browser-extension "$app/"
dotnet publish src/BiliDesk.Linux -c Release -r linux-x64 --self-contained true -o "$app/service"
cp packaging/linux/{AppRun,BiliDesk.desktop} "$dir/"
cp browser-extension/icons/icon128.png "$dir/BiliDesk.png"
chmod +x "$dir/AppRun" "$bin/BiliDesk" "$app/service/BiliDesk.Linux" "$work/tool"
output=dist/BiliDesk-linux-x86_64.AppImage
ARCH=x86_64 "$work/tool" --appimage-extract-and-run --runtime-file "$work/runtime" "$dir" "$output"
chmod +x "$output"
(cd dist && sha256sum BiliDesk-linux-x86_64.AppImage > BiliDesk-linux-x86_64.AppImage.sha256)

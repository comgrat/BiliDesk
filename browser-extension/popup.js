(async function () {
  const desc = document.getElementById("desc");
  const btn = document.getElementById("btnSync");
  const msg = document.getElementById("msg");

  const stored = await chrome.storage.local.get("bilidesk_pending_auth");
  const pending = stored.bilidesk_pending_auth;
  const login = await chrome.runtime.sendMessage({ type: "CHECK_LOGIN_STATUS" });

  if (!pending || Date.now() - pending.ts > 8 * 60 * 1000) {
    desc.textContent = "目前没有待授权请求。请先在 BiliDesk 客户端中点击「用外部浏览器登录」。";
    btn.disabled = true;
    return;
  }

  desc.textContent = login?.loggedIn
    ? `检测到 BiliDesk (端口 ${pending.port}) 正在等待授权，当前浏览器已登录 B 站。`
    : "请先在当前浏览器登录 bilibili.com，然后点击下方按钮完成同步。";
  btn.disabled = false;

  btn.addEventListener("click", async () => {
    btn.disabled = true;
    msg.className = "";
    msg.textContent = "正在同步...";
    const res = await chrome.runtime.sendMessage({
      type: "AUTHORIZE_BILIDESK",
      port: pending.port,
      state: pending.state
    });
    if (res?.ok) {
      msg.className = "ok";
      msg.textContent = `✓ ${res.message}`;
    } else {
      btn.disabled = false;
      msg.className = "err";
      msg.textContent = res?.message || "授权失败";
    }
  });
})();

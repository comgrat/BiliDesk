const ALLOWED_COOKIE_NAMES = new Set([
  "SESSDATA",
  "bili_jct",
  "DedeUserID",
  "DedeUserID__ckMd5",
  "sid",
  "buvid3",
  "buvid4",
  "b_nut"
]);

async function collectBiliCookies() {
  const all = await chrome.cookies.getAll({ domain: "bilibili.com" });
  const map = {};
  for (const c of all) {
    if (ALLOWED_COOKIE_NAMES.has(c.name) && c.value) {
      map[c.name] = c.value;
    }
  }
  return map;
}

async function sendAuthToBiliDesk(port, state) {
  const numericPort = Number(port);
  if (!Number.isInteger(numericPort) || numericPort < 1024 || numericPort > 65535) {
    return { ok: false, message: "本地端口无效" };
  }
  if (!state || typeof state !== "string") {
    return { ok: false, message: "缺少授权校验码 state" };
  }

  const cookies = await collectBiliCookies();
  if (!cookies.SESSDATA) {
    return {
      ok: false,
      needLogin: true,
      message: "当前浏览器尚未登录 B 站，请先登录 B 站后再点击授权"
    };
  }

  try {
    const resp = await fetch(`http://127.0.0.1:${numericPort}/auth/callback`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ state, cookies })
    });
    const data = await resp.json().catch(() => ({}));
    if (resp.ok && data.ok) {
      await chrome.storage.local.remove("bilidesk_pending_auth");
      return { ok: true, message: data.message || "授权成功" };
    }
    return { ok: false, message: data.message || `客户端拒绝请求 (${resp.status})` };
  } catch (err) {
    return {
      ok: false,
      message: "无法连接到本地 BiliDesk 客户端，请确认客户端正在运行并处于等待授权状态"
    };
  }
}

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (!msg || !msg.type) return;

  if (msg.type === "CHECK_LOGIN_STATUS") {
    collectBiliCookies()
      .then((cookies) => sendResponse({ loggedIn: Boolean(cookies.SESSDATA) }))
      .catch(() => sendResponse({ loggedIn: false }));
    return true;
  }

  if (msg.type === "AUTHORIZE_BILIDESK") {
    sendAuthToBiliDesk(msg.port, msg.state)
      .then((res) => sendResponse(res))
      .catch((err) => sendResponse({ ok: false, message: String(err) }));
    return true;
  }
});

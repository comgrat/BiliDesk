(async function () {
  const params = new URLSearchParams(window.location.search);
  let port = params.get("port");
  let state = params.get("state");
  const isAuthLaunch = params.get("bilidesk_auth") === "1";

  if (isAuthLaunch && port && state) {
    await chrome.storage.local.set({
      bilidesk_pending_auth: { port, state, ts: Date.now() }
    });
  } else {
    const stored = await chrome.storage.local.get("bilidesk_pending_auth");
    const pending = stored.bilidesk_pending_auth;
    if (pending && Date.now() - pending.ts < 8 * 60 * 1000) {
      port = pending.port;
      state = pending.state;
    } else {
      return;
    }
  }

  if (!port || !state) return;

  // Verify the local BiliDesk client is still waiting for auth before showing banner
  try {
    const statusResp = await fetch(`http://127.0.0.1:${Number(port)}/auth/status`);
    const statusData = await statusResp.json();
    if (!statusData.waitingAuth) {
      await chrome.storage.local.remove("bilidesk_pending_auth");
      return;
    }
  } catch {
    return;
  }

  const loginInfo = await chrome.runtime.sendMessage({ type: "CHECK_LOGIN_STATUS" });

  const host = document.createElement("div");
  host.id = "bilidesk-auth-banner-root";
  const shadow = host.attachShadow({ mode: "closed" });

  shadow.innerHTML = `
    <style>
      .card {
        position: fixed;
        top: 20px;
        right: 20px;
        z-index: 2147483647;
        width: 340px;
        padding: 18px 20px;
        border-radius: 16px;
        background: rgba(18, 20, 28, 0.96);
        color: #f3f4f8;
        font-family: "Segoe UI", "Microsoft YaHei UI", sans-serif;
        box-shadow: 0 20px 50px rgba(0, 0, 0, 0.45), 0 0 0 1px rgba(255, 255, 255, 0.08);
        backdrop-filter: blur(16px);
      }
      .hdr {
        display: flex;
        align-items: center;
        gap: 10px;
        margin-bottom: 10px;
      }
      .dot {
        width: 10px;
        height: 10px;
        border-radius: 50%;
        background: #fb7299;
        box-shadow: 0 0 10px #fb7299;
      }
      .title {
        font-size: 15px;
        font-weight: 600;
        flex: 1;
      }
      .close {
        background: transparent;
        border: none;
        color: #9aa3b5;
        font-size: 16px;
        cursor: pointer;
        padding: 2px 6px;
        border-radius: 6px;
      }
      .close:hover { background: rgba(255,255,255,0.08); color: #fff; }
      .desc {
        font-size: 13px;
        line-height: 1.55;
        color: #b5bdd0;
        margin-bottom: 14px;
      }
      .actions {
        display: flex;
        gap: 10px;
      }
      button.primary {
        flex: 1;
        padding: 9px 14px;
        border-radius: 10px;
        border: none;
        background: #fb7299;
        color: #fff;
        font-size: 13px;
        font-weight: 600;
        cursor: pointer;
        transition: opacity 0.15s, transform 0.1s;
      }
      button.primary:hover { opacity: 0.92; }
      button.primary:disabled { opacity: 0.55; cursor: wait; }
      button.secondary {
        padding: 9px 14px;
        border-radius: 10px;
        border: 1px solid rgba(255,255,255,0.12);
        background: rgba(255,255,255,0.05);
        color: #d6dce8;
        font-size: 13px;
        cursor: pointer;
      }
      button.secondary:hover { background: rgba(255,255,255,0.1); }
      .status {
        margin-top: 10px;
        font-size: 12px;
        color: #9aa3b5;
      }
      .status.ok { color: #34d399; }
      .status.err { color: #f87171; }
    </style>
    <div class="card">
      <div class="hdr">
        <span class="dot"></span>
        <span class="title">BiliDesk 登录授权</span>
        <button class="close" id="btnClose" title="关闭">✕</button>
      </div>
      <div class="desc" id="descText">
        ${loginInfo?.loggedIn
          ? "检测到当前浏览器已登录 B 站。点击下方按钮将登录态仅回传至本机 127.0.0.1 的 BiliDesk 客户端。"
          : "当前浏览器尚未登录 B 站。请先在页面右上角完成登录，再点击下方按钮同步到 BiliDesk。"}
      </div>
      <div class="actions">
        <button class="primary" id="btnAuth">确认授权并同步</button>
        <button class="secondary" id="btnCancel">取消</button>
      </div>
      <div class="status" id="statusText"></div>
    </div>
  `;

  document.documentElement.appendChild(host);

  const btnAuth = shadow.getElementById("btnAuth");
  const btnCancel = shadow.getElementById("btnCancel");
  const btnClose = shadow.getElementById("btnClose");
  const statusText = shadow.getElementById("statusText");

  const dismiss = async () => {
    await chrome.storage.local.remove("bilidesk_pending_auth");
    host.remove();
  };

  btnCancel.addEventListener("click", dismiss);
  btnClose.addEventListener("click", () => host.remove());

  btnAuth.addEventListener("click", async () => {
    btnAuth.disabled = true;
    statusText.className = "status";
    statusText.textContent = "正在回传并校验登录态...";

    const result = await chrome.runtime.sendMessage({
      type: "AUTHORIZE_BILIDESK",
      port,
      state
    });

    if (result?.ok) {
      statusText.className = "status ok";
      statusText.textContent = `✓ ${result.message}，现在可以关闭此标签页返回客户端`;
      btnAuth.textContent = "已授权 ✓";
    } else {
      btnAuth.disabled = false;
      statusText.className = "status err";
      statusText.textContent = result?.message || "授权失败，请重试";
    }
  });
})();

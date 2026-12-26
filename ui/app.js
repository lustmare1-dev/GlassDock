const dock = document.getElementById("dock");
const tooltip = document.getElementById("tooltip");
const pinnedList = document.getElementById("pinnedList");
const runningList = document.getElementById("runningList");
const runningDivider = document.getElementById("runningDivider");
const winBtn = document.getElementById("winBtn");
const trayBtn = document.getElementById("trayBtn");
const volBtn = document.getElementById("volBtn");
const volIcon = document.getElementById("volIcon");
const exitBtn = document.getElementById("exitBtn");
const clockTime = document.getElementById("clockTime");
const clockDate = document.getElementById("clockDate");

const i18n = {
  en: {
    winMenu: "Windows Menu",
    tray: "Tray",
    volume: "Volume",
    muted: "Muted",
    exit: "Close dock"
  },
  ru: {
    winMenu: "Меню Windows",
    tray: "Трей",
    volume: "Громкость",
    muted: "Звук выключен",
    exit: "Закрыть док"
  }
};

let currentState = { pinned: [], running: [], volume: 50, muted: false };
let openKind = null;
let wantVisible = true;
let showTimer = null;
let currentLang = "en";

function send(payload) {
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(payload);
  }
}

function t(key) {
  return (i18n[currentLang] || i18n.en)[key] || key;
}

function readTheme() {
  try { return localStorage.getItem("dockTheme") || "transparent"; }
  catch { return "transparent"; }
}

function readLang() {
  try { return localStorage.getItem("dockLang") || "en"; }
  catch { return "en"; }
}

function applyTheme(theme) {
  const ok = ["light", "dark", "transparent"];
  const th = ok.includes(theme) ? theme : "transparent";
  document.documentElement.dataset.theme = th;
  try { localStorage.setItem("dockTheme", th); } catch {}
  send({ type: "syncTheme", theme: th });
}

function applyStaticLabels() {
  winBtn.dataset.label = t("winMenu");
  trayBtn.dataset.label = t("tray");
  exitBtn.dataset.label = t("exit");
  volBtn.dataset.label = currentState.muted
    ? t("muted")
    : t("volume") + " " + currentState.volume + "%";
}

function applyLang(lang) {
  currentLang = lang === "ru" ? "ru" : "en";
  try { localStorage.setItem("dockLang", currentLang); } catch {}
  applyStaticLabels();
  send({ type: "syncLang", lang: currentLang });
}

applyTheme(readTheme());
applyLang(readLang());

function syncWidth() {
  const rect = dock.getBoundingClientRect();
  const w = Math.max(Math.ceil(rect.width) + 140, 380);
  send({ type: "resize", width: w });
}

function updateClock() {
  const now = new Date();
  const hh = String(now.getHours()).padStart(2, "0");
  const mm = String(now.getMinutes()).padStart(2, "0");
  const dd = String(now.getDate()).padStart(2, "0");
  const mo = String(now.getMonth() + 1).padStart(2, "0");
  clockTime.textContent = hh + ":" + mm;
  clockDate.textContent = dd + "." + mo;
}
updateClock();
setInterval(updateClock, 1000);

function showTooltip(el) {
  if (openKind) return;
  const text = el && el.dataset ? el.dataset.label : "";
  if (!text) return;

  tooltip.textContent = text;
  tooltip.classList.remove("hidden");
  const aRect = el.getBoundingClientRect();
  const tRect = tooltip.getBoundingClientRect();
  let left = aRect.left + aRect.width / 2 - tRect.width / 2;
  left = Math.max(10, Math.min(window.innerWidth - tRect.width - 10, left));
  tooltip.style.left = Math.round(left) + "px";
  void tooltip.offsetHeight;
  tooltip.classList.add("show");
}

function hideTooltip() {
  tooltip.classList.remove("show");
  tooltip.classList.add("hidden");
}

dock.addEventListener("pointerover", (e) => {
  const it = e.target.closest(".dock-item");
  if (it) showTooltip(it);
});

dock.addEventListener("pointerout", (e) => {
  const from = e.target.closest(".dock-item");
  const to = e.relatedTarget ? e.relatedTarget.closest(".dock-item") : null;
  if (from && from !== to) hideTooltip();
});

function getVolumeSvg(level, muted) {
  const base = '<polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/>';
  if (muted || level === 0) {
    return base +
      '<line x1="22" y1="9" x2="16" y2="15"/>' +
      '<line x1="16" y1="9" x2="22" y2="15"/>';
  }
  if (level < 45) {
    return base + '<path d="M15.54 8.46a5 5 0 0 1 0 7.07"/>';
  }
  return base +
    '<path d="M15.54 8.46a5 5 0 0 1 0 7.07"/>' +
    '<path d="M19.07 4.93a10 10 0 0 1 0 14.14"/>';
}

function centerX(el) {
  const r = el.getBoundingClientRect();
  return Math.round(r.left + r.width / 2);
}

function setActiveBtn(kind) {
  openKind = kind || null;
  winBtn.classList.toggle("popup-active", kind === "windows");
  trayBtn.classList.toggle("popup-active", kind === "tray");
  volBtn.classList.toggle("popup-active", kind === "volume");
  if (kind) hideTooltip();
}

function createAppButton(item) {
  const btn = document.createElement("button");
  btn.className = item.active ? "dock-item active-app" : "dock-item";
  btn.dataset.label = item.name;

  if (item.icon) {
    const img = document.createElement("img");
    img.className = "app-icon";
    img.src = item.icon;
    btn.appendChild(img);
  } else {
    btn.innerHTML =
      '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">' +
      '<rect x="4" y="4" width="16" height="16" rx="3"/></svg>';
  }

  if (item.running) {
    const dot = document.createElement("span");
    dot.className = "indicator";
    btn.appendChild(dot);
  }

  btn.addEventListener("click", (e) => {
    e.stopPropagation();
    send({ type: "activate", hwnd: item.hwnd, exePath: item.exePath });
  });

  btn.addEventListener("contextmenu", (e) => {
    e.preventDefault();
    e.stopPropagation();
    hideTooltip();
    send({
      type: "openPopup",
      kind: "app",
      x: centerX(btn),
      name: item.name,
      exePath: item.exePath,
      pinned: item.pinned,
      running: item.running,
      hwnd: item.hwnd
    });
  });

  return btn;
}

function renderState() {
  pinnedList.innerHTML = "";
  for (const item of currentState.pinned) {
    pinnedList.appendChild(createAppButton(item));
  }

  runningList.innerHTML = "";
  for (const item of currentState.running) {
    runningList.appendChild(createAppButton(item));
  }

  runningDivider.classList.toggle("hidden", currentState.running.length === 0);
  volIcon.innerHTML = getVolumeSvg(currentState.volume, currentState.muted);
  applyStaticLabels();
  syncWidth();
}

winBtn.addEventListener("click", (e) => {
  e.stopPropagation();
  hideTooltip();
  send({ type: "openPopup", kind: "windows", x: centerX(winBtn) });
});

winBtn.addEventListener("contextmenu", (e) => {
  e.preventDefault();
  e.stopPropagation();
  hideTooltip();
  send({ type: "openPopup", kind: "windows", x: centerX(winBtn) });
});

trayBtn.addEventListener("click", (e) => {
  e.stopPropagation();
  hideTooltip();
  send({ type: "openPopup", kind: "tray", x: centerX(trayBtn) });
});

volBtn.addEventListener("click", (e) => {
  e.stopPropagation();
  hideTooltip();
  send({ type: "openPopup", kind: "volume", x: centerX(volBtn) });
});

volBtn.addEventListener("contextmenu", (e) => {
  e.preventDefault();
  e.stopPropagation();
  send({ type: "toggleMute" });
});

volBtn.addEventListener("wheel", (e) => {
  e.preventDefault();
  send({ type: "stepVolume", delta: e.deltaY < 0 ? 4 : -4 });
}, { passive: false });

exitBtn.addEventListener("click", (e) => {
  e.stopPropagation();
  send({ type: "exit" });
});

dock.addEventListener("contextmenu", (e) => {
  if (!e.target.closest(".dock-item")) {
    e.preventDefault();
    send({ type: "openPopup", kind: "windows", x: centerX(winBtn) });
  }
});

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", (event) => {
    const msg = event.data;
    if (msg.type === "visibility") {
      wantVisible = Boolean(msg.visible);
      clearTimeout(showTimer);
      if (wantVisible) {
        showTimer = setTimeout(() => {
          if (!wantVisible) return;
          void dock.offsetHeight;
          dock.classList.add("visible");
        }, 16);
      } else {
        hideTooltip();
        setActiveBtn(null);
        dock.classList.remove("visible");
      }
    } else if (msg.type === "state") {
      currentState = msg;
      renderState();
    } else if (msg.type === "setTheme") {
      applyTheme(msg.theme);
    } else if (msg.type === "setLang") {
      applyLang(msg.lang);
    } else if (msg.type === "popupOpened") {
      setActiveBtn(msg.kind);
    } else if (msg.type === "popupClosed") {
      setActiveBtn(null);
    }
  });
}

new ResizeObserver(syncWidth).observe(dock);
syncWidth();
const card = document.getElementById("card");
let trayItems = [];
let openTimer = null;
let currentLang = "en";
let currentTheme = "transparent";

const i18n = {
  en: {
    theme: "Dock theme",
    light: "Light",
    dark: "Dark",
    glass: "Glass",
    language: "Language",
    openStart: "Open Start",
    pinApp: "Pin an app...",
    lock: "Lock",
    sleep: "Sleep",
    restart: "Restart",
    shutdown: "Shut down",
    volume: "Volume",
    muted: "Muted",
    trayTitle: "System tray",
    trayEmpty: "Tray is empty",
    refresh: "Refresh",
    newWindow: "New window",
    pin: "Pin to dock",
    unpin: "Unpin from dock",
    closeWin: "Close window"
  },
  ru: {
    theme: "Тема дока",
    light: "Белая",
    dark: "Тёмная",
    glass: "Стекло",
    language: "Язык",
    openStart: "Открыть Пуск",
    pinApp: "Закрепить программу...",
    lock: "Блокировка",
    sleep: "Сон",
    restart: "Перезагрузка",
    shutdown: "Выключить ПК",
    volume: "Громкость",
    muted: "Выкл",
    trayTitle: "Системный трей",
    trayEmpty: "В трее пусто",
    refresh: "Обновить",
    newWindow: "Новое окно",
    pin: "Закрепить в доке",
    unpin: "Открепить из дока",
    closeWin: "Закрыть окно"
  }
};

function t(key) {
  return (i18n[currentLang] || i18n.en)[key] || key;
}

function send(payload) {
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(payload);
  }
}

function escapeHtml(s) {
  const el = document.createElement("div");
  el.textContent = String(s || "");
  return el.innerHTML;
}

function setTheme(theme) {
  const ok = ["light", "dark", "transparent"];
  currentTheme = ok.includes(theme) ? theme : "transparent";
  document.documentElement.dataset.theme = currentTheme;
  card.querySelectorAll(".theme-pill").forEach((b) => {
    b.classList.toggle("active", b.dataset.theme === currentTheme);
  });
}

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

function renderWindows(theme, lang) {
  currentLang = lang === "ru" ? "ru" : "en";
  setTheme(theme);

  const cL = currentTheme === "light" ? " active" : "";
  const cD = currentTheme === "dark" ? " active" : "";
  const cT = currentTheme === "transparent" ? " active" : "";
  const lEn = currentLang === "en" ? " active" : "";
  const lRu = currentLang === "ru" ? " active" : "";

  card.innerHTML = [
    '<div class="menu-title">' + t("theme") + '</div>',
    '<div class="theme-row">',
    '  <button class="theme-pill' + cL + '" data-theme="light">' + t("light") + '</button>',
    '  <button class="theme-pill' + cD + '" data-theme="dark">' + t("dark") + '</button>',
    '  <button class="theme-pill' + cT + '" data-theme="transparent">' + t("glass") + '</button>',
    '</div>',
    '<div class="menu-title">' + t("language") + '</div>',
    '<div class="theme-row lang-row">',
    '  <button class="theme-pill' + lEn + '" data-lang="en">English</button>',
    '  <button class="theme-pill' + lRu + '" data-lang="ru">Русский</button>',
    '</div>',
    '<div class="menu-sep"></div>',
    '<button class="menu-btn" data-act="startMenu">',
    '  <svg viewBox="0 0 24 24" fill="currentColor">',
    '    <path d="M3 5.55 10.35 4.5v7.05H3V5.55zm8.4-1.2L21 3v8.55h-9.6V4.35zM3 12.6h7.35v7.05L3 18.6v-6zm8.4 0H21V21l-9.6-1.35V12.6z"/>',
    '  </svg>' + t("openStart") + '</button>',
    '<button class="menu-btn" data-act="addPinnedDialog">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">',
    '    <path d="M12 5v14M5 12h14"/></svg>' + t("pinApp") + '</button>',
    '<div class="menu-sep"></div>',
    '<button class="menu-btn" data-power="lock">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">',
    '    <rect x="5" y="11" width="14" height="10" rx="2"/>',
    '    <path d="M8 11V7a4 4 0 0 1 8 0v4"/></svg>' + t("lock") + '</button>',
    '<button class="menu-btn" data-power="sleep">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">',
    '    <path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z"/></svg>' + t("sleep") + '</button>',
    '<button class="menu-btn" data-power="restart">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">',
    '    <path d="M3 12a9 9 0 1 0 3-6.7L3 8"/><path d="M3 3v5h5"/></svg>' + t("restart") + '</button>',
    '<button class="menu-btn danger" data-power="shutdown">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">',
    '    <path d="M12 3v9"/><path d="M18.36 6.64a9 9 0 1 1-12.73 0"/></svg>' + t("shutdown") + '</button>'
  ].join("");

  card.querySelectorAll("[data-theme]").forEach((b) => {
    b.addEventListener("click", () => {
      setTheme(b.dataset.theme);
      send({ type: "setTheme", theme: b.dataset.theme });
    });
  });

  card.querySelectorAll("[data-lang]").forEach((b) => {
    b.addEventListener("click", () => {
      const nextLang = b.dataset.lang;
      send({ type: "setLang", lang: nextLang });
      renderWindows(currentTheme, nextLang);
    });
  });

  card.querySelectorAll("[data-act]").forEach((b) => {
    b.addEventListener("click", () => send({ type: b.dataset.act }));
  });

  card.querySelectorAll("[data-power]").forEach((b) => {
    b.addEventListener("click", () => send({ type: "power", action: b.dataset.power }));
  });
}

function renderVolume(level, muted) {
  const val = muted ? 0 : level;
  const label = muted ? t("muted") : level + "%";
  const svg = getVolumeSvg(level, muted);

  card.innerHTML = [
    '<div class="vol-popup">',
    '  <div class="vol-header"><span>' + t("volume") + '</span><span id="volPct">' + label + '</span></div>',
    '  <div class="vol-row">',
    '    <button id="volMuteBtn" class="vol-mute-btn">',
    '      <svg id="volMuteSvg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">' + svg + '</svg>',
    '    </button>',
    '    <input id="volSlider" class="vol-slider" type="range" min="0" max="100" value="' + val + '" />',
    '  </div>',
    '</div>'
  ].join("");

  const muteBtn = document.getElementById("volMuteBtn");
  if (muteBtn) muteBtn.addEventListener("click", () => send({ type: "toggleMute" }));

  const slider = document.getElementById("volSlider");
  if (slider) {
    slider.addEventListener("input", (e) => {
      const v = Number(e.target.value);
      const pct = document.getElementById("volPct");
      if (pct) pct.textContent = v + "%";
      send({ type: "setVolume", value: v });
    });
  }
}

function buildTrayCells(items) {
  if (!items || !items.length) {
    return '<div class="tray-empty">' + t("trayEmpty") + '</div>';
  }
  return items.map((it, idx) => {
    const icon = it.icon
      ? '<img src="' + it.icon + '" />'
      : '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><circle cx="12" cy="12" r="7"/></svg>';
    return '<button class="tray-cell" data-idx="' + idx + '" title="' +
      escapeHtml(it.tooltip) + '">' + icon + '</button>';
  }).join("");
}

function bindTrayCells() {
  const label = document.getElementById("trayLabel");
  card.querySelectorAll(".tray-cell").forEach((cell) => {
    const item = trayItems[Number(cell.dataset.idx)];
    if (!item) return;

    cell.addEventListener("pointerenter", () => {
      if (label) label.textContent = item.tooltip;
    });
    cell.addEventListener("pointerleave", () => {
      if (label) label.textContent = t("trayTitle");
    });
    cell.addEventListener("click", () => {
      send({
        type: "trayClick", hwnd: item.hwnd, uid: item.uid,
        callback: item.callback, version: item.version, button: "left"
      });
    });
    cell.addEventListener("dblclick", () => {
      send({
        type: "trayClick", hwnd: item.hwnd, uid: item.uid,
        callback: item.callback, version: item.version, button: "dblclick"
      });
    });
    cell.addEventListener("contextmenu", (e) => {
      e.preventDefault();
      send({
        type: "trayClick", hwnd: item.hwnd, uid: item.uid,
        callback: item.callback, version: item.version, button: "right"
      });
    });
  });
}

function renderTray(items) {
  trayItems = items || [];
  card.innerHTML = [
    '<div class="tray-popup">',
    '  <div class="tray-header">',
    '    <span id="trayLabel" class="tray-label">' + t("trayTitle") + '</span>',
    '    <button id="trayRefresh" class="tray-refresh-btn" title="' + t("refresh") + '">',
    '      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">',
    '        <path d="M21 12a9 9 0 1 1-2.64-6.36L21 8"/><path d="M21 3v5h-5"/></svg>',
    '    </button>',
    '  </div>',
    '  <div id="trayGrid" class="tray-grid">' + buildTrayCells(trayItems) + '</div>',
    '</div>'
  ].join("");

  const ref = document.getElementById("trayRefresh");
  if (ref) ref.addEventListener("click", () => send({ type: "refreshTray" }));
  bindTrayCells();
}

function renderAppMenu(item) {
  const pinLabel = item.pinned ? t("unpin") : t("pin");
  const parts = [
    '<div class="menu-title">' + escapeHtml(item.name) + '</div>',
    '<button class="menu-btn" data-act="launch">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">',
    '    <path d="M12 5v14M5 12h14"/></svg>' + t("newWindow") + '</button>',
    '<button class="menu-btn" data-act="togglePin">',
    '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">',
    '    <path d="M12 17v5M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V17h14v-1.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V6h1V4H8v2h1z"/>',
    '  </svg>' + pinLabel + '</button>'
  ];

  if (item.running) {
    parts.push(
      '<div class="menu-sep"></div>',
      '<button class="menu-btn danger" data-act="closeWindow">',
      '  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9">',
      '    <path d="M18 6L6 18M6 6l12 12"/></svg>' + t("closeWin") + '</button>'
    );
  }

  card.innerHTML = parts.join("");

  card.querySelectorAll("[data-act]").forEach((b) => {
    b.addEventListener("click", () => {
      const a = b.dataset.act;
      if (a === "launch") send({ type: "launch", exePath: item.exePath });
      if (a === "togglePin") {
        send({ type: item.pinned ? "unpin" : "pin", exePath: item.exePath, name: item.name });
      }
      if (a === "closeWindow") send({ type: "closeWindow", hwnd: item.hwnd });
    });
  });
}

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", (event) => {
    const msg = event.data;
    if (msg.type === "open") {
      clearTimeout(openTimer);
      card.classList.remove("open");
      currentLang = msg.lang === "ru" ? "ru" : "en";
      setTheme(msg.theme || "transparent");

      if (msg.kind === "windows") renderWindows(msg.theme || "transparent", currentLang);
      else if (msg.kind === "volume") renderVolume(msg.volume, msg.muted);
      else if (msg.kind === "tray") renderTray(msg.items);
      else if (msg.kind === "app") renderAppMenu(msg.item);

      openTimer = setTimeout(() => {
        void card.offsetHeight;
        card.classList.add("open");
      }, 16);
    } else if (msg.type === "close") {
      clearTimeout(openTimer);
      card.classList.remove("open");
    } else if (msg.type === "volumeUpdate") {
      const sl = document.getElementById("volSlider");
      const pct = document.getElementById("volPct");
      const svg = document.getElementById("volMuteSvg");
      if (sl) sl.value = msg.muted ? 0 : msg.volume;
      if (pct) pct.textContent = msg.muted ? t("muted") : msg.volume + "%";
      if (svg) svg.innerHTML = getVolumeSvg(msg.volume, msg.muted);
    } else if (msg.type === "trayUpdate") {
      trayItems = msg.items || [];
      const grid = document.getElementById("trayGrid");
      if (grid) {
        grid.innerHTML = buildTrayCells(trayItems);
        bindTrayCells();
      }
    }
  });
}
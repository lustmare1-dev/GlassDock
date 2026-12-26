const shell = document.getElementById("shell");
const rail = document.getElementById("rail");
const railToggle = document.getElementById("railToggle");
const userLabel = document.getElementById("userLabel");
const powerBtn = document.getElementById("powerBtn");
const powerMenu = document.getElementById("powerMenu");
const ctxMenu = document.getElementById("ctxMenu");
const searchInput = document.getElementById("searchInput");
const refreshBtn = document.getElementById("refreshBtn");
const appsScroll = document.getElementById("appsScroll");

const i18n = {
  en: {
    start: "START",
    expandRail: "Expand",
    user: "User",
    account: "Account",
    documents: "Documents",
    pictures: "Pictures",
    settings: "Settings",
    power: "Power",
    search: "Search apps...",
    refresh: "Refresh list",
    recent: "Recently added",
    expand: "Expand",
    collapse: "Collapse",
    newBadge: "New",
    nothing: "Nothing found",
    launch: "Launch",
    openLoc: "Open file location",
    lock: "Lock",
    sleep: "Sleep",
    restart: "Restart",
    shutdown: "Shut down"
  },
  ru: {
    start: "ПУСК",
    expandRail: "Развернуть",
    user: "Пользователь",
    account: "Учётная запись",
    documents: "Документы",
    pictures: "Изображения",
    settings: "Параметры",
    power: "Выключение",
    search: "Поиск приложений...",
    refresh: "Обновить список",
    recent: "Недавно добавленные",
    expand: "Развернуть",
    collapse: "Свернуть",
    newBadge: "Новые",
    nothing: "Ничего не найдено",
    launch: "Запустить",
    openLoc: "Открыть расположение",
    lock: "Блокировка",
    sleep: "Сон",
    restart: "Перезагрузка",
    shutdown: "Завершение работы"
  }
};

let currentLang = "en";
let menuData = { userName: "", recent: [], entries: [] };
let recentExpanded = false;
let expandedFolders = new Set();
let openTimer = null;

function t(key) {
  return (i18n[currentLang] || i18n.en)[key] || key;
}

function send(payload) {
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(payload);
  }
}

function setTheme(theme) {
  const ok = ["light", "dark", "transparent"];
  document.documentElement.dataset.theme = ok.includes(theme) ? theme : "transparent";
}

function applyLang(lang) {
  currentLang = lang === "ru" ? "ru" : "en";
  railToggle.title = t("expandRail");
  const head = railToggle.querySelector(".rail-heading");
  if (head) head.textContent = t("start");

  const setRailItem = (sel, titleKey, textKey) => {
    const btn = document.querySelector(sel);
    if (!btn) return;
    btn.title = t(titleKey);
    const txt = btn.querySelector(".rail-text");
    if (txt && textKey) txt.textContent = t(textKey);
  };

  setRailItem('[data-rail="account"]', "account", null);
  setRailItem('[data-rail="documents"]', "documents", "documents");
  setRailItem('[data-rail="pictures"]', "pictures", "pictures");
  setRailItem('[data-rail="settings"]', "settings", "settings");
  powerBtn.title = t("power");
  const pTxt = powerBtn.querySelector(".rail-text");
  if (pTxt) pTxt.textContent = t("power");

  userLabel.textContent = menuData.userName || t("user");
  searchInput.placeholder = t("search");
  refreshBtn.title = t("refresh");

  const setPowerText = (act, key) => {
    const btn = powerMenu.querySelector('[data-power="' + act + '"]');
    if (!btn) return;
    const svg = btn.querySelector("svg");
    btn.textContent = "";
    if (svg) btn.appendChild(svg);
    btn.appendChild(document.createTextNode(t(key)));
  };

  setPowerText("lock", "lock");
  setPowerText("sleep", "sleep");
  setPowerText("restart", "restart");
  setPowerText("shutdown", "shutdown");
}
applyLang("en");

function hideSubMenus() {
  powerMenu.classList.add("hidden");
  ctxMenu.classList.add("hidden");
  ctxMenu.innerHTML = "";
}

function makeFolderSvg() {
  return '<svg class="folder-svg" viewBox="0 0 24 24" fill="currentColor">' +
    '<path d="M3 7a2 2 0 0 1 2-2h4.2l2 2H19a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7z"/>' +
    '</svg>';
}

function makeFallbackSvg() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">' +
    '<rect x="4" y="4" width="16" height="16" rx="3"/></svg>';
}

function makeChevronSvg() {
  return '<svg class="folder-chev" viewBox="0 0 24 24" fill="none" stroke="currentColor" ' +
    'stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' +
    '<path d="M6 9l6 6 6-6"/></svg>';
}

function createAppRow(app) {
  const btn = document.createElement("button");
  btn.className = "app-row";
  btn.dataset.path = app.path || "";

  const ico = document.createElement("span");
  ico.className = "app-row-icon";
  if (app.icon) {
    const img = document.createElement("img");
    img.src = app.icon;
    ico.appendChild(img);
  } else {
    ico.innerHTML = makeFallbackSvg();
  }
  btn.appendChild(ico);

  const meta = document.createElement("span");
  meta.className = "app-row-meta";

  const nm = document.createElement("span");
  nm.className = "app-row-name";
  nm.textContent = app.name;
  meta.appendChild(nm);

  if (app.isNew) {
    const badge = document.createElement("span");
    badge.className = "app-row-new";
    badge.textContent = t("newBadge");
    meta.appendChild(badge);
  }
  btn.appendChild(meta);

  btn.addEventListener("click", () => {
    send({ type: "launch", path: app.path });
  });

  btn.addEventListener("contextmenu", (e) => {
    e.preventDefault();
    e.stopPropagation();
    openAppContext(app, e.clientX, e.clientY);
  });

  return btn;
}

function createFolderBlock(folder) {
  const wrap = document.createElement("div");
  const isOpen = expandedFolders.has(folder.name);

  const row = document.createElement("button");
  row.className = isOpen ? "app-row folder-row expanded" : "app-row folder-row";

  const ico = document.createElement("span");
  ico.className = "app-row-icon";
  ico.innerHTML = makeFolderSvg();
  row.appendChild(ico);

  const meta = document.createElement("span");
  meta.className = "app-row-meta";
  const nm = document.createElement("span");
  nm.className = "app-row-name";
  nm.textContent = folder.name;
  meta.appendChild(nm);
  row.appendChild(meta);

  row.insertAdjacentHTML("beforeend", makeChevronSvg());
  wrap.appendChild(row);

  const kids = document.createElement("div");
  kids.className = isOpen ? "folder-children" : "folder-children hidden";
  for (const ch of (folder.children || [])) {
    kids.appendChild(createAppRow(ch));
  }
  wrap.appendChild(kids);

  row.addEventListener("click", () => {
    const nowOpen = !expandedFolders.has(folder.name);
    if (nowOpen) expandedFolders.add(folder.name);
    else expandedFolders.delete(folder.name);
    row.classList.toggle("expanded", nowOpen);
    kids.classList.toggle("hidden", !nowOpen);
  });

  return wrap;
}

function getLetterGroup(name) {
  const ch = (name || "").trim().charAt(0).toUpperCase();
  if (!ch) return "#";
  if (/[A-ZА-ЯЁ]/.test(ch)) return ch;
  return "#";
}

function collectFlatApps() {
  const list = [];
  const seen = new Set();
  for (const entry of (menuData.entries || [])) {
    if (entry.isFolder) {
      for (const ch of (entry.children || [])) {
        if (!seen.has(ch.path)) {
          seen.add(ch.path);
          list.push(ch);
        }
      }
    } else if (!seen.has(entry.path)) {
      seen.add(entry.path);
      list.push(entry);
    }
  }
  return list;
}

function renderList() {
  appsScroll.innerHTML = "";
  const query = searchInput.value.trim().toLowerCase();

  if (query) {
    const found = collectFlatApps().filter((a) =>
      a.name.toLowerCase().includes(query)
    );
    if (!found.length) {
      const em = document.createElement("div");
      em.className = "empty-msg";
      em.textContent = t("nothing");
      appsScroll.appendChild(em);
      return;
    }
    for (const app of found) {
      appsScroll.appendChild(createAppRow(app));
    }
    return;
  }

  const recent = menuData.recent || [];
  if (recent.length > 0) {
    const hdr = document.createElement("div");
    hdr.className = "sec-header";
    hdr.textContent = t("recent");
    appsScroll.appendChild(hdr);

    const visibleRecent = recentExpanded ? recent : recent.slice(0, 3);
    for (const app of visibleRecent) {
      appsScroll.appendChild(createAppRow(app));
    }

    if (recent.length > 3) {
      const exp = document.createElement("button");
      exp.className = recentExpanded ? "expand-btn expanded" : "expand-btn";
      exp.innerHTML = (recentExpanded ? t("collapse") : t("expand")) +
        '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">' +
        '<path d="M6 9l6 6 6-6"/></svg>';
      exp.addEventListener("click", () => {
        recentExpanded = !recentExpanded;
        renderList();
      });
      appsScroll.appendChild(exp);
    }
  }

  let lastLetter = "";
  for (const entry of (menuData.entries || [])) {
    const letter = getLetterGroup(entry.name);
    if (letter !== lastLetter) {
      lastLetter = letter;
      const lh = document.createElement("div");
      lh.className = "letter-header";
      lh.textContent = letter;
      appsScroll.appendChild(lh);
    }

    if (entry.isFolder) {
      appsScroll.appendChild(createFolderBlock(entry));
    } else {
      appsScroll.appendChild(createAppRow(entry));
    }
  }
}

function openAppContext(app, x, y) {
  hideSubMenus();
  ctxMenu.innerHTML =
    '<button class="menu-btn" data-ctx="launch">' + t("launch") + '</button>' +
    '<button class="menu-btn" data-ctx="loc">' + t("openLoc") + '</button>';
  ctxMenu.classList.remove("hidden");

  const sRect = shell.getBoundingClientRect();
  const cRect = ctxMenu.getBoundingClientRect();
  const left = Math.min(sRect.width - cRect.width - 8, Math.max(58, x - sRect.left));
  const top = Math.min(sRect.height - cRect.height - 8, Math.max(8, y - sRect.top));
  ctxMenu.style.left = Math.round(left) + "px";
  ctxMenu.style.top = Math.round(top) + "px";

  ctxMenu.querySelector('[data-ctx="launch"]').addEventListener("click", () => {
    hideSubMenus();
    send({ type: "launch", path: app.path });
  });
  ctxMenu.querySelector('[data-ctx="loc"]').addEventListener("click", () => {
    hideSubMenus();
    send({ type: "openLocation", path: app.path });
  });
}

railToggle.addEventListener("click", (e) => {
  e.stopPropagation();
  hideSubMenus();
  rail.classList.toggle("expanded");
});

document.querySelectorAll("[data-rail]").forEach((btn) => {
  btn.addEventListener("click", (e) => {
    e.stopPropagation();
    hideSubMenus();
    send({ type: "rail", target: btn.dataset.rail });
  });
});

powerBtn.addEventListener("click", (e) => {
  e.stopPropagation();
  ctxMenu.classList.add("hidden");
  rail.classList.remove("expanded");
  powerMenu.classList.toggle("hidden");
});

powerMenu.querySelectorAll("[data-power]").forEach((btn) => {
  btn.addEventListener("click", (e) => {
    e.stopPropagation();
    hideSubMenus();
    send({ type: "power", action: btn.dataset.power });
  });
});

refreshBtn.addEventListener("click", () => {
  send({ type: "refresh" });
});

searchInput.addEventListener("input", () => {
  appsScroll.scrollTop = 0;
  renderList();
});

searchInput.addEventListener("keydown", (e) => {
  if (e.key === "Enter") {
    const first = appsScroll.querySelector(".app-row[data-path]");
    if (first && first.dataset.path) {
      send({ type: "launch", path: first.dataset.path });
    }
  }
});

document.addEventListener("keydown", (e) => {
  if (e.key === "Escape") {
    if (searchInput.value) {
      searchInput.value = "";
      renderList();
    } else {
      send({ type: "close" });
    }
  } else if (
    document.activeElement !== searchInput &&
    e.key.length === 1 &&
    !e.ctrlKey && !e.altKey && !e.metaKey
  ) {
    searchInput.focus();
  }
});

shell.addEventListener("click", (e) => {
  if (!e.target.closest("#powerMenu") && !e.target.closest("#powerBtn")) {
    powerMenu.classList.add("hidden");
  }
  if (!e.target.closest("#ctxMenu")) {
    ctxMenu.classList.add("hidden");
  }
  if (!e.target.closest("#rail")) {
    rail.classList.remove("expanded");
  }
});

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", (event) => {
    const msg = event.data;
    if (msg.type === "open") {
      clearTimeout(openTimer);
      shell.classList.remove("open");
      hideSubMenus();
      rail.classList.remove("expanded");
      searchInput.value = "";
      recentExpanded = false;
      expandedFolders.clear();
      appsScroll.scrollTop = 0;

      if (msg.theme) setTheme(msg.theme);
      if (msg.data) menuData = msg.data;
      applyLang(msg.lang || currentLang);
      renderList();

      openTimer = setTimeout(() => {
        void shell.offsetHeight;
        shell.classList.add("open");
        searchInput.focus();
      }, 16);
    } else if (msg.type === "close") {
      clearTimeout(openTimer);
      hideSubMenus();
      rail.classList.remove("expanded");
      shell.classList.remove("open");
    } else if (msg.type === "setTheme") {
      setTheme(msg.theme);
    } else if (msg.type === "setLang") {
      applyLang(msg.lang);
      renderList();
    } else if (msg.type === "data" && msg.data) {
      menuData = msg.data;
      userLabel.textContent = menuData.userName || t("user");
      renderList();
    }
  });
}
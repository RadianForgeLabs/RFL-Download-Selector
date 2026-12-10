// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

/**
 * RFL Download Selector - Background Service Worker (Manifest V3)
 * Handles download interception, Content-Disposition filename resolution via
 * pause-on-determining-filename, safe resume for Chrome, torrent/magnet classification,
 * persistent storage via chrome.storage.local, and Native Messaging with RFL Windows Host.
 */

if (typeof importScripts === "function") {
  try {
    importScripts("config.js");
  } catch {}
}

const HOST_NAME = "com.rfl.download_selector";
const STORAGE_PENDING_KEY = "rflPendingDownloads";
const STORAGE_EXTENSION_DOWNLOADS_KEY = "rflExtensionDownloads";
const STORAGE_CHOOSER_WINDOWS_KEY = "rflChooserWindows";
const MAX_PENDING_ITEMS = 50;
const ENTRY_EXPIRATION_MS = 24 * 60 * 60 * 1000;

// In-memory coordinators (safe with storage persistence fallback)
const determiningWaiters = new Map();

function normalizeUrl(value) {
  if (!value || typeof value !== "string") return "";
  try {
    return decodeURI(value.trim());
  } catch {
    return value.trim();
  }
}

function isSupportedDownloadUrl(value) {
  if (!value || typeof value !== "string") return false;
  try {
    const u = new URL(value);
    return u.protocol === "http:" || u.protocol === "https:" || u.protocol === "magnet:";
  } catch {
    return false;
  }
}

function classifyDownloadRequest(url, filename, mime) {
  if (!url) return "unsupported";
  try {
    const u = new URL(url);
    if (u.protocol === "magnet:") return "magnet";
    if (u.protocol !== "http:" && u.protocol !== "https:") return "unsupported";

    if (mime && mime.toLowerCase().includes("bittorrent")) {
      return "torrent";
    }
    const cleanPath = (u.pathname || "").split(/[?#]/)[0].toLowerCase();
    if (cleanPath.endsWith(".torrent")) {
      return "torrent";
    }
    if (filename && filename.trim().toLowerCase().endsWith(".torrent")) {
      return "torrent";
    }
    if (u.search && decodeURIComponent(u.search).toLowerCase().includes(".torrent")) {
      return "torrent";
    }

    return "normal";
  } catch {
    return "unsupported";
  }
}

function sanitizeChromeFilename(rawName) {
  if (!rawName || typeof rawName !== "string") return "";
  const base = rawName.trim().split(/[\\/]/).pop() || "";
  if (!base) return "";
  const lower = base.toLowerCase();
  if (lower === "download" || lower === "downloaded_file") return "";
  const cleaned = base.replace(/[<>:"/\\|?*\x00-\x1f]/g, "").replace(/\.+$/, "").trim();
  if (!cleaned || cleaned === "." || cleaned === "..") return "";
  return cleaned;
}

function extractFilename(url, suggestedFilename) {
  const fromSuggested = sanitizeChromeFilename(suggestedFilename);
  if (fromSuggested) {
    return fromSuggested;
  }
  try {
    const u = new URL(url);
    if (u.protocol === "magnet:") {
      return sanitizeChromeFilename(u.searchParams.get("dn")) || "Magnet Download";
    }
    const cleanPath = decodeURIComponent(u.pathname.split(/[?#]/)[0]);
    const seg = cleanPath.split("/").filter(Boolean).pop();
    if (seg && seg.includes(".")) {
      return sanitizeChromeFilename(seg);
    }
  } catch {}
  return "";
}

// Persistent storage helpers
async function getPendingDownloadsMap() {
  const data = await chrome.storage.local.get(STORAGE_PENDING_KEY);
  return data[STORAGE_PENDING_KEY] || {};
}

async function getPendingDownloadsList() {
  const map = await getPendingDownloadsMap();
  const now = Date.now();
  return Object.values(map)
    .filter(item => item && (now - (item.createdAt || 0)) < ENTRY_EXPIRATION_MS)
    .sort((a, b) => (b.createdAt || 0) - (a.createdAt || 0));
}

async function getPendingItem(id) {
  if (!id) return null;
  const map = await getPendingDownloadsMap();
  return map[id] || null;
}

async function savePendingItem(item) {
  const map = await getPendingDownloadsMap();
  const now = Date.now();
  const prunedMap = {};
  const sorted = Object.values(map)
    .filter(x => x && (now - (x.createdAt || 0)) < ENTRY_EXPIRATION_MS)
    .sort((a, b) => (a.createdAt || 0) - (b.createdAt || 0));

  while (sorted.length >= MAX_PENDING_ITEMS) {
    sorted.shift();
  }

  for (const entry of sorted) {
    prunedMap[entry.id] = entry;
  }

  prunedMap[item.id] = item;
  await chrome.storage.local.set({ [STORAGE_PENDING_KEY]: prunedMap });
}

async function updatePendingItemState(id, updates) {
  const map = await getPendingDownloadsMap();
  if (map[id]) {
    Object.assign(map[id], updates);
    await chrome.storage.local.set({ [STORAGE_PENDING_KEY]: map });
    return map[id];
  }
  return null;
}

async function removePendingItem(id) {
  if (!id) return;
  const map = await getPendingDownloadsMap();
  if (map[id]) {
    delete map[id];
    await chrome.storage.local.set({ [STORAGE_PENDING_KEY]: map });
  }
}

async function trackChooserWindow(windowId, requestId) {
  if (!windowId || !requestId) return;
  const data = await chrome.storage.local.get(STORAGE_CHOOSER_WINDOWS_KEY);
  const map = data[STORAGE_CHOOSER_WINDOWS_KEY] || {};
  map[String(windowId)] = requestId;
  await chrome.storage.local.set({ [STORAGE_CHOOSER_WINDOWS_KEY]: map });
}

async function untrackChooserWindow(windowId) {
  if (!windowId) return null;
  const data = await chrome.storage.local.get(STORAGE_CHOOSER_WINDOWS_KEY);
  const map = data[STORAGE_CHOOSER_WINDOWS_KEY] || {};
  const key = String(windowId);
  const requestId = map[key] || null;
  if (key in map) {
    delete map[key];
    await chrome.storage.local.set({ [STORAGE_CHOOSER_WINDOWS_KEY]: map });
  }
  return requestId;
}

// Track active extension-owned download IDs & short-lived (8s) one-shot passes ONLY.
// Never blacklist a URL long-term so re-clicking the same website link is always caught by RFL.
const allowedExtensionDownloadIds = new Set();
const oneShotUrlPasses = []; // Array<{ url: string, expiresAt: number }>

function addOneShotUrlPass(url) {
  if (!url) return;
  const norm = normalizeUrl(url);
  if (!norm) return;
  const now = Date.now();
  // Prune expired entries first
  for (let i = oneShotUrlPasses.length - 1; i >= 0; i--) {
    if (oneShotUrlPasses[i].expiresAt <= now) {
      oneShotUrlPasses.splice(i, 1);
    }
  }
  oneShotUrlPasses.push({ url: norm, expiresAt: now + 8000 });
}

function consumeOneShotUrlPass(downloadItem) {
  const now = Date.now();
  const normItemUrl = normalizeUrl(downloadItem.url);
  const normFinalUrl = normalizeUrl(downloadItem.finalUrl);

  for (let i = oneShotUrlPasses.length - 1; i >= 0; i--) {
    const pass = oneShotUrlPasses[i];
    if (pass.expiresAt <= now) {
      oneShotUrlPasses.splice(i, 1);
      continue;
    }
    if ((normItemUrl && pass.url === normItemUrl) || (normFinalUrl && pass.url === normFinalUrl)) {
      oneShotUrlPasses.splice(i, 1); // Consume immediately on first match!
      return true;
    }
  }
  return false;
}

function clearOneShotUrlPass(url) {
  if (!url) return;
  const norm = normalizeUrl(url);
  for (let i = oneShotUrlPasses.length - 1; i >= 0; i--) {
    if (oneShotUrlPasses[i].url === norm) {
      oneShotUrlPasses.splice(i, 1);
    }
  }
}

function isKnownExtensionDownloadSync(downloadItem) {
  if (!downloadItem) return false;
  if (downloadItem.byExtensionId && downloadItem.byExtensionId === chrome.runtime.id) {
    if (downloadItem.id) allowedExtensionDownloadIds.add(downloadItem.id);
    return true;
  }
  if (downloadItem.id && allowedExtensionDownloadIds.has(downloadItem.id)) {
    return true;
  }
  return false;
}

async function isExtensionDownload(downloadItem, consumePass = false) {
  if (isKnownExtensionDownloadSync(downloadItem)) {
    return true;
  }
  if (consumePass && consumeOneShotUrlPass(downloadItem)) {
    if (downloadItem.id) allowedExtensionDownloadIds.add(downloadItem.id);
    return true;
  }
  return false;
}

async function openChooserWindow(requestId) {
  const chooserUrl = chrome.runtime.getURL(`chooser.html?id=${encodeURIComponent(requestId)}`);
  try {
    const win = await chrome.windows.create({
      url: chooserUrl,
      type: "popup",
      width: 480,
      height: 645,
      focused: true
    });
    if (win && win.id) {
      await trackChooserWindow(win.id, requestId);
    }
    return win;
  } catch (error) {
    console.error("[RFL.ServiceWorker] Failed to create chooser window:", error);
    return null;
  }
}

// Single Native Messaging attempt
function sendNativeMessageOnce(message) {
  return new Promise((resolve, reject) => {
    try {
      chrome.runtime.sendNativeMessage(HOST_NAME, message, response => {
        if (chrome.runtime.lastError) {
          return reject(new Error(chrome.runtime.lastError.message));
        }
        resolve(response);
      });
    } catch (err) {
      reject(err);
    }
  });
}

// Bounded retry for transient pipe/process disconnects
async function sendNativeMessage(message) {
  const payload = {
    requestId: message.requestId || ("req_" + Date.now() + "_" + Math.random().toString(36).slice(2, 6)),
    ...message
  };
  try {
    return await sendNativeMessageOnce(payload);
  } catch (firstErr) {
    const msg = (firstErr?.message || "").toLowerCase();
    const isTransient = msg.includes("exited") || msg.includes("disconnected") || msg.includes("pipe");
    if (!isTransient) {
      throw firstErr;
    }
    await new Promise(r => setTimeout(r, 250));
    return await sendNativeMessageOnce(payload);
  }
}

async function fetchUserPreferencesBestEffort() {
  try {
    const res = await sendNativeMessage({ version: 2, action: "get_settings" });
    return res?.settings || null;
  } catch {
    return null;
  }
}

function startChromeDownload(options) {
  return new Promise(resolve => {
    chrome.downloads.download(options, downloadId => {
      const err = chrome.runtime.lastError;
      if (err || !downloadId) {
        return resolve({ ok: false, error: err?.message || "Chrome could not start download." });
      }
      resolve({ ok: true, downloadId });
    });
  });
}

function safeCancelAndEraseDownload(downloadId) {
  return new Promise(resolve => {
    if (typeof downloadId !== "number" || downloadId <= 0) {
      return resolve();
    }

    try {
      chrome.downloads.search({ id: downloadId }, items => {
        const searchErr = chrome.runtime.lastError;
        if (searchErr || !items || items.length === 0) {
          return resolve();
        }

        const item = items[0];
        if (item.state === "in_progress") {
          chrome.downloads.cancel(downloadId, () => {
            void chrome.runtime.lastError;
            chrome.downloads.erase({ id: downloadId }, () => {
              void chrome.runtime.lastError;
              resolve();
            });
          });
        } else {
          chrome.downloads.erase({ id: downloadId }, () => {
            void chrome.runtime.lastError;
            resolve();
          });
        }
      });
    } catch {
      void chrome.runtime.lastError;
      resolve();
    }
  });
}

function waitForFilenameResolution(downloadId, timeoutMs = 1500) {
  return new Promise(resolve => {
    let settled = false;
    const finish = () => {
      if (!settled) {
        settled = true;
        determiningWaiters.delete(downloadId);
        resolve();
      }
    };
    determiningWaiters.set(downloadId, finish);
    setTimeout(finish, timeoutMs);
  });
}

// Pre-download link interception (HTTP/HTTPS, .torrent, magnet:)
async function handleInterceptedLink(payload) {
  const url = payload.url;
  if (!isSupportedDownloadUrl(url)) {
    return { ok: false, error: "Only HTTP, HTTPS, and magnet: URLs are supported." };
  }

  const reqType = classifyDownloadRequest(url, payload.filename, payload.mimeType);
  if (reqType === "unsupported") {
    return { ok: false, error: "Unsupported download URL." };
  }

  try {
    const map = await getPendingDownloadsMap();
    const normUrl = normalizeUrl(url);
    const now = Date.now();
    for (const existing of Object.values(map)) {
      if (existing && existing.status === "pending" && (now - (existing.createdAt || 0) < 3000)) {
        if (normalizeUrl(existing.url) === normUrl) {
          await openChooserWindow(existing.id);
          return { ok: true, id: existing.id, deduplicated: true };
        }
      }
    }
  } catch {}

  const requestId = "link_" + Date.now() + "_" + Math.random().toString(36).substring(2, 8);
  const entry = {
    id: requestId,
    url: url,
    filename: extractFilename(url, payload.filename),
    referer: payload.referer || "",
    mime: payload.mimeType || "",
    source: "link",
    requestType: reqType,
    chromeDownloadId: null,
    totalBytes: -1,
    createdAt: Date.now(),
    status: "pending"
  };

  try {
    const settings = await fetchUserPreferencesBestEffort();
    if (reqType === "torrent" || reqType === "magnet") {
      const routeRes = await sendNativeMessage({
        version: 2,
        action: "route",
        url: entry.url,
        filename: entry.filename,
        referer: entry.referer,
        mimeType: entry.mime
      });
      if (routeRes?.ok && routeRes?.launched) {
        return { ok: true, id: requestId, autoRouted: true, manager: "fdm" };
      }
    } else if (settings && settings.askEveryTime === false) {
      const pref = (settings.preferredDownloader || "").toLowerCase();
      if (pref === "fdm" || pref === "idm") {
        const routeRes = await sendNativeMessage({
          version: 2,
          action: "download",
          manager: pref,
          url: entry.url,
          filename: entry.filename,
          referer: entry.referer,
          mimeType: entry.mime
        });
        if (routeRes?.ok && routeRes?.launched) {
          return { ok: true, id: requestId, autoRouted: true, manager: pref };
        }
      } else if (pref === "chrome") {
        addOneShotUrlPass(entry.url);
        const dlOpts = { url: entry.url };
        const clean = sanitizeChromeFilename(entry.filename);
        if (clean) dlOpts.filename = clean;
        const started = await startChromeDownload(dlOpts);
        if (started.ok && started.downloadId) {
          allowedExtensionDownloadIds.add(started.downloadId);
          return { ok: true, id: requestId, autoRouted: true, manager: "chrome" };
        }
      }
    }
  } catch {}

  await savePendingItem(entry);
  await openChooserWindow(requestId);
  return { ok: true, id: requestId };
}

// Secondary interception: wait briefly for Content-Disposition filename in onDeterminingFilename,
// cancel Chrome's transfer BEFORE suggest() opens Save As, then prompt or auto-route.
// Synchronous in-memory state bridging onCreated <-> onDeterminingFilename across async storage ticks.
// Ensures fast redirects/CDNs (e.g. GitHub -> codeload/objects.githubusercontent) never lose filename,
// finalUrl, or byte count if onDeterminingFilename fires before savePendingItem() finishes.
const activeIntercepts = new Map();

chrome.downloads.onCreated.addListener(async item => {
  const targetUrl = item.finalUrl || item.url;
  if (!isSupportedDownloadUrl(targetUrl)) return;
  if (item.state && item.state !== "in_progress") return;
  if (item.error) return;

  const syncState = {
    id: item.id,
    url: targetUrl,
    originalUrl: item.url || targetUrl,
    filename: extractFilename(targetUrl, item.filename) || "",
    totalBytes: item.totalBytes > 0 ? item.totalBytes : 0,
    mime: item.mime || "",
    requestType: classifyDownloadRequest(targetUrl, item.filename, item.mime),
    resolvedByDetermining: false,
    determiningCompleted: false,
    skip: false
  };
  activeIntercepts.set(item.id, syncState);

  if (await isExtensionDownload(item, true)) {
    syncState.skip = true;
    activeIntercepts.delete(item.id);
    return;
  }

  const reqType = classifyDownloadRequest(targetUrl, item.filename, item.mime);

  // Deduplicate if already caught within 3s
  try {
    const map = await getPendingDownloadsMap();
    const normUrl = normalizeUrl(targetUrl);
    const now = Date.now();
    for (const existing of Object.values(map)) {
      if (existing && existing.status === "pending" && (now - (existing.createdAt || 0) < 3000)) {
        if (normalizeUrl(existing.url) === normUrl) {
          await safeCancelAndEraseDownload(item.id);
          await openChooserWindow(existing.id);
          return;
        }
      }
    }
  } catch {}

  const requestId = "dl_" + item.id;
  const initialEntry = {
    id: requestId,
    url: targetUrl,
    originalUrl: item.url || targetUrl,
    filename: extractFilename(targetUrl, item.filename),
    referer: item.referrer || "",
    source: "downloads_api",
    requestType: reqType,
    chromeDownloadId: item.id,
    mime: item.mime || "",
    totalBytes: item.totalBytes || -1,
    createdAt: Date.now(),
    status: "pending"
  };

  const latestSync = activeIntercepts.get(item.id);
  if (latestSync?.skip) {
    activeIntercepts.delete(item.id);
    return;
  }
  if (latestSync?.resolvedByDetermining) {
    initialEntry.url = latestSync.url;
    initialEntry.originalUrl = latestSync.originalUrl;
    initialEntry.requestType = latestSync.requestType;
    if (latestSync.filename) initialEntry.filename = latestSync.filename;
    if (latestSync.totalBytes > 0) initialEntry.totalBytes = latestSync.totalBytes;
    if (latestSync.mime) initialEntry.mime = latestSync.mime;
  }

  await savePendingItem(initialEntry);

  if (!latestSync?.determiningCompleted) {
    // Wait up to 1.8s for onDeterminingFilename to capture HTTP Content-Disposition filename
    // and immediately cancel/erase Chrome's transfer BEFORE suggest() can pop up Save As.
    await waitForFilenameResolution(item.id, 1800);
  }
  activeIntercepts.delete(item.id);

  // Re-check whether this download belongs to our extension (handles callback/redirect race cleanly)
  if (isKnownExtensionDownloadSync(item)) {
    await removePendingItem(requestId);
    return;
  }
  try {
    const [latest] = await new Promise(res => {
      chrome.downloads.search({ id: item.id }, items => {
        void chrome.runtime.lastError;
        res(items || []);
      });
    });
    if (latest && latest.byExtensionId === chrome.runtime.id) {
      allowedExtensionDownloadIds.add(item.id);
      await removePendingItem(requestId);
      return;
    }
  } catch {}

  // Safety guarantee: ensure Chrome download is cancelled & erased even if onDeterminingFilename timed out
  await safeCancelAndEraseDownload(item.id);

  const entry = (await getPendingItem(requestId)) || initialEntry;
  const finalType = entry.requestType || reqType;

  // Check auto-routing preferences AFTER real filename is resolved
  try {
    const settings = await fetchUserPreferencesBestEffort();
    if (finalType === "torrent" || finalType === "magnet") {
      const routeRes = await sendNativeMessage({
        version: 2,
        action: "route",
        url: entry.url,
        filename: entry.filename,
        referer: entry.referer,
        mimeType: entry.mime
      });
      if (routeRes?.ok && routeRes?.launched) {
        await removePendingItem(requestId);
        return;
      }
    } else if (settings && settings.askEveryTime === false) {
      const pref = (settings.preferredDownloader || "").toLowerCase();
      if (pref === "fdm" || pref === "idm") {
        const routeRes = await sendNativeMessage({
          version: 2,
          action: "download",
          manager: pref,
          url: entry.url,
          filename: entry.filename,
          referer: entry.referer,
          mimeType: entry.mime
        });
        if (routeRes?.ok && routeRes?.launched) {
          await removePendingItem(requestId);
          return;
        }
      } else if (pref === "chrome") {
        addOneShotUrlPass(entry.url);
        if (entry.originalUrl && entry.originalUrl !== entry.url) {
          addOneShotUrlPass(entry.originalUrl);
        }
        const dlOpts = { url: entry.url };
        const clean = sanitizeChromeFilename(entry.filename);
        if (clean) dlOpts.filename = clean;
        const started = await startChromeDownload(dlOpts);
        if (started.ok && started.downloadId) {
          allowedExtensionDownloadIds.add(started.downloadId);
          await removePendingItem(requestId);
          return;
        }
      }
    }
  } catch {}

  await openChooserWindow(requestId);
});

chrome.downloads.onDeterminingFilename.addListener((item, suggest) => {
  const rawResolvedUrl = item.finalUrl || item.url;

  // Allow non-HTTP(S) schemes (e.g., blob:, data:, chrome-extension:) such as GitHub "Download raw file"
  // and client-side JS exports to complete normally in Chrome without silently cancelling them.
  if (!isSupportedDownloadUrl(rawResolvedUrl)) {
    const syncState = activeIntercepts.get(item.id);
    if (syncState) syncState.skip = true;
    const done = determiningWaiters.get(item.id);
    if (done) {
      determiningWaiters.delete(item.id);
      done();
    }
    try {
      suggest();
    } catch {
      void chrome.runtime.lastError;
    }
    return false;
  }

  // Fast synchronous check for extension-initiated downloads
  if (isKnownExtensionDownloadSync(item) || consumeOneShotUrlPass(item)) {
    allowedExtensionDownloadIds.add(item.id);
    const syncState = activeIntercepts.get(item.id);
    if (syncState) syncState.skip = true;
    const done = determiningWaiters.get(item.id);
    if (done) {
      determiningWaiters.delete(item.id);
      done();
    }
    removePendingItem("dl_" + item.id).catch(() => {});
    try {
      suggest();
    } catch {
      void chrome.runtime.lastError;
    }
    return false;
  }

  const requestId = "dl_" + item.id;
  const resolvedUrl = rawResolvedUrl;
  const resolvedFilename = extractFilename(resolvedUrl, item.filename);
  const resolvedType = classifyDownloadRequest(resolvedUrl, resolvedFilename, item.mime);

  const updates = {
    url: resolvedUrl,
    originalUrl: item.url || resolvedUrl,
    requestType: resolvedType
  };
  if (resolvedFilename) updates.filename = resolvedFilename;
  if (item.totalBytes && item.totalBytes > 0) updates.totalBytes = item.totalBytes;
  if (item.mime) updates.mime = item.mime;

  // Record synchronously BEFORE async storage work so onCreated captures the real filename/URL even on 1ms CDNs.
  const syncState = activeIntercepts.get(item.id);
  if (syncState) {
    syncState.url = updates.url;
    syncState.originalUrl = updates.originalUrl;
    syncState.requestType = updates.requestType;
    if (updates.filename) syncState.filename = updates.filename;
    if (updates.totalBytes) syncState.totalBytes = updates.totalBytes;
    if (updates.mime) syncState.mime = updates.mime;
    syncState.resolvedByDetermining = true;
  }

  (async () => {
    await updatePendingItemState(requestId, updates);

    // Block Chrome's built-in downloader & "Save As" dialog cleanly:
    // Cancel & erase BEFORE calling suggest() (and never call suggest() on an erased downloadId).
    await safeCancelAndEraseDownload(item.id);

    if (syncState) {
      syncState.determiningCompleted = true;
    }

    const done = determiningWaiters.get(item.id);
    if (done) {
      determiningWaiters.delete(item.id);
      done();
    }
  })();

  return true;
});

chrome.downloads.onChanged.addListener(async delta => {
  const map = await getPendingDownloadsMap();
  for (const [id, entry] of Object.entries(map)) {
    if (entry.chromeDownloadId === delta.id) {
      const updates = {};
      if (delta.filename && delta.filename.current) {
        const clean = sanitizeChromeFilename(delta.filename.current);
        if (clean) updates.filename = clean;
      }
      if (delta.totalBytes && delta.totalBytes.current > 0) {
        updates.totalBytes = delta.totalBytes.current;
      }
      if (delta.state && delta.state.current) {
        updates.chromeState = delta.state.current;
      }
      if (Object.keys(updates).length > 0) {
        await updatePendingItemState(id, updates);
      }
      break;
    }
  }
});

// Clean up paused Chrome download if user closes chooser popup with [X]
chrome.windows.onRemoved.addListener(async windowId => {
  const requestId = await untrackChooserWindow(windowId);
  if (!requestId) return;

  const entry = await getPendingItem(requestId);
  if (entry) {
    if (entry.chromeDownloadId) {
      await safeCancelAndEraseDownload(entry.chromeDownloadId);
    }
    await removePendingItem(requestId);
  }
});

// Runtime Message Handling
chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  (async () => {
    if (!message || typeof message !== "object") {
      return { ok: false, error: "Invalid message payload." };
    }

    switch (message.type) {
      case "INTERCEPT_LINK":
        return await handleInterceptedLink(message);

      case "GET_PENDING":
        return { ok: true, items: await getPendingDownloadsList() };

      case "GET_PENDING_ITEM":
        return { ok: true, item: await getPendingItem(message.id) };

      case "DETECT_MANAGERS": {
        try {
          const result = await sendNativeMessage({ version: 2, action: "detect" });
          updateCompanionStatusBadge(true);
          return {
            ok: true,
            detected: result?.managers || {},
            conflicts: result?.conflicts || [],
            settings: result?.settings || null
          };
        } catch (error) {
          updateCompanionStatusBadge(false);
          return { ok: false, companionMissing: true, error: error.message };
        }
      }

      case "GET_HEALTH": {
        try {
          const healthResult = await sendNativeMessage({ version: 2, action: "health" });
          const detectResult = await sendNativeMessage({ version: 2, action: "detect" });
          updateCompanionStatusBadge(true);
          return {
            ok: true,
            health: healthResult,
            detected: detectResult?.managers || {},
            conflicts: detectResult?.conflicts || [],
            settings: detectResult?.settings || healthResult?.settings || null
          };
        } catch (error) {
          updateCompanionStatusBadge(false);
          return { ok: false, companionMissing: true, error: error.message };
        }
      }

      case "CHOOSE_MANAGER": {
        const requestId = message.requestId;
        const manager = (message.manager || "").toLowerCase();
        const entry = await getPendingItem(requestId);

        if (!entry) {
          return { ok: false, error: "Download is no longer pending." };
        }

        if (!["idm", "fdm", "ytdlp"].includes(manager)) {
          return { ok: false, error: `Invalid download manager '${manager}'.` };
        }

        const reqType = entry.requestType || classifyDownloadRequest(entry.url, entry.filename, entry.mime);
        if ((reqType === "torrent" || reqType === "magnet") && manager !== "fdm") {
          return {
            ok: false,
            requireFdm: true,
            error: "Torrent files and magnet links can only be downloaded via Free Download Manager (FDM)."
          };
        }

        try {
          const safeFilename = sanitizeChromeFilename(entry.filename);
          const result = await sendNativeMessage({
            version: 2,
            action: "download",
            manager: manager,
            url: entry.url,
            filename: safeFilename,
            referer: entry.referer,
            mimeType: entry.mime,
            format: message.format || "best",
            interactive: message.interactive !== false
          });

          if (result?.ok && result?.launched) {
            if (entry.chromeDownloadId) {
              await safeCancelAndEraseDownload(entry.chromeDownloadId);
              entry.chromeDownloadId = null;
            }
            await removePendingItem(requestId);
            return {
              ok: true,
              handedOff: true,
              message: result.message || `Download handed off to ${manager.toUpperCase()}.`,
              mechanism: result.mechanism,
              warning: result.decision?.warning || null
            };
          }

          return {
            ok: false,
            fallback: reqType !== "torrent" && reqType !== "magnet",
            requireFdm: result?.decision?.routeAction === "RequireFdmForTorrent",
            officialDownloadUrl: result?.decision?.officialDownloadUrl || null,
            error: result?.message || `${manager.toUpperCase()} handoff failed.`
          };
        } catch (nativeError) {
          return {
            ok: false,
            fallback: reqType !== "torrent" && reqType !== "magnet",
            error: `Native companion host communication error: ${nativeError.message}`
          };
        }
      }

      case "USE_CHROME": {
        const requestId = message.requestId;
        const entry = await getPendingItem(requestId);
        if (!entry) {
          return { ok: false, error: "Download is no longer pending." };
        }

        const reqType = entry.requestType || classifyDownloadRequest(entry.url, entry.filename, entry.mime);
        if (reqType === "torrent" || reqType === "magnet") {
          return {
            ok: false,
            requireFdm: true,
            error: "Torrent files and magnet links cannot fall back to Chrome. Free Download Manager is required."
          };
        }

        try {
          // Focus a normal Chrome browser window BEFORE starting the download so Chrome's
          // download bubble or "Save As" dialog attaches to Chrome rather than the closing popup!
          try {
            const normalWins = await chrome.windows.getAll({ windowTypes: ["normal"] });
            if (normalWins && normalWins.length > 0) {
              const targetWin = normalWins.find(w => w.focused) || normalWins[0];
              if (targetWin?.id) {
                await chrome.windows.update(targetWin.id, { focused: true });
              }
            }
          } catch {}

          const cleanName = sanitizeChromeFilename(entry.filename);
          // Add 1-shot URL pass BEFORE calling chrome.downloads.download so onCreated never intercepts it
          addOneShotUrlPass(entry.url);
          if (entry.originalUrl && entry.originalUrl !== entry.url) {
            addOneShotUrlPass(entry.originalUrl);
          }

          // Omit saveAs so Chrome honors the user's own "Ask where to save each file" preference
          const dlOptions = { url: entry.url };
          if (cleanName) {
            dlOptions.filename = cleanName;
          }

          let started = await startChromeDownload(dlOptions);
          // Retry without filename hint if Chrome rejected filename string
          if (!started.ok && dlOptions.filename) {
            addOneShotUrlPass(entry.url);
            started = await startChromeDownload({ url: entry.url });
          }
          // Fallback to original pre-redirect URL if signed CDN URL expired
          if (!started.ok && entry.originalUrl && entry.originalUrl !== entry.url) {
            addOneShotUrlPass(entry.originalUrl);
            started = await startChromeDownload({ url: entry.originalUrl });
          }

          if (started.ok && started.downloadId) {
            allowedExtensionDownloadIds.add(started.downloadId);
            clearOneShotUrlPass(entry.url);
            if (entry.originalUrl) clearOneShotUrlPass(entry.originalUrl);

            // Wake up and clear any waiter created before callback attached downloadId
            const pendingWaiter = determiningWaiters.get(started.downloadId);
            if (pendingWaiter) {
              determiningWaiters.delete(started.downloadId);
              pendingWaiter();
            }
            await removePendingItem("dl_" + started.downloadId);

            // Briefly verify Chrome didn't immediately interrupt due to missing Referer on protected servers
            await new Promise(r => setTimeout(r, 450));
            const dlCheck = await new Promise(res => {
              chrome.downloads.search({ id: started.downloadId }, items => {
                void chrome.runtime.lastError;
                res(items && items[0] ? items[0] : null);
              });
            });

            if (dlCheck && dlCheck.state === "interrupted" && dlCheck.error !== "USER_CANCELED") {
              await safeCancelAndEraseDownload(started.downloadId);
              const fallbackUrl = entry.originalUrl || entry.url;
              addOneShotUrlPass(fallbackUrl);
              if (entry.url && entry.url !== fallbackUrl) addOneShotUrlPass(entry.url);
              await chrome.tabs.create({ url: fallbackUrl, active: false });
            }
          } else {
            const fallbackUrl = entry.originalUrl || entry.url;
            addOneShotUrlPass(fallbackUrl);
            if (entry.url && entry.url !== fallbackUrl) addOneShotUrlPass(entry.url);
            await chrome.tabs.create({ url: fallbackUrl, active: false });
          }

          sendNativeMessage({
            version: 2,
            action: "log_chrome_fallback",
            url: entry.url,
            filename: cleanName
          }).catch(() => {});

          await removePendingItem(requestId);
          return { ok: true, message: "Download proceeding with built-in browser." };
        } catch (error) {
          return { ok: false, error: `Failed to continue Chrome download: ${error.message}` };
        }
      }

      case "DISMISS": {
        const requestId = message.requestId;
        const entry = await getPendingItem(requestId);
        if (entry && entry.chromeDownloadId) {
          await safeCancelAndEraseDownload(entry.chromeDownloadId);
          entry.chromeDownloadId = null;
        }
        await removePendingItem(requestId);
        return { ok: true };
      }

      case "YTDLP_DOWNLOAD": {
        if (!isSupportedDownloadUrl(message.url)) {
          return { ok: false, error: "Only HTTP/HTTPS URLs are supported." };
        }
        try {
          return await sendNativeMessage({
            version: 2,
            action: "download",
            manager: "ytdlp",
            url: message.url,
            format: message.format || "best",
            interactive: message.interactive !== false
          });
        } catch (err) {
          return { ok: false, error: err.message };
        }
      }

      case "YTDLP_INFO": {
        if (!isSupportedDownloadUrl(message.url)) {
          return { ok: false, error: "Only HTTP/HTTPS URLs are supported." };
        }
        try {
          return await sendNativeMessage({
            version: 2,
            action: "ytdlp_info",
            url: message.url
          });
        } catch (err) {
          return { ok: false, error: err.message };
        }
      }

      case "LAUNCH_APP": {
        try {
          return await sendNativeMessage({
            version: 2,
            action: "launch_app",
            section: message.section || "Dashboard"
          });
        } catch (err) {
          return { ok: false, error: err.message };
        }
      }

      default:
        return { ok: false, error: `Unknown message type '${message.type}'.` };
    }
  })()
    .then(sendResponse)
    .catch(err => sendResponse({ ok: false, error: err.message }));

  return true;
});

function registerContextMenus() {
  if (!chrome.contextMenus) return;
  try {
    chrome.contextMenus.removeAll(() => {
      void chrome.runtime.lastError;
      chrome.contextMenus.create({
        id: "rfl-download-target",
        title: "Download with RFL Download Selector",
        contexts: ["link", "video", "audio"]
      }, () => { void chrome.runtime.lastError; });

      chrome.contextMenus.create({
        id: "rfl-download-page",
        title: "Send page URL to RFL Download Selector",
        contexts: ["page"]
      }, () => { void chrome.runtime.lastError; });
    });
  } catch {}
}

function updateCompanionStatusBadge(connected) {
  if (!chrome.action?.setBadgeText) return;
  try {
    if (connected) {
      chrome.action.setBadgeText({ text: "" });
    } else {
      chrome.action.setBadgeBackgroundColor?.({ color: "#E59D22" });
      chrome.action.setBadgeText({ text: "!" });
    }
  } catch {}
}

async function verifyCompanionAppOnInstall(openWarningTabOnMissing) {
  try {
    const res = await sendNativeMessage({ version: 2, action: "health" });
    if (res && res.ok !== false) {
      updateCompanionStatusBadge(true);
      return true;
    }
  } catch {}

  updateCompanionStatusBadge(false);
  if (openWarningTabOnMissing && chrome.tabs?.create) {
    try {
      await chrome.tabs.create({
        url: chrome.runtime.getURL("diagnostics.html?missingApp=1#install-app"),
        active: true
      });
    } catch {}
  }
  return false;
}

chrome.runtime.onInstalled.addListener(async details => {
  registerContextMenus();
  const isFreshInstall = details?.reason === "install";
  await verifyCompanionAppOnInstall(isFreshInstall);
});

if (chrome.contextMenus?.onClicked) {
  chrome.contextMenus.onClicked.addListener(async (info, tab) => {
    const rawUrl = info.menuItemId === "rfl-download-page"
      ? (info.pageUrl || tab?.url || "")
      : (info.linkUrl || info.srcUrl || "");

    if (!rawUrl) return;
    const isMagnet = rawUrl.toLowerCase().startsWith("magnet:");
    if (!isMagnet && !isSupportedDownloadUrl(rawUrl)) return;

    await handleInterceptedLink({
      url: rawUrl,
      filename: "",
      referer: info.pageUrl || tab?.url || "",
      source: "context_menu",
      requestType: isMagnet ? "torrent" : undefined
    });
  });
}

chrome.runtime.onStartup.addListener(async () => {
  registerContextMenus();
  verifyCompanionAppOnInstall(false).catch(() => {});

  try {
    const tabs = await chrome.tabs.query({});
    for (const tab of tabs) {
      if (tab.url && tab.url.includes("chooser.html") && tab.id) {
        await chrome.tabs.remove(tab.id).catch(() => {});
      }
    }
  } catch {}

  try {
    const map = await getPendingDownloadsMap();
    const now = Date.now();
    const pruned = {};
    for (const [id, entry] of Object.entries(map)) {
      if (entry && entry.createdAt && (now - entry.createdAt < 5 * 60 * 1000)) {
        pruned[id] = entry;
      }
    }
    await chrome.storage.local.set({ [STORAGE_PENDING_KEY]: pruned });
    await chrome.storage.local.set({ [STORAGE_CHOOSER_WINDOWS_KEY]: {} });
  } catch {}
});

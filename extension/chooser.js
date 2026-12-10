// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

(function () {
  "use strict";

  const params = new URLSearchParams(window.location.search);
  const requestId = params.get("id");

  const filenameEl = document.getElementById("filename");
  const hostnameEl = document.getElementById("hostname");
  const fileSizeEl = document.getElementById("fileSize");
  const fileExtBadgeEl = document.getElementById("fileExtBadge");

  const torrentPolicyBanner = document.getElementById("torrentPolicyBanner");
  const missingCompanionPanel = document.getElementById("missingCompanionPanel");
  const btnDownloadCompanionApp = document.getElementById("btnDownloadCompanionApp");
  const btnRetryCompanion = document.getElementById("btnRetryCompanion");
  const missingFdmPanel = document.getElementById("missingFdmPanel");
  const btnInstallFdm = document.getElementById("btnInstallFdm");
  const btnConfigureFdmApp = document.getElementById("btnConfigureFdmApp");
  const btnRetryFdm = document.getElementById("btnRetryFdm");

  const btnIdm = document.getElementById("btnIdm");
  const idmStatusBadge = document.getElementById("idmStatusBadge");
  const idmDesc = document.getElementById("idmDesc");

  const btnFdm = document.getElementById("btnFdm");
  const fdmStatusBadge = document.getElementById("fdmStatusBadge");
  const fdmDesc = document.getElementById("fdmDesc");

  const btnYtdlp = document.getElementById("btnYtdlp");
  const ytdlpStatusBadge = document.getElementById("ytdlpStatusBadge");
  const ytdlpDesc = document.getElementById("ytdlpDesc");
  const ytdlpOptionsRow = document.getElementById("ytdlpOptionsRow");
  const ytdlpFormatSelect = document.getElementById("ytdlpFormatSelect");
  const ytdlpInteractiveCheck = document.getElementById("ytdlpInteractiveCheck");

  const btnChrome = document.getElementById("btnChrome");
  const browserLogoEl = document.getElementById("browserLogo");
  const browserInBuildTitleEl = document.getElementById("browserInBuildTitle");
  const chromeSubtitle = document.getElementById("chromeSubtitle");
  const btnCancel = document.getElementById("btnCancel");
  const btnOpenDesktop = document.getElementById("btnOpenDesktop");

  const hostBrowser = typeof detectHostBrowser === "function"
    ? detectHostBrowser()
    : { key: "chrome", name: "Google Chrome", buttonTitle: "Chrome In-Build", logoText: "🌐" };

  if (browserInBuildTitleEl) {
    browserInBuildTitleEl.textContent = hostBrowser.buttonTitle;
  }
  if (browserLogoEl) {
    browserLogoEl.textContent = hostBrowser.logoText;
    if (hostBrowser.key === "edge") {
      browserLogoEl.classList.add("edge-logo");
    }
  }

  const statusAlert = document.getElementById("statusAlert");
  const statusIcon = document.getElementById("statusIcon");
  const statusMessage = document.getElementById("statusMessage");

  let currentItem = null;
  let isTorrentOrMagnet = false;

  function sendRuntime(message) {
    return new Promise(resolve => {
      chrome.runtime.sendMessage(message, response => {
        if (chrome.runtime.lastError) {
          resolve({ ok: false, error: chrome.runtime.lastError.message });
        } else {
          resolve(response || { ok: false });
        }
      });
    });
  }

  function formatBytes(bytes) {
    if (!bytes || bytes <= 0) return "";
    const units = ["B", "KB", "MB", "GB", "TB"];
    let i = 0;
    let val = bytes;
    while (val >= 1024 && i < units.length - 1) {
      val /= 1024;
      i++;
    }
    return `${val.toFixed(1)} ${units[i]}`;
  }

  function showAlert(msg, type = "info") {
    statusAlert.className = `status-alert alert-${type}`;
    statusMessage.textContent = msg;
    statusIcon.textContent = type === "success" ? "✓" : type === "error" ? "⚠️" : "ℹ️";
    statusAlert.classList.remove("hidden");
  }

  function setButtonsDisabled(disabled) {
    if (btnIdm) btnIdm.disabled = disabled || isTorrentOrMagnet;
    if (btnFdm) btnFdm.disabled = disabled;
    if (btnYtdlp) btnYtdlp.disabled = disabled || isTorrentOrMagnet;
    if (btnChrome) btnChrome.disabled = disabled || isTorrentOrMagnet;
  }

  function applyTheme(themeName) {
    if (themeName && themeName.toLowerCase() === "light") {
      document.body.classList.add("theme-light");
    } else {
      document.body.classList.remove("theme-light");
    }
  }

  async function loadItem() {
    if (!requestId) {
      window.close();
      return;
    }

    let item = null;
    for (let attempt = 0; attempt < 4; attempt++) {
      const response = await sendRuntime({ type: "GET_PENDING_ITEM", id: requestId });
      if (response && response.ok && response.item) {
        item = response.item;
        break;
      }
      await new Promise(r => setTimeout(r, 150));
    }

    if (!item || (Date.now() - (item.createdAt || 0) > 5 * 60 * 1000)) {
      window.close();
      return;
    }

    currentItem = item;
    renderItemDetails(currentItem);
  }

  function renderItemDetails(item) {
    if (!item) return;
    const rawName = (item.filename || "").trim();
    const isPlaceholder = !rawName || rawName.toLowerCase() === "downloaded_file" || rawName.toLowerCase() === "download";

    let hostLabel = "External link";
    try {
      const url = new URL(item.url);
      hostLabel = url.protocol === "magnet:" ? "magnet URI" : url.hostname;
    } catch {}
    hostnameEl.textContent = hostLabel;

    const displayName = isPlaceholder ? `Download from ${hostLabel}` : rawName;
    filenameEl.textContent = displayName;
    filenameEl.title = isPlaceholder ? item.url : rawName;

    if (item.totalBytes && item.totalBytes > 0) {
      fileSizeEl.textContent = `· ${formatBytes(item.totalBytes)}`;
    }

    const reqType = (item.requestType || "").toLowerCase();
    isTorrentOrMagnet = reqType === "torrent" || reqType === "magnet" ||
                        (item.url || "").toLowerCase().startsWith("magnet:") ||
                        rawName.toLowerCase().endsWith(".torrent");

    if (isTorrentOrMagnet) {
      fileExtBadgeEl.textContent = reqType === "magnet" ? "MAGNET" : "TORRENT";
      fileExtBadgeEl.className = "badge badge-warning";
      torrentPolicyBanner.classList.remove("hidden");
      btnChrome.disabled = true;
      chromeSubtitle.textContent = "Disabled for torrents/magnets (FDM required)";
    } else if (!isPlaceholder && rawName.includes(".")) {
      const extMatch = rawName.split(".").pop();
      if (extMatch && extMatch.length <= 6) {
        fileExtBadgeEl.textContent = extMatch.toUpperCase();
        fileExtBadgeEl.className = "badge badge-primary";
      }
    } else {
      fileExtBadgeEl.textContent = "FILE";
      fileExtBadgeEl.className = "badge badge-neutral";
    }
  }

  // Keep UI reactive if Content-Disposition resolves slightly after chooser loads
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area === "local" && changes.rflPendingDownloads && requestId) {
      const updatedMap = changes.rflPendingDownloads.newValue || {};
      if (updatedMap[requestId]) {
        currentItem = updatedMap[requestId];
        renderItemDetails(currentItem);
      }
    }
  });

  async function checkManagers() {
    const response = await sendRuntime({ type: "DETECT_MANAGERS" });
    if (!response.ok) {
      if (missingCompanionPanel) {
        missingCompanionPanel.classList.remove("hidden");
      }
      showAlert(`Windows Companion Host unavailable (${response.error || "App not installed or registered"}). Download the RFL Windows app or use ${hostBrowser.buttonTitle}.`, "error");
      btnIdm.disabled = true;
      btnFdm.disabled = true;
      btnYtdlp.disabled = true;
      idmStatusBadge.textContent = "App offline";
      fdmStatusBadge.textContent = "App offline";
      ytdlpStatusBadge.textContent = "App offline";
      if (isTorrentOrMagnet) {
        missingFdmPanel.classList.remove("hidden");
      }
      return;
    }

    if (missingCompanionPanel) {
      missingCompanionPanel.classList.add("hidden");
    }

    if (response.settings) {
      applyTheme(response.settings.theme);
      if (response.settings.defaultYtDlpFormat && ytdlpFormatSelect) {
        ytdlpFormatSelect.value = response.settings.defaultYtDlpFormat;
      }
    }

    const detected = response.detected || {};
    const fdm = detected.fdm || {};
    const idm = detected.idm || {};
    const ytdlp = detected.ytdlp || {};
    const ffmpeg = detected.ffmpeg || {};

    // 1. Free Download Manager
    if (fdm.installed && fdm.passesValidation !== false) {
      btnFdm.disabled = false;
      fdmStatusBadge.textContent = "Available";
      fdmStatusBadge.className = "badge badge-success";
      fdmDesc.textContent = `v${fdm.version || "detected"} · ${isTorrentOrMagnet ? "Torrent/Magnet Ready" : "FDM Bridge Ready"}`;
      missingFdmPanel.classList.add("hidden");
    } else {
      btnFdm.disabled = true;
      fdmStatusBadge.textContent = "Not Installed";
      fdmStatusBadge.className = "badge badge-neutral";
      fdmDesc.textContent = "Free Download Manager not detected";
      if (isTorrentOrMagnet) {
        missingFdmPanel.classList.remove("hidden");
      }
    }

    // 2. Internet Download Manager
    if (isTorrentOrMagnet) {
      btnIdm.disabled = true;
      idmStatusBadge.textContent = "Blocked (Torrent)";
      idmStatusBadge.className = "badge badge-warning";
      idmDesc.textContent = "Torrents and magnets must use FDM";
    } else if (idm.installed) {
      btnIdm.disabled = false;
      idmStatusBadge.textContent = "Available";
      idmStatusBadge.className = "badge badge-success";
      idmDesc.textContent = `${idm.version || "detected"} · COM/CLI Ready`;
    } else {
      btnIdm.disabled = true;
      idmStatusBadge.textContent = "Not Installed";
      idmStatusBadge.className = "badge badge-neutral";
      idmDesc.textContent = "IDM is not installed on this PC";
    }

    // 3. yt-dlp + FFmpeg
    if (isTorrentOrMagnet) {
      btnYtdlp.disabled = true;
      ytdlpStatusBadge.textContent = "N/A";
      ytdlpStatusBadge.className = "badge badge-neutral";
      ytdlpDesc.textContent = "For video/media links only";
      ytdlpOptionsRow.classList.add("hidden");
    } else if (ytdlp.installed) {
      btnYtdlp.disabled = false;
      ytdlpStatusBadge.textContent = "Available";
      ytdlpStatusBadge.className = "badge badge-success";
      const ffNote = ffmpeg.installed ? "FFmpeg ready" : "FFmpeg missing";
      ytdlpDesc.textContent = `v${ytdlp.version || "detected"} · ${ffNote}`;
      ytdlpOptionsRow.classList.remove("hidden");
    } else {
      btnYtdlp.disabled = true;
      ytdlpStatusBadge.textContent = "Not Installed";
      ytdlpStatusBadge.className = "badge badge-neutral";
      ytdlpDesc.textContent = "yt-dlp not detected";
      ytdlpOptionsRow.classList.add("hidden");
    }
  }

  async function handleManagerChoice(manager) {
    setButtonsDisabled(true);
    const displayName = manager === "ytdlp" ? "yt-dlp" : manager.toUpperCase();
    showAlert(`Routing to ${displayName} via RFL Windows host…`, "info");

    const payload = {
      type: "CHOOSE_MANAGER",
      requestId: requestId,
      manager: manager
    };

    if (manager === "ytdlp") {
      payload.format = ytdlpFormatSelect ? ytdlpFormatSelect.value : "best";
      payload.interactive = ytdlpInteractiveCheck ? ytdlpInteractiveCheck.checked : true;
    }

    const result = await sendRuntime(payload);

    if (result && result.handedOff) {
      const msg = result.warning
        ? `${result.message} (${result.warning})`
        : (result.message || `Download handed off to ${displayName}.`);
      showAlert(msg, "success");
      setTimeout(() => window.close(), 1200);
      return;
    }

    showAlert(result?.error || `${displayName} handoff failed.`, "error");
    setButtonsDisabled(false);
    await checkManagers();
  }

  async function handleChromeFallback() {
    if (isTorrentOrMagnet) {
      showAlert(`Torrents and magnet links cannot use ${hostBrowser.buttonTitle}. Free Download Manager is required.`, "error");
      return;
    }
    setButtonsDisabled(true);
    showAlert(`Proceeding with ${hostBrowser.buttonTitle} download…`, "info");

    const result = await sendRuntime({
      type: "USE_CHROME",
      requestId: requestId
    });

    if (result && result.ok) {
      window.close();
    } else {
      showAlert(result?.error || `Failed to start ${hostBrowser.buttonTitle} download.`, "error");
      setButtonsDisabled(false);
    }
  }

  async function handleDismiss() {
    await sendRuntime({ type: "DISMISS", requestId: requestId });
    window.close();
  }

  btnIdm.addEventListener("click", () => handleManagerChoice("idm"));
  btnFdm.addEventListener("click", () => handleManagerChoice("fdm"));
  btnYtdlp.addEventListener("click", () => handleManagerChoice("ytdlp"));
  btnChrome.addEventListener("click", handleChromeFallback);
  btnCancel.addEventListener("click", handleDismiss);

  btnOpenDesktop.addEventListener("click", () => {
    sendRuntime({ type: "LAUNCH_APP", section: "Dashboard" });
  });

  btnInstallFdm.addEventListener("click", () => {
    chrome.tabs.create({ url: "https://www.freedownloadmanager.org/download.htm" });
  });

  btnConfigureFdmApp.addEventListener("click", () => {
    sendRuntime({ type: "LAUNCH_APP", section: "Applications" });
  });

  if (btnDownloadCompanionApp) {
    btnDownloadCompanionApp.addEventListener("click", () => {
      if (typeof openRflAppDownloadPage === "function") {
        openRflAppDownloadPage("diagnostics.html?missingApp=1#install-app");
      } else {
        chrome.tabs.create({ url: chrome.runtime.getURL("diagnostics.html?missingApp=1#install-app") });
      }
    });
  }

  if (btnRetryCompanion) {
    btnRetryCompanion.addEventListener("click", async () => {
      showAlert("Checking RFL Windows Companion Host connection…", "info");
      await checkManagers();
    });
  }

  btnRetryFdm.addEventListener("click", async () => {
    showAlert("Re-scanning for Free Download Manager…", "info");
    await checkManagers();
  });

  loadItem()
    .then(() => checkManagers())
    .catch(err => showAlert(`Initialization error: ${err.message}`, "error"));
})();

// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

(function () {
  "use strict";

  const pendingList = document.getElementById("pendingList");
  const emptyState = document.getElementById("emptyState");
  const pendingCountLabel = document.getElementById("pendingCountLabel");
  const btnRefresh = document.getElementById("btnRefresh");
  const btnOpenDesktopApp = document.getElementById("btnOpenDesktopApp");
  const missingCompanionBanner = document.getElementById("missingCompanionBanner");
  const btnDownloadDesktopApp = document.getElementById("btnDownloadDesktopApp");
  const hostBrowser = typeof detectHostBrowser === "function"
    ? detectHostBrowser()
    : { key: "chrome", name: "Google Chrome", buttonTitle: "Chrome In-Build", popupButtonLabel: "Chrome In-Build" };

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

  function formatTime(timestamp) {
    if (!timestamp) return "";
    const seconds = Math.floor((Date.now() - timestamp) / 1000);
    if (seconds < 60) return "just now";
    const minutes = Math.floor(seconds / 60);
    if (minutes < 60) return `${minutes}m ago`;
    const hours = Math.floor(minutes / 60);
    return `${hours}h ago`;
  }

  function applyTheme(themeName) {
    if (themeName && themeName.toLowerCase() === "light") {
      document.body.classList.add("theme-light");
    } else {
      document.body.classList.remove("theme-light");
    }
  }

  async function renderPendingList() {
    const response = await sendRuntime({ type: "GET_PENDING" });
    const items = response?.items || [];

    pendingCountLabel.textContent = `Pending Choices (${items.length})`;
    pendingList.replaceChildren();

    if (items.length === 0) {
      emptyState.classList.remove("hidden");
      pendingList.classList.add("hidden");
      return;
    }

    emptyState.classList.add("hidden");
    pendingList.classList.remove("hidden");

    for (const item of items) {
      const reqType = (item.requestType || "").toLowerCase();
      const isTorrent = reqType === "torrent" || reqType === "magnet";

      const card = document.createElement("div");
      card.className = "popup-item-card";

      const infoDiv = document.createElement("div");
      infoDiv.className = "popup-item-info";

      const titleRow = document.createElement("div");
      titleRow.className = "popup-item-title-row";

      const nameSpan = document.createElement("strong");
      nameSpan.className = "popup-item-name";
      nameSpan.textContent = item.filename || "Downloaded File";
      nameSpan.title = item.url;
      titleRow.appendChild(nameSpan);

      const subRow = document.createElement("div");
      subRow.className = "popup-item-sub";

      let host = "web link";
      try {
        const u = new URL(item.url);
        host = u.protocol === "magnet:" ? "magnet URI (FDM only)" : u.hostname;
      } catch {}

      const hostSpan = document.createElement("span");
      hostSpan.textContent = host;

      const timeSpan = document.createElement("span");
      timeSpan.className = "popup-item-time";
      timeSpan.textContent = formatTime(item.createdAt);

      subRow.append(hostSpan, document.createTextNode(" · "), timeSpan);
      infoDiv.append(titleRow, subRow);

      const actionsDiv = document.createElement("div");
      actionsDiv.className = "popup-item-actions";

      const openBtn = document.createElement("button");
      openBtn.className = "btn-action-small btn-primary-small";
      openBtn.textContent = "Select…";
      openBtn.addEventListener("click", () => {
        chrome.windows.create({
          url: chrome.runtime.getURL(`chooser.html?id=${encodeURIComponent(item.id)}`),
          type: "popup",
          width: 480,
          height: 645,
          focused: true
        });
        window.close();
      });

      const fdmBtn = document.createElement("button");
      fdmBtn.className = "btn-action-small";
      fdmBtn.textContent = "FDM";
      fdmBtn.addEventListener("click", async () => {
        fdmBtn.disabled = true;
        fdmBtn.textContent = "…";
        const res = await sendRuntime({ type: "CHOOSE_MANAGER", requestId: item.id, manager: "fdm" });
        if (res && res.handedOff) {
          await renderPendingList();
        } else {
          alert(res?.error || "FDM handoff failed.");
          fdmBtn.disabled = false;
          fdmBtn.textContent = "FDM";
        }
      });

      actionsDiv.append(openBtn, fdmBtn);

      if (!isTorrent) {
        const idmBtn = document.createElement("button");
        idmBtn.className = "btn-action-small";
        idmBtn.textContent = "IDM";
        idmBtn.addEventListener("click", async () => {
          idmBtn.disabled = true;
          idmBtn.textContent = "…";
          const res = await sendRuntime({ type: "CHOOSE_MANAGER", requestId: item.id, manager: "idm" });
          if (res && res.handedOff) {
            await renderPendingList();
          } else {
            alert(res?.error || "IDM handoff failed.");
            idmBtn.disabled = false;
            idmBtn.textContent = "IDM";
          }
        });

        const chromeBtn = document.createElement("button");
        chromeBtn.className = "btn-action-small";
        chromeBtn.textContent = hostBrowser.popupButtonLabel || hostBrowser.buttonTitle;
        chromeBtn.title = `Download using ${hostBrowser.buttonTitle}`;
        chromeBtn.addEventListener("click", async () => {
          chromeBtn.disabled = true;
          await sendRuntime({ type: "USE_CHROME", requestId: item.id });
          await renderPendingList();
        });

        actionsDiv.append(idmBtn, chromeBtn);
      }

      const dismissBtn = document.createElement("button");
      dismissBtn.className = "btn-action-small btn-dismiss";
      dismissBtn.textContent = "✕";
      dismissBtn.addEventListener("click", async () => {
        await sendRuntime({ type: "DISMISS", requestId: item.id });
        await renderPendingList();
      });

      actionsDiv.appendChild(dismissBtn);
      card.append(infoDiv, actionsDiv);
      pendingList.appendChild(card);
    }
  }

  btnRefresh.addEventListener("click", () => {
    btnRefresh.classList.add("spinning");
    renderPendingList().finally(() => setTimeout(() => btnRefresh.classList.remove("spinning"), 400));
  });

  if (btnOpenDesktopApp) {
    btnOpenDesktopApp.addEventListener("click", () => {
      sendRuntime({ type: "LAUNCH_APP", section: "Dashboard" });
    });
  }

  chrome.storage.onChanged.addListener((changes, area) => {
    if (area === "local" && changes.rflPendingDownloads) {
      renderPendingList();
    }
  });

  // Video Downloader Controls
  const ytdlpUrlInput = document.getElementById("ytdlpUrlInput");
  const btnYtdlpAnalyze = document.getElementById("btnYtdlpAnalyze");
  const ytdlpPreviewCard = document.getElementById("ytdlpPreviewCard");
  const ytdlpThumb = document.getElementById("ytdlpThumb");
  const ytdlpTitle = document.getElementById("ytdlpTitle");
  const ytdlpChannel = document.getElementById("ytdlpChannel");
  const ytdlpFormatSelect = document.getElementById("ytdlpFormatSelect");
  const ytdlpInteractiveCheck = document.getElementById("ytdlpInteractiveCheck");
  const btnYtdlpDownload = document.getElementById("btnYtdlpDownload");
  const ytdlpAlert = document.getElementById("ytdlpAlert");
  const ytdlpAlertIcon = document.getElementById("ytdlpAlertIcon");
  const ytdlpAlertMsg = document.getElementById("ytdlpAlertMsg");
  const ytdlpHostBadge = document.getElementById("ytdlpHostBadge");

  function showYtdlpAlert(msg, type = "info") {
    if (!ytdlpAlert) return;
    ytdlpAlert.className = `status-alert alert-${type}`;
    ytdlpAlertMsg.textContent = msg;
    ytdlpAlertIcon.textContent = type === "success" ? "✓" : type === "error" ? "⚠️" : "ℹ️";
    ytdlpAlert.classList.remove("hidden");
  }

  try {
    chrome.tabs.query({ active: true, currentWindow: true }, tabs => {
      if (tabs && tabs[0] && tabs[0].url) {
        const activeUrl = tabs[0].url;
        if (activeUrl.startsWith("http://") || activeUrl.startsWith("https://")) {
          const isVideoSite = /youtube\.com|youtu\.be|instagram\.com|twitter\.com|x\.com|tiktok\.com|reddit\.com|vimeo\.com|twitch\.tv|dailymotion\.com|soundcloud\.com/i.test(activeUrl);
          if (isVideoSite) ytdlpUrlInput.value = activeUrl;
        }
      }
    });
  } catch {}

  if (btnDownloadDesktopApp) {
    btnDownloadDesktopApp.addEventListener("click", () => {
      if (typeof openRflAppDownloadPage === "function") {
        openRflAppDownloadPage("diagnostics.html?missingApp=1#install-app");
      } else {
        chrome.tabs.create({ url: chrome.runtime.getURL("diagnostics.html?missingApp=1#install-app") });
      }
    });
  }

  sendRuntime({ type: "DETECT_MANAGERS" }).then(res => {
    if (!res || !res.ok) {
      if (missingCompanionBanner) {
        missingCompanionBanner.classList.remove("hidden");
      }
      if (ytdlpHostBadge) {
        ytdlpHostBadge.textContent = "App Offline";
        ytdlpHostBadge.className = "badge badge-warning";
      }
      if (btnYtdlpDownload) btnYtdlpDownload.disabled = true;
      return;
    }

    if (missingCompanionBanner) {
      missingCompanionBanner.classList.add("hidden");
    }

    if (res?.settings) {
      applyTheme(res.settings.theme);
      if (res.settings.defaultYtDlpFormat && ytdlpFormatSelect) {
        ytdlpFormatSelect.value = res.settings.defaultYtDlpFormat;
      }
    }

    const ytdlp = res?.detected?.ytdlp;
    const ffmpeg = res?.detected?.ffmpeg;
    if (ytdlp && ytdlp.installed) {
      ytdlpHostBadge.textContent = `v${ytdlp.version || "Ready"}${ffmpeg?.installed ? " + FFmpeg" : ""}`;
      ytdlpHostBadge.className = "badge badge-success";
    } else {
      ytdlpHostBadge.textContent = "Not Detected";
      ytdlpHostBadge.className = "badge badge-neutral";
      btnYtdlpDownload.disabled = true;
    }
  });

  btnYtdlpAnalyze.addEventListener("click", async () => {
    const targetUrl = ytdlpUrlInput.value?.trim();
    if (!targetUrl) {
      showYtdlpAlert("Please paste a video or media URL first.", "error");
      return;
    }

    btnYtdlpAnalyze.disabled = true;
    btnYtdlpAnalyze.textContent = "⏳";
    showYtdlpAlert("Inspecting video metadata via yt-dlp…", "info");

    try {
      const result = await sendRuntime({ type: "YTDLP_INFO", url: targetUrl });
      if (result && result.ok && result.data) {
        const data = result.data;
        ytdlpTitle.textContent = data.title || "Video";
        ytdlpChannel.textContent = data.uploader || data.channel || "";
        if (data.thumbnail) {
          ytdlpThumb.src = data.thumbnail;
          ytdlpThumb.classList.remove("hidden");
        } else {
          ytdlpThumb.classList.add("hidden");
        }
        ytdlpPreviewCard.classList.remove("hidden");
        showYtdlpAlert(`Ready: "${data.title || "Video"}"`, "success");
      } else {
        showYtdlpAlert(result?.error || result?.message || "Failed to retrieve video details.", "error");
      }
    } catch (err) {
      showYtdlpAlert(`Error: ${err.message}`, "error");
    } finally {
      btnYtdlpAnalyze.disabled = false;
      btnYtdlpAnalyze.textContent = "🔍";
    }
  });

  btnYtdlpDownload.addEventListener("click", async () => {
    const targetUrl = ytdlpUrlInput.value?.trim();
    if (!targetUrl) {
      showYtdlpAlert("Please enter or paste a video URL.", "error");
      return;
    }

    const format = ytdlpFormatSelect.value;
    const interactive = ytdlpInteractiveCheck.checked;
    btnYtdlpDownload.disabled = true;
    showYtdlpAlert("Launching yt-dlp download…", "info");

    try {
      const result = await sendRuntime({
        type: "YTDLP_DOWNLOAD",
        url: targetUrl,
        format,
        interactive
      });

      if (result && result.ok && result.launched) {
        showYtdlpAlert(result.message || "yt-dlp started!", "success");
        if (interactive) setTimeout(() => window.close(), 1200);
      } else {
        showYtdlpAlert(result?.error || result?.message || "Failed to launch yt-dlp.", "error");
        btnYtdlpDownload.disabled = false;
      }
    } catch (err) {
      showYtdlpAlert(`Error: ${err.message}`, "error");
      btnYtdlpDownload.disabled = false;
    }
  });

  renderPendingList().catch(err => {
    pendingList.innerHTML = `<p class="muted">Error: ${err.message}</p>`;
  });
})();

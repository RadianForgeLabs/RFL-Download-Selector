// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

(function () {
  "use strict";

  const overallStatus = document.getElementById("diagOverallStatus");
  const overallIcon = document.getElementById("diagOverallIcon");
  const overallText = document.getElementById("diagOverallText");
  const diagConflictBanner = document.getElementById("diagConflictBanner");
  const diagConflictText = document.getElementById("diagConflictText");

  const hostBadge = document.getElementById("hostBadge");
  const hostVersionVal = document.getElementById("hostVersionVal");
  const hostOsVal = document.getElementById("hostOsVal");
  const hostRuntimeVal = document.getElementById("hostRuntimeVal");
  const hostHealthVal = document.getElementById("hostHealthVal");

  const btnRunTest = document.getElementById("btnRunTest");
  const btnOpenDesktop = document.getElementById("btnOpenDesktop");
  const installAppSection = document.getElementById("install-app");
  const diagInstallAppDesc = document.getElementById("diagInstallAppDesc");
  const btnDownloadCompanionDiag = document.getElementById("btnDownloadCompanionDiag");
  const btnShowcaseDiag = document.getElementById("btnShowcaseDiag");
  const btnRetryDiag = document.getElementById("btnRetryDiag");
  const extBrowserTitle = document.getElementById("extBrowserTitle");

  if (extBrowserTitle && typeof detectHostBrowser === "function") {
    const hb = detectHostBrowser();
    extBrowserTitle.textContent = `${hb.name} Extension`;
  }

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

  function applyTheme(themeName) {
    if (themeName && themeName.toLowerCase() === "light") {
      document.body.classList.add("theme-light");
    } else {
      document.body.classList.remove("theme-light");
    }
  }

  function setAppCard(prefix, info, fallbackNote) {
    const badge = document.getElementById(`${prefix}DiagBadge`);
    const inst = document.getElementById(`${prefix}InstalledVal`);
    const ver = document.getElementById(`${prefix}VersionVal`);
    const pathEl = document.getElementById(`${prefix}PathVal`);
    const sup = document.getElementById(`${prefix}SupportedVal`);
    const mech = document.getElementById(`${prefix}MechVal`);

    if (info && info.installed) {
      if (badge) { badge.textContent = "Available"; badge.className = "badge badge-success"; }
      if (inst) inst.textContent = "Yes";
      if (ver) ver.textContent = info.version || "Detected";
      if (pathEl) { pathEl.textContent = info.executablePath || "—"; pathEl.title = info.executablePath || ""; }
      if (sup) sup.textContent = `Yes · ${info.mechanism || "Ready"}`;
      if (mech) mech.textContent = info.mechanism || "Ready";
    } else {
      if (badge) { badge.textContent = "Not Detected"; badge.className = "badge badge-neutral"; }
      if (inst) inst.textContent = "No";
      if (ver) ver.textContent = "—";
      if (pathEl) pathEl.textContent = "—";
      if (sup) sup.textContent = fallbackNote || "N/A";
      if (mech) mech.textContent = fallbackNote || "N/A";
    }
  }

  async function runDiagnostics() {
    btnRunTest.disabled = true;
    overallStatus.className = "status-alert alert-info";
    overallIcon.textContent = "⏳";
    overallText.textContent = "Testing connection to RFL Windows Companion Host…";

    try {
      const response = await sendRuntime({ type: "GET_HEALTH" });

      if (!response.ok) {
        overallStatus.className = "status-alert alert-error";
        overallIcon.textContent = "❌";
        overallText.textContent = `Companion Host Unreachable: ${response.error || "Install the RFL Download Selector Windows App or click Register / Repair Native Host."}`;
        hostBadge.textContent = "Disconnected";
        hostBadge.className = "badge badge-error";
        hostHealthVal.textContent = "Unreachable";
        if (installAppSection) installAppSection.classList.remove("hidden");
        return;
      }

      if (installAppSection) installAppSection.classList.add("hidden");

      if (response.settings) applyTheme(response.settings.theme);

      const health = response.health || {};
      const detected = response.detected || {};
      const conflicts = response.conflicts || [];

      overallStatus.className = "status-alert alert-success";
      overallIcon.textContent = "✓";
      overallText.textContent = `Companion Host Active & Healthy (Protocol v${health.protocolVersion || 2}).`;

      hostBadge.textContent = "Connected";
      hostBadge.className = "badge badge-success";
      hostVersionVal.textContent = health.hostVersion || "1.0.0";
      hostOsVal.textContent = health.os || "Windows";
      hostRuntimeVal.textContent = health.runtime || ".NET 8";
      hostHealthVal.textContent = "Healthy (stdio JSON)";

      setAppCard("fdm", detected.fdm);
      setAppCard("idm", detected.idm);
      setAppCard("ytdlp", detected.ytdlp);
      setAppCard("ffmpeg", detected.ffmpeg, "Optional (muxing/MP3 unavailable)");

      const activeConflicts = conflicts.filter(c => c.isActiveConflict);
      if (activeConflicts.length > 0) {
        diagConflictBanner.classList.remove("hidden");
        diagConflictText.textContent = `Conflicting Chrome extension(s) active: ${activeConflicts.map(c => c.name).join(", ")}. Disable them in chrome://extensions or manage via RFL Desktop App.`;
      } else {
        diagConflictBanner.classList.add("hidden");
      }
    } catch (err) {
      overallStatus.className = "status-alert alert-error";
      overallIcon.textContent = "❌";
      overallText.textContent = `Diagnostic error: ${err.message}`;
    } finally {
      btnRunTest.disabled = false;
    }
  }

  const diagParams = new URLSearchParams(window.location.search);
  if (diagParams.get("missingApp") === "1" && installAppSection) {
    installAppSection.classList.remove("hidden");
  }

  const configuredShowcaseUrl = (typeof RFL_URLS !== "undefined" && RFL_URLS.APP_SHOWCASE_URL) ? RFL_URLS.APP_SHOWCASE_URL.trim() : "";
  const configuredDownloadUrl = typeof getRflAppDownloadUrl === "function" ? getRflAppDownloadUrl() : "";

  if (btnShowcaseDiag && configuredShowcaseUrl) {
    btnShowcaseDiag.classList.remove("hidden");
    btnShowcaseDiag.addEventListener("click", () => chrome.tabs.create({ url: configuredShowcaseUrl }));
  }

  if (btnDownloadCompanionDiag) {
    btnDownloadCompanionDiag.addEventListener("click", () => {
      if (configuredDownloadUrl) {
        chrome.tabs.create({ url: configuredDownloadUrl });
      } else if (diagInstallAppDesc) {
        diagInstallAppDesc.textContent = "Download URL is not configured yet in extension/config.js (APP_DOWNLOAD_URL / APP_SHOWCASE_URL). If you already have the Windows installer (RFLDownloadSelector-Setup-1.0.0-win-x64.exe), run it on Windows and click Retry Connection.";
      }
    });
  }

  if (btnRetryDiag) {
    btnRetryDiag.addEventListener("click", runDiagnostics);
  }

  btnRunTest.addEventListener("click", runDiagnostics);
  if (btnOpenDesktop) {
    btnOpenDesktop.addEventListener("click", () => {
      sendRuntime({ type: "LAUNCH_APP", section: "BrowserIntegration" });
    });
  }

  runDiagnostics();
})();

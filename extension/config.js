// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

/**
 * Central website, release URLs, and host browser detection for RFL Download Selector.
 * Supports both Google Chrome and Microsoft Edge ("Chrome In-Build" / "Edge In-Build").
 * Fill in APP_SHOWCASE_URL and APP_DOWNLOAD_URL before submitting to browser stores.
 */
const RFL_URLS = Object.freeze({
  APP_SHOWCASE_URL: "",
  APP_DOWNLOAD_URL: "",
  GITHUB_RELEASES_URL: "",
  CHROME_WEB_STORE_URL: "",
  EDGE_ADDONS_URL: ""
});

function detectHostBrowser() {
  const ua = (typeof navigator !== "undefined" && navigator.userAgent) ? navigator.userAgent : "";
  const brands = (typeof navigator !== "undefined" && navigator.userAgentData && Array.isArray(navigator.userAgentData.brands))
    ? navigator.userAgentData.brands.map(b => b.brand || "")
    : [];
  const isEdge = /\bEdg\//.test(ua) || brands.some(b => /Microsoft Edge/i.test(b));

  if (isEdge) {
    return {
      key: "edge",
      name: "Microsoft Edge",
      buttonTitle: "Edge In-Build",
      popupButtonLabel: "Edge In-Build",
      extensionsUrl: "edge://extensions",
      subtitle: "Safe built-in browser download",
      logoText: "E"
    };
  }

  return {
    key: "chrome",
    name: "Google Chrome",
    buttonTitle: "Chrome In-Build",
    popupButtonLabel: "Chrome In-Build",
    extensionsUrl: "chrome://extensions",
    subtitle: "Safe built-in browser download",
    logoText: "🌐"
  };
}

function getRflAppDownloadUrl() {
  return (RFL_URLS.APP_DOWNLOAD_URL || RFL_URLS.APP_SHOWCASE_URL || RFL_URLS.GITHUB_RELEASES_URL || "").trim();
}

function openRflAppDownloadPage(fallbackPageUrl = "diagnostics.html?missingApp=1#install-app") {
  const target = getRflAppDownloadUrl();
  const url = target || chrome.runtime.getURL(fallbackPageUrl);
  chrome.tabs.create({ url });
}

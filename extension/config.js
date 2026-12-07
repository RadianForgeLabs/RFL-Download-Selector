// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

/**
 * Central website & release URL configuration for RFL Download Selector.
 * Fill in APP_SHOWCASE_URL and APP_DOWNLOAD_URL before submitting to the Chrome Web Store.
 */
const RFL_URLS = Object.freeze({
  APP_SHOWCASE_URL: "",
  APP_DOWNLOAD_URL: "",
  GITHUB_RELEASES_URL: "",
  CHROME_WEB_STORE_URL: ""
});

function getRflAppDownloadUrl() {
  return (RFL_URLS.APP_DOWNLOAD_URL || RFL_URLS.APP_SHOWCASE_URL || RFL_URLS.GITHUB_RELEASES_URL || "").trim();
}

function openRflAppDownloadPage(fallbackPageUrl = "diagnostics.html?missingApp=1#install-app") {
  const target = getRflAppDownloadUrl();
  const url = target || chrome.runtime.getURL(fallbackPageUrl);
  chrome.tabs.create({ url });
}

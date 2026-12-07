// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

/**
 * RFL Download Selector - Content Script
 * Intercepts magnet: links pre-click (for FDM routing) and injects the YouTube
 * RFL yt-dlp download button. Regular HTTP/HTTPS/blob/data downloads flow naturally
 * through Chrome's network stack and are intercepted by service-worker chrome.downloads.
 */

(function () {
  "use strict";

  function isEligibleAnchor(anchor, event) {
    if (!anchor || !anchor.href) return null;

    // Only intercept standard primary left-clicks without modifier keys
    if (event.button !== 0) return null;
    if (event.ctrlKey || event.shiftKey || event.altKey || event.metaKey) return null;

    let url;
    try {
      url = new URL(anchor.href, window.location.href);
    } catch {
      return null;
    }

    // Intercept magnet: URIs pre-click because Chrome delegates them to OS protocol handlers
    // rather than chrome.downloads.
    if (url.protocol === "magnet:") {
      const dn = (url.searchParams.get("dn") || "").trim() || "Magnet Torrent";
      return { url: url.href, filename: dn, reason: "magnet_uri", requestType: "magnet" };
    }

    // Leave HTTP/HTTPS/blob/data <a href> clicks to Chrome so GitHub Turbo/JS handlers,
    // session cookies, POST/token redirects, /blob/ viewer pages, and blob: exports work
    // natively; actual downloads are caught by chrome.downloads in service-worker.js.
    return null;
  }

  function isContextValid() {
    try {
      return typeof chrome !== "undefined" && Boolean(chrome.runtime && chrome.runtime.id && chrome.runtime.sendMessage);
    } catch {
      return false;
    }
  }

  document.addEventListener(
    "click",
    function onDocumentClick(event) {
      // Guard against orphaned or invalidated content script context (e.g. after extension reload)
      if (!isContextValid()) {
        try {
          document.removeEventListener("click", onDocumentClick, true);
        } catch {}
        return;
      }

      const anchor = event.target.closest("a[href]");
      if (!anchor) return;

      const eligibility = isEligibleAnchor(anchor, event);
      if (!eligibility) return;

      event.preventDefault();
      event.stopPropagation();

      const payload = {
        type: "INTERCEPT_LINK",
        url: eligibility.url,
        filename: eligibility.filename,
        referer: window.location.href,
        source: "link",
        requestType: eligibility.requestType || "normal"
      };

      try {
        chrome.runtime.sendMessage(payload, function (response) {
          if (chrome.runtime.lastError || (response && !response.ok)) {
            console.warn(
              "[RFL Download Selector] Service worker unable to intercept link:",
              chrome.runtime.lastError?.message || response?.error
            );
            // Never silently navigate magnet links on error if RFL was explicitly blocking; for HTTP files allow normal fallback
            if (eligibility.requestType !== "magnet") {
              window.location.assign(eligibility.url);
            }
          }
        });
      } catch (sendError) {
        console.warn("[RFL Download Selector] Runtime sendMessage failed:", sendError);
        if (eligibility.requestType !== "magnet") {
          window.location.assign(eligibility.url);
        }
      }
    },
    true
  );

  // ============================================================================
  // YouTube In-Page Interactive Download Controller (yt-dlp)
  // ============================================================================
  if (window.location.hostname.includes("youtube.com")) {
    function injectYouTubeButton() {
      if (!isContextValid()) return;
      if (!window.location.pathname.startsWith("/watch") && !window.location.pathname.startsWith("/shorts")) {
        const existing = document.getElementById("rfl-yt-container");
        if (existing) existing.remove();
        return;
      }

      if (document.getElementById("rfl-yt-container")) return;

      const actionsBar = document.querySelector("#top-level-buttons-computed, ytd-watch-metadata #actions, #actions.ytd-watch-metadata #actions-inner");
      if (!actionsBar) return;

      const container = document.createElement("div");
      container.id = "rfl-yt-container";
      container.style.cssText = "display:inline-flex;position:relative;align-items:center;margin-left:8px;z-index:9999;";

      const btn = document.createElement("button");
      btn.id = "rfl-yt-btn";
      btn.innerHTML = `<span style="font-weight:700;margin-right:6px;">⬇</span> RFL Download`;
      btn.style.cssText = `
        background: #0067c0;
        color: #ffffff;
        border: none;
        border-radius: 18px;
        padding: 0 16px;
        height: 36px;
        font-size: 13px;
        font-family: "Segoe UI", Roboto, Arial, sans-serif;
        font-weight: 500;
        cursor: pointer;
        display: inline-flex;
        align-items: center;
        box-shadow: 0 2px 6px rgba(0,0,0,0.25);
        transition: background 0.15s ease;
      `;
      btn.addEventListener("mouseenter", () => { btn.style.background = "#1076cf"; });
      btn.addEventListener("mouseleave", () => { btn.style.background = "#0067c0"; });

      const menu = document.createElement("div");
      menu.id = "rfl-yt-menu";
      menu.style.cssText = `
        display: none;
        position: absolute;
        top: 42px;
        left: 0;
        background: #1e2530;
        border: 1px solid #2d3748;
        border-radius: 10px;
        box-shadow: 0 8px 24px rgba(0,0,0,0.65);
        padding: 6px;
        z-index: 999999;
        min-width: 220px;
        color: #fff;
        font-family: "Segoe UI", Roboto, Arial, sans-serif;
      `;

      const options = [
        { label: "Best Video (MP4)", format: "best" },
        { label: "1080p Full HD (MP4)", format: "1080" },
        { label: "720p HD (MP4)", format: "720" },
        { label: "4K / 2160p (MP4)", format: "4k" },
        { label: "Audio MP3 (320kbps)", format: "audio_mp3" },
        { label: "Audio M4A (AAC)", format: "audio_m4a" }
      ];

      for (const opt of options) {
        const item = document.createElement("button");
        item.textContent = opt.label;
        item.style.cssText = `
          width: 100%;
          text-align: left;
          background: transparent;
          border: none;
          color: #f3f4f6;
          padding: 8px 12px;
          border-radius: 6px;
          cursor: pointer;
          font-size: 13px;
          display: block;
          transition: background 0.15s;
        `;
        item.addEventListener("mouseenter", () => { item.style.background = "#2a3546"; });
        item.addEventListener("mouseleave", () => { item.style.background = "transparent"; });

        item.addEventListener("click", (e) => {
          e.stopPropagation();
          menu.style.display = "none";
          btn.innerHTML = `<span>⏳</span> Starting…`;
          btn.style.background = "#166534";

          try {
            chrome.runtime.sendMessage({
              type: "YTDLP_DOWNLOAD",
              url: window.location.href,
              format: opt.format,
              interactive: true
            }, (res) => {
              if (res && res.launched) {
                btn.innerHTML = `<span>✓</span> Opened in RFL!`;
              } else {
                btn.innerHTML = `<span>⚠️</span> ${res?.error || "yt-dlp unavailable"}`;
              }
              setTimeout(() => {
                btn.innerHTML = `<span style="font-weight:700;margin-right:6px;">⬇</span> RFL Download`;
                btn.style.background = "#0067c0";
              }, 3500);
            });
          } catch {
            btn.innerHTML = `<span style="font-weight:700;margin-right:6px;">⬇</span> RFL Download`;
            btn.style.background = "#0067c0";
          }
        });

        menu.appendChild(item);
      }

      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        menu.style.display = menu.style.display === "none" ? "block" : "none";
      });

      document.addEventListener("click", () => {
        if (menu.style.display === "block") {
          menu.style.display = "none";
        }
      });

      container.appendChild(btn);
      container.appendChild(menu);
      actionsBar.appendChild(container);
    }

    injectYouTubeButton();
    window.addEventListener("yt-navigate-finish", () => setTimeout(injectYouTubeButton, 500));
    const observer = new MutationObserver(() => injectYouTubeButton());
    observer.observe(document.body || document.documentElement, { childList: true, subtree: true });
  }
})();

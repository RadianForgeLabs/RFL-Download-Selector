# Troubleshooting Guide — RFL Download Selector

## 1. "Native Messaging host not found" or "Specified native messaging host not found"
- **Cause**: Chrome cannot find the HKCU registry entry or the Extension ID inside `com.rfl.download_selector.json` does not match the ID in `chrome://extensions`.
- **Fix**:
  1. Copy the exact 32-character Extension ID from `chrome://extensions`.
  2. Open **RFL Download Selector** desktop app → **Browser Integration**.
  3. Paste the ID under **Development** (or **Production**), click **Register / Repair Native Host**, then click **Test Connection**.

## 2. "Access to the specified native messaging host is forbidden"
- **Cause**: `allowed_origins` does not contain `chrome-extension://<your-extension-id>/`. Remember that unpacked development builds have a different ID than published Chrome Web Store builds.
- **Fix**: Select the correct active channel in **Browser Integration** and run **Register / Repair Native Host**.

## 3. Double prompts or IDM/FDM steals the download first
- **Cause**: Official **Free Download Manager** or **IDM Integration Module** extensions are still enabled in Chrome.
- **Fix**: Open **Browser Integration -> Conflict Warnings** in the RFL desktop app, click **Open chrome://extensions**, toggle off those extensions (do **not** uninstall FDM or IDM desktop programs), then click **Confirm I Disabled It** and **Re-check Conflicts**.

## 4. Torrent file or `magnet:` link refuses to open in IDM or Chrome
- **Expected Behavior**: By design, all `.torrent` and `magnet:` downloads must route exclusively to **Free Download Manager (FDM)**.
- **Fix**: Install FDM from [freedownloadmanager.org](https://www.freedownloadmanager.org/download.htm) or browse to `fdm.exe` under **Applications**, then retry.

## 5. yt-dlp downloads lack audio or fail to merge 1080p/4K MP4
- **Cause**: `FFmpeg` was not detected.
- **Fix**: Install `ffmpeg.exe` (or place it alongside `yt-dlp.exe` / in `PATH` or browse to it under **Applications -> FFmpeg**). Normal file downloads do not require FFmpeg.

## 6. Interactive Chrome extension tab errors after reloading unpacked extension
- **Cause**: Open browser tabs retain older content scripts after clicking Reload on `chrome://extensions/`.
- **Fix**: Refresh the open web page tab. `content.js` also self-unhooks cleanly if invalidated so clicks are never swallowed.

## 7. Known Interception Limitations
- Chrome extension downloads APIs cannot intercept restricted internal browser URLs (`chrome://`), `blob:` / `data:` URLs generated in-memory cleanly by certain web apps without HTTP transfer, or DRM-protected/paywalled streaming content. RFL preserves Chrome's normal behavior in those cases.

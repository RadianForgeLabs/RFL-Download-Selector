# Chrome Web Store Publishing Guide — RFL Download Selector

This guide walks through every step required to publish the **RFL Download Selector** Chrome extension to the **Chrome Web Store** and connect it seamlessly to your Windows desktop installer.

---

## Phase 1: Add Your Website & Download URLs (Before Uploading)

Once your app showcase site / GitHub Releases URL is ready, update:

1. **[extension/config.js](../extension/config.js)**:
   - Set `APP_SHOWCASE_URL` to your official product showcase page.
   - Set `APP_DOWNLOAD_URL` to your Windows installer download URL (or GitHub Releases `/latest` link).
   - Optionally set `GITHUB_RELEASES_URL`.
2. **[src/RFL.DownloadSelector.Core/Models/ProductConstants.cs](../src/RFL.DownloadSelector.Core/Models/ProductConstants.cs)**:
   - Update `RepositoryUrl`, `OfficialWebsiteUrl`, `IssueTrackerUrl`, and later `ChromeWebStoreListingUrl`.

When a user installs the Chrome extension *without* the Windows companion app, `service-worker.js`, `popup.html`, `chooser.html`, and `diagnostics.html` automatically warn the user and direct **Download Windows App** to the URL configured in `extension/config.js`.

---

## Phase 2: Build the Uploadable Extension Package

Run the release build script from the repository root:

```powershell
.\scripts\build.ps1 -Configuration Release
Compress-Archive -Path extension\* -DestinationPath dist\RFL-Download-Selector-v1.0.0-chrome-extension.zip -Force
```

Verify that:
- `manifest.json` uses **Manifest V3** (`"manifest_version": 3`).
- `dist\RFL-Download-Selector-v1.0.0-chrome-extension.zip` contains `manifest.json` at the archive root (not nested inside an extra `extension/` folder).

---

## Phase 3: Chrome Web Store Developer Account Setup

1. Sign in to the [Chrome Web Store Developer Dashboard](https://chrome.google.com/webstore/devconsole).
2. Pay the one-time **\$5 USD** Google developer registration fee (if not already registered).
3. Complete your Developer Profile **Account** tab (contact email + physical/business details if offering a paid companion/service, though RFL Download Selector is free GPL-3.0-only).
4. Click **+ New Item** and upload `dist\RFL-Download-Selector-v1.0.0-chrome-extension.zip`.

---

## Phase 4: Store Listing Assets & Description

Prepare these assets before submitting:

- **Store Icon**: `128×128` PNG (ready at [extension/icons/icon128.png](../extension/icons/icon128.png)).
- **Screenshots**: 1–5 screenshots at `1280×800` or `640×400` PNG/JPEG showing:
  1. The RFL Chooser popup (`chooser.html`) routing a file download between FDM, IDM, Chrome, and yt-dlp.
  2. The RFL Windows Desktop App Dashboard & Browser Integration view.
  3. The YouTube interactive download integration.
- **Category**: `Productivity` (or `Workflow & Planning`).
- **Single Purpose Statement**:
  > Routes browser downloads and user-selected media/magnet links from Google Chrome to installed Windows download managers (Free Download Manager, Internet Download Manager, yt-dlp) or Chrome's built-in downloader via a local Native Messaging companion app.

---

## Phase 5: Privacy Practices & Permission Justifications

Chrome Web Store reviewers closely check every permission in `manifest.json`. Use these exact truthful justifications on the **Privacy practices** tab:

- **`downloads`**: Required to intercept initiated HTTP/HTTPS browser downloads, read `Content-Disposition` filenames in `onDeterminingFilename`, pause Chrome's default save prompt while the user chooses a download manager, and resume in Chrome when "Continue with Chrome" is chosen.
- **`nativeMessaging`**: Required to communicate locally via `com.rfl.download_selector` with the user's installed RFL Download Selector Windows host (`RFL.DownloadSelector.Host.exe`) so chosen URLs can be handed off to FDM, IDM, or yt-dlp.
- **`storage`**: Stores short-lived local download selection metadata (`chrome.storage.local`) while the chooser popup window is open; cleared automatically after handoff/dismissal.
- **`tabs`**: Used to open the extension chooser/diagnostics tabs, return fallback tabs when continuing in Chrome, and query the active tab URL when opening the toolbar media downloader.
- **`contextMenus`**: Provides optional right-click menu actions ("Download with RFL Download Selector" and "Send page URL to RFL Download Selector").
- **Host permissions (`http://*/*`, `https://*/*`)**: Allows pre-click interception of `magnet:` links (`content.js`), toolbar inspection, and adding the optional YouTube download button.

### Data Usage Disclosures
- Declare **No remote collection or sale of personal data** — all URL handoffs stay strictly local between Chrome and the user's Windows Native Messaging host (`com.rfl.download_selector`), and activity logs redact query strings and credentials locally.
- Host a public **Privacy Policy** markdown/web page on your GitHub repository or showcase website and paste its URL into the Privacy Policy field.

---

## Phase 6: Submit, Get Production ID, and Connect to the Windows Installer

1. Click **Submit for review** (standard reviews usually take 1–5 business days; keep `"You need the Windows app"` clear in the store description and reviewer notes!).
2. In **Reviewer Instructions** during submission, mention clearly:
   - The extension pairs with a local Windows companion app (`com.rfl.download_selector`) using Chrome Native Messaging. Even without the companion app installed, the popup/chooser displays a clear companion-app download notice and keeps **"Continue with Chrome"** working for normal verification.
3. Once approved, copy your **32-character Chrome Web Store Extension ID** from the dashboard URL (`.../<EXTENSION_ID>`):
   - Paste it into **Browser Integration -> Production Extension ID** inside the Windows app (or set `MyProdExtId` in [installer/RFLDownloadSelector.iss](../installer/RFLDownloadSelector.iss)).
   - Set `CHROME_WEB_STORE_URL` in [extension/config.js](../extension/config.js) and rebuild with `.\scripts\build.ps1 -Configuration Release` so future Windows installer runs automatically register Chrome to install your verified Web Store extension via `HKCU\Software\Google\Chrome\Extensions\<id>`!

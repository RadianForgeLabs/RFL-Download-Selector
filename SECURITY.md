# Security Policy

**RFL Download Selector** — RADIANFORGELABS / RFL Studios

## Threat Model & Secure Design Principles

RFL Download Selector sits between untrusted web content (browser extension messages) and local Windows process execution. Accordingly, the following security invariants are enforced:

1. **No Arbitrary Execution from Browser Messages**
   - Native Messaging payloads (`com.rfl.download_selector`) can only specify validated operation names (`health`, `detect`, `get_settings`, `check_conflicts`, `route`, `download`, `ytdlp_info`, `log_chrome_fallback`, `launch_app`) and known manager keys (`fdm`, `idm`, `ytdlp`, `chrome`).
   - Executable paths are **never** accepted from browser messages. Only validated binaries resolved from `ApplicationDetector` or user-saved `settings.json` overrides (passing Windows PE `MZ`/`PE\0\0` and binary identity validation) are executed.

2. **No Shell String Concatenation**
   - All external process launches use `ProcessStartInfo` with `UseShellExecute = false` and `ArgumentList`. URLs are never interpolated into `cmd.exe /c` or PowerShell command strings.
   - `yt-dlp` invocations explicitly include `--no-exec` and `--` before URLs so URL strings cannot be interpreted as flags or post-processing shell hooks.

3. **URL & Filename Validation**
   - `magnet:` URIs are strictly limited to verified FDM handoffs (`UrlClassifier` + `DownloadRouter`).
   - Browser-supplied URLs reject control characters (`\r`, `\n`, `< 0x20`), non-HTTP/HTTPS schemes (`file:`, `javascript:`, `data:`, `blob:` etc.), and excessive length.
   - Filenames are sanitized against invalid Windows characters, directory traversal (`..`), and reserved DOS device names.

4. **Native Messaging Origin Locking**
   - Native Messaging manifests (`com.rfl.download_selector.json`) restrict `allowed_origins` to exact 32-character Chrome extension IDs (`chrome-extension://<id>/`). Wildcard origins are never permitted.
   - Development unpacked IDs and Production Chrome Web Store IDs are maintained separately.

5. **Local Privacy & Log Redaction**
   - RFL collects zero telemetry and does not transmit URLs or download activity to RFL servers.
   - Activity history and local log files automatically redact HTTP userinfo (`user:pass@`), URL query parameters (such as presigned tokens, SAS keys, or auth secrets), and magnet tracker URLs via `SecurityValidator.RedactUrl`.

## Reporting a Vulnerability

If you discover a security issue in RFL Download Selector:
- Do not publicly disclose exploit details before a fix is available.
- Check the project's About dialog or release metadata for the active RADIANFORGELABS security contact / issue tracker channel when configured.
- Include reproduction steps, affected component (`Core`, `Host`, `App`, or `Extension`), and impact assessment.

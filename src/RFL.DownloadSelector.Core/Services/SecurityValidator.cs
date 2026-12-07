// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.RegularExpressions;

namespace RFL.DownloadSelector.Core.Services;

public static partial class SecurityValidator
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    [GeneratedRegex("^[a-p]{32}$", RegexOptions.Compiled)]
    private static partial Regex ExtensionIdRegex();

    [GeneratedRegex("^magnet:\\?xt=urn:[a-z0-9]+:[a-zA-Z0-9]+", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MagnetBasicRegex();

    public static bool IsValidExtensionId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        return ExtensionIdRegex().IsMatch(id.Trim());
    }

    public static bool TryValidateUrl(string? url, bool allowMagnet, out Uri? parsedUri, out string? error)
    {
        parsedUri = null;
        error = null;

        if (string.IsNullOrWhiteSpace(url))
        {
            error = "Download URL cannot be empty.";
            return false;
        }

        string trimmed = url.Trim();
        if (trimmed.Length > 8192)
        {
            error = "URL exceeds maximum allowed length.";
            return false;
        }

        // Reject ASCII control chars or newlines that could corrupt arguments or logs
        if (trimmed.Any(c => char.IsControl(c)))
        {
            error = "URL contains illegal control characters.";
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "URL is not a valid absolute URI.";
            return false;
        }

        if (uri.Scheme.Equals("magnet", StringComparison.OrdinalIgnoreCase))
        {
            if (!allowMagnet)
            {
                error = "Magnet URIs are not permitted for this operation.";
                return false;
            }

            if (!MagnetBasicRegex().IsMatch(trimmed))
            {
                error = "Magnet URI is missing a valid 'xt=urn:...' hash.";
                return false;
            }

            parsedUri = uri;
            return true;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Unsupported URI scheme '{uri.Scheme}'. Only HTTP, HTTPS{(allowMagnet ? ", and magnet:" : "")} are permitted.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(uri.Host))
        {
            error = "HTTP/HTTPS URL must specify a host.";
            return false;
        }

        parsedUri = uri;
        return true;
    }

    public static bool IsValidWindowsExecutableFile(string? path, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "Executable path cannot be empty.";
            return false;
        }

        string trimmed = path.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(trimmed))
        {
            error = "Executable path must be fully qualified.";
            return false;
        }

        if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            error = "Selected file must be a Windows executable (.exe).";
            return false;
        }

        if (!File.Exists(trimmed))
        {
            error = $"Executable file does not exist at '{trimmed}'.";
            return false;
        }

        try
        {
            using var fs = new FileStream(trimmed, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length < 64)
            {
                error = "File is too small to be a valid Windows executable.";
                return false;
            }

            Span<byte> dosHeader = stackalloc byte[64];
            if (fs.Read(dosHeader) < 64)
            {
                error = "Unable to read executable header.";
                return false;
            }

            // Check 'MZ' signature
            if (dosHeader[0] != 0x4D || dosHeader[1] != 0x5A)
            {
                error = "File is not a valid Windows PE executable (missing MZ header).";
                return false;
            }

            // Validate PE header offset e_lfanew at 0x3C
            int peOffset = BitConverter.ToInt32(dosHeader[0x3C..0x40]);
            if (peOffset < 64 || peOffset > fs.Length - 4)
            {
                error = "File has an invalid PE header offset.";
                return false;
            }

            fs.Seek(peOffset, SeekOrigin.Begin);
            Span<byte> peSig = stackalloc byte[4];
            if (fs.Read(peSig) < 4 || peSig[0] != 0x50 || peSig[1] != 0x45 || peSig[2] != 0x00 || peSig[3] != 0x00)
            {
                error = "File is not a valid Windows PE executable (missing PE signature).";
                return false;
            }

            return true;
        }
        catch (UnauthorizedAccessException)
        {
            error = "Access denied when inspecting the executable file.";
            return false;
        }
        catch (Exception ex)
        {
            error = $"Failed to inspect executable: {ex.Message}";
            return false;
        }
    }

    public static string SanitizeFilename(string? filename)
    {
        if (string.IsNullOrWhiteSpace(filename))
            return string.Empty;

        // Strip any directory components first to prevent path traversal
        string baseName = Path.GetFileName(filename.Replace('/', '\\'));
        if (string.IsNullOrWhiteSpace(baseName))
            return string.Empty;

        char[] invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(baseName.Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim();

        while (cleaned.Contains("..", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("..", string.Empty, StringComparison.Ordinal);
        }

        cleaned = cleaned.Trim('.', ' ');
        if (string.IsNullOrWhiteSpace(cleaned))
            return string.Empty;

        // Never propagate synthetic browser placeholder names to download managers
        if (cleaned.Equals("downloaded_file", StringComparison.OrdinalIgnoreCase) ||
            cleaned.Equals("download", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        string nameWithoutExt = Path.GetFileNameWithoutExtension(cleaned);
        if (ReservedDeviceNames.Contains(nameWithoutExt))
        {
            cleaned = "_" + cleaned;
        }

        return cleaned.Length > 200 ? cleaned[..200] : cleaned;
    }

    public static string? ValidateSafeDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return null;

        try
        {
            string trimmed = directory.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(trimmed))
                return null;

            string full = Path.GetFullPath(trimmed);
            return Directory.Exists(full) ? full : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Redacts credentials, tokens, and query parameters from URLs before writing to activity history or logs.
    /// </summary>
    public static string RedactUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        string trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return "[invalid-url]";

        if (uri.Scheme.Equals("magnet", StringComparison.OrdinalIgnoreCase))
        {
            var btihMatch = Regex.Match(trimmed, @"xt=urn:[a-z0-9]+:[a-zA-Z0-9]+", RegexOptions.IgnoreCase);
            return btihMatch.Success ? $"magnet:?{btihMatch.Value}&[REDACTED]" : "magnet:?[REDACTED]";
        }

        if (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
            uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            var builder = new UriBuilder(uri)
            {
                UserName = string.IsNullOrEmpty(uri.UserInfo) ? string.Empty : "[REDACTED]",
                Password = string.Empty,
                Fragment = string.Empty
            };

            string baseUrl = $"{builder.Scheme}://{builder.Host}";
            if (!uri.IsDefaultPort)
            {
                baseUrl += $":{uri.Port}";
            }
            baseUrl += uri.AbsolutePath;

            if (!string.IsNullOrEmpty(uri.Query))
            {
                baseUrl += "?[REDACTED]";
            }

            return baseUrl;
        }

        return $"{uri.Scheme}://[REDACTED]";
    }
}

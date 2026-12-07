// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using Microsoft.Win32;

namespace RFL.DownloadSelector.Core.Services;

public interface ISystemProbe
{
    bool FileExists(string? path);
    bool DirectoryExists(string? path);
    bool IsValidExecutable(string path, out string? validationError);
    string? GetRegistryValue(RegistryHive hive, string subKey, string valueName);
    (string? FileVersion, string? ProductVersion, string? ProductName, string? OriginalFilename) GetFileMetadata(string path);
    (bool Success, string Output) RunVersionCommand(string exePath, string argument, int timeoutMs = 4000);
    IReadOnlyList<string> GetFixedDriveRoots();
    string? GetEnvironmentVariable(string name);
}

public sealed class WindowsSystemProbe : ISystemProbe
{
    public bool FileExists(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    public bool DirectoryExists(string? path) => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path);

    public bool IsValidExecutable(string path, out string? validationError)
        => SecurityValidator.IsValidWindowsExecutableFile(path, out validationError);

    public string? GetRegistryValue(RegistryHive hive, string subKey, string valueName)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key64 = baseKey.OpenSubKey(subKey);
            var val = key64?.GetValue(valueName)?.ToString();
            if (!string.IsNullOrWhiteSpace(val))
                return val;

            using var baseKey32 = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32);
            using var key32 = baseKey32.OpenSubKey(subKey);
            return key32?.GetValue(valueName)?.ToString();
        }
        catch
        {
            return null;
        }
    }

    public (string? FileVersion, string? ProductVersion, string? ProductName, string? OriginalFilename) GetFileMetadata(string path)
    {
        try
        {
            var vi = FileVersionInfo.GetVersionInfo(path);
            return (vi.FileVersion, vi.ProductVersion, vi.ProductName, vi.OriginalFilename);
        }
        catch
        {
            return (null, null, null, null);
        }
    }

    public (bool Success, string Output) RunVersionCommand(string exePath, string argument, int timeoutMs = 4000)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(argument);

            using var proc = Process.Start(psi);
            if (proc == null) return (false, string.Empty);

            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();

            if (!proc.WaitForExit(timeoutMs))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return (false, string.Empty);
            }

            string combined = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
            return (proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(combined), combined.Trim());
        }
        catch
        {
            return (false, string.Empty);
        }
    }

    public IReadOnlyList<string> GetFixedDriveRoots()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => d.RootDirectory.FullName)
                .ToList();
        }
        catch
        {
            return [@"C:\"];
        }
    }

    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);
}

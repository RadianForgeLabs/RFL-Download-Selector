// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Integrations;

public interface IDownloadManagerAdapter
{
    string ManagerKey { get; }
    Task<NativeMessageResponse> ExecuteHandoffAsync(
        NativeMessageRequest request,
        ManagerInfo managerInfo,
        CancellationToken cancellationToken = default);
}

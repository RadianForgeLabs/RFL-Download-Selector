// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Runtime.InteropServices;

namespace RFL.DownloadSelector.Core.Integrations.Com;

[ComImport]
[Guid("4BD46AAE-C51F-4BF7-8BC0-2E86E33D1873")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ICIDMLinkTransmitter
{
    [PreserveSig]
    int SendLinkToIDM(
        [MarshalAs(UnmanagedType.BStr)] string bstrUrl,
        [MarshalAs(UnmanagedType.BStr)] string bstrReferer,
        [MarshalAs(UnmanagedType.BStr)] string bstrCookies,
        [MarshalAs(UnmanagedType.BStr)] string bstrData,
        [MarshalAs(UnmanagedType.BStr)] string bstrUser,
        [MarshalAs(UnmanagedType.BStr)] string bstrPassword,
        [MarshalAs(UnmanagedType.BStr)] string bstrLocalPath,
        [MarshalAs(UnmanagedType.BStr)] string bstrLocalFileName,
        int lFlags);
}

[ComImport]
[Guid("94D09862-1875-4FC9-B434-91CF25C840A1")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ICIDMLinkTransmitter2 : ICIDMLinkTransmitter
{
    [PreserveSig]
    new int SendLinkToIDM(
        [MarshalAs(UnmanagedType.BStr)] string bstrUrl,
        [MarshalAs(UnmanagedType.BStr)] string bstrReferer,
        [MarshalAs(UnmanagedType.BStr)] string bstrCookies,
        [MarshalAs(UnmanagedType.BStr)] string bstrData,
        [MarshalAs(UnmanagedType.BStr)] string bstrUser,
        [MarshalAs(UnmanagedType.BStr)] string bstrPassword,
        [MarshalAs(UnmanagedType.BStr)] string bstrLocalPath,
        [MarshalAs(UnmanagedType.BStr)] string bstrLocalFileName,
        int lFlags);

    [PreserveSig]
    int SendLinkToIDM2(
        [MarshalAs(UnmanagedType.BStr)] string bstrUrl,
        [MarshalAs(UnmanagedType.BStr)] string bstrReferer,
        [MarshalAs(UnmanagedType.BStr)] string bstrCookies,
        [MarshalAs(UnmanagedType.BStr)] string bstrData,
        [MarshalAs(UnmanagedType.BStr)] string bstrUser,
        [MarshalAs(UnmanagedType.BStr)] string bstrPassword,
        [MarshalAs(UnmanagedType.BStr)] string bstrLocalPath,
        [MarshalAs(UnmanagedType.BStr)] string bstrLocalFileName,
        int lFlags,
        [MarshalAs(UnmanagedType.Struct)] object? reserved1,
        [MarshalAs(UnmanagedType.Struct)] object? reserved2);
}

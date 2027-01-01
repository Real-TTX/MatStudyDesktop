using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MatStudyDesktop.Core.Platform;

/// <summary>Whether the screen is locked. Where the system does not say it, it counts as open.</summary>
internal static partial class Session
{
    public static bool IsLocked => OperatingSystem.IsWindows() ? IsLockedOnWindows() : OperatingSystem.IsMacOS() ? IsLockedOnMac() : OperatingSystem.IsLinux() && IsLockedOnLinux();

    /// <summary>Locked, or somebody else is at this computer. WTSINFOEXW: the level, then from byte 8 on the session, its state (0 = active) and its flags (0 = locked).</summary>
    [SupportedOSPlatform("windows")]
    private static bool IsLockedOnWindows()
    {
        if (!WTSQuerySessionInformation(0, -1 /* this one */, 25 /* WTSSessionInfoEx */, out var info, out _)) return false;
        try { return Marshal.ReadInt32(info, 12) != 0 || Marshal.ReadInt32(info, 16) == 0; }
        finally { WTSFreeMemory(info); }
    }

    /// <summary>The key is there only while the screen is locked.</summary>
    [SupportedOSPlatform("macos")]
    private static bool IsLockedOnMac()
    {
        var session = CGSessionCopyCurrentDictionary();
        if (session == 0) return false;
        var key = CFStringCreateWithCString(0, "CGSSessionScreenIsLocked", 0x08000100 /* UTF-8 */);
        try { return CFDictionaryContainsKey(session, key) != 0; }
        finally
        {
            CFRelease(key);
            CFRelease(session);
        }
    }

    /// <summary>GNOME and KDE tell logind; a desktop that does not is always open here.</summary>
    [SupportedOSPlatform("linux")]
    private static bool IsLockedOnLinux()
    {
        try
        {
            using var asked = Process.Start(new ProcessStartInfo("busctl")
            {
                ArgumentList = { "get-property", "org.freedesktop.login1", "/org/freedesktop/login1/session/auto", "org.freedesktop.login1.Session", "LockedHint" }, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
            })!;
            return asked.WaitForExit(TimeSpan.FromSeconds(2)) && asked.StandardOutput.ReadToEnd().Trim() == "b true";
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformation(nint server, int session, int kind, out nint info, out int size);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(nint info);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGSessionCopyCurrentDictionary();

    [LibraryImport(CoreFoundation, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(CoreFoundation)]
    private static partial byte CFDictionaryContainsKey(nint dictionary, nint key);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint item);
}

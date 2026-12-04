namespace Mux.Agent
{
    using System;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Checks whether the tray icon can start: on macOS, whether CoreVideo can create a display link for the active
    /// displays (Avalonia's render timer needs one; it fails with -6661 while the screen is locked or asleep). Linux
    /// needs a DISPLAY or WAYLAND_DISPLAY; Windows is assumed usable. Never throws.
    /// </summary>
    internal static class DisplayProbe
    {
        private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";

        /// <summary>True when the check is precise (macOS); elsewhere it only tells whether a display can exist.</summary>
        internal static bool IsPrecise => OperatingSystem.IsMacOS();

        /// <summary>Whether a display is usable now.</summary>
        /// <returns>True when the tray icon should be able to start.</returns>
        internal static bool IsUsable()
        {
            try
            {
                if (OperatingSystem.IsMacOS())
                {
                    int result = CVDisplayLinkCreateWithActiveCGDisplays(out IntPtr link);
                    if (link != IntPtr.Zero) CVDisplayLinkRelease(link);
                    return result == 0;
                }

                if (OperatingSystem.IsLinux())
                {
                    return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
                        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        [DllImport(CoreVideo)]
        private static extern int CVDisplayLinkCreateWithActiveCGDisplays(out IntPtr displayLinkOut);

        [DllImport(CoreVideo)]
        private static extern void CVDisplayLinkRelease(IntPtr displayLink);
    }
}

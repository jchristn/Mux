namespace Mux.Core.Utility
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics;

    /// <summary>
    /// Opens a URL in the operating system's default browser.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class SystemBrowser
    {
        #region Public-Methods

        /// <summary>
        /// Open a URL in the default browser. Best-effort: returns false instead of throwing when no browser handler is
        /// available.
        /// </summary>
        /// <param name="url">The URL; null or blank returns false.</param>
        /// <returns>True when the browser was launched.</returns>
        public static bool Open(string? url)
        {
            if (String.IsNullOrWhiteSpace(url)) return false;
            try
            {
                ProcessStartInfo start;
                if (OperatingSystem.IsWindows()) start = new ProcessStartInfo { FileName = url, UseShellExecute = true };
                else
                {
                    start = new ProcessStartInfo { FileName = OperatingSystem.IsMacOS() ? "open" : "xdg-open", UseShellExecute = false };
                    start.ArgumentList.Add(url);
                }

                using Process? process = Process.Start(start);
                return process != null || OperatingSystem.IsWindows();
            }
            catch (Exception e) when (e is Win32Exception || e is InvalidOperationException || e is PlatformNotSupportedException)
            {
                return false;
            }
        }

        #endregion
    }
}

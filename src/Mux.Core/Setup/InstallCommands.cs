namespace Mux.Core.Setup
{
    /// <summary>
    /// The update command and the stable name for each install method.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class InstallCommands
    {
        #region Public-Methods

        /// <summary>
        /// The command that updates an install mux does not replace itself, or null when the update is a download.
        /// </summary>
        /// <param name="method">The install method.</param>
        /// <returns>The command, or null.</returns>
        public static string? For(InstallMethodEnum method)
        {
            switch (method)
            {
                case InstallMethodEnum.InstallScript: return "mux update";
                case InstallMethodEnum.Homebrew: return "brew upgrade mux";
                case InstallMethodEnum.HomebrewCask: return "brew upgrade --cask mux";
                case InstallMethodEnum.Apt: return "sudo apt update && sudo apt install --only-upgrade mux";
                case InstallMethodEnum.Dnf: return "sudo dnf upgrade mux";
                case InstallMethodEnum.Scoop: return "scoop update mux";
                case InstallMethodEnum.Chocolatey: return "choco upgrade mux";
                case InstallMethodEnum.WindowsInstaller: return "winget upgrade jchristn.mux";
                case InstallMethodEnum.DotnetTool: return "dotnet tool update -g Mux.Cli";
                default: return null;
            }
        }

        /// <summary>
        /// The stable lower-case name of an install method, for example <c>install-script</c> or <c>homebrew</c>.
        /// </summary>
        /// <param name="method">The install method.</param>
        /// <returns>The name. Never null.</returns>
        public static string Name(InstallMethodEnum method)
        {
            switch (method)
            {
                case InstallMethodEnum.InstallScript: return "install-script";
                case InstallMethodEnum.Homebrew: return "homebrew";
                case InstallMethodEnum.HomebrewCask: return "homebrew-cask";
                case InstallMethodEnum.Apt: return "apt";
                case InstallMethodEnum.Dnf: return "dnf";
                case InstallMethodEnum.Scoop: return "scoop";
                case InstallMethodEnum.Chocolatey: return "chocolatey";
                case InstallMethodEnum.WindowsInstaller: return "windows-installer";
                case InstallMethodEnum.MacApp: return "mac-app";
                case InstallMethodEnum.AppImage: return "appimage";
                case InstallMethodEnum.DotnetTool: return "dotnet-tool";
                case InstallMethodEnum.Development: return "development";
                default: return "unknown";
            }
        }

        #endregion
    }
}

namespace Mux.Core.Setup
{
    /// <summary>
    /// How the running mux was installed. Only <see cref="InstallScript"/> installs replace themselves; for the
    /// others <c>mux update</c> prints the command or download that updates them.
    /// </summary>
    public enum InstallMethodEnum
    {
        /// <summary>Not recognized, for example an unpacked archive. mux points at the releases page.</summary>
        Unknown,

        /// <summary>The one-line installer (<c>install.sh</c> or <c>install.ps1</c>). Self-updates.</summary>
        InstallScript,

        /// <summary>Homebrew formula (<c>brew upgrade mux</c>).</summary>
        Homebrew,

        /// <summary>Homebrew cask, the desktop app (<c>brew upgrade --cask mux</c>).</summary>
        HomebrewCask,

        /// <summary>A Debian or Ubuntu package (<c>apt</c>).</summary>
        Apt,

        /// <summary>A Fedora or RHEL package (<c>dnf</c>).</summary>
        Dnf,

        /// <summary>Scoop on Windows (<c>scoop update mux</c>).</summary>
        Scoop,

        /// <summary>Chocolatey on Windows (<c>choco upgrade mux</c>).</summary>
        Chocolatey,

        /// <summary>The Windows installer, or winget, which runs it (<c>winget upgrade jchristn.mux</c>).</summary>
        WindowsInstaller,

        /// <summary>The macOS app from the .pkg or .dmg.</summary>
        MacApp,

        /// <summary>A Linux AppImage.</summary>
        AppImage,

        /// <summary>The .NET global tool (<c>dotnet tool update -g Mux.Cli</c>).</summary>
        DotnetTool,

        /// <summary>Run from a source build with <c>dotnet</c>.</summary>
        Development
    }
}

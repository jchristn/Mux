namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Health</c> operations.
    /// </summary>
    internal static class HealthSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["HealthResponse"] = Obj(new Dictionary<string, M>
            {
                ["status"] = Pstr("Fixed status literal (`healthy`)."),
                ["product"] = Pstr("Product name (`mux`)."),
                ["version"] = Pstr("Product version."),
                ["apiVersion"] = Pint("API version clients negotiate against: 3 for the `/v3.0` paths."),
                ["features"] = Parr(Pstr("Feature name."), "Optional capabilities, for example `ws-tickets`, `config-records`, `endpoint-revisions`, `endpoint-export`."),
                ["pid"] = Pint("Process id hosting the server."),
                ["startedUtc"] = Pstr("UTC start time.", "date-time"),
                ["uptime"] = Pstr("Uptime, formatted d.hh:mm:ss."),
                ["timestampUtc"] = Pstr("UTC time this response was produced.", "date-time")
            }, new Dictionary<string, object?>
            {
                ["status"] = "healthy", ["product"] = "mux", ["version"] = "0.11.0", ["apiVersion"] = 3, ["features"] = new[] { "ws-tickets", "config-records" },
                ["pid"] = 41288, ["uptime"] = "0.00:12:03"
            });

            s["UpdateCheckResult"] = Obj(new Dictionary<string, M>
            {
                ["currentVersion"] = Pstr("The running mux version."),
                ["latestVersion"] = PstrNullable("The newest release found, or null before the first successful check."),
                ["updateAvailable"] = Pbool("True when latestVersion is newer than currentVersion."),
                ["checkedUtc"] = PstrNullable("When the release feed last answered (UTC), or null."),
                ["releaseUrl"] = PstrNullable("The release page for latestVersion, or null."),
                ["error"] = PstrNullable("Why the last check failed (offline, timeout, feed error), or null."),
                ["installMethod"] = Pstr("How this copy was installed: install-script, homebrew, homebrew-cask, apt, dnf, scoop, chocolatey, windows-installer, mac-app, appimage, dotnet-tool, development, or unknown."),
                ["canSelfUpdate"] = Pbool("True when `mux update` installs updates itself (one-line installs only)."),
                ["updateCommand"] = PstrNullable("The command that updates this copy (for example `brew upgrade mux`), or null when it is a download.")
            }, new Dictionary<string, object?>
            {
                ["currentVersion"] = "3.1.0", ["latestVersion"] = "3.1.1", ["updateAvailable"] = true, ["checkedUtc"] = "2026-12-22T09:00:00Z",
                ["releaseUrl"] = "https://github.com/jchristn/Mux/releases/tag/v3.1.1", ["error"] = null, ["installMethod"] = "install-script",
                ["canSelfUpdate"] = true, ["updateCommand"] = "mux update"
            });
        }
    }
}

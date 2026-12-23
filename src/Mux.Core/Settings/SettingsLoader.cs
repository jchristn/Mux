namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Core.Endpoints;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Subagents;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Loads and resolves mux configuration from disk and environment. A thin static facade: each call resolves the
    /// active configuration directory (<see cref="ConfigDirectory"/>) and delegates to the store for that file
    /// (<see cref="EndpointStore"/>, <see cref="SettingsStore"/>, <see cref="PromptStore"/>, <see cref="McpServerStore"/>,
    /// <see cref="PluginConfigStore"/>, <see cref="KeybindingStore"/>, <see cref="SubagentStore"/>,
    /// <see cref="PricingStore"/>, <see cref="SkillIndexStore"/>). Use the stores directly for the async variants.
    /// <para>Thread safety: safe to call concurrently; see the stores for what a write guarantees.</para>
    /// </summary>
    public class SettingsLoader
    {
        #region Public-Members

        /// <summary>The name of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointName = ConfigSeeder.SeedEndpointName;

        /// <summary>The model of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointModel = ConfigSeeder.SeedEndpointModel;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Returns the mux configuration directory path: an override for the current async flow, else the
        /// <c>MUX_CONFIG_DIR</c> environment variable, else <c>~/.mux/</c>.
        /// </summary>
        /// <returns>The absolute path to the configuration directory.</returns>
        public static string GetConfigDirectory()
        {
            return ConfigDirectory.Resolve();
        }

        /// <summary>
        /// Temporarily overrides the active config directory for the current async flow.
        /// </summary>
        /// <param name="configDirectory">The directory to use, or null to clear the override.</param>
        /// <returns>An <see cref="IDisposable"/> that restores the previous override on disposal.</returns>
        public static IDisposable PushConfigDirectoryOverride(string? configDirectory)
        {
            return ConfigDirectory.PushOverride(configDirectory);
        }

        /// <summary>
        /// Creates the default endpoint seeded into a fresh configuration on first run (see <see cref="ConfigSeeder.CreateSeedEndpoint"/>).
        /// </summary>
        /// <returns>The seed endpoint.</returns>
        public static EndpointConfig CreateSeedEndpoint()
        {
            return ConfigSeeder.CreateSeedEndpoint();
        }

        /// <summary>
        /// Determines whether an endpoint is the unmodified first-run seed (see <see cref="ConfigSeeder.IsSeedEndpoint"/>).
        /// </summary>
        /// <param name="endpoint">The endpoint to test.</param>
        /// <returns>True when the endpoint matches the untouched seed.</returns>
        public static bool IsSeedEndpoint(EndpointConfig? endpoint)
        {
            return ConfigSeeder.IsSeedEndpoint(endpoint);
        }

        /// <summary>
        /// Ensures the mux configuration directory exists, creating it and seeding default configuration files if necessary.
        /// </summary>
        public static void EnsureConfigDirectory()
        {
            new ConfigSeeder(GetConfigDirectory()).EnsureSeeded();
        }

        /// <summary>
        /// Returns the default skills directory (<c>~/.mux/skills</c>) under the active config directory.
        /// </summary>
        /// <returns>The absolute path of the skills directory.</returns>
        public static string GetSkillsDirectory()
        {
            return Path.Combine(GetConfigDirectory(), "skills");
        }

        /// <summary>
        /// Resolves the skills directory to use: the explicit <see cref="MuxSettings.SkillsDirectory"/> override
        /// when set, otherwise the default under the active config directory. Both the interactive host and the
        /// <c>mux skill</c> CLI verb resolve the directory through this method so they always agree.
        /// </summary>
        /// <param name="settings">The loaded settings; may be null, in which case the default is returned.</param>
        /// <returns>The absolute path of the skills directory to use.</returns>
        public static string ResolveSkillsDirectory(MuxSettings? settings)
        {
            if (settings != null && !string.IsNullOrWhiteSpace(settings.SkillsDirectory))
            {
                return settings.SkillsDirectory;
            }

            return GetSkillsDirectory();
        }

        /// <summary>
        /// Returns the path of the per-project skill trust decisions (<c>~/.mux/trusted-projects.json</c>)
        /// under the active config directory.
        /// </summary>
        /// <returns>The absolute path of the trust file.</returns>
        public static string GetTrustedProjectsPath()
        {
            return Path.Combine(GetConfigDirectory(), "trusted-projects.json");
        }

        /// <summary>
        /// Loads the skills index (<c>~/.mux/skills.json</c>), which holds per-skill enablement and pinning.
        /// </summary>
        /// <returns>The index entries, or an empty list when the file does not exist or cannot be read.</returns>
        public static List<SkillIndexEntry> LoadSkillIndex()
        {
            return new SkillIndexStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves the skills index to <c>~/.mux/skills.json</c>.
        /// </summary>
        /// <param name="entries">The index entries to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is null.</exception>
        public static void SaveSkillIndex(List<SkillIndexEntry> entries)
        {
            new SkillIndexStore(GetConfigDirectory()).Save(entries);
        }

        /// <summary>
        /// Loads the list of endpoint configurations from <c>~/.mux/endpoints.json</c>, as stored.
        /// </summary>
        /// <returns>A list of <see cref="EndpointConfig"/> instances, or an empty list if the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        public static List<EndpointConfig> LoadEndpoints()
        {
            return new EndpointStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves endpoint configurations to <c>~/.mux/endpoints.json</c>, normalized (see <see cref="EndpointStore.Save"/>).
        /// </summary>
        /// <param name="endpoints">The endpoint configurations to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoints"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        public static void SaveEndpoints(List<EndpointConfig> endpoints)
        {
            new EndpointStore(GetConfigDirectory()).Save(endpoints);
        }

        /// <summary>
        /// Loads the prompt profiles from <c>~/.mux/prompts.json</c>.
        /// </summary>
        /// <returns>The prompt profiles, or an empty list when the file does not exist.</returns>
        public static List<PromptProfile> LoadPrompts()
        {
            return new PromptStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves prompt profiles to <c>~/.mux/prompts.json</c>. Exactly one profile is normalized to active
        /// (the first, if none or several are marked). The operational override map is preserved verbatim.
        /// </summary>
        /// <param name="prompts">The prompt profiles to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="prompts"/> is null.</exception>
        public static void SavePrompts(List<PromptProfile> prompts)
        {
            new PromptStore(GetConfigDirectory()).Save(prompts);
        }

        /// <summary>
        /// Loads the operational-prompt overrides (catalog key to override text) from <c>~/.mux/prompts.json</c>.
        /// </summary>
        /// <returns>The override map (a case-sensitive ordinal dictionary); empty when none are stored.</returns>
        public static Dictionary<string, string> LoadOperationalPrompts()
        {
            return new PromptStore(GetConfigDirectory()).LoadOperational();
        }

        /// <summary>
        /// Saves the operational-prompt overrides to <c>~/.mux/prompts.json</c>, preserving the prompt profiles.
        /// An empty map clears the <c>operational</c> section.
        /// </summary>
        /// <param name="operational">The override map (catalog key to override text).</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="operational"/> is null.</exception>
        public static void SaveOperationalPrompts(Dictionary<string, string> operational)
        {
            new PromptStore(GetConfigDirectory()).SaveOperational(operational);
        }

        /// <summary>
        /// Returns the active prompt profile from <c>~/.mux/prompts.json</c>, or an all-empty default
        /// profile (which inherits every built-in prompt) when none is configured.
        /// </summary>
        /// <returns>The active <see cref="PromptProfile"/>.</returns>
        public static PromptProfile GetActivePromptProfile()
        {
            return new PromptStore(GetConfigDirectory()).GetActiveProfile();
        }

        /// <summary>
        /// Loads the global mux settings from <c>~/.mux/settings.json</c>.
        /// </summary>
        /// <returns>A <see cref="MuxSettings"/> instance, or a default instance if the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        public static MuxSettings LoadSettings()
        {
            return new SettingsStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves the global mux settings to <c>~/.mux/settings.json</c>.
        /// </summary>
        /// <param name="settings">The mux settings to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is null.</exception>
        public static void SaveSettings(MuxSettings settings)
        {
            new SettingsStore(GetConfigDirectory()).Save(settings);
        }

        /// <summary>
        /// Change the Mux Cloud block on disk, including the credential and connect switch that
        /// <see cref="SaveSettings"/> preserves. Reads the file as persisted (without environment overrides), applies
        /// the change, and writes it back.
        /// </summary>
        /// <param name="change">The change to apply.</param>
        /// <returns>The saved cloud settings.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="change"/> is null.</exception>
        public static CloudSettings UpdateCloud(Action<CloudSettings> change)
        {
            return new SettingsStore(GetConfigDirectory()).UpdateCloud(change);
        }

        /// <summary>
        /// Loads the list of MCP server configurations from <c>~/.mux/mcp-servers.json</c>.
        /// </summary>
        /// <returns>A list of <see cref="McpServerConfig"/> instances, or an empty list if the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        public static List<McpServerConfig> LoadMcpServers()
        {
            return new McpServerStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Parses MCP server configurations from a JSON document using the same <c>{ "servers": [ ... ] }</c>
        /// shape as <c>mcp-servers.json</c>. Used to load servers supplied inline or by path on the command
        /// line (for example <c>--mcp-config</c>).
        /// </summary>
        /// <param name="json">The JSON document text. Must not be null.</param>
        /// <returns>The parsed servers, or an empty list when the document declares none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is null.</exception>
        /// <exception cref="System.Text.Json.JsonException">Thrown when the document is not valid JSON.</exception>
        public static List<McpServerConfig> ParseMcpServers(string json)
        {
            return McpServerStore.Parse(json);
        }

        /// <summary>
        /// Saves MCP server configurations to <c>~/.mux/mcp-servers.json</c>.
        /// </summary>
        /// <param name="servers">The MCP server configurations to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="servers"/> is null.</exception>
        public static void SaveMcpServers(List<McpServerConfig> servers)
        {
            new McpServerStore(GetConfigDirectory()).Save(servers);
        }

        /// <summary>
        /// Loads the plugin configuration (event hooks and custom commands) from <c>~/.mux/hooks.json</c>.
        /// </summary>
        /// <returns>The plugin configuration, or an empty configuration when the file is absent or unreadable.</returns>
        public static PluginConfig LoadPluginConfig()
        {
            return new PluginConfigStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves the plugin configuration to <c>~/.mux/hooks.json</c>.
        /// </summary>
        /// <param name="config">The plugin configuration to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="config"/> is null.</exception>
        public static void SavePluginConfig(PluginConfig config)
        {
            new PluginConfigStore(GetConfigDirectory()).Save(config);
        }

        /// <summary>
        /// Loads user keybinding overrides from <c>~/.mux/keybindings.json</c>. The file maps a command id
        /// to a chord string (TUIKit syntax, for example <c>"ctrl+k"</c>); a null or empty value unbinds the
        /// command's default chord. Unknown ids are returned as-is and ignored by the catalog when applied.
        /// </summary>
        /// <returns>The command-id-to-chord overrides, or an empty map when the file is absent or unreadable.</returns>
        public static Dictionary<string, string?> LoadKeybindings()
        {
            return new KeybindingStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves user keybinding overrides to <c>~/.mux/keybindings.json</c>.
        /// </summary>
        /// <param name="bindings">The command-id-to-chord overrides to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="bindings"/> is null.</exception>
        public static void SaveKeybindings(Dictionary<string, string?> bindings)
        {
            new KeybindingStore(GetConfigDirectory()).Save(bindings);
        }

        /// <summary>
        /// Loads the subagent definitions from <c>~/.mux/subagents.json</c>.
        /// </summary>
        /// <returns>The subagent definitions, or an empty list when the file does not exist or cannot be read.</returns>
        public static List<SubagentDefinition> LoadSubagents()
        {
            return new SubagentStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves subagent definitions to <c>~/.mux/subagents.json</c>.
        /// </summary>
        /// <param name="subagents">The subagent definitions to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="subagents"/> is null.</exception>
        public static void SaveSubagents(List<SubagentDefinition> subagents)
        {
            new SubagentStore(GetConfigDirectory()).Save(subagents);
        }

        /// <summary>
        /// Loads the effective model pricing table: <c>~/.mux/pricing.json</c> when the pricing source is <c>file</c> (the
        /// default), otherwise the source's cached prices with the user's <c>pricing.json</c> overrides applied (see
        /// <see cref="Mux.Core.Pricing.EffectivePricingService"/>). Reads only local files and never waits on the network; a
        /// stale provider snapshot is refreshed in the background. When <c>pricing.json</c> is missing or unreadable the
        /// curated defaults apply, so cost is always computable.
        /// </summary>
        /// <returns>The effective <see cref="PricingTable"/>. Never null.</returns>
        public static PricingTable LoadPricing()
        {
            return LoadPricing(null);
        }

        /// <summary>
        /// Loads the effective model pricing table for an endpoint's adapter, so a model several upstream providers price is
        /// priced at the rates of the API the endpoint calls (see <see cref="LoadPricing()"/>).
        /// </summary>
        /// <param name="adapter">The endpoint's adapter, or null for the preference order.</param>
        /// <returns>The effective <see cref="PricingTable"/>. Never null.</returns>
        public static PricingTable LoadPricing(Mux.Core.Enums.AdapterTypeEnum? adapter)
        {
            string directory = GetConfigDirectory();
            PricingSettings settings = Mux.Core.Pricing.EffectivePricingService.LoadSettings(directory);
            Mux.Core.Pricing.PricingRefreshService.TriggerIfStale(directory, settings);
            return Mux.Core.Pricing.EffectivePricingService.Build(directory, settings, Mux.Core.Pricing.PricingAdapterMap.UpstreamFor(adapter)).Table;
        }

        /// <summary>
        /// Loads <c>~/.mux/pricing.json</c> itself, whatever the pricing source: the entries the user edits. When the file is
        /// missing or unreadable, returns the curated defaults.
        /// </summary>
        /// <returns>The <c>pricing.json</c> table. Never null.</returns>
        public static PricingTable LoadPricingFile()
        {
            return new PricingStore(GetConfigDirectory()).Load();
        }

        /// <summary>
        /// Saves the model pricing table to <c>~/.mux/pricing.json</c>.
        /// </summary>
        /// <param name="table">The pricing table to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="table"/> is null.</exception>
        public static void SavePricing(PricingTable table)
        {
            new PricingStore(GetConfigDirectory()).Save(table);
        }

        /// <summary>
        /// Resolves the system prompt to use, checking sources in priority order:
        /// CLI flag override, the active prompt profile, settings file path, <c>~/.mux/system-prompt.md</c>, then
        /// the built-in default.
        /// </summary>
        /// <param name="cliOverridePath">An optional file path provided via CLI flag.</param>
        /// <param name="settings">The current mux settings.</param>
        /// <returns>The resolved system prompt string.</returns>
        public static string LoadSystemPrompt(string? cliOverridePath, MuxSettings settings)
        {
            return new PromptStore(GetConfigDirectory()).LoadSystemPrompt(cliOverridePath, settings);
        }

        /// <summary>
        /// Resolves the effective endpoint configuration by merging the named or default endpoint
        /// with any CLI overrides (see <see cref="EndpointResolver.Resolve"/>).
        /// </summary>
        /// <param name="endpoints">The loaded list of endpoint configurations.</param>
        /// <param name="endpointName">An optional endpoint name to select.</param>
        /// <param name="cliModel">An optional model name override from the CLI.</param>
        /// <param name="cliBaseUrl">An optional base URL override from the CLI.</param>
        /// <param name="cliAdapterType">An optional adapter type override from the CLI.</param>
        /// <param name="cliTemperature">An optional temperature override from the CLI.</param>
        /// <param name="cliMaxTokens">An optional max tokens override from the CLI.</param>
        /// <returns>The fully resolved <see cref="EndpointConfig"/>.</returns>
        /// <exception cref="InvalidOperationException">No endpoint has the requested name.</exception>
        public static EndpointConfig ResolveEndpoint(
            List<EndpointConfig> endpoints,
            string? endpointName,
            string? cliModel,
            string? cliBaseUrl,
            string? cliAdapterType,
            double? cliTemperature,
            int? cliMaxTokens)
        {
            return EndpointResolver.Resolve(endpoints, endpointName, cliModel, cliBaseUrl, cliAdapterType, cliTemperature, cliMaxTokens);
        }

        /// <summary>
        /// Expands environment variable references in the form <c>${VAR_NAME}</c> (also <c>%VAR%</c>,
        /// <c>$env:VAR</c>, and <c>$VAR</c>) within the given string.
        /// </summary>
        /// <param name="value">The input string potentially containing environment references.</param>
        /// <returns>The string with all recognized environment variable references replaced.</returns>
        public static string ExpandEnvironmentVariables(string value)
        {
            return EnvironmentReferenceExpander.Expand(value);
        }

        /// <summary>
        /// Lists the environment variables referenced by <c>${VAR}</c>, <c>%VAR%</c>, or <c>$env:VAR</c> in a
        /// value that are not set (see <see cref="EnvironmentReferenceExpander.FindUnresolved"/>).
        /// </summary>
        /// <param name="value">The value as written in configuration (before or after expansion).</param>
        /// <returns>The distinct unset variable names in order of appearance; empty when none.</returns>
        public static List<string> FindUnresolvedEnvironmentReferences(string? value)
        {
            return EnvironmentReferenceExpander.FindUnresolved(value);
        }

        /// <summary>
        /// Checks that every endpoint value sent to the provider (the API key, header values, API version,
        /// project, and region) resolves fully, so an unset variable is reported by name instead of being
        /// sent as a literal <c>${VAR}</c> credential.
        /// </summary>
        /// <param name="endpoint">The endpoint to check.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is null.</exception>
        /// <exception cref="UnresolvedEnvironmentReferenceException">Thrown for the first value that references an unset variable.</exception>
        public static void ValidateEnvironmentReferences(EndpointConfig endpoint)
        {
            EnvironmentReferenceExpander.Validate(endpoint);
        }

        /// <summary>
        /// Normalizes a user-provided environment variable reference into the canonical <c>${VAR_NAME}</c> form.
        /// Accepts bare names as well as <c>${VAR}</c>, <c>%VAR%</c>, <c>$VAR</c>, and <c>$env:VAR</c>.
        /// </summary>
        /// <param name="value">The user-provided environment variable reference.</param>
        /// <param name="normalizedReference">The normalized canonical reference when parsing succeeds.</param>
        /// <returns>True when the input could be interpreted as an environment variable reference.</returns>
        public static bool TryNormalizeEnvironmentVariableReference(string value, out string normalizedReference)
        {
            return EnvironmentReferenceExpander.TryNormalizeReference(value, out normalizedReference);
        }

        /// <summary>
        /// Attempts to extract an environment variable name from a stored explicit reference.
        /// Supports <c>${VAR}</c>, <c>%VAR%</c>, and <c>$env:VAR</c>.
        /// </summary>
        /// <param name="value">The stored value to inspect.</param>
        /// <param name="variableName">The extracted variable name when parsing succeeds.</param>
        /// <returns>True when an explicit environment reference was found.</returns>
        public static bool TryGetEnvironmentVariableName(string value, out string variableName)
        {
            return EnvironmentReferenceExpander.TryGetVariableName(value, out variableName);
        }

        #endregion
    }
}

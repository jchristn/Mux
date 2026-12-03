namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Text.RegularExpressions;
    using System.Threading;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Subagents;

    /// <summary>
    /// Loads and resolves mux configuration from disk and environment.
    /// </summary>
    public class SettingsLoader
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly JsonSerializerOptions _JsonWriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private static readonly AsyncLocal<string?> _ConfigDirectoryOverride = new AsyncLocal<string?>();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Returns the mux configuration directory path.
        /// Uses the <c>MUX_CONFIG_DIR</c> environment variable if set, otherwise defaults to <c>~/.mux/</c>.
        /// </summary>
        /// <returns>The absolute path to the configuration directory.</returns>
        public static string GetConfigDirectory()
        {
            if (!string.IsNullOrWhiteSpace(_ConfigDirectoryOverride.Value))
            {
                return _ConfigDirectoryOverride.Value!;
            }

            string? envDir = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
            if (!string.IsNullOrWhiteSpace(envDir))
            {
                return NormalizeConfigDirectory(envDir)!;
            }

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.GetFullPath(Path.Combine(home, ".mux"));
        }

        /// <summary>
        /// Temporarily overrides the active config directory for the current async flow.
        /// </summary>
        /// <param name="configDirectory">The directory to use, or null to clear the override.</param>
        /// <returns>An <see cref="IDisposable"/> that restores the previous override on disposal.</returns>
        public static IDisposable PushConfigDirectoryOverride(string? configDirectory)
        {
            string? previous = _ConfigDirectoryOverride.Value;
            _ConfigDirectoryOverride.Value = NormalizeConfigDirectory(configDirectory);
            return new ConfigDirectoryOverrideScope(previous);
        }

        /// <summary>The name of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointName = "ollama-local";

        /// <summary>The model of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointModel = "qwen2.5-coder:7b";

        private const string SeedEndpointBaseUrl = "http://localhost:11434";

        /// <summary>
        /// Creates the default endpoint seeded into a fresh configuration on first run — a local Ollama
        /// endpoint pointed at <c>qwen2.5-coder:7b</c>. Single-sourced so the first-run wizard can recognize
        /// (and disregard) the untouched seed via <see cref="IsSeedEndpoint"/>.
        /// </summary>
        /// <returns>The seed endpoint.</returns>
        public static EndpointConfig CreateSeedEndpoint()
        {
            return new EndpointConfig
            {
                Name = SeedEndpointName,
                AdapterType = AdapterTypeEnum.Ollama,
                BaseUrl = SeedEndpointBaseUrl,
                Model = SeedEndpointModel,
                IsDefault = true,
                MaxTokens = 8192,
                Temperature = 0.1,
                ContextWindow = 32768,
                TimeoutMs = 120000,
                Headers = new Dictionary<string, string>(),
                AutoApproveTools = false,
                MaxAgentIterations = null,
                Quirks = null
            };
        }

        /// <summary>
        /// Determines whether an endpoint is the unmodified first-run seed. A fresh install always has the
        /// seed, so it must not be treated as user-provided configuration when deciding whether to offer the
        /// setup wizard. Any edit to its name, adapter, model, or base URL makes it a real endpoint.
        /// </summary>
        /// <param name="endpoint">The endpoint to test.</param>
        /// <returns>True when the endpoint matches the untouched seed.</returns>
        public static bool IsSeedEndpoint(EndpointConfig? endpoint)
        {
            return endpoint != null
                && string.Equals(endpoint.Name, SeedEndpointName, StringComparison.Ordinal)
                && endpoint.AdapterType == AdapterTypeEnum.Ollama
                && string.Equals(endpoint.Model, SeedEndpointModel, StringComparison.Ordinal)
                && string.Equals((endpoint.BaseUrl ?? string.Empty).TrimEnd('/'), SeedEndpointBaseUrl, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Ensures the mux configuration directory exists, creating it and seeding
        /// default configuration files if necessary.
        /// </summary>
        public static void EnsureConfigDirectory()
        {
            string configDir = GetConfigDirectory();
            if (!Directory.Exists(configDir))
            {
                Directory.CreateDirectory(configDir);
            }

            string endpointsPath = Path.Combine(configDir, "endpoints.json");
            if (!File.Exists(endpointsPath))
            {
                EndpointsFile root = new EndpointsFile
                {
                    Endpoints = new List<EndpointConfig> { CreateSeedEndpoint() }
                };

                string defaultEndpoints = JsonSerializer.Serialize(root, _JsonWriteOptions);
                WriteAllTextAtomic(endpointsPath, defaultEndpoints);
            }

            string settingsPath = Path.Combine(configDir, "settings.json");
            if (!File.Exists(settingsPath))
            {
                MuxSettings defaultSettings = NormalizeSettingsForPersistence(new MuxSettings());
                string defaultSettingsJson = JsonSerializer.Serialize(defaultSettings, _JsonWriteOptions);
                WriteAllTextAtomic(settingsPath, defaultSettingsJson);
            }

            string hooksPath = Path.Combine(configDir, "hooks.json");
            if (!File.Exists(hooksPath))
            {
                // Seed an empty plugin config. Hooks and custom commands are inert until the user adds
                // entries here, so seeding never changes behavior on upgrade.
                string defaultHooks = JsonSerializer.Serialize(new PluginConfig(), _JsonWriteOptions);
                WriteAllTextAtomic(hooksPath, defaultHooks);
            }

            string keybindingsPath = Path.Combine(configDir, "keybindings.json");
            if (!File.Exists(keybindingsPath))
            {
                // Seed an empty override map. Every command keeps its built-in chord until the user adds an
                // entry here (command id -> chord, or null to unbind), so upgrades never change existing keys.
                KeybindingsFile keybindingsRoot = new KeybindingsFile
                {
                    Bindings = new Dictionary<string, string?>(StringComparer.Ordinal)
                };

                string defaultKeybindings = JsonSerializer.Serialize(keybindingsRoot, _JsonWriteOptions);
                WriteAllTextAtomic(keybindingsPath, defaultKeybindings);
            }

            // Seed the curated lifecycle subagents, tracking seeded names in a manifest so a default the
            // user deletes is not resurrected and existing (same-named or customized) subagents are kept.
            SeedDefaultSubagents(configDir);

            string promptsPath = Path.Combine(configDir, "prompts.json");
            if (!File.Exists(promptsPath))
            {
                // Seed a single active "Default" profile with empty fields: every prompt inherits its
                // built-in default until the user edits it, so existing system-prompt overrides are
                // unaffected on upgrade.
                PromptsFile promptsRoot = new PromptsFile
                {
                    Prompts = new List<PromptProfile>
                    {
                        new PromptProfile { Name = "Default", IsActive = true }
                    }
                };

                string defaultPrompts = JsonSerializer.Serialize(promptsRoot, _JsonWriteOptions);
                WriteAllTextAtomic(promptsPath, defaultPrompts);
            }

            // Seed on every run, not just first creation, so defaults shipped in a later release appear on
            // upgrade. SeedNewInto tracks which defaults have been seeded in a manifest, so a default the
            // user has deleted is not resurrected and existing edits are never overwritten.
            string skillsDir = Path.Combine(configDir, "skills");
            Directory.CreateDirectory(skillsDir);
            Mux.Core.Skills.DefaultSkillLibrary.SeedNewInto(skillsDir);

            // Seed the curated default model pricing (used to derive usage cost), tracking seeded model
            // names in a manifest so user edits/deletions survive and only genuinely new defaults appear.
            SeedDefaultPricing(configDir);
        }

        /// <summary>
        /// Seeds the curated default subagents into <c>subagents.json</c>, adding only defaults not already
        /// present and never before seeded (tracked in <c>subagents.seeded.json</c>). This lets new defaults
        /// appear on upgrade without resurrecting a default the user deleted or overwriting their edits.
        /// </summary>
        /// <param name="configDir">The active configuration directory.</param>
        private static void SeedDefaultSubagents(string configDir)
        {
            string subagentsPath = Path.Combine(configDir, "subagents.json");
            string manifestPath = Path.Combine(configDir, "subagents.seeded.json");

            List<SubagentDefinition> existing = new List<SubagentDefinition>();
            if (File.Exists(subagentsPath))
            {
                try
                {
                    existing = JsonSerializer.Deserialize<SubagentsFile>(ReadAllTextShared(subagentsPath), _JsonOptions)?.Subagents ?? new List<SubagentDefinition>();
                }
                catch (Exception)
                {
                    existing = new List<SubagentDefinition>();
                }
            }

            HashSet<string> seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(manifestPath))
            {
                try
                {
                    foreach (string name in JsonSerializer.Deserialize<List<string>>(ReadAllTextShared(manifestPath), _JsonOptions) ?? new List<string>())
                    {
                        seeded.Add(name);
                    }
                }
                catch (Exception)
                {
                }
            }

            HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SubagentDefinition definition in existing)
            {
                present.Add(definition.Name);
            }

            bool changed = false;
            List<string> defaultNames = new List<string>();
            foreach (SubagentDefinition def in DefaultSubagents.Build())
            {
                defaultNames.Add(def.Name);
                if (!seeded.Contains(def.Name) && !present.Contains(def.Name))
                {
                    existing.Add(def);
                    present.Add(def.Name);
                    changed = true;
                }
            }

            if (changed || !File.Exists(subagentsPath))
            {
                File.WriteAllText(subagentsPath, JsonSerializer.Serialize(new SubagentsFile { Subagents = existing }, _JsonWriteOptions));
            }

            try
            {
                File.WriteAllText(manifestPath, JsonSerializer.Serialize(defaultNames, _JsonWriteOptions));
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Seeds the curated default model pricing into <c>pricing.json</c>, adding only models not already
        /// present and never before seeded (tracked in <c>pricing.seeded.json</c>). This lets new default
        /// rates appear on upgrade without resurrecting a model the user deleted or overwriting edited rates.
        /// </summary>
        /// <param name="configDir">The active configuration directory.</param>
        private static void SeedDefaultPricing(string configDir)
        {
            string pricingPath = Path.Combine(configDir, "pricing.json");
            string manifestPath = Path.Combine(configDir, "pricing.seeded.json");

            Mux.Core.Telemetry.PricingTable existing = new Mux.Core.Telemetry.PricingTable();
            if (File.Exists(pricingPath))
            {
                try
                {
                    existing = JsonSerializer.Deserialize<Mux.Core.Telemetry.PricingTable>(ReadAllTextShared(pricingPath), _JsonOptions) ?? new Mux.Core.Telemetry.PricingTable();
                }
                catch (Exception)
                {
                    existing = new Mux.Core.Telemetry.PricingTable();
                }
            }

            HashSet<string> seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(manifestPath))
            {
                try
                {
                    foreach (string name in JsonSerializer.Deserialize<List<string>>(ReadAllTextShared(manifestPath), _JsonOptions) ?? new List<string>())
                    {
                        seeded.Add(name);
                    }
                }
                catch (Exception)
                {
                }
            }

            bool changed = false;
            List<string> defaultNames = new List<string>();
            Mux.Core.Telemetry.PricingTable defaults = Mux.Core.Telemetry.DefaultPricing.Build();

            if (string.IsNullOrEmpty(existing.Version))
            {
                existing.Version = defaults.Version;
            }

            foreach (KeyValuePair<string, Mux.Core.Telemetry.ModelPricing> entry in defaults.Models)
            {
                defaultNames.Add(entry.Key);
                if (!seeded.Contains(entry.Key) && !existing.Models.ContainsKey(entry.Key))
                {
                    existing.Models[entry.Key] = entry.Value;
                    changed = true;
                }
            }

            if (changed || !File.Exists(pricingPath))
            {
                try
                {
                    File.WriteAllText(pricingPath, JsonSerializer.Serialize(existing, _JsonWriteOptions));
                }
                catch (Exception)
                {
                }
            }

            try
            {
                File.WriteAllText(manifestPath, JsonSerializer.Serialize(defaultNames, _JsonWriteOptions));
            }
            catch (Exception)
            {
            }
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
            string filePath = Path.Combine(GetConfigDirectory(), "skills.json");
            if (!File.Exists(filePath))
            {
                return new List<SkillIndexEntry>();
            }

            try
            {
                string json = ReadAllTextShared(filePath);
                SkillIndexFile? file = JsonSerializer.Deserialize<SkillIndexFile>(json, _JsonOptions);
                return file?.Skills ?? new List<SkillIndexEntry>();
            }
            catch (JsonException)
            {
                return new List<SkillIndexEntry>();
            }
            catch (IOException)
            {
                return new List<SkillIndexEntry>();
            }
        }

        /// <summary>
        /// Saves the skills index to <c>~/.mux/skills.json</c>.
        /// </summary>
        /// <param name="entries">The index entries to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is null.</exception>
        public static void SaveSkillIndex(List<SkillIndexEntry> entries)
        {
            if (entries == null)
            {
                throw new ArgumentNullException(nameof(entries));
            }

            EnsureConfigDirectory();
            SkillIndexFile file = new SkillIndexFile { Skills = entries };
            string json = JsonSerializer.Serialize(file, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "skills.json"), json);
        }

        /// <summary>
        /// Loads the list of endpoint configurations from <c>~/.mux/endpoints.json</c>.
        /// </summary>
        /// <returns>A list of <see cref="EndpointConfig"/> instances, or an empty list if the file does not exist.</returns>
        public static List<EndpointConfig> LoadEndpoints()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "endpoints.json");
            if (!File.Exists(filePath))
            {
                return new List<EndpointConfig>();
            }

            string json = ReadAllTextShared(filePath);

            // Tolerate an empty/whitespace read: even with atomic writes, a reader can momentarily observe a
            // just-created or being-replaced file as empty, and Deserialize throws "no JSON tokens" on "".
            // An empty file simply means "no endpoints yet".
            if (string.IsNullOrWhiteSpace(json))
            {
                return new List<EndpointConfig>();
            }

            EndpointsFile? file;
            try
            {
                file = JsonSerializer.Deserialize<EndpointsFile>(json, _JsonOptions);
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(filePath, ex);
            }
            if (file == null || file.Endpoints == null)
            {
                return new List<EndpointConfig>();
            }

            return file.Endpoints;
        }

        /// <summary>
        /// Reads a text file allowing concurrent readers/writers to hold the file, so a read during a
        /// concurrent atomic replace does not raise a sharing violation.
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <returns>The file contents.</returns>
        private static string ReadAllTextShared(string path)
        {
            // Allow ReadWrite and Delete sharing so a concurrent atomic replace (write temp + move over
            // this path) is not blocked by an in-flight reader, and vice versa; retry briefly to absorb
            // transient Windows sharing/pending-delete windows.
            string result = string.Empty;
            WithIoRetry(() =>
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader reader = new StreamReader(stream))
                {
                    result = reader.ReadToEnd();
                }
            });

            return result;
        }

        private static void WithIoRetry(Action action)
        {
            const int attempts = 12;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    action();
                    return;
                }
                catch (IOException) when (i < attempts - 1)
                {
                    System.Threading.Thread.Sleep(20);
                }
                catch (UnauthorizedAccessException) when (i < attempts - 1)
                {
                    System.Threading.Thread.Sleep(20);
                }
            }
        }

        /// <summary>
        /// Writes a text file atomically: writes a temporary sibling and moves it over the target so
        /// readers never observe a partially written or write-locked file.
        /// </summary>
        /// <param name="path">The destination path.</param>
        /// <param name="content">The content to write.</param>
        private static void WriteAllTextAtomic(string path, string content)
        {
            string directory = Path.GetDirectoryName(path) ?? GetConfigDirectory();
            Directory.CreateDirectory(directory);
            string tempPath = Path.Combine(directory, Path.GetRandomFileName());
            File.WriteAllText(tempPath, content);
            WithIoRetry(() => File.Move(tempPath, path, overwrite: true));
        }

        /// <summary>
        /// Saves endpoint configurations to <c>~/.mux/endpoints.json</c>.
        /// </summary>
        /// <param name="endpoints">The endpoint configurations to persist.</param>
        public static void SaveEndpoints(List<EndpointConfig> endpoints)
        {
            if (endpoints == null)
            {
                throw new ArgumentNullException(nameof(endpoints));
            }

            EnsureConfigDirectory();
            List<EndpointConfig> normalizedEndpoints = NormalizeEndpointsForPersistence(endpoints);

            EndpointsFile file = new EndpointsFile
            {
                Endpoints = normalizedEndpoints
            };

            string json = JsonSerializer.Serialize(file, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "endpoints.json"), json);
        }

        /// <summary>
        /// Reads and deserializes the whole <c>prompts.json</c> wrapper (both profiles and the operational
        /// override map). Returns an empty wrapper when the file is absent or unparseable, so callers on the
        /// model path never fault on a missing or malformed file.
        /// </summary>
        /// <returns>The deserialized wrapper; never null.</returns>
        private static PromptsFile LoadPromptsFile()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "prompts.json");
            if (!File.Exists(filePath))
            {
                return new PromptsFile();
            }

            try
            {
                string json = ReadAllTextShared(filePath);
                return JsonSerializer.Deserialize<PromptsFile>(json, _JsonOptions) ?? new PromptsFile();
            }
            catch (JsonException)
            {
                return new PromptsFile();
            }
        }

        /// <summary>
        /// Serializes and atomically writes the whole <c>prompts.json</c> wrapper.
        /// </summary>
        /// <param name="file">The wrapper to persist.</param>
        private static void WritePromptsFile(PromptsFile file)
        {
            EnsureConfigDirectory();
            string json = JsonSerializer.Serialize(file, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "prompts.json"), json);
        }

        /// <summary>
        /// Loads the prompt profiles from <c>~/.mux/prompts.json</c>.
        /// </summary>
        /// <returns>The prompt profiles, or an empty list when the file does not exist.</returns>
        public static List<PromptProfile> LoadPrompts()
        {
            return LoadPromptsFile().Prompts ?? new List<PromptProfile>();
        }

        /// <summary>
        /// Saves prompt profiles to <c>~/.mux/prompts.json</c>. Exactly one profile is normalized to active
        /// (the first, if none or several are marked). The operational override map is preserved verbatim.
        /// </summary>
        /// <param name="prompts">The prompt profiles to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="prompts"/> is null.</exception>
        public static void SavePrompts(List<PromptProfile> prompts)
        {
            if (prompts == null)
            {
                throw new ArgumentNullException(nameof(prompts));
            }

            EnsureConfigDirectory();
            NormalizeActiveProfile(prompts);

            PromptsFile file = LoadPromptsFile();
            file.Prompts = prompts;
            WritePromptsFile(file);
        }

        /// <summary>
        /// Loads the operational-prompt overrides (catalog key → override text) from <c>~/.mux/prompts.json</c>.
        /// </summary>
        /// <returns>The override map (a case-sensitive ordinal dictionary); empty when none are stored.</returns>
        public static Dictionary<string, string> LoadOperationalPrompts()
        {
            Dictionary<string, string>? stored = LoadPromptsFile().Operational;
            if (stored == null)
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            return new Dictionary<string, string>(stored, StringComparer.Ordinal);
        }

        /// <summary>
        /// Saves the operational-prompt overrides to <c>~/.mux/prompts.json</c>, preserving the prompt profiles.
        /// An empty map clears the <c>operational</c> section.
        /// </summary>
        /// <param name="operational">The override map (catalog key → override text).</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="operational"/> is null.</exception>
        public static void SaveOperationalPrompts(Dictionary<string, string> operational)
        {
            if (operational == null)
            {
                throw new ArgumentNullException(nameof(operational));
            }

            PromptsFile file = LoadPromptsFile();
            file.Operational = operational.Count == 0 ? null : new Dictionary<string, string>(operational, StringComparer.Ordinal);
            WritePromptsFile(file);
        }

        /// <summary>
        /// Returns the active prompt profile from <c>~/.mux/prompts.json</c>, or an all-empty default
        /// profile (which inherits every built-in prompt) when none is configured.
        /// </summary>
        /// <returns>The active <see cref="PromptProfile"/>.</returns>
        public static PromptProfile GetActivePromptProfile()
        {
            List<PromptProfile> prompts = LoadPrompts();
            foreach (PromptProfile profile in prompts)
            {
                if (profile.IsActive)
                {
                    return profile;
                }
            }

            return prompts.Count > 0 ? prompts[0] : new PromptProfile { Name = "Default", IsActive = true };
        }

        private static void NormalizeActiveProfile(List<PromptProfile> prompts)
        {
            bool seenActive = false;
            foreach (PromptProfile profile in prompts)
            {
                if (profile.IsActive && !seenActive)
                {
                    seenActive = true;
                }
                else
                {
                    profile.IsActive = false;
                }
            }

            if (!seenActive && prompts.Count > 0)
            {
                prompts[0].IsActive = true;
            }
        }

        /// <summary>
        /// Loads the global mux settings from <c>~/.mux/settings.json</c>.
        /// </summary>
        /// <returns>A <see cref="MuxSettings"/> instance, or a default instance if the file does not exist.</returns>
        public static MuxSettings LoadSettings()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "settings.json");
            if (!File.Exists(filePath))
            {
                MuxSettings defaultSettings = new MuxSettings();
                ApplyEnvironmentOverrides(defaultSettings);
                return defaultSettings;
            }

            string json = File.ReadAllText(filePath);
            MuxSettings? settings;
            try
            {
                settings = JsonSerializer.Deserialize<MuxSettings>(json, _JsonOptions);
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(filePath, ex);
            }
            settings ??= new MuxSettings();

            MuxSettings normalized = NormalizeSettingsForPersistence(settings);
            string normalizedJson = JsonSerializer.Serialize(normalized, _JsonWriteOptions);
            // Rewrite only when normalization changed something, so a settings watcher (the tray agent watches the
            // cloud block) is not woken by its own reload.
            if (!string.Equals(json, normalizedJson, StringComparison.Ordinal))
            {
                File.WriteAllText(filePath, normalizedJson);
            }

            ApplyEnvironmentOverrides(normalized);
            return normalized;
        }

        /// <summary>
        /// Saves the global mux settings to <c>~/.mux/settings.json</c>.
        /// </summary>
        /// <param name="settings">The mux settings to persist.</param>
        public static void SaveSettings(MuxSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            EnsureConfigDirectory();
            MuxSettings normalized = NormalizeSettingsForPersistence(settings);

            // The Mux Cloud credential and connect switch are written only through UpdateCloud, so a surface saving
            // a stale in-memory copy (a long-running terminal or desktop session) never signs the machine out or
            // back in behind the user's back.
            CloudSettings? onDisk = TryLoadPersistedSettings()?.Cloud;
            if (onDisk != null)
            {
                normalized.Cloud.Enabled = onDisk.Enabled;
                normalized.Cloud.MachineId = onDisk.MachineId;
                normalized.Cloud.MachineSecret = onDisk.MachineSecret;
                normalized.Cloud.AccountEmail = onDisk.AccountEmail;
            }

            string json = JsonSerializer.Serialize(normalized, _JsonWriteOptions);
            File.WriteAllText(Path.Combine(GetConfigDirectory(), "settings.json"), json);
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
            if (change == null)
            {
                throw new ArgumentNullException(nameof(change));
            }

            EnsureConfigDirectory();
            MuxSettings settings = TryLoadPersistedSettings() ?? new MuxSettings();
            change(settings.Cloud);
            MuxSettings normalized = NormalizeSettingsForPersistence(settings);
            string json = JsonSerializer.Serialize(normalized, _JsonWriteOptions);
            File.WriteAllText(Path.Combine(GetConfigDirectory(), "settings.json"), json);
            return normalized.Cloud;
        }

        private static MuxSettings? TryLoadPersistedSettings()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "settings.json");
            if (!File.Exists(filePath))
            {
                return null;
            }

            try
            {
                MuxSettings? persisted = JsonSerializer.Deserialize<MuxSettings>(File.ReadAllText(filePath), _JsonOptions);
                return persisted == null ? null : NormalizeSettingsForPersistence(persisted);
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Loads the list of MCP server configurations from <c>~/.mux/mcp-servers.json</c>.
        /// </summary>
        /// <returns>A list of <see cref="McpServerConfig"/> instances, or an empty list if the file does not exist.</returns>
        public static List<McpServerConfig> LoadMcpServers()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "mcp-servers.json");
            if (!File.Exists(filePath))
            {
                return new List<McpServerConfig>();
            }

            string json = ReadAllTextShared(filePath);
            try
            {
                return ParseMcpServers(json);
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(filePath, ex);
            }
        }

        /// <summary>
        /// Parses MCP server configurations from a JSON document using the same <c>{ "servers": [ ... ] }</c>
        /// shape as <c>mcp-servers.json</c>. Used to load servers supplied inline or by path on the command
        /// line (for example <c>--mcp-config</c>).
        /// </summary>
        /// <param name="json">The JSON document text. Must not be null.</param>
        /// <returns>The parsed servers, or an empty list when the document declares none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is null.</exception>
        /// <exception cref="JsonException">Thrown when the document is not valid JSON.</exception>
        public static List<McpServerConfig> ParseMcpServers(string json)
        {
            if (json == null)
            {
                throw new ArgumentNullException(nameof(json));
            }

            McpServersFile? file = JsonSerializer.Deserialize<McpServersFile>(json, _JsonOptions);
            if (file == null || file.Servers == null)
            {
                return new List<McpServerConfig>();
            }

            return file.Servers;
        }

        /// <summary>
        /// Loads the plugin configuration (event hooks and custom commands) from <c>~/.mux/hooks.json</c>.
        /// </summary>
        /// <returns>The plugin configuration, or an empty configuration when the file is absent or unreadable.</returns>
        public static PluginConfig LoadPluginConfig()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "hooks.json");
            if (!File.Exists(filePath))
            {
                return new PluginConfig();
            }

            try
            {
                string json = ReadAllTextShared(filePath);
                return JsonSerializer.Deserialize<PluginConfig>(json, _JsonOptions) ?? new PluginConfig();
            }
            catch (JsonException)
            {
                return new PluginConfig();
            }
            catch (IOException)
            {
                return new PluginConfig();
            }
        }

        /// <summary>
        /// Saves the plugin configuration to <c>~/.mux/hooks.json</c>.
        /// </summary>
        /// <param name="config">The plugin configuration to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="config"/> is null.</exception>
        public static void SavePluginConfig(PluginConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            EnsureConfigDirectory();
            string json = JsonSerializer.Serialize(config, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "hooks.json"), json);
        }

        /// <summary>
        /// Loads user keybinding overrides from <c>~/.mux/keybindings.json</c>. The file maps a command id
        /// to a chord string (TUIKit syntax, for example <c>"ctrl+k"</c>); a null or empty value unbinds the
        /// command's default chord. Unknown ids are returned as-is and ignored by the catalog when applied.
        /// </summary>
        /// <returns>The command-id-to-chord overrides, or an empty map when the file is absent or unreadable.</returns>
        public static Dictionary<string, string?> LoadKeybindings()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "keybindings.json");
            if (!File.Exists(filePath))
            {
                return new Dictionary<string, string?>(StringComparer.Ordinal);
            }

            try
            {
                string json = ReadAllTextShared(filePath);
                KeybindingsFile? file = JsonSerializer.Deserialize<KeybindingsFile>(json, _JsonOptions);
                Dictionary<string, string?> result = new Dictionary<string, string?>(StringComparer.Ordinal);
                if (file?.Bindings != null)
                {
                    foreach (KeyValuePair<string, string?> entry in file.Bindings)
                    {
                        if (!string.IsNullOrWhiteSpace(entry.Key))
                        {
                            result[entry.Key] = entry.Value;
                        }
                    }
                }

                return result;
            }
            catch (JsonException)
            {
                return new Dictionary<string, string?>(StringComparer.Ordinal);
            }
            catch (IOException)
            {
                return new Dictionary<string, string?>(StringComparer.Ordinal);
            }
        }

        /// <summary>
        /// Saves user keybinding overrides to <c>~/.mux/keybindings.json</c>.
        /// </summary>
        /// <param name="bindings">The command-id-to-chord overrides to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="bindings"/> is null.</exception>
        public static void SaveKeybindings(Dictionary<string, string?> bindings)
        {
            if (bindings == null)
            {
                throw new ArgumentNullException(nameof(bindings));
            }

            EnsureConfigDirectory();
            KeybindingsFile file = new KeybindingsFile { Bindings = bindings };
            string json = JsonSerializer.Serialize(file, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "keybindings.json"), json);
        }

        /// <summary>
        /// Loads the subagent definitions from <c>~/.mux/subagents.json</c>.
        /// </summary>
        /// <returns>The subagent definitions, or an empty list when the file does not exist or cannot be read.</returns>
        public static List<SubagentDefinition> LoadSubagents()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "subagents.json");
            if (!File.Exists(filePath))
            {
                return new List<SubagentDefinition>();
            }

            try
            {
                string json = ReadAllTextShared(filePath);
                SubagentsFile? file = JsonSerializer.Deserialize<SubagentsFile>(json, _JsonOptions);
                return file?.Subagents ?? new List<SubagentDefinition>();
            }
            catch (JsonException)
            {
                return new List<SubagentDefinition>();
            }
            catch (IOException)
            {
                return new List<SubagentDefinition>();
            }
        }

        /// <summary>
        /// Saves subagent definitions to <c>~/.mux/subagents.json</c>.
        /// </summary>
        /// <param name="subagents">The subagent definitions to persist. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="subagents"/> is null.</exception>
        public static void SaveSubagents(List<SubagentDefinition> subagents)
        {
            if (subagents == null)
            {
                throw new ArgumentNullException(nameof(subagents));
            }

            EnsureConfigDirectory();
            SubagentsFile file = new SubagentsFile { Subagents = subagents };
            string json = JsonSerializer.Serialize(file, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "subagents.json"), json);
        }

        /// <summary>
        /// Loads the model pricing table from <c>~/.mux/pricing.json</c>. When the file is missing or
        /// unreadable, returns the curated defaults so cost is always computable.
        /// </summary>
        /// <returns>The loaded (or default) <see cref="Mux.Core.Telemetry.PricingTable"/>. Never null.</returns>
        public static Mux.Core.Telemetry.PricingTable LoadPricing()
        {
            string filePath = Path.Combine(GetConfigDirectory(), "pricing.json");
            if (!File.Exists(filePath))
            {
                return Mux.Core.Telemetry.DefaultPricing.Build();
            }

            try
            {
                string json = ReadAllTextShared(filePath);
                Mux.Core.Telemetry.PricingTable? table = JsonSerializer.Deserialize<Mux.Core.Telemetry.PricingTable>(json, _JsonOptions);
                return table ?? Mux.Core.Telemetry.DefaultPricing.Build();
            }
            catch (JsonException)
            {
                return Mux.Core.Telemetry.DefaultPricing.Build();
            }
            catch (IOException)
            {
                return Mux.Core.Telemetry.DefaultPricing.Build();
            }
        }

        /// <summary>
        /// Saves the model pricing table to <c>~/.mux/pricing.json</c>.
        /// </summary>
        /// <param name="table">The pricing table to persist.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="table"/> is null.</exception>
        public static void SavePricing(Mux.Core.Telemetry.PricingTable table)
        {
            if (table == null)
            {
                throw new ArgumentNullException(nameof(table));
            }

            EnsureConfigDirectory();
            string json = JsonSerializer.Serialize(table, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "pricing.json"), json);
        }

        /// <summary>
        /// Saves MCP server configurations to <c>~/.mux/mcp-servers.json</c>.
        /// </summary>
        /// <param name="servers">The MCP server configurations to persist.</param>
        public static void SaveMcpServers(List<McpServerConfig> servers)
        {
            if (servers == null)
            {
                throw new ArgumentNullException(nameof(servers));
            }

            EnsureConfigDirectory();

            McpServersFile file = new McpServersFile
            {
                Servers = servers
            };

            string json = JsonSerializer.Serialize(file, _JsonWriteOptions);
            WriteAllTextAtomic(Path.Combine(GetConfigDirectory(), "mcp-servers.json"), json);
        }

        /// <summary>
        /// Resolves the system prompt to use, checking sources in priority order:
        /// CLI flag override, settings file path, <c>~/.mux/system-prompt.md</c>, then the built-in default.
        /// </summary>
        /// <param name="cliOverridePath">An optional file path provided via CLI flag.</param>
        /// <param name="settings">The current mux settings.</param>
        /// <returns>The resolved system prompt string.</returns>
        public static string LoadSystemPrompt(string? cliOverridePath, MuxSettings settings)
        {
            if (!string.IsNullOrWhiteSpace(cliOverridePath))
            {
                string expandedCliPath = ExpandEnvironmentVariables(cliOverridePath!);
                if (File.Exists(expandedCliPath))
                {
                    return File.ReadAllText(expandedCliPath);
                }
            }

            // The active prompt profile is the primary runtime mechanism: an explicit CLI path still wins,
            // but a customized profile system prompt takes precedence over the legacy settings/file paths.
            // A blank profile field inherits, so an unedited profile leaves the legacy chain untouched.
            string activeSystemPrompt = GetActivePromptProfile().SystemPrompt;
            if (!string.IsNullOrWhiteSpace(activeSystemPrompt))
            {
                return activeSystemPrompt;
            }

            if (!string.IsNullOrWhiteSpace(settings.SystemPromptPath))
            {
                string expandedSettingsPath = ExpandEnvironmentVariables(settings.SystemPromptPath!);
                if (File.Exists(expandedSettingsPath))
                {
                    return File.ReadAllText(expandedSettingsPath);
                }
            }

            string defaultPromptPath = Path.Combine(GetConfigDirectory(), "system-prompt.md");
            if (File.Exists(defaultPromptPath))
            {
                return File.ReadAllText(defaultPromptPath);
            }

            return Defaults.SystemPrompt;
        }

        /// <summary>
        /// Resolves the effective endpoint configuration by merging the named or default endpoint
        /// with any CLI overrides.
        /// </summary>
        /// <param name="endpoints">The loaded list of endpoint configurations.</param>
        /// <param name="endpointName">An optional endpoint name to select.</param>
        /// <param name="cliModel">An optional model name override from the CLI.</param>
        /// <param name="cliBaseUrl">An optional base URL override from the CLI.</param>
        /// <param name="cliAdapterType">An optional adapter type override from the CLI.</param>
        /// <param name="cliTemperature">An optional temperature override from the CLI.</param>
        /// <param name="cliMaxTokens">An optional max tokens override from the CLI.</param>
        /// <returns>The fully resolved <see cref="EndpointConfig"/>.</returns>
        public static EndpointConfig ResolveEndpoint(
            List<EndpointConfig> endpoints,
            string? endpointName,
            string? cliModel,
            string? cliBaseUrl,
            string? cliAdapterType,
            double? cliTemperature,
            int? cliMaxTokens)
        {
            EndpointConfig? selected = null;

            if (!string.IsNullOrWhiteSpace(endpointName))
            {
                selected = endpoints.FirstOrDefault(
                    (EndpointConfig e) => string.Equals(e.Name, endpointName, StringComparison.OrdinalIgnoreCase));

                if (selected == null)
                {
                    throw new InvalidOperationException($"No endpoint named '{endpointName}' was found in {Path.Combine(GetConfigDirectory(), "endpoints.json")}.");
                }
            }

            if (selected == null)
            {
                selected = endpoints.FirstOrDefault((EndpointConfig e) => e.IsDefault);
            }

            if (selected == null && endpoints.Count > 0)
            {
                selected = endpoints[0];
            }

            if (selected == null)
            {
                selected = new EndpointConfig
                {
                    Name = "ollama-local",
                    AdapterType = AdapterTypeEnum.Ollama,
                    BaseUrl = "http://localhost:11434",
                    Model = "qwen2.5-coder:7b",
                    Headers = new Dictionary<string, string>()
                };
            }

            if (!string.IsNullOrWhiteSpace(cliModel))
            {
                selected.Model = cliModel!;
            }

            if (!string.IsNullOrWhiteSpace(cliBaseUrl))
            {
                selected.BaseUrl = cliBaseUrl!;
            }

            if (!string.IsNullOrWhiteSpace(cliAdapterType))
            {
                if (AdapterTypeEnumConverter.TryParse(cliAdapterType, out AdapterTypeEnum parsedAdapter))
                {
                    if (parsedAdapter == AdapterTypeEnum.XAi && selected.AdapterType != parsedAdapter && string.IsNullOrWhiteSpace(cliBaseUrl))
                    {
                        selected.BaseUrl = "https://api.x.ai/v1";
                    }
                    selected.AdapterType = parsedAdapter;
                }
            }

            if (cliTemperature.HasValue)
            {
                selected.Temperature = cliTemperature.Value;
            }

            if (cliMaxTokens.HasValue)
            {
                selected.MaxTokens = cliMaxTokens.Value;
            }

            // PolyPrompt's discrete cloud provider has a fixed native API root.
            if (selected.AdapterType == AdapterTypeEnum.OllamaCloud)
            {
                selected.BaseUrl = "https://ollama.com";
            }

            if (selected.AdapterType == AdapterTypeEnum.XAi && string.IsNullOrWhiteSpace(selected.BaseUrl))
            {
                selected.BaseUrl = "https://api.x.ai/v1";
            }

            // Expand environment variables in all header values
            List<string> headerKeys = new List<string>(selected.Headers.Keys);
            foreach (string key in headerKeys)
            {
                selected.Headers[key] = ExpandEnvironmentVariables(selected.Headers[key]);
            }

            if (selected.Quirks == null)
            {
                selected.Quirks = Defaults.QuirksForAdapter(selected.AdapterType);
            }

            return selected;
        }

        /// <summary>
        /// Expands environment variable references in the form <c>${VAR_NAME}</c> within the given string.
        /// </summary>
        /// <param name="value">The input string potentially containing <c>${VAR_NAME}</c> patterns.</param>
        /// <returns>The string with all recognized environment variable references replaced.</returns>
        public static string ExpandEnvironmentVariables(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            string expanded = Regex.Replace(value, @"%([A-Za-z_][A-Za-z0-9_]*)%", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            });

            expanded = Regex.Replace(expanded, @"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            });

            expanded = Regex.Replace(expanded, @"\$env:([A-Za-z_][A-Za-z0-9_]*)", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            });

            expanded = Regex.Replace(expanded, @"\$(?!env:)([A-Za-z_][A-Za-z0-9_]*)\b", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            }, RegexOptions.IgnoreCase);

            return expanded;
        }

        /// <summary>
        /// Lists the environment variables referenced by <c>${VAR}</c>, <c>%VAR%</c>, or <c>$env:VAR</c> in a
        /// value that are not set, so the value would keep the literal reference after expansion. Bare
        /// <c>$VAR</c> is not reported because a literal secret may legitimately contain a <c>$</c>.
        /// </summary>
        /// <param name="value">The value as written in configuration (before or after expansion).</param>
        /// <returns>The distinct unset variable names in order of appearance; empty when none.</returns>
        public static List<string> FindUnresolvedEnvironmentReferences(string? value)
        {
            List<string> missing = new List<string>();
            if (string.IsNullOrEmpty(value))
            {
                return missing;
            }

            foreach (Match match in Regex.Matches(value, @"\$\{([A-Za-z_][A-Za-z0-9_]*)\}|%([A-Za-z_][A-Za-z0-9_]*)%|\$env:([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase))
            {
                string varName = match.Groups[1].Success
                    ? match.Groups[1].Value
                    : (match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value);
                if (Environment.GetEnvironmentVariable(varName) == null
                    && !missing.Contains(varName, StringComparer.Ordinal))
                {
                    missing.Add(varName);
                }
            }

            return missing;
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
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));

            ThrowIfUnresolved(endpoint, "apiKey", endpoint.ApiKey);
            if (endpoint.Headers != null)
            {
                foreach (KeyValuePair<string, string> header in endpoint.Headers)
                {
                    ThrowIfUnresolved(endpoint, "headers." + header.Key, header.Value);
                }
            }

            ThrowIfUnresolved(endpoint, "apiVersion", endpoint.ApiVersion);
            ThrowIfUnresolved(endpoint, "project", endpoint.Project);
            ThrowIfUnresolved(endpoint, "region", endpoint.Region);
        }

        private static void ThrowIfUnresolved(EndpointConfig endpoint, string fieldName, string? value)
        {
            List<string> missing = FindUnresolvedEnvironmentReferences(value);
            if (missing.Count > 0)
            {
                throw new UnresolvedEnvironmentReferenceException(endpoint.Name, fieldName, missing);
            }
        }

        private static string? NormalizeConfigDirectory(string? configDirectory)
        {
            if (string.IsNullOrWhiteSpace(configDirectory))
            {
                return null;
            }

            string expanded = Environment.ExpandEnvironmentVariables(configDirectory.Trim());
            return Path.GetFullPath(expanded);
        }

        private sealed class ConfigDirectoryOverrideScope : IDisposable
        {
            private readonly string? _PreviousConfigDirectory;
            private bool _Disposed;

            public ConfigDirectoryOverrideScope(string? previousConfigDirectory)
            {
                _PreviousConfigDirectory = previousConfigDirectory;
            }

            public void Dispose()
            {
                if (_Disposed)
                {
                    return;
                }

                _ConfigDirectoryOverride.Value = _PreviousConfigDirectory;
                _Disposed = true;
            }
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
            normalizedReference = string.Empty;

            if (!TryExtractEnvironmentVariableName(value, allowBareName: true, out string variableName))
            {
                return false;
            }

            normalizedReference = "${" + variableName + "}";
            return true;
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
            return TryExtractEnvironmentVariableName(value, allowBareName: false, out variableName);
        }

        #endregion

        #region Private-Members

        /// <summary>
        /// Wrapper class for deserializing the endpoints JSON file.
        /// </summary>
        private class EndpointsFile
        {
            /// <summary>
            /// The list of endpoint configurations.
            /// </summary>
            [JsonPropertyName("endpoints")]
            public List<EndpointConfig>? Endpoints { get; set; }
        }

        /// <summary>
        /// Wrapper class for deserializing the prompts JSON file. Carries both the switchable prompt profiles
        /// and the forward-tolerant <c>operational</c> override map (catalog key → override text); an absent
        /// key resolves to the coded default, so a missing or empty map is valid.
        /// </summary>
        private class PromptsFile
        {
            /// <summary>
            /// The list of prompt profiles.
            /// </summary>
            [JsonPropertyName("prompts")]
            public List<PromptProfile>? Prompts { get; set; }

            /// <summary>
            /// The operational-prompt overrides (catalog key → override text). Null or empty means every
            /// operational prompt uses its coded default.
            /// </summary>
            [JsonPropertyName("operational")]
            public Dictionary<string, string>? Operational { get; set; }
        }

        private static bool TryExtractEnvironmentVariableName(string value, bool allowBareName, out string variableName)
        {
            variableName = string.Empty;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string trimmed = value.Trim();

            Match canonicalMatch = Regex.Match(trimmed, @"^\$\{([A-Za-z_][A-Za-z0-9_]*)\}$");
            if (canonicalMatch.Success)
            {
                variableName = canonicalMatch.Groups[1].Value;
                return true;
            }

            Match windowsMatch = Regex.Match(trimmed, @"^%([A-Za-z_][A-Za-z0-9_]*)%$");
            if (windowsMatch.Success)
            {
                variableName = windowsMatch.Groups[1].Value;
                return true;
            }

            Match powerShellMatch = Regex.Match(trimmed, @"^\$env:([A-Za-z_][A-Za-z0-9_]*)$", RegexOptions.IgnoreCase);
            if (powerShellMatch.Success)
            {
                variableName = powerShellMatch.Groups[1].Value;
                return true;
            }

            Match posixMatch = Regex.Match(trimmed, @"^\$([A-Za-z_][A-Za-z0-9_]*)$");
            if (posixMatch.Success)
            {
                variableName = posixMatch.Groups[1].Value;
                return true;
            }

            if (allowBareName && Regex.IsMatch(trimmed, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                variableName = trimmed;
                return true;
            }

            return false;
        }

        private static List<EndpointConfig> NormalizeEndpointsForPersistence(List<EndpointConfig> endpoints)
        {
            List<EndpointConfig> normalized = new List<EndpointConfig>();
            bool defaultAssigned = false;

            foreach (EndpointConfig endpoint in endpoints)
            {
                if (endpoint == null)
                {
                    continue;
                }

                EndpointConfig copy = CloneEndpoint(endpoint);
                copy.Headers ??= new Dictionary<string, string>();
                copy.Quirks ??= Defaults.QuirksForAdapter(copy.AdapterType);

                if (copy.IsDefault)
                {
                    if (!defaultAssigned)
                    {
                        defaultAssigned = true;
                    }
                    else
                    {
                        copy.IsDefault = false;
                    }
                }

                normalized.Add(copy);
            }

            if (normalized.Count > 0 && !defaultAssigned)
            {
                normalized[0].IsDefault = true;
            }

            return normalized;
        }

        private static MuxSettings NormalizeSettingsForPersistence(MuxSettings settings)
        {
            MuxSettings normalized = new MuxSettings
            {
                SystemPromptPath = settings.SystemPromptPath,
                DefaultApprovalPolicy = settings.DefaultApprovalPolicy,
                ToolTimeoutMs = settings.ToolTimeoutMs,
                ProcessTimeoutMs = settings.ProcessTimeoutMs,
                ContextWindowSafetyMarginPercent = settings.ContextWindowSafetyMarginPercent,
                TokenEstimationRatio = settings.TokenEstimationRatio,
                AutoCompactEnabled = settings.AutoCompactEnabled,
                ContextWarningThresholdPercent = settings.ContextWarningThresholdPercent,
                CompactionStrategy = settings.CompactionStrategy,
                CompactionPreserveTurns = settings.CompactionPreserveTurns,
                MaxAgentIterations = settings.MaxAgentIterations,
                MaxTokenBudget = settings.MaxTokenBudget,
                MaxConcurrency = settings.MaxConcurrency,
                DefaultEnqueueBehavior = settings.DefaultEnqueueBehavior,
                IgnoreCertErrors = settings.IgnoreCertErrors,
                ShowBoundaryLines = settings.ShowBoundaryLines,
                TuiTheme = settings.TuiTheme,
                ColorPalette = settings.ColorPalette,
                CustomPalettes = settings.CustomPalettes ?? new List<Mux.Core.Theming.ColorPalette>(),
                CursorBlink = settings.CursorBlink,
                SkillsEnabled = settings.SkillsEnabled,
                SkillRefreshIntervalSeconds = settings.SkillRefreshIntervalSeconds,
                SkillsDirectory = settings.SkillsDirectory,
                ProjectSkillsEnabled = settings.ProjectSkillsEnabled,
                ProjectSkillRoots = settings.ProjectSkillRoots,
                SkillListingMode = settings.SkillListingMode,
                ProjectInstructionsEnabled = settings.ProjectInstructionsEnabled,
                ProjectInstructionsMaxBytes = settings.ProjectInstructionsMaxBytes,
                FileMentionMaxBytes = settings.FileMentionMaxBytes,
                LoopMaxIterations = settings.LoopMaxIterations,
                LoopMinIntervalSeconds = settings.LoopMinIntervalSeconds,
                BackgroundProcessMaxConcurrent = settings.BackgroundProcessMaxConcurrent,
                BackgroundProcessOutputBytes = settings.BackgroundProcessOutputBytes,
                McpServeApiKey = settings.McpServeApiKey,
                MemoryEnabled = settings.MemoryEnabled,
                MemoryMaxBytes = settings.MemoryMaxBytes,
                SkillProdPattern = settings.SkillProdPattern,
                TaskPlanningEnabled = settings.TaskPlanningEnabled,
                TaskParallelismEnabled = settings.TaskParallelismEnabled,
                SetupCompleted = settings.SetupCompleted,
                ExternalSearch = NormalizeExternalSearchSettings(settings.ExternalSearch),
                Context = NormalizeContextSettings(settings.Context),
                Rest = NormalizeRestServerSettings(settings.Rest),
                Telemetry = NormalizeTelemetrySettings(settings.Telemetry),
                Observability = NormalizeObservabilitySettings(settings.Observability),
                Cloud = NormalizeCloudSettings(settings.Cloud)
            };

            return normalized;
        }

        private static ContextSettings NormalizeContextSettings(ContextSettings? context)
        {
            ContextSettings source = context ?? new ContextSettings();

            // Re-assigning through the setters re-normalizes and clamps every value.
            return new ContextSettings
            {
                LargeFileMode = source.LargeFileMode,
                InlineThresholdBytes = source.InlineThresholdBytes,
                InlineContextWindowFraction = source.InlineContextWindowFraction,
                SummaryChunkLines = source.SummaryChunkLines,
                SummaryCacheEnabled = source.SummaryCacheEnabled,
                SummaryCacheRetentionDays = source.SummaryCacheRetentionDays
            };
        }

        private static TelemetrySettings NormalizeTelemetrySettings(TelemetrySettings? settings)
        {
            if (settings == null)
            {
                return new TelemetrySettings();
            }

            // Re-run the validating setters on a fresh instance so a hand-edited settings.json is clamped
            // (retention range, max-rows floor) the same way a freshly loaded one is.
            return new TelemetrySettings
            {
                Enabled = settings.Enabled,
                RetentionDays = settings.RetentionDays,
                DatabasePath = settings.DatabasePath,
                PricingEnabled = settings.PricingEnabled,
                MaxRows = settings.MaxRows
            };
        }

        private static ObservabilitySettings NormalizeObservabilitySettings(ObservabilitySettings? settings)
        {
            if (settings == null)
            {
                return new ObservabilitySettings();
            }

            // Re-run the validating setters so a hand-edited settings.json is clamped/normalized.
            return new ObservabilitySettings
            {
                Enabled = settings.Enabled,
                ServiceName = settings.ServiceName,
                OtlpEnabled = settings.OtlpEnabled,
                OtlpEndpoint = settings.OtlpEndpoint,
                OtlpProtocol = settings.OtlpProtocol,
                PrometheusEnabled = settings.PrometheusEnabled,
                PrometheusHostname = settings.PrometheusHostname,
                PrometheusPort = settings.PrometheusPort,
                LogsEnabled = settings.LogsEnabled,
                LokiEnabled = settings.LokiEnabled,
                LokiEndpoint = settings.LokiEndpoint,
                TraceSamplingRatio = settings.TraceSamplingRatio,
                MetricsExportIntervalMs = settings.MetricsExportIntervalMs,
                GrafanaUrl = settings.GrafanaUrl,
                PrometheusUrl = settings.PrometheusUrl,
                TempoUrl = settings.TempoUrl,
                LokiUrl = settings.LokiUrl
            };
        }

        private static RestServerSettings NormalizeRestServerSettings(RestServerSettings? settings)
        {
            if (settings == null)
            {
                return new RestServerSettings();
            }

            // Re-run the validating setters on a fresh instance so a hand-edited settings.json is
            // clamped/normalized (port range, blank-host fallback) the same way a freshly loaded one is.
            return new RestServerSettings
            {
                Hostname = settings.Hostname,
                Port = settings.Port,
                Ssl = settings.Ssl,
                ApiKey = settings.ApiKey,
                CorsAllowOrigin = settings.CorsAllowOrigin, AllowedOrigins = new List<string>(settings.AllowedOrigins)
            };
        }

        private static CloudSettings NormalizeCloudSettings(CloudSettings? settings)
        {
            if (settings == null)
            {
                return new CloudSettings();
            }

            // Re-run the validating setters so hand-edited values are clamped and blank strings collapse to defaults.
            return new CloudSettings
            {
                Enabled = settings.Enabled,
                ServerUrl = settings.ServerUrl,
                MachineId = settings.MachineId,
                MachineName = settings.MachineName,
                MachineSecret = settings.MachineSecret,
                AccountEmail = settings.AccountEmail,
                AllowRemoteToolApproval = settings.AllowRemoteToolApproval,
                HeartbeatSeconds = settings.HeartbeatSeconds,
                ReconnectMaxDelaySeconds = settings.ReconnectMaxDelaySeconds,
                AllowInvalidCertificates = settings.AllowInvalidCertificates
            };
        }

        private static void ApplyEnvironmentOverrides(MuxSettings settings)
        {
            // Mux Cloud overrides (see docs/CONFIG.md). The machine credential is never read from the environment.
            if (TryParseBooleanEnvironmentValue(Environment.GetEnvironmentVariable("MUX_CLOUD_ENABLED"), out bool cloudEnabled))
            {
                settings.Cloud.Enabled = cloudEnabled;
            }

            string? cloudServerUrl = Environment.GetEnvironmentVariable("MUX_CLOUD_SERVER_URL");
            if (!string.IsNullOrWhiteSpace(cloudServerUrl))
            {
                settings.Cloud.ServerUrl = cloudServerUrl;
            }

            if (TryParseBooleanEnvironmentValue(Environment.GetEnvironmentVariable("MUX_CLOUD_ALLOW_REMOTE_TOOL_APPROVAL"), out bool remoteApproval))
            {
                settings.Cloud.AllowRemoteToolApproval = remoteApproval;
            }

            string? ignoreCertErrorsValue = Environment.GetEnvironmentVariable("MUX_IGNORE_CERT_ERRORS");
            if (TryParseBooleanEnvironmentValue(ignoreCertErrorsValue, out bool ignoreCertErrors))
            {
                settings.IgnoreCertErrors = ignoreCertErrors;
            }

            string? telemetryEnabledValue = Environment.GetEnvironmentVariable("MUX_TELEMETRY_ENABLED");
            if (TryParseBooleanEnvironmentValue(telemetryEnabledValue, out bool telemetryEnabled))
            {
                settings.Telemetry.Enabled = telemetryEnabled;
            }

            // OpenTelemetry export overrides (see TELEMETRY.md). Unset variables leave settings.json untouched.
            if (TryParseBooleanEnvironmentValue(Environment.GetEnvironmentVariable("MUX_OBSERVABILITY_ENABLED"), out bool observabilityEnabled))
            {
                settings.Observability.Enabled = observabilityEnabled;
            }

            string? otlpEndpoint = Environment.GetEnvironmentVariable("MUX_OTLP_ENDPOINT");
            if (!string.IsNullOrWhiteSpace(otlpEndpoint))
            {
                settings.Observability.OtlpEndpoint = otlpEndpoint;
            }

            string? otlpProtocol = Environment.GetEnvironmentVariable("MUX_OTLP_PROTOCOL");
            if (!string.IsNullOrWhiteSpace(otlpProtocol))
            {
                settings.Observability.OtlpProtocol = otlpProtocol;
            }

            if (TryParseBooleanEnvironmentValue(Environment.GetEnvironmentVariable("MUX_PROMETHEUS_ENABLED"), out bool prometheusEnabled))
            {
                settings.Observability.PrometheusEnabled = prometheusEnabled;
            }

            string? prometheusPort = Environment.GetEnvironmentVariable("MUX_PROMETHEUS_PORT");
            if (!string.IsNullOrWhiteSpace(prometheusPort) && int.TryParse(prometheusPort, out int parsedPort))
            {
                settings.Observability.PrometheusPort = parsedPort;
            }

            string? serviceName = Environment.GetEnvironmentVariable("MUX_OTEL_SERVICE_NAME");
            if (!string.IsNullOrWhiteSpace(serviceName))
            {
                settings.Observability.ServiceName = serviceName;
            }
        }

        private static bool TryParseBooleanEnvironmentValue(string? value, out bool result)
        {
            result = false;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "1":
                case "true":
                case "yes":
                case "y":
                case "on":
                    result = true;
                    return true;
                case "0":
                case "false":
                case "no":
                case "n":
                case "off":
                    result = false;
                    return true;
                default:
                    return false;
            }
        }

        private static ExternalSearchSettings NormalizeExternalSearchSettings(ExternalSearchSettings settings)
        {
            ExternalSearchSettings normalized = new ExternalSearchSettings
            {
                Enabled = settings?.Enabled ?? false,
                AllowFallback = settings?.AllowFallback ?? true
            };

            List<ExternalSearchProviderConfig> providers = new List<ExternalSearchProviderConfig>();
            bool defaultAssigned = false;

            foreach (ExternalSearchProviderConfig provider in settings?.Providers ?? new List<ExternalSearchProviderConfig>())
            {
                if (provider == null)
                {
                    continue;
                }

                ExternalSearchProviderConfig copy = new ExternalSearchProviderConfig
                {
                    Name = provider.Name,
                    ProviderType = provider.ProviderType,
                    Endpoint = provider.Endpoint,
                    ApiKey = provider.ApiKey,
                    Enabled = provider.Enabled,
                    IsDefault = provider.Enabled && provider.IsDefault && !defaultAssigned,
                    TimeoutMs = provider.TimeoutMs
                };

                if (copy.IsDefault)
                {
                    defaultAssigned = true;
                }

                providers.Add(copy);
            }

            if (!defaultAssigned)
            {
                ExternalSearchProviderConfig? firstEnabled = providers.FirstOrDefault(provider => provider.Enabled);
                if (firstEnabled != null)
                {
                    firstEnabled.IsDefault = true;
                }
            }

            normalized.Providers = providers;
            return normalized;
        }

        private static EndpointConfig CloneEndpoint(EndpointConfig source)
        {
            return new EndpointConfig
            {
                Name = source.Name,
                AdapterType = source.AdapterType,
                BaseUrl = source.BaseUrl,
                Model = source.Model,
                IsDefault = source.IsDefault,
                MaxTokens = source.MaxTokens,
                Temperature = source.Temperature,
                ContextWindow = source.ContextWindow,
                ContextWindowSource = source.ContextWindowSource,
                TimeoutMs = source.TimeoutMs,
                Headers = new Dictionary<string, string>(source.Headers ?? new Dictionary<string, string>()),
                AutoApproveTools = source.AutoApproveTools,
                ToolAutoApproveSeconds = source.ToolAutoApproveSeconds,
                MaxAgentIterations = source.MaxAgentIterations,
                Quirks = source.Quirks == null
                    ? null
                    : new BackendQuirks
                    {
                        AssembleToolCallDeltas = source.Quirks.AssembleToolCallDeltas,
                        SupportsParallelToolCalls = source.Quirks.SupportsParallelToolCalls,
                        SupportsTools = source.Quirks.SupportsTools,
                        EnableMalformedToolCallRecovery = source.Quirks.EnableMalformedToolCallRecovery,
                        RequiresToolResultContentAsString = source.Quirks.RequiresToolResultContentAsString,
                        DefaultFinishReason = source.Quirks.DefaultFinishReason,
                        StripRequestFields = new List<string>(source.Quirks.StripRequestFields)
                    },
                ReasoningEffort = source.ReasoningEffort?.Clone(),
                ShowThinking = source.ShowThinking,
                ApiKey = source.ApiKey,
                Region = source.Region,
                Project = source.Project,
                ApiVersion = source.ApiVersion
            };
        }

        /// <summary>
        /// Wrapper class for deserializing the MCP servers JSON file.
        /// </summary>
        private class McpServersFile
        {
            /// <summary>
            /// The list of MCP server configurations.
            /// </summary>
            [JsonPropertyName("servers")]
            public List<McpServerConfig>? Servers { get; set; }
        }

        /// <summary>
        /// Wrapper class for deserializing the skills index JSON file.
        /// </summary>
        private class SkillIndexFile
        {
            /// <summary>
            /// The per-skill index entries.
            /// </summary>
            [JsonPropertyName("skills")]
            public List<SkillIndexEntry>? Skills { get; set; }
        }

        /// <summary>
        /// Wrapper class for (de)serializing the keybindings JSON file.
        /// </summary>
        private class KeybindingsFile
        {
            /// <summary>
            /// The command-id-to-chord overrides. A null value unbinds the default chord.
            /// </summary>
            [JsonPropertyName("bindings")]
            public Dictionary<string, string?>? Bindings { get; set; }
        }

        /// <summary>
        /// Wrapper class for (de)serializing the subagents JSON file.
        /// </summary>
        private class SubagentsFile
        {
            /// <summary>
            /// The subagent definitions.
            /// </summary>
            [JsonPropertyName("subagents")]
            public List<SubagentDefinition>? Subagents { get; set; }
        }

        #endregion
    }
}

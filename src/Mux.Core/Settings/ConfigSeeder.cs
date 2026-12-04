namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Helpers;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Subagents;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Creates the mux configuration directory and seeds the default files a fresh install needs (an Ollama endpoint,
    /// settings, hooks, keybindings, prompts, the curated subagents, skills, and pricing). Files that exist are left
    /// alone; curated defaults shipped in a later release are added on upgrade without resurrecting one the user deleted.
    /// <para>Thread safety: safe to call concurrently; every write is atomic, and racing seeders write the same content.</para>
    /// </summary>
    public sealed class ConfigSeeder
    {
        #region Public-Members

        /// <summary>The name of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointName = "ollama-local";

        /// <summary>The model of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointModel = "qwen2.5-coder:7b";

        /// <summary>The base URL of the endpoint seeded into a fresh configuration on first run.</summary>
        public const string SeedEndpointBaseUrl = "http://localhost:11434"; // check-source: allow-localhost (the 2.x seed; IsSeedEndpoint must keep matching it)

        #endregion

        #region Private-Members

        private readonly string _ConfigDirectory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate for a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory, for example from <see cref="ConfigDirectory.Resolve"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public ConfigSeeder(string configDirectory)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("A configuration directory is required.", nameof(configDirectory));
            _ConfigDirectory = configDirectory;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Creates the default endpoint seeded into a fresh configuration on first run: a local Ollama endpoint pointed
        /// at <c>qwen2.5-coder:7b</c>. Single-sourced so the first-run wizard can recognize (and disregard) the untouched
        /// seed via <see cref="IsSeedEndpoint"/>.
        /// </summary>
        /// <returns>The seed endpoint, without an id.</returns>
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
        /// Determines whether an endpoint is the unmodified first-run seed. A fresh install always has the seed, so it
        /// must not be treated as user-provided configuration when deciding whether to offer the setup wizard. Any edit
        /// to its name, adapter, model, or base URL makes it a real endpoint.
        /// </summary>
        /// <param name="endpoint">The endpoint to test; may be null.</param>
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
        /// Ensures the configuration directory exists and seeds every default file that is missing.
        /// </summary>
        /// <exception cref="IOException">A file could not be written.</exception>
        public void EnsureSeeded()
        {
            string configDir = _ConfigDirectory;
            if (!Directory.Exists(configDir))
            {
                Directory.CreateDirectory(configDir);
            }

            string endpointsPath = Path.Combine(configDir, "endpoints.json");
            if (!File.Exists(endpointsPath))
            {
                EndpointConfig seed = CreateSeedEndpoint();
                seed.Id = IdGenerator.NewEndpointId();
                ConfigJson.WriteFile(endpointsPath, new EndpointsFile { Endpoints = new List<EndpointConfig> { seed } });
            }

            string settingsPath = Path.Combine(configDir, "settings.json");
            if (!File.Exists(settingsPath))
            {
                ConfigJson.WriteFile(settingsPath, SettingsNormalizer.Normalize(new MuxSettings()));
            }

            string hooksPath = Path.Combine(configDir, "hooks.json");
            if (!File.Exists(hooksPath))
            {
                // Seed an empty plugin config. Hooks and custom commands are inert until the user adds
                // entries here, so seeding never changes behavior on upgrade.
                ConfigJson.WriteFile(hooksPath, new PluginConfig());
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

                ConfigJson.WriteFile(keybindingsPath, keybindingsRoot);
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

                ConfigJson.WriteFile(promptsPath, promptsRoot);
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

        #endregion

        #region Private-Methods

        private static void SeedDefaultSubagents(string configDir)
        {
            string subagentsPath = Path.Combine(configDir, "subagents.json");
            string manifestPath = Path.Combine(configDir, "subagents.seeded.json");

            List<SubagentDefinition> existing = new List<SubagentDefinition>();
            if (File.Exists(subagentsPath))
            {
                try
                {
                    existing = ConfigJson.Deserialize<SubagentsFile>(AtomicFile.ReadAllTextShared(subagentsPath))?.Subagents ?? new List<SubagentDefinition>();
                }
                catch (Exception)
                {
                    // A file that does not parse is the user's to fix; seeding over it would lose their definitions.
                    return;
                }
            }

            HashSet<string> seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(manifestPath))
            {
                try
                {
                    foreach (string name in ConfigJson.Deserialize<List<string>>(AtomicFile.ReadAllTextShared(manifestPath)) ?? new List<string>())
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
                ConfigJson.WriteFile(subagentsPath, new SubagentsFile { Subagents = existing });
            }

            try
            {
                ConfigJson.WriteFile(manifestPath, defaultNames);
            }
            catch (Exception)
            {
            }
        }

        private static void SeedDefaultPricing(string configDir)
        {
            string pricingPath = Path.Combine(configDir, "pricing.json");
            string manifestPath = Path.Combine(configDir, "pricing.seeded.json");

            PricingTable existing = new PricingTable();
            if (File.Exists(pricingPath))
            {
                try
                {
                    existing = ConfigJson.Deserialize<PricingTable>(AtomicFile.ReadAllTextShared(pricingPath)) ?? new PricingTable();
                }
                catch (Exception)
                {
                    // A file that does not parse is the user's to fix; seeding over it would lose their prices.
                    return;
                }
            }

            HashSet<string> seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(manifestPath))
            {
                try
                {
                    foreach (string name in ConfigJson.Deserialize<List<string>>(AtomicFile.ReadAllTextShared(manifestPath)) ?? new List<string>())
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
            PricingTable defaults = DefaultPricing.Build();

            if (string.IsNullOrEmpty(existing.Version))
            {
                existing.Version = defaults.Version;
            }

            foreach (KeyValuePair<string, ModelPricing> entry in defaults.Models)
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
                    ConfigJson.WriteFile(pricingPath, existing);
                }
                catch (Exception)
                {
                }
            }

            try
            {
                ConfigJson.WriteFile(manifestPath, defaultNames);
            }
            catch (Exception)
            {
            }
        }

        #endregion
    }
}

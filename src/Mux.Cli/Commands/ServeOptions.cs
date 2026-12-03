namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Core.Models;
    using Mux.Core.Security;
    using Mux.Core.Settings;

    /// <summary>
    /// Parsed <c>mux serve</c> options and the API key resolution. The key comes from, in order: <c>--api-key-file</c>,
    /// the deprecated <c>--api-key</c> (it shows in process lists and shell history, so it prints a warning), the
    /// <c>MUX_REST_APIKEY</c> environment variable, <c>rest.apiKey</c> in settings.json, or a newly generated key that
    /// is saved to settings.json. <c>--no-auth</c> was removed in 3.0: the server always requires the key.
    /// </summary>
    public sealed class ServeOptions
    {
        #region Public-Members

        /// <summary>The <c>--host</c> value, or null.</summary>
        public string? Host { get; private set; }

        /// <summary>The <c>--port</c> value, or null.</summary>
        public int? Port { get; private set; }

        /// <summary>The deprecated <c>--api-key</c> value, or null.</summary>
        public string? ApiKey { get; private set; }

        /// <summary>The <c>--api-key-file</c> path, or null.</summary>
        public string? ApiKeyFile { get; private set; }

        /// <summary>Whether <c>--allow-tools</c> was passed.</summary>
        public bool AllowTools { get; private set; }

        /// <summary>Whether <c>--open</c> was passed: open the dashboard, signed in, in the default browser.</summary>
        public bool Open { get; private set; }

        /// <summary>Warnings to print before starting. Never null.</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>Whether <see cref="ResolveApiKey"/> generated a new key (which <c>mux serve</c> then prints once in full).</summary>
        public bool KeyGenerated { get; private set; }

        /// <summary>An error that stops the command, or null.</summary>
        public string? Error { get; private set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Parse the arguments after the <c>serve</c> verb. Unknown arguments are ignored.
        /// </summary>
        /// <param name="args">Arguments; null is treated as empty.</param>
        /// <returns>The options.</returns>
        public static ServeOptions Parse(string[]? args)
        {
            ServeOptions options = new ServeOptions();
            string[] list = args ?? Array.Empty<string>();
            for (int i = 0; i < list.Length; i++)
            {
                string a = list[i];
                bool hasValue = i + 1 < list.Length;
                switch (a)
                {
                    case "--host":
                        if (hasValue) options.Host = list[++i];
                        break;
                    case "--port":
                        if (hasValue && Int32.TryParse(list[++i], out int port)) options.Port = port;
                        break;
                    case "--api-key":
                        if (hasValue) options.ApiKey = list[++i];
                        options.Warnings.Add("--api-key is deprecated and will be removed in 4.0: the key shows in process lists and shell history. Use --api-key-file, MUX_REST_APIKEY, or rest.apiKey in settings.json.");
                        break;
                    case "--api-key-file":
                        if (hasValue) options.ApiKeyFile = list[++i];
                        else options.Error = "--api-key-file needs a path.";
                        break;
                    case "--no-auth":
                        options.Error = "--no-auth was removed in mux 3.0: the local server always requires its API key. The dashboard signs in for you when opened from the tray, the desktop app, or mux serve --open.";
                        break;
                    case "--allow-tools":
                        options.AllowTools = true;
                        break;
                    case "--open":
                        options.Open = true;
                        break;
                    default:
                        break;
                }
            }

            if (options.Error == null && options.ApiKeyFile != null && options.ApiKey != null)
            {
                options.Error = "Pass either --api-key-file or --api-key, not both.";
            }

            return options;
        }

        /// <summary>
        /// The key named explicitly by the options or the environment, or null when settings.json decides.
        /// </summary>
        /// <param name="environmentKey">The <c>MUX_REST_APIKEY</c> value, or null.</param>
        /// <returns>The key, or null.</returns>
        /// <exception cref="IOException">The key file cannot be read or is empty.</exception>
        public string? ExplicitApiKey(string? environmentKey)
        {
            if (ApiKeyFile != null)
            {
                string key;
                try
                {
                    key = File.ReadAllText(ApiKeyFile).Trim();
                }
                catch (Exception e) when (e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
                {
                    throw new IOException("Cannot read the API key file " + ApiKeyFile + ": " + e.Message, e);
                }

                if (key.Length == 0) throw new IOException("The API key file " + ApiKeyFile + " is empty.");
                return key;
            }

            if (!String.IsNullOrWhiteSpace(ApiKey)) return ApiKey.Trim();
            if (!String.IsNullOrWhiteSpace(environmentKey)) return environmentKey.Trim();
            return null;
        }

        /// <summary>
        /// Resolve the effective key and apply it to the REST settings. A key from settings.json is expanded
        /// (<c>${VAR}</c>); when there is none, a key is generated and saved to settings.json so the next run reuses it.
        /// </summary>
        /// <param name="settings">The loaded settings, saved when a key is generated.</param>
        /// <param name="environmentKey">The <c>MUX_REST_APIKEY</c> value, or null.</param>
        /// <returns>The effective key.</returns>
        /// <exception cref="ArgumentNullException">settings is null.</exception>
        /// <exception cref="IOException">The key file cannot be read or is empty.</exception>
        public string ResolveApiKey(MuxSettings settings, string? environmentKey)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            RestServerSettings rest = settings.Rest;
            string? key = ExplicitApiKey(environmentKey);
            if (key == null && !String.IsNullOrWhiteSpace(rest.ApiKey)) key = SettingsLoader.ExpandEnvironmentVariables(rest.ApiKey);
            if (String.IsNullOrWhiteSpace(key))
            {
                key = ApiKeyGenerator.GenerateKey();
                KeyGenerated = true;
                rest.ApiKey = key;
                try { SettingsLoader.SaveSettings(settings); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }

            rest.ApiKey = key;
            return key;
        }

        #endregion
    }
}

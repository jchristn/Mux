namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// Maps a server as another tool describes it onto a mux <see cref="McpServerConfig"/>: picks the transport, rewrites
    /// variables, moves headers onto mux's auth settings, and replaces literal secrets with environment references in
    /// the copy that is shown and saved by default.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class McpImportServerMapper
    {
        #region Public-Methods

        /// <summary>
        /// Maps one server.
        /// </summary>
        /// <param name="raw">The server as read. Must not be null.</param>
        /// <param name="source">The source it came from. Must not be null.</param>
        /// <param name="location">The file it came from. Must not be null.</param>
        /// <param name="environment">The scan's directories. Must not be null.</param>
        /// <returns>The candidate, with <see cref="McpImportCandidate.Status"/> set to new, unsupported, disabled, or
        /// invalid. Duplicates are found later, against the whole scan. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static McpImportCandidate Map(McpImportRawServer raw, IMcpImportSource source, McpImportLocation location, McpImportEnvironment environment)
        {
            if (raw == null) throw new ArgumentNullException(nameof(raw));
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (location == null) throw new ArgumentNullException(nameof(location));
            if (environment == null) throw new ArgumentNullException(nameof(environment));

            string name = raw.Name.Trim();
            McpImportCandidate candidate = new McpImportCandidate
            {
                Id = McpImportKeys.CandidateId(source.Id, location.Scope, name),
                SourceId = source.Id,
                SourceName = source.DisplayName,
                Scope = location.Scope,
                Path = location.Path,
                Name = name,
                Warnings = new List<string>(raw.Warnings)
            };

            McpServerConfig plain = new McpServerConfig { Name = name };
            McpServerConfig safe = new McpServerConfig { Name = name };
            candidate.Server = safe;
            candidate.ServerWithSecrets = plain;

            if (name.Length == 0)
            {
                candidate.Skip(McpImportCandidateStatusEnum.Invalid, McpImportReasonCodes.Incomplete, "The server has no name.");
                return candidate;
            }

            string? transport = ResolveTransport(raw, out string? unknown);
            if (transport == "sse")
            {
                CopyHttp(raw, candidate, plain, safe, environment, location.Scope, false);
                candidate.Skip(McpImportCandidateStatusEnum.Unsupported, McpImportReasonCodes.SseUnsupported, "The server uses the legacy SSE transport, which mux does not support. If it also serves streamable HTTP, add it with that URL.");
                return candidate;
            }

            if (transport == null)
            {
                if (unknown != null) candidate.Skip(McpImportCandidateStatusEnum.Unsupported, McpImportReasonCodes.UnknownTransport, "The server's transport '" + unknown + "' is not one mux supports (stdio or http).");
                else candidate.Skip(McpImportCandidateStatusEnum.Invalid, McpImportReasonCodes.Incomplete, "The server has neither a command nor a URL.");
                return candidate;
            }

            if (transport == "http")
            {
                if (!CopyHttp(raw, candidate, plain, safe, environment, location.Scope, true)) return candidate;
            }
            else
            {
                CopyStdio(raw, candidate, plain, safe, environment, location.Scope);
            }

            if (!raw.Enabled) candidate.Skip(McpImportCandidateStatusEnum.Disabled, McpImportReasonCodes.Disabled, "The server is turned off in " + source.DisplayName + ".");
            return candidate;
        }

        /// <summary>
        /// The text that identifies a server's definition for duplicate checks: the command and arguments of a stdio
        /// server, or the full URL of an HTTP server, compared case-insensitively.
        /// </summary>
        /// <param name="server">The server. Must not be null.</param>
        /// <returns>The signature, or empty when the server has no command or URL.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="server"/> is null.</exception>
        public static string Signature(McpServerConfig server)
        {
            if (server == null) throw new ArgumentNullException(nameof(server));
            if (server.Transport == McpTransportTypeEnum.Http)
            {
                if (string.IsNullOrWhiteSpace(server.Url)) return string.Empty;
                return "http|" + (server.Url.TrimEnd('/') + server.McpPath).ToLowerInvariant();
            }

            if (string.IsNullOrWhiteSpace(server.Command)) return string.Empty;
            return "stdio|" + server.Command.Trim().ToLowerInvariant() + "|" + string.Join("\u0001", server.Args.Select(a => a.Trim()));
        }

        #endregion

        #region Private-Methods

        private static string? ResolveTransport(McpImportRawServer raw, out string? unknown)
        {
            unknown = null;
            string? type = raw.Type;
            if (type == null)
            {
                if (!string.IsNullOrWhiteSpace(raw.Command)) return "stdio";
                if (!string.IsNullOrWhiteSpace(raw.Url)) return "http";
                return null;
            }

            switch (type.Replace("_", "-"))
            {
                case "stdio":
                case "local":
                case "command":
                    return string.IsNullOrWhiteSpace(raw.Command) ? null : "stdio";
                case "http":
                case "streamable-http":
                case "streamablehttp":
                case "remote":
                    return string.IsNullOrWhiteSpace(raw.Url) ? null : "http";
                case "sse":
                    return "sse";
                default:
                    unknown = type;
                    return null;
            }
        }

        private static void CopyStdio(McpImportRawServer raw, McpImportCandidate candidate, McpServerConfig plain, McpServerConfig safe, McpImportEnvironment environment, McpImportScopeEnum scope)
        {
            plain.Transport = McpTransportTypeEnum.Stdio;
            safe.Transport = McpTransportTypeEnum.Stdio;
            string command = McpImportVariableTranslator.Translate(raw.Command, environment, scope, candidate.Warnings);
            plain.Command = command;
            safe.Command = command;

            bool argumentSecret = false;
            for (int i = 0; i < raw.Args.Count; i++)
            {
                string arg = McpImportVariableTranslator.Translate(raw.Args[i], environment, scope, candidate.Warnings);
                plain.Args.Add(arg);
                string? flag = i > 0 ? raw.Args[i - 1] : null;
                if (ArgumentIsSecret(arg, flag, out string prefix))
                {
                    string reference = "${" + McpImportVariableTranslator.ToVariableName("MUX_MCP_" + candidate.Name + "_ARG" + (i + 1)) + "}";
                    safe.Args.Add(prefix + reference);
                    candidate.Secrets.Add(new McpImportSecret { Field = "arg", Key = "argument " + (i + 1), Reference = reference });
                    argumentSecret = true;
                }
                else
                {
                    safe.Args.Add(arg);
                }
            }

            if (argumentSecret)
            {
                candidate.Warnings.Add("An argument holds a literal secret. mux does not expand variables in arguments, so import it with its secrets or edit the argument after importing.");
            }

            foreach (KeyValuePair<string, string> entry in raw.Env)
            {
                string value = McpImportVariableTranslator.Translate(entry.Value, environment, scope, candidate.Warnings);
                plain.Env[entry.Key] = value;
                if (McpImportSecretDetector.IsSecret(entry.Key, value))
                {
                    string reference = "${" + McpImportVariableTranslator.ToVariableName(entry.Key) + "}";
                    safe.Env[entry.Key] = reference;
                    candidate.Secrets.Add(new McpImportSecret { Field = "env", Key = entry.Key, Reference = reference });
                }
                else
                {
                    safe.Env[entry.Key] = value;
                }
            }

            if (raw.Headers.Count > 0) candidate.Warnings.Add("HTTP headers do not apply to a stdio server and were not imported.");
        }

        private static bool CopyHttp(McpImportRawServer raw, McpImportCandidate candidate, McpServerConfig plain, McpServerConfig safe, McpImportEnvironment environment, McpImportScopeEnum scope, bool validate)
        {
            plain.Transport = McpTransportTypeEnum.Http;
            safe.Transport = McpTransportTypeEnum.Http;
            string url = McpImportVariableTranslator.Translate(raw.Url, environment, scope, candidate.Warnings).Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                plain.Url = url;
                safe.Url = url;
                if (validate) candidate.Skip(McpImportCandidateStatusEnum.Invalid, McpImportReasonCodes.BadUrl, "The server's URL '" + url + "' is not an absolute http or https URL.");
                return false;
            }

            string baseUrl = uri.GetLeftPart(UriPartial.Authority);
            string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
            plain.Url = baseUrl;
            plain.McpPath = path;
            safe.Url = baseUrl;
            safe.McpPath = path;
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                safe.Url = uri.Scheme + "://" + uri.Authority;
                candidate.Secrets.Add(new McpImportSecret { Field = "url", Key = "user info", Reference = string.Empty });
                candidate.Warnings.Add("The URL carries a user name or password, which was left out; import it with its secrets to keep it.");
            }

            if (UrlQueryHasSecret(uri))
            {
                safe.McpPath = uri.AbsolutePath;
                candidate.Secrets.Add(new McpImportSecret { Field = "url", Key = "query", Reference = string.Empty });
                candidate.Warnings.Add("The URL's query string carries a secret and was left out; import it with its secrets to keep it.");
            }

            if (raw.Env.Count > 0) candidate.Warnings.Add("Environment variables do not apply to an HTTP server and were not imported.");
            CopyHeaders(raw, candidate, plain, safe, environment, scope);
            return true;
        }

        private static void CopyHeaders(McpImportRawServer raw, McpImportCandidate candidate, McpServerConfig plain, McpServerConfig safe, McpImportEnvironment environment, McpImportScopeEnum scope)
        {
            if (raw.Headers.Count == 0) return;
            List<KeyValuePair<string, string>> headers = raw.Headers.ToList();
            KeyValuePair<string, string> chosen = headers.FirstOrDefault(h => string.Equals(h.Key, "Authorization", StringComparison.OrdinalIgnoreCase));
            if (chosen.Key == null) chosen = headers[0];
            string value = McpImportVariableTranslator.Translate(chosen.Value, environment, scope, candidate.Warnings);
            bool secret = McpImportSecretDetector.IsSecret(chosen.Key, value);
            bool bearer = string.Equals(chosen.Key, "Authorization", StringComparison.OrdinalIgnoreCase) && value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
            if (bearer)
            {
                string token = value.Substring(7).Trim();
                string reference = "${" + McpImportVariableTranslator.ToVariableName("MUX_MCP_" + candidate.Name + "_TOKEN") + "}";
                plain.Auth = new McpAuthConfig { Type = McpAuthTypeEnum.Bearer, BearerToken = token };
                safe.Auth = new McpAuthConfig { Type = McpAuthTypeEnum.Bearer, BearerToken = secret ? reference : token };
                if (secret) candidate.Secrets.Add(new McpImportSecret { Field = "header", Key = chosen.Key, Reference = reference });
            }
            else
            {
                string reference = "${" + McpImportVariableTranslator.ToVariableName("MUX_MCP_" + candidate.Name + "_" + chosen.Key) + "}";
                plain.Auth = new McpAuthConfig { Type = McpAuthTypeEnum.ApiKey, ApiKeyHeader = chosen.Key, ApiKeyValue = value };
                safe.Auth = new McpAuthConfig { Type = McpAuthTypeEnum.ApiKey, ApiKeyHeader = chosen.Key, ApiKeyValue = secret ? reference : value };
                if (secret) candidate.Secrets.Add(new McpImportSecret { Field = "header", Key = chosen.Key, Reference = reference });
            }

            List<string> dropped = headers.Where(h => !string.Equals(h.Key, chosen.Key, StringComparison.OrdinalIgnoreCase)).Select(h => h.Key).ToList();
            if (dropped.Count > 0)
            {
                candidate.Warnings.Add("mux sends one auth header per server; these headers were not imported: " + string.Join(", ", dropped) + ".");
            }
        }

        private static bool ArgumentIsSecret(string arg, string? previous, out string prefix)
        {
            prefix = string.Empty;
            if (string.IsNullOrWhiteSpace(arg)) return false;
            if (arg.StartsWith("-", StringComparison.Ordinal))
            {
                int eq = arg.IndexOf('=');
                if (eq > 0 && McpImportSecretDetector.IsSecret(arg.Substring(0, eq).TrimStart('-'), arg.Substring(eq + 1)))
                {
                    prefix = arg.Substring(0, eq + 1);
                    return true;
                }

                return false;
            }

            if (previous != null && previous.StartsWith("-", StringComparison.Ordinal) && previous.IndexOf('=') < 0
                && McpImportSecretDetector.NameLooksSecret(previous.TrimStart('-')) && !McpImportSecretDetector.HasReference(arg))
            {
                return true;
            }

            return !McpImportSecretDetector.HasReference(arg) && McpImportSecretDetector.ValueLooksSecret(arg);
        }

        private static bool UrlQueryHasSecret(Uri uri)
        {
            string query = uri.Query.TrimStart('?');
            if (query.Length == 0) return false;
            foreach (string pair in query.Split('&'))
            {
                int eq = pair.IndexOf('=');
                string key = Uri.UnescapeDataString(eq < 0 ? pair : pair.Substring(0, eq));
                string value = eq < 0 ? string.Empty : Uri.UnescapeDataString(pair.Substring(eq + 1));
                if (McpImportSecretDetector.IsSecret(key, value)) return true;
            }

            return false;
        }

        #endregion
    }
}

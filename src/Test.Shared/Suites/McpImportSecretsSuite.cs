namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.McpImport;
    using Mux.Core.Models;
    using Touchstone.Core;

    /// <summary>
    /// Secret detection, variable translation, and the mapping of another tool's server into a mux server: literal
    /// secrets are replaced by environment references in the copy mux shows and saves by default, references are kept,
    /// and transports, URLs, headers, and arguments map as documented.
    /// </summary>
    public static class McpImportSecretsSuite
    {
        private const string SuiteId = "McpImportSecrets";

        // Built at run time so no secret-shaped literal sits in the source tree.
        private static readonly string GitHubToken = "ghp_" + new string('A', 18) + "b1c2d3e4f5g6h7i8j9";
        private static readonly string OpenAiKey = "sk-" + "proj" + new string('Z', 10) + "a9B8c7D6e5F4";
        private static readonly string LongRandom = "q8Ld2Xv9Rk3Tz7Wm4Np6Hs1Jc5Bf0Gy";

        /// <summary>
        /// Build the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "MCP import: secrets, variables, and server mapping",
                new List<TestCaseDescriptor>
                {
                    Sync("SecretByName", "A literal value under a secret-sounding name is a secret", () =>
                    {
                        foreach (string name in new string[] { "GITHUB_TOKEN", "API_KEY", "apiKey", "OPENAI_APIKEY", "DB_PASSWORD", "client_secret", "SLACK_BOT_TOKEN", "GITLAB_PAT", "Authorization" })
                        {
                            MuxAssert.IsTrue(McpImportSecretDetector.IsSecret(name, "hunter2"), name + " is secret");
                        }

                        foreach (string name in new string[] { "DEBUG", "LOG_LEVEL", "PORT", "HOME", "KEYBOARD_LAYOUT", "TOKENIZER" })
                        {
                            MuxAssert.IsFalse(McpImportSecretDetector.IsSecret(name, "info"), name + " is not secret");
                        }
                    }),

                    Sync("SecretByShape", "Known token prefixes and long mixed random strings are secrets whatever the name", () =>
                    {
                        MuxAssert.IsTrue(McpImportSecretDetector.IsSecret("X", GitHubToken), "GitHub token");
                        MuxAssert.IsTrue(McpImportSecretDetector.IsSecret("X", OpenAiKey), "OpenAI key");
                        MuxAssert.IsTrue(McpImportSecretDetector.IsSecret("X", "AKIA" + "IOSFODNN7EXAMPLE"), "AWS key id");
                        MuxAssert.IsTrue(McpImportSecretDetector.IsSecret("X", "xoxb-" + "1234-5678-abcdEFGH"), "Slack bot");
                        MuxAssert.IsTrue(McpImportSecretDetector.IsSecret("X", LongRandom), "long random");
                        MuxAssert.IsFalse(McpImportSecretDetector.IsSecret("X", "/Users/someone/Library/Application Support/Thing/data"), "path");
                        MuxAssert.IsFalse(McpImportSecretDetector.IsSecret("X", "https://example.com/a/very/long/path/that/goes/on"), "url");
                        MuxAssert.IsFalse(McpImportSecretDetector.IsSecret("X", "@modelcontextprotocol/server-filesystem"), "package name");
                        MuxAssert.IsFalse(McpImportSecretDetector.IsSecret("X", "short"), "short word");
                    }),

                    Sync("ReferencesAreNotSecrets", "Every reference form, and blank values, are never secrets", () =>
                    {
                        foreach (string value in new string[] { "${GITHUB_TOKEN}", "$GITHUB_TOKEN", "$env:GITHUB_TOKEN", "%GITHUB_TOKEN%", "Bearer ${T}", "Bearer $T", "", "   " })
                        {
                            MuxAssert.IsFalse(McpImportSecretDetector.IsSecret("GITHUB_TOKEN", value), "reference or blank: '" + value + "'");
                        }

                        MuxAssert.IsTrue(McpImportSecretDetector.HasReference("x ${A} y"), "has reference");
                        MuxAssert.IsFalse(McpImportSecretDetector.HasReference("plain"), "no reference");
                        MuxAssert.IsTrue(McpImportSecretDetector.IsSecret("Authorization", "Bearer " + LongRandom), "a literal bearer token is secret");
                        MuxAssert.IsFalse(McpImportSecretDetector.IsSecret(null, null), "nulls");
                    }),

                    Sync("Translator", "Variable forms of other tools become mux references, with warnings where meaning changes", () =>
                    {
                        McpImportEnvironment env = new McpImportEnvironment(McpImportPlatformEnum.Windows, "C:\\Users\\u", null, null, "C:\\repo");
                        List<string> warnings = new List<string>();
                        MuxAssert.AreEqual("${A}", McpImportVariableTranslator.Translate("${env:A}", env, McpImportScopeEnum.User, warnings), "env:");
                        MuxAssert.AreEqual("${B}", McpImportVariableTranslator.Translate("${B:-fallback}", env, McpImportScopeEnum.User, warnings), "default dropped");
                        MuxAssert.AreEqual("${API_KEY}", McpImportVariableTranslator.Translate("${input:api-key}", env, McpImportScopeEnum.User, warnings), "input");
                        MuxAssert.AreEqual("C:\\Users\\u\\x", McpImportVariableTranslator.Translate("${userHome}${pathSeparator}x", env, McpImportScopeEnum.User, warnings), "home and separator");
                        MuxAssert.AreEqual("C:\\repo", McpImportVariableTranslator.Translate("${workspaceFolder}", env, McpImportScopeEnum.Project, warnings), "project folder");
                        MuxAssert.AreEqual("${workspaceRoot}", McpImportVariableTranslator.Translate("${workspaceRoot}", env, McpImportScopeEnum.User, warnings), "kept in user scope");
                        MuxAssert.AreEqual("${PLAIN}", McpImportVariableTranslator.Translate("${PLAIN}", env, McpImportScopeEnum.User, warnings), "plain reference untouched");
                        MuxAssert.AreEqual(3, warnings.Count, "default, input, workspaceRoot");
                        MuxAssert.AreEqual(string.Empty, McpImportVariableTranslator.Translate(null, env, McpImportScopeEnum.User, warnings), "null");
                        MuxAssert.AreEqual("MUX_MCP_MY_SERVER_TOKEN", McpImportVariableTranslator.ToVariableName("mux-mcp my.server token"), "name");
                        MuxAssert.AreEqual("_1ABC", McpImportVariableTranslator.ToVariableName("1abc"), "leading digit");
                        MuxAssert.AreEqual("VALUE", McpImportVariableTranslator.ToVariableName("---"), "nothing usable");
                    }),

                    Sync("EnvSecretsBecomeReferences", "Literal env secrets become ${KEY} in the safe copy; the secret copy keeps them", () =>
                    {
                        McpImportRawServer raw = Stdio("gh", "npx");
                        raw.Env["GITHUB_TOKEN"] = GitHubToken;
                        raw.Env["LOG"] = "debug";
                        raw.Env["REF"] = "${ALREADY}";
                        McpImportCandidate c = Map(raw);
                        MuxAssert.AreEqual("${GITHUB_TOKEN}", c.Server.Env["GITHUB_TOKEN"], "safe reference");
                        MuxAssert.AreEqual(GitHubToken, c.ServerWithSecrets.Env["GITHUB_TOKEN"], "secret copy keeps the value");
                        MuxAssert.AreEqual("debug", c.Server.Env["LOG"], "plain kept");
                        MuxAssert.AreEqual("${ALREADY}", c.Server.Env["REF"], "reference kept");
                        MuxAssert.AreEqual(1, c.Secrets.Count, "one secret");
                        MuxAssert.AreEqual("env", c.Secrets[0].Field, "field");
                        MuxAssert.AreEqual("GITHUB_TOKEN", c.Secrets[0].Key, "key");
                        MuxAssert.AreEqual("${GITHUB_TOKEN}", c.Secrets[0].Reference, "reference");
                        MuxAssert.DoesNotContain(GitHubToken, System.Text.Json.JsonSerializer.Serialize(c), "the secret never serializes");
                    }),

                    Sync("ArgumentSecrets", "Secrets in flag=value, after a secret flag, or by shape become placeholders with a warning", () =>
                    {
                        McpImportRawServer raw = Stdio("svc", "node");
                        raw.Args.AddRange(new string[] { "server.js", "--api-key=" + OpenAiKey, "--token", "hunter2", LongRandom, "--token", "${T}", "--port=8080" });
                        McpImportCandidate c = Map(raw);
                        MuxAssert.AreEqual("server.js", c.Server.Args[0], "plain arg");
                        MuxAssert.AreEqual("--api-key=${MUX_MCP_SVC_ARG2}", c.Server.Args[1], "flag=value keeps the flag");
                        MuxAssert.AreEqual("--token", c.Server.Args[2], "flag kept");
                        MuxAssert.AreEqual("${MUX_MCP_SVC_ARG4}", c.Server.Args[3], "value after a secret flag");
                        MuxAssert.AreEqual("${MUX_MCP_SVC_ARG5}", c.Server.Args[4], "secret by shape");
                        MuxAssert.AreEqual("${T}", c.Server.Args[6], "reference after a secret flag kept");
                        MuxAssert.AreEqual("--port=8080", c.Server.Args[7], "plain flag kept");
                        MuxAssert.AreEqual(3, c.Secrets.Count(s => s.Field == "arg"), "three argument secrets");
                        MuxAssert.IsTrue(c.Warnings.Any(w => w.Contains("does not expand variables in arguments", StringComparison.Ordinal)), "warned");
                        MuxAssert.AreEqual("--api-key=" + OpenAiKey, c.ServerWithSecrets.Args[1], "secret copy intact");
                    }),

                    Sync("HttpUrlSplit", "An http URL splits into the authority and the MCP path with its query", () =>
                    {
                        McpImportCandidate c = Map(Http("h", "https://mcp.example.com:8443/v1/mcp?region=eu"));
                        MuxAssert.AreEqual(McpTransportTypeEnum.Http, c.Server.Transport, "http");
                        MuxAssert.AreEqual("https://mcp.example.com:8443", c.Server.Url, "authority");
                        MuxAssert.AreEqual("/v1/mcp?region=eu", c.Server.McpPath, "path and plain query");
                        MuxAssert.AreEqual("/", Map(Http("r", "http://127.0.0.1:9000")).Server.McpPath, "root path");
                    }),

                    Sync("UrlSecrets", "User info and secret query parameters are left out of the safe copy", () =>
                    {
                        McpImportCandidate c = Map(Http("u", "https://user:" + LongRandom + "@mcp.example.com/mcp?api_key=" + LongRandom + "&x=1"));
                        MuxAssert.AreEqual("https://mcp.example.com", c.Server.Url, "no user info");
                        MuxAssert.AreEqual("/mcp", c.Server.McpPath, "query dropped");
                        MuxAssert.AreEqual(2, c.Secrets.Count(s => s.Field == "url"), "both recorded");
                        MuxAssert.Contains(LongRandom, c.ServerWithSecrets.Url + c.ServerWithSecrets.McpPath, "secret copy keeps them");
                        MuxAssert.DoesNotContain(LongRandom, c.Server.Url + c.Server.McpPath, "safe copy does not");
                    }),

                    Sync("BadUrls", "Non-http and relative URLs are invalid with the bad-url reason", () =>
                    {
                        foreach (string url in new string[] { "ftp://x/y", "/relative/mcp", "not a url" })
                        {
                            McpImportCandidate c = Map(Http("b", url));
                            MuxAssert.AreEqual(McpImportCandidateStatusEnum.Invalid, c.Status, url + " invalid");
                            MuxAssert.AreEqual(McpImportReasonCodes.BadUrl, c.ReasonCode, url + " reason");
                        }
                    }),

                    Sync("Headers", "Authorization Bearer becomes bearer auth, another header becomes an API key, extras are dropped", () =>
                    {
                        McpImportRawServer bearer = Http("bear", "https://a.example.com/mcp");
                        bearer.Headers["Authorization"] = "Bearer " + LongRandom;
                        bearer.Headers["X-Trace"] = "1";
                        McpImportCandidate b = Map(bearer);
                        MuxAssert.AreEqual(McpAuthTypeEnum.Bearer, b.Server.Auth.Type, "bearer");
                        MuxAssert.AreEqual("${MUX_MCP_BEAR_TOKEN}", b.Server.Auth.BearerToken, "reference");
                        MuxAssert.AreEqual(LongRandom, b.ServerWithSecrets.Auth.BearerToken, "secret copy");
                        MuxAssert.IsTrue(b.Warnings.Any(w => w.Contains("X-Trace", StringComparison.Ordinal)), "dropped header named");

                        McpImportRawServer key = Http("k", "https://k.example.com/mcp");
                        key.Headers["X-API-Key"] = OpenAiKey;
                        McpImportCandidate k = Map(key);
                        MuxAssert.AreEqual(McpAuthTypeEnum.ApiKey, k.Server.Auth.Type, "api key");
                        MuxAssert.AreEqual("X-API-Key", k.Server.Auth.ApiKeyHeader, "header");
                        MuxAssert.AreEqual("${MUX_MCP_K_X_API_KEY}", k.Server.Auth.ApiKeyValue, "reference");

                        McpImportRawServer plain = Http("p", "https://p.example.com/mcp");
                        plain.Headers["X-Tenant"] = "acme";
                        McpImportCandidate p = Map(plain);
                        MuxAssert.AreEqual("acme", p.Server.Auth.ApiKeyValue, "a non-secret header is copied as is");
                        MuxAssert.AreEqual(0, p.Secrets.Count, "no secret");
                    }),

                    Sync("Transports", "Type aliases map to stdio or http; sse and unknown types are unsupported; missing parts are invalid", () =>
                    {
                        foreach (string type in new string[] { "stdio", "local", "command" })
                        {
                            McpImportRawServer raw = Stdio("s", "x");
                            raw.Type = type;
                            MuxAssert.AreEqual(McpTransportTypeEnum.Stdio, Map(raw).Server.Transport, type);
                        }

                        foreach (string type in new string[] { "http", "streamable-http", "streamable_http", "streamablehttp", "remote" })
                        {
                            McpImportRawServer raw = Http("h", "https://h.example.com/mcp");
                            raw.Type = type;
                            MuxAssert.IsTrue(Map(raw).Importable, type);
                        }

                        McpImportRawServer sse = Http("e", "https://e.example.com/sse");
                        sse.Type = "sse";
                        MuxAssert.AreEqual(McpImportReasonCodes.SseUnsupported, Map(sse).ReasonCode, "sse");
                        McpImportRawServer ws = Http("w", "wss://w.example.com");
                        ws.Type = "websocket";
                        McpImportCandidate wsc = Map(ws);
                        MuxAssert.AreEqual(McpImportCandidateStatusEnum.Unsupported, wsc.Status, "unknown type");
                        MuxAssert.AreEqual(McpImportReasonCodes.UnknownTransport, wsc.ReasonCode, "unknown reason");
                        McpImportRawServer noCommand = new McpImportRawServer { Name = "n", Type = "stdio" };
                        MuxAssert.AreEqual(McpImportReasonCodes.Incomplete, Map(noCommand).ReasonCode, "stdio without a command");
                        MuxAssert.AreEqual(McpImportReasonCodes.Incomplete, Map(new McpImportRawServer { Name = "  " }).ReasonCode, "blank name");
                        MuxAssert.AreEqual(McpImportReasonCodes.Incomplete, Map(new McpImportRawServer { Name = "empty" }).ReasonCode, "nothing at all");
                    }),

                    Sync("CrossTransportWarnings", "Headers on stdio and env on http are reported as not imported", () =>
                    {
                        McpImportRawServer stdio = Stdio("s", "x");
                        stdio.Headers["X"] = "1";
                        MuxAssert.IsTrue(Map(stdio).Warnings.Any(w => w.Contains("headers", StringComparison.OrdinalIgnoreCase)), "headers on stdio");
                        McpImportRawServer http = Http("h", "https://h.example.com/mcp");
                        http.Env["A"] = "1";
                        MuxAssert.IsTrue(Map(http).Warnings.Any(w => w.Contains("Environment variables", StringComparison.Ordinal)), "env on http");
                    }),

                    Sync("Signature", "Signatures compare command plus arguments, or URL plus path, case-insensitively", () =>
                    {
                        McpServerConfig a = new McpServerConfig { Name = "a", Transport = McpTransportTypeEnum.Stdio, Command = " NPX ", Args = new List<string> { "-y", "pkg" } };
                        McpServerConfig b = new McpServerConfig { Name = "b", Transport = McpTransportTypeEnum.Stdio, Command = "npx", Args = new List<string> { "-y", "pkg" } };
                        McpServerConfig c = new McpServerConfig { Name = "c", Transport = McpTransportTypeEnum.Stdio, Command = "npx", Args = new List<string> { "-y", "other" } };
                        MuxAssert.AreEqual(McpImportServerMapper.Signature(a), McpImportServerMapper.Signature(b), "same");
                        MuxAssert.AreNotEqual(McpImportServerMapper.Signature(a), McpImportServerMapper.Signature(c), "different args");
                        McpServerConfig h1 = new McpServerConfig { Name = "h", Transport = McpTransportTypeEnum.Http, Url = "https://X.example.com/", McpPath = "/mcp" };
                        McpServerConfig h2 = new McpServerConfig { Name = "h2", Transport = McpTransportTypeEnum.Http, Url = "https://x.example.com", McpPath = "/MCP" };
                        MuxAssert.AreEqual(McpImportServerMapper.Signature(h1), McpImportServerMapper.Signature(h2), "same URL");
                        MuxAssert.AreEqual(string.Empty, McpImportServerMapper.Signature(new McpServerConfig { Name = "e", Transport = McpTransportTypeEnum.Stdio }), "no command");
                        MuxAssert.Throws<ArgumentNullException>(() => McpImportServerMapper.Signature(null!), "null");
                    }),

                    Sync("Keys", "Source keys, candidate ids, and selector matching", () =>
                    {
                        MuxAssert.AreEqual("cursor:user", McpImportKeys.SourceKey("cursor", McpImportScopeEnum.User), "user key");
                        MuxAssert.AreEqual("cursor:project:fs", McpImportKeys.CandidateId("cursor", McpImportScopeEnum.Project, "fs"), "id");
                        MuxAssert.IsTrue(McpImportKeys.Matches("cursor", "cursor", McpImportScopeEnum.User), "bare id means user");
                        MuxAssert.IsFalse(McpImportKeys.Matches("cursor", "cursor", McpImportScopeEnum.Project), "bare id never means project");
                        MuxAssert.IsTrue(McpImportKeys.Matches("Cursor:Project", "cursor", McpImportScopeEnum.Project), "explicit project, any case");
                        MuxAssert.IsFalse(McpImportKeys.Matches("vscode", "cursor", McpImportScopeEnum.User), "other tool");
                    }),
                });
        }

        private static McpImportRawServer Stdio(string name, string command)
        {
            return new McpImportRawServer { Name = name, Command = command };
        }

        private static McpImportRawServer Http(string name, string url)
        {
            return new McpImportRawServer { Name = name, Url = url, Type = "http" };
        }

        private static McpImportCandidate Map(McpImportRawServer raw)
        {
            McpImportEnvironment env = new McpImportEnvironment(McpImportPlatformEnum.Linux, "/home/u");
            IMcpImportSource source = new CursorImportSource();
            McpImportLocation location = new McpImportLocation(source.Id, "/home/u/.cursor/mcp.json", McpImportScopeEnum.User);
            return McpImportServerMapper.Map(raw, source, location, env);
        }

        private static TestCaseDescriptor Sync(string id, string name, Action body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, (CancellationToken ct) =>
            {
                body();
                return Task.CompletedTask;
            });
        }
    }
}

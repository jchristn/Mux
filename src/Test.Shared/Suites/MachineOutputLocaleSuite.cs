namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// JSON and JSONL output never follows the interface language (ENDPOINT_SYNC_PLAN.md task P4.2): the same command
    /// run with the <c>locale</c> setting at English, German, and the expanding pseudo-locale writes the same stdout,
    /// after only the values that change on every run (ids, timestamps, durations, paths) are masked.
    /// </summary>
    public static class MachineOutputLocaleSuite
    {
        private const string SuiteId = "MachineOutputLocale";

        private static readonly Regex _Volatile = new Regex(
            "(\"[A-Za-z]*(?:[Ii]d|At|Ms|[Tt]ime|[Tt]imestamp|[Dd]uration|[Ss]econds|[Pp]ath|[Dd]irectory|[Dd]ir|Utc)\"\\s*:\\s*)(\"(?:[^\"\\\\]|\\\\.)*\"|-?[0-9.eE+]+)",
            RegexOptions.Compiled);

        private static readonly string[] _Locales = new[] { "en", "de", "qps-ploc", "ar" };

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Machine output ignores the locale", new List<TestCaseDescriptor>
            {
                Same("PrintJson", "mux print --output-format json", (string config, string baseUrl) => PrintArgs(config, baseUrl, "json")),
                Same("PrintJsonl", "mux print --output-format jsonl", (string config, string baseUrl) => PrintArgs(config, baseUrl, "jsonl")),
                Same("EndpointListJson", "mux endpoint list --output-format json", (string config, string baseUrl) => new[] { "endpoint", "list", "--config-dir", config, "--output-format", "json" }),
                Same("EndpointShowJson", "mux endpoint show --output-format json", (string config, string baseUrl) => new[] { "endpoint", "show", "local", "--config-dir", config, "--output-format", "json" }),
                Same("ProbeMissingJson", "mux probe --output-format json for a missing endpoint (an error document)", (string config, string baseUrl) => new[] { "probe", "--config-dir", config, "--output-format", "json", "--endpoint", "missing-endpoint" }),
                Same("ProbeJson", "mux probe --output-format json against a live endpoint", (string config, string baseUrl) => new[] { "probe", "--config-dir", config, "--output-format", "json", "--base-url", baseUrl, "--model", "test-model", "--adapter-type", "openai-compatible" }),
                Same("SkillListJson", "mux skill list --output-format json", (string config, string baseUrl) => new[] { "skill", "list", "--config-dir", config, "--output-format", "json" }),
                Same("PluginListJson", "mux plugin list --output-format json", (string config, string baseUrl) => new[] { "plugin", "list", "--config-dir", config, "--output-format", "json" }),
            });
        }

        private static string[] PrintArgs(string config, string baseUrl, string format)
        {
            return new[] { "print", "--config-dir", config, "--output-format", format, "--yolo", "--base-url", baseUrl, "--model", "test-model", "--adapter-type", "openai-compatible", "locale test" };
        }

        private static TestCaseDescriptor Same(string id, string name, Func<string, string, string[]> args)
        {
            return new TestCaseDescriptor(SuiteId, id, name + " writes the same stdout in en, de, qps-ploc, and ar", (CancellationToken ct) =>
            {
                string? english = null;
                foreach (string locale in _Locales)
                {
                    string output = Run(locale, args);
                    if (english == null)
                    {
                        english = output;
                        MuxAssert.IsTrue(english.TrimStart().StartsWith("{", StringComparison.Ordinal) || english.TrimStart().StartsWith("[", StringComparison.Ordinal), id + " writes JSON: " + english);
                        continue;
                    }

                    MuxAssert.AreEqual(english, output, id + " under " + locale);
                }

                return Task.CompletedTask;
            });
        }

        private static string Run(string locale, Func<string, string, string[]> args)
        {
            string config = Path.Combine(Path.GetTempPath(), "mux_locale_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(config);
            try
            {
                File.WriteAllText(Path.Combine(config, "settings.json"), "{\"locale\":\"" + locale + "\"}");
                File.WriteAllText(Path.Combine(config, "endpoints.json"), "{\"endpoints\":[{\"name\":\"local\",\"adapterType\":\"openai-compatible\",\"baseUrl\":\"http://127.0.0.1:1/v1\",\"model\":\"model-a\",\"isDefault\":true}]}");
                using MockHttpServer server = new MockHttpServer();
                server.RegisterStreamingResponse("locale test", new List<string> { AgentTestHarness.BuildTextSseChunk("Answer text.") });
                server.Start();
                CliInvocationResult result = CliRunner.Invoke(args(config, server.BaseUrl));
                // JSON documents carry the path escaped (each Windows backslash doubled), so mask that form as well as the raw one.
                string escapedConfig = JsonEncodedText.Encode(config).ToString();
                string stdout = result.StdOut.Replace(escapedConfig, "<config>").Replace(config, "<config>").Replace(server.BaseUrl, "<base>");
                return _Volatile.Replace(stdout, "$1\"<v>\"");
            }
            finally
            {
                try
                {
                    Directory.Delete(config, true);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}

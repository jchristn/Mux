namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Runtime.InteropServices;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Interaction;
    using Mux.Core.Processes;
    using Mux.Core.Runs;
    using Mux.Core.Worktrees;

    /// <summary>
    /// Route contract fixtures for the runtime routes (authentication, chat, runs, processes, checkpoints, worktrees,
    /// context, trust, cloud, settings, usage, request history, audit): each builds one valid call to its operation.
    /// Runs and background processes are created in the hub's own registries, never by a model or a route. See
    /// <see cref="RouteContractFixtures"/>.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class RouteContractRuntimeFixtures
    {
        #region Public-Methods

        /// <summary>
        /// Add this class's fixtures.
        /// </summary>
        /// <param name="f">The fixtures by operation id.</param>
        public static void Add(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            AddAuthAndChat(f);
            AddRunsAndProcesses(f);
            AddWorkspace(f);
            AddAdministration(f);
        }

        #endregion

        #region Private-Methods

        private static RouteContractCall Call()
        {
            return new RouteContractCall();
        }

        private static string Q(string value)
        {
            return RouteContractContext.Quote(value);
        }

        private static void AddAuthAndChat(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["createAuthSession"] = (c, ct) => Task.FromResult(Call().WithBody("{\"apiKey\":" + Q(c.Hub.ApiKey) + "}"));
            f["chat"] = async (c, ct) => Call().WithBody(await ChatAsync(c, ct).ConfigureAwait(false));
            f["chatStream"] = async (c, ct) => Call().WithBody(await ChatAsync(c, ct).ConfigureAwait(false));
            f["cloudLogin"] = (c, ct) => Task.FromResult(Call().WithBody("{\"email\":\"dev@example.test\",\"password\":\"pw\",\"serverUrl\":" + Q(c.Cloud.Url) + ",\"machineName\":\"contract\"}"));
        }

        private static void AddRunsAndProcesses(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["getRun"] = (c, ct) => Task.FromResult(Call().Path("runId", Run(c).RunId));
            f["cancelRun"] = (c, ct) => Task.FromResult(Call().Path("runId", Run(c).RunId));
            f["answerRunQuestion"] = (c, ct) =>
            {
                RunHandle run = Run(c);
                string question = c.Unique("q");
                AskUserRequest request = new AskUserRequest { Question = "Which database?", Options = new List<AskUserOption> { new AskUserOption { Label = "postgres" } } };
                run.RegisterQuestion(question, request, 60);
                return Task.FromResult(Call().Path("runId", run.RunId).Path("questionId", question).WithBody("{\"answers\":[\"postgres\"]}"));
            };
            f["decideRunApproval"] = (c, ct) =>
            {
                RunHandle run = Run(c);
                string toolCall = c.Unique("call");
                run.RegisterApproval(toolCall);
                return Task.FromResult(Call().Path("runId", run.RunId).Path("toolCallId", toolCall).WithBody("{\"decision\":\"y\"}"));
            };
            f["steerRun"] = (c, ct) =>
            {
                RunHandle run = Run(c);
                run.Steering ??= new Mux.Core.Jobs.SteeringInbox();
                return Task.FromResult(Call().Path("runId", run.RunId).WithBody("{\"text\":\"Use the v2 client.\"}"));
            };

            f["getProcess"] = (c, ct) => Task.FromResult(Call().Path("id", Process(c).Id));
            f["getProcessOutput"] = (c, ct) => Task.FromResult(Call().Path("id", Process(c).Id));
            f["stopProcess"] = (c, ct) => Task.FromResult(Call().Path("id", Process(c).Id));
        }

        private static void AddWorkspace(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["getCheckpointStatus"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["undoCheckpoint"] = (c, ct) => Task.FromResult(Call().WithBody("{\"workingDirectory\":" + Q(c.Workspace) + "}"));
            f["redoCheckpoint"] = (c, ct) => Task.FromResult(Call().WithBody("{\"workingDirectory\":" + Q(c.Workspace) + "}"));

            f["listWorktrees"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["pruneWorktrees"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["getWorktree"] = async (c, ct) => Call().Path("name", await WorktreeAsync(c, ct).ConfigureAwait(false)).WithQuery(c.WorkspaceQuery);
            f["removeWorktree"] = async (c, ct) => Call().Path("name", await WorktreeAsync(c, ct).ConfigureAwait(false)).WithQuery(c.WorkspaceQuery + "&force=true");

            f["buildFileContext"] = (c, ct) => Task.FromResult(Call().WithBody("{\"path\":\"src/big.cs\",\"content\":\"class Big\\n{\\n    int A;\\n}\\n\",\"mode\":\"truncate\"}"));
            f["getProjectInstructions"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["completeFileMentions"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery + "&prefix=READ"));

            f["getTrust"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["setTrust"] = (c, ct) => Task.FromResult(Call().WithBody("{\"workingDirectory\":" + Q(c.Workspace) + ",\"level\":\"all\"}"));
            f["getApprovalRules"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["putApprovalRules"] = (c, ct) => Task.FromResult(Call().WithBody("{\"rules\":[{\"tool\":\"run_process\",\"pattern\":\"dotnet test *\",\"action\":\"allow\"}]}"));
            f["getRoutingSettings"] = (c, ct) => Task.FromResult(Call());
            f["putRoutingSettings"] = (c, ct) => Task.FromResult(Call().WithBody("{\"activeProfile\":\"frugal\",\"profiles\":[{\"name\":\"frugal\",\"rules\":[{\"when\":{\"callKind\":\"compaction\"},\"endpoint\":\"haiku\"},{\"endpoint\":\"sonnet\"}]}]}"));
        }

        private static void AddAdministration(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["putSettings"] = async (c, ct) => Call().WithBody((await c.SendAsync(HttpMethod.Get, "/settings", null, ct).ConfigureAwait(false)).GetRawText());
            f["patchSettings"] = (c, ct) => Task.FromResult(Call().WithBody("{\"rest\":{\"requestHistory\":{\"retentionDays\":14}}}"));

            f["deleteUsageEvents"] = (c, ct) => Task.FromResult(Call().WithQuery("range=all"));
            f["deleteUsageEvent"] = async (c, ct) =>
            {
                // A /chat call that names its conversation records one usage event (the recorder drops events without one).
                await c.SendAsync(HttpMethod.Post, "/chat", await ChatAsync(c, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    // The recorder drains to the store in the background.
                    JsonElement page = await c.SendAsync(HttpMethod.Get, "/usage/events?range=all", null, ct).ConfigureAwait(false);
                    if (page.GetProperty("items").GetArrayLength() > 0) break;
                    await Task.Delay(50, ct).ConfigureAwait(false);
                }

                return Call().Path("id", await FirstIdAsync(c, "/usage/events?range=all", ct).ConfigureAwait(false));
            };

            f["deleteRequestHistory"] = (c, ct) => Task.FromResult(Call().WithQuery("olderThanUtc=2100-01-01T00:00:00Z"));
            f["getRequestHistoryEntry"] = async (c, ct) => Call().Path("id", await FirstIdAsync(c, "/request-history", ct).ConfigureAwait(false));
            f["deleteRequestHistoryEntry"] = async (c, ct) => Call().Path("id", await FirstIdAsync(c, "/request-history", ct).ConfigureAwait(false));

            f["deleteAudit"] = (c, ct) => Task.FromResult(Call().WithQuery("olderThanUtc=2100-01-01T00:00:00Z"));
            f["getAuditRecord"] = async (c, ct) => Call().Path("id", await AuditIdAsync(c, ct).ConfigureAwait(false));
            f["deleteAuditRecord"] = async (c, ct) => Call().Path("id", await AuditIdAsync(c, ct).ConfigureAwait(false));
        }

        private static async Task<string> ChatAsync(RouteContractContext c, CancellationToken ct)
        {
            string endpoint = await c.EndpointNameAsync(ct).ConfigureAwait(false);
            return "{\"endpoint\":" + Q(endpoint) + ",\"id\":" + Q(c.Unique("ses_contract")) + ",\"workingDirectory\":" + Q(c.Workspace) + ",\"messages\":[{\"role\":\"user\",\"content\":\"Say hello.\"}]}";
        }

        private static RunHandle Run(RouteContractContext c)
        {
            return c.Hub.Server.Runs.Create(c.Unique("run_contract"), c.Unique("ses_contract"), "contract", "gpt-4o", CancellationToken.None);
        }

        private static BackgroundProcessInfo Process(RouteContractContext c)
        {
            string command = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ping -n 30 127.0.0.1" : "sleep 30";
            return c.Hub.Server.Processes.Start(command, c.Workspace, c.Unique("contract"));
        }

        private static async Task<string> WorktreeAsync(RouteContractContext c, CancellationToken ct)
        {
            if (!c.WorkspaceIsGit) throw new AssertionFailedException("git is required for the worktree routes");
            WorktreeLease lease = await new WorktreeManager().CreateAsync(c.Workspace, "job", c.Unique("contract"), ct).ConfigureAwait(false);
            return lease.Name;
        }

        private static async Task<string> AuditIdAsync(RouteContractContext c, CancellationToken ct)
        {
            await c.SendAsync(HttpMethod.Patch, "/settings", "{\"rest\":{\"requestHistory\":{\"retentionDays\":15}}}", ct).ConfigureAwait(false);
            return await FirstIdAsync(c, "/audit", ct).ConfigureAwait(false);
        }

        private static async Task<string> FirstIdAsync(RouteContractContext c, string collection, CancellationToken ct)
        {
            JsonElement page = await c.SendAsync(HttpMethod.Get, collection, null, ct).ConfigureAwait(false);
            foreach (JsonElement item in page.GetProperty("items").EnumerateArray())
            {
                JsonElement id = item.GetProperty("id");
                return id.ValueKind == JsonValueKind.Number ? id.GetRawText() : id.GetString() ?? String.Empty;
            }

            throw new AssertionFailedException(collection + " listed nothing to address");
        }

        #endregion
    }
}

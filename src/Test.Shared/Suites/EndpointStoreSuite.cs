namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// <see cref="EndpointStore"/>: ids (minted, re-minted, kept across renames and downgrades), the cross-process lock,
    /// atomic writes, and tolerance of fields from other versions (ENDPOINT_SYNC_PLAN.md section 12.2).
    /// </summary>
    public static class EndpointStoreSuite
    {
        private const string SuiteId = "EndpointStore";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            string? host = EndpointStoreChild.FindHost();
            string? noHost = host == null ? "Test.Automated is not built, so there is no second process to run" : null;
            return new TestSuiteDescriptor(SuiteId, "Endpoint store", new List<TestCaseDescriptor>
            {
                InDir("MintsMissingIds", "Loading a file without ids gives every endpoint an ep_ id and saves it", (string dir, CancellationToken ct) =>
                {
                    File.WriteAllText(Path.Combine(dir, EndpointStore.FileName), "{\"endpoints\":[{\"name\":\"a\",\"model\":\"m\"},{\"name\":\"b\",\"model\":\"m\"}]}");
                    List<EndpointConfig> loaded = new EndpointStore(dir).Load();
                    MuxAssert.IsTrue(loaded.All(e => e.Id != null && e.Id.StartsWith("ep_", StringComparison.Ordinal)), "every endpoint has an ep_ id");
                    MuxAssert.AreEqual(2, loaded.Select(e => e.Id).Distinct().Count(), "the ids differ");
                    List<string?> again = new EndpointStore(dir).Load().Select(e => e.Id).ToList();
                    MuxAssert.IsTrue(loaded.Select(e => e.Id).SequenceEqual(again), "the ids were saved, so the next load sees the same ones");
                    MuxAssert.Contains("\"id\"", File.ReadAllText(Path.Combine(dir, EndpointStore.FileName)), "the file holds the ids");
                    MuxAssert.IsFalse(File.ReadAllText(Path.Combine(dir, EndpointStore.FileName)).Contains("contextWindow", StringComparison.Ordinal), "only the ids are added (a default left out stays out)");
                    MuxAssert.AreEqual("default", again.Count == 2 ? new EndpointStore(dir).Load()[0].ContextWindowSource : string.Empty, "so the context window source stays default");
                    return Task.CompletedTask;
                }),

                InDir("ReMintsDuplicatedId", "Of two endpoints with the same id, the first keeps it and the later gets a new one", (string dir, CancellationToken ct) =>
                {
                    File.WriteAllText(Path.Combine(dir, EndpointStore.FileName), "{\"endpoints\":[{\"id\":\"ep_same\",\"name\":\"a\",\"model\":\"m\"},{\"id\":\"ep_same\",\"name\":\"b\",\"model\":\"m\"}]}");
                    List<EndpointConfig> loaded = new EndpointStore(dir).Load();
                    MuxAssert.AreEqual("ep_same", loaded[0].Id, "the first keeps its id");
                    MuxAssert.IsTrue(loaded[1].Id != "ep_same" && loaded[1].Id!.StartsWith("ep_", StringComparison.Ordinal), "the later is re-minted");

                    List<EndpointConfig> saved = new EndpointStore(dir).Save(new List<EndpointConfig> { loaded[0], loaded[0].Clone() });
                    MuxAssert.AreNotEqual(saved[0].Id, saved[1].Id, "a whole-list save re-mints a repeated id too");
                    return Task.CompletedTask;
                }),

                InDir("IdsSurviveRename", "A rename keeps the id, through the mutations and through a whole-list save", (string dir, CancellationToken ct) =>
                {
                    EndpointStore store = new EndpointStore(dir);
                    string id = new EndpointMutations(store, EndpointChangeOriginEnum.Local).Add(Endpoint("before")).EndpointIds[0];
                    new EndpointMutations(store, EndpointChangeOriginEnum.Local).Rename(id, "after");
                    MuxAssert.AreEqual(id, store.Load().Single(e => e.Name == "after").Id, "renamed through the mutations");

                    List<EndpointConfig> list = store.Load();
                    list[0].Name = "again";
                    store.Save(list);
                    MuxAssert.AreEqual(id, store.Load().Single(e => e.Name == "again").Id, "renamed through a whole-list save");
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "CrossProcessLock", "Two processes adding 100 endpoints each, interleaved, lose none of the 200", async (CancellationToken ct) =>
                {
                    await WithDirAsync(async (string dir) =>
                    {
                        using (Process first = EndpointStoreChild.Start(host!, dir, "one-", 100))
                        using (Process second = EndpointStoreChild.Start(host!, dir, "two-", 100))
                        {
                            await WaitAsync(first, ct).ConfigureAwait(false);
                            await WaitAsync(second, ct).ConfigureAwait(false);
                        }

                        List<EndpointConfig> loaded = new EndpointStore(dir).Load();
                        MuxAssert.AreEqual(200, loaded.Count, "every write survived");
                        MuxAssert.AreEqual(200, loaded.Select(e => e.Id).Distinct().Count(), "every id is unique");
                        MuxAssert.AreEqual(1, loaded.Count(e => e.IsDefault), "one default");
                        MuxAssert.IsTrue(File.Exists(Path.Combine(dir, EndpointsFileLock.FileName)), "the lock file stays in place");
                    }).ConfigureAwait(false);
                }, skipReason: noHost),

                new TestCaseDescriptor(SuiteId, "AtomicWriteSurvivesKill", "A process killed while saving in a loop leaves a file that parses, and the lock free", async (CancellationToken ct) =>
                {
                    await WithDirAsync(async (string dir) =>
                    {
                        string path = Path.Combine(dir, EndpointStore.FileName);
                        using (Process child = EndpointStoreChild.Start(host!, dir, "k-", 0))
                        {
                            Stopwatch waited = Stopwatch.StartNew();
                            while (File.ReadAllText(path).Length < 2000 && waited.Elapsed < TimeSpan.FromSeconds(30) && !child.HasExited)
                            {
                                await Task.Delay(20, ct).ConfigureAwait(false);
                            }

                            child.Kill(true);
                            await WaitAsync(child, ct).ConfigureAwait(false);
                        }

                        EndpointStore store = new EndpointStore(dir) { LockTimeout = TimeSpan.FromSeconds(5) };
                        int count = store.Load().Count;
                        MuxAssert.IsTrue(count > 0, "the child saved before it was killed (" + count + ")");
                        MuxAssert.IsNotNull(JsonNode.Parse(File.ReadAllText(path)), "the file parses");
                        new EndpointMutations(store, EndpointChangeOriginEnum.Local).Add(Endpoint("after-kill"));
                        MuxAssert.AreEqual(count + 1, store.Load().Count, "the lock was released with the process");
                    }).ConfigureAwait(false);
                }, skipReason: noHost),

                InDir("UnknownPropertiesTolerated", "Fields from a newer version, on an endpoint and at the top level, survive a load and save", (string dir, CancellationToken ct) =>
                {
                    string path = Path.Combine(dir, EndpointStore.FileName);
                    File.WriteAllText(path, "{\"futureTop\":{\"x\":1},\"endpoints\":[{\"id\":\"ep_a\",\"name\":\"a\",\"model\":\"m\",\"futureField\":\"kept\",\"futureObject\":{\"n\":[1,2]}}]}");
                    EndpointStore store = new EndpointStore(dir);
                    new EndpointMutations(store, EndpointChangeOriginEnum.Local).SetThinking("ep_a", true);
                    JsonNode saved = JsonNode.Parse(File.ReadAllText(path))!;
                    MuxAssert.AreEqual(1, (int)saved["futureTop"]!["x"]!, "the top-level field is kept");
                    MuxAssert.AreEqual("kept", (string)saved["endpoints"]![0]!["futureField"]!, "the endpoint field is kept");
                    MuxAssert.AreEqual(2, (int)saved["endpoints"]![0]!["futureObject"]!["n"]![1]!, "a nested object is kept");
                    MuxAssert.IsTrue((bool)saved["endpoints"]![0]!["showThinking"]!, "the change was made");
                    return Task.CompletedTask;
                }),

                InDir("DowngradeDroppedIdsRelinkByName", "When an older version rewrites the file without ids, each endpoint gets its old id back by name", (string dir, CancellationToken ct) =>
                {
                    EndpointStore store = new EndpointStore(dir);
                    EndpointMutations mutations = new EndpointMutations(store, EndpointChangeOriginEnum.Local);
                    string a = mutations.Add(Endpoint("alpha")).EndpointIds[0];
                    string b = mutations.Add(Endpoint("Beta")).EndpointIds[0];

                    // An older mux saves the list back without the id field (and in another order).
                    File.WriteAllText(store.FilePath, "{\"endpoints\":[{\"name\":\"beta\",\"model\":\"m\"},{\"name\":\"alpha\",\"model\":\"m\",\"isDefault\":true},{\"name\":\"new\",\"model\":\"m\"}]}");
                    List<EndpointConfig> loaded = store.Load();
                    MuxAssert.AreEqual(a, loaded.Single(e => e.Name == "alpha").Id, "alpha has its id back");
                    MuxAssert.AreEqual(b, loaded.Single(e => e.Name == "beta").Id, "beta has its id back (names compare case-insensitively)");
                    string? fresh = loaded.Single(e => e.Name == "new").Id;
                    MuxAssert.IsTrue(fresh != a && fresh != b && fresh!.StartsWith("ep_", StringComparison.Ordinal), "an endpoint added by the older version gets a new id");
                    return Task.CompletedTask;
                }),

                InDir("IfMatchMismatch412", "A change carrying a stale revision is refused and writes nothing", (string dir, CancellationToken ct) =>
                {
                    EndpointStore store = new EndpointStore(dir);
                    EndpointMutations mutations = new EndpointMutations(store, EndpointChangeOriginEnum.Rest);
                    string id = mutations.Add(Endpoint("e")).EndpointIds[0];
                    string seen = EndpointFields.Revision(store.Load().Single());
                    mutations.Patch(id, new EndpointPatch().Set("model", "changed-elsewhere"), seen);
                    string written = File.ReadAllText(store.FilePath);

                    MuxAssert.Throws<EndpointPreconditionFailedException>(() => mutations.Patch(id, new EndpointPatch().Set("model", "mine"), seen), "the stale patch is refused");
                    MuxAssert.Throws<EndpointPreconditionFailedException>(() => mutations.Delete(id, seen), "the stale delete is refused");
                    MuxAssert.AreEqual(written, File.ReadAllText(store.FilePath), "nothing was written");
                    string current = EndpointFields.Revision(store.Load().Single());
                    mutations.Patch(id, new EndpointPatch().Set("model", "mine"), "\"" + current + "\"");
                    MuxAssert.AreEqual("mine", store.Load().Single().Model, "the current revision (quoted, as an HTTP ETag) is accepted");
                    return Task.CompletedTask;
                })
            });
        }

        internal static EndpointConfig Endpoint(string name)
        {
            return new EndpointConfig { Name = name, AdapterType = AdapterTypeEnum.Ollama, Model = "m" };
        }

        internal static TestCaseDescriptor InDir(string suiteId, string caseId, string displayName, Func<string, CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(suiteId, caseId, displayName, (CancellationToken ct) => WithDirAsync((string dir) => body(dir, ct)));
        }

        private static TestCaseDescriptor InDir(string caseId, string displayName, Func<string, CancellationToken, Task> body)
        {
            return InDir(SuiteId, caseId, displayName, body);
        }

        private static async Task WithDirAsync(Func<string, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux_epstore_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);

            // An empty list, so the store does not seed the default ollama-local endpoint into a fresh directory.
            File.WriteAllText(Path.Combine(dir, EndpointStore.FileName), "{\"endpoints\":[]}");
            try
            {
                await body(dir).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (IOException)
                {
                }
            }
        }

        private static async Task WaitAsync(Process process, CancellationToken ct)
        {
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(2));
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }

            if (process.ExitCode != 0 && process.ExitCode != 137 && process.ExitCode != -1)
            {
                string error = await process.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
                MuxAssert.Fail("the child exited " + process.ExitCode + ": " + error);
            }
        }
    }
}

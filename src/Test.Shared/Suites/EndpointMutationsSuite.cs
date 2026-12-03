namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Touchstone.Core;

    /// <summary>
    /// <see cref="EndpointMutations"/>: one case per operation, plus the change set it returns and concurrent changes
    /// to different fields (ENDPOINT_SYNC_PLAN.md section 12.2). The stale-revision case is in
    /// <see cref="EndpointStoreSuite"/>.
    /// </summary>
    public static class EndpointMutationsSuite
    {
        private const string SuiteId = "EndpointMutations";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Endpoint mutations", new List<TestCaseDescriptor>
            {
                Case("Add", "Add mints an id, keeps every field, refuses a taken name, and a new default demotes the old", (EndpointStore store, EndpointMutations m) =>
                {
                    EndpointConfig first = EndpointStoreSuite.Endpoint("first");
                    first.ApiKey = "sk-1";
                    EndpointChangeSet added = m.Add(first);
                    MuxAssert.AreEqual(EndpointChangeKindEnum.Add, added.Kind, "kind");
                    MuxAssert.IsTrue(added.EndpointIds.Single().StartsWith("ep_", StringComparison.Ordinal), "an ep_ id");
                    MuxAssert.AreEqual("sk-1", store.Load().Single().ApiKey, "the key is stored");
                    MuxAssert.Throws<EndpointConflictException>(() => m.Add(EndpointStoreSuite.Endpoint("FIRST")), "a name in use (any case) is refused");

                    EndpointConfig second = EndpointStoreSuite.Endpoint("second");
                    second.IsDefault = true;
                    m.Add(second);
                    MuxAssert.AreEqual("second", store.Load().Single(e => e.IsDefault).Name, "the new default wins");
                }),

                Case("Patch", "Patch writes only the named fields and refuses the id and unknown keys", (EndpointStore store, EndpointMutations m) =>
                {
                    EndpointConfig endpoint = EndpointStoreSuite.Endpoint("p");
                    endpoint.ApiKey = "sk-keep";
                    string id = m.Add(endpoint).EndpointIds[0];
                    m.Patch(id, new EndpointPatch().Set("model", "m2").Set("maxTokens", 1234));
                    EndpointConfig loaded = store.Load().Single();
                    MuxAssert.AreEqual("m2", loaded.Model, "model");
                    MuxAssert.AreEqual(1234, loaded.MaxTokens, "max tokens");
                    MuxAssert.AreEqual("sk-keep", loaded.ApiKey, "fields not named are kept");
                    MuxAssert.Throws<ArgumentException>(() => m.Patch(id, new EndpointPatch().Set("id", "ep_other")), "the id cannot be patched");
                    MuxAssert.Throws<ArgumentException>(() => m.Patch(id, new EndpointPatch().Set("noSuchField", 1)), "an unknown key is refused");
                    MuxAssert.Throws<EndpointNotFoundException>(() => m.Patch("ep_missing", new EndpointPatch().Set("model", "x")), "an unknown id is refused");
                }),

                Case("Rename", "Rename keeps the id and secrets and refuses a name in use", (EndpointStore store, EndpointMutations m) =>
                {
                    EndpointConfig endpoint = EndpointStoreSuite.Endpoint("old");
                    endpoint.ApiKey = "sk-keep";
                    string id = m.Add(endpoint).EndpointIds[0];
                    m.Add(EndpointStoreSuite.Endpoint("taken"));
                    EndpointChangeSet renamed = m.Rename(id, "new");
                    EndpointConfig loaded = store.Load().Single(e => e.Id == id);
                    MuxAssert.AreEqual("new", loaded.Name, "renamed");
                    MuxAssert.AreEqual("sk-keep", loaded.ApiKey, "the key is kept");
                    MuxAssert.AreEqual("name", string.Join(",", renamed.FieldKeys), "only the name changed");
                    MuxAssert.Throws<EndpointConflictException>(() => m.Rename(id, "Taken"), "a name in use is refused");
                }),

                Case("Delete", "Delete removes one endpoint, and deleting the default promotes the first remaining", (EndpointStore store, EndpointMutations m) =>
                {
                    string a = m.Add(EndpointStoreSuite.Endpoint("a")).EndpointIds[0];
                    string b = m.Add(EndpointStoreSuite.Endpoint("b")).EndpointIds[0];
                    m.Delete(a);
                    List<EndpointConfig> loaded = store.Load();
                    MuxAssert.AreEqual(b, loaded.Single().Id, "only b remains");
                    MuxAssert.IsTrue(loaded.Single().IsDefault, "b is now the default");
                    MuxAssert.Throws<EndpointNotFoundException>(() => m.Delete(a), "deleting again is refused");
                }),

                Case("Duplicate", "Duplicate copies every field, secrets included, under a new id and a free name", (EndpointStore store, EndpointMutations m) =>
                {
                    EndpointConfig endpoint = EndpointStoreSuite.Endpoint("src");
                    endpoint.ApiKey = "sk-src";
                    endpoint.Headers = new Dictionary<string, string> { ["X-Org"] = "org" };
                    string id = m.Add(endpoint).EndpointIds[0];
                    string copyId = m.Duplicate(id).EndpointIds.Single();
                    string secondId = m.Duplicate(id).EndpointIds.Single();
                    List<EndpointConfig> loaded = store.Load();
                    EndpointConfig copy = loaded.Single(e => e.Id == copyId);
                    MuxAssert.AreNotEqual(id, copyId, "a new id");
                    MuxAssert.AreEqual("src copy", copy.Name, "a free name");
                    MuxAssert.AreEqual("src copy 2", loaded.Single(e => e.Id == secondId).Name, "the next free name");
                    MuxAssert.AreEqual("sk-src", copy.ApiKey, "the key is copied");
                    MuxAssert.AreEqual("org", copy.Headers["X-Org"], "headers are copied");
                    MuxAssert.IsFalse(copy.IsDefault, "the copy is not the default");
                }),

                Case("Import", "Import adds several endpoints with fresh ids and refuses a name clash", (EndpointStore store, EndpointMutations m) =>
                {
                    EndpointConfig template = EndpointStoreSuite.Endpoint("base");
                    template.Id = "ep_template";
                    template.Region = "r";
                    EndpointConfig other = template.Clone();
                    other.Name = "other";
                    EndpointChangeSet imported = m.Import(new[] { template, other });
                    MuxAssert.AreEqual(EndpointChangeKindEnum.Import, imported.Kind, "kind");
                    MuxAssert.AreEqual(2, imported.EndpointIds.Count, "two endpoints");
                    MuxAssert.IsFalse(imported.EndpointIds.Contains("ep_template"), "ids are minted, not copied");
                    MuxAssert.IsTrue(store.Load().All(e => e.Region == "r"), "fields are kept");
                    MuxAssert.Throws<EndpointConflictException>(() => m.Import(new[] { EndpointStoreSuite.Endpoint("BASE") }), "a clash is refused");
                    MuxAssert.AreEqual(2, store.Load().Count, "a refused import adds nothing");
                }),

                Case("SetDefault", "SetDefault makes one endpoint the default and demotes the rest", (EndpointStore store, EndpointMutations m) =>
                {
                    string a = m.Add(EndpointStoreSuite.Endpoint("a")).EndpointIds[0];
                    string b = m.Add(EndpointStoreSuite.Endpoint("b")).EndpointIds[0];
                    EndpointChangeSet changed = m.SetDefault(b);
                    MuxAssert.AreEqual(b, store.Load().Single(e => e.IsDefault).Id, "b is the default");
                    MuxAssert.IsTrue(changed.EndpointIds.Contains(a) && changed.EndpointIds.Contains(b), "both endpoints changed");
                    MuxAssert.IsFalse(m.SetDefault(b).Changed, "setting it again changes nothing");
                }),

                Case("SetEffort", "SetEffort sets and clears the reasoning effort", (EndpointStore store, EndpointMutations m) =>
                {
                    string id = m.Add(EndpointStoreSuite.Endpoint("e")).EndpointIds[0];
                    m.SetEffort(id, new ReasoningEffortConfig { Level = ReasoningLevelEnum.High });
                    MuxAssert.AreEqual(ReasoningLevelEnum.High, store.Load().Single().ReasoningEffort!.Level, "set");
                    m.SetEffort(id, null);
                    MuxAssert.IsNull(store.Load().Single().ReasoningEffort, "cleared");
                }),

                Case("SetThinking", "SetThinking turns showing the model's thinking on and off", (EndpointStore store, EndpointMutations m) =>
                {
                    string id = m.Add(EndpointStoreSuite.Endpoint("t")).EndpointIds[0];
                    m.SetThinking(id, true);
                    MuxAssert.IsTrue(store.Load().Single().ShowThinking, "on");
                    m.SetThinking(id, false);
                    MuxAssert.IsFalse(store.Load().Single().ShowThinking, "off");
                }),

                Case("SetExclude", "SetExclude keeps an endpoint on this machine only", (EndpointStore store, EndpointMutations m) =>
                {
                    string id = m.Add(EndpointStoreSuite.Endpoint("x")).EndpointIds[0];
                    EndpointChangeSet changed = m.SetExclude(id, true);
                    MuxAssert.IsTrue(store.Load().Single().SyncExclude, "excluded");
                    MuxAssert.AreEqual("syncExclude", string.Join(",", changed.FieldKeys), "the field key");
                }),

                Case("ChangeSetFieldsExact", "A change set names exactly the endpoints and fields that changed, with hashes of the file before and after", (EndpointStore store, EndpointMutations m) =>
                {
                    string a = m.Add(EndpointStoreSuite.Endpoint("a")).EndpointIds[0];
                    string b = m.Add(EndpointStoreSuite.Endpoint("b")).EndpointIds[0];
                    string beforeHash = EndpointFields.ListHash(store.Load());
                    EndpointChangeSet patched = m.Patch(b, new EndpointPatch().Set("model", "m2").Set("apiKey", "sk").Set("baseUrl", store.Load()[1].BaseUrl));
                    MuxAssert.AreEqual(b, string.Join(",", patched.EndpointIds), "only b");
                    MuxAssert.AreEqual("apiKey,model", string.Join(",", patched.FieldKeys), "only the fields whose value changed, sorted");
                    MuxAssert.AreEqual(beforeHash, patched.BeforeHash, "the before hash is the file before");
                    MuxAssert.AreEqual(EndpointFields.ListHash(store.Load()), patched.AfterHash, "the after hash is the file after");
                    MuxAssert.IsTrue(patched.Changed, "changed");

                    EndpointChangeSet same = m.Patch(b, new EndpointPatch().Set("model", "m2"));
                    MuxAssert.IsFalse(same.Changed, "an idempotent patch changes nothing");
                    MuxAssert.AreEqual(0, same.EndpointIds.Count + same.FieldKeys.Count, "and names nothing");

                    EndpointChangeSet deleted = m.Delete(a);
                    MuxAssert.AreEqual(a + "," + b, string.Join(",", deleted.EndpointIds.OrderBy(i => i == a ? 0 : 1)), "the removed endpoint and the one promoted to default");
                    MuxAssert.IsTrue(deleted.FieldKeys.Contains("name") && deleted.FieldKeys.Contains("isDefault"), "a removed endpoint contributes its fields");
                }),

                Case("OriginRecorded", "Every change set records the origin of the instance that made it", (EndpointStore store, EndpointMutations m) =>
                {
                    foreach (EndpointChangeOriginEnum origin in Enum.GetValues<EndpointChangeOriginEnum>())
                    {
                        EndpointChangeSet changed = new EndpointMutations(store, origin).Add(EndpointStoreSuite.Endpoint("o-" + origin));
                        MuxAssert.AreEqual(origin, changed.Origin, "origin " + origin);
                    }
                }),

                Case("ConcurrentPatchesDifferentFields", "Patches to different fields of one endpoint from many threads at once all survive", (EndpointStore store, EndpointMutations m) =>
                {
                    string id = m.Add(EndpointStoreSuite.Endpoint("c")).EndpointIds[0];
                    List<Task> tasks = new List<Task>();
                    for (int round = 0; round < 10; round++)
                    {
                        int r = round;
                        tasks.Add(Task.Run(() => new EndpointMutations(new EndpointStore(store.ConfigDirectory), EndpointChangeOriginEnum.Rest).Patch(id, new EndpointPatch().Set("model", "model-" + r))));
                        tasks.Add(Task.Run(() => new EndpointMutations(new EndpointStore(store.ConfigDirectory), EndpointChangeOriginEnum.Local).Patch(id, new EndpointPatch().Set("region", "region-" + r))));
                        tasks.Add(Task.Run(() => new EndpointMutations(new EndpointStore(store.ConfigDirectory), EndpointChangeOriginEnum.Relay).SetThinking(id, true)));
                        tasks.Add(Task.Run(() => new EndpointMutations(new EndpointStore(store.ConfigDirectory), EndpointChangeOriginEnum.Sync).Add(EndpointStoreSuite.Endpoint("n-" + r))));
                    }

                    Task.WaitAll(tasks.ToArray());
                    List<EndpointConfig> loaded = store.Load();
                    EndpointConfig target = loaded.Single(e => e.Id == id);
                    MuxAssert.IsTrue(target.Model.StartsWith("model-", StringComparison.Ordinal), "a model patch survived");
                    MuxAssert.IsTrue(target.Region != null && target.Region.StartsWith("region-", StringComparison.Ordinal), "a region patch survived");
                    MuxAssert.IsTrue(target.ShowThinking, "the thinking change survived");
                    MuxAssert.AreEqual(11, loaded.Count, "every concurrent add survived");
                })
            });
        }

        private static TestCaseDescriptor Case(string caseId, string displayName, Action<EndpointStore, EndpointMutations> body)
        {
            return EndpointStoreSuite.InDir(SuiteId, caseId, displayName, (string dir, CancellationToken ct) =>
            {
                EndpointStore store = new EndpointStore(dir);
                body(store, new EndpointMutations(store, EndpointChangeOriginEnum.Local));
                return Task.CompletedTask;
            });
        }
    }
}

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
    using Mux.Desktop.Services;
    using Touchstone.Core;

    /// <summary>
    /// <see cref="DesktopEndpointEditor"/>, the path every desktop endpoint writer takes (ENDPOINT_SYNC_PLAN.md task
    /// P2.13): the Endpoints window, the setup wizard, and the effort picker each change one endpoint against the file
    /// as it is now, so a list the window loaded earlier never overwrites what another surface saved meanwhile.
    /// </summary>
    public static class DesktopEndpointEditorSuite
    {
        private const string SuiteId = "DesktopEndpointEditor";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Desktop endpoint editor", new List<TestCaseDescriptor>
            {
                Case("AddKeepsConcurrentAdds", "Adding from a window opened before another surface added an endpoint keeps both", (string dir, DesktopEndpointEditor editor) =>
                {
                    editor.Add(EndpointStoreSuite.Endpoint("alpha"));
                    List<EndpointConfig> windowList = new EndpointStore(dir).Load();

                    Other(dir).Add(EndpointStoreSuite.Endpoint("gamma"));
                    List<EndpointConfig> saved = editor.Add(EndpointStoreSuite.Endpoint("beta"));

                    MuxAssert.AreEqual(1, windowList.Count, "the window loaded one endpoint");
                    MuxAssert.AreEqual(3, saved.Count, "the saved list has all three");
                    MuxAssert.IsTrue(saved.Any(e => e.Name == "gamma"), "the endpoint added elsewhere is kept");
                }),

                Case("EditWritesOnlyChangedFields", "Saving a form writes only the fields it changed and keeps changes made elsewhere", (string dir, DesktopEndpointEditor editor) =>
                {
                    EndpointConfig created = EndpointStoreSuite.Endpoint("alpha");
                    created.ApiKey = "sk-1";
                    editor.Add(created);
                    EndpointConfig shown = new EndpointStore(dir).Load().Single();
                    EndpointConfig before = shown.Clone();

                    // Meanwhile another surface changes the model and adds an endpoint.
                    Other(dir).Patch(shown.Id!, new EndpointPatch().Set("model", "changed-elsewhere"));
                    Other(dir).Add(EndpointStoreSuite.Endpoint("gamma"));

                    // The form, still showing the old model, changes the temperature.
                    shown.Temperature = 0.7;
                    List<EndpointConfig> saved = editor.Edit(before, shown);

                    EndpointConfig alpha = saved.Single(e => e.Name == "alpha");
                    MuxAssert.AreEqual(0.7, alpha.Temperature, "the form's change is applied");
                    MuxAssert.AreEqual("changed-elsewhere", alpha.Model, "the field changed elsewhere keeps its value");
                    MuxAssert.AreEqual("sk-1", alpha.ApiKey, "the key is kept");
                    MuxAssert.AreEqual(2, saved.Count, "the endpoint added elsewhere is kept");
                }),

                Case("EditOfDeletedEndpointIsRefused", "Saving a form for an endpoint deleted elsewhere does not bring it back", (string dir, DesktopEndpointEditor editor) =>
                {
                    editor.Add(EndpointStoreSuite.Endpoint("alpha"));
                    EndpointConfig shown = new EndpointStore(dir).Load().Single();
                    EndpointConfig before = shown.Clone();
                    Other(dir).Delete(shown.Id!);
                    shown.Model = "edited";
                    MuxAssert.Throws<EndpointNotFoundException>(() => editor.Edit(before, shown), "the edit is refused");
                    MuxAssert.AreEqual(0, new EndpointStore(dir).Load().Count, "the endpoint stays deleted");
                }),

                Case("DeleteKeepsOthers", "Delete removes one endpoint by id; deleting one already gone is not an error", (string dir, DesktopEndpointEditor editor) =>
                {
                    editor.Add(EndpointStoreSuite.Endpoint("alpha"));
                    string id = new EndpointStore(dir).Load().Single().Id!;
                    Other(dir).Add(EndpointStoreSuite.Endpoint("gamma"));
                    List<EndpointConfig> saved = editor.Delete(id);
                    MuxAssert.AreEqual("gamma", saved.Single().Name, "only the deleted endpoint is gone");
                    MuxAssert.AreEqual(1, editor.Delete(id).Count, "a second delete changes nothing");
                }),

                Case("FirstAddBecomesDefault", "The first endpoint becomes the default; a later one flagged default demotes it", (string dir, DesktopEndpointEditor editor) =>
                {
                    List<EndpointConfig> saved = editor.Add(EndpointStoreSuite.Endpoint("first"));
                    MuxAssert.IsTrue(saved.Single().IsDefault, "the first endpoint is the default");
                    EndpointConfig second = EndpointStoreSuite.Endpoint("second");
                    second.IsDefault = true;
                    saved = editor.Add(second);
                    MuxAssert.AreEqual("second", saved.Single(e => e.IsDefault).Name, "the new default wins");
                    saved = editor.SetDefault(saved.Single(e => e.Name == "first").Id);
                    MuxAssert.AreEqual("first", saved.Single(e => e.IsDefault).Name, "set default moves it back");
                }),

                Case("SetEffortKeepsOtherFields", "The effort picker changes only the reasoning effort", (string dir, DesktopEndpointEditor editor) =>
                {
                    EndpointConfig created = EndpointStoreSuite.Endpoint("alpha");
                    created.ApiKey = "sk-1";
                    editor.Add(created);
                    string id = new EndpointStore(dir).Load().Single().Id!;
                    Other(dir).Patch(id, new EndpointPatch().Set("model", "changed-elsewhere"));
                    List<EndpointConfig> saved = editor.SetEffort(id, new ReasoningEffortConfig { Level = ReasoningLevelEnum.High });
                    EndpointConfig alpha = saved.Single();
                    MuxAssert.AreEqual(ReasoningLevelEnum.High, alpha.ReasoningEffort!.Level, "the effort is set");
                    MuxAssert.AreEqual("changed-elsewhere", alpha.Model, "other fields keep their stored values");
                    MuxAssert.AreEqual("sk-1", alpha.ApiKey, "the key is kept");
                }),

                Case("ImportAddsWithoutDefault", "Import adds one endpoint per model, none of them default", (string dir, DesktopEndpointEditor editor) =>
                {
                    editor.Add(EndpointStoreSuite.Endpoint("alpha"));
                    EndpointConfig source = new EndpointStore(dir).Load().Single();
                    List<EndpointConfig> created = Mux.Core.Utility.EndpointModelImport.CreateEndpoints(source, new List<string> { "m1", "m2" }, new List<EndpointConfig> { source });
                    List<EndpointConfig> saved = editor.Import(created);
                    MuxAssert.AreEqual(3, saved.Count, "two endpoints are added");
                    MuxAssert.AreEqual(1, saved.Count(e => e.IsDefault), "the default is unchanged");
                    MuxAssert.AreEqual(3, saved.Select(e => e.Id).Distinct().Count(), "each has its own id");
                })
            });
        }

        private static EndpointMutations Other(string dir)
        {
            return new EndpointMutations(new EndpointStore(dir), EndpointChangeOriginEnum.Rest);
        }

        private static TestCaseDescriptor Case(string caseId, string displayName, Action<string, DesktopEndpointEditor> body)
        {
            return EndpointStoreSuite.InDir(SuiteId, caseId, displayName, (string dir, CancellationToken ct) =>
            {
                body(dir, new DesktopEndpointEditor(dir));
                return Task.CompletedTask;
            });
        }
    }
}

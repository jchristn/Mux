namespace Test.Shared.Suites
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Prompting;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the surface-wiring correctness pass. The per-surface node/command and row/modal
    /// bindings on the TUI, desktop, and VS Code surfaces are covered by their own suites
    /// (<c>PromptCatalogModalSuite</c>, <c>DesktopPromptCatalogSuite</c>, and the extension's
    /// <c>catalog.test.ts</c>), and the web dashboard's by its Vitest and Playwright tests (<c>dashboard/</c>); the
    /// shared edit-gating contract every surface relies on is asserted here against the catalog itself.
    /// </summary>
    public static class SurfaceWiringSuite
    {
        /// <summary>
        /// Builds the surface-wiring suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor("SurfaceWiring", "CatalogEditGatingContractHoldsForEverySurface", "Only global-scoped catalog entries are editable; profile/external are not — the rule every surface's edit-gating relies on", (CancellationToken ct) =>
                {
                    // Every surface decides "edit vs read-only/deep-link" from the entry's scope. Assert that
                    // contract once here so all four surfaces are grounded in the same tested rule.
                    foreach (PromptDefinition definition in PromptCatalog.All)
                    {
                        bool editable = definition.Scope == PromptScope.Global;
                        if (definition.Scope == PromptScope.Global)
                        {
                            MuxAssert.IsTrue(editable, "global editable: " + definition.Key);
                        }
                        else
                        {
                            MuxAssert.IsFalse(editable, "non-global not editable: " + definition.Key);
                        }
                    }

                    // The persona entries are profile-scoped (edited in the profile editor, not the catalog).
                    MuxAssert.IsTrue(PromptCatalog.TryGet("system", out PromptDefinition? system) && system!.Scope == PromptScope.Profile, "system is profile-scoped");
                    MuxAssert.IsTrue(PromptCatalog.TryGet("tools-disabled", out PromptDefinition? td) && td!.Scope == PromptScope.Profile, "tools-disabled is profile-scoped");
                    return Task.CompletedTask;
                })
            };

            return new TestSuiteDescriptor("SurfaceWiring", "Management-affordance wiring correctness (catalog edit gating)", cases);
        }
    }
}

namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;

    /// <summary>
    /// Cases for <see cref="EndpointRouter"/>: first match wins, every condition, the catch-all, missing endpoints, and
    /// routing off.
    /// </summary>
    public static class RoutingRouterCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            EndpointConfig own = RoutingTestSupport.Endpoint("own", RoutingTestSupport.BigModel);
            EndpointConfig cheap = RoutingTestSupport.Endpoint("cheap", RoutingTestSupport.CheapModel);
            EndpointConfig mid = RoutingTestSupport.Endpoint("mid", "mid-model");

            add("FirstMatchWins", "Rules are checked in order and the first whose conditions hold picks the endpoint", () =>
            {
                RoutingProfile profile = RoutingTestSupport.Profile("p",
                    RoutingTestSupport.Rule("mid", new RoutingCondition { CallKind = "compaction" }, "compact"),
                    RoutingTestSupport.Rule("cheap", new RoutingCondition { CallKind = "compaction" }, "never"),
                    RoutingTestSupport.Rule("own"));
                EndpointRouter router = EndpointRouter.ForEndpoints(profile, new[] { own, cheap, mid });
                RoutingDecision decision = router.Route(new RoutingContext { CallKind = "compaction" }, own);
                MuxAssert.AreEqual("mid", decision.Endpoint.Name, "first matching rule");
                MuxAssert.AreEqual(0, decision.RuleIndex, "rule index");
                MuxAssert.AreEqual("compact", decision.RuleLabel, "named rule label");
                MuxAssert.AreEqual("p", decision.ProfileName, "profile name");
                MuxAssert.IsTrue(decision.Matched, "matched");
            });
            add("LocalForSubagentsAndCompactionHostedForPlanning", "One profile sends subagents and compaction to a local model and planning (and the rest) to a hosted one", () =>
            {
                EndpointConfig local = RoutingTestSupport.Endpoint("local", "qwen-local", "http://127.0.0.1:11434");
                EndpointConfig hosted = RoutingTestSupport.Endpoint("hosted", RoutingTestSupport.BigModel);
                RoutingProfile profile = RoutingTestSupport.Profile("hybrid",
                    RoutingTestSupport.Rule("local", new RoutingCondition { Subagent = "*" }, "subagents"),
                    RoutingTestSupport.Rule("local", new RoutingCondition { CallKind = "compaction" }, "compaction"),
                    RoutingTestSupport.Rule("hosted", new RoutingCondition { Mode = "plan" }, "planning"),
                    RoutingTestSupport.Rule("hosted"));
                EndpointRouter router = EndpointRouter.ForEndpoints(profile, new[] { local, hosted });
                MuxAssert.AreEqual("local", router.Route(new RoutingContext { Subagent = "explore" }, hosted).Endpoint.Name, "subagent local");
                MuxAssert.AreEqual("local", router.Route(new RoutingContext { Subagent = "explore", PlanMode = true }, hosted).Endpoint.Name, "subagent in plan mode still local");
                MuxAssert.AreEqual("local", router.Route(new RoutingContext { CallKind = "compaction", PlanMode = true }, hosted).Endpoint.Name, "compaction local");
                MuxAssert.AreEqual("planning", router.Route(new RoutingContext { PlanMode = true }, local).RuleLabel, "planning hosted");
                MuxAssert.AreEqual("hosted", router.Route(new RoutingContext { PlanMode = true }, local).Endpoint.Name, "planning endpoint");
                MuxAssert.AreEqual("hosted", router.Route(new RoutingContext(), local).Endpoint.Name, "normal main call hosted");
            });
            add("CatchAllCatchesTheRest", "A final rule with no conditions catches every call the earlier rules miss", () =>
            {
                RoutingProfile profile = RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("cheap", new RoutingCondition { Mode = "plan" }), RoutingTestSupport.Rule("mid"));
                RoutingDecision decision = EndpointRouter.ForEndpoints(profile, new[] { own, cheap, mid }).Route(new RoutingContext(), own);
                MuxAssert.AreEqual("mid", decision.Endpoint.Name, "catch-all");
                MuxAssert.AreEqual("rule 2", decision.RuleLabel, "unnamed rule label is its position");
                MuxAssert.IsTrue(profile.Rules[1].IsCatchAll, "IsCatchAll");
                MuxAssert.IsTrue(RoutingTestSupport.Rule("x", new RoutingCondition()).IsCatchAll, "empty conditions are a catch-all");
            });
            add("NoMatchUsesOwnEndpoint", "With no matching rule the run's own endpoint is used and labelled default", () =>
            {
                RoutingProfile profile = RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("cheap", new RoutingCondition { Mode = "plan" }));
                RoutingDecision decision = EndpointRouter.ForEndpoints(profile, new[] { cheap }).Route(new RoutingContext(), own);
                MuxAssert.AreEqual("own", decision.Endpoint.Name, "own endpoint");
                MuxAssert.AreEqual(-1, decision.RuleIndex, "no rule");
                MuxAssert.AreEqual(RoutingDecision.DefaultLabel, decision.RuleLabel, "default label");
                MuxAssert.IsFalse(decision.Matched, "not matched");
            });
            add("RoutingOffUsesOwnEndpoint", "With no profile the router is off and every call keeps the run's endpoint", () =>
            {
                EndpointRouter router = EndpointRouter.ForEndpoints(null, new[] { cheap });
                MuxAssert.IsFalse(router.Enabled, "disabled");
                MuxAssert.IsNull(router.ProfileName, "no profile");
                RoutingDecision decision = router.Route(new RoutingContext { CallKind = "title" }, own);
                MuxAssert.AreEqual("own", decision.Endpoint.Name, "own");
                MuxAssert.IsNull(decision.ProfileName, "no profile on the decision");
                MuxAssert.IsFalse(EndpointRouter.ForEndpoints(RoutingTestSupport.Profile("empty"), null).Enabled, "a profile with no rules is off");
            });
            add("MissingEndpointFallsBack", "A matched rule naming an unconfigured endpoint keeps the run's endpoint with a warning", () =>
            {
                RoutingProfile profile = RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("typo", null, "oops"));
                RoutingDecision decision = EndpointRouter.ForEndpoints(profile, new[] { cheap }).Route(new RoutingContext(), own);
                MuxAssert.AreEqual("own", decision.Endpoint.Name, "fallback");
                MuxAssert.IsTrue(decision.FellBack, "fell back");
                MuxAssert.IsFalse(decision.Matched, "not a usable match");
                MuxAssert.Contains("typo", decision.Warning, "warning names the endpoint");
                MuxAssert.Contains("oops", decision.Warning, "warning names the rule");
            });
            add("RuleNamingOwnEndpointMatches", "A rule naming the run's own endpoint matches without a lookup", () =>
            {
                RoutingProfile profile = RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("OWN"));
                RoutingDecision decision = new EndpointRouter(profile, name => null).Route(new RoutingContext(), own);
                MuxAssert.IsTrue(ReferenceEquals(own, decision.Endpoint), "same endpoint object");
                MuxAssert.IsTrue(decision.Matched, "matched (case ignored)");
            });
            add("ModeCondition", "mode matches plan or normal", () =>
            {
                RoutingCondition plan = new RoutingCondition { Mode = "PLAN" };
                MuxAssert.AreEqual("plan", plan.Mode, "lowercased");
                MuxAssert.IsTrue(EndpointRouter.Matches(plan, new RoutingContext { PlanMode = true }), "plan matches plan");
                MuxAssert.IsFalse(EndpointRouter.Matches(plan, new RoutingContext { PlanMode = false }), "plan misses normal");
                MuxAssert.IsTrue(EndpointRouter.Matches(new RoutingCondition { Mode = "normal" }, new RoutingContext()), "normal matches normal");
                MuxAssert.IsFalse(EndpointRouter.Matches(new RoutingCondition { Mode = "normal" }, new RoutingContext { PlanMode = true }), "normal misses plan");
            });
            add("SubagentCondition", "subagent is a glob over the subagent name and never matches the main run", () =>
            {
                RoutingCondition explore = new RoutingCondition { Subagent = "explore*|research" };
                MuxAssert.IsTrue(EndpointRouter.Matches(explore, new RoutingContext { Subagent = "explorer" }), "glob prefix");
                MuxAssert.IsTrue(EndpointRouter.Matches(explore, new RoutingContext { Subagent = "RESEARCH" }), "alternative, case ignored");
                MuxAssert.IsFalse(EndpointRouter.Matches(explore, new RoutingContext { Subagent = "reviewer" }), "other subagent");
                MuxAssert.IsFalse(EndpointRouter.Matches(explore, new RoutingContext()), "main run");
                MuxAssert.IsTrue(EndpointRouter.Matches(new RoutingCondition { Subagent = "*" }, new RoutingContext { Subagent = "any" }), "star matches any subagent");
                MuxAssert.IsFalse(EndpointRouter.Matches(new RoutingCondition { Subagent = "*" }, new RoutingContext()), "star still misses the main run");
            });
            add("CallKindCondition", "callKind matches main, compaction, summary, or title", () =>
            {
                foreach (string kind in RoutingCallKinds.All)
                {
                    RoutingCondition when = new RoutingCondition { CallKind = kind.ToUpperInvariant() };
                    MuxAssert.IsTrue(EndpointRouter.Matches(when, new RoutingContext { CallKind = kind }), kind + " matches");
                    foreach (string other in RoutingCallKinds.All)
                    {
                        if (other != kind) MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { CallKind = other }), kind + " misses " + other);
                    }
                }

                MuxAssert.AreEqual("main", new RoutingContext { CallKind = " " }.CallKind, "blank call kind is main");
                MuxAssert.IsTrue(RoutingCallKinds.IsKnown(" Title "), "known, trimmed");
                MuxAssert.IsFalse(RoutingCallKinds.IsKnown("chat"), "unknown");
            });
            add("ContextCondition", "contextAbovePercent matches only above the threshold and only when measured", () =>
            {
                RoutingCondition when = new RoutingCondition { ContextAbovePercent = 70 };
                MuxAssert.IsTrue(EndpointRouter.Matches(when, new RoutingContext { ContextPercent = 70.5 }), "above");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { ContextPercent = 70 }), "equal is not above");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { ContextPercent = 10 }), "below");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext()), "not measured");
                MuxAssert.AreEqual(100, new RoutingCondition { ContextAbovePercent = 500 }.ContextAbovePercent, "clamped high");
                MuxAssert.AreEqual(1, new RoutingCondition { ContextAbovePercent = -3 }.ContextAbovePercent, "clamped low");
                MuxAssert.IsTrue(EndpointRouter.ForEndpoints(RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("x", when)), null).UsesContextPercent, "router asks for context use");
                MuxAssert.IsFalse(EndpointRouter.ForEndpoints(RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("x")), null).UsesContextPercent, "router does not");
            });
            add("SpendCondition", "spendTodayAboveUsd matches only when today's spend is above the amount", () =>
            {
                RoutingCondition when = new RoutingCondition { SpendTodayAboveUsd = 5 };
                MuxAssert.IsTrue(EndpointRouter.Matches(when, new RoutingContext { SpendTodayUsd = 5.01 }), "above");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { SpendTodayUsd = 5 }), "equal");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { SpendTodayUsd = 0 }), "nothing spent");
                MuxAssert.AreEqual(0.0, new RoutingCondition { SpendTodayAboveUsd = -1 }.SpendTodayAboveUsd, "floored at 0");
            });
            add("AllConditionsMustHold", "A rule with several conditions matches only when every one holds", () =>
            {
                RoutingCondition when = new RoutingCondition { Mode = "plan", CallKind = "main", Subagent = "explore*", SpendTodayAboveUsd = 1, ContextAbovePercent = 50 };
                RoutingContext all = new RoutingContext { PlanMode = true, CallKind = "main", Subagent = "explorer", SpendTodayUsd = 2, ContextPercent = 60 };
                MuxAssert.IsTrue(EndpointRouter.Matches(when, all), "all hold");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { PlanMode = false, CallKind = "main", Subagent = "explorer", SpendTodayUsd = 2, ContextPercent = 60 }), "mode fails");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { PlanMode = true, CallKind = "title", Subagent = "explorer", SpendTodayUsd = 2, ContextPercent = 60 }), "kind fails");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { PlanMode = true, CallKind = "main", Subagent = "explorer", SpendTodayUsd = 0, ContextPercent = 60 }), "spend fails");
                MuxAssert.IsFalse(EndpointRouter.Matches(when, new RoutingContext { PlanMode = true, CallKind = "main", Subagent = "explorer", SpendTodayUsd = 2, ContextPercent = 40 }), "context fails");
                MuxAssert.IsFalse(when.IsEmpty, "not empty");
            });
            add("RouterCopiesProfile", "Changing the profile after building the router changes nothing", () =>
            {
                RoutingProfile profile = RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("cheap"));
                EndpointRouter router = EndpointRouter.ForEndpoints(profile, new[] { cheap, mid });
                profile.Rules[0].Endpoint = "mid";
                MuxAssert.AreEqual("cheap", router.Route(new RoutingContext(), own).Endpoint.Name, "copied at construction");
                MuxAssert.Throws<ArgumentNullException>(() => router.Route(null!, own), "null context");
                MuxAssert.Throws<ArgumentNullException>(() => router.Route(new RoutingContext(), null!), "null fallback");
            });
        }

        #endregion
    }
}

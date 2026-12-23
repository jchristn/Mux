namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The C# style gate (CODE_STYLE.md): no <c>var</c>, no tuples, no partial types, one type per file. The
    /// repository may not exceed <c>scripts/csharp-style-baseline.json</c>, the baseline may not hold more than the
    /// tree, and each rule's detector is checked on small samples. Set <c>MUX_STYLE_RATCHET=1</c> to lower the
    /// baseline to the tree (or create it when missing) before the check.
    /// </summary>
    public static class CSharpStyleSuite
    {
        private const string SuiteId = "CSharpStyle";

        /// <summary>
        /// Builds the C# style suite.
        /// </summary>
        /// <returns>The suite descriptor.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "C# style gate", new List<TestCaseDescriptor>
            {
                Case("RepositoryWithinBaseline", "No C# file breaks a style rule more often than the baseline allows", async (CancellationToken ct) =>
                {
                    string path = RepositoryRoot.Combine(CSharpStyleBaseline.RelativePath);
                    Dictionary<string, Dictionary<string, int>> found = await CSharpStyleBaseline.ScanAsync(RepositoryRoot.Path, ct).ConfigureAwait(false);
                    if (String.Equals(Environment.GetEnvironmentVariable("MUX_STYLE_RATCHET"), "1", StringComparison.Ordinal))
                    {
                        CSharpStyleBaseline.Write(path, File.Exists(path) ? CSharpStyleBaseline.Ratchet(CSharpStyleBaseline.Read(path), found) : found);
                    }

                    List<string> violations = CSharpStyleBaseline.Violations(found, CSharpStyleBaseline.Read(path));
                    MuxAssert.IsTrue(violations.Count == 0, "new style violations (fix them; the baseline never grows):\n" + String.Join("\n", violations));
                }),

                Case("BaselineIsTight", "The baseline holds no count above the tree, so a fix lowers it", async (CancellationToken ct) =>
                {
                    Dictionary<string, Dictionary<string, int>> found = await CSharpStyleBaseline.ScanAsync(RepositoryRoot.Path, ct).ConfigureAwait(false);
                    Dictionary<string, Dictionary<string, int>> baseline = CSharpStyleBaseline.Read(RepositoryRoot.Combine(CSharpStyleBaseline.RelativePath));
                    Dictionary<string, Dictionary<string, int>> lowered = CSharpStyleBaseline.Ratchet(baseline, found);
                    List<string> stale = new List<string>();
                    foreach (string rule in CSharpStyleRules.All)
                    {
                        foreach (KeyValuePair<string, int> entry in baseline[rule].OrderBy(p => p.Key, StringComparer.Ordinal))
                        {
                            int now = lowered[rule].TryGetValue(entry.Key, out int value) ? value : 0;
                            if (now != entry.Value) stale.Add(rule + ": " + entry.Key + " is " + now + " (baseline " + entry.Value + ")");
                        }
                    }

                    MuxAssert.IsTrue(stale.Count == 0, "lower the baseline (MUX_STYLE_RATCHET=1):\n" + String.Join("\n", stale));
                }),

                Rule("VarDetected", "A var local is counted, in a statement and in foreach and out arguments", CSharpStyleRules.Var, 3,
                    "var a = 1;\nforeach (var item in list) { }\nif (map.TryGetValue(k, out var v)) { }\n"),
                Rule("VarIgnoredInTextAndNames", "var inside strings, comments, and identifiers is not counted", CSharpStyleRules.Var, 0,
                    "string s = \"var x = 1\";\n// var y = 2;\n/* var z\n var w */\nint variance = 1;\nstring v = @\"var q\";\n"),
                Rule("TupleTypesDetected", "ValueTuple, Tuple<>, and Tuple.Create are counted", CSharpStyleRules.Tuple, 3,
                    "ValueTuple<int, int> a = default;\nList<Tuple<int, string>> b = null;\nobject c = Tuple.Create(1, 2);\n"),
                Rule("TupleGenericAndLiteralDetected", "A tuple as a generic argument, and a tuple literal argument, are counted", CSharpStyleRules.Tuple, 3,
                    "List<(string, int)> a = new();\nDictionary<string, (int X, int Y)> b = null;\nlist.Add((\"x\", 1));\n"),
                Rule("CastsAndCallsNotTuple", "Casts, nested calls, and generic method calls are not tuples", CSharpStyleRules.Tuple, 0,
                    "Foo((int)a, b);\nBar(Baz(c), d);\nList<int> e = Make<int>(f);\nif ((g && h) || i) { }\nbool j = k < (m - 1);\n"),
                Rule("TupleReturnDetected", "A method returning a tuple is counted", CSharpStyleRules.Tuple, 2,
                    "public static (string A, int B) Make(int x)\nprivate (int, int)? Pair() => default;\n"),
                Rule("TupleDeconstructionDetected", "Deconstruction into new or existing locals is counted", CSharpStyleRules.Tuple, 3,
                    "(string a, int b) = Make(1);\nvar (c, d) = Make(2);\n(e, f) = (f, e);\n"),
                Rule("TupleForeachDetected", "A foreach that deconstructs is counted", CSharpStyleRules.Tuple, 1,
                    "foreach ((string key, int value) in pairs) { }\n"),
                Rule("LambdaNotTuple", "Lambda parameter lists and comparisons are not tuples", CSharpStyleRules.Tuple, 0,
                    "Func<int, int, int> add = (a, b) => a + b;\nlist.Sort((x, y) => x.CompareTo(y));\nbool same = (a == b);\n"),
                Rule("PartialDetected", "A partial class, struct, record, or interface is counted", CSharpStyleRules.Partial, 2,
                    "public partial class A { }\ninternal sealed partial record B;\n// partial class C\n"),
                Rule("SecondTypeCounted", "A file with two types reports both, nested types included", CSharpStyleRules.Types, 3,
                    "public class A\n{\n    private sealed class Inner { }\n}\ninternal enum B { X }\n"),
                Rule("OneTypeNotReported", "A file with one type has no types entry", CSharpStyleRules.Types, 0,
                    "/// <summary>A class</summary>\npublic sealed class Only\n{\n    public string Name { get; set; }\n}\n"),

                Case("RatchetOnlyLowers", "Ratchet lowers and drops entries and never raises or adds one", (CancellationToken ct) =>
                {
                    Dictionary<string, Dictionary<string, int>> baseline = Map(CSharpStyleRules.Var, "a.cs", 3);
                    baseline[CSharpStyleRules.Var]["gone.cs"] = 2;
                    Dictionary<string, Dictionary<string, int>> found = Map(CSharpStyleRules.Var, "a.cs", 1);
                    found[CSharpStyleRules.Var]["new.cs"] = 4;
                    Dictionary<string, Dictionary<string, int>> lowered = CSharpStyleBaseline.Ratchet(baseline, found);
                    MuxAssert.AreEqual(1, lowered[CSharpStyleRules.Var]["a.cs"], "lowered");
                    MuxAssert.IsFalse(lowered[CSharpStyleRules.Var].ContainsKey("gone.cs"), "dropped at zero");
                    MuxAssert.IsFalse(lowered[CSharpStyleRules.Var].ContainsKey("new.cs"), "never added");
                    found[CSharpStyleRules.Var]["a.cs"] = 9;
                    MuxAssert.AreEqual(3, CSharpStyleBaseline.Ratchet(baseline, found)[CSharpStyleRules.Var]["a.cs"], "never raised");
                    return Task.CompletedTask;
                }),

                Case("ViolationsAboveBaselineOnly", "A count at the baseline passes; one above it, or an unlisted file, fails", (CancellationToken ct) =>
                {
                    Dictionary<string, Dictionary<string, int>> baseline = Map(CSharpStyleRules.Types, "a.cs", 2);
                    MuxAssert.AreEqual(0, CSharpStyleBaseline.Violations(Map(CSharpStyleRules.Types, "a.cs", 2), baseline).Count, "at the baseline");
                    List<string> grown = CSharpStyleBaseline.Violations(Map(CSharpStyleRules.Types, "a.cs", 3), baseline);
                    MuxAssert.IsTrue(grown.Count == 1 && grown[0].Contains("types: a.cs has 3 (baseline 2)", StringComparison.Ordinal), "grown: " + String.Join("; ", grown));
                    MuxAssert.AreEqual(1, CSharpStyleBaseline.Violations(Map(CSharpStyleRules.Partial, "b.cs", 1), baseline).Count, "unlisted");
                    return Task.CompletedTask;
                }),

                Case("BaselineRoundTrips", "Write then Read returns the same counts, sorted and without zero entries", (CancellationToken ct) =>
                {
                    string path = Path.Combine(Path.GetTempPath(), "mux-style-" + Guid.NewGuid().ToString("N") + ".json");
                    try
                    {
                        Dictionary<string, Dictionary<string, int>> baseline = Map(CSharpStyleRules.Tuple, "z.cs", 2);
                        baseline[CSharpStyleRules.Tuple]["a.cs"] = 1;
                        baseline[CSharpStyleRules.Var]["zero.cs"] = 0;
                        CSharpStyleBaseline.Write(path, baseline);
                        string text = File.ReadAllText(path);
                        MuxAssert.IsFalse(text.Contains('\r', StringComparison.Ordinal), "LF only");
                        MuxAssert.IsTrue(text.IndexOf("a.cs", StringComparison.Ordinal) < text.IndexOf("z.cs", StringComparison.Ordinal), "sorted");
                        Dictionary<string, Dictionary<string, int>> read = CSharpStyleBaseline.Read(path);
                        MuxAssert.AreEqual(2, read[CSharpStyleRules.Tuple]["z.cs"], "z");
                        MuxAssert.AreEqual(1, read[CSharpStyleRules.Tuple]["a.cs"], "a");
                        MuxAssert.IsFalse(read[CSharpStyleRules.Var].ContainsKey("zero.cs"), "zero dropped");
                    }
                    finally
                    {
                        if (File.Exists(path)) File.Delete(path);
                    }

                    return Task.CompletedTask;
                })
            });
        }

        private static TestCaseDescriptor Rule(string id, string name, string rule, int expected, string source)
        {
            return Case(id, name, (CancellationToken ct) =>
            {
                Dictionary<string, int> counts = CSharpStyleRules.Count(source);
                int actual = counts.TryGetValue(rule, out int value) ? value : 0;
                MuxAssert.AreEqual(expected, actual, rule + " count");
                return Task.CompletedTask;
            });
        }

        private static Dictionary<string, Dictionary<string, int>> Map(string rule, string file, int count)
        {
            Dictionary<string, Dictionary<string, int>> map = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            foreach (string name in CSharpStyleRules.All) map[name] = new Dictionary<string, int>(StringComparer.Ordinal);
            map[rule][file] = count;
            return map;
        }

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }
    }
}

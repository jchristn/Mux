namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.McpImport;
    using Touchstone.Core;

    /// <summary>
    /// The TOML subset reader behind the Codex import source (<see cref="McpTomlReader"/>): tables, arrays of tables,
    /// dotted and quoted keys, every string form, numbers, booleans, dates, arrays, inline tables, and the errors.
    /// </summary>
    public static class McpImportTomlSuite
    {
        private const string SuiteId = "McpImportToml";

        /// <summary>
        /// Build the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "MCP import: the TOML reader for Codex config.toml",
                new List<TestCaseDescriptor>
                {
                    Sync("Tables", "Standard tables, nested tables, and dotted table headers build nested dictionaries", () =>
                    {
                        Dictionary<string, object?> root = McpTomlReader.Parse("top = 1\n[a]\nx = \"1\"\n[a.b]\ny = 2\n[mcp_servers.\"my server\"]\ncommand = \"npx\"\n");
                        MuxAssert.AreEqual(1L, root["top"], "top-level integer");
                        Dictionary<string, object?> a = Table(root, "a");
                        MuxAssert.AreEqual("1", a["x"], "a.x");
                        MuxAssert.AreEqual(2L, Table(a, "b")["y"], "a.b.y");
                        MuxAssert.AreEqual("npx", Table(Table(root, "mcp_servers"), "my server")["command"], "quoted table key");
                    }),

                    Sync("DottedKeys", "Dotted keys inside a table create sub-tables", () =>
                    {
                        Dictionary<string, object?> root = McpTomlReader.Parse("[s]\nenv.TOKEN = \"x\"\nenv.\"A B\" = 'y'\n");
                        Dictionary<string, object?> env = Table(Table(root, "s"), "env");
                        MuxAssert.AreEqual("x", env["TOKEN"], "dotted");
                        MuxAssert.AreEqual("y", env["A B"], "quoted dotted");
                    }),

                    Sync("Strings", "Basic, literal, multi-line, and escaped strings", () =>
                    {
                        string text = "a = \"tab\\there \\\"q\\\" \\u00e9 \\U0001F600\"\n"
                            + "b = 'C:\\path\\no\\escape'\n"
                            + "c = \"\"\"\nline1\nline2\\\n   joined\"\"\"\n"
                            + "d = '''\nraw \\n text'''\n";
                        Dictionary<string, object?> root = McpTomlReader.Parse(text);
                        MuxAssert.AreEqual("tab\there \"q\" \u00e9 \U0001F600", root["a"], "basic escapes");
                        MuxAssert.AreEqual("C:\\path\\no\\escape", root["b"], "literal keeps backslashes");
                        MuxAssert.AreEqual("line1\nline2joined", root["c"], "multi-line trims the first newline and joins on a line-ending backslash");
                        MuxAssert.AreEqual("raw \\n text", root["d"], "multi-line literal");
                    }),

                    Sync("Numbers", "Integers, underscores, hex, floats, infinity, and NaN", () =>
                    {
                        Dictionary<string, object?> root = McpTomlReader.Parse("i = -42\nu = 1_000\nh = 0xff\nf = 3.5\ne = 1e3\npi = inf\nni = -inf\nn = nan\n");
                        MuxAssert.AreEqual(-42L, root["i"], "negative");
                        MuxAssert.AreEqual(1000L, root["u"], "underscores");
                        MuxAssert.AreEqual(255L, root["h"], "hex");
                        MuxAssert.AreEqual(3.5d, root["f"], "float");
                        MuxAssert.AreEqual(1000d, root["e"], "exponent");
                        MuxAssert.AreEqual(double.PositiveInfinity, root["pi"], "inf");
                        MuxAssert.AreEqual(double.NegativeInfinity, root["ni"], "-inf");
                        MuxAssert.IsTrue(double.IsNaN((double)root["n"]!), "nan");
                    }),

                    Sync("BooleansAndDates", "Booleans and date-times (kept as text, including a space separator)", () =>
                    {
                        Dictionary<string, object?> root = McpTomlReader.Parse("t = true\nf = false\nd = 1979-05-27T07:32:00Z\ns = 1979-05-27 07:32:00\nday = 1979-05-27\n");
                        MuxAssert.AreEqual(true, root["t"], "true");
                        MuxAssert.AreEqual(false, root["f"], "false");
                        MuxAssert.AreEqual("1979-05-27T07:32:00Z", root["d"], "offset date-time");
                        MuxAssert.AreEqual("1979-05-27 07:32:00", root["s"], "space separator");
                        MuxAssert.AreEqual("1979-05-27", root["day"], "local date");
                    }),

                    Sync("ArraysAndInlineTables", "Arrays across lines with comments and trailing commas, nested arrays, inline tables", () =>
                    {
                        string text = "args = [\n  \"-y\", # comment\n  \"pkg\",\n]\nnested = [[1, 2], [\"a\"]]\nenv = { A = \"1\", B.C = \"2\" }\nempty = []\n";
                        Dictionary<string, object?> root = McpTomlReader.Parse(text);
                        List<object?> args = (List<object?>)root["args"]!;
                        MuxAssert.AreEqual(2, args.Count, "two args");
                        MuxAssert.AreEqual("pkg", args[1], "second arg");
                        List<object?> nested = (List<object?>)root["nested"]!;
                        MuxAssert.AreEqual(2L, ((List<object?>)nested[0]!)[1], "nested array");
                        Dictionary<string, object?> env = Table(root, "env");
                        MuxAssert.AreEqual("1", env["A"], "inline A");
                        MuxAssert.AreEqual("2", Table(env, "B")["C"], "inline dotted");
                        MuxAssert.AreEqual(0, ((List<object?>)root["empty"]!).Count, "empty array");
                    }),

                    Sync("ArrayOfTables", "[[x]] appends a table; a following [x.y] lands in the last one", () =>
                    {
                        Dictionary<string, object?> root = McpTomlReader.Parse("[[p]]\nn = 1\n[[p]]\nn = 2\n[p.sub]\nk = 'v'\n");
                        List<object?> list = (List<object?>)root["p"]!;
                        MuxAssert.AreEqual(2, list.Count, "two tables");
                        Dictionary<string, object?> second = (Dictionary<string, object?>)list[1]!;
                        MuxAssert.AreEqual(2L, second["n"], "second n");
                        MuxAssert.AreEqual("v", Table(second, "sub")["k"], "sub-table in the last element");
                    }),

                    Sync("CommentsBlankLinesAndCrLf", "Comments, blank lines, a BOM, and CRLF line endings are accepted", () =>
                    {
                        Dictionary<string, object?> root = McpTomlReader.Parse("\uFEFF# header\r\n\r\n[a] # trailing\r\nk = \"v\" # end\r\n");
                        MuxAssert.AreEqual("v", Table(root, "a")["k"], "value read");
                    }),

                    Sync("EmptyDocument", "An empty or comment-only document parses to an empty table", () =>
                    {
                        MuxAssert.AreEqual(0, McpTomlReader.Parse(string.Empty).Count, "empty");
                        MuxAssert.AreEqual(0, McpTomlReader.Parse("# nothing\n\n").Count, "comments only");
                    }),

                    Sync("Errors", "Malformed TOML throws McpImportFormatException with the line number", () =>
                    {
                        AssertError("a = \"unterminated\n", 1, "unterminated string");
                        AssertError("ok = 1\nk = [1, 2\n", 3, "unterminated array");
                        AssertError("k = {a = 1\n", 1, "expected '}'");
                        AssertError("k = 1\nk = 2\n", 2, "duplicate key");
                        AssertError("a = 1\n[a]\n", 2, "already a value");
                        AssertError("k = what\n", 1, "unrecognized value");
                        AssertError("= 1\n", 1, "expected a key");
                        AssertError("k = \"\\q\"\n", 1, "unknown escape");
                        AssertError("k = 1 2\n", 1, "after a value");
                        AssertError("k = '''never\n", 1, "unterminated multi-line literal");
                        AssertError("a = 1\n[[a]]\n", 2, "not an array of tables");
                        MuxAssert.Throws<ArgumentNullException>(() => McpTomlReader.Parse(null!), "null text");
                    }),
                });
        }

        private static TestCaseDescriptor Sync(string id, string name, Action body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, (CancellationToken ct) =>
            {
                body();
                return Task.CompletedTask;
            });
        }

        private static Dictionary<string, object?> Table(Dictionary<string, object?> parent, string key)
        {
            MuxAssert.IsTrue(parent.ContainsKey(key), "has table " + key);
            return MuxAssert.IsType<Dictionary<string, object?>>(parent[key], key + " is a table");
        }

        private static void AssertError(string text, int line, string fragment)
        {
            McpImportFormatException ex = MuxAssert.Throws<McpImportFormatException>(() => McpTomlReader.Parse(text), fragment);
            MuxAssert.Contains(fragment, ex.Message, "message names the problem: " + fragment);
            MuxAssert.AreEqual(line, ex.Line, "line of: " + fragment);
        }
    }
}

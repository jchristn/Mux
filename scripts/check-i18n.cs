#:package Microsoft.CodeAnalysis.CSharp@4.14.0
#:project ../src/Mux.Localization/Mux.Localization.csproj
#:property TargetFramework=net10.0

// Internationalization gate for the C# surfaces (ENDPOINT_SYNC_PLAN.md task P4.2, docs/I18N.md "Checks"). Run through
// check-i18n.sh or check-i18n.bat, which pass --root. The VS Code half of the gate is npm run i18n in src/Mux.VSCode.
//
// Checks:
//   catalog    Every locale folder under src/Mux.Localization/Catalog has exactly English's keys, in the same area file;
//              plural keys carry exactly the language's CLDR categories; placeholders match English; no value is empty
//              or holds an em-dash; values with placeholders are valid format strings (CatalogValidator).
//   missing    A key literal passed to Loc.T, Loc.Plural, Localizer.T, or a translator's T or Plural is not in English,
//              or passes a different number of arguments than the English value has placeholders.
//   orphan     An English key (outside the VS Code areas, which npm run i18n checks) that no C# string literal names
//              (product or test code) and no dynamic prefix in scripts/i18n-check.json covers.
//   literal    A file under a scanned root has more hard-coded user-facing string literals than
//              scripts/i18n-literal-baseline.json allows. A literal is skipped when it is an attribute or exception
//              argument, a comparison, switch, or indexer operand, a key, or on a line marked "i18n: ignore".
//
// Options: --root DIR (required), --ratchet (lower the literal baseline to the current counts; never raises or adds),
// --init (write the literal baseline when none exists), --list FILE (print the counted literals of one file).
// Exit codes: 0 clean, 1 problems, 2 invalid arguments.

namespace CheckI18n
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using Microsoft.CodeAnalysis;
    using Microsoft.CodeAnalysis.CSharp;
    using Microsoft.CodeAnalysis.CSharp.Syntax;
    using Mux.Localization;

    /// <summary>
    /// Entry point of the internationalization check.
    /// </summary>
    public static class Program
    {
        private const string _BaselineName = "i18n-literal-baseline.json";
        private const string _ConfigName = "i18n-check.json";
        private const string _IgnoreMarker = "i18n: ignore";

        private static readonly Regex _KeyPattern = new Regex(@"^[a-z][A-Za-z0-9]*(\.[A-Za-z0-9_\-]+)+$", RegexOptions.Compiled);
        private static readonly Regex _Words = new Regex(@"\p{L}{2,}", RegexOptions.Compiled);
        private static readonly Regex _Phrase = new Regex(@"\p{L}{2,}[^\p{L}\r\n]*\s+[^\s]*\p{L}", RegexOptions.Compiled);
        private static readonly Regex _Capitalized = new Regex(@"^\s*\p{Lu}\p{Ll}", RegexOptions.Compiled);
        private static readonly Regex _NonText = new Regex(@"^([\sAuto\*,\d.]+|[dMyHhmsftzK:\s,./\-']+|.*\b(monospace|sans-serif|serif)\b.*)$", RegexOptions.Compiled);
        private static readonly HashSet<string> _TranslateMethods = new HashSet<string>(StringComparer.Ordinal) { "T", "Plural" };
        private static readonly HashSet<string> _SkippedCalls = new HashSet<string>(StringComparer.Ordinal)
        {
            "T", "Plural", "nameof", "GetEnvironmentVariable", "SetEnvironmentVariable", "StartsWith", "EndsWith", "Contains",
            "Equals", "IndexOf", "LastIndexOf", "Replace", "Split", "Trim", "TrimStart", "TrimEnd", "IsMatch", "Match",
            "Matches", "Combine", "GetManifestResourceStream", "TryGetProperty", "GetProperty", "WriteString",
            "WritePropertyName", "WriteBoolean", "WriteNumber", "WriteStartObject", "WriteStartArray", "LogDebug", "LogInformation",
            "LogWarning", "LogError", "LogTrace", "Debug", "Trace", "WriteLineDebug", "Fail", "Assert", "Parse", "TryParse",
            "ParseExact", "TryParseExact", "ToString", "Remove", "ContainsKey", "TryGetValue", "GetString", "GetValue", "SetValue",
            "Escape", "Unescape",
        };

        /// <summary>
        /// Run the check.
        /// </summary>
        /// <param name="args">Command-line arguments; see the file header.</param>
        /// <returns>0 when clean, 1 on problems, 2 on invalid arguments.</returns>
        public static int Main(string[] args)
        {
            string? root = null;
            string? listFile = null;
            bool ratchet = false;
            bool init = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--root" && i + 1 < args.Length) root = args[++i];
                else if (args[i] == "--list" && i + 1 < args.Length) listFile = args[++i];
                else if (args[i] == "--ratchet") ratchet = true;
                else if (args[i] == "--init") init = true;
                else
                {
                    Console.Error.WriteLine("check-i18n: unknown argument " + args[i] + ". Usage: check-i18n --root DIR [--ratchet | --init] [--list FILE]");
                    return 2;
                }
            }

            if (String.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                Console.Error.WriteLine("check-i18n: --root must name an existing directory.");
                return 2;
            }

            root = Path.GetFullPath(root);
            string scripts = Path.Combine(root, "scripts");
            Config config = Config.Load(Path.Combine(scripts, _ConfigName));
            List<string> problems = new List<string>();

            Dictionary<string, Dictionary<string, string>> english = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            Dictionary<string, string> englishFlat = CheckCatalog(Path.Combine(root, "src", "Mux.Localization", "Catalog"), problems, english);

            List<string> sources = SourceFiles(Path.Combine(root, "src"));
            HashSet<string> literalsSeen = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, List<FoundLiteral>> literalsByFile = new Dictionary<string, List<FoundLiteral>>(StringComparer.Ordinal);
            foreach (string path in sources)
            {
                string rel = Path.GetRelativePath(root, path).Replace('\\', '/');
                SyntaxTree tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: rel);
                SyntaxNode node = tree.GetRoot();
                string[] lines = tree.GetText().ToString().Split('\n');
                foreach (LiteralExpressionSyntax literal in node.DescendantNodes().OfType<LiteralExpressionSyntax>())
                {
                    if (literal.IsKind(SyntaxKind.StringLiteralExpression)) literalsSeen.Add(literal.Token.ValueText);
                }

                if (rel.StartsWith("src/Test.", StringComparison.Ordinal)) continue;
                CheckCalls(node, rel, englishFlat, problems);
                if (config.LiteralRoots.Any(r => rel.StartsWith(r + "/", StringComparison.Ordinal)))
                {
                    List<FoundLiteral> found = FindUserLiterals(node, lines);
                    if (found.Count > 0) literalsByFile[rel] = found;
                }
            }

            foreach (string key in englishFlat.Keys)
            {
                string used = CatalogValidator.PluralBase(key) ?? key;
                if (key.StartsWith("vscode.", StringComparison.Ordinal)) continue;
                if (literalsSeen.Contains(used) || literalsSeen.Contains(key)) continue;
                if (config.DynamicPrefixes.Any(p => used.StartsWith(p, StringComparison.Ordinal))) continue;
                problems.Add("orphan: " + key + " is not named by any C# string literal (remove it, or list its prefix in scripts/" + _ConfigName + " when built at run time).");
            }

            if (listFile != null)
            {
                foreach (FoundLiteral literal in literalsByFile.TryGetValue(listFile, out List<FoundLiteral>? list) ? list : new List<FoundLiteral>())
                {
                    Console.WriteLine(literal.Line + ": " + literal.Text);
                }

                return 0;
            }

            string baselinePath = Path.Combine(scripts, _BaselineName);
            Dictionary<string, int> current = literalsByFile.ToDictionary(p => p.Key, p => p.Value.Count, StringComparer.Ordinal);
            if (init)
            {
                if (File.Exists(baselinePath))
                {
                    Console.Error.WriteLine("check-i18n: " + _BaselineName + " exists; --init only writes a missing baseline.");
                    return 2;
                }

                WriteBaseline(baselinePath, current);
                Console.WriteLine("check-i18n: wrote " + _BaselineName + " with " + current.Count + " files.");
                return 0;
            }

            Dictionary<string, int> baseline = new Dictionary<string, int>(StringComparer.Ordinal);
            if (File.Exists(baselinePath))
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(baselinePath));
                foreach (JsonProperty property in document.RootElement.EnumerateObject()) baseline[property.Name] = property.Value.GetInt32();
            }
            foreach (KeyValuePair<string, int> entry in current.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                int allowed = baseline.TryGetValue(entry.Key, out int value) ? value : 0;
                if (entry.Value > allowed)
                {
                    string sample = String.Join("; ", literalsByFile[entry.Key].Take(5).Select(l => l.Line + ": " + l.Text));
                    problems.Add("literal: " + entry.Key + " has " + entry.Value + " hard-coded user-facing string(s), baseline " + allowed + ". Move new text into the catalog (Loc.T) or mark a non-user string with // " + _IgnoreMarker + ". First: " + sample);
                }
            }

            if (ratchet)
            {
                Dictionary<string, int> lowered = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> entry in baseline)
                {
                    int now = current.TryGetValue(entry.Key, out int count) ? count : 0;
                    if (now > 0) lowered[entry.Key] = Math.Min(entry.Value, now);
                }

                WriteBaseline(baselinePath, lowered);
            }

            foreach (string problem in problems) Console.Error.WriteLine("check-i18n: " + problem);
            int total = current.Values.Sum();
            Console.WriteLine("check-i18n: " + englishFlat.Count + " English keys, " + sources.Count + " C# files, " + total + " baselined literals, " + problems.Count + " problem(s).");
            return problems.Count == 0 ? 0 : 1;
        }

        // Load every locale folder, check file placement and the validator rules, and return English flattened.
        private static Dictionary<string, string> CheckCatalog(string catalog, List<string> problems, Dictionary<string, Dictionary<string, string>> englishByFile)
        {
            Dictionary<string, IReadOnlyDictionary<string, string>> maps = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
            Dictionary<string, Dictionary<string, string>> fileOfKey = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (LocaleInfo locale in LocaleRegistry.Product)
            {
                string dir = Path.Combine(catalog, locale.Code);
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
                Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.Ordinal);
                if (!Directory.Exists(dir))
                {
                    problems.Add("catalog: no folder for locale " + locale.Code + ".");
                    continue;
                }

                foreach (string file in Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
                {
                    string name = Path.GetFileName(file);
                    try
                    {
                        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
                        foreach (JsonProperty property in document.RootElement.EnumerateObject())
                        {
                            if (property.Value.ValueKind != JsonValueKind.String)
                            {
                                problems.Add("catalog: " + locale.Code + "/" + name + " " + property.Name + " is not a string.");
                                continue;
                            }

                            if (!map.TryAdd(property.Name, property.Value.GetString() ?? String.Empty))
                            {
                                problems.Add("catalog: " + locale.Code + " has " + property.Name + " twice (again in " + name + ").");
                                continue;
                            }

                            files[property.Name] = name;
                        }
                    }
                    catch (JsonException exception)
                    {
                        problems.Add("catalog: " + locale.Code + "/" + name + " is not valid JSON: " + exception.Message);
                    }
                }

                maps[locale.Code] = map;
                fileOfKey[locale.Code] = files;
            }

            if (!maps.ContainsKey("en")) return new Dictionary<string, string>();
            foreach (string problem in CatalogValidator.Validate(maps)) problems.Add("catalog: " + problem);
            Dictionary<string, string> englishFiles = fileOfKey["en"];
            foreach (KeyValuePair<string, Dictionary<string, string>> locale in fileOfKey)
            {
                foreach (KeyValuePair<string, string> entry in locale.Value)
                {
                    string baseKey = CatalogValidator.PluralBase(entry.Key) ?? entry.Key;
                    string? englishFile = englishFiles.TryGetValue(entry.Key, out string? f) ? f : englishFiles.TryGetValue(baseKey + "_other", out string? g) ? g : null;
                    if (englishFile != null && englishFile != entry.Value) problems.Add("catalog: " + locale.Key + " keeps " + entry.Key + " in " + entry.Value + "; English keeps it in " + englishFile + ".");
                }
            }

            return new Dictionary<string, string>(maps["en"], StringComparer.Ordinal);
        }

        // Missing keys and argument counts at translation calls with a literal key.
        private static void CheckCalls(SyntaxNode root, string rel, Dictionary<string, string> english, List<string> problems)
        {
            foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is not MemberAccessExpressionSyntax member || !_TranslateMethods.Contains(member.Name.Identifier.ValueText)) continue;
                string receiver = member.Expression.ToString();
                bool translator = receiver == "Loc" || receiver.EndsWith(".Loc", StringComparison.Ordinal) || receiver == "Localizer"
                    || receiver.Contains("ranslator", StringComparison.Ordinal) || receiver == "Loc.Current";
                if (!translator || call.ArgumentList.Arguments.Count == 0) continue;
                if (call.ArgumentList.Arguments[0].Expression is not LiteralExpressionSyntax keyLiteral || !keyLiteral.IsKind(SyntaxKind.StringLiteralExpression)) continue;
                string key = keyLiteral.Token.ValueText;
                int line = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                bool plural = member.Name.Identifier.ValueText == "Plural";
                string? value = plural ? (english.TryGetValue(key + "_other", out string? other) ? other : null) : (english.TryGetValue(key, out string? single) ? single : null);
                if (value == null)
                {
                    problems.Add("missing: " + rel + ":" + line + " uses " + key + (plural ? " (plural)" : String.Empty) + ", which Catalog/en lacks.");
                    continue;
                }

                int passed = call.ArgumentList.Arguments.Count - 1;
                if (passed == 0 && !plural) continue;
                List<int> placeholders = CatalogValidator.Placeholders(value);
                int expected = placeholders.Count == 0 ? 0 : placeholders[placeholders.Count - 1] + 1;
                if (expected != passed) problems.Add("missing: " + rel + ":" + line + " passes " + passed + " value(s) to " + key + ", whose English text has " + expected + " placeholder(s).");
            }
        }

        // User-facing literals in a file, outside the contexts listed in the header.
        private static List<FoundLiteral> FindUserLiterals(SyntaxNode root, string[] lines)
        {
            List<FoundLiteral> found = new List<FoundLiteral>();
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                string? text = null;
                if (node is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    if (node.Parent is InterpolationSyntax) continue;
                    text = literal.Token.ValueText;
                }
                else if (node is InterpolatedStringExpressionSyntax interpolated)
                {
                    text = String.Concat(interpolated.Contents.Select(c => c is InterpolatedStringTextSyntax t ? t.TextToken.ValueText : "{}"));
                }

                if (text == null || !LooksUserFacing(text) || IsSkippedContext(node)) continue;
                int line = node.GetLocation().GetLineSpan().StartLinePosition.Line;
                if (line < lines.Length && lines[line].Contains(_IgnoreMarker, StringComparison.Ordinal)) continue;
                found.Add(new FoundLiteral(line + 1, text.Length > 80 ? text.Substring(0, 80) + "..." : text));
            }

            return found;
        }

        private static bool LooksUserFacing(string text)
        {
            string trimmed = text.Trim();
            if (trimmed.Length < 2 || !_Words.IsMatch(trimmed)) return false;
            if (_KeyPattern.IsMatch(trimmed) || _NonText.IsMatch(trimmed) || (trimmed.Contains("://", StringComparison.Ordinal) && !trimmed.Contains(' '))) return false;
            if (trimmed.StartsWith("--", StringComparison.Ordinal) || trimmed.StartsWith("/", StringComparison.Ordinal) && !trimmed.Contains(' ')) return false;
            return _Phrase.IsMatch(trimmed) || _Capitalized.IsMatch(trimmed);
        }

        private static bool IsSkippedContext(SyntaxNode node)
        {
            SyntaxNode? current = node.Parent;
            while (current != null)
            {
                switch (current)
                {
                    case AttributeSyntax:
                    case CaseSwitchLabelSyntax:
                    case ConstantPatternSyntax:
                    case SwitchExpressionArmSyntax arm when arm.Pattern.Span.Contains(node.Span):
                    case BracketedArgumentListSyntax:
                        return true;
                    case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
                        return true;
                    case ObjectCreationExpressionSyntax creation when creation.Type.ToString().EndsWith("Exception", StringComparison.Ordinal):
                        return true;
                    case InvocationExpressionSyntax call:
                        string name = call.Expression switch
                        {
                            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
                            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                            GenericNameSyntax generic => generic.Identifier.ValueText,
                            _ => String.Empty,
                        };
                        return _SkippedCalls.Contains(name);
                    case StatementSyntax:
                    case MemberDeclarationSyntax:
                        return false;
                }

                current = current.Parent;
            }

            return false;
        }

        private static List<string> SourceFiles(string src)
        {
            List<string> files = new List<string>();
            foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
            {
                string rel = path.Replace('\\', '/');
                if (rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/obj/", StringComparison.Ordinal) || rel.Contains("/node_modules/", StringComparison.Ordinal)) continue;
                files.Add(path);
            }

            files.Sort(StringComparer.Ordinal);
            return files;
        }

        private static void WriteBaseline(string path, Dictionary<string, int> counts)
        {
            List<string> entries = counts.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => "  " + JsonSerializer.Serialize(e.Key, JsonContext.Default.String) + ": " + e.Value).ToList();
            File.WriteAllText(path, "{\n" + String.Join(",\n", entries) + (entries.Count > 0 ? "\n" : String.Empty) + "}\n");
        }
    }

    /// <summary>
    /// A counted literal: its 1-based line and (shortened) text.
    /// </summary>
    public sealed class FoundLiteral
    {
        /// <summary>
        /// Instantiate a found literal.
        /// </summary>
        /// <param name="line">The 1-based line.</param>
        /// <param name="text">The literal text.</param>
        public FoundLiteral(int line, string text)
        {
            Line = line;
            Text = text;
        }

        /// <summary>
        /// The 1-based line.
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// The literal text.
        /// </summary>
        public string Text { get; }
    }

    /// <summary>
    /// Source-generated JSON metadata for the few values the check writes.
    /// </summary>
    [System.Text.Json.Serialization.JsonSerializable(typeof(string))]
    internal sealed partial class JsonContext : System.Text.Json.Serialization.JsonSerializerContext
    {
    }

    /// <summary>
    /// scripts/i18n-check.json: the roots scanned for literals and the key prefixes built at run time.
    /// </summary>
    public sealed class Config
    {
        /// <summary>
        /// Repository-relative folders whose files are scanned for hard-coded literals.
        /// </summary>
        public List<string> LiteralRoots { get; set; } = new List<string>();

        /// <summary>
        /// Key prefixes that code builds at run time, exempt from the orphan check.
        /// </summary>
        public List<string> DynamicPrefixes { get; set; } = new List<string>();

        /// <summary>
        /// Load the configuration, or an empty one when the file is missing.
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <returns>The configuration.</returns>
        public static Config Load(string path)
        {
            Config config = new Config();
            if (!File.Exists(path)) return config;
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                List<string>? target = property.Name == "literalRoots" ? config.LiteralRoots : property.Name == "dynamicPrefixes" ? config.DynamicPrefixes : null;
                if (target == null) continue;
                foreach (JsonElement item in property.Value.EnumerateArray()) target.Add(item.GetString() ?? String.Empty);
            }

            return config;
        }
    }
}

namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Rendering;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Skills.Evaluation;
    using Mux.Localization;
    using SkillCommandModel = Mux.Core.Models.SkillCommand;

    /// <summary>
    /// Settings for the non-interactive <c>mux skill</c> verb.
    /// </summary>
    public class SkillSettings : CommandSettings
    {
        /// <summary>
        /// The skill action to perform: list, show, validate, run, new, add, or trust.
        /// </summary>
        [Description("Skill action: list, show, validate, run, new, add, or trust.")]
        [CommandArgument(0, "<action>")]
        public string Action { get; set; } = string.Empty;

        /// <summary>
        /// The skill name (show/validate/run/new), the source path (add), or the trust level (trust: all,
        /// playbooks, ignore, or reset; omitted reports the current level).
        /// </summary>
        [Description("Skill name, or source path for add.")]
        [CommandArgument(1, "[name]")]
        public string? Name { get; set; }

        /// <summary>
        /// The command name for the run action.
        /// </summary>
        [Description("Command name for the run action.")]
        [CommandArgument(2, "[command]")]
        public string? Command { get; set; }

        /// <summary>
        /// Arguments appended to a run command. Repeatable via <c>--arg</c>.
        /// </summary>
        public List<string> Args { get; set; } = new List<string>();

        /// <summary>
        /// The working directory for the run action, or the directory whose project the trust action targets.
        /// </summary>
        [Description("Working directory for the run action, or the project for the trust action.")]
        [CommandOption("--cwd")]
        public string? WorkingDirectory { get; set; }

        /// <summary>
        /// Output format for list, show, and validate: text or json.
        /// </summary>
        [Description("Output format: text or json.")]
        [CommandOption("--output-format")]
        public string? OutputFormat { get; set; }

        /// <summary>
        /// Override the active config directory.
        /// </summary>
        [Description("Override the active config directory.")]
        [CommandOption("--config-dir")]
        public string? ConfigDir { get; set; }

        /// <summary>
        /// For list: show only skills in this category.
        /// </summary>
        [Description("For list: show only skills in this category.")]
        [CommandOption("--category")]
        public string? Category { get; set; }

        /// <summary>
        /// For category: clear the override so the skill uses its SKILL.md category again.
        /// </summary>
        [Description("For category: clear the override.")]
        [CommandOption("--clear")]
        public bool Clear { get; set; }

        /// <summary>
        /// For eval: the rank an expected skill must reach (default 3).
        /// </summary>
        [Description("For eval: the rank an expected skill must reach (default 3).")]
        [CommandOption("--top")]
        public int? Top { get; set; }

        /// <summary>
        /// For eval: a JSON file of evaluation cases to use instead of the built-in ones.
        /// </summary>
        [Description("For eval: a JSON file of cases to use instead of the built-in ones.")]
        [CommandOption("--cases")]
        public string? CasesFile { get; set; }

        /// <summary>
        /// For eval: ask the model instead of ranking lexically (one call per case; costs tokens).
        /// </summary>
        [Description("For eval: ask the model which skill it would use (one call per case).")]
        [CommandOption("--live")]
        public bool Live { get; set; }

        /// <summary>
        /// For eval --live: the endpoint to ask (default: the default endpoint).
        /// </summary>
        [Description("For eval --live: the endpoint to ask.")]
        [CommandOption("--endpoint")]
        public string? Endpoint { get; set; }
    }

    /// <summary>
    /// Lists, shows, validates, runs, creates, and imports skills from the command line, giving automation
    /// the same deterministic contract the interactive agent uses.
    /// </summary>
    public class SkillCommand : AsyncCommand<SkillSettings>
    {
        /// <inheritdoc />
        public override async Task<int> ExecuteAsync(CommandContext context, SkillSettings settings, CancellationToken cancellationToken)
        {
            using IDisposable configScope = SettingsLoader.PushConfigDirectoryOverride(settings.ConfigDir);

            bool json;
            try
            {
                json = CommandRuntimeResolver.ParseOutputFormat(settings.OutputFormat, OutputFormatEnum.Text, OutputFormatEnum.Json) == OutputFormatEnum.Json;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }

            SettingsLoader.EnsureConfigDirectory();
            MuxSettings muxSettings = SettingsLoader.LoadSettings();
            string skillsDirectory = SettingsLoader.ResolveSkillsDirectory(muxSettings);
            string action = (settings.Action ?? string.Empty).Trim().ToLowerInvariant();

            try
            {
                switch (action)
                {
                    case "list":
                        return HandleList(skillsDirectory, json, settings.Category);
                    case "category":
                        return HandleCategory(skillsDirectory, settings.Name, settings.Command, settings.Clear, json);
                    case "categories":
                        return HandleCategories(skillsDirectory, json);
                    case "show":
                        return HandleShow(skillsDirectory, settings.Name, json);
                    case "validate":
                        return HandleValidate(skillsDirectory, settings.Name, json);
                    case "new":
                        return HandleNew(skillsDirectory, settings.Name);
                    case "add":
                        return HandleAdd(skillsDirectory, settings.Name);
                    case "run":
                        return await HandleRunAsync(skillsDirectory, settings, cancellationToken).ConfigureAwait(false);
                    case "trust":
                        return HandleTrust(settings.Name, settings.WorkingDirectory, json);
                    case "eval":
                        return await HandleEvalAsync(skillsDirectory, settings, muxSettings, json, cancellationToken).ConfigureAwait(false);
                    default:
                        Console.Error.WriteLine(Loc.T("cli.skill.usage"));
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(Loc.T("cli.skill.error", ex.Message));
                return 1;
            }
        }

        // A whole-number percentage with no culture-specific spacing ("100%", never "100 %").
        private static string Percent(double rate)
        {
            return Math.Round(rate * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        }

        private static async Task<int> HandleEvalAsync(string skillsDirectory, SkillSettings settings, MuxSettings muxSettings, bool json, CancellationToken cancellationToken)
        {
            string? caseId = settings.Name;
            int? top = settings.Top;
            string? casesFile = settings.CasesFile;
            IReadOnlyList<SkillEvalCase> cases;
            try
            {
                cases = string.IsNullOrWhiteSpace(casesFile)
                    ? SkillSelectionEvaluator.LoadBuiltInCases()
                    : SkillSelectionEvaluator.ParseCases(File.ReadAllText(casesFile));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException || ex is ArgumentException)
            {
                Console.Error.WriteLine(Loc.T("cli.skill.evalCasesUnreadable", ex.Message));
                return 1;
            }

            if (!string.IsNullOrWhiteSpace(caseId))
            {
                cases = cases.Where(c => string.Equals(c.Id, caseId, StringComparison.OrdinalIgnoreCase)).ToList();
                if (cases.Count == 0)
                {
                    Console.Error.WriteLine(Loc.T("cli.skill.evalCaseNotFound", caseId));
                    return 1;
                }
            }

            SkillSelectionEvaluator evaluator = new SkillSelectionEvaluator(new SkillLoader(skillsDirectory).Discover());
            if (top.HasValue) evaluator.TopN = top.Value;
            SkillEvalReport report;
            string mode = "lexical";
            if (settings.Live)
            {
                if (top.HasValue)
                {
                    Console.Error.WriteLine(Loc.T("cli.skill.evalTopWithLive"));
                    return 1;
                }

                EndpointConfig endpoint;
                try
                {
                    endpoint = SettingsLoader.ResolveEndpoint(SettingsLoader.LoadEndpoints(), settings.Endpoint, null, null, null, null, null);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                {
                    Console.Error.WriteLine(ex.Message);
                    return 1;
                }

                evaluator.TopN = 1;
                mode = "live:" + endpoint.Name;
                using (Mux.Core.Llm.LlmClient client = new Mux.Core.Llm.LlmClient(endpoint, muxSettings.IgnoreCertErrors))
                {
                    SkillModelChooser chooser = new SkillModelChooser(client.SendAsync);
                    int index = 0;
                    report = await evaluator.EvaluateAsync(cases, async (SkillEvalCase evalCase, IReadOnlyList<Skill> listed, CancellationToken token) =>
                    {
                        index++;
                        if (!json) Console.Error.Write("\r" + Loc.Plural("cli.skill.evalAsking", cases.Count, endpoint.Name, index));
                        try
                        {
                            return await chooser.ChooseAsync(evalCase, listed, token).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException || ex is InvalidOperationException || ex is TimeoutException || (ex is OperationCanceledException && !token.IsCancellationRequested))
                        {
                            Console.Error.WriteLine();
                            Console.Error.WriteLine(Loc.T("cli.skill.evalModelFailed", evalCase.Id, ex.Message));
                            return new List<string>();
                        }
                    }, cancellationToken).ConfigureAwait(false);
                    if (!json) Console.Error.WriteLine();
                }
            }
            else
            {
                report = evaluator.Evaluate(cases);
            }

            List<SkillCollision> collisions = evaluator.FindCollisions(0.8);

            if (json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(new
                {
                    success = report.Passed == report.Results.Count,
                    mode,
                    cases = report.Results.Count,
                    passed = report.Passed,
                    top = report.TopN,
                    top1Rate = Math.Round(report.Top1Rate, 4),
                    topNRate = Math.Round(report.TopNRate, 4),
                    results = report.Results.Select(r => new
                    {
                        id = r.Case.Id,
                        prompt = r.Case.Prompt,
                        expect = r.Case.Expect,
                        passed = r.Passed,
                        rank = r.Rank,
                        matched = r.Matched,
                        notListed = r.NotListed,
                        wronglyListed = r.WronglyListed,
                        listed = r.ListedCount,
                        topSkills = r.Top,
                        error = r.Error
                    }),
                    collisions = collisions.Select(c => new { first = c.First, second = c.Second, similarity = Math.Round(c.Similarity, 3) })
                }));
                return report.Passed == report.Results.Count ? 0 : 1;
            }

            bool single = cases.Count == 1;
            foreach (SkillEvalCaseResult result in report.Results)
            {
                if (result.Passed && !single) continue;

                Console.WriteLine(Loc.T(result.Passed ? "cli.skill.evalPass" : "cli.skill.evalFail", result.Case.Id, result.Case.Prompt));
                if (!string.IsNullOrEmpty(result.Error))
                {
                    Console.WriteLine(Loc.T("cli.skill.evalError", result.Error));
                    continue;
                }

                Console.WriteLine(Loc.Plural("cli.skill.evalExpected", result.ListedCount, string.Join(Loc.T("cli.skill.evalOr"), result.Case.Expect), result.Rank == 0 ? Loc.T("cli.skill.evalRankNone") : result.Rank.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                if (result.NotListed.Count > 0) Console.WriteLine(Loc.T("cli.skill.evalNotListed", string.Join(", ", result.NotListed)));
                if (result.WronglyListed.Count > 0) Console.WriteLine(Loc.T("cli.skill.evalWronglyListed", string.Join(", ", result.WronglyListed)));
                Console.WriteLine(Loc.T("cli.skill.evalTop", string.Join(", ", result.Top)));
            }

            Console.WriteLine();
            Console.WriteLine(settings.Live
                ? Loc.Plural("cli.skill.evalSummaryLive", report.Results.Count, report.Passed, mode.Substring(5), Percent(report.Top1Rate), report.GatingFailures.Count)
                : Loc.Plural("cli.skill.evalSummary", report.Results.Count, report.Passed, Percent(report.Top1Rate), report.TopN, Percent(report.TopNRate), report.GatingFailures.Count));
            if (collisions.Count > 0)
            {
                Console.WriteLine(Loc.T("cli.skill.evalSimilar"));
                foreach (SkillCollision collision in collisions)
                {
                    Console.WriteLine($"  {collision.First} ~ {collision.Second}  {collision.Similarity:0.00}");
                }
            }

            return report.Passed == report.Results.Count ? 0 : 1;
        }

        private static int HandleTrust(string? level, string? workingDirectory, bool json)
        {
            string directory = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory!;
            string root = SkillRuntime.ResolveProjectRoot(directory) ?? directory;
            ProjectTrustStore store = new ProjectTrustStore(SettingsLoader.GetTrustedProjectsPath());

            if (!string.IsNullOrWhiteSpace(level))
            {
                if (!ProjectTrustStore.TryParseLevel(level, out Mux.Core.Enums.ProjectTrustLevelEnum parsed))
                {
                    Console.Error.WriteLine(Loc.T("cli.skill.unknownTrustLevel", level));
                    return 1;
                }

                store.SetLevel(root, parsed);
            }

            string current = ProjectTrustStore.ToWireName(store.GetLevel(root));
            if (json)
            {
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { projectRoot = root, level = current }));
            }
            else
            {
                Console.WriteLine($"{root}: {current}");
            }

            return 0;
        }

        private static int HandleCategory(string skillsDirectory, string? name, string? category, bool clear, bool json)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.categoryUsage"));
                return 1;
            }

            if (clear && !string.IsNullOrWhiteSpace(category))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.categoryConflict"));
                return 1;
            }

            string path = Path.Combine(skillsDirectory, name);
            if (!SkillManager.IsValidId(name) || !File.Exists(Path.Combine(path, "SKILL.md")))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.notFound", name, skillsDirectory));
                return 1;
            }

            SkillManager manager = new SkillManager(skillsDirectory);
            if (clear || !string.IsNullOrWhiteSpace(category))
            {
                if (!SkillCategories.TryParse(category, out string? _, out string error))
                {
                    Console.Error.WriteLine(error);
                    return 1;
                }

                manager.SetCategory(name, clear ? null : category);
            }

            Skill skill = new SkillLoader(skillsDirectory).Load(path);
            skill.CategoryOverride = manager.GetCategoryOverride(name);
            if (json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(new
                {
                    success = true,
                    name = skill.Manifest.Name,
                    category = skill.Category,
                    fileCategory = skill.Manifest.Category,
                    overridden = skill.CategoryOverride != null
                }));
            }
            else
            {
                Console.WriteLine(skill.CategoryOverride != null
                    ? Loc.T("cli.skill.categoryOverridden", skill.Manifest.Name, skill.Category, skill.Manifest.Category.Length > 0 ? skill.Manifest.Category : Loc.T("cli.skill.categoryNothing"))
                    : $"{skill.Manifest.Name}: {skill.Category}");
            }

            return 0;
        }

        private static int HandleCategories(string skillsDirectory, bool json)
        {
            IReadOnlyList<Skill> skills = new SkillLoader(skillsDirectory).Discover();
            SkillCategories.ApplyOverrides(skills);
            List<SkillCategoryCount> counts = SkillCategories.Count(skills);
            if (json)
            {
                List<object> rows = new List<object>();
                foreach (SkillCategoryCount count in counts)
                {
                    rows.Add(new { category = count.Category, count = count.Count, known = count.Known });
                }

                Console.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, categories = rows, known = SkillCategories.Known }));
                return 0;
            }

            if (counts.Count == 0)
            {
                Console.WriteLine(Loc.T("cli.skill.noSkills", skillsDirectory));
                return 0;
            }

            foreach (SkillCategoryCount count in counts)
            {
                Console.WriteLine($"{count.Category}\t{count.Count}");
            }

            return 0;
        }

        private static int HandleList(string skillsDirectory, bool json, string? categoryFilter)
        {
            List<Skill> skills = new List<Skill>(new SkillLoader(skillsDirectory).Discover());
            Dictionary<string, bool> enabled = LoadEnabledMap();
            SkillCategories.ApplyOverrides(skills);
            if (!string.IsNullOrWhiteSpace(categoryFilter))
            {
                string wanted = SkillCategories.Normalize(categoryFilter) ?? string.Empty;
                skills = skills.FindAll(s => string.Equals(s.Category, wanted, StringComparison.Ordinal));
            }

            if (json)
            {
                List<object> rows = new List<object>();
                foreach (Skill skill in skills)
                {
                    rows.Add(new
                    {
                        name = skill.Manifest.Name,
                        valid = skill.IsValid,
                        enabled = IsEnabled(enabled, skill),
                        category = skill.Category,
                        categoryOverridden = skill.CategoryOverride != null,
                        commands = skill.Manifest.Commands.Count,
                        tags = skill.Manifest.Tags
                    });
                }

                Console.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, skillsDirectory, skills = rows }));
                return 0;
            }

            if (skills.Count == 0)
            {
                Console.WriteLine(Loc.T("cli.skill.noSkills", skillsDirectory));
                return 0;
            }

            foreach (Skill skill in skills)
            {
                string state = Loc.T(!skill.IsValid ? "cli.skill.stateInvalid" : (IsEnabled(enabled, skill) ? "cli.skill.stateEnabled" : "cli.skill.stateDisabled"));
                Console.WriteLine(Loc.Plural("cli.skill.listRow", skill.Manifest.Commands.Count, skill.Manifest.Name, state, skill.Category, skill.Manifest.Description));
            }

            return 0;
        }

        private static int HandleShow(string skillsDirectory, string? name, bool json)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.showUsage"));
                return 1;
            }

            Skill skill = new SkillLoader(skillsDirectory).Load(Path.Combine(skillsDirectory, name));
            skill.CategoryOverride = new SkillManager(skillsDirectory).GetCategoryOverride(name);

            if (json)
            {
                List<object> commands = new List<object>();
                foreach (SkillCommandModel command in skill.Manifest.Commands)
                {
                    commands.Add(new { name = command.Name, description = command.Description, interpreter = command.Interpreter });
                }

                Console.WriteLine(StructuredOutputFormatter.FormatObject(new
                {
                    success = skill.IsValid,
                    name = skill.Manifest.Name,
                    title = skill.Manifest.Title,
                    description = skill.Manifest.Description,
                    version = skill.Manifest.Version,
                    category = skill.Category,
                    categoryOverridden = skill.CategoryOverride != null,
                    mutating = skill.Manifest.Mutating,
                    source = skill.Manifest.Source,
                    license = skill.Manifest.License,
                    valid = skill.IsValid,
                    errors = skill.Validation.Errors,
                    commands,
                    directory = SkillPathResolver.NormalizeFolder(skill.DirectoryPath),
                    files = SkillPathResolver.ListFiles(skill.DirectoryPath, out _),
                    body = SkillPathResolver.Substitute(skill.Body, skill.DirectoryPath)
                }));
                return skill.IsValid ? 0 : 1;
            }

            Console.WriteLine(Loc.T("cli.skill.showName", skill.Manifest.Name));
            Console.WriteLine(Loc.T("cli.skill.showTitle", skill.Manifest.Title));
            Console.WriteLine(Loc.T("cli.skill.showDescription", skill.Manifest.Description));
            Console.WriteLine(Loc.T("cli.skill.showVersion", skill.Manifest.Version));
            Console.WriteLine(Loc.T(skill.CategoryOverride != null ? "cli.skill.showCategoryOverridden" : "cli.skill.showCategory", skill.Category));
            Console.WriteLine(Loc.T("cli.skill.showMutating", skill.Manifest.Mutating));
            if (skill.Manifest.Source.Length > 0) Console.WriteLine(Loc.T("cli.skill.showSource", skill.Manifest.Source));
            if (skill.Manifest.License.Length > 0) Console.WriteLine(Loc.T("cli.skill.showLicense", skill.Manifest.License));
            Console.WriteLine(Loc.T("cli.skill.showValid", skill.IsValid));
            Console.WriteLine(Loc.T("cli.skill.showDirectory", SkillPathResolver.NormalizeFolder(skill.DirectoryPath)));
            List<string> bundledFiles = SkillPathResolver.ListFiles(skill.DirectoryPath, out bool filesTruncated);
            if (bundledFiles.Count > 0)
            {
                Console.WriteLine(Loc.T("cli.skill.showFiles", string.Join(", ", bundledFiles) + (filesTruncated ? ", ..." : string.Empty)));
            }

            if (!skill.IsValid)
            {
                foreach (string error in skill.Validation.Errors)
                {
                    Console.WriteLine("  - " + error);
                }
            }

            Console.WriteLine(Loc.T("cli.skill.showCommands"));
            foreach (SkillCommandModel command in skill.Manifest.Commands)
            {
                Console.WriteLine(Loc.T("cli.skill.showCommand", command.Name, command.Interpreter, command.Description));
            }

            string shownBody = SkillPathResolver.Substitute(skill.Body, skill.DirectoryPath).Trim();
            if (shownBody.Length > 0)
            {
                Console.WriteLine();
                Console.WriteLine(shownBody);
            }

            return skill.IsValid ? 0 : 1;
        }

        private static int HandleValidate(string skillsDirectory, string? name, bool json)
        {
            List<Skill> skills = new List<Skill>();
            if (!string.IsNullOrWhiteSpace(name))
            {
                skills.Add(new SkillLoader(skillsDirectory).Load(Path.Combine(skillsDirectory, name)));
            }
            else
            {
                skills.AddRange(new SkillLoader(skillsDirectory).Discover());
            }

            int invalid = 0;
            List<object> results = new List<object>();
            foreach (Skill skill in skills)
            {
                if (!skill.IsValid)
                {
                    invalid++;
                }

                results.Add(new { name = skill.Manifest.Name, valid = skill.IsValid, errors = skill.Validation.Errors });
                if (!json)
                {
                    Console.WriteLine(Loc.T(skill.IsValid ? "cli.skill.validateOk" : "cli.skill.validateInvalid", skill.Manifest.Name));
                    foreach (string error in skill.Validation.Errors)
                    {
                        Console.WriteLine("  - " + error);
                    }
                }
            }

            if (json)
            {
                Console.WriteLine(StructuredOutputFormatter.FormatObject(new { success = invalid == 0, invalid, results }));
            }

            return invalid == 0 ? 0 : 1;
        }

        private static int HandleNew(string skillsDirectory, string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.newUsage"));
                return 1;
            }

            SkillScaffold scaffold = new SkillScaffold { Id = name, Title = name, Description = string.Empty, Mutating = true, Interpreter = "pwsh" };
            string dir = new SkillManager(skillsDirectory).Create(scaffold);
            Console.WriteLine(Loc.T("cli.skill.created", Path.Combine(dir, "SKILL.md")));
            return 0;
        }

        private static int HandleAdd(string skillsDirectory, string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.addUsage"));
                return 1;
            }

            string id = new SkillManager(skillsDirectory).Import(path, null);
            Console.WriteLine(Loc.T("cli.skill.imported", id));
            return 0;
        }

        private static async Task<int> HandleRunAsync(string skillsDirectory, SkillSettings settings, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(settings.Name) || string.IsNullOrWhiteSpace(settings.Command))
            {
                Console.Error.WriteLine(Loc.T("cli.skill.runUsage"));
                return 1;
            }

            Skill skill = new SkillLoader(skillsDirectory).Load(Path.Combine(skillsDirectory, settings.Name));
            if (!skill.IsValid)
            {
                Console.Error.WriteLine(Loc.T("cli.skill.invalid", settings.Name, string.Join("; ", skill.Validation.Errors)));
                return 1;
            }

            SkillCommandModel? command = FindCommand(skill, settings.Command!);
            if (command == null)
            {
                Console.Error.WriteLine(Loc.T("cli.skill.noCommand", settings.Name, settings.Command));
                return 1;
            }

            string cwd = string.IsNullOrWhiteSpace(settings.WorkingDirectory) ? Directory.GetCurrentDirectory() : settings.WorkingDirectory!;
            ToolResult result = await new SkillExecutor()
                .ExecuteAsync("cli", skill, command, settings.Args, cwd, cancellationToken)
                .ConfigureAwait(false);

            Console.WriteLine(result.Content);
            return result.Success ? 0 : 1;
        }

        private static SkillCommandModel? FindCommand(Skill skill, string commandName)
        {
            foreach (SkillCommandModel command in skill.Manifest.Commands)
            {
                if (string.Equals(command.Name, commandName, StringComparison.OrdinalIgnoreCase))
                {
                    return command;
                }
            }

            return null;
        }

        private static Dictionary<string, bool> LoadEnabledMap()
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (SkillIndexEntry entry in SettingsLoader.LoadSkillIndex())
            {
                if (!string.IsNullOrWhiteSpace(entry.Id))
                {
                    map[entry.Id] = entry.Enabled;
                }
            }

            return map;
        }

        private static bool IsEnabled(Dictionary<string, bool> map, Skill skill)
        {
            return map.TryGetValue(skill.Manifest.Name, out bool enabled) ? enabled : skill.Manifest.Enabled;
        }
    }
}

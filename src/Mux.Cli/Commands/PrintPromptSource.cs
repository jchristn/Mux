namespace Mux.Cli.Commands
{
    using System;
    using System.Text.Json;
    using System.Threading;
    using Mux.Core.Models;
    using Mux.Core.Skills;
    using Mux.Core.Utility;

    /// <summary>
    /// Reads the prompts of a <c>mux print</c> run and expands the skill invocations and file mentions in them. Stateless.
    /// </summary>
    internal static class PrintPromptSource
    {
        /// <summary>
        /// Resolves the prompt from the command argument or stdin.
        /// </summary>
        /// <param name="settings">The print command settings. Must not be null.</param>
        /// <returns>The resolved prompt, or an empty string when there is none.</returns>
        internal static string ResolvePrompt(PrintSettings settings)
        {
            if (!string.IsNullOrWhiteSpace(settings.Prompt))
            {
                return settings.Prompt!;
            }

            if (Console.IsInputRedirected)
            {
                return Console.In.ReadToEnd();
            }

            return string.Empty;
        }

        /// <summary>
        /// Reads the prompt from one <c>--input-format jsonl</c> record: a JSON string, or an object with a <c>prompt</c>,
        /// <c>text</c>, or <c>content</c> string.
        /// </summary>
        /// <param name="line">The input line. Must not be null.</param>
        /// <returns>The prompt.</returns>
        /// <exception cref="JsonException">Thrown when the line is not valid JSON.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the record holds no prompt.</exception>
        internal static string ExtractTurnPrompt(string line)
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.String)
            {
                return root.GetString() ?? string.Empty;
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (string key in new string[] { "prompt", "text", "content" })
                {
                    if (root.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                    {
                        return value.GetString() ?? string.Empty;
                    }
                }

                throw new InvalidOperationException("input record must contain a 'prompt', 'text', or 'content' string field.");
            }

            throw new InvalidOperationException("input record must be a JSON object or a JSON string.");
        }

        /// <summary>
        /// Resolves @path mentions on the prompt as typed (reporting what was attached on stderr), expands a skill
        /// invocation, and appends the attachment block to whatever text results, so a mention passed to a skill is
        /// attached rather than swallowed into the skill's arguments.
        /// </summary>
        /// <param name="prompt">The prompt as typed.</param>
        /// <param name="skills">The run's skills, or null when skills are disabled.</param>
        /// <param name="runtime">The resolved runtime. Must not be null.</param>
        /// <param name="cancellationToken">A token to cancel reading the mentioned files.</param>
        /// <returns>The prompt to send.</returns>
        internal static string ExpandPrompt(string prompt, SkillRuntime? skills, ResolvedRuntime runtime, CancellationToken cancellationToken)
        {
            string expanded = ExpandSkillInvocation(prompt, skills, runtime.WorkingDirectory);
            if (string.IsNullOrEmpty(prompt) || prompt.IndexOf('@') < 0)
            {
                return expanded;
            }

            Mux.Core.Context.FileMentionResolver resolver = new Mux.Core.Context.FileMentionResolver(runtime.WorkingDirectory, runtime.MuxSettings.FileMentionMaxBytes);
            Mux.Core.Context.FileMentionResult mentions = resolver.ResolveAsync(prompt, cancellationToken).GetAwaiter().GetResult();
            foreach (string line in Mux.Core.Context.FileMentionResolver.Describe(mentions))
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(line));
            }

            return mentions.Block.Length == 0 ? expanded : expanded.TrimEnd() + "\n\n" + mentions.Block;
        }

        private static string ExpandSkillInvocation(string prompt, SkillRuntime? skills, string workingDirectory)
        {
            if (skills == null || !SkillInvocationExpander.TryParse(prompt, out string name, out string arguments))
            {
                return prompt;
            }

            if (!skills.TryGetSkill(name, workingDirectory, out Skill skill) || !skill.Manifest.UserInvocable)
            {
                return prompt;
            }

            return SkillInvocationExpander.Expand(skill, arguments).Prompt;
        }
    }
}

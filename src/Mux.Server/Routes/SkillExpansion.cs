namespace Mux.Server.Routes
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Handler of <c>POST /v3.0/api/skills/expand</c>: expands <c>/skill args</c> into the message that runs the skill,
    /// as every surface does. An input that names no user-invocable skill answers <c>matched: false</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class SkillExpansion
    {
        #region Public-Methods

        /// <summary>
        /// Expand the skill invocation in the request body and send the result.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>Task.</returns>
        /// <exception cref="ArgumentNullException">ctx is null.</exception>
        /// <exception cref="InvalidInputException">The input is blank or the working directory does not exist.</exception>
        public static async Task ExpandAsync(HttpContextBase ctx)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            SkillExpandRequestDto body = Api.ReadJson<SkillExpandRequestDto>(ctx);
            if (String.IsNullOrWhiteSpace(body.Input)) throw InvalidInputException.Required("input");
            string workingDirectory = String.IsNullOrWhiteSpace(body.WorkingDirectory) ? Directory.GetCurrentDirectory() : body.WorkingDirectory;
            if (!Directory.Exists(workingDirectory)) throw InvalidInputException.ForField("workingDirectory", "NotFound", "workingDirectory does not exist: " + workingDirectory);

            SkillExpandResponseDto response = new SkillExpandResponseDto();
            MuxSettings settings;
            try { settings = SettingsLoader.LoadSettings(); } catch (Exception) { settings = new MuxSettings(); }
            if (settings.SkillsEnabled && SkillInvocationExpander.TryParse(body.Input, out string name, out string arguments))
            {
                using (SkillRuntime runtime = SkillRuntime.FromSettings(settings, () => { }))
                {
                    await runtime.RefreshNowAsync(ctx.Token).ConfigureAwait(false);
                    if (runtime.TryGetSkill(name, workingDirectory, out Skill skill) && skill.Manifest.UserInvocable)
                    {
                        SkillInvocation invocation = SkillInvocationExpander.Expand(skill, arguments);
                        response.Matched = true;
                        response.Skill = invocation.SkillName;
                        response.Arguments = invocation.Arguments;
                        response.Prompt = invocation.Prompt;
                        response.IsPlaybook = invocation.IsPlaybook;
                    }
                }
            }

            await Api.OkAsync(ctx, response).ConfigureAwait(false);
        }

        #endregion
    }
}

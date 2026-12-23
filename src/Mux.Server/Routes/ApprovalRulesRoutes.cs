namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Settings;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;

    /// <summary>
    /// Routes for the user's approval rules (<c>approvalRules</c> in settings.json): read them with the project's rules
    /// for a working directory, and replace them. The same rules the terminal <c>/permissions</c> view, the desktop
    /// editor, and every run use. Changes through the Mux Cloud relay are allowed (a remote user has the same rights as
    /// a local one).
    /// </summary>
    public sealed class ApprovalRulesRoutes
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        private readonly Func<ApprovalRuleStore> _StoreFactory;
        private readonly Administration.ServerAdministration? _Admin;

        #endregion

        #region Constructors-and-Factories

        /// <summary>Instantiate.</summary>
        /// <param name="admin">The server's administration state; a save is recorded in its audit log. Null records none.</param>
        /// <param name="storeFactory">Creates the rule store; null uses the active configuration directory.</param>
        public ApprovalRulesRoutes(Administration.ServerAdministration? admin = null, Func<ApprovalRuleStore>? storeFactory = null)
        {
            _Admin = admin;
            _StoreFactory = storeFactory ?? (() => new ApprovalRuleStore());
        }

        #endregion

        #region Public-Methods

        /// <summary>Register routes.</summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="routes"/> is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));

            routes.Get("/v3.0/api/settings/approval-rules", async (req) =>
            {
                string? requested = req.Http.Request.Query.Elements["workingDirectory"];
                string directory = string.IsNullOrWhiteSpace(requested) ? Directory.GetCurrentDirectory() : Uri.UnescapeDataString(requested!);
                if (!Directory.Exists(directory))
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "workingDirectory does not exist: " + directory);
                }

                List<ApprovalRule> rules = await _StoreFactory().LoadAsync(req.Http.Token).ConfigureAwait(false);
                req.Http.Response.StatusCode = 200;
                return Build(rules, directory);
            }, Documentation.SettingsApiDoc.ApprovalRulesGet);

            routes.Put("/v3.0/api/settings/approval-rules", async (req) =>
            {
                ApprovalRulesRequest? body;
                try
                {
                    body = JsonSerializer.Deserialize<ApprovalRulesRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (JsonException)
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (body?.Rules == null)
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "'rules' is required (an empty list removes every rule).");
                }

                List<ApprovalRule?> rules = new List<ApprovalRule?>();
                List<string> errors = new List<string>();
                for (int i = 0; i < body.Rules.Count; i++)
                {
                    ApprovalRuleDto? dto = body.Rules[i];
                    if (dto == null)
                    {
                        errors.Add("rule " + (i + 1) + ": is null");
                        continue;
                    }

                    ApprovalRule? rule = dto.ToRule(out string error);
                    if (rule == null) errors.Add("rule " + (i + 1) + ": " + error);
                    rules.Add(rule);
                }

                if (errors.Count == 0) errors.AddRange(ApprovalRuleValidator.Validate(rules));
                if (errors.Count > 0)
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "The approval rules are not valid: " + string.Join("; ", errors));
                }

                try
                {
                    List<ApprovalRule> saved = await _StoreFactory().SaveAsync(rules, req.Http.Token).ConfigureAwait(false);
                    if (_Admin?.Audit != null)
                    {
                        await _Admin.Audit.RecordAsync(Administration.AuditEventTypes.SettingsUpdated, Administration.AuditRecorder.Success, req.Http, "approvalRules", "PUT /v3.0/api/settings/approval-rules", null, req.Http.Token).ConfigureAwait(false);
                    }

                    req.Http.Response.StatusCode = 200;
                    return Build(saved, Directory.GetCurrentDirectory());
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                    req.Http.Response.StatusCode = 500;
                    return new ApiError("SaveFailed", "Could not save the approval rules: " + ex.Message);
                }
            }, Documentation.SettingsApiDoc.ApprovalRulesPut);
        }

        #endregion

        #region Private-Methods

        private static ApprovalRulesDto Build(List<ApprovalRule> rules, string workingDirectory)
        {
            ProjectSettingsSnapshot project = new ProjectSettingsLoader().Load(workingDirectory);
            ApprovalRuleLoadResult effective = ApprovalRuleLoader.Combine(rules, project);
            ApprovalRulesDto dto = new ApprovalRulesDto
            {
                ProjectRoot = project.ProjectRoot,
                ProjectFile = project.FilePath,
                ProjectTrusted = project.IsTrusted,
                Warnings = effective.Warnings
            };

            foreach (ApprovalRule rule in rules) dto.Rules.Add(ApprovalRuleDto.From(rule));
            foreach (ApprovalRule rule in ApprovalRuleValidator.NormalizeList(project.Settings.ApprovalRules, ApprovalRuleSourceEnum.Project))
            {
                dto.ProjectRules.Add(ApprovalRuleDto.From(rule, rule.Action != ApprovalRuleActionEnum.Allow || project.IsTrusted));
            }

            return dto;
        }

        #endregion
    }
}

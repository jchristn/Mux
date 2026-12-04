import * as vscode from 'vscode';
import type { RequestBody } from '@mux/sdk/rest';
import { ApiClient } from '../api/ApiClient';
import { EndpointDetail, EndpointHeader, EndpointSummary, McpServer, MuxServerSettings, PromptCatalogEntry, PromptProfile, SkillSummary, Subagent } from '../api/types';
import { MuxServerLifecycle } from '../server/lifecycle';
import { logError } from '../util/logger';
import { FormField, FormPanel } from './FormPanel';
import { formatMcpValidation } from './mcpValidation';
import { isValidSkillCategory, KNOWN_SKILL_CATEGORIES, normalizeSkillCategory } from './skillCategories';
import { ManageNode } from './ManageTree';

/** Adapter types the endpoint form offers, matching the server's kebab-case values. */
const ADAPTERS = ['ollama', 'ollama-cloud', 'xai', 'openai', 'openai-compatible', 'vllm', 'anthropic', 'gemini', 'azure-openai', 'vertex', 'bedrock'];

/** Splits a textarea value into trimmed, non-empty lines. */
function splitLines(value: string): string[] {
    return value
        .split('\n')
        .map((line) => line.trim())
        .filter((line) => line.length > 0);
}

/** Renders an endpoint's headers as "Name: Value" lines for the custom-headers editor (values are blanked on read). */
function endpointHeadersToText(headers: EndpointHeader[] | undefined): string {
    return (headers ?? [])
        .map((h) => (h.value && h.value.length > 0 ? `${h.key}: ${h.value}` : `${h.key}:`))
        .join('\n');
}

/** Parses "Name: Value" lines into header entries, splitting on the first colon; a blank value preserves the stored one server-side. */
function endpointTextToHeaders(value: string): Array<{ key: string; value: string }> {
    return splitLines(value)
        .map((line) => {
            const idx = line.indexOf(':');
            const key = (idx < 0 ? line : line.slice(0, idx)).trim();
            const val = idx < 0 ? '' : line.slice(idx + 1).trim();
            return { key, value: val };
        })
        .filter((h) => h.key.length > 0);
}

/**
 * The management actions the tree's context menus invoke. Each obtains a client, mutates through the REST API
 * (the same one the dashboard and CLI use), and refreshes the tree. Each record is created, replaced, or deleted by
 * its own `/v3.0` route, addressed by id; a blank secret preserves the stored one. Errors surface as a message
 * rather than failing silently.
 */
export class ManageActions {
    private readonly lifecycle: MuxServerLifecycle;
    private readonly refresh: () => void;

    /**
     * Creates the action set.
     *
     * @param lifecycle The server lifecycle used to obtain a client.
     * @param refresh Callback that repaints the management tree after a change.
     */
    public constructor(lifecycle: MuxServerLifecycle, refresh: () => void) {
        this.lifecycle = lifecycle;
        this.refresh = refresh;
    }

    /** Adds a new endpoint. */
    public addEndpoint(): Promise<void> {
        return this.editEndpointForm(undefined);
    }

    /** Edits the endpoint on a tree node. */
    public async editEndpoint(node: ManageNode): Promise<void> {
        const summary = node.data as EndpointSummary | undefined;
        if (!summary) {
            return;
        }

        await this.withClient(async (client) => {
            const all = await client.getEndpointDetails();
            const existing = all.find((e) => e.id === summary.id) ?? all.find((e) => e.name === summary.name);
            await this.editEndpointFormWith(client, existing);
        });
    }

    /**
     * Asks the endpoint's backend which models its credentials can use and adds the chosen ones as new endpoints
     * (copies of this one, made on the server so stored keys carry over).
     */
    public async importModels(node: ManageNode): Promise<void> {
        const summary = node.data as EndpointSummary | undefined;
        if (!summary) {
            return;
        }

        await this.withClient(async (client) => {
            const listing = await vscode.window.withProgress(
                { location: vscode.ProgressLocation.Notification, title: vscode.l10n.t('Asking {0} for its models…', summary.name) },
                () => client.getEndpointModels(summary.id ?? summary.name),
            );
            if (!listing.success) {
                void vscode.window.showWarningMessage(listing.errorMessage || vscode.l10n.t('The backend did not list its models.'));
                return;
            }

            const all = await client.getEndpointDetails();
            const source = all.find((e) => e.id === summary.id);
            const sameBackend = (e: EndpointDetail): boolean => !!source && e.adapterType === source.adapterType
                && (e.baseUrl ?? '').replace(/\/+$/, '') === (source.baseUrl ?? '').replace(/\/+$/, '');
            const configured = new Set(all.filter(sameBackend).map((e) => (e.model ?? '').toLowerCase()));
            const fresh = listing.models.filter((m) => !configured.has(m.toLowerCase()));
            if (fresh.length === 0) {
                void vscode.window.showInformationMessage(vscode.l10n.t('No new models found on {0}.', summary.name));
                return;
            }

            const picked = await vscode.window.showQuickPick(fresh.map((m) => ({ label: m })), {
                canPickMany: true,
                placeHolder: vscode.l10n.t('Models to add as endpoints (each copies {0}\'s settings and credentials)', summary.name),
            });
            if (!picked || picked.length === 0) {
                return;
            }

            await client.importEndpointModels(summary.id ?? summary.name, picked.map((p) => p.label));
            this.refresh();
            void vscode.window.showInformationMessage(vscode.l10n.t('Added {0} endpoint(s).', picked.length));
        });
    }

    private editEndpointForm(existing: EndpointDetail | undefined): Promise<void> {
        return this.withClient((client) => this.editEndpointFormWith(client, existing));
    }

    private async editEndpointFormWith(client: ApiClient, existing: EndpointDetail | undefined): Promise<void> {
        // The Chat Completions adapters and Ollama honor a configurable auth placement (the openai adapter speaks
        // the OpenAI Responses API and always sends a bearer key); everything except the cloud-IAM adapters
        // (vertex/bedrock) takes an API key and custom headers. These drive the adaptive visibility.
        const openAiFamily = ['ollama', 'openai-compatible', 'vllm'];
        const usesKey = [...openAiFamily, 'openai', 'ollama-cloud', 'xai', 'anthropic', 'gemini', 'azure-openai'];

        const fields: FormField[] = [
            { key: 'Name', label: vscode.l10n.t('Name'), type: 'text', value: existing?.name ?? '', required: true },
            { key: 'AdapterType', label: vscode.l10n.t('Adapter'), type: 'select', options: ADAPTERS, value: existing?.adapterType ?? 'openai-compatible' },
            { key: 'BaseUrl', label: vscode.l10n.t('Base URL'), type: 'text', value: existing?.baseUrl ?? '', hint: vscode.l10n.t('The API base URL, e.g. http://localhost:11434/v1') },
            { key: 'Model', label: vscode.l10n.t('Model'), type: 'text', value: existing?.model ?? '', required: true },
            { key: 'AuthPlacement', label: vscode.l10n.t('API key placement'), type: 'select', options: ['bearer', 'header', 'query'], value: existing?.authPlacement ?? 'bearer', hint: vscode.l10n.t('How the API key is sent: an Authorization: Bearer header, a custom header, or a query-string parameter.'), showIf: [{ key: 'AdapterType', anyOf: openAiFamily }] },
            { key: 'ApiKey', label: vscode.l10n.t('API key'), type: 'password', value: existing?.apiKeySet ? true : '', hint: vscode.l10n.t('Leave blank to keep the stored key.'), showIf: [{ key: 'AdapterType', anyOf: usesKey }] },
            { key: 'AuthParameterName', label: vscode.l10n.t('Parameter name'), type: 'text', value: existing?.authParameterName ?? '', hint: vscode.l10n.t('Header or query-string parameter that carries the key, e.g. x-api-key or key.'), showIf: [{ key: 'AdapterType', anyOf: openAiFamily }, { key: 'AuthPlacement', anyOf: ['header', 'query'] }] },
            { key: 'Region', label: vscode.l10n.t('Region'), type: 'text', value: existing?.region ?? '', hint: vscode.l10n.t('Cloud region, e.g. us-central1 (Vertex) or us-east-1 (Bedrock).'), showIf: [{ key: 'AdapterType', anyOf: ['vertex', 'bedrock'] }] },
            { key: 'Project', label: vscode.l10n.t('Project'), type: 'text', value: existing?.project ?? '', hint: vscode.l10n.t('Google Cloud project id.'), showIf: [{ key: 'AdapterType', anyOf: ['vertex'] }] },
            { key: 'MaxTokens', label: vscode.l10n.t('Max tokens'), type: 'number', value: existing?.maxTokens ?? 8192 },
            { key: 'Temperature', label: vscode.l10n.t('Temperature'), type: 'number', value: existing?.temperature ?? 0.1 },
            { key: 'ContextWindow', label: vscode.l10n.t('Context window'), type: 'number', value: existing?.contextWindow ?? 32768 },
            { key: 'TimeoutMs', label: vscode.l10n.t('Timeout (ms)'), type: 'number', value: existing?.timeoutMs ?? 120000 },
            { key: 'Headers', label: vscode.l10n.t('Custom headers'), type: 'textarea', value: endpointHeadersToText(existing?.headers), hint: vscode.l10n.t('Extra HTTP headers, one "Name: Value" per line. Leave a value blank to keep the stored one.'), showIf: [{ key: 'AdapterType', anyOf: usesKey }] },
            { key: 'IsDefault', label: vscode.l10n.t('Default endpoint'), type: 'checkbox', value: existing?.isDefault ?? false },
            { key: 'ToolAutoApproveSeconds', label: vscode.l10n.t('Tool auto-approve seconds (blank = global, 0 = off)'), type: 'number', value: existing?.toolAutoApproveSeconds ?? '' },
            { key: 'AutoApproveTools', label: vscode.l10n.t('Auto-approve tools for this endpoint'), type: 'checkbox', value: existing?.autoApproveTools ?? false },
            { key: 'ShowThinking', label: vscode.l10n.t('Show model thinking'), type: 'checkbox', value: existing?.showThinking ?? false },
        ];

        const result = await FormPanel.show(existing ? vscode.l10n.t('Edit endpoint') : vscode.l10n.t('Add endpoint'), fields);
        if (!result) {
            return;
        }

        const edited: RequestBody<EndpointDetail> = {
            name: String(result.Name).trim(),
            adapterType: String(result.AdapterType),
            baseUrl: result.AdapterType === 'ollama-cloud' ? 'https://ollama.com' : (String(result.BaseUrl ?? '').trim() || (result.AdapterType === 'xai' ? 'https://api.x.ai/v1' : '')),
            model: String(result.Model).trim(),
            isDefault: Boolean(result.IsDefault),
            maxTokens: Number(result.MaxTokens) || undefined,
            temperature: Number(result.Temperature),
            contextWindow: Number(result.ContextWindow) || undefined,
            timeoutMs: Number(result.TimeoutMs) || undefined,
            autoApproveTools: Boolean(result.AutoApproveTools),
            toolAutoApproveSeconds: result.ToolAutoApproveSeconds === '' || result.ToolAutoApproveSeconds == null ? null : Math.max(0, Number(result.ToolAutoApproveSeconds)),
            showThinking: Boolean(result.ShowThinking),
            authPlacement: ['ollama-cloud', 'xai', 'openai'].includes(String(result.AdapterType)) ? 'bearer' : String(result.AuthPlacement ?? 'bearer'),
            authParameterName: ['ollama-cloud', 'xai', 'openai'].includes(String(result.AdapterType)) ? '' : String(result.AuthParameterName ?? '').trim(),
            region: String(result.Region ?? '').trim(),
            project: String(result.Project ?? '').trim(),
            // Azure OpenAI uses the v1 API, so apiVersion is no longer edited; keep any stored value unchanged.
            apiVersion: String(existing?.apiVersion ?? '').trim(),
            headers: endpointTextToHeaders(String(result.Headers ?? '')),
        };

        // A blank API key preserves the stored one (write-only field), so it is sent only when typed.
        const key = String(result.ApiKey ?? '').trim();
        if (key.length > 0) {
            edited.apiKey = key;
        }

        // Patch the endpoint the form was opened from by id (a rename keeps its stored secrets), or create a new one.
        // Making it the default goes through the default route, which clears the flag on every other endpoint.
        const saved = existing?.id
            ? await client.mux.endpoints.patchEndpoint(existing.id, { ...edited, headers: edited.headers ?? [] })
            : await client.mux.endpoints.createEndpoint(edited);
        if (edited.isDefault && saved.id && !(existing?.isDefault)) {
            await client.mux.endpoints.setDefaultEndpoint(saved.id);
        }
        void vscode.window.showInformationMessage(vscode.l10n.t('Saved endpoint "{0}".', edited.name ?? ''));
        this.refresh();
    }

    /** Deletes the endpoint on a node after confirmation. */
    public async deleteEndpoint(node: ManageNode): Promise<void> {
        const summary = node.data as EndpointSummary | undefined;
        if (!summary) {
            return;
        }

        const confirm = await vscode.window.showWarningMessage(
            vscode.l10n.t('Delete endpoint "{0}"?', summary.name),
            { modal: true },
            vscode.l10n.t('Delete'),
        );
        if (!confirm) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.endpoints.deleteEndpoint(summary.id ?? summary.name);
            this.refresh();
        });
    }

    /** Sets the endpoint on a node as the default. */
    public async setDefaultEndpoint(node: ManageNode): Promise<void> {
        const summary = node.data as EndpointSummary | undefined;
        if (!summary) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.endpoints.setDefaultEndpoint(summary.id ?? summary.name);
            this.refresh();
        });
    }

    /** Adds a new MCP server. */
    public addMcpServer(): Promise<void> {
        return this.editMcpForm(undefined);
    }

    /** Edits the MCP server on a node. */
    public async editMcpServer(node: ManageNode): Promise<void> {
        const server = node.data as McpServer | undefined;
        await this.editMcpForm(server);
    }

    private editMcpForm(existing: McpServer | undefined): Promise<void> {
        return this.withClient(async (client) => {
            const fields: FormField[] = [
                { key: 'Name', label: vscode.l10n.t('Name'), type: 'text', value: existing?.name ?? '', required: true },
                { key: 'Transport', label: vscode.l10n.t('Transport'), type: 'select', options: ['stdio', 'http'], value: (existing?.transport as string) ?? 'stdio' },
                { key: 'Command', label: vscode.l10n.t('Command (stdio)'), type: 'text', value: (existing?.command as string) ?? '' },
                { key: 'Args', label: vscode.l10n.t('Args (one per line, stdio)'), type: 'textarea', value: ((existing?.args as string[]) ?? []).join('\n') },
                { key: 'Env', label: vscode.l10n.t('Env (KEY=VALUE per line, stdio)'), type: 'textarea', value: ((existing?.env as string[]) ?? []).join('\n') },
                { key: 'Url', label: vscode.l10n.t('URL (http)'), type: 'text', value: (existing?.url as string) ?? '' },
                { key: 'McpPath', label: vscode.l10n.t('MCP path (http)'), type: 'text', value: (existing?.mcpPath as string) ?? '/mcp' },
                { key: 'AuthType', label: vscode.l10n.t('Auth (http)'), type: 'select', options: ['none', 'bearer', 'apikey'], value: (existing?.authType as string) ?? 'none' },
                { key: 'AuthHeader', label: vscode.l10n.t('API key header (apikey)'), type: 'text', value: (existing?.authHeader as string) ?? 'X-API-Key' },
                { key: 'AuthSecret', label: vscode.l10n.t('Bearer token / API key'), type: 'password', value: existing?.authSecretSet ? true : '', hint: vscode.l10n.t('Leave blank to keep the stored secret.') },
            ];

            const result = await FormPanel.show(existing ? vscode.l10n.t('Edit MCP server') : vscode.l10n.t('Add MCP server'), fields);
            if (!result) {
                return;
            }

            const secret = String(result.AuthSecret ?? '').trim();
            const edited: RequestBody<McpServer> = {
                name: String(result.Name).trim(),
                transport: String(result.Transport),
                command: String(result.Command).trim() || undefined,
                args: splitLines(String(result.Args)),
                env: splitLines(String(result.Env)),
                url: String(result.Url).trim() || undefined,
                mcpPath: String(result.McpPath).trim() || undefined,
                authType: String(result.AuthType),
                authHeader: String(result.AuthHeader).trim() || undefined,
                // Blank preserves the stored secret (write-only field).
                authSecret: secret,
            };

            if (existing?.id) {
                await client.mux.mcpServers.replaceMcpServer(existing.id, edited);
            } else {
                await client.mux.mcpServers.createMcpServer(edited);
            }
            void vscode.window.showInformationMessage(vscode.l10n.t('Saved MCP server "{0}".', edited.name ?? ''));
            this.refresh();
        });
    }

    /** Validates the MCP server on a node and reports the outcome, with full failure details on request. */
    public async validateMcpServer(node: ManageNode): Promise<void> {
        const server = node.data as McpServer | undefined;
        if (!server) {
            return;
        }

        await this.withClient(async (client) => {
            const result = await vscode.window.withProgress(
                { location: vscode.ProgressLocation.Notification, title: vscode.l10n.t('Validating MCP server "{0}"…', server.name) },
                () => client.validateMcpServer(server.id ?? server.name),
            );
            if (result.connected) {
                void vscode.window.showInformationMessage(
                    vscode.l10n.t('Connected to MCP server "{0}" ({1}): {2} tools.', result.name, result.method, String(result.toolCount)),
                );
                return;
            }

            const showDetails = vscode.l10n.t('Show details');
            const choice = await vscode.window.showErrorMessage(result.error ?? vscode.l10n.t('The MCP server did not connect.'), showDetails);
            if (choice === showDetails) {
                const document = await vscode.workspace.openTextDocument({ content: formatMcpValidation(result), language: 'plaintext' });
                await vscode.window.showTextDocument(document, { preview: true });
            }
        });
    }

    /** Deletes the MCP server on a node after confirmation. */
    public async deleteMcpServer(node: ManageNode): Promise<void> {
        const server = node.data as McpServer | undefined;
        if (!server) {
            return;
        }

        const confirm = await vscode.window.showWarningMessage(
            vscode.l10n.t('Delete MCP server "{0}"?', server.name),
            { modal: true },
            vscode.l10n.t('Delete'),
        );
        if (!confirm) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.mcpServers.deleteMcpServer(server.id ?? server.name);
            this.refresh();
        });
    }

    /** Marks the prompt profile on a node as the active one. */
    public async activatePrompt(node: ManageNode): Promise<void> {
        const prompt = node.data as PromptProfile | undefined;
        if (!prompt) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.prompts.activatePromptProfile(prompt.id ?? prompt.name);
            this.refresh();
        });
    }

    /** Adds a new prompt profile. */
    public addPrompt(): Promise<void> {
        return this.editPromptForm(undefined);
    }

    /** Edits the prompt profile on a node. */
    public async editPrompt(node: ManageNode): Promise<void> {
        await this.editPromptForm(node.data as PromptProfile | undefined);
    }

    private editPromptForm(existing: PromptProfile | undefined): Promise<void> {
        return this.withClient(async (client) => {
            const all = await client.getPrompts();
            await this.showPromptForm(client, all, existing);
        });
    }

    private async showPromptForm(client: ApiClient, all: PromptProfile[], existing: PromptProfile | undefined): Promise<void> {
        const fields: FormField[] = [
            { key: 'Name', label: vscode.l10n.t('Name'), type: 'text', value: existing?.name ?? '', required: true },
            { key: 'SystemPrompt', label: vscode.l10n.t('System prompt'), type: 'textarea', value: existing?.systemPrompt ?? '', hint: vscode.l10n.t('Blank uses the built-in default. {WorkingDirectory} and {ToolDescriptions} are filled in.') },
            { key: 'ToolsDisabledPrompt', label: vscode.l10n.t('System prompt (tools disabled)'), type: 'textarea', value: existing?.toolsDisabledPrompt ?? '', hint: vscode.l10n.t('Used when the endpoint has no tool support. Blank inherits the default.') },
            { key: 'CompactionPrompt', label: vscode.l10n.t('Compaction system prompt'), type: 'textarea', value: existing?.compactionPrompt ?? '', hint: vscode.l10n.t('The system prompt for automatic history compaction. Blank inherits the default.') },
            { key: 'IsActive', label: vscode.l10n.t('Make this the active profile'), type: 'checkbox', value: existing?.isActive ?? false },
        ];

        const result = await FormPanel.show(existing ? vscode.l10n.t('Edit prompt') : vscode.l10n.t('Add prompt'), fields);
        if (!result) {
            return;
        }

        const name = String(result.Name).trim();
        const record = {
            name,
            systemPrompt: String(result.SystemPrompt),
            toolsDisabledPrompt: String(result.ToolsDisabledPrompt),
            compactionPrompt: String(result.CompactionPrompt),
        };
        const saved = existing?.id
            ? await client.mux.prompts.replacePromptProfile(existing.id, record)
            : await client.mux.prompts.createPromptProfile(record);
        // Activate it when asked, or when no profile is active yet (one always is).
        if (saved.id && !saved.isActive && (Boolean(result.IsActive) || !all.some((p) => p.isActive && p.id !== saved.id))) {
            await client.mux.prompts.activatePromptProfile(saved.id);
        }
        void vscode.window.showInformationMessage(vscode.l10n.t('Saved prompt "{0}".', name));
        this.refresh();
    }

    /** Edits an operational-prompt catalog entry: a global entry edits its override; a profile-scoped entry deep-links to the profile editor. */
    public async editCatalog(node: ManageNode): Promise<void> {
        const entry = node.data as PromptCatalogEntry | undefined;
        if (!entry) {
            return;
        }

        if (!entry.editable) {
            void vscode.window.showInformationMessage(vscode.l10n.t('"{0}" is part of a prompt profile — opening the profile editor.', entry.displayName));
            await this.withClient(async (client) => {
                const all = await client.getPrompts();
                const active = all.find((p) => p.isActive) ?? all[0];
                await this.showPromptForm(client, all, active);
            });
            return;
        }

        const hint = entry.placeholders.length > 0
            ? vscode.l10n.t('{0} Keep these placeholders: {1}', entry.description, entry.placeholders.join(', '))
            : entry.description;
        const result = await FormPanel.show(vscode.l10n.t('Edit prompt: {0}', entry.displayName), [
            { key: 'Content', label: entry.displayName, type: 'textarea', value: entry.effective, hint },
        ]);
        if (!result) {
            return;
        }

        await this.withClient(async (client) => {
            await client.putPromptOverride(entry.key, String(result.Content));
            void vscode.window.showInformationMessage(vscode.l10n.t('Saved prompt "{0}".', entry.displayName));
            this.refresh();
        });
    }

    /** Clears an operational-prompt override on a node, restoring the built-in default. */
    public async resetCatalog(node: ManageNode): Promise<void> {
        const entry = node.data as PromptCatalogEntry | undefined;
        if (!entry || !entry.editable) {
            return;
        }

        const confirm = await vscode.window.showWarningMessage(
            vscode.l10n.t('Reset "{0}" to its default?', entry.displayName),
            { modal: true },
            vscode.l10n.t('Reset'),
        );
        if (!confirm) {
            return;
        }

        await this.withClient(async (client) => {
            await client.putPromptOverride(entry.key, '');
            this.refresh();
        });
    }

    /** Deletes the prompt profile on a node after confirmation. */
    public async deletePrompt(node: ManageNode): Promise<void> {
        const prompt = node.data as PromptProfile | undefined;
        if (!prompt) {
            return;
        }

        await this.withClient(async (client) => {
            const all = await client.getPrompts();
            if (all.length <= 1) {
                void vscode.window.showWarningMessage(vscode.l10n.t('At least one prompt profile is required.'));
                return;
            }

            const confirm = await vscode.window.showWarningMessage(vscode.l10n.t('Delete prompt "{0}"?', prompt.name), { modal: true }, vscode.l10n.t('Delete'));
            if (!confirm) {
                return;
            }

            await client.mux.prompts.deletePromptProfile(prompt.id ?? prompt.name);
            const rest = all.filter((p) => p.id !== prompt.id);
            if (prompt.isActive && rest.length > 0 && rest[0].id) {
                await client.mux.prompts.activatePromptProfile(rest[0].id);
            }
            this.refresh();
        });
    }

    /** Adds a new subagent. */
    public addSubagent(): Promise<void> {
        return this.editSubagentForm(undefined);
    }

    /** Edits the subagent on a node. */
    public async editSubagent(node: ManageNode): Promise<void> {
        await this.editSubagentForm(node.data as Subagent | undefined);
    }

    private editSubagentForm(existing: Subagent | undefined): Promise<void> {
        return this.withClient(async (client) => {
            const fields: FormField[] = [
                { key: 'Name', label: vscode.l10n.t('Name'), type: 'text', value: existing?.name ?? '', required: true },
                { key: 'Description', label: vscode.l10n.t('Description'), type: 'text', value: existing?.description ?? '' },
                { key: 'SystemPrompt', label: vscode.l10n.t('System prompt'), type: 'textarea', value: existing?.systemPrompt ?? '' },
                { key: 'EndpointName', label: vscode.l10n.t('Endpoint (blank inherits default)'), type: 'text', value: existing?.endpointName ?? '' },
                { key: 'AllowedTools', label: vscode.l10n.t('Allowed tools (one per line, blank = all)'), type: 'textarea', value: (existing?.allowedTools ?? []).join('\n') },
                { key: 'MaxIterations', label: vscode.l10n.t('Max iterations (blank inherits)'), type: 'number', value: existing?.maxIterations ?? '' },
            ];

            const result = await FormPanel.show(existing ? vscode.l10n.t('Edit subagent') : vscode.l10n.t('Add subagent'), fields);
            if (!result) {
                return;
            }

            const name = String(result.Name).trim();
            const iters = String(result.MaxIterations).trim();
            const edited: RequestBody<Subagent> = {
                isolation: existing?.isolation,
                name: name,
                description: String(result.Description).trim(),
                systemPrompt: String(result.SystemPrompt),
                endpointName: String(result.EndpointName).trim() || null,
                allowedTools: splitLines(String(result.AllowedTools)),
                maxIterations: iters ? Number(iters) : null,
            };

            if (existing?.id) {
                await client.mux.subagents.replaceSubagent(existing.id, edited);
            } else {
                await client.mux.subagents.createSubagent(edited);
            }
            void vscode.window.showInformationMessage(vscode.l10n.t('Saved subagent "{0}".', name));
            this.refresh();
        });
    }

    /** Deletes the subagent on a node after confirmation. */
    public async deleteSubagent(node: ManageNode): Promise<void> {
        const subagent = node.data as Subagent | undefined;
        if (!subagent) {
            return;
        }

        const confirm = await vscode.window.showWarningMessage(vscode.l10n.t('Delete subagent "{0}"?', subagent.name), { modal: true }, vscode.l10n.t('Delete'));
        if (!confirm) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.subagents.deleteSubagent(subagent.id ?? subagent.name);
            this.refresh();
        });
    }

    /** Toggles the skill on a node. */
    public async toggleSkill(node: ManageNode): Promise<void> {
        const skill = node.data as SkillSummary | undefined;
        if (!skill) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.skills.setSkillEnabled(skill.id, { enabled: !skill.enabled });
            this.refresh();
        });
    }

    /**
     * Sets or clears the category of the skill on a node. Offers the canonical categories (from the server, or the
     * built-in list), a custom value, and clearing the override; the override lives in skills.json, never SKILL.md.
     */
    public async setSkillCategory(node: ManageNode): Promise<void> {
        const skill = node.data as SkillSummary | undefined;
        if (!skill) {
            return;
        }

        await this.withClient(async (client) => {
            let known: readonly string[] = KNOWN_SKILL_CATEGORIES;
            try {
                const categories = await client.getSkillCategories();
                if (categories.known && categories.known.length > 0) {
                    known = categories.known;
                }
            } catch {
                // Older servers have no categories route; the built-in list is the same.
            }

            const custom = vscode.l10n.t('Custom…');
            const clear = vscode.l10n.t('Clear override (use the SKILL.md category)');
            const items = [...known.map((c) => (c === skill.category ? `${c} ✓` : c)), custom, clear];
            const picked = await vscode.window.showQuickPick(items, { placeHolder: vscode.l10n.t('Category for {0} (now {1})', skill.name, skill.category ?? 'general') });
            if (!picked) {
                return;
            }

            let value: string | null;
            if (picked === clear) {
                value = null;
            } else if (picked === custom) {
                const typed = await vscode.window.showInputBox({
                    prompt: vscode.l10n.t('Category for {0} (kebab-case, for example code-review)', skill.name),
                    value: skill.category ?? '',
                    validateInput: (text) => {
                        const normalized = normalizeSkillCategory(text);
                        return normalized === undefined || isValidSkillCategory(normalized) ? undefined : vscode.l10n.t('Use letters, digits, and single hyphens (at most 40 characters).');
                    },
                });
                if (typed === undefined) {
                    return;
                }

                value = normalizeSkillCategory(typed) ?? null;
            } else {
                value = picked.replace(/ ✓$/, '');
            }

            const updated = await client.setSkillCategory(skill.id, value);
            void vscode.window.showInformationMessage(vscode.l10n.t('Skill "{0}" is now in category {1}.', skill.name, updated.category ?? value ?? 'general'));
            this.refresh();
        });
    }

    /** Creates a new skill from a SKILL.md body. */
    public addSkill(): Promise<void> {
        return this.withClient(async (client) => {
            const template = [
                '---',
                'name: my-skill',
                'description: What this skill does and when to use it.',
                'mutates: false',
                'commands: [run]',
                '---',
                '',
                '# My skill',
                '',
                'Describe the procedure here.',
            ].join('\n');
            const fields: FormField[] = [
                { key: 'Name', label: vscode.l10n.t('Skill id (lowercase-hyphenated)'), type: 'text', value: '', required: true },
                { key: 'Body', label: vscode.l10n.t('SKILL.md'), type: 'textarea', value: template, copyable: true },
            ];
            const result = await FormPanel.show(vscode.l10n.t('Add skill'), fields);
            if (!result) {
                return;
            }

            await client.mux.skills.createSkill({ name: String(result.Name).trim(), body: String(result.Body) });
            void vscode.window.showInformationMessage(vscode.l10n.t('Created skill "{0}".', String(result.Name).trim()));
            this.refresh();
        });
    }

    /** Edits a skill's SKILL.md body. */
    public async editSkill(node: ManageNode): Promise<void> {
        const skill = node.data as SkillSummary | undefined;
        if (!skill) {
            return;
        }

        await this.withClient(async (client) => {
            const body = await client.getSkillBody(skill.id);
            const result = await FormPanel.show(vscode.l10n.t('Edit skill: {0}', skill.name), [
                { key: 'Body', label: vscode.l10n.t('SKILL.md'), type: 'textarea', value: body, copyable: true },
            ]);
            if (!result) {
                return;
            }

            await client.mux.skills.replaceSkill(skill.id, { body: String(result.Body) });
            void vscode.window.showInformationMessage(vscode.l10n.t('Saved skill "{0}".', skill.name));
            this.refresh();
        });
    }

    /** Deletes the skill on a node after confirmation. */
    public async deleteSkill(node: ManageNode): Promise<void> {
        const skill = node.data as SkillSummary | undefined;
        if (!skill) {
            return;
        }

        const confirm = await vscode.window.showWarningMessage(vscode.l10n.t('Delete skill "{0}"?', skill.name), { modal: true }, vscode.l10n.t('Delete'));
        if (!confirm) {
            return;
        }

        await this.withClient(async (client) => {
            await client.mux.skills.deleteSkill(skill.id);
            this.refresh();
        });
    }

    /** Opens the settings editor. */
    public editSettings(): Promise<void> {
        return this.withClient(async (client) => {
            const settings = await client.getSettings();
            const fields: FormField[] = [
                { key: 'ToolAutoApproveSeconds', label: vscode.l10n.t('Tool auto-approve seconds (0 = off)'), type: 'number', value: settings.toolAutoApproveSeconds ?? 0 },
                { key: 'DefaultApprovalPolicy', label: vscode.l10n.t('Default approval policy'), type: 'select', options: ['ask', 'auto', 'deny'], value: settings.defaultApprovalPolicy },
                { key: 'MaxAgentIterations', label: vscode.l10n.t('Max agent iterations'), type: 'number', value: settings.maxAgentIterations, hint: '1–1024' },
                { key: 'MaxConcurrency', label: vscode.l10n.t('Max concurrency'), type: 'number', value: settings.maxConcurrency, hint: '1–32' },
                { key: 'ToolTimeoutMs', label: vscode.l10n.t('Tool timeout (ms)'), type: 'number', value: settings.toolTimeoutMs },
                { key: 'ProcessTimeoutMs', label: vscode.l10n.t('Process timeout (ms)'), type: 'number', value: settings.processTimeoutMs },
                { key: 'AutoCompactEnabled', label: vscode.l10n.t('Auto-compaction'), type: 'checkbox', value: settings.autoCompactEnabled },
                { key: 'CompactionStrategy', label: vscode.l10n.t('Compaction strategy'), type: 'select', options: ['summary', 'trim'], value: settings.compactionStrategy },
                { key: 'CompactionPreserveTurns', label: vscode.l10n.t('Compaction preserve turns'), type: 'number', value: settings.compactionPreserveTurns, hint: '1–10' },
                { key: 'ContextWarningThresholdPercent', label: vscode.l10n.t('Context warning threshold %'), type: 'number', value: settings.contextWarningThresholdPercent, hint: '50–95' },
                { key: 'SkillsEnabled', label: vscode.l10n.t('Skills enabled'), type: 'checkbox', value: settings.skillsEnabled },
                { key: 'TaskPlanningEnabled', label: vscode.l10n.t('Task planning'), type: 'checkbox', value: settings.taskPlanningEnabled },
                { key: 'TaskParallelismEnabled', label: vscode.l10n.t('Task parallelism'), type: 'checkbox', value: settings.taskParallelismEnabled },
                { key: 'IgnoreCertErrors', label: vscode.l10n.t('Ignore TLS certificate errors'), type: 'checkbox', value: settings.ignoreCertErrors },
            ];

            const result = await FormPanel.show(vscode.l10n.t('mux settings'), fields);
            if (!result) {
                return;
            }

            const next: MuxServerSettings = {
                ...settings,
                defaultApprovalPolicy: String(result.DefaultApprovalPolicy),
                toolAutoApproveSeconds: Math.max(0, Number(result.ToolAutoApproveSeconds) || 0),
                maxAgentIterations: Number(result.MaxAgentIterations),
                maxConcurrency: Number(result.MaxConcurrency),
                toolTimeoutMs: Number(result.ToolTimeoutMs),
                processTimeoutMs: Number(result.ProcessTimeoutMs),
                autoCompactEnabled: Boolean(result.AutoCompactEnabled),
                compactionStrategy: String(result.CompactionStrategy),
                compactionPreserveTurns: Number(result.CompactionPreserveTurns),
                contextWarningThresholdPercent: Number(result.ContextWarningThresholdPercent),
                skillsEnabled: Boolean(result.SkillsEnabled),
                taskPlanningEnabled: Boolean(result.TaskPlanningEnabled),
                taskParallelismEnabled: Boolean(result.TaskParallelismEnabled),
                ignoreCertErrors: Boolean(result.IgnoreCertErrors),
            };

            await client.patchSettings(settings, next);
            void vscode.window.showInformationMessage(vscode.l10n.t('Settings saved.'));
            this.refresh();
        });
    }

    private async withClient(action: (client: ApiClient) => Promise<void>): Promise<void> {
        try {
            const client = await this.lifecycle.getClient(new vscode.CancellationTokenSource().token);
            await action(client);
        } catch (error) {
            logError('A management action failed.', error);
            void vscode.window.showErrorMessage(error instanceof Error ? error.message : String(error));
        }
    }
}

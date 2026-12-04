/**
 * The single client every extension-to-server call goes through. Wraps the browser/Node `fetch` API (no
 * third-party HTTP dependency), attaches bearer auth, throws a typed {@link ApiError} on any non-2xx, and
 * exposes the streamed run as an async iterable of {@link StreamEvent}. It holds no `vscode` reference so it
 * can be unit-tested against a stub server.
 */

import { PaletteDto, PaletteListDto } from '../theme/palette';
import { ApiError } from './ApiError';
import { planRecordWrites, RecordWrite, SyncRecord } from './recordSync';
import { drainBuffer } from './streaming';
import {
    CloudStatus,
    FileCompletion,
    ChatStreamRequest,
    CheckpointActionResult,
    CheckpointStatus,
    EndpointDetail,
    EndpointModels,
    EndpointSummary,
    FileContextRequest,
    FileContextResponse,
    HealthResponse,
    McpServer,
    McpValidation,
    MuxServerSettings,
    PromptCatalogEntry,
    PromptProfile,
    SessionDetail,
    SessionMetadataPatch,
    SessionSummary,
    SkillExpansion,
    SkillCategories,
    SkillSummary,
    StreamEvent,
    Subagent,
    UsageBreakdownRow,
    UsageBucket,
    UsageHeatmap,
    UsageErrorCount,
    UsageEventPage,
    UsageSeries,
    UsageFilters,
    UsageSummary,
} from './types';
import { pascalize, wholePage } from './wire';

/** Options for constructing an {@link ApiClient}. */
export interface ApiClientOptions {
    /** The server base URL, for example `http://127.0.0.1:8710`. */
    baseUrl: string;

    /** The bearer API key, or null when none is known (the server then answers 401). */
    apiKey: string | null;
}

/** A thin, typed client over the local mux server. */
export class ApiClient {
    private readonly baseUrl: string;
    private readonly apiKey: string | null;

    /**
     * Creates a client.
     *
     * @param options The base URL and API key. The base URL is normalized to drop a trailing slash.
     */
    public constructor(options: ApiClientOptions) {
        this.baseUrl = options.baseUrl.replace(/\/+$/, '');
        this.apiKey = options.apiKey;
    }

    /** The normalized server base URL (no trailing slash). Used to derive the WebSocket URL for mirroring. */
    public get serverBaseUrl(): string {
        return this.baseUrl;
    }

    /** The bearer API key, or null when none is known (the server then answers 401). */
    public get serverApiKey(): string | null {
        return this.apiKey;
    }

    /** Reads the server health, including the negotiated contract version. */
    public getHealth(signal?: AbortSignal): Promise<HealthResponse> {
        return this.getJson<HealthResponse>('/v3.0/api/health', signal);
    }

    /** Lists the configured endpoints (no secrets). */
    public async getEndpoints(signal?: AbortSignal): Promise<EndpointSummary[]> {
        const response = await this.getList<{ Items: EndpointSummary[] }>('/v3.0/api/endpoints', signal);
        return response.Items ?? [];
    }

    /** Lists persisted sessions, newest-updated first as the server returns them. */
    public async getSessions(signal?: AbortSignal): Promise<SessionSummary[]> {
        const response = await this.getList<{ Items: SessionSummary[] }>('/v3.0/api/sessions', signal);
        return (response.Items ?? []).slice().sort((a, b) => b.UpdatedUtc.localeCompare(a.UpdatedUtc));
    }

    /** Loads one session's full transcript. */
    public getSessionDetail(id: string, signal?: AbortSignal): Promise<SessionDetail> {
        return this.getJson<SessionDetail>(`/v3.0/api/sessions/${encodeURIComponent(id)}`, signal);
    }

    /**
     * Creates or updates a session. A blank `id` mints a new one server-side; the saved summary is returned.
     */
    public async putSession(
        body: { Id: string; Title: string; EndpointName: string; Model: string; Messages: Array<{ Role: string; Content: string; Reasoning?: string | null; ProviderState?: unknown; ToolCalls?: unknown[] | null; ToolCallId?: string | null; DisplayOnly?: boolean }> },
        signal?: AbortSignal,
    ): Promise<SessionSummary> {
        if (!body.Id) {
            return this.sendJson<SessionSummary>('POST', '/v3.0/api/sessions', body, signal);
        }

        try {
            return await this.sendJson<SessionSummary>('PUT', `/v3.0/api/sessions/${encodeURIComponent(body.Id)}`, body, signal);
        } catch (error) {
            if (!(error instanceof ApiError) || error.status !== 404) {
                throw error;
            }

            return this.sendJson<SessionSummary>('POST', '/v3.0/api/sessions', body, signal);
        }
    }

    /** Deletes a session by id. */
    public async deleteSession(id: string, signal?: AbortSignal): Promise<void> {
        await this.send('DELETE', `/v3.0/api/sessions/${encodeURIComponent(id)}`, undefined, signal);
    }

    /** Incrementally edits a session's labels/tags; returns the updated summary. */
    public patchSessionMetadata(id: string, patch: SessionMetadataPatch, signal?: AbortSignal): Promise<SessionSummary> {
        return this.sendJson<SessionSummary>('PUT', `/v3.0/api/sessions/${encodeURIComponent(id)}/metadata`, patch, signal);
    }

    /** Renders a session to Markdown or HTML for download. */
    public async getSessionExport(id: string, format: 'md' | 'html', signal?: AbortSignal): Promise<{ format: string; filename: string; content: string }> {
        const response = await this.send('GET', `/v3.0/api/sessions/${encodeURIComponent(id)}/export?format=${format}`, undefined, signal);
        return { format, filename: `${id}.${format}`, content: await this.safeText(response) };
    }

    /** Lists the full, editable endpoints (secrets masked). */
    public async getEndpointDetails(signal?: AbortSignal): Promise<EndpointDetail[]> {
        const response = await this.getList<{ Items: EndpointDetail[] }>('/v3.0/api/endpoints', signal);
        return response.Items ?? [];
    }

    /**
     * Saves the endpoint list one record at a time: changed endpoints are patched, new ones created, and a second
     * entry with an existing id is saved as a duplicate. Endpoints left out are kept (delete them with
     * {@link deleteEndpoint}). A blank ApiKey on an item preserves the stored one.
     */
    public async putEndpoints(items: EndpointDetail[], signal?: AbortSignal): Promise<void> {
        const base = '/v3.0/api/endpoints';
        const current = await this.getEndpointDetails(signal);
        for (const write of planRecordWrites(current, items, false)) {
            const record = { ...write.record } as Record<string, unknown>;
            delete record.Id;
            if (write.kind === 'duplicate' && write.id) {
                const copy = await this.sendJson<{ Id: string }>('POST', `${base}/${encodeURIComponent(write.id)}/duplicate`, { name: record.Name }, signal);
                delete record.Name;
                await this.sendJson('PATCH', `${base}/${encodeURIComponent(copy.Id)}`, record, signal);
            } else if (write.kind === 'replace' && write.id) {
                await this.sendJson('PATCH', `${base}/${encodeURIComponent(write.id)}`, record, signal);
            } else if (write.kind === 'create') {
                await this.sendJson('POST', base, record, signal);
            }
        }
    }

    /**
     * Asks an endpoint's backend which models its credentials can use. A backend failure (502) becomes an
     * unsuccessful result carrying the error, as before.
     */
    public async getEndpointModels(name: string, signal?: AbortSignal): Promise<EndpointModels> {
        try {
            return await this.getJson<EndpointModels>(`/v3.0/api/endpoints/${encodeURIComponent(name)}/models`, signal);
        } catch (error) {
            if (!(error instanceof ApiError) || error.status !== 502) {
                throw error;
            }

            let code = '';
            try {
                code = (JSON.parse(error.body) as { detailCode?: string }).detailCode ?? '';
            } catch {
                // Not JSON; leave the code blank.
            }

            return { Name: name, AdapterType: '', ConfiguredModel: '', Success: false, ErrorCode: code, ErrorMessage: error.message, Models: [] };
        }
    }

    /** Adds one endpoint per model, each a server-side copy of the source endpoint (stored keys carry over). */
    public async importEndpointModels(source: string, models: string[], signal?: AbortSignal): Promise<EndpointDetail[]> {
        const response = await this.sendJson<{ Items: EndpointDetail[] }>('POST', '/v3.0/api/endpoints/import', { Source: source, Models: models }, signal);
        return response.Items ?? [];
    }

    /** Lists the shared color palettes and the active choice. */
    public async getPalettes(signal?: AbortSignal): Promise<PaletteListDto> {
        const [list, active] = await Promise.all([
            this.getList<{ Items: PaletteDto[] }>('/v3.0/api/palettes', signal),
            this.getJson<Omit<PaletteListDto, 'Palettes'>>('/v3.0/api/palettes/active', signal),
        ]);
        return { ...active, Palettes: list.Items ?? [] };
    }

    /** Sets the shared active palette (a palette id or `system`). */
    public async setActivePalette(id: string, signal?: AbortSignal): Promise<PaletteListDto> {
        await this.sendJson('PUT', '/v3.0/api/palettes/active', { id }, signal);
        return this.getPalettes(signal);
    }

    /** Adds or replaces a custom palette, optionally making it the active one. */
    public async putPalette(palette: Partial<PaletteDto> & { Id: string; Name: string }, activate: boolean, signal?: AbortSignal): Promise<PaletteListDto> {
        const path = `/v3.0/api/palettes/${encodeURIComponent(palette.Id)}`;
        try {
            await this.sendJson('PUT', path, palette, signal);
        } catch (error) {
            if (!(error instanceof ApiError) || error.status !== 404) {
                throw error;
            }

            await this.sendJson('POST', '/v3.0/api/palettes', palette, signal);
        }

        if (activate) {
            await this.sendJson('PUT', '/v3.0/api/palettes/active', { id: palette.Id }, signal);
        }

        return this.getPalettes(signal);
    }

    /** Deletes a custom palette. */
    public async deletePalette(id: string, signal?: AbortSignal): Promise<PaletteListDto> {
        await this.send('DELETE', `/v3.0/api/palettes/${encodeURIComponent(id)}`, undefined, signal);
        return this.getPalettes(signal);
    }

    /** Deletes an endpoint by id or name. */
    public async deleteEndpoint(name: string, signal?: AbortSignal): Promise<void> {
        await this.send('DELETE', `/v3.0/api/endpoints/${encodeURIComponent(name)}`, undefined, signal);
    }

    /** Lists configured MCP servers. */
    public async getMcpServers(signal?: AbortSignal): Promise<McpServer[]> {
        const response = await this.getList<{ Items: McpServer[] }>('/v3.0/api/mcp-servers', signal);
        return response.Items ?? [];
    }

    /** Replaces the MCP server collection. */
    public async putMcpServers(items: McpServer[], signal?: AbortSignal): Promise<void> {
        await this.saveRecords('/v3.0/api/mcp-servers', await this.getMcpServers(signal), items, signal);
    }

    /**
     * Connects to a saved MCP server, runs the handshake, and lists its tools. On failure the result carries a
     * one-line `Error` and the diagnostic `Details` (HTTP status, response body, connection cause, stderr).
     */
    public validateMcpServer(name: string, signal?: AbortSignal): Promise<McpValidation> {
        return this.sendJson<McpValidation>('POST', `/v3.0/api/mcp-servers/${encodeURIComponent(name)}/validate`, {}, signal);
    }

    /** Deletes an MCP server by name. */
    public async deleteMcpServer(name: string, signal?: AbortSignal): Promise<void> {
        await this.send('DELETE', `/v3.0/api/mcp-servers/${encodeURIComponent(name)}`, undefined, signal);
    }

    /** Lists prompt profiles. */
    public async getPrompts(signal?: AbortSignal): Promise<PromptProfile[]> {
        const response = await this.getList<{ Items: PromptProfile[] }>('/v3.0/api/prompts', signal);
        return response.Items ?? [];
    }

    /** Replaces the prompt profile collection (exactly one should be active). */
    public async putPrompts(items: PromptProfile[], signal?: AbortSignal): Promise<void> {
        await this.saveRecords('/v3.0/api/prompts', await this.getPrompts(signal), items, signal);
        const wanted = items.find((p) => p.IsActive);
        if (wanted) {
            const saved = (await this.getPrompts(signal)).find((p) => p.Name === wanted.Name);
            if (saved?.Id && !saved.IsActive) {
                await this.sendJson('POST', `/v3.0/api/prompts/${encodeURIComponent(saved.Id)}/activate`, {}, signal);
            }
        }
    }

    /** Lists the operational prompt catalog (every model-facing prompt with its default, effective value, and overridden flag). */
    public async getPromptCatalog(signal?: AbortSignal): Promise<PromptCatalogEntry[]> {
        const response = await this.getList<{ Items: PromptCatalogEntry[] }>('/v3.0/api/prompt-catalog', signal);
        return response.Items ?? [];
    }

    /** Sets or clears one operational-prompt override. A blank `content` clears it (restores the default). */
    public async putPromptOverride(key: string, content: string, signal?: AbortSignal): Promise<void> {
        const path = `/v3.0/api/prompt-catalog/${encodeURIComponent(key)}`;
        if (content) {
            await this.sendJson('PUT', path, { content }, signal);
        } else {
            await this.send('DELETE', path, undefined, signal);
        }
    }

    /**
     * Builds a model-context block from a file's contents. Small files return whole; large files are mapped,
     * summarized, or truncated per the server's configured mode (or an explicit `mode` override).
     *
     * @param request The file path, content, and optional mode/threshold overrides.
     * @param signal An optional abort signal.
     * @returns The built block and the mode actually used.
     */
    public buildFileContext(request: FileContextRequest, signal?: AbortSignal): Promise<FileContextResponse> {
        return this.sendJson<FileContextResponse>('POST', '/v3.0/api/context/file', request, signal);
    }

    /** Lists subagents. */
    public async getSubagents(signal?: AbortSignal): Promise<Subagent[]> {
        const response = await this.getList<{ Items: Subagent[] }>('/v3.0/api/subagents', signal);
        return response.Items ?? [];
    }

    /** Replaces the subagent collection. */
    public async putSubagents(items: Subagent[], signal?: AbortSignal): Promise<void> {
        await this.saveRecords('/v3.0/api/subagents', await this.getSubagents(signal), items, signal);
    }

    /** Lists skills. */
    public async getSkills(signal?: AbortSignal): Promise<SkillSummary[]> {
        const response = await this.getList<{ Items: SkillSummary[] }>('/v3.0/api/skills', signal);
        return response.Items ?? [];
    }

    /** Reads one skill's SKILL.md body. */
    public async getSkillBody(id: string, signal?: AbortSignal): Promise<string> {
        const detail = await this.getJson<{ Body?: string }>(`/v3.0/api/skills/${encodeURIComponent(id)}`, signal);
        return detail.Body ?? '';
    }

    /**
     * Expands typed slash text (`/<skill> args`) into the message that runs the skill, the same way the terminal,
     * desktop, and dashboard do. Returns `Matched: false` when no usable, user-invocable skill has that name.
     *
     * @param input The slash text, for example `/code-review file src/app.ts`.
     * @param workingDirectory The directory whose project skills apply; omitted uses the server's directory.
     */
    public expandSkill(input: string, workingDirectory?: string, signal?: AbortSignal): Promise<SkillExpansion> {
        return this.sendJson<SkillExpansion>('POST', '/v3.0/api/skills/expand', { Input: input, WorkingDirectory: workingDirectory ?? null }, signal);
    }

    /**
     * Completes an `@` file mention: project paths matching `prefix` (the text typed after `@`), best first. The
     * chat routes resolve `@path` mentions server-side, so this is only needed to offer completions.
     */
    public completeFiles(prefix: string, workingDirectory?: string, max?: number, signal?: AbortSignal): Promise<FileCompletion> {
        const query = new URLSearchParams({ prefix });
        if (workingDirectory) {
            query.set('workingDirectory', workingDirectory);
        }

        if (max !== undefined) {
            query.set('max', String(max));
        }

        return this.getJson<FileCompletion>(`/v3.0/api/files/complete?${query.toString()}`, signal);
    }

    /**
     * Sets a skill's category override, or clears it when `category` is null or blank, so the skill uses the
     * category in its SKILL.md again. Returns the updated skill.
     *
     * @param id The skill id.
     * @param category The new category, or null to clear.
     * @param signal Optional abort signal.
     */
    public async setSkillCategory(id: string, category: string | null, signal?: AbortSignal): Promise<SkillSummary> {
        return this.sendJson<SkillSummary>('PUT', `/v3.0/api/skills/${encodeURIComponent(id)}/category`, { category }, signal);
    }

    /** Lists the skill categories in use (with counts) and the canonical categories. */
    public async getSkillCategories(signal?: AbortSignal): Promise<SkillCategories> {
        const page = await this.getList<{ Items?: Array<{ Category: string; Count: number; Known: boolean }> }>('/v3.0/api/skill-categories', signal);
        const items = page.Items ?? [];
        const used = items.filter((c) => c.Count > 0);
        return { Items: used, Count: used.length, Known: items.filter((c) => c.Known).map((c) => c.Category) } as SkillCategories;
    }

    /** Enables or disables a skill by id. */
    public async setSkillEnabled(id: string, enabled: boolean, signal?: AbortSignal): Promise<void> {
        await this.sendJson('PUT', `/v3.0/api/skills/${encodeURIComponent(id)}/enabled`, { enabled }, signal);
    }

    /** Creates a new skill from its SKILL.md body. */
    public async createSkill(name: string, body: string, signal?: AbortSignal): Promise<void> {
        await this.sendJson('POST', '/v3.0/api/skills', { Name: name, Body: body }, signal);
    }

    /** Updates a skill's SKILL.md body. */
    public async setSkillBody(id: string, body: string, signal?: AbortSignal): Promise<void> {
        await this.sendJson('PUT', `/v3.0/api/skills/${encodeURIComponent(id)}`, { body }, signal);
    }

    /** Deletes a skill by id. */
    public async deleteSkill(id: string, signal?: AbortSignal): Promise<void> {
        await this.send('DELETE', `/v3.0/api/skills/${encodeURIComponent(id)}`, undefined, signal);
    }

    /**
     * Issues a single-use dashboard bootstrap code (valid 60 seconds). Open `baseUrl + DashboardPath` to land in the
     * dashboard already signed in; the page exchanges the code for its session cookie.
     */
    public createBootstrapCode(signal?: AbortSignal): Promise<{ Code: string; ExpiresUtc: string; DashboardPath: string }> {
        return this.sendJson<{ Code: string; ExpiresUtc: string; DashboardPath: string }>('POST', '/v3.0/api/bootstrap-codes', {}, signal);
    }

    /** Reads this machine's Mux Cloud connection status. */
    public getCloudStatus(signal?: AbortSignal): Promise<CloudStatus> {
        return this.getJson<CloudStatus>('/v3.0/api/cloud/status', signal);
    }

    /**
     * Signs this machine in to Mux Cloud. The password is sent to Mux Cloud once by the local hub and never stored.
     */
    public cloudLogin(email: string, password: string, serverUrl?: string, machineName?: string, signal?: AbortSignal): Promise<CloudStatus> {
        return this.sendJson<CloudStatus>('POST', '/v3.0/api/cloud/login', { Email: email, Password: password, ServerUrl: serverUrl || null, MachineName: machineName || null }, signal);
    }

    /** Signs this machine out of Mux Cloud and deletes its credential. */
    public cloudLogout(signal?: AbortSignal): Promise<CloudStatus> {
        return this.sendJson<CloudStatus>('POST', '/v3.0/api/cloud/logout', {}, signal);
    }

    /** Reads the editable settings (secrets masked). */
    public getSettings(signal?: AbortSignal): Promise<MuxServerSettings> {
        return this.getJson<MuxServerSettings>('/v3.0/api/settings', signal);
    }

    /** Updates settings (validated and clamped server-side). */
    public async putSettings(settings: MuxServerSettings, signal?: AbortSignal): Promise<void> {
        await this.sendJson('PUT', '/v3.0/api/settings', settings, signal);
    }

    /** Reads a usage summary for a range, optionally filtered by endpoint and/or model. */
    public getUsageSummary(range: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageSummary> {
        return this.getJson<UsageSummary>(`/v3.0/api/usage/summary?${this.usageQuery(range, endpoint, model)}`, signal);
    }

    /** Reads a dense, evenly-spaced usage timeseries for charting, optionally filtered by endpoint/model. */
    public async getUsageTimeseries(range: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageBucket[]> {
        const response = await this.getList<{ Items: UsageBucket[] }>(`/v3.0/api/usage/timeseries?${this.usageQuery(range, endpoint, model)}`, signal);
        return response.Items ?? [];
    }

    /** Reads the per-bucket token series split by a dimension (top values plus Other), aligned with the timeseries. */
    public async getUsageSplit(range: string, dimension: string, endpoint?: string, model?: string, top: number = 6, signal?: AbortSignal): Promise<UsageSeries[]> {
        const query = `${this.usageQuery(range, endpoint, model)}&dimension=${encodeURIComponent(dimension)}&top=${top}`;
        const response = await this.getList<{ Items: UsageSeries[] }>(`/v3.0/api/usage/timeseries/split?${query}`, signal);
        return response.Items ?? [];
    }

    /**
     * Reads the token heatmap for a range on the shared clock-aligned grid.
     *
     * @param tzOffsetMinutes The viewer's offset with JavaScript's sign (`new Date().getTimezoneOffset()`).
     */
    public getUsageHeatmap(range: string, tzOffsetMinutes: number, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageHeatmap> {
        return this.getJson<UsageHeatmap>(`/v3.0/api/usage/heatmap?${this.usageQuery(range, endpoint, model)}&tzOffsetMinutes=${Math.round(tzOffsetMinutes)}`, signal);
    }

    /** Reads the failure counts by error code for a range, most frequent first. */
    public async getUsageErrors(range: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageErrorCount[]> {
        const response = await this.getList<{ Items: UsageErrorCount[] }>(`/v3.0/api/usage/errors?${this.usageQuery(range, endpoint, model)}`, signal);
        return response.Items ?? [];
    }

    /** Reads the per-value totals of a dimension over a range. */
    public async getUsageBreakdown(range: string, dimension: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageBreakdownRow[]> {
        const query = `${this.usageQuery(range, endpoint, model)}&dimension=${encodeURIComponent(dimension)}`;
        const response = await this.getList<{ Items: UsageBreakdownRow[] }>(`/v3.0/api/usage/breakdown?${query}`, signal);
        return response.Items ?? [];
    }

    /**
     * Reads one page of raw calls, newest first.
     *
     * @param query A prebuilt events query string (`from=..&to=..&page=1&pageSize=50`, plus filters).
     * @param signal Optional abort signal.
     */
    public async getUsageEvents(query: string, signal?: AbortSignal): Promise<UsageEventPage> {
        const response = await this.getJson<UsageEventPage>(`/v3.0/api/usage/events?${query}`, signal);
        return { Items: response.Items ?? [], TotalCount: response.TotalCount ?? 0, PageNumber: response.PageNumber ?? 1, PageSize: response.PageSize ?? 0 };
    }

    /** Reads the distinct endpoints/models for the usage filter controls. */
    public getUsageFilters(signal?: AbortSignal): Promise<UsageFilters> {
        return this.getJson<UsageFilters>('/v3.0/api/usage/filters', signal);
    }

    private usageQuery(range: string, endpoint?: string, model?: string): string {
        const parts = [`range=${encodeURIComponent(range)}`];
        if (endpoint) {
            parts.push(`endpoint=${encodeURIComponent(endpoint)}`);
        }
        if (model) {
            parts.push(`model=${encodeURIComponent(model)}`);
        }
        return parts.join('&');
    }

    /** Reads whether a turn's changes can be undone or redone in a working directory. */
    public getCheckpointStatus(workingDirectory: string, signal?: AbortSignal): Promise<CheckpointStatus> {
        return this.getJson<CheckpointStatus>(`/v3.0/api/checkpoints?workingDirectory=${encodeURIComponent(workingDirectory)}`, signal);
    }

    /** Undoes the last turn's file changes in a working directory. */
    public undoCheckpoint(workingDirectory: string, signal?: AbortSignal): Promise<CheckpointActionResult> {
        return this.sendJson<CheckpointActionResult>('POST', '/v3.0/api/checkpoints/undo', { WorkingDirectory: workingDirectory }, signal);
    }

    /** Redoes an undone turn's file changes in a working directory. */
    public redoCheckpoint(workingDirectory: string, signal?: AbortSignal): Promise<CheckpointActionResult> {
        return this.sendJson<CheckpointActionResult>('POST', '/v3.0/api/checkpoints/redo', { WorkingDirectory: workingDirectory }, signal);
    }

    /** Answers an approval prompt raised during an interactive run. */
    public async approve(runId: string, toolCallId: string, decision: 'y' | 'always' | 'n', signal?: AbortSignal): Promise<void> {
        await this.sendJson('POST', `/v3.0/api/runs/${encodeURIComponent(runId)}/approvals/${encodeURIComponent(toolCallId)}`, { decision }, signal);
    }

    /**
     * Requests server-side cancellation of a run so it stops even if this client's stream is not aborted.
     * Swallows a 404 (the run already finished or is unknown) so a redundant cancel is harmless.
     *
     * @param runId The run id from the stream's `run` event.
     * @param signal An optional abort signal for the cancel request itself.
     */
    public async cancelRun(runId: string, signal?: AbortSignal): Promise<void> {
        try {
            await this.send('POST', `/v3.0/api/runs/${encodeURIComponent(runId)}/cancel`, undefined, signal);
        } catch (error) {
            if (error instanceof ApiError && error.status === 404) {
                return;
            }

            throw error;
        }
    }

    /**
     * Runs a streamed agentic turn, yielding each event as it arrives. The caller drives the loop and may
     * abort via the signal; aborting closes the stream and drops the incomplete turn server-side.
     *
     * @param request The run request (endpoint, session id, working directory, messages).
     * @param signal An abort signal to cancel the run.
     * @returns An async iterable of typed stream events.
     * @throws {ApiError} When the server rejects the request before streaming (for example a missing working directory).
     */
    public async *streamChat(request: ChatStreamRequest, signal?: AbortSignal): AsyncGenerator<StreamEvent> {
        const response = await fetch(this.url('/v3.0/api/chat/stream'), {
            method: 'POST',
            headers: this.headers({ 'Content-Type': 'application/json', Accept: 'text/event-stream' }),
            body: JSON.stringify(request),
            signal,
        });

        if (!response.ok || !response.body) {
            throw new ApiError(response.status, await this.safeText(response));
        }

        const reader = response.body.getReader();
        const decoder = new TextDecoder();
        let buffer = '';
        for (;;) {
            const { done, value } = await reader.read();
            if (done) {
                break;
            }

            buffer += decoder.decode(value, { stream: true });
            const drained = drainBuffer(buffer);
            buffer = drained.rest;
            for (const event of drained.events) {
                yield event;
            }
        }
    }

    // Applies a whole-list save as per-record writes: PUT for changed records, POST for new ones and copies, DELETE
    // for records the list leaves out.
    private async saveRecords<T extends SyncRecord>(base: string, current: T[], items: T[], signal?: AbortSignal): Promise<void> {
        const writes: RecordWrite<T>[] = planRecordWrites(current, items, true);
        for (const write of writes) {
            const record = { ...write.record } as Record<string, unknown>;
            delete record.Id;
            if (write.kind === 'replace' && write.id) {
                await this.sendJson('PUT', `${base}/${encodeURIComponent(write.id)}`, record, signal);
            } else if (write.kind === 'delete' && write.id) {
                await this.send('DELETE', `${base}/${encodeURIComponent(write.id)}`, undefined, signal);
            } else {
                await this.sendJson('POST', base, record, signal);
            }
        }
    }

    private async getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
        return this.sendJson<T>('GET', path, undefined, signal);
    }

    // Reads a whole collection: the server pages every collection, so ask for the largest page.
    private async getList<T>(path: string, signal?: AbortSignal): Promise<T> {
        return this.sendJson<T>('GET', wholePage(path), undefined, signal);
    }

    private async sendJson<T>(method: string, path: string, body: unknown, signal?: AbortSignal): Promise<T> {
        const response = await this.send(method, path, body, signal);
        const text = await this.safeText(response);
        return pascalize(text ? JSON.parse(text) : {}) as T;
    }

    private async send(method: string, path: string, body: unknown, signal?: AbortSignal): Promise<Response> {
        const headers = this.headers(body === undefined ? {} : { 'Content-Type': 'application/json' });
        const response = await fetch(this.url(path), {
            method,
            headers,
            body: body === undefined ? undefined : JSON.stringify(body),
            signal,
        });

        if (!response.ok) {
            throw new ApiError(response.status, await this.safeText(response));
        }

        return response;
    }

    private headers(extra: Record<string, string>): Record<string, string> {
        const headers: Record<string, string> = { ...extra };
        if (this.apiKey) {
            headers.Authorization = `Bearer ${this.apiKey}`;
        }

        return headers;
    }

    private url(path: string): string {
        return `${this.baseUrl}${path}`;
    }

    private async safeText(response: Response): Promise<string> {
        try {
            return await response.text();
        } catch {
            return '';
        }
    }
}

/**
 * The extension's handle on the local mux server: a thin layer over the typed `/v3.0` client from `@mux/sdk/rest`.
 * {@link ApiClient.mux} reaches every route directly (per-record creates, replaces, and deletes go through it); the
 * methods here are the reads and composite calls several views share, such as whole lists, the palette listing, and
 * create-or-replace for sessions. It holds no `vscode` reference so it can be unit-tested against a stub server.
 */

import { ApiError, MuxClient, type ChatStreamEvent, type Page } from '@mux/sdk/rest';
import { PaletteDto, PaletteListDto } from '../theme/palette';
import {
    ApprovalDecision,
    ApprovalRules,
    ChatStreamRequest,
    CheckpointActionResult,
    CheckpointStatus,
    CloudStatus,
    EndpointDetail,
    EndpointModels,
    EndpointSummary,
    FileCompletion,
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
    SessionRetryResult,
    SessionSummary,
    SkillCategories,
    SkillExpansion,
    SkillSummary,
    Subagent,
    UsageBreakdownRow,
    UsageBucket,
    UsageErrorCount,
    UsageEventPage,
    UsageFilters,
    UsageHeatmap,
    UsageSeries,
    UsageSummary,
} from './types';

/** Options for constructing an {@link ApiClient}. */
export interface ApiClientOptions {
    /** The server base URL, for example `http://127.0.0.1:8710`. */
    baseUrl: string;

    /** The bearer API key, or null when none is known (the server then answers 401). */
    apiKey: string | null;
}

/** The body {@link ApiClient.saveSession} sends: a saved conversation, with the id of the one it replaces, if any. */
export type SessionSaveBody = Parameters<MuxClient['sessions']['createSession']>[0] & { id?: string | null };

/** The largest page the server returns, used where a view needs a whole collection. */
export const WHOLE_PAGE_SIZE = 1000;

/** A thin, typed client over the local mux server. */
export class ApiClient {
    /** The typed `/v3.0` client; every route is a method of one of its operation groups. */
    public readonly mux: MuxClient;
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
        this.mux = new MuxClient({ baseUrl: this.baseUrl, apiKey: options.apiKey ?? undefined });
    }

    /** The normalized server base URL (no trailing slash). Used to derive the WebSocket URL for mirroring. */
    public get serverBaseUrl(): string {
        return this.baseUrl;
    }

    /** The bearer API key, or null when none is known (the server then answers 401). */
    public get serverApiKey(): string | null {
        return this.apiKey;
    }

    /** Reads the server health. */
    public getHealth(signal?: AbortSignal): Promise<HealthResponse> {
        return this.mux.health.getHealth({ signal });
    }

    /** Lists the configured endpoints (secrets masked). */
    public async getEndpoints(signal?: AbortSignal): Promise<EndpointSummary[]> {
        return whole(await this.mux.endpoints.listEndpoints({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
    }

    /** Lists the full, editable endpoints (secrets masked). */
    public getEndpointDetails(signal?: AbortSignal): Promise<EndpointDetail[]> {
        return this.getEndpoints(signal);
    }

    /** Lists persisted sessions, most recently updated first. */
    public async getSessions(signal?: AbortSignal): Promise<SessionSummary[]> {
        return whole(await this.mux.sessions.listSessions({ pageSize: WHOLE_PAGE_SIZE, sortBy: 'updatedUtc', sortDir: 'desc' }, { signal }));
    }

    /** Loads one session's full transcript. */
    public getSessionDetail(id: string, signal?: AbortSignal): Promise<SessionDetail> {
        return this.mux.sessions.getSession(id, { signal });
    }

    /**
     * Rewinds a saved conversation's last turn so it can run again (`POST /v3.0/api/sessions/{id}/retry`): the
     * server cuts the turn, restores its files in a git work tree, and returns the prompt and the shorter
     * conversation. Blank `prompt` reruns the original. Throws an ApiError 409 when a run is in progress or there
     * is no turn to retry.
     */
    public retrySession(id: string, prompt: string, signal?: AbortSignal): Promise<SessionRetryResult> {
        return this.mux.sessions.retrySession(id, { prompt: prompt.trim() || null, restoreFiles: true }, { signal });
    }

    /**
     * Saves a conversation: replaces the session `body.id` names, or creates one (with that id, or a new `ses_` id
     * when blank). Returns the saved summary.
     */
    public async saveSession(body: SessionSaveBody, signal?: AbortSignal): Promise<SessionSummary> {
        const { id, ...record } = body;
        if (id) {
            try {
                return await this.mux.sessions.replaceSession(id, record, { signal });
            } catch (error) {
                if (!(error instanceof ApiError) || !error.isNotFound) {
                    throw error;
                }
            }
        }

        return this.mux.sessions.createSession(id ? { ...record, id } : record, { signal });
    }

    /** Deletes a session by id. */
    public async deleteSession(id: string, signal?: AbortSignal): Promise<void> {
        await this.mux.sessions.deleteSession(id, { signal });
    }

    /** Incrementally edits a session's labels and tags; returns the updated summary. */
    public patchSessionMetadata(id: string, patch: SessionMetadataPatch, signal?: AbortSignal): Promise<SessionSummary> {
        return this.mux.sessions.updateSessionMetadata(id, patch, { signal });
    }

    /** Renders a session to Markdown or HTML for download. */
    public async getSessionExport(id: string, format: 'md' | 'html', signal?: AbortSignal): Promise<{ format: string; filename: string; content: string }> {
        const content = await this.mux.sessions.exportSession(id, { format }, { signal });
        return { format, filename: `${id}.${format}`, content };
    }

    /**
     * Asks an endpoint's backend which models its credentials can use. A backend failure (502) becomes an
     * unsuccessful result carrying the error.
     */
    public async getEndpointModels(id: string, signal?: AbortSignal): Promise<EndpointModels> {
        try {
            return await this.mux.endpoints.listEndpointModels(id, { signal });
        } catch (error) {
            if (!(error instanceof ApiError) || error.status !== 502) {
                throw error;
            }

            return { name: id, adapterType: '', configuredModel: '', success: false, errorCode: error.detailCode ?? '', errorMessage: error.message, models: [] };
        }
    }

    /** Adds one endpoint per model, each a server-side copy of the source endpoint (stored keys carry over). */
    public async importEndpointModels(source: string, models: string[], signal?: AbortSignal): Promise<EndpointDetail[]> {
        return whole(await this.mux.endpoints.importEndpointModels({ source, models }, { signal }));
    }

    /** Lists the shared color palettes and the active choice. */
    public async getPalettes(signal?: AbortSignal): Promise<PaletteListDto> {
        const [list, active] = await Promise.all([
            this.mux.palettes.listPalettes({ pageSize: WHOLE_PAGE_SIZE }, { signal }),
            this.mux.palettes.getActivePalette({ signal }),
        ]);
        return { ...active, palettes: list.items as PaletteDto[] };
    }

    /** Sets the shared active palette (a palette id or `system`). */
    public async setActivePalette(id: string, signal?: AbortSignal): Promise<PaletteListDto> {
        await this.mux.palettes.setActivePalette({ id }, { signal });
        return this.getPalettes(signal);
    }

    /** Adds or replaces a custom palette, optionally making it the active one. */
    public async putPalette(palette: Partial<PaletteDto> & { id: string; name: string }, activate: boolean, signal?: AbortSignal): Promise<PaletteListDto> {
        try {
            await this.mux.palettes.replacePalette(palette.id, palette, { signal });
        } catch (error) {
            if (!(error instanceof ApiError) || !error.isNotFound) {
                throw error;
            }

            await this.mux.palettes.createPalette(palette, { signal });
        }

        if (activate) {
            await this.mux.palettes.setActivePalette({ id: palette.id }, { signal });
        }

        return this.getPalettes(signal);
    }

    /** Deletes a custom palette. */
    public async deletePalette(id: string, signal?: AbortSignal): Promise<PaletteListDto> {
        await this.mux.palettes.deletePalette(id, { signal });
        return this.getPalettes(signal);
    }

    /** Lists configured MCP servers (secrets masked). */
    public async getMcpServers(signal?: AbortSignal): Promise<McpServer[]> {
        return whole(await this.mux.mcpServers.listMcpServers({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
    }

    /**
     * Connects to a saved MCP server, runs the handshake, and lists its tools. On failure the result carries a
     * one-line `error` and the diagnostic `details`.
     */
    public validateMcpServer(id: string, signal?: AbortSignal): Promise<McpValidation> {
        return this.mux.mcpServers.validateSavedMcpServer(id, {}, { signal });
    }

    /** Lists prompt profiles. */
    public async getPrompts(signal?: AbortSignal): Promise<PromptProfile[]> {
        return whole(await this.mux.prompts.listPromptProfiles({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
    }

    /** Lists the operational prompt catalog (every model-facing prompt with its default and effective value). */
    public async getPromptCatalog(signal?: AbortSignal): Promise<PromptCatalogEntry[]> {
        return whole(await this.mux.prompts.listPromptCatalog({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
    }

    /** Sets one operational-prompt override, or resets it to the default when `content` is blank. */
    public async putPromptOverride(key: string, content: string, signal?: AbortSignal): Promise<void> {
        if (content) {
            await this.mux.prompts.setPromptOverride(key, { content }, { signal });
        } else {
            await this.mux.prompts.resetPromptOverride(key, { signal });
        }
    }

    /** Builds a model-context block from a file's contents (whole, mapped, summarized, or truncated). */
    public buildFileContext(request: FileContextRequest, signal?: AbortSignal): Promise<FileContextResponse> {
        return this.mux.context.buildFileContext(request, { signal });
    }

    /** Lists subagents. */
    public async getSubagents(signal?: AbortSignal): Promise<Subagent[]> {
        return whole(await this.mux.subagents.listSubagents({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
    }

    /** Lists skills. */
    public async getSkills(signal?: AbortSignal): Promise<SkillSummary[]> {
        return whole(await this.mux.skills.listSkills({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
    }

    /** Reads one skill's SKILL.md body. */
    public async getSkillBody(id: string, signal?: AbortSignal): Promise<string> {
        return (await this.mux.skills.getSkill(id, { signal })).body ?? '';
    }

    /**
     * Expands typed slash text (`/<skill> args`) into the message that runs the skill, the same way every surface
     * does. Returns `matched: false` when no usable, user-invocable skill has that name.
     */
    public expandSkill(input: string, workingDirectory?: string, signal?: AbortSignal): Promise<SkillExpansion> {
        return this.mux.skills.expandSkill({ input, workingDirectory: workingDirectory ?? null }, { signal });
    }

    /** Completes an `@` file mention: project paths matching `prefix`, best first. */
    public completeFiles(prefix: string, workingDirectory?: string, max?: number, signal?: AbortSignal): Promise<FileCompletion> {
        return this.mux.context.completeFileMentions({ prefix, workingDirectory, max }, { signal });
    }

    /** Sets a skill's category override, or clears it when `category` is null or blank. Returns the updated skill. */
    public setSkillCategory(id: string, category: string | null, signal?: AbortSignal): Promise<SkillSummary> {
        return this.mux.skills.setSkillCategory(id, { category }, { signal });
    }

    /** Lists the skill categories in use (with counts) and the canonical categories. */
    public async getSkillCategories(signal?: AbortSignal): Promise<SkillCategories> {
        const items = whole(await this.mux.skills.listSkillCategories({ pageSize: WHOLE_PAGE_SIZE }, { signal }));
        const used = items.filter((c) => c.count > 0);
        return { items: used, count: used.length, known: items.filter((c) => c.known).map((c) => c.category) };
    }

    /** Issues a single-use dashboard bootstrap code (valid 60 seconds). */
    public async createBootstrapCode(signal?: AbortSignal): Promise<{ code: string; expiresUtc: string; dashboardPath: string }> {
        return this.mux.authentication.createBootstrapCode({ signal });
    }

    /** Reads this machine's Mux Cloud connection status. */
    public getCloudStatus(signal?: AbortSignal): Promise<CloudStatus> {
        return this.mux.settings.getCloudStatus({ signal });
    }

    /** Signs this machine in to Mux Cloud. The password is sent to Mux Cloud once by the local hub and never stored. */
    public cloudLogin(email: string, password: string, serverUrl?: string, machineName?: string, signal?: AbortSignal): Promise<CloudStatus> {
        return this.mux.settings.cloudLogin({ email, password, serverUrl: serverUrl || null, machineName: machineName || null }, { signal });
    }

    /** Signs this machine out of Mux Cloud and deletes its credential. */
    public cloudLogout(signal?: AbortSignal): Promise<CloudStatus> {
        return this.mux.settings.cloudLogout({ signal });
    }

    /** Reads the editable settings (secrets masked). */
    public getSettings(signal?: AbortSignal): Promise<MuxServerSettings> {
        return this.mux.settings.getSettings({ signal });
    }

    /**
     * Writes only the settings that differ from `before` with `PATCH /v3.0/api/settings` (validated server-side, per
     * field). Nested sections (`rest`, `cloud`) send only their changed fields. Does nothing when nothing changed.
     */
    public async patchSettings(before: MuxServerSettings, after: MuxServerSettings, signal?: AbortSignal): Promise<void> {
        const patch = settingsPatch(before as unknown as Record<string, unknown>, after as unknown as Record<string, unknown>);
        if (Object.keys(patch).length > 0) {
            await this.mux.settings.patchSettings(patch, { signal });
        }
    }

    /** Reads a usage summary for a range, optionally filtered by endpoint and model. */
    public getUsageSummary(range: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageSummary> {
        return this.mux.usage.getUsageSummary({ range, endpoint, model }, { signal }) as Promise<UsageSummary>;
    }

    /** Reads a dense, evenly spaced usage time series for charting. */
    public async getUsageTimeseries(range: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageBucket[]> {
        return whole(await this.mux.usage.getUsageTimeseries({ range, endpoint, model }, { signal })) as UsageBucket[];
    }

    /** Reads the per-bucket token series split by a dimension (top values plus Other), aligned with the time series. */
    public async getUsageSplit(range: string, dimension: string, endpoint?: string, model?: string, top: number = 6, signal?: AbortSignal): Promise<UsageSeries[]> {
        return whole(await this.mux.usage.getUsageTimeseriesSplit({ range, dimension, endpoint, model, top }, { signal })) as UsageSeries[];
    }

    /**
     * Reads the token heatmap for a range on the shared clock-aligned grid.
     *
     * @param tzOffsetMinutes The viewer's offset with JavaScript's sign (`new Date().getTimezoneOffset()`).
     */
    public getUsageHeatmap(range: string, tzOffsetMinutes: number, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageHeatmap> {
        return this.mux.usage.getUsageHeatmap({ range, endpoint, model, tzOffsetMinutes: Math.round(tzOffsetMinutes) }, { signal }) as Promise<UsageHeatmap>;
    }

    /** Reads the failure counts by error code for a range, most frequent first. */
    public async getUsageErrors(range: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageErrorCount[]> {
        return whole(await this.mux.usage.getUsageErrors({ range, endpoint, model }, { signal }));
    }

    /** Reads the per-value totals of a dimension over a range. */
    public async getUsageBreakdown(range: string, dimension: string, endpoint?: string, model?: string, signal?: AbortSignal): Promise<UsageBreakdownRow[]> {
        return whole(await this.mux.usage.getUsageBreakdown({ range, dimension, endpoint, model }, { signal })) as UsageBreakdownRow[];
    }

    /**
     * Reads one page of raw calls, newest first.
     *
     * @param query A prebuilt events query string (`fromUtc=..&toUtc=..&pageNumber=1&pageSize=50`, plus filters).
     */
    public getUsageEvents(query: string, signal?: AbortSignal): Promise<UsageEventPage> {
        const params = Object.fromEntries(new URLSearchParams(query));
        return this.mux.usage.listUsageEvents(params, { signal });
    }

    /** Reads the distinct endpoints, models, labels, and tags for the usage filter controls. */
    public getUsageFilters(signal?: AbortSignal): Promise<UsageFilters> {
        return this.mux.usage.getUsageFilters({ signal });
    }

    /** Reads whether a turn's changes can be undone or redone in a working directory. */
    public getCheckpointStatus(workingDirectory: string, signal?: AbortSignal): Promise<CheckpointStatus> {
        return this.mux.checkpoints.getCheckpointStatus({ workingDirectory }, { signal });
    }

    /** Undoes the last turn's file changes in a working directory. */
    public undoCheckpoint(workingDirectory: string, signal?: AbortSignal): Promise<CheckpointActionResult> {
        return this.mux.checkpoints.undoCheckpoint({ workingDirectory }, { signal });
    }

    /** Redoes an undone turn's file changes in a working directory. */
    public redoCheckpoint(workingDirectory: string, signal?: AbortSignal): Promise<CheckpointActionResult> {
        return this.mux.checkpoints.redoCheckpoint({ workingDirectory }, { signal });
    }

    /** Answers an approval prompt raised during an interactive run. */
    public async approve(runId: string, toolCallId: string, decision: ApprovalDecision, signal?: AbortSignal): Promise<void> {
        await this.mux.chat.decideRunApproval(runId, toolCallId, { decision }, { signal });
    }

    /** Reads the user's approval rules and the server directory's project rules (read-only in the editor). */
    public async getApprovalRules(signal?: AbortSignal): Promise<ApprovalRules> {
        return this.mux.settings.getApprovalRules(undefined, { signal });
    }

    /**
     * Requests server-side cancellation of a run so it stops even if this client's stream is not aborted. Swallows a
     * 404 (the run already finished or is unknown) so a redundant cancel is harmless.
     */
    public async cancelRun(runId: string, signal?: AbortSignal): Promise<void> {
        try {
            await this.mux.runs.cancelRun(runId, { signal });
        } catch (error) {
            if (!(error instanceof ApiError) || !error.isNotFound) {
                throw error;
            }
        }
    }

    /**
     * Sends a message into a running turn (`POST /v3.0/api/runs/{runId}/steer`). The model sees it before its next
     * step.
     *
     * @throws {ApiError} 404 for an unknown run; 409 with `detailCode` `RunFinished`, `RunNotSteerable`, or `SteeringFull`.
     */
    public async steerRun(runId: string, text: string, signal?: AbortSignal): Promise<void> {
        await this.mux.chat.steerRun(runId, { text }, { signal });
    }

    /**
     * Runs a streamed agentic turn (`POST /v3.0/api/chat/stream`), yielding each event as the server names it. The
     * caller may abort via the signal; aborting closes the stream and drops the incomplete turn server-side.
     *
     * @throws {ApiError} When the server rejects the request before streaming.
     */
    public streamChat(request: ChatStreamRequest, signal?: AbortSignal): AsyncGenerator<ChatStreamEvent, void, undefined> {
        return this.mux.chatStream(request, { signal });
    }
}

/** The records of a page read with {@link WHOLE_PAGE_SIZE}. */
function whole<T>(page: Page<T>): T[] {
    return page.items ?? [];
}

/**
 * The fields of `after` that differ from `before`, comparing nested objects field by field so a section sends only
 * what changed. Pure and exported for tests.
 */
export function settingsPatch(before: Record<string, unknown>, after: Record<string, unknown>): Record<string, unknown> {
    const patch: Record<string, unknown> = {};
    for (const [key, value] of Object.entries(after)) {
        const prior = before[key];
        if (isPlainObject(value) && isPlainObject(prior)) {
            const nested = settingsPatch(prior, value);
            if (Object.keys(nested).length > 0) {
                patch[key] = nested;
            }
        } else if (JSON.stringify(value) !== JSON.stringify(prior)) {
            patch[key] = value;
        }
    }

    return patch;
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
    return typeof value === 'object' && value !== null && !Array.isArray(value);
}

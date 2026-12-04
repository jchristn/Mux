/**
 * Typed REST calls and wire types for the Configure page group (MCP servers, prompts, subagents, hooks, commands,
 * keybindings) that core.ts does not cover or covers with an older route. See core.ts for the pattern.
 */
import type { PageQuery, Page } from '../../types';
import type { ApiClient } from '../client';
import type { HookDto, PromptCatalogEntryDto } from '../types';
import { recordApi } from './core';

const API = '/v3.0/api';
const seg = (value: string) => encodeURIComponent(value);

/** A hook as the server sends it: HookDto plus the tool-name `matcher` for pre-tool-use and post-tool-use. */
export interface HookRecord extends HookDto {
  /** Glob over tool names (`*`, `?`, `|` between alternatives); empty matches every tool. Tool events only. */
  matcher?: string | null;
}

/** Hooks with the `matcher` field (core.ts `hooksApi` types the record without it). */
export const hookRecordsApi = recordApi<HookRecord>('hooks');

/** Filters of `GET /prompt-catalog`. */
export interface PromptCatalogQuery extends PageQuery {
  kind?: string;
  overridden?: boolean | string;
}

/**
 * The operational prompt catalog at `/prompt-catalog` (core.ts `promptsApi.catalog` and `setOverride` still name the
 * 2.x `/prompts/catalog` route, which p4-api moved).
 */
export const promptCatalogApi = {
  list: (client: ApiClient, query: PromptCatalogQuery & Record<string, unknown> = {}) =>
    client.get<Page<PromptCatalogEntryDto>>(API + '/prompt-catalog', { query }),
  get: (client: ApiClient, key: string) => client.get<PromptCatalogEntryDto>(API + '/prompt-catalog/' + seg(key)),
  /** Store an override for a Global prompt. Profile-scoped prompts answer 400 `NotOverridable`. */
  set: (client: ApiClient, key: string, content: string) =>
    client.put<PromptCatalogEntryDto>(API + '/prompt-catalog/' + seg(key), { content }),
  /** Remove the override; the prompt returns to its default. */
  reset: (client: ApiClient, key: string) =>
    client.delete<PromptCatalogEntryDto>(API + '/prompt-catalog/' + seg(key)),
};

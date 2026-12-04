import type { RequestBody, SessionDetailDto, SessionMetadataPatch, SessionSaveRequest, SessionTagDto } from '../../api';

/** Split a comma-separated label list: trimmed, blanks dropped, duplicates removed case-insensitively. */
export function parseLabels(text: string): string[] {
  const out: string[] = [];
  const seen = new Set<string>();
  for (const raw of text.split(',')) {
    const label = raw.trim();
    if (!label || seen.has(label.toLowerCase())) continue;
    seen.add(label.toLowerCase());
    out.push(label);
  }
  return out;
}

/** The result of reading the tags text area. `invalid` lists the lines that are not `key: value` or `key=value`. */
export interface ParsedTags {
  tags: SessionTagDto[];
  invalid: string[];
}

/** One tag per line, `key: value` or `key=value`; a later line with the same key wins. */
export function parseTags(text: string): ParsedTags {
  const byKey = new Map<string, SessionTagDto>();
  const invalid: string[] = [];
  for (const raw of text.split('\n')) {
    const line = raw.trim();
    if (!line) continue;
    const at = line.search(/[:=]/);
    const key = at > 0 ? line.slice(0, at).trim() : '';
    const value = at > 0 ? line.slice(at + 1).trim() : '';
    if (!key || !value) {
      invalid.push(line);
      continue;
    }
    byKey.set(key.toLowerCase(), { key, value });
  }
  return { tags: [...byKey.values()], invalid };
}

/** Tags as the text area shows them. */
export function formatTags(tags: SessionTagDto[] | undefined): string {
  return (tags ?? []).map((t) => t.key + ': ' + t.value).join('\n');
}

/** The metadata edits that turn the current labels and tags into the desired ones. Null when nothing changed. */
export function metadataPatch(
  current: { labels?: string[]; tags?: SessionTagDto[] },
  labels: string[],
  tags: SessionTagDto[],
): RequestBody<SessionMetadataPatch> | null {
  const have = current.labels ?? [];
  const lower = (list: string[]) => new Set(list.map((l) => l.toLowerCase()));
  const want = lower(labels);
  const had = lower(have);
  const addLabels = labels.filter((l) => !had.has(l.toLowerCase()));
  const removeLabels = have.filter((l) => !want.has(l.toLowerCase()));
  const oldTags = new Map((current.tags ?? []).map((t) => [t.key.toLowerCase(), t]));
  const newKeys = new Set(tags.map((t) => t.key.toLowerCase()));
  const setTags = tags.filter((t) => {
    const old = oldTags.get(t.key.toLowerCase());
    return !old || old.value !== t.value || old.key !== t.key;
  });
  const removeTagKeys = [...oldTags.values()].filter((t) => !newKeys.has(t.key.toLowerCase())).map((t) => t.key);
  if (!addLabels.length && !removeLabels.length && !setTags.length && !removeTagKeys.length) return null;
  const patch: RequestBody<SessionMetadataPatch> = {};
  if (addLabels.length) patch.addLabels = addLabels;
  if (removeLabels.length) patch.removeLabels = removeLabels;
  if (setTags.length) patch.setTags = setTags;
  if (removeTagKeys.length) patch.removeTagKeys = removeTagKeys;
  return patch;
}

/** The replace body that renames a session and keeps everything else (`PUT /sessions/{id}` replaces the whole record). */
export function renameBody(detail: SessionDetailDto, title: string): SessionSaveRequest {
  return {
    title: title.trim(),
    endpointName: detail.endpointName ?? '',
    model: detail.model ?? '',
    labels: detail.labels,
    tags: detail.tags,
    messages: detail.messages,
  };
}

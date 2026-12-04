/**
 * Adapts the `/v3.0` wire format to the shapes the extension reads. The server answers in camelCase, pages every
 * collection, and names errors with a `code`; the extension's types were written against PascalCase replies with a
 * `Count`. These helpers keep the types stable: replies are converted to PascalCase, a page also carries `Count`, and
 * collection reads ask for the largest page so the extension still sees whole lists. Pure and unit-testable.
 */

/** Object keys whose values are maps keyed by data (palette roles, tool arguments, metadata), never converted. */
const MAP_KEYS = new Set<string>(['colors', 'args', 'arguments', 'metadata', 'providerState', 'models', 'env', 'headers']);

/** The largest page the server returns, used when the extension needs a whole collection. */
export const WHOLE_PAGE_SIZE = 1000;

/**
 * Converts a camelCase reply to PascalCase, recursively. Values under {@link MAP_KEYS} are kept as sent. A paged
 * reply (`Items` plus `TotalCount`) also gets `Count`, and an error reply (`Code` plus `Message`) also gets `Error`.
 *
 * @param value The parsed JSON value.
 * @param key The key the value was found under, if any.
 * @returns The converted value.
 */
export function pascalize(value: unknown, key?: string): unknown {
    if (Array.isArray(value)) {
        return value.map((item) => pascalize(item));
    }

    if (value === null || typeof value !== 'object' || (key !== undefined && MAP_KEYS.has(key))) {
        return value;
    }

    const out: Record<string, unknown> = {};
    for (const [k, v] of Object.entries(value as Record<string, unknown>)) {
        out[k.charAt(0).toUpperCase() + k.slice(1)] = pascalize(v, k);
    }

    if (Array.isArray(out.Items) && out.TotalCount !== undefined && out.Count === undefined) {
        out.Count = out.TotalCount;
    }

    if (typeof out.Code === 'string' && out.Message !== undefined && out.Error === undefined) {
        out.Error = out.Code;
    }

    return out;
}

/**
 * Adds `pageSize` set to {@link WHOLE_PAGE_SIZE} to a path that does not already choose a page size.
 *
 * @param path The request path, with or without a query string.
 * @returns The path asking for the whole collection.
 */
export function wholePage(path: string): string {
    if (/[?&]pageSize=/.test(path)) {
        return path;
    }

    return `${path}${path.includes('?') ? '&' : '?'}pageSize=${WHOLE_PAGE_SIZE}`;
}

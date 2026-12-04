/**
 * Turns a whole-list save into the per-record writes the `/v3.0` routes take. The manage views edit a copy of a
 * collection and save it as a list; the server changes one record at a time. Comparing the list with the records the
 * server holds now gives the creates, replaces, duplicates, and deletes to send, so a save never overwrites a record
 * it did not change. Pure and unit-testable.
 */

/** A record as the extension reads it: an optional server id and a name. */
export interface SyncRecord {
    /** The server-assigned id, when known. */
    Id?: string | null;

    /** The record name. */
    Name?: string;
}

/** One write to send. */
export interface RecordWrite<T> {
    /** `create` posts a new record, `replace` writes an existing one, `duplicate` copies `id` under a new name, `delete` removes `id`. */
    kind: 'create' | 'replace' | 'duplicate' | 'delete';

    /** The id written, duplicated, or deleted; absent for a create. */
    id?: string;

    /** The record to send; absent for a delete. */
    record?: T;
}

/** Fields never compared: the id and the revision the server assigns. */
const IGNORED = new Set<string>(['Id', 'Revision']);

function blank(value: unknown): boolean {
    return value === undefined || value === null || value === '';
}

/**
 * Whether saving `next` would change `current`. Only the fields `next` carries are compared, and a blank value equals
 * a missing one, so a blank secret (which keeps the stored secret) does not count as a change.
 *
 * @param current The record the server holds.
 * @param next The record to save.
 * @returns True when a field differs.
 */
export function recordChanged(current: object, next: object): boolean {
    const before = current as Record<string, unknown>;
    for (const [key, value] of Object.entries(next as Record<string, unknown>)) {
        if (IGNORED.has(key)) {
            continue;
        }

        const prior = before[key];
        if (blank(value) && blank(prior)) {
            continue;
        }

        if (JSON.stringify(value) !== JSON.stringify(prior)) {
            return true;
        }
    }

    return false;
}

/**
 * Plans the writes that make the server's collection match `items`. A saved record is matched to a stored one by id,
 * or by name when it has no id. A second saved record with an id already used is a duplicate (a copy saved under a
 * new name). With `deleteMissing`, stored records the list leaves out are deleted.
 *
 * @param current The records the server holds now.
 * @param items The list to save.
 * @param deleteMissing Whether records missing from `items` are deleted.
 * @returns The writes, in order: creates, replaces, and duplicates in list order, then deletes.
 */
export function planRecordWrites<T extends SyncRecord>(current: T[], items: T[], deleteMissing: boolean): RecordWrite<T>[] {
    const writes: RecordWrite<T>[] = [];
    const kept = new Set<string>();
    for (const item of items) {
        const match = current.find((c) => (item.Id ? c.Id === item.Id : !!c.Id && c.Name === item.Name));
        const id = match?.Id ?? undefined;
        if (!match || !id) {
            writes.push({ kind: 'create', record: item });
        } else if (kept.has(id)) {
            writes.push({ kind: 'duplicate', id, record: item });
        } else {
            kept.add(id);
            if (recordChanged(match, item)) {
                writes.push({ kind: 'replace', id, record: { ...item, Id: id } });
            }
        }
    }

    if (deleteMissing) {
        for (const stored of current) {
            if (stored.Id && !kept.has(stored.Id)) {
                writes.push({ kind: 'delete', id: stored.Id });
            }
        }
    }

    return writes;
}

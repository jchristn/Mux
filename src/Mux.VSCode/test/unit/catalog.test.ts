import assert from 'node:assert/strict';
import { test } from 'node:test';
import { PromptCatalogEntry } from '../../src/api/types';
import { CATALOG_CLICK_COMMANDS, groupCatalogByKind } from '../../src/manage/catalog';

function entry(partial: Partial<PromptCatalogEntry>): PromptCatalogEntry {
    return {
        key: 'k',
        kind: 'tool-description',
        scope: 'Global',
        displayName: 'Name',
        description: '',
        placeholders: [],
        default: 'd',
        effective: 'd',
        overridden: false,
        editable: true,
        ...partial,
    };
}

test('groupCatalogByKind sorts kinds alphabetically and entries by display name', () => {
    const groups = groupCatalogByKind([
        entry({ kind: 'tool-description', displayName: 'grep description' }),
        entry({ kind: 'compaction', displayName: 'Compaction user framing' }),
        entry({ kind: 'tool-description', displayName: 'edit_file description' }),
    ]);

    assert.deepEqual(groups.map((g) => g.kind), ['compaction', 'tool-description']);
    assert.deepEqual(groups[1].entries.map((e) => e.displayName), ['edit_file description', 'grep description']);
});

test('groupCatalogByKind returns an empty list for no entries', () => {
    assert.deepEqual(groupCatalogByKind([]), []);
});

test('catalog node kinds bind their matching management commands', () => {
    assert.equal(CATALOG_CLICK_COMMANDS['catalog-entry'], 'mux.manage.editCatalog');
    assert.equal(CATALOG_CLICK_COMMANDS['catalog-subagent'], 'mux.manage.editSubagent');
});

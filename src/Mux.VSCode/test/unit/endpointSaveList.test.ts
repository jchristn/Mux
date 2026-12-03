import assert from 'node:assert/strict';
import { test } from 'node:test';
import { buildEndpointSaveList } from '../../src/manage/endpointSaveList';
import { EndpointDetail } from '../../src/api/types';

function endpoint(id: string, name: string, extra: Partial<EndpointDetail> = {}): EndpointDetail {
    return { Id: id, Name: name, AdapterType: 'anthropic', Model: 'm', IsDefault: false, ApiKeySet: true, ...extra };
}

test('a rename keeps the endpoint id so the server keeps the stored API key', () => {
    const all = [endpoint('ep_a', 'alpha'), endpoint('ep_b', 'beta')];
    const edited: EndpointDetail = { ...all[0], Name: 'alpha-renamed', ApiKey: '' };
    const next = buildEndpointSaveList(all, all[0], edited);
    assert.equal(next.length, 2);
    const renamed = next.find((e) => e.Name === 'alpha-renamed');
    assert.equal(renamed?.Id, 'ep_a');
    assert.equal(renamed?.ApiKey, '');
    assert.equal(next.some((e) => e.Name === 'alpha'), false);
});

test('a rename keeps the id even when the form values lost it', () => {
    const all = [endpoint('ep_a', 'alpha')];
    const edited: EndpointDetail = { Name: 'renamed', AdapterType: 'anthropic', Model: 'm', IsDefault: false };
    const next = buildEndpointSaveList(all, all[0], edited);
    assert.deepEqual(next.map((e) => [e.Id, e.Name]), [['ep_a', 'renamed']]);
});

test('adding appends without an id and making a default demotes the others with blank keys', () => {
    const all = [endpoint('ep_a', 'alpha', { IsDefault: true })];
    const next = buildEndpointSaveList(all, undefined, { Name: 'new', AdapterType: 'ollama', Model: 'x', IsDefault: true });
    assert.equal(next.length, 2);
    assert.equal(next[1].Id, undefined);
    assert.equal(next[0].IsDefault, false);
    assert.equal(next[0].ApiKey, '');
});

test('without server ids the endpoint is matched by name, as before', () => {
    const all: EndpointDetail[] = [{ Name: 'alpha', AdapterType: 'ollama', Model: 'm', IsDefault: false }];
    const next = buildEndpointSaveList(all, all[0], { ...all[0], Model: 'n' });
    assert.deepEqual(next.map((e) => [e.Name, e.Model]), [['alpha', 'n']]);
});

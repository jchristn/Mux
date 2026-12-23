import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { RoutingSettingsDto } from '@mux/sdk/rest';
import { formatUsd, routingChoices, routingStatusView } from '../../src/routing/routingModel';

const dto = (fields: Partial<RoutingSettingsDto>): RoutingSettingsDto =>
    ({ profiles: [], endpoints: [], callKinds: [], spendTodayUsd: 0, warnings: [], ...fields }) as RoutingSettingsDto;

test('formatUsd keeps cents, four places under a cent, and treats non-numbers as zero', () => {
    assert.equal(formatUsd(1.5), '$1.50');
    assert.equal(formatUsd(0.0042), '$0.0042');
    assert.equal(formatUsd(0), '$0.00');
    assert.equal(formatUsd(Number.NaN), '$0.00');
});

test('the status view shows the active profile, today, and the caps, and flags a reached daily cap', () => {
    const view = routingStatusView(dto({ activeProfile: 'frugal', profiles: [{ name: 'frugal', rules: [] }], spendTodayUsd: 5, limits: { maxRunUsd: 1, maxDailyUsd: 5 } }));
    assert.equal(view.profile, 'frugal');
    assert.equal(view.today, '$5.00');
    assert.equal(view.runCap, '$1.00');
    assert.equal(view.dayCap, '$5.00');
    assert.equal(view.capReached, true);
    assert.equal(view.hidden, false);
});

test('the status view is hidden with no profiles and no caps, and shown for caps alone', () => {
    assert.equal(routingStatusView(dto({})).hidden, true);
    const capsOnly = routingStatusView(dto({ limits: { maxDailyUsd: 10 }, spendTodayUsd: 2 }));
    assert.equal(capsOnly.hidden, false);
    assert.equal(capsOnly.profile, undefined);
    assert.equal(capsOnly.runCap, undefined);
    assert.equal(capsOnly.capReached, false);
});

test('choices put Off first and mark the active profile case-insensitively', () => {
    const choices = routingChoices(dto({ activeProfile: 'NIGHT', profiles: [{ name: 'frugal', rules: [] }, { name: 'night', description: 'cheap', rules: [] }] }));
    assert.equal(choices.length, 3);
    assert.equal(choices[0].value, null);
    assert.equal(choices[0].active, false);
    assert.equal(choices[2].active, true);
    assert.equal(choices[2].detail, 'cheap');
    assert.equal(routingChoices(dto({ profiles: [{ name: 'a', rules: [] }] }))[0].active, true);
});

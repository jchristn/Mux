import assert from 'node:assert/strict';
import { test } from 'node:test';
import { ApiError } from '@mux/sdk/rest';
import { mirrorEventFromEnvelope } from '../../src/api/mirror';
import { joinQueued, sendSteering, steeredText, undeliveredTexts, type SteerClient } from '../../src/chat/steering';

function client(behavior: (runId: string, text: string) => Promise<unknown>): SteerClient & { calls: Array<[string, string]> } {
    const calls: Array<[string, string]> = [];
    return {
        calls,
        steerRun(runId: string, text: string) {
            calls.push([runId, text]);
            return behavior(runId, text);
        },
    };
}

test('sendSteering posts the trimmed text to the run and reports sent', async () => {
    const c = client(async () => ({ pending: 1 }));
    assert.deepEqual(await sendSteering(c, 'run_1', '  use v2  '), { outcome: 'sent', message: '' });
    assert.deepEqual(c.calls, [['run_1', 'use v2']]);
});

test('sendSteering queues when the run has no id yet or there is no client', async () => {
    const c = client(async () => undefined);
    assert.equal((await sendSteering(c, undefined, 'x')).outcome, 'queued');
    assert.equal((await sendSteering(undefined, 'run_1', 'x')).outcome, 'queued');
    assert.equal(c.calls.length, 0);
});

test('sendSteering never posts blank text', async () => {
    const c = client(async () => undefined);
    assert.deepEqual(await sendSteering(c, 'run_1', '   '), { outcome: 'failed', message: '' });
    assert.equal(c.calls.length, 0);
});

test('sendSteering maps 409 RunFinished to queued and other errors to failed with the message', async () => {
    const finished = client(async () => {
        throw new ApiError(409, { code: 'Conflict', message: 'Run has finished.', detailCode: 'RunFinished' });
    });
    assert.deepEqual(await sendSteering(finished, 'run_1', 'x'), { outcome: 'queued', message: 'Run has finished.' });

    for (const detailCode of ['SteeringFull', 'RunNotSteerable']) {
        const refused = client(async () => {
            throw new ApiError(409, { code: 'Conflict', message: 'refused ' + detailCode, detailCode });
        });
        assert.deepEqual(await sendSteering(refused, 'run_1', 'x'), { outcome: 'failed', message: 'refused ' + detailCode });
    }

    const missing = client(async () => {
        throw new ApiError(404, { code: 'NotFound', message: 'No run.' });
    });
    assert.equal((await sendSteering(missing, 'run_1', 'x')).outcome, 'failed');

    const network = client(async () => {
        throw new Error('socket hang up');
    });
    assert.deepEqual(await sendSteering(network, 'run_1', 'x'), { outcome: 'failed', message: 'socket hang up' });
});

test('steeredText reads run_steered events only', () => {
    assert.equal(steeredText({ eventType: 'run_steered', text: 'use v2', steeringId: 'str_1' }), 'use v2');
    assert.equal(steeredText({ eventType: 'run_steered', text: '  ' }), undefined);
    assert.equal(steeredText({ eventType: 'run_steered' }), undefined);
    assert.equal(steeredText({ eventType: 'assistant_text', text: 'hi' }), undefined);
});

test('undeliveredTexts keeps the order and skips malformed entries', () => {
    assert.deepEqual(
        undeliveredTexts({ eventType: 'steering_undelivered', messages: [{ text: 'a' }, { text: ' ' }, null, 7, { steeringId: 'x' }, { text: 'b' }] }),
        ['a', 'b'],
    );
    assert.deepEqual(undeliveredTexts({ eventType: 'steering_undelivered', messages: 'nope' }), []);
    assert.deepEqual(undeliveredTexts({ eventType: 'run_steered', text: 'a' }), []);
});

test('joinQueued trims, drops blanks, and separates with a blank line', () => {
    assert.equal(joinQueued([' a ', '', 'b']), 'a\n\nb');
    assert.equal(joinQueued([]), '');
});

test('the mirror renders run_steered as a steered event', () => {
    assert.deepEqual(mirrorEventFromEnvelope({ eventType: 'run_steered', text: 'use v2', steeringId: 'str_1' }), { kind: 'steered', text: 'use v2' });
    assert.deepEqual(mirrorEventFromEnvelope({ eventType: 'run_steered' }), { kind: 'steered', text: '' });
});

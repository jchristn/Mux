import { describe, expect, it } from 'vitest';
import { ApiError } from '../../api';
import { applyFrame, fromTranscript, historyFromItems, initialState } from './chatModel';
import { classifySteerError, joinQueued, undeliveredTexts } from './steering';

describe('steering', () => {
  it('classifies a 409 RunFinished as queued and everything else as failed', () => {
    expect(
      classifySteerError(new ApiError(409, { code: 'Conflict', message: 'done', detailCode: 'RunFinished' })),
    ).toBe('queued');
    expect(
      classifySteerError(new ApiError(409, { code: 'Conflict', message: 'full', detailCode: 'SteeringFull' })),
    ).toBe('failed');
    expect(
      classifySteerError(new ApiError(409, { code: 'Conflict', message: 'm', detailCode: 'RunNotSteerable' })),
    ).toBe('failed');
    expect(classifySteerError(new ApiError(404, { code: 'NotFound', message: 'nope' }))).toBe('failed');
    expect(classifySteerError(new Error('network'))).toBe('failed');
    expect(classifySteerError(undefined)).toBe('failed');
  });

  it('reads the texts of a steering_undelivered frame in order and ignores other frames', () => {
    const frame = {
      eventType: 'steering_undelivered',
      runId: 'r1',
      messages: [{ text: 'first' }, { text: '  ' }, { steeringId: 'x' }, { text: 'second' }, null, 'junk'],
    };
    expect(undeliveredTexts(frame)).toEqual(['first', 'second']);
    expect(undeliveredTexts({ eventType: 'steering_undelivered', messages: 'nope' })).toEqual([]);
    expect(undeliveredTexts({ eventType: 'run_steered', text: 'x' })).toEqual([]);
  });

  it('joins queued texts with blank lines, trimmed, skipping blanks', () => {
    expect(joinQueued([' a ', '', 'b'])).toBe('a\n\nb');
    expect(joinQueued([])).toBe('');
  });

  it('shows a run_steered frame as a steering user message in arrival order', () => {
    let state = applyFrame(initialState, { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' }, 'r1');
    state = applyFrame(
      state,
      { eventType: 'run_steered', runId: 'r1', steeringId: 'str_1', text: 'use v2', iteration: 2 },
      'r1',
    );
    state = applyFrame(
      state,
      { eventType: 'run_steered', runId: 'r1', steeringId: 'str_2', text: 'and add tests', iteration: 2 },
      'r1',
    );
    expect(state.items).toEqual([
      expect.objectContaining({ kind: 'user', text: 'use v2', steering: true }),
      expect.objectContaining({ kind: 'user', text: 'and add tests', steering: true }),
    ]);
    expect(state.run?.runId).toBe('r1');
    expect(historyFromItems(state.items)).toEqual([
      { role: 'user', content: 'use v2' },
      { role: 'user', content: 'and add tests' },
    ]);
  });

  it('marks saved steering messages when it rebuilds a transcript', () => {
    const items = fromTranscript([
      { role: 'user', content: 'fix it', displayOnly: false },
      { role: 'user', content: 'use v2', displayOnly: false, steering: true },
      { role: 'assistant', content: 'done', displayOnly: false },
    ]);
    expect(items[0]).toMatchObject({ kind: 'user', text: 'fix it' });
    expect(items[0]).not.toHaveProperty('steering');
    expect(items[1]).toMatchObject({ kind: 'user', text: 'use v2', steering: true });
    expect(items[2]).toMatchObject({ kind: 'assistant', text: 'done' });
  });
});

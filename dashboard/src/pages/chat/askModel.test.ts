import { describe, expect, it } from 'vitest';
import { CONFIRM_NO, CONFIRM_YES, confirmAnswer, confirmLabelKey, parseQuestion, questionKind } from './askModel';
import { applyFrame, initialState } from './chatModel';

const options = [
  { label: 'Postgres', description: 'Relational' },
  { label: 'Sqlite', description: '' },
];

describe('ask_user questions', () => {
  it('treats a missing or unknown kind as choice', () => {
    expect(questionKind(undefined)).toBe('choice');
    expect(questionKind('choice')).toBe('choice');
    expect(questionKind('something-new')).toBe('choice');
    expect(questionKind('confirm')).toBe('confirm');
  });

  it('keeps a single-choice question as sent', () => {
    expect(parseQuestion({ question: 'Which?', options })).toEqual({ questionKind: 'choice', options, multiSelect: false });
  });

  it('keeps multi_select for a choice question', () => {
    expect(parseQuestion({ kind: 'choice', options, multiSelect: true }).multiSelect).toBe(true);
  });

  it('gives a confirm question Yes and No and forces single select', () => {
    const parsed = parseQuestion({ kind: 'confirm', multiSelect: true });
    expect(parsed.questionKind).toBe('confirm');
    expect(parsed.multiSelect).toBe(false);
    expect(parsed.options.map((o) => o.label)).toEqual([CONFIRM_YES, CONFIRM_NO]);
  });

  it('keeps server-supplied Yes and No options for confirm', () => {
    const served = [
      { label: 'Yes', description: 'Go ahead' },
      { label: 'No', description: '' },
    ];
    expect(parseQuestion({ kind: 'confirm', options: served }).options).toEqual(served);
  });

  it('answers confirm with the wire labels and displays them through the catalog', () => {
    expect(confirmAnswer(true)).toEqual({ answers: ['Yes'], other: '', skip: false });
    expect(confirmAnswer(false)).toEqual({ answers: ['No'], other: '', skip: false });
    expect(confirmLabelKey('Yes')).toBe('chat.confirmYes');
    expect(confirmLabelKey('No')).toBe('chat.confirmNo');
    expect(confirmLabelKey('Sqlite')).toBeNull();
  });

  it('folds an ask_user frame into a pending question item with its kind', () => {
    const state = applyFrame(
      initialState,
      { eventType: 'ask_user', runId: 'r1', questionId: 'q1', question: 'Delete it?', kind: 'confirm' },
      'r1',
    );
    expect(state.items[0]).toMatchObject({ kind: 'question', questionKind: 'confirm', questionId: 'q1', status: 'pending' });
    const legacy = applyFrame(initialState, { eventType: 'ask_user', runId: 'r1', questionId: 'q2', question: 'Pick', options }, 'r1');
    expect(legacy.items[0]).toMatchObject({ questionKind: 'choice', options });
  });
});

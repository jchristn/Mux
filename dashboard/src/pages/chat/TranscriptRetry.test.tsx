import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../../i18n/runtime';
import type { ChatItem } from './chatModel';
import { Transcript, type TranscriptHandlers } from './Transcript';

beforeAll(() => {
  localStorage.setItem('mux.dashboard.locale', 'en');
  initI18n();
});
afterEach(cleanup);

const items: ChatItem[] = [
  { kind: 'user', id: 'u1', text: 'one' },
  { kind: 'assistant', id: 'a1', runId: 'r1', text: 'first', thinking: '', streaming: false } as ChatItem,
  { kind: 'user', id: 'u2', text: 'two' },
  { kind: 'assistant', id: 'a2', runId: 'r2', text: 'second', thinking: '', streaming: false } as ChatItem,
];

function handlers(onRetryTurn = vi.fn()): TranscriptHandlers {
  return {
    onDecide: vi.fn(),
    onAnswer: vi.fn(),
    onAcceptPlan: vi.fn(),
    onRevisePlan: vi.fn(),
    onRetry: vi.fn(),
    onRetryTurn,
  };
}

function show(list: ChatItem[], busy: boolean, h: TranscriptHandlers) {
  render(<Transcript items={list} busy={busy} ownRunId="" approvalsAllowed empty={null} handlers={h} />);
}

describe('Transcript Retry button', () => {
  it('shows one Retry button, on the last user turn', () => {
    show(items, false, handlers());
    const buttons = screen.getAllByTestId('chat-retry-turn');
    expect(buttons).toHaveLength(1);
    const bubbles = screen.getAllByTestId('chat-user');
    expect(bubbles[1].contains(buttons[0])).toBe(true);
    expect(bubbles[0].contains(buttons[0])).toBe(false);
    expect(buttons[0].textContent).toContain('Retry');
    expect(buttons[0].getAttribute('title')).toContain('restore its files');
  });

  it('calls onRetryTurn when clicked', () => {
    const onRetryTurn = vi.fn();
    show(items, false, handlers(onRetryTurn));
    fireEvent.click(screen.getByTestId('chat-retry-turn'));
    expect(onRetryTurn).toHaveBeenCalledTimes(1);
  });

  it('hides the button while a turn runs', () => {
    show(items, true, handlers());
    expect(screen.queryByTestId('chat-retry-turn')).toBeNull();
  });

  it('shows no button without a user turn', () => {
    show([{ kind: 'notice', id: 'n', tone: 'info', text: { key: 'chat.stopped' } }], false, handlers());
    expect(screen.queryByTestId('chat-retry-turn')).toBeNull();
  });
});

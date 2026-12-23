import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../../i18n/runtime';
import { Composer } from './Composer';

beforeAll(() => {
  localStorage.setItem('mux.dashboard.locale', 'en');
  initI18n();
});
afterEach(cleanup);

function setup(props: { busy: boolean; onSendNow?: (text: string) => void }) {
  const onSend = vi.fn(() => true);
  const onStop = vi.fn();
  render(
    <Composer
      busy={props.busy}
      disabled={false}
      entries={[]}
      endpoints={[]}
      workingDirectory=""
      endpoint="e"
      onSend={onSend}
      onStop={onStop}
      onSendNow={props.onSendNow}
      focusKey={0}
    />,
  );
  return { onSend, onStop, input: screen.getByTestId('chat-input') as HTMLTextAreaElement };
}

describe('Composer "Send now"', () => {
  it('is hidden while idle', () => {
    setup({ busy: false, onSendNow: vi.fn() });
    expect(screen.queryByTestId('chat-send-now')).toBeNull();
    expect(screen.getByTestId('chat-send')).toBeTruthy();
  });

  it('is hidden while busy when the run cannot be steered', () => {
    setup({ busy: true });
    expect(screen.queryByTestId('chat-send-now')).toBeNull();
    expect(screen.getByTestId('chat-stop')).toBeTruthy();
  });

  it('shows next to Stop while busy, is disabled until there is text, and sends then clears', () => {
    const onSendNow = vi.fn();
    const { input, onSend } = setup({ busy: true, onSendNow });
    const button = screen.getByTestId('chat-send-now') as HTMLButtonElement;
    expect(button.textContent).toContain('Send now');
    expect(button.disabled).toBe(true);
    fireEvent.change(input, { target: { value: 'use v2' } });
    expect(button.disabled).toBe(false);
    fireEvent.click(button);
    expect(onSendNow).toHaveBeenCalledWith('use v2');
    expect(onSend).not.toHaveBeenCalled();
    expect(input.value).toBe('');
  });

  it('sends with Ctrl+Enter and Cmd+Enter while busy; plain Enter does not steer', () => {
    const onSendNow = vi.fn();
    const { input } = setup({ busy: true, onSendNow });
    fireEvent.change(input, { target: { value: 'one' } });
    fireEvent.keyDown(input, { key: 'Enter' });
    expect(onSendNow).not.toHaveBeenCalled();
    fireEvent.keyDown(input, { key: 'Enter', ctrlKey: true });
    expect(onSendNow).toHaveBeenLastCalledWith('one');
    fireEvent.change(input, { target: { value: 'two' } });
    fireEvent.keyDown(input, { key: 'Enter', metaKey: true });
    expect(onSendNow).toHaveBeenLastCalledWith('two');
    expect(onSendNow).toHaveBeenCalledTimes(2);
  });

  it('does not steer blank text', () => {
    const onSendNow = vi.fn();
    const { input } = setup({ busy: true, onSendNow });
    fireEvent.change(input, { target: { value: '   ' } });
    fireEvent.keyDown(input, { key: 'Enter', ctrlKey: true });
    expect(onSendNow).not.toHaveBeenCalled();
  });
});

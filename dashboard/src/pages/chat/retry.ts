/**
 * Retry the last turn: the pure parts of `/retry` and the Retry button (which turn, what to show, which notice).
 * The server half is `POST /v3.0/api/sessions/{id}/retry`; the rerun goes through the chat stream as usual.
 */
import type { SessionRetryResult } from '../../api';
import type { ChatItem } from './chatModel';
import type { Prompt } from './useChat';

/** The index of the last user turn in the transcript, or -1. */
export function lastUserIndex(items: ChatItem[]): number {
  for (let i = items.length - 1; i >= 0; i--) if (items[i].kind === 'user') return i;
  return -1;
}

/** The transcript without the last user turn and everything after it (an unsaved conversation's local rewind). */
export function cutLastTurn(items: ChatItem[]): ChatItem[] {
  const index = lastUserIndex(items);
  return index < 0 ? items : items.slice(0, index);
}

/**
 * What the rerun shows and sends. Edited text replaces both. Otherwise the server's prompt is sent; the bubble shows
 * the page's own typed text for that turn when it has it (so attached file blocks stay out of the bubble).
 */
export function retryPrompt(
  result: Pick<SessionRetryResult, 'prompt' | 'originalPrompt'>,
  edited: string,
  last: Prompt | null,
): Prompt {
  const text = edited.trim();
  if (text) return { display: text, prompt: text };
  if (last && last.prompt === result.prompt) return last;
  return { display: result.prompt, prompt: result.prompt };
}

/** The notice key that says what happened to the files. */
export function retryNoticeKey(
  result: Pick<SessionRetryResult, 'isRepository' | 'filesRestored' | 'filesSkipped'>,
): string {
  if (!result.isRepository) return 'chat.retryConversationOnly';
  if (result.filesRestored) return 'chat.retryRestored';
  if (result.filesSkipped) return 'chat.retryFilesSkipped';
  return '';
}

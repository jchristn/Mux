import type { AskOption } from './chatModel';

/**
 * `ask_user` questions (P4.5): `choice` (2 to 4 options, one or several with multiSelect) or `confirm` (a yes/no
 * question). A missing or unknown `kind` is `choice`. Confirm answers use the wire labels `Yes` and `No`, never the
 * localized text the card shows.
 */
export type QuestionKind = 'choice' | 'confirm';

/** The wire labels of a confirm question's two answers. */
export const CONFIRM_YES = 'Yes';
export const CONFIRM_NO = 'No';

/** The parsed shape of an `ask_user` frame. */
export interface ParsedQuestion {
  questionKind: QuestionKind;
  options: AskOption[];
  multiSelect: boolean;
}

/** The question kind of a frame: `confirm` only when the frame says so. */
export function questionKind(value: unknown): QuestionKind {
  return value === 'confirm' ? 'confirm' : 'choice';
}

/** Options and selection mode of a frame. A confirm question always offers Yes and No and is single-select. */
export function parseQuestion(frame: Record<string, unknown>): ParsedQuestion {
  const kind = questionKind(frame.kind);
  const options: AskOption[] = Array.isArray(frame.options)
    ? (frame.options as Record<string, unknown>[])
        .filter((o) => o && typeof o.label === 'string')
        .map((o) => ({ label: o.label as string, description: typeof o.description === 'string' ? o.description : '' }))
    : [];
  if (kind === 'confirm') {
    const has = (label: string) => options.some((o) => o.label === label);
    const confirmOptions =
      has(CONFIRM_YES) && has(CONFIRM_NO)
        ? options
        : [
            { label: CONFIRM_YES, description: '' },
            { label: CONFIRM_NO, description: '' },
          ];
    return { questionKind: kind, options: confirmOptions, multiSelect: false };
  }
  return { questionKind: kind, options, multiSelect: frame.multiSelect === true };
}

/** The answer body for a confirm question. */
export function confirmAnswer(yes: boolean): { answers: string[]; other: string; skip: boolean } {
  return { answers: [yes ? CONFIRM_YES : CONFIRM_NO], other: '', skip: false };
}

/** The catalog key that displays a confirm wire label, or null for any other answer text. */
export function confirmLabelKey(label: string): string | null {
  if (label === CONFIRM_YES) return 'chat.confirmYes';
  if (label === CONFIRM_NO) return 'chat.confirmNo';
  return null;
}

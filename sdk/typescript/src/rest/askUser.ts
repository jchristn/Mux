import type { AskUserEvent, AskUserKind, AskUserOption } from "./streamEvents.ts";

/** The wire label that answers a `confirm` question yes. Never localized; show localized text, send this. */
export const ASK_USER_YES = "Yes";

/** The wire label that answers a `confirm` question no. Never localized; show localized text, send this. */
export const ASK_USER_NO = "No";

/**
 * An answer to an `ask_user` question, as `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer` and the socket
 * `answer` action take it: chosen option labels, free text under "Other", or a dismissal.
 */
export interface AskUserAnswer {
  /** The chosen option labels (`Yes` or `No` for a `confirm` question). */
  answers?: string[];
  /** Free text the user typed instead of choosing an option. */
  other?: string;
  /** True to dismiss the question; the model continues without an answer. */
  skip?: boolean;
}

/** The question's kind; `choice` when the server did not say (servers before 3.0). */
export function askUserKind(event: Pick<AskUserEvent, "kind">): AskUserKind {
  return event.kind === "confirm" ? "confirm" : "choice";
}

/**
 * The options to show. A `confirm` question offers `Yes` and `No` even when the frame carries no options; a
 * `choice` question offers what the model sent.
 */
export function askUserOptions(event: Pick<AskUserEvent, "kind" | "options">): AskUserOption[] {
  if (askUserKind(event) === "confirm") {
    const sent = (event.options ?? []).filter((o) => o.label === ASK_USER_YES || o.label === ASK_USER_NO);
    return sent.length === 2 ? sent : [{ label: ASK_USER_YES }, { label: ASK_USER_NO }];
  }
  return event.options ?? [];
}

/** The answer for a `confirm` question. */
export function confirmAnswer(yes: boolean): AskUserAnswer {
  return { answers: [yes ? ASK_USER_YES : ASK_USER_NO] };
}

/** The body of the answer route for one question and answer. */
export function askUserAnswerBody(event: Pick<AskUserEvent, "runId" | "questionId">, answer: AskUserAnswer): { runId: string; questionId: string; answers: string[]; other?: string; skip: boolean } {
  const body: { runId: string; questionId: string; answers: string[]; other?: string; skip: boolean } = {
    runId: event.runId,
    questionId: event.questionId,
    answers: answer.skip ? [] : (answer.answers ?? []),
    skip: answer.skip === true,
  };
  if (!answer.skip && answer.other !== undefined && answer.other.length > 0) body.other = answer.other;
  return body;
}

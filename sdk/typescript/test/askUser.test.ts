// Tests of the ask_user helpers and the answer route.
import { test } from "node:test";
import assert from "node:assert/strict";

import { ASK_USER_NO, ASK_USER_YES, MuxClient, askUserKind, askUserOptions, confirmAnswer, type AskUserEvent, type ChatStreamEvent } from "../src/rest/index.ts";

const question = (extra: Partial<AskUserEvent>): AskUserEvent => ({
  eventType: "ask_user", runId: "run_1", sessionId: "ses_1", questionId: "q_1", question: "Which database?",
  options: [{ label: "Postgres", description: "relational" }, { label: "Redis" }], multiSelect: false, allowOther: true, allowSkip: true, timeoutSeconds: 900, ...extra,
});

test("a question without kind is a choice; confirm offers Yes and No even with no options", () => {
  assert.equal(askUserKind(question({})), "choice");
  assert.equal(askUserKind(question({ kind: "confirm" })), "confirm");
  assert.deepEqual(askUserOptions(question({})).map((o) => o.label), ["Postgres", "Redis"]);
  assert.deepEqual(askUserOptions(question({ kind: "confirm", options: [] })), [{ label: "Yes" }, { label: "No" }]);
  assert.deepEqual(askUserOptions(question({ kind: "confirm", options: [{ label: "Yes", description: "y" }, { label: "No" }] })).map((o) => o.label), [ASK_USER_YES, ASK_USER_NO]);
  assert.deepEqual(confirmAnswer(true), { answers: ["Yes"] });
  assert.deepEqual(confirmAnswer(false), { answers: ["No"] });
});

test("the stream carries kind on ask_user", async () => {
  const frame = 'event: ask_user\ndata: {"eventType":"ask_user","runId":"r","sessionId":"s","questionId":"q","question":"Ship it?","kind":"confirm","options":[{"label":"Yes"},{"label":"No"}],"multiSelect":false}\n\nevent: run_canceled\ndata: {"eventType":"run_canceled","runId":"r","sessionId":"s"}\n\n';
  const client = new MuxClient({ fetch: async () => new Response(frame, { status: 200 }) });
  const seen: ChatStreamEvent[] = [];
  for await (const event of client.chatStream({ askUser: true })) seen.push(event);
  const asked = seen[0] as AskUserEvent;
  assert.equal(asked.kind, "confirm");
  assert.equal(askUserKind(asked), "confirm");
});

test("answerQuestion posts labels, free text, or a dismissal to the answer route", async () => {
  const sent: Array<{ url: string; body: unknown }> = [];
  const client = new MuxClient({
    apiKey: "k",
    fetch: async (url, init) => {
      sent.push({ url, body: JSON.parse(String(init.body)) });
      return new Response('{"accepted":true}', { status: 200 });
    },
  });
  const q = question({});
  await client.answerQuestion(q, { answers: ["Postgres", "Redis"] });
  await client.answerQuestion(q, { other: "SQLite" });
  await client.answerQuestion(q, confirmAnswer(false));
  await client.answerQuestion(q, { skip: true, answers: ["ignored"] });
  assert.equal(sent[0].url, "http://127.0.0.1:8710/v3.0/api/runs/run_1/questions/q_1/answer");
  assert.deepEqual(sent.map((s) => s.body), [
    { runId: "run_1", questionId: "q_1", answers: ["Postgres", "Redis"], skip: false },
    { runId: "run_1", questionId: "q_1", answers: [], other: "SQLite", skip: false },
    { runId: "run_1", questionId: "q_1", answers: ["No"], skip: false },
    { runId: "run_1", questionId: "q_1", answers: [], skip: true },
  ]);
});

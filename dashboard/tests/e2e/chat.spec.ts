import { expect, test } from '@playwright/test';
import { mockServer, now } from './mock';
import { at } from './routes';

// The ask_user question card (P4.5): the chat stream is replaced in the page by one that stays open, so the card stays
// pending, and the answer goes to the mocked POST /runs/{runId}/questions/{questionId}/answer.

const frames = (question: Record<string, unknown>) =>
  [
    ['run_accepted', { runId: 'run_e2e', sessionId: 'ses_e2e' }],
    ['ask_user', { runId: 'run_e2e', questionId: 'q_e2e', ...question }],
  ]
    .map(([event, data]) => 'event: ' + event + '\ndata: ' + JSON.stringify(data) + '\n\n')
    .join('');

test('a confirm question shows Yes and No in the page language and answers with the wire label', async ({ page }) => {
  await page.clock.setFixedTime(now);
  await page.addInitScript(
    ({ body }) => {
      const original = window.fetch.bind(window);
      window.fetch = (input: RequestInfo | URL, init?: RequestInit) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
        if (!url.includes('/chat/stream')) return original(input, init);
        const stream = new ReadableStream<Uint8Array>({
          start(controller) {
            controller.enqueue(new TextEncoder().encode(body));
          },
        });
        return Promise.resolve(new Response(stream, { status: 200, headers: { 'Content-Type': 'text/event-stream' } }));
      };
      localStorage.setItem('mux.dashboard.locale', 'de');
    },
    { body: frames({ kind: 'confirm', question: 'Delete the build folder?', allowOther: false }) },
  );
  const mock = await mockServer(page);
  let answer: unknown = null;
  await page.route(/\/v3\.0\/api\/runs\/run_e2e\/questions\/q_e2e\/answer$/, async (route) => {
    answer = route.request().postDataJSON();
    await route.fulfill({ status: 200, contentType: 'application/json', body: '{}' });
  });

  await page.goto(at('/chat'));
  await page.getByTestId('chat-input').fill('Clean up please');
  await page.getByTestId('chat-send').click();
  const card = page.getByTestId('chat-question');
  await expect(card).toContainText('Delete the build folder?');
  await expect(card.getByRole('button', { name: 'Ja' })).toBeVisible();
  await expect(card.getByRole('button', { name: 'Nein' })).toBeVisible();
  await expect(card.getByRole('radio')).toHaveCount(0);
  await card.getByRole('button', { name: 'Ja' }).click();
  await expect.poll(() => answer).toMatchObject({ answers: ['Yes'], skip: false });
  expect(mock.unmocked).toEqual([]);
});

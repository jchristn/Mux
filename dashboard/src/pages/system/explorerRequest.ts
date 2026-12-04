/**
 * The API Explorer's raw request: any method and path on this server through the shared `@mux/sdk` transport (so the
 * session cookie, relay prefix, and locale apply), returned whatever its status, with timing and size. With `onChunk`
 * the body is read as a stream and reported as it arrives.
 */
import { ApiError, mux } from '../../api';

/** One raw answer. */
export interface RawResult {
  status: number;
  statusText: string;
  headers: Record<string, string>;
  bodyText: string;
  durationMs: number;
  bytes: number;
  url: string;
}

/** Send one request. Throws ApiError only when no answer arrived (`NetworkError`, or `Aborted` after `signal`). */
export async function runRaw(
  method: string,
  pathAndQuery: string,
  body: string | null,
  headers: Record<string, string>,
  signal?: AbortSignal,
  onChunk?: (textSoFar: string, bytesSoFar: number) => void,
): Promise<RawResult> {
  const started = Date.now();
  const sendsBody = body !== null && method !== 'GET' && method !== 'HEAD';
  let response: Response;
  try {
    response = await mux.http.sendUnchecked(
      { method, path: pathAndQuery, bodyText: sendsBody ? body : undefined },
      { signal, headers },
    );
  } catch (error) {
    if ((error as { name?: string } | null)?.name === 'AbortError') {
      throw new ApiError(0, { code: 'Aborted', message: 'The request was canceled.' });
    }
    throw error;
  }
  let bodyText = '';
  let bytes = 0;
  const reader = onChunk && typeof TextDecoder !== 'undefined' ? response.body?.getReader() : undefined;
  if (reader) {
    const decoder = new TextDecoder();
    for (;;) {
      const chunk = await reader.read();
      if (chunk.done) break;
      bytes += chunk.value.byteLength;
      bodyText += decoder.decode(chunk.value, { stream: true });
      onChunk?.(bodyText, bytes);
    }
    bodyText += decoder.decode();
  } else {
    bodyText = await response.text();
    bytes = new TextEncoder().encode(bodyText).length;
  }
  const result: Record<string, string> = {};
  response.headers.forEach((value, key) => {
    result[key] = value;
  });
  return {
    status: response.status,
    statusText: response.statusText,
    headers: result,
    bodyText,
    durationMs: Date.now() - started,
    bytes,
    url: mux.http.url(pathAndQuery),
  };
}

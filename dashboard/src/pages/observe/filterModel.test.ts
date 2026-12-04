import { describe, expect, it } from 'vitest';
import {
  auditFilterQuery,
  hasFilter,
  pagingOf,
  parseStatus,
  requestFilterQuery,
  timeFilter,
  toLocalInput,
} from './filterModel';

describe('parseStatus', () => {
  it('reads a code, a class, and a range', () => {
    expect(parseStatus('500')).toEqual({ statusCode: 500 });
    expect(parseStatus('4xx')).toEqual({ statusMin: 400, statusMax: 499 });
    expect(parseStatus('5XX')).toEqual({ statusMin: 500, statusMax: 599 });
    expect(parseStatus('400 - 404')).toEqual({ statusMin: 400, statusMax: 404 });
    expect(parseStatus('')).toEqual({});
  });
  it('rejects anything else', () => {
    expect(parseStatus('50')).toBeNull();
    expect(parseStatus('600')).toBeNull();
    expect(parseStatus('404-400')).toBeNull();
    expect(parseStatus('abc')).toBeNull();
  });
});

describe('requestFilterQuery', () => {
  it('maps URL filters to API parameters and drops empty ones', () => {
    expect(
      requestFilterQuery({
        method: 'POST',
        status: '5xx',
        failed: 'true',
        pathContains: ' /v3.0/api/ ',
        requestId: '',
        isRelayed: 'false',
        minDurationMs: '100',
        maxDurationMs: 'x',
        fromUtc: '2026-12-01T00:00:00.000Z',
        toUtc: '',
      }),
    ).toEqual({
      method: 'POST',
      statusMin: 500,
      statusMax: 599,
      failed: true,
      pathContains: '/v3.0/api/',
      isRelayed: false,
      minDurationMs: 100,
      fromUtc: '2026-12-01T00:00:00.000Z',
    });
  });
  it('ignores an invalid status rather than sending it', () => {
    expect(requestFilterQuery({ status: 'oops' })).toEqual({});
  });
  it('converts a local datetime input to UTC', () => {
    const local = '2026-12-01T10:30';
    expect(requestFilterQuery({ fromUtc: local }).fromUtc).toBe(new Date(local).toISOString());
  });
});

describe('auditFilterQuery', () => {
  it('keeps a prefix event type and the other filters', () => {
    expect(
      auditFilterQuery({ eventType: 'auth.', result: 'failure', sourceIp: '127.0.0.1', isRelayed: 'true' }),
    ).toEqual({
      eventType: 'auth.',
      result: 'failure',
      sourceIp: '127.0.0.1',
      isRelayed: true,
    });
  });
});

describe('time helpers', () => {
  it('round-trips an ISO time through the local input format', () => {
    const iso = new Date(2026, 11, 1, 9, 5).toISOString();
    expect(toLocalInput(iso)).toBe('2026-12-01T09:05');
    expect(timeFilter(toLocalInput(iso))).toBe(iso);
    expect(toLocalInput('2026-12-01T09:05')).toBe('2026-12-01T09:05');
    expect(toLocalInput('')).toBe('');
    expect(timeFilter('')).toBeUndefined();
  });
});

describe('hasFilter and pagingOf', () => {
  it('detects filters and keeps paging keys', () => {
    expect(hasFilter({})).toBe(false);
    expect(hasFilter({ failed: true })).toBe(true);
    expect(pagingOf({ pageNumber: 2, pageSize: 25, sortBy: 'createdUtc', sortDir: 'desc', method: 'GET' })).toEqual({
      pageNumber: 2,
      pageSize: 25,
      sortBy: 'createdUtc',
      sortDir: 'desc',
    });
  });
});

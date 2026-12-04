import { describe, expect, it } from 'vitest';
import {
  formatBytes,
  formatDate,
  formatDuration,
  formatList,
  formatNumber,
  formatPercent,
  formatRelativeTime,
} from './format';

describe('formatters use the explicit locale', () => {
  it('numbers', () => {
    expect(formatNumber('en', 1234567)).toBe('1,234,567');
    expect(formatNumber('de', 1234567)).toBe('1.234.567');
    expect(formatNumber('en', null)).toBe('');
  });
  it('percent', () => {
    expect(formatPercent('en', 0.987)).toBe('98.7%');
  });
  it('relative time', () => {
    const now = Date.UTC(2026, 10, 17, 12, 0, 0);
    expect(formatRelativeTime('en', new Date(now - 3 * 60_000), now)).toBe('3 minutes ago');
    expect(formatRelativeTime('en', new Date(now - 26 * 3600_000), now)).toBe('yesterday');
    expect(formatRelativeTime('fr', new Date(now - 3 * 60_000), now)).toBe('il y a 3 minutes');
  });
  it('durations and bytes', () => {
    expect(formatDuration('en', 820)).toBe('820 ms');
    expect(formatDuration('en', 3400)).toBe('3.4 sec');
    expect(formatBytes('en', 812)).toBe('812 byte');
    expect(formatBytes('en', 18 * 1024)).toBe('18 kB');
  });
  it('lists', () => {
    expect(formatList('en', ['a', 'b', 'c'])).toBe('a, b, and c');
  });
});

describe('formatters across script and direction families', () => {
  const now = Date.UTC(2026, 10, 17, 12, 0, 0);
  it('Arabic relative time and numbers', () => {
    expect(formatRelativeTime('ar', new Date(now - 3 * 60_000), now)).toContain('\u062f\u0642\u0627\u0626\u0642');
    expect(formatNumber('ar', 1234)).toBe(new Intl.NumberFormat('ar').format(1234));
  });
  it('Japanese dates, relative time, and bytes', () => {
    expect(formatDate('ja', '2026-11-17T12:00:00Z')).toBe('2026/11/17');
    expect(formatRelativeTime('ja', new Date(now - 3 * 60_000), now)).toBe('3 分前');
    expect(formatBytes('ja', 18 * 1024)).toBe('18 KB');
  });
  it('durations join units with the locale list format, not a fixed separator', () => {
    expect(formatDuration('en', 125_000)).toBe('2 min 5 sec');
    expect(formatDuration('de', 3_780_000)).toBe(
      formatList(
        'de',
        [
          formatNumber('de', 1, { style: 'unit', unit: 'hour', unitDisplay: 'short' }),
          formatNumber('de', 3, { style: 'unit', unit: 'minute', unitDisplay: 'short' }),
        ],
        'unit',
      ),
    );
  });
  it('lists in German and Japanese', () => {
    expect(formatList('de', ['a', 'b', 'c'])).toBe('a, b und c');
    expect(formatList('ja', ['a', 'b', 'c'])).toBe('a、b、c');
  });
});

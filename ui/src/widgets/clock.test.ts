import { describe, expect, it } from 'vitest';
import { formatClock, formatDate } from './clock';

// Built from local components so the expected text does not depend on the machine's time zone.
const sample = new Date(2026, 10, 28, 15, 4, 5);

describe('formatClock', () => {
  it('formats 24-hour time without seconds', () => {
    expect(formatClock(sample, { locale: 'en-GB' })).toBe('15:04');
  });

  it('adds seconds when asked', () => {
    expect(formatClock(sample, { locale: 'en-GB', seconds: true })).toBe('15:04:05');
  });

  it('respects 12-hour locales', () => {
    expect(formatClock(sample, { locale: 'en-US' })).toMatch(/^0?3:04\s?PM$/);
  });
});

describe('formatDate', () => {
  it('includes weekday, month and day', () => {
    expect(formatDate(sample, 'en-US')).toBe('Saturday, November 28');
  });
});

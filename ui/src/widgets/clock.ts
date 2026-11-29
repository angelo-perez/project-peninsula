import type { Widget } from './types';

export interface ClockFormatOptions {
  seconds?: boolean;
  locale?: string;
}

/** Formats the time in the user's locale (12h or 24h as they prefer). Pure, so it is easy to test. */
export function formatClock(date: Date, { seconds = false, locale }: ClockFormatOptions = {}): string {
  return new Intl.DateTimeFormat(locale, {
    hour: '2-digit',
    minute: '2-digit',
    ...(seconds ? { second: '2-digit' } : {}),
  }).format(date);
}

export function formatDate(date: Date, locale?: string): string {
  return new Intl.DateTimeFormat(locale, { weekday: 'long', month: 'long', day: 'numeric' }).format(date);
}

/**
 * The time split for the compact pill: "5:35" large and "PM" small and muted. 24-hour locales have no
 * period. No leading zero on the hour.
 */
export function formatClockParts(date: Date, locale?: string): { time: string; period?: string } {
  const parts = new Intl.DateTimeFormat(locale, { hour: 'numeric', minute: '2-digit' }).formatToParts(date);
  const period = parts.find((part) => part.type === 'dayPeriod')?.value;
  const time = parts
    .filter((part) => part.type !== 'dayPeriod')
    .map((part) => part.value)
    .join('')
    .trim();
  return period ? { time, period } : { time };
}

/** "Sat 28": short weekday and day of the month, for the compact pill. */
export function formatShortDate(date: Date, locale?: string): string {
  const weekday = new Intl.DateTimeFormat(locale, { weekday: 'short' }).format(date);
  const day = new Intl.DateTimeFormat(locale, { day: 'numeric' }).format(date);
  return `${weekday} ${day}`;
}

/** Calls `tick` now and then at every boundary of `periodMs`, aligned to the wall clock. */
function everyAligned(periodMs: number, tick: () => void): () => void {
  let timer: ReturnType<typeof setTimeout>;
  const schedule = () => {
    tick();
    timer = setTimeout(schedule, periodMs - (Date.now() % periodMs) + 5);
  };
  schedule();
  return () => clearTimeout(timer);
}

export const clockWidget: Widget = {
  id: 'clock',
  expandedOrder: 100, // a quiet footer under the other widgets

  renderCompact(root) {
    // "Sat 28 | 5:35 PM": muted date, hairline divider, then the time with a small period.
    const view = document.createElement('div');
    view.className = 'cc';
    const date = document.createElement('span');
    date.className = 'cc-date';
    const divider = document.createElement('span');
    divider.className = 'cc-divider';
    const time = document.createElement('span');
    time.className = 'cc-time';
    const period = document.createElement('span');
    period.className = 'cc-period';
    view.append(date, divider, time, period);
    root.replaceChildren(view);

    return everyAligned(60_000, () => {
      const now = new Date();
      const parts = formatClockParts(now);
      date.textContent = formatShortDate(now);
      time.textContent = parts.time;
      period.textContent = parts.period ?? '';
      period.hidden = parts.period === undefined;
    });
  },

  renderExpanded(root) {
    // One centred line: "5:20:13 PM · Sunday, November 29".
    const line = document.createElement('div');
    line.className = 'clock-line';
    const time = document.createElement('span');
    time.className = 'clock-time';
    const separator = document.createElement('span');
    separator.className = 'clock-separator';
    separator.textContent = '·';
    const date = document.createElement('span');
    date.className = 'clock-date';
    line.append(time, separator, date);
    root.replaceChildren(line);
    return everyAligned(1_000, () => {
      const now = new Date();
      time.textContent = formatClock(now, { seconds: true });
      date.textContent = formatDate(now);
    });
  },
};

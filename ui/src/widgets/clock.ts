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

  renderCompact(root) {
    const time = document.createElement('span');
    time.className = 'clock-compact';
    root.replaceChildren(time);
    return everyAligned(60_000, () => {
      time.textContent = formatClock(new Date());
    });
  },

  renderExpanded(root) {
    const time = document.createElement('div');
    time.className = 'clock-time';
    const date = document.createElement('div');
    date.className = 'clock-date';
    root.replaceChildren(time, date);
    return everyAligned(1_000, () => {
      const now = new Date();
      time.textContent = formatClock(now, { seconds: true });
      date.textContent = formatDate(now);
    });
  },
};

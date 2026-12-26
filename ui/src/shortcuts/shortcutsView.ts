/**
 * Pure helpers for the Shortcuts page, so what it shows is testable without a DOM. The host owns the rules about which
 * combinations are allowed (HotkeyPolicy.cs) and sends the reason with each row; nothing here decides that.
 */

/** `unbound`: no combination. `active`: working. `refused`: the safety rules say no. `inuse`: another app owns it. */
export type ShortcutStatus = 'unbound' | 'active' | 'refused' | 'inuse';

/** One row of the page, as `shortcuts.getState` sends it (the host leaves null properties out). */
export interface ShortcutItem {
  id: string;
  name: string;
  binding?: string | null;
  defaultBinding?: string | null;
  status: ShortcutStatus;
  message?: string | null;
}

export interface ShortcutsState {
  /** False when the host cannot listen for keys; the page then explains how to edit settings.json instead. */
  canRecord: boolean;
  items: ShortcutItem[];
}

/** How long the host waits for a combination while recording (WindowsShortcutRecorder.Timeout), for the countdown. */
export const RECORD_SECONDS = 8;

/** The key caps to draw for a combination such as `Win+Alt+K`; none when nothing is set. */
export function keycaps(binding: string | null | undefined): string[] {
  return binding ? binding.split('+').filter((part) => part.length > 0) : [];
}

export interface RowView {
  keys: string[];
  /** A short label for a combination that is set but not working, else null. */
  problem: string | null;
  /** The sentence explaining the problem (from the host), else null. */
  detail: string | null;
  canClear: boolean;
  canReset: boolean;
}

export function describeRow(item: ShortcutItem): RowView {
  const problem = item.status === 'refused' ? 'Not allowed' : item.status === 'inuse' ? 'In use by another app' : null;
  return {
    keys: keycaps(item.binding),
    problem,
    detail: problem ? (item.message ?? problem) : null,
    canClear: Boolean(item.binding),
    canReset: (item.binding ?? null) !== (item.defaultBinding ?? null),
  };
}

/** The first row whose combination does not work, so the header can say why. */
export function firstProblem(items: readonly ShortcutItem[]): ShortcutItem | undefined {
  return items.find((item) => item.status === 'refused' || item.status === 'inuse');
}

/** The seconds left to show while recording, never below 1 (the host ends the recording itself at 0). */
export function secondsLeft(startedAt: number, now: number, total = RECORD_SECONDS): number {
  return Math.max(1, Math.ceil(total - (now - startedAt) / 1000));
}

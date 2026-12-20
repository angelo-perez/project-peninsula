import type { ShortcutItem, ShortcutsState } from './shortcutsView';

/**
 * The browser mock's stand-in for the host's shortcuts (ShortcutManager.cs, HotkeyPolicy.cs), so the Shortcuts page can
 * be designed with `npm run dev`. `checkBinding` copies the host's safety rules; a test runs the same cases as
 * HotkeyPolicyTests.cs so the two cannot drift apart unnoticed. The real rules live in C#.
 */

export interface Parsed {
  win: boolean;
  ctrl: boolean;
  alt: boolean;
  shift: boolean;
  key: string;
}

/** Reads text like `win+alt+k` the way HotkeyBinding.TryParse does; null when it is not a shortcut. */
export function parseBinding(text: string): Parsed | null {
  const parsed: Parsed = { win: false, ctrl: false, alt: false, shift: false, key: '' };
  let modifiers = 0;
  for (const raw of text.split('+')) {
    const part = raw.trim().toLowerCase();
    if (part === 'win' || part === 'windows' || part === 'meta' || part === 'super') parsed.win = true;
    else if (part === 'ctrl' || part === 'control') parsed.ctrl = true;
    else if (part === 'alt') parsed.alt = true;
    else if (part === 'shift') parsed.shift = true;
    else if (parsed.key === '') {
      const key = normalizeKey(part);
      if (!key) return null;
      parsed.key = key;
      continue;
    } else return null;
    modifiers++;
  }
  return parsed.key !== '' && modifiers > 0 ? parsed : null;
}

function normalizeKey(part: string): string | null {
  if (/^[a-z0-9]$/.test(part)) return part.toUpperCase();
  if (part === 'space') return 'Space';
  const f = /^f(\d{1,2})$/.exec(part);
  return f && Number(f[1]) >= 1 && Number(f[1]) <= 24 ? `F${Number(f[1])}` : null;
}

/** The canonical text, `Win+Ctrl+Alt+Shift+Key` order. */
export function formatBinding(parsed: Parsed): string {
  return [parsed.win && 'Win', parsed.ctrl && 'Ctrl', parsed.alt && 'Alt', parsed.shift && 'Shift', parsed.key].filter(Boolean).join('+');
}

const WIN_CTRL = new Set(['C', 'D', 'F', 'F4', 'N', 'O', 'Q', 'S']);
const WIN_SHIFT = new Set(['S', 'M', 'C', 'T', 'V']);
const WIN_ALT = new Set(['G', 'R', 'B', 'D', 'M', 'K', 'T']);
const OFFICE = new Set(['W', 'T', 'Y', 'O', 'P', 'D', 'L', 'X', 'N', 'SPACE']);

const isLetter = (key: string): boolean => /^[A-Z]$/.test(key);
const isDigit = (key: string): boolean => /^[0-9]$/.test(key);

/** The reason a combination is refused, or null when it is allowed (HotkeyPolicy.Check). */
export function checkBinding(parsed: Parsed): string | null {
  const key = parsed.key.toUpperCase();
  const others = { ctrl: parsed.ctrl, alt: parsed.alt, shift: parsed.shift };
  const count = Number(others.ctrl) + Number(others.alt) + Number(others.shift);

  if (!parsed.win) {
    if (count !== 3) {
      return 'Use the Windows key in a shortcut (for example Win+Alt+letter). Shortcuts without it, like Ctrl+C or Alt+F4, belong to your apps.';
    }
    return isLetter(key)
      ? 'Ctrl+Alt+Shift with a letter types characters on keyboards that use AltGr. Use a digit or an F-key, or add the Windows key.'
      : null;
  }

  if (count === 0) return 'Windows uses its Win+key shortcuts itself. Add Alt (Win+Alt+key) or another modifier.';
  if (count === 3 && OFFICE.has(key)) return 'Windows uses this combination for the Office key.';
  if (count === 1 && others.alt && (WIN_ALT.has(key) || isDigit(key))) {
    return isDigit(key) ? "Win+Alt+number opens a taskbar app's jump list." : 'Windows and Game Bar use this combination (recording, microphone, HDR, the clock).';
  }
  if (count === 1 && others.ctrl && (WIN_CTRL.has(key) || isDigit(key) || key === 'SPACE')) {
    return 'Windows uses this Win+Ctrl combination (virtual desktops, narrator, on-screen keyboard, input language).';
  }
  if (count === 1 && others.shift && (WIN_SHIFT.has(key) || isDigit(key) || key === 'SPACE')) {
    return 'Windows uses this Win+Shift combination (screenshots, restoring windows, input language).';
  }
  if (count === 2 && others.ctrl && others.shift && key === 'B') return 'Win+Ctrl+Shift+B restarts the graphics driver.';
  return null;
}

interface Action {
  id: string;
  name: string;
  defaultBinding: string | null;
}

/** What the fake recorder "presses", in turn: a free one, a refused one, one already taken, another free one. */
const RECORDED = ['Win+Alt+J', 'Ctrl+C', 'Win+Alt+P', 'Win+Alt+H'];
const RECORD_DELAY_MS = 1200;
const STORAGE_KEY = 'peninsula.mockShortcuts';

export interface MockShortcuts {
  handlers: Record<string, (payload: unknown) => unknown>;
}

/** Handlers for the `shortcuts.*` channels. `emit` pushes `shortcuts.changed` to the page. */
export function createMockShortcuts(
  emit: (channel: string, payload?: unknown) => void,
  widgets: readonly { id: string; displayName: string }[],
  storage?: Storage,
): MockShortcuts {
  const actions: Action[] = [
    { id: 'toggleVisibility', name: 'Hide or show the island', defaultBinding: 'Win+Alt+P' },
    { id: 'toggleExpanded', name: 'Expand or collapse the island', defaultBinding: 'Win+Alt+O' },
    { id: 'nextPage', name: 'Next page', defaultBinding: null },
    { id: 'previousPage', name: 'Previous page', defaultBinding: null },
    { id: 'pomodoroToggle', name: 'Start or pause the timer', defaultBinding: null },
    ...widgets.map((widget) => ({ id: `open:${widget.id}`, name: `Open ${widget.displayName}`, defaultBinding: null })),
  ];

  // The user's choices: action id to combination, '' for "no shortcut". An action not listed has its default.
  let overrides: Record<string, string> = {};
  try {
    overrides = JSON.parse(storage?.getItem(STORAGE_KEY) ?? '{}') as Record<string, string>;
  } catch {
    overrides = {};
  }
  const save = (): void => storage?.setItem(STORAGE_KEY, JSON.stringify(overrides));

  const bindingOf = (action: Action): string | null => {
    const chosen = overrides[action.id];
    return chosen === undefined ? action.defaultBinding : chosen === '' ? null : chosen;
  };

  const state = (): ShortcutsState => ({
    canRecord: true,
    items: actions.map((action): ShortcutItem => {
      const binding = bindingOf(action);
      return { id: action.id, name: action.name, binding, defaultBinding: action.defaultBinding, status: binding ? 'active' : 'unbound', message: null };
    }),
  });

  /** Changes one action like ShortcutManager.Set: a refused change throws and leaves everything as it was. */
  const change = (id: string, binding: string | null): ShortcutsState => {
    const action = actions.find((candidate) => candidate.id === id);
    if (!action) throw new Error('There is no such shortcut.');
    if (binding !== null) {
      const parsed = parseBinding(binding);
      if (!parsed) throw new Error(`'${binding}' is not a shortcut. Use modifiers and a key, for example Win+Alt+K.`);
      const canonical = formatBinding(parsed);
      const reason = checkBinding(parsed);
      if (reason) throw new Error(reason);
      const owner = actions.find((other) => other.id !== id && bindingOf(other) === canonical);
      if (owner) throw new Error(`${canonical} is already used by "${owner.name}".`);
      binding = canonical;
    }
    if (binding === action.defaultBinding) delete overrides[id];
    else overrides[id] = binding ?? '';
    save();
    const next = state();
    emit('shortcuts.changed', next);
    return next;
  };

  let recording: { timer: ReturnType<typeof setTimeout>; finish: (binding: string | null) => void } | undefined;
  let recordedCount = 0;

  const handlers: Record<string, (payload: unknown) => unknown> = {
    'shortcuts.getState': state,
    'shortcuts.set': (payload) => {
      const { id, binding } = (payload ?? {}) as { id?: string; binding?: string | null };
      return change(String(id), binding ? binding : null);
    },
    'shortcuts.reset': (payload) => {
      const id = String((payload as { id?: string } | undefined)?.id);
      const action = actions.find((candidate) => candidate.id === id);
      if (!action) throw new Error(`There is no shortcut '${id}'.`);
      return change(id, action.defaultBinding);
    },
    'shortcuts.record': () =>
      new Promise((resolve) => {
        recording?.finish(null);
        const finish = (binding: string | null): void => {
          clearTimeout(timer);
          recording = undefined;
          resolve(binding === null ? {} : { binding });
        };
        const timer = setTimeout(() => finish(RECORDED[recordedCount++ % RECORDED.length] ?? null), RECORD_DELAY_MS);
        recording = { timer, finish };
      }),
    'shortcuts.cancelRecord': () => {
      recording?.finish(null);
      return null;
    },
  };
  return { handlers };
}

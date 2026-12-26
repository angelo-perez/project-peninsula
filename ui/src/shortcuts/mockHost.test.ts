import { describe, expect, it, vi } from 'vitest';
import { checkBinding, createMockShortcuts, formatBinding, parseBinding } from './mockHost';
import type { ShortcutsState } from './shortcutsView';

const reasonFor = (text: string): string | null => {
  const parsed = parseBinding(text);
  expect(parsed, `'${text}' should parse`).not.toBeNull();
  return checkBinding(parsed!);
};

// The same cases as HotkeyPolicyTests.cs: the mock's rules must agree with the host's.
describe('checkBinding (mirrors HotkeyPolicy.cs)', () => {
  it.each([
    'Win+Alt+P',
    'Win+Alt+O',
    'Win+Alt+J',
    'Win+Alt+Space',
    'Win+Alt+F9',
    'Win+Ctrl+J',
    'Win+Shift+J',
    'Win+Ctrl+Shift+J',
    'Win+Ctrl+Alt+J',
    'Ctrl+Alt+Shift+5',
    'Ctrl+Alt+Shift+F8',
  ])('allows %s', (text) => {
    expect(reasonFor(text)).toBeNull();
  });

  it.each([
    'Ctrl+C',
    'Ctrl+V',
    'Alt+F4',
    'Ctrl+F5',
    'Ctrl+Shift+T',
    'Ctrl+Alt+K',
    'Alt+Space',
    'Shift+F10',
    'Ctrl+Alt+Shift+K',
    'Ctrl+Alt+Shift+Z',
    'Win+L',
    'Win+D',
    'Win+E',
    'Win+V',
    'Win+1',
    'Win+Space',
    'Win+F1',
    'Win+P',
    'Win+Alt+G',
    'Win+Alt+R',
    'Win+Alt+B',
    'Win+Alt+D',
    'Win+Alt+M',
    'Win+Alt+K',
    'Win+Alt+T',
    'Win+Alt+1',
    'Win+Alt+0',
    'Win+Ctrl+D',
    'Win+Ctrl+F4',
    'Win+Ctrl+S',
    'Win+Ctrl+Space',
    'Win+Shift+S',
    'Win+Shift+M',
    'Win+Shift+3',
    'Win+Ctrl+Shift+B',
    'Win+Ctrl+Alt+Shift+W',
    'Win+Ctrl+Alt+Shift+Space',
  ])('refuses %s with a reason', (text) => {
    expect(reasonFor(text)).toMatch(/\S/);
  });
});

describe('parseBinding / formatBinding', () => {
  it('reads any order and spelling and writes the canonical form', () => {
    expect(formatBinding(parseBinding('alt+windows+j')!)).toBe('Win+Alt+J');
    expect(formatBinding(parseBinding('SHIFT + control + f5')!)).toBe('Ctrl+Shift+F5');
  });

  it('rejects text that is not a shortcut', () => {
    for (const text of ['banana', 'Win', 'J', 'Win+Alt', 'Win+Alt+J+K', 'Win+F25', 'Win+Alt+Enter']) {
      expect(parseBinding(text), text).toBeNull();
    }
  });
});

describe('the mock shortcuts host', () => {
  const widgets = [{ id: 'clock', displayName: 'Clock' }];
  const create = () => {
    const emit = vi.fn();
    return { emit, handlers: createMockShortcuts(emit, widgets).handlers };
  };
  const state = (value: unknown) => value as ShortcutsState;
  const row = (value: unknown, id: string) => state(value).items.find((item) => item.id === id)!;

  it('starts with only hide/show and expand bound, and an open action per widget', () => {
    const { handlers } = create();
    const current = state(handlers['shortcuts.getState']!(undefined));

    expect(current.items.filter((item) => item.binding).map((item) => item.id)).toEqual(['toggleVisibility', 'toggleExpanded']);
    expect(current.items.some((item) => item.id === 'open:clock')).toBe(true);
  });

  it('binds, announces, and goes back to the default on reset', () => {
    const { handlers, emit } = create();

    const changed = handlers['shortcuts.set']!({ id: 'nextPage', binding: 'alt+win+j' });
    expect(row(changed, 'nextPage')).toMatchObject({ binding: 'Win+Alt+J', status: 'active' });
    expect(emit).toHaveBeenCalledWith('shortcuts.changed', expect.anything());

    const cleared = handlers['shortcuts.set']!({ id: 'toggleExpanded', binding: null });
    expect(row(cleared, 'toggleExpanded')).toMatchObject({ binding: null, status: 'unbound' });

    const back = handlers['shortcuts.reset']!({ id: 'toggleExpanded' });
    expect(row(back, 'toggleExpanded')).toMatchObject({ binding: 'Win+Alt+O', status: 'active' });
  });

  it('throws the reason for a refused, duplicate or unknown request and changes nothing', () => {
    const { handlers } = create();

    expect(() => handlers['shortcuts.set']!({ id: 'nextPage', binding: 'Ctrl+C' })).toThrow(/Windows key/);
    expect(() => handlers['shortcuts.set']!({ id: 'nextPage', binding: 'Win+Alt+P' })).toThrow(/Hide or show/);
    expect(() => handlers['shortcuts.set']!({ id: 'nextPage', binding: 'banana' })).toThrow(/not a shortcut/);
    expect(() => handlers['shortcuts.set']!({ id: 'ghost', binding: 'Win+Alt+J' })).toThrow();
    expect(row(handlers['shortcuts.getState']!(undefined), 'nextPage').binding).toBeNull();
  });

  it('records the next combination after a moment, and a cancel gives none', async () => {
    vi.useFakeTimers();
    try {
      const { handlers } = create();

      const first = handlers['shortcuts.record']!(undefined) as Promise<{ binding?: string }>;
      await vi.advanceTimersByTimeAsync(1500);
      expect(await first).toEqual({ binding: 'Win+Alt+J' });

      const second = handlers['shortcuts.record']!(undefined) as Promise<{ binding?: string }>;
      handlers['shortcuts.cancelRecord']!(undefined);
      expect(await second).toEqual({});
    } finally {
      vi.useRealTimers();
    }
  });
});

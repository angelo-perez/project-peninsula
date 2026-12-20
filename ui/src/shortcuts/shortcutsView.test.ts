import { describe, expect, it } from 'vitest';
import { describeRow, firstProblem, keycaps, RECORD_SECONDS, secondsLeft, type ShortcutItem } from './shortcutsView';

const item = (patch: Partial<ShortcutItem> = {}): ShortcutItem => ({
  id: 'toggleExpanded',
  name: 'Expand or collapse the island',
  binding: 'Win+Alt+O',
  defaultBinding: 'Win+Alt+O',
  status: 'active',
  ...patch,
});

describe('keycaps', () => {
  it('splits a combination into key caps', () => {
    expect(keycaps('Win+Alt+O')).toEqual(['Win', 'Alt', 'O']);
    expect(keycaps('Ctrl+Alt+Shift+F5')).toEqual(['Ctrl', 'Alt', 'Shift', 'F5']);
  });

  it('has none for an action without a shortcut', () => {
    expect(keycaps(null)).toEqual([]);
    expect(keycaps(undefined)).toEqual([]);
    expect(keycaps('')).toEqual([]);
  });
});

describe('describeRow', () => {
  it('shows a working shortcut without a problem', () => {
    expect(describeRow(item())).toEqual({
      keys: ['Win', 'Alt', 'O'],
      problem: null,
      detail: null,
      canClear: true,
      canReset: false,
    });
  });

  it('offers Reset once the shortcut differs from the default, and Clear only when there is one', () => {
    expect(describeRow(item({ binding: 'Win+Alt+J' })).canReset).toBe(true);
    expect(describeRow(item({ binding: null, status: 'unbound' }))).toMatchObject({ canClear: false, canReset: true });
    expect(describeRow(item({ id: 'nextPage', binding: null, defaultBinding: null, status: 'unbound' }))).toMatchObject({
      canClear: false,
      canReset: false,
    });
  });

  it('labels refused and busy shortcuts and keeps the host reason', () => {
    expect(describeRow(item({ status: 'refused', message: 'Windows uses it.' }))).toMatchObject({
      problem: 'Not allowed',
      detail: 'Windows uses it.',
    });
    expect(describeRow(item({ status: 'inuse', message: 'Another app uses it.' }))).toMatchObject({
      problem: 'In use by another app',
      detail: 'Another app uses it.',
    });
    expect(describeRow(item({ status: 'inuse' })).detail).toBe('In use by another app');
  });
});

describe('firstProblem', () => {
  it('finds the first row that does not work', () => {
    const items = [item(), item({ id: 'a', status: 'inuse' }), item({ id: 'b', status: 'refused' })];
    expect(firstProblem(items)?.id).toBe('a');
    expect(firstProblem([item()])).toBeUndefined();
  });
});

describe('secondsLeft', () => {
  it('counts down from the recording time and never shows less than 1', () => {
    expect(secondsLeft(0, 0)).toBe(RECORD_SECONDS);
    expect(secondsLeft(0, 1500)).toBe(RECORD_SECONDS - 1);
    expect(secondsLeft(0, 7900)).toBe(1);
    expect(secondsLeft(0, 20_000)).toBe(1);
  });
});

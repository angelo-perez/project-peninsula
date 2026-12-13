import { describe, expect, it } from 'vitest';
import { move, rows, sameWidgets, toggle, type WidgetInfo } from './widgetList';

const catalog: WidgetInfo[] = [
  { id: 'nowplaying', displayName: 'Now Playing' },
  { id: 'pomodoro', displayName: 'Pomodoro' },
  { id: 'clock', displayName: 'Clock', locked: true },
];

describe('rows', () => {
  it('lists the enabled widgets in the user order, then the turned-off ones', () => {
    const list = rows(catalog, ['clock', 'nowplaying']);
    expect(list.map((row) => [row.id, row.enabled])).toEqual([
      ['clock', true],
      ['nowplaying', true],
      ['pomodoro', false],
    ]);
  });

  it('says which way an enabled widget can move', () => {
    const list = rows(catalog, ['nowplaying', 'pomodoro', 'clock']);
    expect(list.map((row) => [row.canMoveUp, row.canMoveDown])).toEqual([
      [false, true],
      [true, true],
      [true, false],
    ]);
  });

  it('marks the clock as locked and never lets a turned-off widget move', () => {
    const list = rows(catalog, ['clock']);
    expect(list.find((row) => row.id === 'clock')?.locked).toBe(true);
    const off = list.find((row) => row.id === 'pomodoro');
    expect([off?.locked, off?.canMoveUp, off?.canMoveDown]).toEqual([false, false, false]);
  });

  it('ignores ids it does not know and repeated ids', () => {
    expect(rows(catalog, ['ghost', 'clock', 'clock']).map((row) => row.id)).toEqual(['clock', 'nowplaying', 'pomodoro']);
  });
});

describe('toggle', () => {
  it('turns a widget off', () => {
    expect(toggle(catalog, ['nowplaying', 'pomodoro', 'clock'], 'pomodoro')).toEqual(['nowplaying', 'clock']);
  });

  it('turns a widget on at the end of the order', () => {
    expect(toggle(catalog, ['nowplaying', 'clock'], 'pomodoro')).toEqual(['nowplaying', 'clock', 'pomodoro']);
  });

  it('keeps a locked widget on', () => {
    expect(toggle(catalog, ['nowplaying', 'clock'], 'clock')).toEqual(['nowplaying', 'clock']);
  });

  it('ignores an unknown id', () => {
    expect(toggle(catalog, ['clock'], 'ghost')).toEqual(['clock']);
  });

  it('does not change its input', () => {
    const input = ['nowplaying', 'clock'];
    toggle(catalog, input, 'nowplaying');
    expect(input).toEqual(['nowplaying', 'clock']);
  });
});

describe('move', () => {
  it('swaps a widget with its neighbour', () => {
    expect(move(['a', 'b', 'c'], 'b', -1)).toEqual(['b', 'a', 'c']);
    expect(move(['a', 'b', 'c'], 'b', 1)).toEqual(['a', 'c', 'b']);
  });

  it('does nothing at either end or for a widget that is not in the list', () => {
    expect(move(['a', 'b'], 'a', -1)).toEqual(['a', 'b']);
    expect(move(['a', 'b'], 'b', 1)).toEqual(['a', 'b']);
    expect(move(['a', 'b'], 'z', 1)).toEqual(['a', 'b']);
  });
});

describe('sameWidgets', () => {
  it('compares the widgets and their order', () => {
    expect(sameWidgets(['a', 'b'], ['a', 'b'])).toBe(true);
    expect(sameWidgets(['a', 'b'], ['b', 'a'])).toBe(false);
    expect(sameWidgets(['a'], ['a', 'b'])).toBe(false);
  });
});

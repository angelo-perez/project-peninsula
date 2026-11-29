import { describe, expect, it } from 'vitest';
import { inExpandedOrder, pickCompact, resolveWidgets } from './registry';
import type { Widget } from './types';

const noop = () => () => {};
const widget = (id: string, expandedOrder?: number): Widget => ({
  id,
  ...(expandedOrder === undefined ? {} : { expandedOrder }),
  renderCompact: noop,
  renderExpanded: noop,
});
const claimant = (id: string, priority: number): Widget => ({
  ...widget(id),
  compact: { priority, size: { width: 300, height: 48 }, observe: noop },
});

describe('pickCompact', () => {
  it('falls back to the first widget when nothing is active', () => {
    const widgets = [widget('clock'), claimant('player', 10)];
    expect(pickCompact(widgets, new Set())?.id).toBe('clock');
  });

  it('prefers an active widget over the first one', () => {
    const widgets = [widget('clock'), claimant('player', 10)];
    expect(pickCompact(widgets, new Set(['player']))?.id).toBe('player');
  });

  it('takes the highest priority when several are active', () => {
    const widgets = [widget('clock'), claimant('low', 1), claimant('high', 5)];
    expect(pickCompact(widgets, new Set(['low', 'high']))?.id).toBe('high');
  });

  it('ignores an id that is active but has no compact spec', () => {
    expect(pickCompact([widget('clock')], new Set(['clock']))?.id).toBe('clock');
  });

  it('is undefined with no widgets', () => {
    expect(pickCompact([], new Set())).toBeUndefined();
  });
});

describe('inExpandedOrder', () => {
  it('sorts by expandedOrder, lowest first', () => {
    const ordered = inExpandedOrder([widget('clock', 100), widget('player', 0)]);
    expect(ordered.map((w) => w.id)).toEqual(['player', 'clock']);
  });

  it('keeps the given order for widgets without one, ahead of those with one', () => {
    const ordered = inExpandedOrder([widget('a'), widget('footer', 100), widget('b')]);
    expect(ordered.map((w) => w.id)).toEqual(['a', 'b', 'footer']);
  });

  it('does not change the input', () => {
    const input = [widget('clock', 100), widget('player', 0)];
    inExpandedOrder(input);
    expect(input.map((w) => w.id)).toEqual(['clock', 'player']);
  });
});

describe('the real widgets', () => {
  it('stack the player above the clock while the clock still leads the pill', () => {
    const widgets = resolveWidgets(['clock', 'nowplaying']);
    expect(widgets[0]?.id).toBe('clock');
    expect(inExpandedOrder(widgets).map((w) => w.id)).toEqual(['nowplaying', 'clock']);
  });
});

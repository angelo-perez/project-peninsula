import { describe, expect, it } from 'vitest';
import { inExpandedOrder, resolveWidgets } from './registry';
import type { Widget } from './types';

const noop = () => () => {};
const widget = (id: string, expandedOrder?: number): Widget => ({
  id,
  ...(expandedOrder === undefined ? {} : { expandedOrder }),
  renderCompact: noop,
  renderExpanded: noop,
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

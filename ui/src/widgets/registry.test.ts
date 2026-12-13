import { describe, expect, it } from 'vitest';
import { inExpandedOrder, pickCompactLayout, pinnable, resolveWidgets, type ActiveCompact } from './registry';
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
  compact: { label: id, priority, size: { width: 300, height: 48 }, observe: noop },
});
/** A claimant that can also draw a small pill beside another widget's. */
const withSatellite = (id: string, priority: number): Widget => ({
  ...widget(id),
  renderSatellite: noop,
  compact: { label: id, priority, size: { width: 160, height: 38 }, satellite: { size: { width: 80, height: 38 } }, observe: noop },
});

const active = (...ids: string[]): ActiveCompact => new Map(ids.map((id) => [id, { urgent: false }]));
const pinned = (...ids: string[]): ReadonlySet<string> => new Set(ids);
const ids = (layout: { main?: Widget | undefined; satellite?: Widget | undefined }) => [layout.main?.id, layout.satellite?.id];

describe('pickCompactLayout', () => {
  it('falls back to the first widget when nothing is active', () => {
    const widgets = [widget('clock'), claimant('player', 10)];
    expect(ids(pickCompactLayout(widgets, active(), pinned('player')))).toEqual(['clock', undefined]);
  });

  it('prefers an active, pinned widget over the first one', () => {
    const widgets = [widget('clock'), claimant('player', 10)];
    expect(ids(pickCompactLayout(widgets, active('player'), pinned('player')))).toEqual(['player', undefined]);
  });

  it('ignores an active widget that is not pinned', () => {
    const widgets = [widget('clock'), claimant('player', 10)];
    expect(ids(pickCompactLayout(widgets, active('player'), pinned()))).toEqual(['clock', undefined]);
  });

  it('takes the highest priority when several are active', () => {
    const widgets = [widget('clock'), claimant('low', 1), claimant('high', 5)];
    expect(pickCompactLayout(widgets, active('low', 'high'), pinned('low', 'high')).main?.id).toBe('high');
  });

  it('ignores an id that is active but has no compact spec', () => {
    expect(pickCompactLayout([widget('clock')], active('clock'), pinned('clock')).main?.id).toBe('clock');
  });

  it('is empty with no widgets', () => {
    expect(ids(pickCompactLayout([], active(), pinned()))).toEqual([undefined, undefined]);
  });

  describe('with a satellite', () => {
    const widgets = [widget('clock'), claimant('music', 10), withSatellite('timer', 5)];

    it('lets the music own the pill and the timer sit beside it when both are showing', () => {
      expect(ids(pickCompactLayout(widgets, active('music', 'timer'), pinned('music', 'timer')))).toEqual(['music', 'timer']);
    });

    it('gives the timer the whole pill when it is alone', () => {
      expect(ids(pickCompactLayout(widgets, active('timer'), pinned('music', 'timer')))).toEqual(['timer', undefined]);
    });

    it('shows only the music when the timer is not pinned, and only the timer when the music is not', () => {
      expect(ids(pickCompactLayout(widgets, active('music', 'timer'), pinned('music')))).toEqual(['music', undefined]);
      expect(ids(pickCompactLayout(widgets, active('music', 'timer'), pinned('timer')))).toEqual(['timer', undefined]);
    });

    it('shows the clock when both are active but neither is pinned', () => {
      expect(ids(pickCompactLayout(widgets, active('music', 'timer'), pinned()))).toEqual(['clock', undefined]);
    });

    it('does not offer a satellite to a widget that cannot draw one', () => {
      const twoPlayers = [widget('clock'), claimant('a', 10), claimant('b', 5)];
      expect(ids(pickCompactLayout(twoPlayers, active('a', 'b'), pinned('a', 'b')))).toEqual(['a', undefined]);
    });

    it('lets an urgent alert take the pill from the music, even when it is not pinned', () => {
      const urgent: ActiveCompact = new Map([
        ['music', { urgent: false }],
        ['timer', { urgent: true }],
      ]);
      expect(ids(pickCompactLayout(widgets, urgent, pinned('music')))).toEqual(['timer', undefined]);
    });

    it('goes back to the split once the alert is over', () => {
      expect(ids(pickCompactLayout(widgets, active('music', 'timer'), pinned('music', 'timer')))).toEqual(['music', 'timer']);
    });
  });
});

describe('pinnable', () => {
  it('lists only the widgets that can claim the compact pill', () => {
    expect(pinnable([widget('clock'), claimant('music', 10)]).map((w) => w.id)).toEqual(['music']);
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
  it('stack the player above the timer above the clock while the clock still leads the pill', () => {
    const widgets = resolveWidgets(['clock', 'nowplaying', 'pomodoro']);
    expect(widgets[0]?.id).toBe('clock');
    expect(inExpandedOrder(widgets).map((w) => w.id)).toEqual(['nowplaying', 'pomodoro', 'clock']);
  });

  it('put music beside the timer when both are showing', () => {
    const widgets = resolveWidgets(['clock', 'nowplaying', 'pomodoro']);
    const both: ActiveCompact = new Map([
      ['nowplaying', { urgent: false }],
      ['pomodoro', { urgent: false }],
    ]);
    const layout = pickCompactLayout(widgets, both, new Set(['nowplaying', 'pomodoro']));
    expect([layout.main?.id, layout.satellite?.id]).toEqual(['nowplaying', 'pomodoro']);
  });
});

import { describe, expect, it } from 'vitest';
import { pickCompactLayout, pinnable, resolveWidgets, type ActiveCompact } from './registry';
import type { Widget } from './types';

const noop = () => () => {};
const widget = (id: string, fallback = false): Widget => ({
  id,
  ...(fallback ? { fallback } : {}),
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

  it('falls back to the widget marked as the fallback, wherever it sits in the order', () => {
    const widgets = [claimant('player', 10), widget('clock', true)];
    expect(ids(pickCompactLayout(widgets, active(), pinned('player')))).toEqual(['clock', undefined]);
    expect(ids(pickCompactLayout(widgets, active('player'), pinned('player')))).toEqual(['player', undefined]);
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

describe('resolveWidgets', () => {
  it('keeps the user order (it is the order of the expanded island) and drops unknown ids', () => {
    expect(resolveWidgets(['pomodoro', 'ghost', 'clock', 'nowplaying']).map((w) => w.id)).toEqual(['pomodoro', 'clock', 'nowplaying']);
  });
});

describe('the clipboard widget', () => {
  it('is known to the registry but never claims the compact pill', () => {
    const [clipboard] = resolveWidgets(['clipboard']);
    expect(clipboard?.id).toBe('clipboard');
    expect(clipboard?.compact).toBeUndefined();
    expect(pinnable(resolveWidgets(['clipboard', 'clock'])).map((w) => w.id)).toEqual([]);
  });

  it('leaves the clock on the compact pill when the clipboard is first in the order', () => {
    const widgets = resolveWidgets(['clipboard', 'clock']);
    expect(pickCompactLayout(widgets, active(), pinned()).main?.id).toBe('clock');
  });
});

describe('the real widgets', () => {
  it('show the clock when nothing is playing, wherever the user put it', () => {
    for (const order of [['nowplaying', 'pomodoro', 'clock'], ['clock', 'nowplaying', 'pomodoro'], ['pomodoro', 'clock']]) {
      expect(pickCompactLayout(resolveWidgets(order), active(), pinned('nowplaying', 'pomodoro')).main?.id).toBe('clock');
    }
  });

  it('put music beside the timer when both are showing', () => {
    const widgets = resolveWidgets(['nowplaying', 'pomodoro', 'clock']);
    const both: ActiveCompact = new Map([
      ['nowplaying', { urgent: false }],
      ['pomodoro', { urgent: false }],
    ]);
    const layout = pickCompactLayout(widgets, both, new Set(['nowplaying', 'pomodoro']));
    expect([layout.main?.id, layout.satellite?.id]).toEqual(['nowplaying', 'pomodoro']);
  });
});

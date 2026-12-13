import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from './bridge';
import { CompactPins } from './compactPins';

function fakeBridge(initial: Record<string, unknown>) {
  let stored = { ...initial };
  const updates: Record<string, unknown>[] = [];
  const bridge: Bridge = {
    request: <T>(channel: string, payload?: unknown) => {
      if (channel === 'settings.get') return Promise.resolve({ ...stored } as T);
      if (channel === 'settings.update') {
        stored = { ...(payload as Record<string, unknown>) };
        updates.push(stored);
        return Promise.resolve(stored as T);
      }
      return Promise.reject(new Error(`unexpected ${channel}`));
    },
    on: () => () => {},
  };
  return { bridge, updates };
}

describe('CompactPins', () => {
  it('starts from the saved ids', () => {
    const pins = new CompactPins(fakeBridge({}).bridge, ['nowplaying']);
    expect(pins.has('nowplaying')).toBe(true);
    expect(pins.has('pomodoro')).toBe(false);
  });

  it('flips a pin at once and tells listeners', () => {
    const pins = new CompactPins(fakeBridge({}).bridge, ['nowplaying']);
    const listener = vi.fn();
    pins.subscribe(listener);

    pins.toggle('pomodoro');
    expect(pins.has('pomodoro')).toBe(true);
    pins.toggle('nowplaying');
    expect(pins.has('nowplaying')).toBe(false);
    expect(listener).toHaveBeenCalledTimes(2);
  });

  it('saves by changing only compactWidgets in the settings it just read', async () => {
    const { bridge, updates } = fakeBridge({ enabledWidgets: ['clock'], hideOnFullscreen: false, pomodoro: { workMinutes: 40 } });
    const pins = new CompactPins(bridge, ['nowplaying']);

    pins.toggle('pomodoro');
    await vi.waitFor(() => expect(updates).toHaveLength(1));

    expect(updates[0]).toEqual({
      enabledWidgets: ['clock'],
      hideOnFullscreen: false,
      pomodoro: { workMinutes: 40 },
      compactWidgets: ['nowplaying', 'pomodoro'],
    });
  });

  it('keeps quick toggles in order, so the last one wins', async () => {
    const { bridge, updates } = fakeBridge({});
    const pins = new CompactPins(bridge, []);

    pins.toggle('a');
    pins.toggle('b');
    pins.toggle('a');
    await vi.waitFor(() => expect(updates).toHaveLength(3));

    expect(updates.at(-1)?.compactWidgets).toEqual(['b']);
  });

  it('survives a failed save', async () => {
    const quiet = vi.spyOn(console, 'error').mockImplementation(() => {});
    const bridge: Bridge = { request: () => Promise.reject(new Error('offline')), on: () => () => {} };
    const pins = new CompactPins(bridge, []);

    pins.toggle('a');
    await vi.waitFor(() => expect(quiet).toHaveBeenCalled());

    expect(pins.has('a')).toBe(true);
    quiet.mockRestore();
  });
});

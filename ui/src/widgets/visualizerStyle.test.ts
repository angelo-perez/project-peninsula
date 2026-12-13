import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import { clampSensitivity, getVisualizerStyleStore, VisualizerStyleStore } from './visualizerStyle';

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

describe('VisualizerStyleStore', () => {
  it('starts on framed bars until the saved choice arrives', () => {
    const store = new VisualizerStyleStore(fakeBridge({ visualizerStyle: 'dots' }).bridge);
    expect(store.style).toBe('framed');
  });

  it('loads the saved style and tells subscribers', async () => {
    const store = new VisualizerStyleStore(fakeBridge({ visualizerStyle: 'blob' }).bridge);
    const seen: string[] = [];
    store.subscribe((style) => seen.push(style)); // listeners also get the sensitivity as a second argument

    await vi.waitFor(() => expect(store.style).toBe('blob'));
    expect(seen).toEqual(['framed', 'blob']);
  });

  it('ignores an unknown or missing saved style', async () => {
    for (const saved of [{ visualizerStyle: 'disco' }, {}]) {
      const { bridge } = fakeBridge(saved);
      const store = new VisualizerStyleStore(bridge);
      const listener = vi.fn();
      store.subscribe(listener);
      await Promise.resolve();
      await Promise.resolve();
      expect(store.style).toBe('framed');
      expect(listener).toHaveBeenCalledTimes(1);
    }
  });

  it('applies a choice at once and saves only that setting', async () => {
    const { bridge, updates } = fakeBridge({ enabledWidgets: ['clock'], compactWidgets: ['nowplaying'] });
    const store = new VisualizerStyleStore(bridge);
    const listener = vi.fn();
    store.subscribe(listener);

    store.set('sunburst');
    expect(store.style).toBe('sunburst');
    expect(listener).toHaveBeenLastCalledWith('sunburst', 1);

    await vi.waitFor(() => expect(updates).toHaveLength(1));
    expect(updates[0]).toEqual({
      enabledWidgets: ['clock'],
      compactWidgets: ['nowplaying'],
      visualizerStyle: 'sunburst',
    });
  });

  it('keeps a choice made before the saved one was read', async () => {
    const { bridge } = fakeBridge({ visualizerStyle: 'dots' });
    const store = new VisualizerStyleStore(bridge);
    store.subscribe(() => {});
    store.set('segments');

    await Promise.resolve();
    await Promise.resolve();
    await Promise.resolve();
    expect(store.style).toBe('segments');
  });

  it('limits sensitivity to the allowed range', () => {
    expect(clampSensitivity(1.26)).toBe(1.3);
    expect(clampSensitivity(9)).toBe(2);
    expect(clampSensitivity(-1)).toBe(0.5);
    expect(clampSensitivity('loud')).toBe(1);
    expect(clampSensitivity(Number.NaN)).toBe(1);
  });

  it('loads a saved sensitivity and repairs a bad one', async () => {
    const good = new VisualizerStyleStore(fakeBridge({ visualizerSensitivity: 1.5 }).bridge);
    good.subscribe(() => {});
    await vi.waitFor(() => expect(good.sensitivity).toBe(1.5));

    const bad = new VisualizerStyleStore(fakeBridge({ visualizerSensitivity: 99 }).bridge);
    bad.subscribe(() => {});
    await vi.waitFor(() => expect(bad.sensitivity).toBe(2));
  });

  it('applies a slider drag at once but saves only when asked, leaving other settings alone', async () => {
    const { bridge, updates } = fakeBridge({ visualizerStyle: 'dots' });
    const store = new VisualizerStyleStore(bridge);
    const listener = vi.fn();
    store.subscribe(listener);

    store.setSensitivity(1.2, false);
    store.setSensitivity(1.6, false);
    expect(store.sensitivity).toBe(1.6);
    expect(listener).toHaveBeenLastCalledWith('framed', 1.6);
    await Promise.resolve();
    expect(updates).toHaveLength(0);

    store.setSensitivity(1.6);
    await vi.waitFor(() => expect(updates).toHaveLength(1));
    expect(updates[0]).toEqual({ visualizerStyle: 'dots', visualizerSensitivity: 1.6 });
  });

  it('survives a failing bridge', async () => {
    const quiet = vi.spyOn(console, 'error').mockImplementation(() => {});
    const bridge: Bridge = { request: () => Promise.reject(new Error('offline')), on: () => () => {} };
    const store = new VisualizerStyleStore(bridge);
    store.subscribe(() => {});
    store.set('blob');

    await vi.waitFor(() => expect(quiet).toHaveBeenCalled());
    expect(store.style).toBe('blob');
    quiet.mockRestore();
  });

  it('is shared per bridge', () => {
    const { bridge } = fakeBridge({});
    expect(getVisualizerStyleStore(bridge)).toBe(getVisualizerStyleStore(bridge));
    expect(getVisualizerStyleStore(fakeBridge({}).bridge)).not.toBe(getVisualizerStyleStore(bridge));
  });
});

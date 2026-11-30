import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import {
  BAR_COUNT,
  BAR_ORDER,
  barScale,
  orderBands,
  sanitizeBands,
  snapToDevicePixels,
  SpectrumStore,
} from './spectrumStore';

describe('sanitizeBands', () => {
  it('passes good levels through', () => {
    expect(sanitizeBands([0, 0.5, 1, 0.25, 0.1], 5)).toEqual([0, 0.5, 1, 0.25, 0.1]);
  });

  it('clamps out-of-range levels', () => {
    expect(sanitizeBands([-1, 2, 0.5], 3)).toEqual([0, 1, 0.5]);
  });

  it('pads short input and trims long input to the bar count', () => {
    expect(sanitizeBands([0.4], 3)).toEqual([0.4, 0, 0]);
    expect(sanitizeBands([1, 1, 1, 1], 2)).toEqual([1, 1]);
  });

  it('turns junk into zeros', () => {
    expect(sanitizeBands(undefined, 2)).toEqual([0, 0]);
    expect(sanitizeBands('nope', 2)).toEqual([0, 0]);
    expect(sanitizeBands([Number.NaN, '0.5', null], 3)).toEqual([0, 0, 0]);
  });

  it('defaults to the real number of bars', () => {
    expect(sanitizeBands([])).toHaveLength(BAR_COUNT);
  });
});

describe('barScale', () => {
  it('keeps a baseline when silent and fills the bar at full level', () => {
    expect(barScale(0)).toBeGreaterThan(0);
    expect(barScale(0)).toBeLessThan(0.2);
    expect(barScale(1)).toBe(1);
  });

  it('grows with the level and survives bad input', () => {
    expect(barScale(0.8)).toBeGreaterThan(barScale(0.3));
    expect(barScale(5)).toBe(1);
    expect(barScale(Number.NaN)).toBe(barScale(0));
  });
});

describe('SpectrumStore', () => {
  /** A bridge where the test plays the host: it sees the requests and pushes events. */
  function fakeBridge(reply: unknown = { available: true }) {
    const requests: { channel: string; payload: unknown }[] = [];
    const handlers = new Map<string, Set<(payload: unknown) => void>>();
    let answer: (value: unknown) => void = () => {};
    const bridge: Bridge = {
      request: <T>(channel: string, payload?: unknown) => {
        requests.push({ channel, payload });
        return new Promise<T>((resolve, reject) => {
          if (reply === 'fail') reject(new Error('boom'));
          else {
            answer = (value) => resolve(value as T);
            queueMicrotask(() => answer(reply));
          }
        });
      },
      on: (channel, handler) => {
        const set = handlers.get(channel) ?? new Set();
        set.add(handler);
        handlers.set(channel, set);
        return () => set.delete(handler);
      },
    };
    return {
      bridge,
      requests,
      emit: (channel: string, payload?: unknown) => handlers.get(channel)?.forEach((h) => h(payload)),
    };
  }

  const active = (requests: { payload: unknown }[]) => requests.map((r) => (r.payload as { active: boolean }).active);

  it('asks the host to start with the first listener only, and to stop after the last', async () => {
    const { bridge, requests } = fakeBridge();
    const store = new SpectrumStore(bridge);

    const releaseA = store.acquire(() => {});
    const releaseB = store.acquire(() => {});
    expect(active(requests)).toEqual([true]);

    releaseA();
    expect(active(requests)).toEqual([true]);
    releaseB();
    expect(active(requests)).toEqual([true, false]);
  });

  it('becomes available once the host says so', async () => {
    const { bridge } = fakeBridge({ available: true });
    const store = new SpectrumStore(bridge);

    store.acquire(() => {});
    expect(store.snapshot.available).toBeNull();
    await vi.waitFor(() => expect(store.snapshot.available).toBe(true));
  });

  it('is unavailable when the host says no or the request fails', async () => {
    const no = new SpectrumStore(fakeBridge({ available: false }).bridge);
    no.acquire(() => {});
    await vi.waitFor(() => expect(no.snapshot.available).toBe(false));

    const quiet = vi.spyOn(console, 'error').mockImplementation(() => {});
    const failing = new SpectrumStore(fakeBridge('fail').bridge);
    failing.acquire(() => {});
    await vi.waitFor(() => expect(failing.snapshot.available).toBe(false));
    quiet.mockRestore();
  });

  it('delivers cleaned-up frames to listeners', async () => {
    const { bridge, emit } = fakeBridge();
    const store = new SpectrumStore(bridge);
    const seen: number[][] = [];
    store.acquire((s) => seen.push([...s.bands]));

    emit('media.spectrum', { bands: [0.5, 9, -2] });

    expect(seen.at(-1)).toEqual([0.5, 1, 0, 0, 0]);
  });

  it('ignores frames that arrive after the last release', () => {
    const { bridge, emit } = fakeBridge();
    const store = new SpectrumStore(bridge);
    const release = store.acquire(() => {});
    release();

    emit('media.spectrum', { bands: [1, 1, 1, 1, 1] });

    expect(store.snapshot.bands).toEqual(new Array(BAR_COUNT).fill(0));
  });

  it('follows status events, such as capture failing mid-song', async () => {
    const { bridge, emit } = fakeBridge({ available: true });
    const store = new SpectrumStore(bridge);
    store.acquire(() => {});
    await vi.waitFor(() => expect(store.snapshot.available).toBe(true));

    emit('media.spectrumStatus', { available: false });

    expect(store.snapshot.available).toBe(false);
  });

  it('starts from a clean slate when listening again', async () => {
    const { bridge, emit } = fakeBridge();
    const store = new SpectrumStore(bridge);
    const first = store.acquire(() => {});
    emit('media.spectrum', { bands: [1, 1, 1, 1, 1] });
    first();

    store.acquire(() => {});

    expect(store.snapshot.bands).toEqual(new Array(BAR_COUNT).fill(0));
    expect(store.snapshot.available).toBeNull();
  });
});

describe('orderBands', () => {
  it('puts the bass in the middle and steps the higher bands outward', () => {
    // bands are bass first: 0 = lowest, 4 = highest
    expect(orderBands([0.0, 0.1, 0.2, 0.3, 0.4])).toEqual([0.3, 0.1, 0.0, 0.2, 0.4]);
  });

  it('uses every band exactly once', () => {
    expect([...BAR_ORDER].sort()).toEqual(Array.from({ length: BAR_COUNT }, (_, i) => i));
  });

  it('treats missing bands as zero', () => {
    expect(orderBands([1])).toEqual([0, 0, 1, 0, 0]);
  });
});

describe('snapToDevicePixels', () => {
  it('leaves sizes alone at 100% scaling', () => {
    expect(snapToDevicePixels(3, 1)).toBe(3);
    expect(snapToDevicePixels(2, 1)).toBe(2);
  });

  it('lands on whole device pixels at common scalings', () => {
    for (const ratio of [1.25, 1.5, 1.75, 2, 2.5]) {
      for (const size of [2, 3]) {
        const device = snapToDevicePixels(size, ratio) * ratio;
        expect(Math.abs(device - Math.round(device))).toBeLessThan(1e-9);
      }
    }
  });

  it('stays within half a device pixel of what was asked', () => {
    expect(Math.abs(snapToDevicePixels(3, 1.25) - 3)).toBeLessThanOrEqual(0.5 / 1.25);
  });

  it('never goes below one device pixel and survives a bad ratio', () => {
    expect(snapToDevicePixels(0.1, 2)).toBe(0.5);
    expect(snapToDevicePixels(3, 0)).toBe(3);
    expect(snapToDevicePixels(3, Number.NaN)).toBe(3);
  });
});

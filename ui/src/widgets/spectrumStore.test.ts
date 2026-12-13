import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import { BAR_COUNT, sanitizeBands, SpectrumStore } from './spectrumStore';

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

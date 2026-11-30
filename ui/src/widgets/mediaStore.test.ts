import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import {
  isCompactActive,
  MediaStore,
  nextSnapshot,
  PAUSED_FALLBACK_MS,
  trackKey,
  type MediaSnapshot,
  type MediaState,
} from './mediaStore';

const playing: MediaState = {
  title: 'Midnight City',
  artist: 'M83',
  sourceApp: 'Spotify',
  isPlaying: true,
  positionSeconds: 10,
  durationSeconds: 200,
  canGoNext: true,
  canGoPrevious: true,
};
const paused: MediaState = { ...playing, isPlaying: false };
const empty: MediaSnapshot = { state: null, receivedAt: 0, pausedSince: null, accent: null };

describe('nextSnapshot', () => {
  it('has no pause time while playing or empty', () => {
    expect(nextSnapshot(empty, playing, 5).pausedSince).toBeNull();
    expect(nextSnapshot(empty, null, 5).pausedSince).toBeNull();
  });

  it('starts timing a pause when playback stops', () => {
    const before = nextSnapshot(empty, playing, 1_000);
    expect(nextSnapshot(before, paused, 5_000).pausedSince).toBe(5_000);
  });

  it('keeps the original pause time through later events while still paused', () => {
    const first = nextSnapshot(nextSnapshot(empty, playing, 0), paused, 5_000);
    expect(nextSnapshot(first, { ...paused, positionSeconds: 11 }, 9_000).pausedSince).toBe(5_000);
  });

  it('restarts the pause time after playing again', () => {
    const first = nextSnapshot(nextSnapshot(empty, playing, 0), paused, 5_000);
    const resumed = nextSnapshot(first, playing, 6_000);
    expect(nextSnapshot(resumed, paused, 8_000).pausedSince).toBe(8_000);
  });
});

describe('isCompactActive', () => {
  it('is off with nothing playing', () => {
    expect(isCompactActive(empty, 0)).toBe(false);
  });

  it('is on while playing', () => {
    expect(isCompactActive(nextSnapshot(empty, playing, 0), 10 * PAUSED_FALLBACK_MS)).toBe(true);
  });

  it('stays on for a while after pausing, then falls back to the clock', () => {
    const snap = nextSnapshot(nextSnapshot(empty, playing, 0), paused, 1_000);
    expect(isCompactActive(snap, 1_000 + PAUSED_FALLBACK_MS - 1)).toBe(true);
    expect(isCompactActive(snap, 1_000 + PAUSED_FALLBACK_MS)).toBe(false);
  });
});

describe('trackKey', () => {
  it('changes with the track but not with the position', () => {
    expect(trackKey(playing)).toBe(trackKey({ ...playing, positionSeconds: 99 }));
    expect(trackKey(playing)).not.toBe(trackKey({ ...playing, title: 'Other' }));
    expect(trackKey(null)).toBe('');
  });
});

describe('MediaStore', () => {
  let clock = 0;
  const now = () => clock;

  /** A bridge whose getState answer and events the test controls. */
  function fakeBridge(initial: MediaState | null) {
    let resolveState: (value: MediaState | undefined) => void = () => {};
    const handlers = new Set<(payload: unknown) => void>();
    const bridge: Bridge = {
      request: <T>() =>
        new Promise<T>((resolve) => {
          resolveState = (value) => resolve(value as T);
          if (initial !== undefined) queueMicrotask(() => resolveState(initial ?? undefined));
        }),
      on: (_channel, handler) => {
        handlers.add(handler);
        return () => handlers.delete(handler);
      },
    };
    return { bridge, emit: (payload: unknown) => handlers.forEach((h) => h(payload)), resolveState: (v?: MediaState) => resolveState(v) };
  }

  beforeEach(() => {
    clock = 0;
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('tells a new subscriber the current snapshot straight away, then the fetched state', async () => {
    const { bridge } = fakeBridge(playing);
    const store = new MediaStore(bridge, now);
    const seen: (MediaState | null)[] = [];

    store.subscribe((s) => seen.push(s.state));
    await vi.advanceTimersByTimeAsync(0);

    expect(seen).toEqual([null, playing]);
  });

  it('lets an event that arrived first win over a late getState response', async () => {
    const { bridge, emit, resolveState } = fakeBridge(null);
    const store = new MediaStore(bridge, now);
    store.subscribe(() => {});

    emit({ ...playing, title: 'From event' });
    resolveState({ ...playing, title: 'Stale response' });
    await vi.advanceTimersByTimeAsync(0);

    expect(store.snapshot.state?.title).toBe('From event');
  });

  it('treats an event without a payload as nothing playing', () => {
    const { bridge, emit } = fakeBridge(null);
    const store = new MediaStore(bridge, now);
    store.subscribe(() => {});

    emit(playing);
    emit(undefined);

    expect(store.snapshot.state).toBeNull();
  });

  it('wakes listeners when a pause expires', () => {
    const { bridge, emit } = fakeBridge(null);
    const store = new MediaStore(bridge, now);
    const active: boolean[] = [];
    store.subscribe((s) => active.push(isCompactActive(s, now())));

    emit(playing);
    clock = 1_000;
    emit(paused);
    clock = 1_000 + PAUSED_FALLBACK_MS + 60;
    vi.advanceTimersByTime(PAUSED_FALLBACK_MS + 60);

    expect(active.at(-1)).toBe(false);
    expect(active).toContain(true);
  });

  describe('accent colour', () => {
    const withArt = (title: string, art: string): MediaState => ({ ...playing, title, artworkDataUrl: art });

    it('arrives once the cover has been read, and is cached for the same cover', async () => {
      const { bridge, emit } = fakeBridge(null);
      const extract = vi.fn(async (art: string) => (art === 'art-a' ? 'hsl(10 80% 60%)' : null));
      const store = new MediaStore(bridge, now, extract);
      store.subscribe(() => {});

      emit(withArt('One', 'art-a'));
      expect(store.snapshot.accent).toBeNull();
      await vi.advanceTimersByTimeAsync(0);
      expect(store.snapshot.accent).toBe('hsl(10 80% 60%)');

      emit({ ...withArt('One', 'art-a'), positionSeconds: 50 }); // same cover: no second read, no flicker
      expect(store.snapshot.accent).toBe('hsl(10 80% 60%)');
      expect(extract).toHaveBeenCalledTimes(1);
    });

    it('is dropped as soon as the cover changes, and for a cover without colour', async () => {
      const { bridge, emit } = fakeBridge(null);
      const store = new MediaStore(bridge, now, async (art) => (art === 'art-a' ? 'hsl(10 80% 60%)' : null));
      store.subscribe(() => {});

      emit(withArt('One', 'art-a'));
      await vi.advanceTimersByTimeAsync(0);
      emit(withArt('Two', 'art-b'));

      expect(store.snapshot.accent).toBeNull();
      await vi.advanceTimersByTimeAsync(0);
      expect(store.snapshot.accent).toBeNull();
    });

    it('ignores a slow read for a cover that is no longer showing', async () => {
      const { bridge, emit } = fakeBridge(null);
      const resolvers: Record<string, (value: string | null) => void> = {};
      const store = new MediaStore(
        bridge,
        now,
        (art) => new Promise((resolve) => void (resolvers[art] = resolve)),
      );
      store.subscribe(() => {});

      emit(withArt('One', 'art-a'));
      emit(withArt('Two', 'art-b'));
      resolvers['art-b']!('hsl(200 70% 60%)');
      resolvers['art-a']!('hsl(10 80% 60%)'); // arrives late
      await vi.advanceTimersByTimeAsync(0);

      expect(store.snapshot.accent).toBe('hsl(200 70% 60%)');
    });

    it('is cleared when nothing is playing', async () => {
      const { bridge, emit } = fakeBridge(null);
      const store = new MediaStore(bridge, now, async () => 'hsl(10 80% 60%)');
      store.subscribe(() => {});

      emit(withArt('One', 'art-a'));
      await vi.advanceTimersByTimeAsync(0);
      emit(undefined);

      expect(store.snapshot.accent).toBeNull();
    });
  });

  it('applies local changes', () => {
    const { bridge } = fakeBridge(null);
    const store = new MediaStore(bridge, now);
    store.subscribe(() => {});

    store.setLocal(paused);

    expect(store.snapshot.state?.isPlaying).toBe(false);
  });
});

import type { Bridge } from '../bridge';
import { extractAccent } from './accent';

export type RepeatMode = 'none' | 'track' | 'list';

/** One player in the switcher. */
export interface MediaSession {
  id: string;
  appName: string;
  isPlaying: boolean;
  title?: string;
}

/** Mirrors `MediaStateDto` in src/Peninsula.Core/Media/MediaBridge.cs. */
export interface MediaState {
  title?: string;
  artist?: string;
  sourceApp?: string;
  isPlaying: boolean;
  positionSeconds: number;
  durationSeconds: number;
  artworkDataUrl?: string;
  canGoNext: boolean;
  canGoPrevious: boolean;
  /** The source lets us jump to a position. */
  canSeek?: boolean;
  /** Absent when the source has no shuffle control. */
  shuffle?: boolean;
  /** Absent when the source has no repeat control. */
  repeat?: RepeatMode;
  sessionId?: string;
  sessions?: MediaSession[];
}

/** What the views need: the state, when it arrived (to keep counting) and since when it has been paused. */
export interface MediaSnapshot {
  state: MediaState | null;
  /** `performance.now()` when `state` arrived. */
  receivedAt: number;
  /** `performance.now()` when playback stopped, or null while playing or when nothing is there. */
  pausedSince: number | null;
  /** CSS colour taken from the cover art, or null (no art, or grey art): the island stays white. */
  accent: string | null;
}

/** A paused session keeps the compact player pill for this long, then the island falls back to the clock. */
export const PAUSED_FALLBACK_MS = 120_000;

/** Should the compact island show the player (rather than the clock)? */
export function isCompactActive(snapshot: MediaSnapshot, nowMs: number): boolean {
  if (!snapshot.state) return false;
  if (snapshot.state.isPlaying) return true;
  return snapshot.pausedSince === null || nowMs - snapshot.pausedSince < PAUSED_FALLBACK_MS;
}

/** Identifies a track, so views can tell "new track" from "same track, new position". */
export function trackKey(state: MediaState | null): string {
  return state ? `${state.sourceApp ?? ''}|${state.artist ?? ''}|${state.title ?? ''}` : '';
}

/** The snapshot after the host reports `state`. Pausing is timed from when playback stopped, not the latest event. */
export function nextSnapshot(previous: MediaSnapshot, state: MediaState | null, nowMs: number): MediaSnapshot {
  let pausedSince: number | null = null;
  if (state && !state.isPlaying) {
    const wasPaused = previous.state !== null && !previous.state.isPlaying && previous.pausedSince !== null;
    pausedSince = wasPaused ? previous.pausedSince : nowMs;
  }
  return { state, receivedAt: nowMs, pausedSince, accent: previous.accent };
}

export type MediaListener = (snapshot: MediaSnapshot) => void;

/**
 * One subscription to the host's media channels, shared by every view (compact pill, expanded widget) so
 * they always agree and the host is asked once. Starts on the first subscriber.
 */
export class MediaStore {
  private snap: MediaSnapshot = { state: null, receivedAt: 0, pausedSince: null, accent: null };
  private readonly listeners = new Set<MediaListener>();
  private started = false;
  private sawEvent = false;
  private expiry: ReturnType<typeof setTimeout> | undefined;
  /** The artwork the current accent belongs to. */
  private accentSource: string | undefined;

  constructor(
    private readonly bridge: Bridge,
    private readonly now: () => number = () => performance.now(),
    private readonly extract: (artworkDataUrl: string) => Promise<string | null> = extractAccent,
  ) {}

  get snapshot(): MediaSnapshot {
    return this.snap;
  }

  /** Calls `listener` right away with the current snapshot, then on every change. Returns an unsubscribe. */
  subscribe(listener: MediaListener): () => void {
    this.start();
    this.listeners.add(listener);
    listener(this.snap);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /** Applies a change made locally (for example an optimistic play/pause flip) until the host confirms. */
  setLocal(state: MediaState | null): void {
    this.update(state);
  }

  private start(): void {
    if (this.started) return;
    this.started = true;

    this.bridge.on('media.changed', (payload) => {
      this.sawEvent = true;
      this.update((payload as MediaState | undefined) ?? null);
    });
    this.bridge
      .request<MediaState | undefined>('media.getState')
      .then((initial) => {
        // An event that beat the response is newer than the response.
        if (!this.sawEvent) this.update(initial ?? null);
      })
      .catch((error: unknown) => console.error('media.getState failed', error));
  }

  private update(state: MediaState | null): void {
    const artwork = state?.artworkDataUrl;
    const next = nextSnapshot(this.snap, state, this.now());
    // The accent belongs to the cover: keep it while the cover is the same, drop it when the cover changes.
    this.snap = artwork !== undefined && artwork === this.accentSource ? next : { ...next, accent: null };

    if (artwork !== this.accentSource) {
      this.accentSource = artwork;
      if (artwork) this.loadAccent(artwork);
    }

    this.scheduleExpiry();
    this.notify();
  }

  private loadAccent(artwork: string): void {
    void this.extract(artwork).then((accent) => {
      if (this.accentSource !== artwork) return; // the track moved on while we were reading the image
      this.snap = { ...this.snap, accent };
      this.notify();
    });
  }

  /** Nothing happens when a pause "expires", so wake the listeners up at that moment. */
  private scheduleExpiry(): void {
    clearTimeout(this.expiry);
    this.expiry = undefined;
    const { pausedSince } = this.snap;
    if (pausedSince === null) return;
    const remaining = PAUSED_FALLBACK_MS - (this.now() - pausedSince);
    if (remaining > 0) this.expiry = setTimeout(() => this.notify(), remaining + 50);
  }

  private notify(): void {
    this.listeners.forEach((listener) => listener(this.snap));
  }
}

const stores = new WeakMap<Bridge, MediaStore>();

/** The shared store for a bridge. */
export function getMediaStore(bridge: Bridge): MediaStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new MediaStore(bridge)));
  return store;
}

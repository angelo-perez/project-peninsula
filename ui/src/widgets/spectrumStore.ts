import type { Bridge } from '../bridge';

/** Bands the host sends (bass first). */
export const BAR_COUNT = 5;

export interface SpectrumSnapshot {
  /** Band levels 0..1, bass first. */
  bands: readonly number[];
  /**
   * Can real audio drive the visualizer? `null` until the host has answered; `false` when it is off,
   * unsupported or failed (the view then animates on its own).
   */
  available: boolean | null;
}

/** A frame from the host as clean levels: exactly `count` numbers, each clamped to 0..1, bad input as zero. */
export function sanitizeBands(value: unknown, count: number = BAR_COUNT): number[] {
  const source = Array.isArray(value) ? value : [];
  return Array.from({ length: count }, (_, i) => {
    const level = source[i];
    return typeof level === 'number' && Number.isFinite(level) ? Math.min(1, Math.max(0, level)) : 0;
  });
}

export type SpectrumListener = (snapshot: SpectrumSnapshot) => void;

/**
 * The live audio spectrum for the visualizer. Listening is reference counted: the host only captures
 * audio between the first `acquire` and the last release, so a pill that is paused, hidden or expanded costs
 * nothing.
 */
export class SpectrumStore {
  private snap: SpectrumSnapshot = { bands: new Array<number>(BAR_COUNT).fill(0), available: null };
  private readonly listeners = new Set<SpectrumListener>();
  private wired = false;
  private active = false;

  constructor(private readonly bridge: Bridge) {}

  get snapshot(): SpectrumSnapshot {
    return this.snap;
  }

  /** Starts (or joins) listening. `listener` gets the current snapshot now and every change. Returns the release. */
  acquire(listener: SpectrumListener): () => void {
    this.wire();
    this.listeners.add(listener);
    listener(this.snap);
    if (this.listeners.size === 1) this.activate();

    return () => {
      if (!this.listeners.delete(listener)) return;
      if (this.listeners.size === 0) this.deactivate();
    };
  }

  private wire(): void {
    if (this.wired) return;
    this.wired = true;

    this.bridge.on('media.spectrum', (payload) => {
      if (!this.active) return; // a straggler from before we asked the host to stop
      const bands = sanitizeBands((payload as { bands?: unknown } | undefined)?.bands);
      this.set({ ...this.snap, bands });
    });
    this.bridge.on('media.spectrumStatus', (payload) => {
      const available = (payload as { available?: unknown } | undefined)?.available === true;
      this.set({ ...this.snap, available });
    });
  }

  private activate(): void {
    this.active = true;
    this.bridge
      .request<{ available?: boolean } | undefined>('media.setSpectrum', { active: true })
      .then((reply) => {
        if (this.active) this.set({ ...this.snap, available: reply?.available === true });
      })
      .catch((error: unknown) => {
        console.error('media.setSpectrum failed', error);
        if (this.active) this.set({ ...this.snap, available: false });
      });
  }

  private deactivate(): void {
    this.active = false;
    this.snap = { bands: new Array<number>(BAR_COUNT).fill(0), available: null };
    this.bridge.request('media.setSpectrum', { active: false }).catch((error: unknown) => {
      console.error('media.setSpectrum failed', error);
    });
  }

  private set(next: SpectrumSnapshot): void {
    this.snap = next;
    this.listeners.forEach((listener) => listener(next));
  }
}

const stores = new WeakMap<Bridge, SpectrumStore>();

/** The shared store for a bridge. */
export function getSpectrumStore(bridge: Bridge): SpectrumStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new SpectrumStore(bridge)));
  return store;
}

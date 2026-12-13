import type { Bridge } from './bridge';
import { patchSettings } from './settingsWriter';

/**
 * Which widgets the user has pinned to the compact pill (settings `compactWidgets`). A pinned widget takes the
 * compact pill while it has something to show; pin both the player and the timer and they share it.
 */
export class CompactPins {
  private pinned: Set<string>;
  private readonly listeners = new Set<() => void>();

  constructor(
    private readonly bridge: Bridge,
    initial: readonly string[],
  ) {
    this.pinned = new Set(initial);
  }

  get ids(): ReadonlySet<string> {
    return this.pinned;
  }

  has(id: string): boolean {
    return this.pinned.has(id);
  }

  /** Calls `listener` after every change. Returns an unsubscribe. */
  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /** Flips a pin. The island follows at once; the setting is saved in the background. */
  toggle(id: string): void {
    const next = new Set(this.pinned);
    if (!next.delete(id)) next.add(id);
    this.pinned = next;
    this.listeners.forEach((listener) => listener());
    void patchSettings(this.bridge, { compactWidgets: [...next] });
  }
}

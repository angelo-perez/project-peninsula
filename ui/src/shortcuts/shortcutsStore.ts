import type { Bridge } from '../bridge';
import type { ShortcutsState } from './shortcutsView';

export type ShortcutsListener = (state: ShortcutsState | null) => void;

/**
 * The host's shortcuts, shared by whoever shows them. It is read once the first listener appears and kept current by
 * `shortcuts.changed`. Changes go to the host, which checks them against its rules: a refused change comes back as an
 * error message (nothing is saved) and the state is unchanged.
 */
export class ShortcutsStore {
  private current: ShortcutsState | null = null;
  private readonly listeners = new Set<ShortcutsListener>();
  private stopListening: (() => void) | undefined;

  constructor(private readonly bridge: Bridge) {}

  get state(): ShortcutsState | null {
    return this.current;
  }

  /** Calls `listener` now and after every change. Returns an unsubscribe. */
  subscribe(listener: ShortcutsListener): () => void {
    if (this.listeners.size === 0) this.attach();
    this.listeners.add(listener);
    listener(this.current);
    return () => {
      this.listeners.delete(listener);
      if (this.listeners.size === 0) this.detach();
    };
  }

  /** Gives an action a combination (null clears it). Resolves with null when it worked, else the reason it did not. */
  set(id: string, binding: string | null): Promise<string | null> {
    return this.change('shortcuts.set', { id, binding });
  }

  /** Puts an action back to its default combination. Resolves like `set`. */
  reset(id: string): Promise<string | null> {
    return this.change('shortcuts.reset', { id });
  }

  /** Waits for the user to press a combination: resolves with it, or null if cancelled or timed out. */
  async record(): Promise<string | null> {
    try {
      const answer = await this.bridge.request<{ binding?: string | null }>('shortcuts.record');
      return answer?.binding ?? null;
    } catch (error) {
      console.error('shortcuts.record failed', error);
      return null;
    }
  }

  /** Ends a recording that is waiting. */
  cancelRecord(): void {
    this.bridge.request('shortcuts.cancelRecord').catch((error: unknown) => console.error('shortcuts.cancelRecord failed', error));
  }

  private async change(channel: string, payload: unknown): Promise<string | null> {
    try {
      this.apply(await this.bridge.request<ShortcutsState>(channel, payload));
      return null;
    } catch (error) {
      return error instanceof Error ? error.message : String(error);
    }
  }

  private attach(): void {
    this.stopListening = this.bridge.on('shortcuts.changed', (payload) => this.apply(payload as ShortcutsState));
    this.bridge
      .request<ShortcutsState>('shortcuts.getState')
      .then((state) => this.apply(state))
      .catch((error: unknown) => console.error('shortcuts.getState failed', error));
  }

  private detach(): void {
    this.stopListening?.();
    this.stopListening = undefined;
  }

  private apply(state: ShortcutsState): void {
    this.current = state;
    this.listeners.forEach((listener) => listener(state));
  }
}

const stores = new WeakMap<Bridge, ShortcutsStore>();

/** The shared store for a bridge. */
export function getShortcutsStore(bridge: Bridge): ShortcutsStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new ShortcutsStore(bridge)));
  return store;
}

import type { Bridge } from '../bridge';
import type { UpdateState } from './updateView';

export type UpdateListener = (state: UpdateState | null) => void;

/**
 * The host's update state, shared by the island (the badge on the Updates dot) and the Updates page. It is read once
 * the first listener appears, then kept current by `update.changed`.
 */
export class UpdateStore {
  private current: UpdateState | null = null;
  private readonly listeners = new Set<UpdateListener>();
  private stopListening: (() => void) | undefined;

  constructor(private readonly bridge: Bridge) {}

  get state(): UpdateState | null {
    return this.current;
  }

  /** Calls `listener` now and after every change. Returns an unsubscribe. */
  subscribe(listener: UpdateListener): () => void {
    if (this.listeners.size === 0) this.attach();
    this.listeners.add(listener);
    listener(this.current);
    return () => {
      this.listeners.delete(listener);
      if (this.listeners.size === 0) this.detach();
    };
  }

  /** Asks the host to look for a newer release now (also when automatic checks are off: the user asked). */
  check(): void {
    this.send('update.check');
  }

  /** Asks the host to download, verify and install the available release. */
  install(): void {
    this.send('update.install');
  }

  private attach(): void {
    this.stopListening = this.bridge.on('update.changed', (payload) => this.set(payload as UpdateState));
    this.bridge
      .request<UpdateState>('update.getState')
      .then((state) => this.set(state))
      .catch((error: unknown) => console.error('update.getState failed', error));
  }

  private detach(): void {
    this.stopListening?.();
    this.stopListening = undefined;
  }

  private send(channel: string): void {
    this.bridge
      .request<UpdateState>(channel)
      .then((state) => this.set(state))
      .catch((error: unknown) => console.error(`${channel} failed`, error));
  }

  private set(state: UpdateState): void {
    this.current = state;
    this.listeners.forEach((listener) => listener(state));
  }
}

const stores = new WeakMap<Bridge, UpdateStore>();

/** The shared store for a bridge. */
export function getUpdateStore(bridge: Bridge): UpdateStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new UpdateStore(bridge)));
  return store;
}

import type { Bridge } from '../bridge';

/** Mirrors `ClipboardItemDto` in src/Peninsula.Core/Clipboard/ClipboardBridge.cs. */
export interface ClipboardItem {
  id: string;
  /** The first characters of the text; the full text stays in the host. */
  preview: string;
  /** Length of the full text. */
  length: number;
  pinned: boolean;
  /** ISO time the item was copied (or last used). */
  capturedAt: string;
}

/** Mirrors `ClipboardDto`. `items` arrive in display order: pinned first, newest first. */
export interface ClipboardState {
  supported: boolean;
  capturing: boolean;
  items: ClipboardItem[];
}

/** The text on one line, for a list row: whitespace runs become a single space, and a long text is cut with an ellipsis. */
export function oneLine(text: string, max = 140): string {
  const flat = text.replace(/\s+/g, ' ').trim();
  return flat.length > max ? `${flat.slice(0, max - 1)}…` : flat;
}

/** "now", "5m", "3h", "2d": how long ago an item was copied, as short as it can be. */
export function ageLabel(capturedAt: string, nowMs: number): string {
  const then = Date.parse(capturedAt);
  if (!Number.isFinite(then)) return '';
  const seconds = Math.max(0, Math.floor((nowMs - then) / 1000));
  if (seconds < 45) return 'now';
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return `${Math.max(1, minutes)}m`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours}h`;
  return `${Math.floor(hours / 24)}d`;
}

/** The line under the title: how many items, or why there are none. */
export function summary(state: ClipboardState | null): string {
  if (!state) return 'Connecting…';
  if (!state.supported) return 'Not available on this system';
  if (!state.capturing) return 'Off';
  const count = state.items.length;
  return count === 0 ? 'Nothing copied yet' : count === 1 ? '1 item' : `${count} items`;
}

export type ClipboardListener = (state: ClipboardState | null) => void;

/**
 * One subscription to the host's clipboard channels, shared by every view. The history lives in the host (in memory
 * only); this mirrors it and sends the clicks back by item id.
 */
export class ClipboardStore {
  private current: ClipboardState | null = null;
  private readonly listeners = new Set<ClipboardListener>();
  private started = false;
  private sawEvent = false;

  constructor(private readonly bridge: Bridge) {}

  get state(): ClipboardState | null {
    return this.current;
  }

  /** Calls `listener` right away with the current state, then on every change. Returns an unsubscribe. */
  subscribe(listener: ClipboardListener): () => void {
    this.start();
    this.listeners.add(listener);
    listener(this.current);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /** Puts the item on the clipboard and pastes it into the app that had the focus. */
  paste(id: string): void {
    this.send('clipboard.paste', { id });
  }

  /** Puts the item on the clipboard only. */
  copy(id: string): void {
    this.send('clipboard.copy', { id });
  }

  pin(id: string, pinned: boolean): void {
    this.send('clipboard.pin', { id, pinned });
  }

  remove(id: string): void {
    this.send('clipboard.remove', { id });
  }

  /** Removes everything that is not pinned. */
  clear(): void {
    this.send('clipboard.clear');
  }

  private send(channel: string, payload?: unknown): void {
    this.bridge
      .request<ClipboardState | undefined>(channel, payload)
      .then((state) => {
        if (state) this.apply(state);
      })
      .catch((error: unknown) => console.error(`${channel} failed`, error));
  }

  private start(): void {
    if (this.started) return;
    this.started = true;

    this.bridge.on('clipboard.changed', (payload) => {
      this.sawEvent = true;
      if (payload) this.apply(payload as ClipboardState);
    });
    this.bridge
      .request<ClipboardState | undefined>('clipboard.getState')
      .then((initial) => {
        // An event that beat the response is newer than the response.
        if (!this.sawEvent && initial) this.apply(initial);
      })
      .catch((error: unknown) => console.error('clipboard.getState failed', error));
  }

  private apply(state: ClipboardState): void {
    this.current = state;
    this.listeners.forEach((listener) => listener(state));
  }
}

const stores = new WeakMap<Bridge, ClipboardStore>();

/** The shared store for a bridge. */
export function getClipboardStore(bridge: Bridge): ClipboardStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new ClipboardStore(bridge)));
  return store;
}

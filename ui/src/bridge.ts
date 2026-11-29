/**
 * Typed wrapper around the WebView2 message channel. The wire format mirrors
 * src/Peninsula.Core/Bridge/BridgeMessage.cs: one JSON object per message.
 */

export interface BridgeMessage {
  id?: string;
  kind: 'request' | 'response' | 'event';
  channel: string;
  payload?: unknown;
  error?: string;
}

export interface Bridge {
  /** Sends a request to the native host and resolves with its response payload. */
  request<T = unknown>(channel: string, payload?: unknown): Promise<T>;
  /** Subscribes to unsolicited host events. Returns an unsubscribe function. */
  on(channel: string, handler: (payload: unknown) => void): () => void;
}

/** The slice of `window.chrome.webview` that we use. */
export interface WebViewHost {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
}

const REQUEST_TIMEOUT_MS = 10_000;

export function createBridge(host: WebViewHost, timeoutMs = REQUEST_TIMEOUT_MS): Bridge {
  let nextId = 1;
  const pending = new Map<string, { resolve: (v: unknown) => void; reject: (e: Error) => void }>();
  const listeners = new Map<string, Set<(payload: unknown) => void>>();

  host.addEventListener('message', (event) => {
    const message = event.data as BridgeMessage | null;
    if (!message || typeof message !== 'object') return;

    if (message.kind === 'response' && message.id !== undefined) {
      const entry = pending.get(message.id);
      if (!entry) return;
      pending.delete(message.id);
      if (message.error) entry.reject(new Error(message.error));
      else entry.resolve(message.payload);
    } else if (message.kind === 'event') {
      listeners.get(message.channel)?.forEach((handler) => handler(message.payload));
    }
  });

  return {
    request<T>(channel: string, payload?: unknown): Promise<T> {
      const id = String(nextId++);
      return new Promise<T>((resolve, reject) => {
        const timer = setTimeout(() => {
          pending.delete(id);
          reject(new Error(`Bridge request '${channel}' timed out.`));
        }, timeoutMs);
        pending.set(id, {
          resolve: (value) => {
            clearTimeout(timer);
            resolve(value as T);
          },
          reject: (error) => {
            clearTimeout(timer);
            reject(error);
          },
        });
        host.postMessage({ id, kind: 'request', channel, payload } satisfies BridgeMessage);
      });
    },

    on(channel, handler) {
      let set = listeners.get(channel);
      if (!set) listeners.set(channel, (set = new Set()));
      set.add(handler);
      return () => set.delete(handler);
    },
  };
}

/**
 * Stand-in used when the UI runs in a normal browser (`npm run dev`), so the island can be
 * built and styled without the native host. Mirrors the host's channels with canned data.
 */
export function createMockBridge(): Bridge {
  // A fake track so the Now Playing widget can be styled in a browser; play/pause flips it.
  const track = {
    title: 'Midnight City',
    artist: 'M83',
    sourceApp: 'Spotify',
    isPlaying: true,
    positionSeconds: 62,
    durationSeconds: 244,
    canGoNext: true,
    canGoPrevious: true,
  };
  const handlers: Record<string, (payload: unknown) => unknown> = {
    'app.getInfo': () => ({ name: 'Peninsula (browser mock)', version: '0.0.0-dev' }),
    'widgets.list': () => [
      { id: 'clock', displayName: 'Clock', defaultEnabled: true },
      { id: 'nowplaying', displayName: 'Now Playing', defaultEnabled: true },
    ],
    'settings.get': () => ({
      enabledWidgets: ['clock', 'nowplaying'],
      startWithWindows: false,
      hideOnFullscreen: true,
    }),
    'media.getState': () => track,
    'media.playPause': () => {
      track.isPlaying = !track.isPlaying;
      return null;
    },
    'media.next': () => null,
    'media.previous': () => null,
    'settings.update': (payload) => payload,
    'island.setSize': () => null,
    'island.setInteractive': () => null,
  };
  return {
    request<T>(channel: string, payload?: unknown): Promise<T> {
      const handler = handlers[channel];
      return handler
        ? Promise.resolve(handler(payload) as T)
        : Promise.reject(new Error(`Mock bridge has no handler for '${channel}'.`));
    },
    on: () => () => {},
  };
}

/** Real bridge inside WebView2, mock bridge everywhere else. */
export function getBridge(): Bridge {
  const host = (globalThis as { chrome?: { webview?: WebViewHost } }).chrome?.webview;
  return host ? createBridge(host) : createMockBridge();
}

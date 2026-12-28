/**
 * Typed wrapper around the WebView2 message channel. The wire format mirrors
 * src/Peninsula.Core/Bridge/BridgeMessage.cs: one JSON object per message.
 */

import { createMockShortcuts } from './shortcuts/mockHost';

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

/** The mock bridge, plus a way to play the host's side: push events as if the native app had sent them. */
export interface MockBridge extends Bridge {
  emit(channel: string, payload?: unknown): void;
}

/** A tiny generated cover so the disc, ring and accent colour can be designed without real artwork. */
function mockArtwork(from: string, to: string): string {
  return (
    'data:image/svg+xml;utf8,' +
    encodeURIComponent(
      "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><defs>" +
        `<linearGradient id='g' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='${from}'/>` +
        `<stop offset='1' stop-color='${to}'/></linearGradient></defs>` +
        "<rect width='64' height='64' fill='url(#g)'/><circle cx='22' cy='40' r='14' fill='#ffffff55'/></svg>",
    )
  );
}

interface MockTrack {
  title: string;
  artist: string;
  sourceApp: string;
  sessionId: string;
  isPlaying: boolean;
  positionSeconds: number;
  durationSeconds: number;
  artworkDataUrl: string;
  canGoNext: boolean;
  canGoPrevious: boolean;
  canSeek: boolean;
  shuffle?: boolean;
  repeat?: 'none' | 'track' | 'list';
}

/**
 * Stand-in used when the UI runs in a normal browser (`npm run dev`), so the island can be
 * built and styled without the native host. Mirrors the host's channels with canned data: two
 * players (one with shuffle, repeat and seeking, one without) to design the switcher against.
 * In the browser console, `__peninsulaMock.emit('media.changed', {...})` simulates playback changes.
 */
export function createMockBridge(): MockBridge {
  const listeners = new Map<string, Set<(payload: unknown) => void>>();
  const emit = (channel: string, payload?: unknown): void => {
    listeners.get(channel)?.forEach((handler) => handler(payload));
  };

  const tracks: Record<string, MockTrack> = {
    spotify: {
      title: 'Midnight City',
      artist: 'M83',
      sourceApp: 'Spotify',
      sessionId: 'spotify',
      isPlaying: true,
      positionSeconds: 62,
      durationSeconds: 244,
      artworkDataUrl: mockArtwork('#ff5f6d', '#3a47d5'),
      canGoNext: true,
      canGoPrevious: true,
      canSeek: true,
      shuffle: false,
      repeat: 'none',
    },
    brave: {
      title: "Don't Waste Your Money: The Best Budget Controllers of 2026",
      artist: 'Deegital Tech',
      sourceApp: 'Brave',
      sessionId: 'brave',
      isPlaying: true,
      positionSeconds: 5,
      durationSeconds: 691,
      artworkDataUrl: mockArtwork('#11998e', '#38ef7d'),
      canGoNext: true,
      canGoPrevious: false,
      canSeek: false,
    },
  };
  let selected = 'spotify';

  // A made-up spectrum while the UI is listening, so the equalizer can be designed without Windows.
  let spectrumTimer: ReturnType<typeof setInterval> | undefined;
  const setSpectrum = (active: boolean): void => {
    clearInterval(spectrumTimer);
    spectrumTimer = undefined;
    if (!active) return;
    let t = 0;
    spectrumTimer = setInterval(() => {
      t += 0.033;
      const playing = tracks[selected]?.isPlaying === true;
      const bands = Array.from({ length: 5 }, (_, i) =>
        playing
          ? Math.min(1, Math.max(0, 0.45 + 0.4 * Math.sin(t * (2 + i * 0.9) + i) * (1 - i * 0.06) + (Math.random() - 0.5) * 0.15))
          : 0,
      );
      emit('media.spectrum', { bands });
    }, 33);
  };

  const current = (): MockTrack => tracks[selected] as MockTrack;
  const state = () => ({
    ...current(),
    sessions: Object.values(tracks).map((t) => ({
      id: t.sessionId,
      appName: t.sourceApp,
      isPlaying: t.isPlaying,
      title: t.title,
    })),
  });
  /** Changes the current track like the host would, then tells the UI. */
  const change = (mutate: (track: MockTrack) => void): null => {
    mutate(current());
    emit('media.changed', state());
    return null;
  };

  // A made-up Pomodoro timer that follows the host's rules (see PomodoroTimer.cs). Lengths are minutes and may be
  // fractions, so a cycle can be tried in seconds: __peninsulaMock.request('pomodoro.configure', { workMinutes: 0.1 }).
  type MockPhase = 'focus' | 'break';
  const pomoSettings = { workMinutes: 25, breakMinutes: 5, autoStartNext: false, sound: true };
  const pomo = { phase: 'focus' as MockPhase, status: 'idle' as 'idle' | 'running' | 'paused', duration: 1500, remaining: 1500, endsAt: 0, completed: 0 };
  let pomoTimer: ReturnType<typeof setTimeout> | undefined;
  const pomoLength = (phase: MockPhase): number => (phase === 'focus' ? pomoSettings.workMinutes : pomoSettings.breakMinutes) * 60;
  const pomoLeft = (): number => (pomo.status === 'running' ? Math.max(0, (pomo.endsAt - Date.now()) / 1000) : pomo.remaining);
  const pomoState = () => ({
    phase: pomo.phase,
    status: pomo.status,
    durationSeconds: pomo.duration,
    remainingSeconds: Math.round(pomoLeft() * 10) / 10,
    completedFocusSessions: pomo.completed,
    settings: { ...pomoSettings },
  });
  const pomoPrepare = (phase: MockPhase): void => {
    clearTimeout(pomoTimer);
    pomo.phase = phase;
    pomo.status = 'idle';
    pomo.duration = pomo.remaining = pomoLength(phase);
  };
  const pomoRun = (): void => {
    pomo.status = 'running';
    pomo.endsAt = Date.now() + pomo.remaining * 1000;
    clearTimeout(pomoTimer);
    pomoTimer = setTimeout(pomoFinish, pomo.remaining * 1000);
  };
  function pomoFinish(): void {
    const finished = pomo.phase;
    const next: MockPhase = finished === 'focus' ? 'break' : 'focus';
    if (finished === 'focus') pomo.completed++;
    pomoPrepare(next);
    if (pomoSettings.autoStartNext) pomoRun();
    emit('pomodoro.completed', { finished, next, autoStarted: pomoSettings.autoStartNext });
    emit('pomodoro.changed', pomoState());
  }
  /** Runs a command like the host does, then announces and returns the new state. */
  const pomoCommand = (apply: () => void): ReturnType<typeof pomoState> => {
    apply();
    emit('pomodoro.changed', pomoState());
    return pomoState();
  };

  // Settings as the host would keep them. The UI replaces the whole record on `settings.update`. In a browser they
  // are kept in localStorage, so a reload keeps the widgets you switched on or off.
  const SETTINGS_KEY = 'peninsula.mockSettings';
  const storage = typeof window === 'undefined' ? undefined : window.localStorage;
  const defaultSettings: Record<string, unknown> = {
    settingsVersion: 3,
    enabledWidgets: ['nowplaying', 'pomodoro', 'clock'],
    startWithWindows: false,
    tourSeen: false,
    hideOnFullscreen: true,
    compactWidgets: ['nowplaying', 'pomodoro'],
    visualizerStyle: 'framed',
    visualizerSensitivity: 1,
    appearance: { look: 'capsule', size: 'normal', pill: 'full' },
  };
  const loadSettings = (): Record<string, unknown> => {
    try {
      const saved = storage?.getItem(SETTINGS_KEY);
      return saved ? { ...defaultSettings, ...(JSON.parse(saved) as Record<string, unknown>) } : { ...defaultSettings };
    } catch {
      return { ...defaultSettings };
    }
  };
  let mockSettings = loadSettings();


  // Updates: a pretend GitHub with a "0.3.0" release, so the Updates page can be designed in the browser. Checking takes
  // a moment, installing counts a download up; nothing leaves the page.
  let updateState: Record<string, unknown> = {
    status: 'idle',
    currentVersion: '0.2.0',
    latestVersion: null,
    notesUrl: null,
    progress: 0,
    message: null,
    supported: true,
    verification: 'checksum',
  };
  const setUpdate = (patch: Record<string, unknown>): Record<string, unknown> => {
    updateState = { ...updateState, ...patch };
    emit('update.changed', updateState);
    return updateState;
  };

  // Clipboard history, like the host keeps it: newest first, pinned first, memory only. Capturing follows whether the
  // widget is enabled. Try it with __peninsulaMock.request('clipboard.simulateCopy', 'some text') in the console.
  interface MockClip {
    id: string;
    text: string;
    pinned: boolean;
    at: number;
  }
  let clips: MockClip[] = [
    { id: '1', text: 'https://github.com/angelo-perez/project-peninsula', pinned: true, at: Date.now() - 2 * 86_400_000 },
    { id: '2', text: 'npm run typecheck && npm test && npm run build', pinned: false, at: Date.now() - 120_000 },
    { id: '3', text: 'Meeting notes\n\n- ship the clipboard widget\n- ask about SignPath', pinned: false, at: Date.now() - 3_600_000 },
    { id: '4', text: 'const island = new Island(root, bridge, widgets, catalog);', pinned: false, at: Date.now() - 600_000 },
    { id: '5', text: 'Win+Alt+P', pinned: false, at: Date.now() - 5 * 3_600_000 },
    { id: '6', text: 'A longer line of copied text that will not fit on one row of the island and has to be cut with an ellipsis at the end of it', pinned: false, at: Date.now() - 30_000 },
  ];
  let clipSeq = clips.length;
  const clipEnabled = (): boolean => Array.isArray(mockSettings.enabledWidgets) && (mockSettings.enabledWidgets as string[]).includes('clipboard');
  const clipState = () => ({
    supported: true,
    capturing: clipEnabled(),
    items: [...clips.filter((c) => c.pinned), ...clips.filter((c) => !c.pinned)]
      .sort((a, b) => Number(b.pinned) - Number(a.pinned) || b.at - a.at)
      .map((c) => ({
        id: c.id,
        preview: c.text.slice(0, 200),
        length: c.text.length,
        pinned: c.pinned,
        capturedAt: new Date(c.at).toISOString(),
      })),
  });
  const clipCommand = (apply: () => void): ReturnType<typeof clipState> => {
    apply();
    emit('clipboard.changed', clipState());
    return clipState();
  };
  const clipId = (payload: unknown): string => String((payload as { id?: string } | undefined)?.id ?? '');
  const clipUse = (id: string): void => {
    const clip = clips.find((c) => c.id === id);
    if (!clip) throw new Error(`Clipboard item '${id}' is no longer in the history.`);
    clip.at = Date.now();
  };

  const mockWidgets = [
    { id: 'nowplaying', displayName: 'Now Playing', defaultEnabled: true, locked: false },
    { id: 'pomodoro', displayName: 'Pomodoro', defaultEnabled: true, locked: false },
    { id: 'clipboard', displayName: 'Clipboard', defaultEnabled: false, locked: false },
    { id: 'clock', displayName: 'Clock', defaultEnabled: true, locked: true },
  ];
  // Keyboard shortcuts: the page can be tried here, with a fake recorder and the host's refusal rules (shortcuts/mockHost.ts).
  const shortcuts = createMockShortcuts(emit, mockWidgets, storage);

  const handlers: Record<string, (payload: unknown) => unknown> = {
    'app.getInfo': () => ({ name: 'Peninsula (browser mock)', version: '0.0.0-dev' }),
    'widgets.list': () => mockWidgets,
    'placement.getState': () => ({ edge: 'top', align: 'center' }), // no slots to drag to in a browser
    ...shortcuts.handlers,
    'clipboard.getState': () => clipState(),
    'clipboard.copy': (payload) => clipCommand(() => clipUse(clipId(payload))),
    'clipboard.paste': (payload) => clipCommand(() => clipUse(clipId(payload))),
    'clipboard.pin': (payload) =>
      clipCommand(() => {
        const clip = clips.find((c) => c.id === clipId(payload));
        if (clip) clip.pinned = (payload as { pinned?: boolean }).pinned === true;
      }),
    'clipboard.remove': (payload) => clipCommand(() => void (clips = clips.filter((c) => c.id !== clipId(payload)))),
    'clipboard.clear': () => clipCommand(() => void (clips = clips.filter((c) => c.pinned))),
    'clipboard.simulateCopy': (payload) =>
      clipCommand(() => {
        const text = String(payload ?? '');
        const existing = clips.find((c) => c.text === text);
        if (existing) existing.at = Date.now();
        else clips.push({ id: String(++clipSeq), text, pinned: false, at: Date.now() });
      }),
    'settings.get': () => ({ ...mockSettings }),
    'update.getState': () => updateState,
    'update.check': () => {
      if (updateState.status === 'checking') return updateState;
      const started = setUpdate({ status: 'checking', message: null });
      setTimeout(() => setUpdate({ status: 'available', latestVersion: '0.3.0', notesUrl: 'https://github.com/' }), 900);
      return started;
    },
    'update.install': () => {
      if (updateState.status !== 'available') return updateState;
      const started = setUpdate({ status: 'downloading', progress: 0 });
      let progress = 0;
      const timer = setInterval(() => {
        progress = Math.min(1, progress + 0.1);
        if (progress < 1) setUpdate({ progress });
        else {
          clearInterval(timer);
          setUpdate({ status: 'installing', progress: 1 });
        }
      }, 250);
      return started;
    },
    'pomodoro.getState': () => pomoState(),
    'pomodoro.start': () =>
      pomoCommand(() => {
        if (pomo.status !== 'running') pomoRun();
      }),
    'pomodoro.pause': () =>
      pomoCommand(() => {
        if (pomo.status !== 'running') return;
        pomo.remaining = pomoLeft();
        pomo.status = 'paused';
        clearTimeout(pomoTimer);
      }),
    'pomodoro.reset': () =>
      pomoCommand(() => {
        pomo.completed = 0;
        pomoPrepare('focus');
      }),
    'pomodoro.skip': () => pomoCommand(() => pomoPrepare(pomo.phase === 'focus' ? 'break' : 'focus')),
    'pomodoro.configure': (payload) =>
      pomoCommand(() => {
        Object.assign(pomoSettings, payload as Partial<typeof pomoSettings>);
        if (pomo.status === 'idle') pomoPrepare(pomo.phase);
      }),
    'media.getState': () => state(),
    'media.playPause': () => change((t) => void (t.isPlaying = !t.isPlaying)),
    'media.next': () => null,
    'media.previous': () => null,
    'media.seek': (payload) =>
      change((t) => {
        const seconds = (payload as { positionSeconds?: number } | undefined)?.positionSeconds;
        if (t.canSeek && typeof seconds === 'number') t.positionSeconds = seconds;
      }),
    'media.toggleShuffle': () =>
      change((t) => {
        if (t.shuffle !== undefined) t.shuffle = !t.shuffle;
      }),
    'media.cycleRepeat': () =>
      change((t) => {
        if (t.repeat !== undefined) t.repeat = t.repeat === 'none' ? 'list' : t.repeat === 'list' ? 'track' : 'none';
      }),
    'media.selectSession': (payload) => {
      const id = (payload as { sessionId?: string | null } | undefined)?.sessionId;
      selected = id && tracks[id] ? id : 'spotify';
      emit('media.changed', state());
      return null;
    },
    'media.setSpectrum': (payload) => {
      setSpectrum((payload as { active?: boolean } | undefined)?.active === true);
      return { available: true };
    },
    'settings.update': (payload) => {
      const next = { ...(payload as Record<string, unknown>) };
      // Like the host: the clock cannot be turned off.
      const widgets = Array.isArray(next.enabledWidgets) ? (next.enabledWidgets as string[]) : [];
      next.enabledWidgets = widgets.includes('clock') ? widgets : [...widgets, 'clock'];
      mockSettings = next;
      storage?.setItem(SETTINGS_KEY, JSON.stringify(next));
      if (!clipEnabled()) clips = []; // turning the widget off forgets everything, like the host
      emit('clipboard.changed', clipState()); // capturing follows the widget switch
      return next;
    },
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
    on(channel, handler) {
      let set = listeners.get(channel);
      if (!set) listeners.set(channel, (set = new Set()));
      set.add(handler);
      return () => set.delete(handler);
    },
    emit,
  };
}

/** Real bridge inside WebView2, mock bridge everywhere else. */
export function getBridge(): Bridge {
  const host = (globalThis as { chrome?: { webview?: WebViewHost } }).chrome?.webview;
  if (host) return createBridge(host);
  const mock = createMockBridge();
  (globalThis as { __peninsulaMock?: MockBridge }).__peninsulaMock = mock;
  return mock;
}

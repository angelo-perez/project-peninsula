import type { Bridge } from '../bridge';

export type PomodoroPhase = 'focus' | 'break';
export type PomodoroStatus = 'idle' | 'running' | 'paused';

/** Mirrors `PomodoroSettings` in src/Peninsula.Core/Pomodoro/PomodoroSettings.cs. */
export interface PomodoroSettings {
  workMinutes: number;
  breakMinutes: number;
  autoStartNext: boolean;
  sound: boolean;
}

/** Mirrors `PomodoroDto` in src/Peninsula.Core/Pomodoro/PomodoroBridge.cs. */
export interface PomodoroState {
  phase: PomodoroPhase;
  status: PomodoroStatus;
  durationSeconds: number;
  remainingSeconds: number;
  completedFocusSessions: number;
  settings: PomodoroSettings;
}

/** A period just ended; shown for a few seconds. `until` is a `performance.now()` time. */
export interface PomodoroAlert {
  finished: PomodoroPhase;
  next: PomodoroPhase;
  until: number;
}

export interface PomodoroSnapshot {
  state: PomodoroState | null;
  /** `performance.now()` when `state` arrived, so the countdown can keep running between events. */
  receivedAt: number;
  /** `performance.now()` when the timer was paused, or null while it is not paused. */
  pausedSince: number | null;
  alert: PomodoroAlert | null;
}

/** How long the completion alert takes over the pill. */
export const ALERT_MS = 6000;

/** A paused timer keeps its place in the compact pill this long, then the pill goes back to normal. */
export const PAUSED_RELEASE_MS = 10 * 60 * 1000;

export const SETTING_LIMITS = {
  work: { min: 5, max: 120, step: 5 },
  break: { min: 1, max: 30, step: 1 },
} as const;

/** "24:13", or "1:05:00" for an hour or more. Rounds up, so a countdown never shows 0:00 before it is over. */
export function formatCountdown(seconds: number): string {
  const total = Number.isFinite(seconds) && seconds > 0 ? Math.ceil(seconds) : 0;
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  const ss = String(s).padStart(2, '0');
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${ss}` : `${m}:${ss}`;
}

/** Seconds left right now: the host's figure, counted down by the time since it arrived while running. */
export function remainingNow(state: PomodoroState, receivedAtMs: number, nowMs: number): number {
  if (state.status !== 'running') return state.remainingSeconds;
  return Math.max(0, state.remainingSeconds - Math.max(0, nowMs - receivedAtMs) / 1000);
}

/** 0 to 1 of the period that has passed; 0 when the length is unknown. */
export function fractionDone(durationSeconds: number, remainingSeconds: number): number {
  if (!(durationSeconds > 0)) return 0;
  return Math.min(1, Math.max(0, 1 - remainingSeconds / durationSeconds));
}

export function phaseLabel(phase: PomodoroPhase): string {
  return phase === 'focus' ? 'Focus' : 'Break';
}

/** The headline of the completion alert. */
export function alertMessage(finished: PomodoroPhase): string {
  return finished === 'focus' ? 'Break time' : 'Back to focus';
}

/** The small line under the phase name in the expanded view. */
export function statusText(state: PomodoroState): string {
  const session = state.phase === 'focus' ? `Session ${state.completedFocusSessions + 1}` : `After session ${state.completedFocusSessions}`;
  if (state.status === 'paused') return `Paused · ${session}`;
  if (state.status === 'idle') return `Ready · ${Math.round(state.durationSeconds / 60)} min`;
  return session;
}

/** The new length after pressing a stepper button, kept inside the limits. */
export function stepMinutes(current: number, direction: 1 | -1, limits: { min: number; max: number; step: number }): number {
  return Math.min(limits.max, Math.max(limits.min, current + direction * limits.step));
}

export function isAlerting(snapshot: PomodoroSnapshot, nowMs: number): boolean {
  return snapshot.alert !== null && snapshot.alert.until > nowMs;
}

/** Should the compact island show the timer? While it runs, while it is paused (for a while), or while it is alerting. */
export function isCompactActive(snapshot: PomodoroSnapshot, nowMs: number): boolean {
  if (isAlerting(snapshot, nowMs)) return true;
  const state = snapshot.state;
  if (!state) return false;
  if (state.status === 'running') return true;
  if (state.status === 'paused') return snapshot.pausedSince === null || nowMs - snapshot.pausedSince < PAUSED_RELEASE_MS;
  return false;
}

/** The snapshot after the host reports `state`. A pause is timed from when it began, not from the latest event. */
export function nextSnapshot(previous: PomodoroSnapshot, state: PomodoroState | null, nowMs: number): PomodoroSnapshot {
  let pausedSince: number | null = null;
  if (state?.status === 'paused') {
    const wasPaused = previous.state?.status === 'paused' && previous.pausedSince !== null;
    pausedSince = wasPaused ? previous.pausedSince : nowMs;
  }
  // Pressing Start while an alert is still up ends it. (A period that starts by itself goes from running to
  // running, and the host's `completed` event arrives just before its `changed`, so neither clears it.)
  const alert = state?.status === 'running' && previous.state?.status === 'idle' ? null : previous.alert;
  return { state, receivedAt: nowMs, pausedSince, alert };
}

export type PomodoroListener = (snapshot: PomodoroSnapshot) => void;

/**
 * One subscription to the host's Pomodoro channels, shared by every view (compact pill, satellite, expanded
 * section), so they always agree. The timer itself runs in the host; this only mirrors it and counts down
 * locally between events.
 */
export class PomodoroStore {
  private snap: PomodoroSnapshot = { state: null, receivedAt: 0, pausedSince: null, alert: null };
  private readonly listeners = new Set<PomodoroListener>();
  private started = false;
  private sawEvent = false;
  private expiry: ReturnType<typeof setTimeout> | undefined;

  constructor(
    private readonly bridge: Bridge,
    private readonly now: () => number = () => performance.now(),
  ) {}

  get snapshot(): PomodoroSnapshot {
    return this.snap;
  }

  /** Calls `listener` right away with the current snapshot, then on every change. Returns an unsubscribe. */
  subscribe(listener: PomodoroListener): () => void {
    this.start();
    this.listeners.add(listener);
    listener(this.snap);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /** Start, pause, reset or skip. The host's answer (and its `pomodoro.changed` event) bring the new state. */
  command(name: 'start' | 'pause' | 'reset' | 'skip'): void {
    this.send(`pomodoro.${name}`);
  }

  /**
   * Changes lengths or toggles. The screen follows at once; the host saves it and confirms. While idle the
   * period's length follows the setting straight away.
   */
  configure(change: Partial<PomodoroSettings>): void {
    const state = this.snap.state;
    if (state) {
      const settings = { ...state.settings, ...change };
      const idle = state.status === 'idle';
      const duration = idle ? (state.phase === 'focus' ? settings.workMinutes : settings.breakMinutes) * 60 : state.durationSeconds;
      this.apply({ ...state, settings, durationSeconds: duration, remainingSeconds: idle ? duration : state.remainingSeconds });
    }
    this.send('pomodoro.configure', change);
  }

  private send(channel: string, payload?: unknown): void {
    this.bridge
      .request<PomodoroState | undefined>(channel, payload)
      .then((state) => {
        if (state) this.apply(state);
      })
      .catch((error: unknown) => console.error(`${channel} failed`, error));
  }

  private start(): void {
    if (this.started) return;
    this.started = true;

    this.bridge.on('pomodoro.changed', (payload) => {
      this.sawEvent = true;
      if (payload) this.apply(payload as PomodoroState);
    });
    this.bridge.on('pomodoro.completed', (payload) => {
      const done = payload as { finished?: PomodoroPhase; next?: PomodoroPhase } | undefined;
      if (!done?.finished || !done.next) return;
      this.snap = { ...this.snap, alert: { finished: done.finished, next: done.next, until: this.now() + ALERT_MS } };
      this.scheduleExpiry();
      this.notify();
    });
    this.bridge
      .request<PomodoroState | undefined>('pomodoro.getState')
      .then((initial) => {
        // An event that beat the response is newer than the response.
        if (!this.sawEvent && initial) this.apply(initial);
      })
      .catch((error: unknown) => console.error('pomodoro.getState failed', error));
  }

  private apply(state: PomodoroState): void {
    this.snap = nextSnapshot(this.snap, state, this.now());
    this.scheduleExpiry();
    this.notify();
  }

  /** Nothing happens when an alert ends or a pause ages out, so wake the listeners up at that moment. */
  private scheduleExpiry(): void {
    clearTimeout(this.expiry);
    this.expiry = undefined;
    const now = this.now();
    const waits: number[] = [];
    if (this.snap.alert && this.snap.alert.until > now) waits.push(this.snap.alert.until - now);
    if (this.snap.pausedSince !== null) {
      const left = PAUSED_RELEASE_MS - (now - this.snap.pausedSince);
      if (left > 0) waits.push(left);
    }
    if (waits.length > 0) {
      this.expiry = setTimeout(() => {
        this.scheduleExpiry(); // there may be a later deadline still to come
        this.notify();
      }, Math.min(...waits) + 50);
    }
  }

  private notify(): void {
    this.listeners.forEach((listener) => listener(this.snap));
  }
}

const stores = new WeakMap<Bridge, PomodoroStore>();

/** The shared store for a bridge. */
export function getPomodoroStore(bridge: Bridge): PomodoroStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new PomodoroStore(bridge)));
  return store;
}

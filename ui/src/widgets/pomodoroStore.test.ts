import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import { ringOffsetFor } from './pomodoro';
import {
  ALERT_MS,
  alertMessage,
  formatCountdown,
  fractionDone,
  isAlerting,
  isCompactActive,
  nextSnapshot,
  PAUSED_RELEASE_MS,
  PomodoroStore,
  remainingNow,
  SETTING_LIMITS,
  statusText,
  stepMinutes,
  type PomodoroSnapshot,
  type PomodoroState,
} from './pomodoroStore';

const state = (over: Partial<PomodoroState> = {}): PomodoroState => ({
  phase: 'focus',
  status: 'running',
  durationSeconds: 1500,
  remainingSeconds: 1500,
  completedFocusSessions: 0,
  settings: { workMinutes: 25, breakMinutes: 5, autoStartNext: false, sound: true },
  ...over,
});
const snapshot = (over: Partial<PomodoroSnapshot> = {}): PomodoroSnapshot => ({
  state: state(),
  receivedAt: 0,
  pausedSince: null,
  alert: null,
  ...over,
});

describe('formatCountdown', () => {
  it('shows minutes and seconds, and hours when there are any', () => {
    expect(formatCountdown(1453)).toBe('24:13');
    expect(formatCountdown(65)).toBe('1:05');
    expect(formatCountdown(3600)).toBe('1:00:00');
    expect(formatCountdown(3725)).toBe('1:02:05');
  });

  it('rounds a part second up, so it never reads 0:00 before the end', () => {
    expect(formatCountdown(0.4)).toBe('0:01');
    expect(formatCountdown(24.0)).toBe('0:24');
  });

  it('shows zero for nothing, negatives and junk', () => {
    expect(formatCountdown(0)).toBe('0:00');
    expect(formatCountdown(-5)).toBe('0:00');
    expect(formatCountdown(Number.NaN)).toBe('0:00');
  });
});

describe('remainingNow', () => {
  it('counts down by the time since the state arrived while running', () => {
    expect(remainingNow(state({ remainingSeconds: 100 }), 1000, 31_000)).toBe(70);
  });

  it('does not go below zero or back in time', () => {
    expect(remainingNow(state({ remainingSeconds: 5 }), 0, 60_000)).toBe(0);
    expect(remainingNow(state({ remainingSeconds: 5 }), 10_000, 0)).toBe(5);
  });

  it('stands still when paused or idle', () => {
    expect(remainingNow(state({ status: 'paused', remainingSeconds: 100 }), 0, 60_000)).toBe(100);
    expect(remainingNow(state({ status: 'idle', remainingSeconds: 300 }), 0, 60_000)).toBe(300);
  });
});

describe('fractionDone', () => {
  it('goes from 0 to 1 over the period', () => {
    expect(fractionDone(100, 100)).toBe(0);
    expect(fractionDone(100, 25)).toBe(0.75);
    expect(fractionDone(100, 0)).toBe(1);
  });

  it('is 0 for an unknown length and stays in range', () => {
    expect(fractionDone(0, 0)).toBe(0);
    expect(fractionDone(100, 500)).toBe(0);
    expect(fractionDone(100, -5)).toBe(1);
  });
});

describe('ringOffsetFor', () => {
  it('draws the whole ring at the start and none at the end', () => {
    expect(ringOffsetFor(0)).toBe(0);
    expect(ringOffsetFor(1)).toBeCloseTo(2 * Math.PI * 14, 9);
    expect(ringOffsetFor(2)).toBe(ringOffsetFor(1));
    expect(ringOffsetFor(Number.NaN)).toBe(0);
  });
});

describe('wording', () => {
  it('names the alert after what comes next', () => {
    expect(alertMessage('focus')).toBe('Break time');
    expect(alertMessage('break')).toBe('Back to focus');
  });

  it('describes the timer under the phase name', () => {
    expect(statusText(state({ status: 'idle' }))).toBe('Ready · 25 min');
    expect(statusText(state({ completedFocusSessions: 2 }))).toBe('Session 3');
    expect(statusText(state({ phase: 'break', completedFocusSessions: 2 }))).toBe('After session 2');
    expect(statusText(state({ status: 'paused' }))).toBe('Paused · Session 1');
  });
});

describe('stepMinutes', () => {
  it('steps by the limit and stops at the ends', () => {
    expect(stepMinutes(25, 1, SETTING_LIMITS.work)).toBe(30);
    expect(stepMinutes(25, -1, SETTING_LIMITS.work)).toBe(20);
    expect(stepMinutes(120, 1, SETTING_LIMITS.work)).toBe(120);
    expect(stepMinutes(5, -1, SETTING_LIMITS.work)).toBe(5);
    expect(stepMinutes(1, -1, SETTING_LIMITS.break)).toBe(1);
    expect(stepMinutes(30, 1, SETTING_LIMITS.break)).toBe(30);
  });
});

describe('isCompactActive', () => {
  it('is on while running and off with nothing, idle or no state', () => {
    expect(isCompactActive(snapshot(), 0)).toBe(true);
    expect(isCompactActive(snapshot({ state: state({ status: 'idle' }) }), 0)).toBe(false);
    expect(isCompactActive(snapshot({ state: null }), 0)).toBe(false);
  });

  it('keeps a paused timer for ten minutes, then lets go', () => {
    const paused = snapshot({ state: state({ status: 'paused' }), pausedSince: 1000 });
    expect(isCompactActive(paused, 1000 + PAUSED_RELEASE_MS - 1)).toBe(true);
    expect(isCompactActive(paused, 1000 + PAUSED_RELEASE_MS)).toBe(false);
  });

  it('is on while an alert shows, even when the timer is idle', () => {
    const alerting = snapshot({ state: state({ status: 'idle' }), alert: { finished: 'focus', next: 'break', until: 5000 } });
    expect(isAlerting(alerting, 4999)).toBe(true);
    expect(isCompactActive(alerting, 4999)).toBe(true);
    expect(isCompactActive(alerting, 5000)).toBe(false);
  });
});

describe('nextSnapshot', () => {
  it('times a pause from when it began, not from the latest event', () => {
    const first = nextSnapshot(snapshot(), state({ status: 'paused' }), 1000);
    expect(first.pausedSince).toBe(1000);
    const second = nextSnapshot(first, state({ status: 'paused', remainingSeconds: 10 }), 9000);
    expect(second.pausedSince).toBe(1000);
    expect(nextSnapshot(second, state({ status: 'running' }), 9500).pausedSince).toBeNull();
  });

  it('keeps an alert across the state that follows it, and ends it when the user starts again', () => {
    const alert = { finished: 'focus' as const, next: 'break' as const, until: 6000 };
    const running = snapshot({ alert });
    const waiting = nextSnapshot(running, state({ phase: 'break', status: 'idle' }), 100);
    expect(waiting.alert).toEqual(alert);
    const autoStarted = nextSnapshot(running, state({ phase: 'break', status: 'running' }), 100);
    expect(autoStarted.alert).toEqual(alert);
    expect(nextSnapshot(waiting, state({ phase: 'break', status: 'running' }), 200).alert).toBeNull();
  });
});

describe('PomodoroStore', () => {
  /** A bridge where the test plays the host: it sees the requests and pushes events. */
  function fakeBridge(answer: (channel: string, payload: unknown) => unknown = () => state()) {
    const requests: { channel: string; payload: unknown }[] = [];
    const handlers = new Map<string, Set<(payload: unknown) => void>>();
    const bridge: Bridge = {
      request: <T>(channel: string, payload?: unknown) => {
        requests.push({ channel, payload });
        return Promise.resolve(answer(channel, payload) as T);
      },
      on: (channel, handler) => {
        const set = handlers.get(channel) ?? new Set();
        set.add(handler);
        handlers.set(channel, set);
        return () => set.delete(handler);
      },
    };
    return { bridge, requests, emit: (channel: string, payload?: unknown) => handlers.get(channel)?.forEach((h) => h(payload)) };
  }

  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('asks the host for the state when first used, once', async () => {
    const { bridge, requests } = fakeBridge();
    const store = new PomodoroStore(bridge, () => 0);

    store.subscribe(() => {});
    store.subscribe(() => {});
    await vi.advanceTimersByTimeAsync(0);

    expect(requests.filter((r) => r.channel === 'pomodoro.getState')).toHaveLength(1);
    expect(store.snapshot.state?.phase).toBe('focus');
  });

  it('follows change events, and an event that beat the first answer wins', async () => {
    const { bridge, emit } = fakeBridge(() => state({ remainingSeconds: 1500 }));
    const store = new PomodoroStore(bridge, () => 0);
    store.subscribe(() => {});

    emit('pomodoro.changed', state({ remainingSeconds: 900 }));
    await vi.advanceTimersByTimeAsync(0);

    expect(store.snapshot.state?.remainingSeconds).toBe(900);
  });

  it('shows an alert when a period completes, and lets listeners know when it is over', async () => {
    let now = 0;
    const { bridge, emit } = fakeBridge();
    const store = new PomodoroStore(bridge, () => now);
    const seen: boolean[] = [];
    store.subscribe((s) => seen.push(isAlerting(s, now)));
    await vi.advanceTimersByTimeAsync(0);

    emit('pomodoro.completed', { finished: 'focus', next: 'break', autoStarted: false });
    expect(store.snapshot.alert).toEqual({ finished: 'focus', next: 'break', until: ALERT_MS });
    expect(seen.at(-1)).toBe(true);

    now = ALERT_MS + 1;
    await vi.advanceTimersByTimeAsync(ALERT_MS + 100);
    expect(seen.at(-1)).toBe(false);
  });

  it('ignores a completed event it cannot read', async () => {
    const { bridge, emit } = fakeBridge();
    const store = new PomodoroStore(bridge, () => 0);
    store.subscribe(() => {});
    emit('pomodoro.completed', {});
    emit('pomodoro.completed', undefined);
    expect(store.snapshot.alert).toBeNull();
  });

  it('sends commands under their own channel and takes the answer as the new state', async () => {
    const { bridge, requests } = fakeBridge((channel) => state({ status: channel === 'pomodoro.pause' ? 'paused' : 'running' }));
    const store = new PomodoroStore(bridge, () => 0);
    store.subscribe(() => {});
    await vi.advanceTimersByTimeAsync(0);

    store.command('pause');
    await vi.advanceTimersByTimeAsync(0);

    expect(requests.at(-1)?.channel).toBe('pomodoro.pause');
    expect(store.snapshot.state?.status).toBe('paused');
  });

  it('applies a settings change on screen at once, then sends it', async () => {
    const { bridge, requests } = fakeBridge(() => state({ status: 'idle', durationSeconds: 1500, remainingSeconds: 1500 }));
    const store = new PomodoroStore(bridge, () => 0);
    store.subscribe(() => {});
    await vi.advanceTimersByTimeAsync(0);

    store.configure({ workMinutes: 30 });

    expect(store.snapshot.state?.settings.workMinutes).toBe(30);
    expect(store.snapshot.state?.durationSeconds).toBe(1800); // idle: the period follows the setting
    expect(requests.at(-1)).toEqual({ channel: 'pomodoro.configure', payload: { workMinutes: 30 } });
  });

  it('leaves a running period alone when a length changes', async () => {
    const { bridge } = fakeBridge(() => state({ status: 'running', durationSeconds: 1500, remainingSeconds: 1000 }));
    const store = new PomodoroStore(bridge, () => 0);
    store.subscribe(() => {});
    await vi.advanceTimersByTimeAsync(0);

    store.configure({ workMinutes: 50 });

    expect(store.snapshot.state?.durationSeconds).toBe(1500);
    expect(store.snapshot.state?.remainingSeconds).toBe(1000);
  });
});

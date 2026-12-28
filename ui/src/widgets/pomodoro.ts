import { button, div, icon, SVG_NS, span } from '../dom';
import {
  alertMessage,
  fractionDone,
  formatCountdown,
  getPomodoroStore,
  isAlerting,
  isCompactActive,
  phaseLabel,
  remainingNow,
  SETTING_LIMITS,
  statusText,
  stepMinutes,
  type PomodoroPhase,
  type PomodoroSnapshot,
} from './pomodoroStore';
import type { Disposer, Widget, WidgetContext } from './types';

/** Size of the timer's own compact pill (used when it shows alone). Keep in sync with `.tmc` in styles.css. */
const TIMER_PILL_SIZE = { width: 156, height: 38 } as const;
/** Size of the small timer pill that sits beside the player pill. Keep in sync with `.tms` in styles.css. */
const SATELLITE_SIZE = { width: 80, height: 38 } as const;
/** The timer in the small layouts: the ring at the left end, the time centred in the rest. */
const SMALL_TIMER_SIZE = { width: 94, height: 38 } as const;

const PHASE_COLOR: Record<PomodoroPhase, string> = { focus: '#ff6b5b', break: '#4fd6a8' };

const ICONS = {
  play: 'M8 5v14l11-7z',
  pause: 'M6 5h4v14H6zM14 5h4v14h-4z',
  skip: 'M16 6h2v12h-2zM6 18l8.5-6L6 6z',
  reset:
    'M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z',
  minus: 'M19 13H5v-2h14z',
  plus: 'M19 13h-6v6h-2v-6H5v-2h6V5h2v6h6z',
  focus:
    'M15 1H9v2h6V1zm-4 13h2V8h-2v6zm8.03-6.61 1.42-1.42c-.43-.51-.9-.99-1.41-1.41l-1.42 1.42C16.07 4.74 14.12 4 12 4c-4.97 0-9 4.03-9 9s4.02 9 9 9 9-4.03 9-9c0-2.12-.74-4.07-1.97-5.61zM12 20c-3.87 0-7-3.13-7-7s3.13-7 7-7 7 3.13 7 7-3.13 7-7 7z',
  rest: 'M20 3H4v10c0 2.21 1.79 4 4 4h6c2.21 0 4-1.79 4-4v-3h2c1.11 0 2-.9 2-2V5c0-1.11-.89-2-2-2zm0 5h-2V5h2v3zM4 19h16v2H4z',
  auto: 'M12 6v3l4-4-4-4v3c-4.42 0-8 3.58-8 8 0 1.57.46 3.03 1.24 4.26L6.7 14.8c-.45-.83-.7-1.79-.7-2.8 0-3.31 2.69-6 6-6zm6.76 1.74L17.3 9.2c.44.84.7 1.79.7 2.8 0 3.31-2.69 6-6 6v-3l-4 4 4 4v-3c4.42 0 8-3.58 8-8 0-1.57-.46-3.03-1.24-4.26z',
  bell: 'M12 22c1.1 0 2-.9 2-2h-4c0 1.1.89 2 2 2zm6-6v-5c0-3.07-1.64-5.64-4.5-6.32V4c0-.83-.67-1.5-1.5-1.5s-1.5.67-1.5 1.5v.68C7.63 5.36 6 7.92 6 11v5l-2 2v1h16v-1l-2-2z',
  bellOff:
    'M20 18.69 7.84 6.14 5.27 3.49 4 4.76l2.8 2.8v.01c-.52.99-.8 2.16-.8 3.42v5l-2 2v1h13.24l2.1 2.1 1.27-1.27-2.61-2.63zM12 22c1.1 0 2-.9 2-2h-4c0 1.1.89 2 2 2zm6-7.32V11c0-3.08-1.64-5.64-4.5-6.32V4c0-.83-.67-1.5-1.5-1.5s-1.5.67-1.5 1.5v.68c-.15.03-.29.08-.42.12-.1.03-.2.07-.3.11h-.01c-.01 0-.01 0-.02.01-.23.09-.46.2-.68.31 0 0-.01 0-.01.01L18 14.68z',
} as const;

/** Radius of the progress ring (CSS pixels, in a 32x32 viewBox) and its length. */
const RING_RADIUS = 14;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;

/** `stroke-dashoffset` that leaves `remaining` (0 to 1) of the ring drawn: it empties as the period runs out. */
export function ringOffsetFor(done: number): number {
  const clamped = Math.min(1, Math.max(0, Number.isFinite(done) ? done : 0));
  return RING_LENGTH * clamped;
}

interface Ring {
  svg: SVGSVGElement;
  /** Shows how much of the period has passed. */
  show(done: number): void;
}

function createRing(): Ring {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('class', 'tm-ring');
  svg.setAttribute('viewBox', '0 0 32 32');
  svg.setAttribute('aria-hidden', 'true');
  const track = document.createElementNS(SVG_NS, 'circle');
  const bar = document.createElementNS(SVG_NS, 'circle');
  for (const circle of [track, bar]) {
    circle.setAttribute('cx', '16');
    circle.setAttribute('cy', '16');
    circle.setAttribute('r', String(RING_RADIUS));
    circle.setAttribute('fill', 'none');
    circle.setAttribute('stroke-width', '2.5');
  }
  track.setAttribute('class', 'tm-ring-track');
  bar.setAttribute('class', 'tm-ring-bar');
  bar.setAttribute('stroke-linecap', 'round');
  bar.setAttribute('transform', 'rotate(-90 16 16)');
  bar.setAttribute('stroke-dasharray', String(RING_LENGTH));
  svg.append(track, bar);
  return { svg, show: (done) => bar.setAttribute('stroke-dashoffset', String(ringOffsetFor(done))) };
}

/** Ticks `paint` while `active()` says the countdown is moving and the view is on screen. */
function createTicker(paint: () => void, shouldRun: () => boolean): { sync(): void; stop(): void } {
  let timer: ReturnType<typeof setInterval> | undefined;
  return {
    sync() {
      const run = shouldRun();
      if (run && timer === undefined) timer = setInterval(paint, 250);
      else if (!run && timer !== undefined) {
        clearInterval(timer);
        timer = undefined;
      }
    },
    stop() {
      clearInterval(timer);
      timer = undefined;
    },
  };
}

/**
 * The compact views of the timer. 'pill' is the timer on its own (ring, time, phase) and the one that shows the
 * completion alert; 'satellite' is the small ring-and-time pill that sits beside the player pill.
 */
function mountCompact(root: HTMLElement, { bridge, visibility }: WidgetContext, variant: 'pill' | 'satellite'): Disposer {
  const view = div(variant === 'pill' ? 'tmc' : 'tms');
  const ringBox = div('tm-ringbox', view);
  const ring = createRing();
  ringBox.append(ring.svg);
  const glyph = div('tm-glyph', ringBox);
  const textBox = variant === 'pill' ? div('tmc-text', view) : view;
  const time = div(variant === 'pill' ? 'tmc-time' : 'tms-time', textBox);
  const sub = variant === 'pill' ? div('tmc-sub', textBox) : undefined;
  root.replaceChildren(view);

  const store = getPomodoroStore(bridge);
  let latest: PomodoroSnapshot = store.snapshot;
  let shownPhase: PomodoroPhase | undefined;
  let visible = visibility?.isVisible() ?? true;
  let disposed = false;

  const paintTime = (): void => {
    const state = latest.state;
    if (!state || isAlerting(latest, performance.now())) return;
    const remaining = remainingNow(state, latest.receivedAt, performance.now());
    time.textContent = formatCountdown(remaining);
    ring.show(fractionDone(state.durationSeconds, remaining));
  };

  const ticker = createTicker(
    () => {
      if (visible) paintTime();
    },
    () => !disposed && visible && latest.state?.status === 'running',
  );

  const paint = (snapshot: PomodoroSnapshot): void => {
    if (disposed) return;
    latest = snapshot;
    const state = snapshot.state;
    const alert = isAlerting(snapshot, performance.now()) ? snapshot.alert : null;
    // During an alert the pill shows the period that is about to start, in its colour.
    const phase: PomodoroPhase = alert ? alert.next : (state?.phase ?? 'focus');

    view.style.setProperty('--phase', PHASE_COLOR[phase]);
    view.classList.toggle('tm-paused', state?.status === 'paused' && !alert);
    view.classList.toggle('tm-alert', alert !== null);
    if (shownPhase !== phase) {
      shownPhase = phase;
      glyph.replaceChildren(icon(phase === 'focus' ? ICONS.focus : ICONS.rest));
    }

    if (alert) {
      time.textContent = alertMessage(alert.finished);
      ring.show(0);
      if (sub) sub.textContent = `${phaseLabel(alert.finished)} complete`;
    } else if (state) {
      if (sub) sub.textContent = state.status === 'paused' ? 'Paused' : state.status === 'idle' ? 'Ready' : phaseLabel(state.phase);
      paintTime();
    }
    ticker.sync();
  };

  const stopWatchingVisibility = visibility?.subscribe((nowVisible) => {
    visible = nowVisible;
    ticker.sync();
    if (nowVisible) paintTime();
  });
  const unsubscribe = store.subscribe(paint);
  return () => {
    disposed = true;
    ticker.stop();
    stopWatchingVisibility?.();
    unsubscribe();
  };
}

/** A `- 25 +` control: a label, the value, and two buttons that stop at the limits. */
function createStepper(
  parent: HTMLElement,
  label: string,
  limits: { min: number; max: number; step: number },
  onStep: (direction: 1 | -1) => void,
): (value: number) => void {
  const group = div('tm-stepper', parent);
  span('tm-step-label', group).textContent = label;
  const less = button(`Shorter ${label.toLowerCase()}`, group, 'tm-step');
  less.append(icon(ICONS.minus));
  const value = span('tm-step-value', group);
  const more = button(`Longer ${label.toLowerCase()}`, group, 'tm-step');
  more.append(icon(ICONS.plus));
  span('tm-step-unit', group).textContent = 'min';
  less.addEventListener('click', () => onStep(-1));
  more.addEventListener('click', () => onStep(1));
  return (current) => {
    value.textContent = String(current);
    less.disabled = current <= limits.min;
    more.disabled = current >= limits.max;
  };
}

export const pomodoroWidget: Widget = {
  id: 'pomodoro',

  /** Runs on its own in the compact pill, or beside the player. It takes the pill while an alert shows. */
  compact: {
    label: 'timer',
    priority: 5,
    size: TIMER_PILL_SIZE,
    shapeSizes: { mini: SMALL_TIMER_SIZE },
    satellite: { size: SATELLITE_SIZE },
    observe: ({ bridge }, setActive) =>
      getPomodoroStore(bridge).subscribe((snapshot) => {
        const now = performance.now();
        setActive(isCompactActive(snapshot, now), { urgent: isAlerting(snapshot, now) });
      }),
  },

  renderCompact: (root, context) => mountCompact(root, context, 'pill'),

  renderSatellite: (root, context) => mountCompact(root, context, 'satellite'),

  renderExpanded(root, { bridge }) {
    const view = div('tm');

    // Row 1: the dial, what phase it is, and the buttons.
    const main = div('tm-main', view);
    const dial = div('tm-dial', main);
    const ring = createRing();
    dial.append(ring.svg);
    const dialTime = div('tm-dial-time', dial);
    const text = div('tm-text', main);
    const phaseEl = div('tm-phase', text);
    const statusEl = div('tm-status', text);
    const controls = div('tm-controls', main);
    const reset = button('Reset', controls);
    reset.append(icon(ICONS.reset));
    const startPause = button('Start', controls);
    startPause.classList.add('np-main');
    const skip = button('Skip to the next period', controls);
    skip.append(icon(ICONS.skip));

    // Row 2: lengths and the two switches.
    const settingsRow = div('tm-settings', view);
    const store = getPomodoroStore(bridge);
    const setWork = createStepper(settingsRow, 'Focus', SETTING_LIMITS.work, (direction) => {
      const current = store.snapshot.state?.settings.workMinutes;
      if (current !== undefined) store.configure({ workMinutes: stepMinutes(current, direction, SETTING_LIMITS.work) });
    });
    const setBreak = createStepper(settingsRow, 'Break', SETTING_LIMITS.break, (direction) => {
      const current = store.snapshot.state?.settings.breakMinutes;
      if (current !== undefined) store.configure({ breakMinutes: stepMinutes(current, direction, SETTING_LIMITS.break) });
    });
    const toggles = div('tm-toggles', settingsRow);
    const autoToggle = button('Start the next period automatically', toggles, 'tm-toggle');
    autoToggle.append(icon(ICONS.auto));
    const soundToggle = button('Chime when a period ends', toggles, 'tm-toggle');

    root.replaceChildren(view);

    let latest: PomodoroSnapshot = store.snapshot;
    let disposed = false;

    const paintTime = (): void => {
      const state = latest.state;
      if (!state) {
        dialTime.textContent = '';
        ring.show(0);
        return;
      }
      const remaining = remainingNow(state, latest.receivedAt, performance.now());
      dialTime.textContent = formatCountdown(remaining);
      ring.show(fractionDone(state.durationSeconds, remaining));
    };
    const ticker = createTicker(paintTime, () => !disposed && latest.state?.status === 'running');

    const paint = (snapshot: PomodoroSnapshot): void => {
      if (disposed) return;
      latest = snapshot;
      const state = snapshot.state;
      const alert = isAlerting(snapshot, performance.now()) ? snapshot.alert : null;
      const phase: PomodoroPhase = state?.phase ?? 'focus';

      view.style.setProperty('--phase', PHASE_COLOR[phase]);
      view.classList.toggle('tm-paused', state?.status === 'paused');
      view.classList.toggle('tm-alert', alert !== null);
      phaseEl.textContent = alert ? alertMessage(alert.finished) : phaseLabel(phase);
      statusEl.textContent = state ? statusText(state) : 'Connecting…';

      const running = state?.status === 'running';
      startPause.replaceChildren(icon(running ? ICONS.pause : ICONS.play));
      const startLabel = running ? 'Pause' : state?.status === 'paused' ? 'Resume' : 'Start';
      startPause.title = startLabel;
      startPause.setAttribute('aria-label', startLabel);
      startPause.disabled = state === null;
      reset.disabled = state === null || (state.status === 'idle' && state.phase === 'focus' && state.completedFocusSessions === 0);
      skip.disabled = state === null;

      if (state) {
        setWork(state.settings.workMinutes);
        setBreak(state.settings.breakMinutes);
        autoToggle.classList.toggle('on', state.settings.autoStartNext);
        autoToggle.setAttribute('aria-pressed', String(state.settings.autoStartNext));
        soundToggle.classList.toggle('on', state.settings.sound);
        soundToggle.setAttribute('aria-pressed', String(state.settings.sound));
        soundToggle.replaceChildren(icon(state.settings.sound ? ICONS.bell : ICONS.bellOff));
      }
      paintTime();
      ticker.sync();
    };

    startPause.addEventListener('click', () => store.command(latest.state?.status === 'running' ? 'pause' : 'start'));
    reset.addEventListener('click', () => store.command('reset'));
    skip.addEventListener('click', () => store.command('skip'));
    autoToggle.addEventListener('click', () => {
      const settings = latest.state?.settings;
      if (settings) store.configure({ autoStartNext: !settings.autoStartNext });
    });
    soundToggle.addEventListener('click', () => {
      const settings = latest.state?.settings;
      if (settings) store.configure({ sound: !settings.sound });
    });

    const unsubscribe = store.subscribe(paint);
    return () => {
      disposed = true;
      ticker.stop();
      unsubscribe();
    };
  },
};

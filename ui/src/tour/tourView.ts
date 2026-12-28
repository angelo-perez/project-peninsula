import type { Bridge } from '../bridge';
import { button, div, span } from '../dom';
import type { Size } from '../layout';
import { WHEEL_COOLDOWN_MS, wheelPixels, wheelStep } from '../pager';
import { patchSettings } from '../settingsWriter';
import { getShortcutsStore } from '../shortcuts/shortcutsStore';
import type { Disposer } from '../widgets/types';
import { TOUR_STEPS, tourKeys, tourText, type TourStep, type TourText } from './tour';

/** The closed pill while the tour runs. Keep in sync with `.tour-pill` in styles.css. */
export const TOUR_PILL: Size = { width: 250, height: 38 };

/** Draws the step's texts now and again when the shortcuts they name are known or change. */
function withTexts(bridge: Bridge, step: TourStep, draw: (text: TourText) => void): Disposer {
  return getShortcutsStore(bridge).subscribe((state) => draw(tourText(step, tourKeys(state))));
}

export function renderTourPill(root: HTMLElement, bridge: Bridge, step: TourStep): Disposer {
  const view = div('tour-pill');
  const title = div('tour-pill-title', view);
  const sub = div('tour-pill-sub', view);
  root.replaceChildren(view);
  return withTexts(bridge, step, ({ pill }) => {
    title.textContent = pill.title;
    sub.textContent = pill.sub;
  });
}

export interface TourCardContext {
  bridge: Bridge;
  step: TourStep;
  /** The wheel was turned on the card. */
  scrolled(): void;
  next(): void;
  skip(): void;
}

/** One of the last card's switches: a yes-or-no setting, read from the host and saved as soon as it is flipped. */
function settingSwitch(parent: HTMLElement, bridge: Bridge, key: string, label: string, alive: () => boolean): void {
  const row = div('set-row', parent);
  const toggle = button(label, row, 'set-switch');
  toggle.setAttribute('role', 'switch');
  toggle.setAttribute('aria-checked', 'false');
  toggle.append(span('set-knob'));
  span('set-name', row).textContent = label;

  let on = false;
  let touched = false;
  const draw = (): void => toggle.setAttribute('aria-checked', String(on));
  toggle.addEventListener('click', () => {
    on = !on;
    touched = true;
    draw();
    void patchSettings(bridge, { [key]: on });
  });
  bridge
    .request<Record<string, unknown>>('settings.get')
    .then((settings) => {
      if (!alive() || touched) return;
      on = settings[key] === true;
      draw();
    })
    .catch((error: unknown) => console.error('Reading settings failed', error));
}

export function renderTourCard(root: HTMLElement, context: TourCardContext): Disposer {
  const { bridge, step } = context;
  let disposed = false;

  const view = div('tour-card');
  const head = div('set-head', view);
  const title = span('set-title', head);
  span('set-hint', head).textContent = `Step ${TOUR_STEPS.indexOf(step) + 1} of ${TOUR_STEPS.length}`;
  const body = div('tour-body', view);

  if (step === 'done') {
    const choices = div('tour-choices', view);
    settingSwitch(choices, bridge, 'startWithWindows', 'Start with Windows', () => !disposed);
    settingSwitch(choices, bridge, 'checkForUpdates', 'Check for updates', () => !disposed);
  }

  const actions = div('upd-actions', view);
  if (step !== 'done') {
    const skip = button('Skip tour', actions, 'upd-button');
    skip.textContent = 'Skip tour';
    skip.addEventListener('click', () => context.skip());
  }
  const nextLabel = step === 'done' ? 'Done' : 'Next';
  const next = button(nextLabel, actions, 'upd-button primary');
  next.textContent = nextLabel;
  next.addEventListener('click', () => context.next());

  // Turning the wheel is itself the step on the scroll card; on the others it does nothing.
  let buildup = 0;
  let lockedUntil = performance.now() + WHEEL_COOLDOWN_MS; // the momentum of an earlier scroll must not count
  view.addEventListener(
    'wheel',
    (event) => {
      event.preventDefault();
      const now = performance.now();
      if (now < lockedUntil) return;
      const moved = wheelStep(buildup, wheelPixels(event.deltaY, event.deltaMode, view.clientHeight));
      buildup = moved.accumulated;
      if (moved.step === 0) return;
      lockedUntil = now + WHEEL_COOLDOWN_MS;
      context.scrolled();
    },
    { passive: false },
  );

  root.replaceChildren(view);
  const stop = withTexts(bridge, step, ({ card }) => {
    title.textContent = card.title;
    body.textContent = card.body;
  });
  return () => {
    disposed = true;
    stop();
    view.remove();
  };
}

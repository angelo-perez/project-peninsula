import type { ShortcutsState } from '../shortcuts/shortcutsView';

/**
 * The welcome tour's steps and texts, without a DOM so they can be tested. Each step waits for the user to use one of
 * the island's controls; the island turns what the host reports into events and feeds them here.
 */
export const TOUR_STEPS = ['open', 'scroll', 'close', 'drag', 'hideShow', 'done'] as const;

export type TourStep = (typeof TOUR_STEPS)[number];

export interface TourState {
  step: TourStep;
  /** On the hide-and-show step: the island has been hidden and is waited for to come back. */
  hidden: boolean;
}

/**
 * `opened` and `closed`: the panel. `scrolled`: the wheel on the step's card. `dropped`: the end of a drag. `hidden` and
 * `shown`: the whole island. `next` and `skip`: the card's buttons, for someone who cannot do the step.
 */
export type TourEvent = 'opened' | 'scrolled' | 'closed' | 'dropped' | 'hidden' | 'shown' | 'next' | 'skip';

/** What each step is waiting for. The last one only ends with its Done button, which sends `next`. */
const WAITS_FOR: Record<TourStep, TourEvent | undefined> = {
  open: 'opened',
  scroll: 'scrolled',
  close: 'closed',
  drag: 'dropped',
  hideShow: 'shown',
  done: undefined,
};

export function startTour(): TourState {
  return { step: 'open', hidden: false };
}

/** The tour after `event`; the same object when the event does not matter here, null when the tour is over. */
export function advanceTour(state: TourState, event: TourEvent): TourState | null {
  if (event === 'skip') return null;
  if (state.step === 'hideShow' && event === 'hidden') return { ...state, hidden: true };
  // The island only counts as shown again if this step saw it go.
  const done = event === 'next' || (event === WAITS_FOR[state.step] && (event !== 'shown' || state.hidden));
  if (!done) return state;
  const following = TOUR_STEPS[TOUR_STEPS.indexOf(state.step) + 1];
  return following ? { step: following, hidden: false } : null;
}

/** The shortcuts that work right now; undefined for one that is not set or could not be registered. */
export interface TourKeys {
  expand?: string;
  visibility?: string;
}

export function tourKeys(state: ShortcutsState | null): TourKeys {
  const working = (id: string): string | undefined =>
    state?.items.find((item) => item.id === id && item.status === 'active')?.binding ?? undefined;
  return { expand: working('toggleExpanded'), visibility: working('toggleVisibility') };
}

export interface TourText {
  /** The closed pill: two short lines. */
  pill: { title: string; sub: string };
  /** The panel. */
  card: { title: string; body: string };
}

export function tourText(step: TourStep, keys: TourKeys): TourText {
  const openHint = keys.expand ? `or press ${keys.expand}` : 'on this pill';
  const resume = { title: 'Middle-click me to go on', sub: openHint };
  switch (step) {
    case 'open':
      return {
        pill: { title: 'Hi! Middle-click me', sub: openHint },
        card: { title: 'Welcome to Peninsula', body: 'A middle click on the pill opens and closes this panel.' },
      };
    case 'scroll':
      return {
        pill: resume,
        card: { title: 'Scroll down to go on', body: 'Turn the mouse wheel over this panel. That is how you change pages.' },
      };
    case 'close':
      return {
        pill: resume,
        card: { title: 'Now click anywhere else', body: 'A click outside the panel closes it. Other clicks pass straight through me.' },
      };
    case 'drag':
      return {
        pill: { title: 'Hold the middle button, drag me', sub: 'let go near a corner or a middle' },
        card: { title: 'Move me', body: 'Close this, then hold the middle button on the pill and drag it to a corner or a middle.' },
      };
    case 'hideShow':
      return {
        pill: keys.visibility
          ? { title: `Press ${keys.visibility} twice`, sub: 'once to hide me, again to show me' }
          : { title: 'Hide me from the tray icon', sub: 'then show me again' },
        card: {
          title: 'Hide and show',
          body: keys.visibility
            ? `Press ${keys.visibility} to hide me and again to bring me back. The tray icon does it too.`
            : 'Right-click the tray icon and choose Hide / Show island, twice.',
        },
      };
    case 'done':
      return {
        pill: { title: 'Middle-click me to finish', sub: openHint },
        card: { title: "You're set!", body: 'The Help page has all this if you forget.' },
      };
  }
}

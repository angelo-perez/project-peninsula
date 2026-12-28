import { describe, expect, it } from 'vitest';
import { advanceTour, startTour, TOUR_STEPS, tourText, type TourEvent, type TourState } from './tour';

const run = (events: TourEvent[], from: TourState = startTour()): TourState | null =>
  events.reduce<TourState | null>((state, event) => (state ? advanceTour(state, event) : null), from);

describe('advanceTour', () => {
  it('walks every step as the user does what it asks', () => {
    expect(run(['opened'])?.step).toBe('scroll');
    expect(run(['opened', 'scrolled'])?.step).toBe('close');
    expect(run(['opened', 'scrolled', 'closed'])?.step).toBe('drag');
    expect(run(['opened', 'scrolled', 'closed', 'dropped'])?.step).toBe('hideShow');
    expect(run(['opened', 'scrolled', 'closed', 'dropped', 'hidden', 'shown'])?.step).toBe('done');
    expect(run(['opened', 'scrolled', 'closed', 'dropped', 'hidden', 'shown', 'next'])).toBeNull();
  });

  it('ignores what the step is not waiting for', () => {
    const state = startTour();
    for (const event of ['scrolled', 'closed', 'dropped', 'hidden', 'shown'] as const) {
      expect(advanceTour(state, event)).toBe(state);
    }
  });

  it('counts the island as shown again only after it was hidden', () => {
    const state: TourState = { step: 'hideShow', hidden: false };
    expect(advanceTour(state, 'shown')).toBe(state);
  });

  it('moves on with Next and ends with Skip, from any step', () => {
    TOUR_STEPS.forEach((step, index) => {
      const state: TourState = { step, hidden: false };
      expect(advanceTour(state, 'next')?.step).toBe(TOUR_STEPS[index + 1]);
      expect(advanceTour(state, 'skip')).toBeNull();
    });
  });
});

describe('tourText', () => {
  it('names the shortcuts that work', () => {
    expect(tourText('open', { expand: 'Win+Alt+O' }).pill.sub).toBe('or press Win+Alt+O');
    expect(tourText('hideShow', { visibility: 'Win+Alt+P' }).pill.title).toBe('Press Win+Alt+P twice');
  });

  it('points elsewhere when a shortcut is not set', () => {
    expect(tourText('open', {}).pill.sub).toBe('on this pill');
    expect(tourText('hideShow', {}).card.body).toContain('tray icon');
  });
});

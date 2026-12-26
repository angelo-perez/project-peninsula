import { describe, expect, it } from 'vitest';
import { canScrollFurther, clampPage, landingPage, pageFromScroll, WHEEL_THRESHOLD, wheelPixels, wheelStep } from './pager';

describe('pageFromScroll', () => {
  it('maps a scroll position to the nearest page', () => {
    expect(pageFromScroll(0, 150, 4)).toBe(0);
    expect(pageFromScroll(70, 150, 4)).toBe(0);
    expect(pageFromScroll(80, 150, 4)).toBe(1);
    expect(pageFromScroll(300, 150, 4)).toBe(2);
  });

  it('stays inside the pages and survives an unmeasured page', () => {
    expect(pageFromScroll(9999, 150, 4)).toBe(3);
    expect(pageFromScroll(-20, 150, 4)).toBe(0);
    expect(pageFromScroll(100, 0, 4)).toBe(0);
  });
});

describe('clampPage', () => {
  it('keeps the page within range', () => {
    expect(clampPage(-1, 3)).toBe(0);
    expect(clampPage(5, 3)).toBe(2);
    expect(clampPage(1.4, 3)).toBe(1);
  });
});

describe('wheelPixels', () => {
  it('reads pixels, lines and pages', () => {
    expect(wheelPixels(100, 0, 150)).toBe(100);
    expect(wheelPixels(3, 1, 150)).toBe(48);
    expect(wheelPixels(1, 2, 150)).toBe(150);
  });
});

describe('wheelStep', () => {
  it('moves one page once the wheel passes the threshold', () => {
    expect(wheelStep(0, WHEEL_THRESHOLD)).toEqual({ accumulated: 0, step: 1 });
    expect(wheelStep(0, -WHEEL_THRESHOLD)).toEqual({ accumulated: 0, step: -1 });
  });

  it('adds up small movements, as a touchpad sends them', () => {
    let state = { accumulated: 0, step: 0 as -1 | 0 | 1 };
    const steps: Array<-1 | 0 | 1> = [];
    for (let i = 0; i < 5; i += 1) {
      state = wheelStep(state.accumulated, 12);
      steps.push(state.step);
    }
    expect(steps).toEqual([0, 0, 0, 1, 0]); // 12, 24, 36, 48 -> page; then starts over at 12
  });

  it('drops what was built up when the direction changes', () => {
    expect(wheelStep(30, -10)).toEqual({ accumulated: -10, step: 0 });
  });
});

describe('landingPage', () => {
  const ids = ['nowplaying', 'pomodoro', 'clock'];

  it('opens on the page of the widget that owns the compact pill', () => {
    expect(landingPage(ids, 'pomodoro')).toBe(1);
    expect(landingPage(ids, 'clock')).toBe(2);
  });

  it('opens on the first page when there is no owner or it has no page', () => {
    expect(landingPage(ids, undefined)).toBe(0);
    expect(landingPage(ids, 'ghost')).toBe(0);
  });
});

describe('canScrollFurther', () => {
  // A list 110 px tall with 216 px of rows.
  it('lets the list scroll down until its last row', () => {
    expect(canScrollFurther(0, 110, 216, 40)).toBe(true);
    expect(canScrollFurther(104, 110, 216, 40)).toBe(true);
    expect(canScrollFurther(105, 110, 216, 40)).toBe(false); // within 1 px of the end counts as the end
    expect(canScrollFurther(106, 110, 216, 40)).toBe(false);
  });

  it('lets the list scroll up until its first row', () => {
    expect(canScrollFurther(50, 110, 216, -40)).toBe(true);
    expect(canScrollFurther(0, 110, 216, -40)).toBe(false);
  });

  it('leaves the page to the pager when the list does not overflow or the wheel does not move', () => {
    expect(canScrollFurther(0, 110, 110, 40)).toBe(false);
    expect(canScrollFurther(50, 110, 216, 0)).toBe(false);
  });
});

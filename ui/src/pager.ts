/**
 * Pure helpers for the expanded island's pages (one page per widget, plus Settings), so the rules are testable
 * without a DOM. The island does the scrolling; these decide where.
 */

/** Wheel movement (CSS pixels) that has to build up before the pager moves one page. */
export const WHEEL_THRESHOLD = 40;
/** After a page change the wheel is ignored for this long, so a wheel's momentum cannot skip pages. */
export const WHEEL_COOLDOWN_MS = 380;

/** The id of the Settings page, which is not a widget. */
export const SETTINGS_PAGE = 'settings';
/** The id of the Updates page, after Settings. */
export const UPDATES_PAGE = 'updates';

/** Keeps a page number inside the pages that exist. */
export function clampPage(index: number, count: number): number {
  return Math.max(0, Math.min(Math.round(index), count - 1));
}

/** Which page a scroll position shows (the nearest one while it is between two). */
export function pageFromScroll(scrollTop: number, pageHeight: number, count: number): number {
  return pageHeight > 0 ? clampPage(scrollTop / pageHeight, count) : 0;
}

/** Wheel deltas arrive in pixels, lines or pages; one line counts as 16 px and a page as the whole page. */
export function wheelPixels(deltaY: number, deltaMode: number, pageHeight: number): number {
  if (deltaMode === 1) return deltaY * 16;
  if (deltaMode === 2) return deltaY * pageHeight;
  return deltaY;
}

/**
 * Adds a wheel movement to what has built up. Once it passes the threshold the pager moves one page (`step` is -1
 * or 1) and the buildup starts over; a change of direction discards what was built up the other way.
 */
export function wheelStep(
  accumulated: number,
  delta: number,
  threshold = WHEEL_THRESHOLD,
): { accumulated: number; step: -1 | 0 | 1 } {
  const total = Math.sign(accumulated) === Math.sign(delta) ? accumulated + delta : delta;
  if (total >= threshold) return { accumulated: 0, step: 1 };
  if (total <= -threshold) return { accumulated: 0, step: -1 };
  return { accumulated: total, step: 0 };
}

/** How long the wheel is ignored by the pager after a list inside a page used it, so the list's momentum cannot turn the page. */
export const INNER_SCROLL_HOLD_MS = 250;

/** The scroll measurements of an element, as the DOM reports them. */
export interface ScrollMetrics {
  scrollTop: number;
  scrollHeight: number;
  clientHeight: number;
}

/**
 * Whether a list inside a page can still move in the direction of a wheel turn (`deltaY` positive is down). When it
 * can, the wheel scrolls the list; at its first or last row the wheel turns the page as usual.
 */
export function canScrollFurther(element: ScrollMetrics, deltaY: number): boolean {
  if (deltaY < 0) return element.scrollTop > 0;
  if (deltaY > 0) return element.scrollTop + element.clientHeight < element.scrollHeight - 1;
  return false;
}

/**
 * The page the island opens on: the one of the widget that owns the compact pill (so what you see matches what you
 * just opened: music playing opens the player, a running timer opens the timer), else the first page.
 */
export function landingPage(pageIds: readonly string[], compactOwner: string | undefined): number {
  const index = compactOwner === undefined ? -1 : pageIds.indexOf(compactOwner);
  return index >= 0 ? index : 0;
}

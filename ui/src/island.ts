import { applyAppearance, readAppearance, type Appearance } from './appearance/appearance';
import type { Bridge } from './bridge';
import type { CompactPins } from './compactPins';
import { compactPillSize, pillShape, type Claim, type PillShape } from './compactSize';
import { button, icon } from './dom';
import { PAGE_HEIGHT, SATELLITE_GAP, SIZES, TRANSITION_MS, type IslandState, type Size } from './layout';
import {
  APPEARANCE_PAGE,
  canScrollFurther,
  clampPage,
  HELP_PAGE,
  landingPage,
  pageFromScroll,
  SETTINGS_PAGE,
  SHORTCUTS_PAGE,
  UPDATES_PAGE,
  WHEEL_COOLDOWN_MS,
  wheelPixels,
  wheelStep,
} from './pager';
import { patchSettings } from './settingsWriter';
import { applyPlacement } from './placement/placement';
import { renderAppearancePage } from './settings/appearancePage';
import { renderHelpPage } from './settings/helpPage';
import { renderSettingsPage } from './settings/settingsPage';
import { renderShortcutsPage } from './shortcuts/shortcutsPage';
import { renderUpdatesPage } from './settings/updatesPage';
import { advanceTour, startTour, type TourEvent, type TourState } from './tour/tour';
import { renderTourCard, renderTourPill, TOUR_PILL } from './tour/tourView';
import { getUpdateStore } from './updates/updateStore';
import { sameWidgets, type WidgetInfo } from './settings/widgetList';
import { pickCompactLayout, resolveWidgets, type CompactLayout } from './widgets/registry';
import type { Disposer, PillShapeSource, Visibility, Widget } from './widgets/types';

/** How long a widget that stopped being active keeps the compact pill, so quick flapping does not make it jump. */
const COMPACT_RELEASE_DELAY_MS = 1000;
/** Fade-out time of the old compact view before the new one is mounted (see `.compact.swapping`). */
const COMPACT_SWAP_MS = 120;

const PIN_ICON =
  'M16 9V4h1c.55 0 1-.45 1-1s-.45-1-1-1H7c-.55 0-1 .45-1 1s.45 1 1 1h1v5c0 1.66-1.34 3-3 3v2h5.97v7l1 1 1-1v-7H19v-2c-1.66 0-3-1.34-3-3z';
const GEAR_ICON =
  'M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58c.18-.14.23-.41.12-.61l-1.92-3.32c-.12-.22-.37-.29-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54c-.04-.24-.24-.41-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58c-.18.14-.23.41-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z';

/** A circle with a down arrow (Material "downloading"). */
const UPDATE_ICON =
  'M12 2C6.49 2 2 6.49 2 12s4.49 10 10 10 10-4.49 10-10S17.51 2 12 2zm0 18c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.55-13h-1.5v5.19L8.8 10.94l-1.06 1.06L12 16.26l4.26-4.26-1.06-1.06-2.25 2.25V7z';

/** A question mark in a circle (Material "help_outline"). */
const HELP_ICON =
  'M11 18h2v-2h-2v2zm1-16C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm0 18c-4.41 0-8-3.59-8-8s3.59-8 8-8 8 3.59 8 8-3.59 8-8 8zm0-14c-2.21 0-4 1.79-4 4h2c0-1.1.9-2 2-2s2 .9 2 2c0 2-3 1.75-3 5h2c0-2.25 3-2.5 3-5 0-2.21-1.79-4-4-4z';

/** A keyboard (Material "keyboard"). */
const KEYBOARD_ICON =
  'M20 5H4c-1.1 0-1.99.9-1.99 2L2 17c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2zm-9 3h2v2h-2V8zm0 3h2v2h-2v-2zM8 8h2v2H8V8zm0 3h2v2H8v-2zm-1 2H5v-2h2v2zm0-3H5V8h2v2zm9 7H8v-2h8v2zm0-4h-2v-2h2v2zm0-3h-2V8h2v2zm3 3h-2v-2h2v2zm0-3h-2V8h2v2z';

/** A painter's palette (Material "palette"). */
const PALETTE_ICON =
  'M12 3c-4.97 0-9 4.03-9 9s4.03 9 9 9c.83 0 1.5-.67 1.5-1.5 0-.39-.15-.74-.39-1.01-.23-.26-.38-.61-.38-.99 0-.83.67-1.5 1.5-1.5H16c2.76 0 5-2.24 5-5 0-4.42-4.03-8-9-8zm-5.5 9c-.83 0-1.5-.67-1.5-1.5S5.67 9 6.5 9 8 9.67 8 10.5 7.33 12 6.5 12zm3-4C8.67 8 8 7.33 8 6.5S8.67 5 9.5 5s1.5.67 1.5 1.5S10.33 8 9.5 8zm5 0c-.83 0-1.5-.67-1.5-1.5S13.67 5 14.5 5s1.5.67 1.5 1.5S15.33 8 14.5 8zm3 4c-.83 0-1.5-.67-1.5-1.5S16.67 9 17.5 9s1.5.67 1.5 1.5-.67 1.5-1.5 1.5z';

/** The dots of the pages that are not widgets show an icon instead of a dot. */
const ICONS: Record<string, string | undefined> = {
  [SETTINGS_PAGE]: GEAR_ICON,
  [APPEARANCE_PAGE]: PALETTE_ICON,
  [SHORTCUTS_PAGE]: KEYBOARD_ICON,
  [UPDATES_PAGE]: UPDATE_ICON,
  [HELP_PAGE]: HELP_ICON,
};

/** After the list inside a page scrolled, the wheel cannot turn the page for this long, so its momentum cannot flip the page at the end. */
const LIST_SCROLL_LOCK_MS = 250;

/** One page of the expanded island: a widget's, or Settings. */
interface Page {
  id: string;
  label: string;
}

/**
 * Owns the island's state machine and the lifecycle of widget views.
 *
 * Input model (see docs/ARCHITECTURE.md, ADR-7): the island is click-through, so it never reacts to
 * hover or ordinary clicks. The host watches for a middle click on the island and sends
 * `host.toggleRequested`; while expanded, a click anywhere else sends `host.dismissRequested`.
 *
 * Compact pill (ADR-9, ADR-12): the widgets the user pinned to it that have something to show (a playing track, a
 * running timer) take it over; the first widget (the clock) is the fallback. One widget owns the pill and a second
 * can sit beside it as a small "satellite" pill; the pair is centred as one group and the pill's size follows it.
 *
 * Sizing (ADR-5): the host window is sized once to the expanded island and never resizes; `island.setSize`
 * only reports the size of what is showing (pill plus satellite) so the host knows where it is. Growing reports
 * first, then animates; shrinking animates first, then reports.
 */
export class Island {
  private state: IslandState = 'compact';
  private size: Size = SIZES.compact;
  private readonly stage = el('div', 'stage');
  private readonly compactEl = el('div', 'compact');
  private readonly expandedEl = el('div', 'expanded');
  private readonly pill = el('div', 'island');
  private readonly satelliteEl = el('div', 'satellite');
  private compactDisposers: Disposer[] = [];
  private satelliteDisposers: Disposer[] = [];
  private expandedDisposers: Disposer[] = [];
  private observerDisposers: Disposer[] = [];
  private readonly active = new Map<string, Claim>();
  private readonly pinButtons = new Map<string, HTMLButtonElement>();
  private layout: CompactLayout = { main: undefined, satellite: undefined };
  private releaseTimer: ReturnType<typeof setTimeout> | undefined;
  private swapTimer: ReturnType<typeof setTimeout> | undefined;
  private shrinkTimer: ReturnType<typeof setTimeout> | undefined;
  private satelliteTimer: ReturnType<typeof setTimeout> | undefined;
  private fullscreen = false;
  private appearance: Appearance = readAppearance(undefined);
  private readonly visibilityListeners = new Set<(visible: boolean) => void>();
  private compactVisible = true;
  private readonly stopWatchingPins: () => void;
  private readonly stopListening: Array<() => void> = [];

  // The expanded island's pages (see `mountExpanded`): the scroll container, its dots and which page shows.
  private pages: Page[] = [];
  private pagerEl: HTMLElement | undefined;
  private dotButtons: HTMLButtonElement[] = [];
  private currentPage = 0;
  private scrollFrame: number | undefined;
  private wheelBuildup = 0;
  private wheelLockedUntil = 0;
  /** Set when something (the tray) asks for a page while the island is closed: the next opening lands there. */
  private landOn: string | undefined;
  /** Set when a shortcut asks to turn the page while the island is closed: the next opening moves this many pages from where it lands. */
  private landDelta = 0;

  /** The welcome tour, while it runs: it takes the closed pill and the panel (see tour/tour.ts). */
  private tour: TourState | undefined;

  /** Handed to compact views so they can pause work while the pill is not showing. */
  private readonly compactVisibility: Visibility = {
    isVisible: () => this.compactVisible,
    subscribe: (listener) => {
      this.visibilityListeners.add(listener);
      return () => {
        this.visibilityListeners.delete(listener);
      };
    },
  };

  private readonly shapeListeners = new Set<(shape: PillShape) => void>();
  private shownShape: PillShape = 'full';
  /** Handed to compact views: the layout the pill has right now. */
  private readonly compactShape: PillShapeSource = {
    get: () => this.shownShape,
    subscribe: (listener) => {
      this.shapeListeners.add(listener);
      return () => {
        this.shapeListeners.delete(listener);
      };
    },
  };

  constructor(
    private readonly root: HTMLElement,
    private readonly bridge: Bridge,
    private widgets: readonly Widget[],
    private readonly catalog: readonly WidgetInfo[],
    private readonly hideOnFullscreen: boolean,
    private readonly pins: CompactPins,
  ) {
    this.pill.append(this.compactEl, this.expandedEl);
    this.satelliteEl.dataset.shown = 'false';
    this.stage.append(this.pill, this.satelliteEl);
    this.root.replaceChildren(this.stage);

    this.stopListening.push(this.bridge.on('placement.changed', (payload) => applyPlacement(this.stage, payload)));

    this.stopListening.push(
      this.bridge.on('host.toggleRequested', () => this.toggle()),
      this.bridge.on('host.dismissRequested', () => this.dismiss()),
      // The welcome tour: the tray's "Show tour", and the controls only the host sees being used.
      this.bridge.on('host.openTour', () => this.restartTour()),
      this.bridge.on('host.islandDropped', () => this.tourEvent('dropped')),
      this.bridge.on('host.visibilityChanged', (payload) => {
        this.tourEvent((payload as { visible?: unknown } | undefined)?.visible === false ? 'hidden' : 'shown');
      }),
      this.bridge.on('host.openSettings', () => this.openPage(SETTINGS_PAGE)),
      this.bridge.on('host.openUpdates', () => this.openPage(UPDATES_PAGE)),
      // Keyboard shortcuts (the host reads them and sends these): jump to a widget's page, or turn the page.
      this.bridge.on('host.openPage', (payload) => {
        const id = (payload as { id?: unknown } | undefined)?.id;
        if (typeof id === 'string') this.openPage(id);
      }),
      this.bridge.on('host.pageRequested', (payload) => {
        const delta = (payload as { delta?: unknown } | undefined)?.delta;
        if (delta === 1 || delta === -1) this.turnPage(delta);
      }),
      this.bridge.on('host.fullscreenChanged', (payload) => {
        this.fullscreen = (payload as { active?: boolean } | undefined)?.active === true;
        void this.go(this.restingState());
      }),
    );

    // A pin the user just flipped applies at once, with none of the grace period given to flapping sources.
    this.stopWatchingPins = this.pins.subscribe(() => {
      this.refreshPins();
      this.reselectCompact(true);
    });

    // Inside the real host a middle click is swallowed before it reaches the page, so this only
    // matters in a plain browser (`npm run dev`), where it stands in for the host's gesture.
    this.stage.addEventListener('auxclick', (event) => {
      if (event.button === 1) this.toggle();
    });
  }

  async start(): Promise<void> {
    this.layout = this.computeLayout();

    // The host only ever grows its window, so announce the largest size first: the window is then sized
    // once and never resizes while the pill animates (resizing a transparent window flickers).
    applyPlacement(this.stage, await this.bridge.request('placement.getState'));
    const settings = await this.bridge.request<{ appearance?: unknown; tourSeen?: unknown }>('settings.get');
    if (settings.tourSeen !== true) this.tour = startTour();
    this.appearance = readAppearance(settings.appearance);
    applyAppearance(this.stage, this.appearance);
    this.size = this.sizeOf('compact');
    await this.bridge.request('island.setSize', SIZES.expanded);
    await this.bridge.request('island.setSize', this.size);
    this.apply('compact');
    this.mountCompact();
    this.mountSatellite();
    this.observeCompactWidgets();
  }

  /** Opens the island on one of its pages (the tray's "Settings..." and "Check for updates..."), or goes there if it is open. */
  private openPage(id: string): void {
    if (this.state === 'expanded') {
      const index = this.pages.findIndex((page) => page.id === id);
      if (index >= 0) this.goToPage(index); // a widget that is switched off has no page: stay where we are
      return;
    }
    this.landOn = id;
    void this.go('expanded');
  }

  /** The page-turning shortcuts: moves one page, opening the island first (on its usual page) if it is closed. */
  private turnPage(delta: -1 | 1): void {
    if (this.state === 'expanded') {
      this.goToPage(this.currentPage + delta);
      return;
    }
    this.landDelta = delta;
    void this.go('expanded');
  }

  private computeLayout(): CompactLayout {
    return pickCompactLayout(this.widgets, this.active, this.pins.ids);
  }

  /** The pill alone: the compact size depends on which widget owns it, and on the layout. */
  private pillSize(state: IslandState): Size {
    if (state !== 'compact') return SIZES[state];
    return this.tour ? TOUR_PILL : compactPillSize(this.layout.main?.compact, this.wantedShape());
  }

  /** The layout the closed pill should have right now (see compactSize.ts). */
  private wantedShape(): PillShape {
    if (this.tour) return 'full';
    const owner = this.layout.main;
    return pillShape(this.appearance.pill, owner && this.active.get(owner.id));
  }

  private applyShape(): void {
    const shape = this.wantedShape();
    this.pill.dataset.pill = shape;
    if (shape === this.shownShape) return;
    this.shownShape = shape;
    this.shapeListeners.forEach((listener) => listener(shape));
  }

  /** The small pill beside the main one, when there is one (compact only). */
  private satelliteSize(state: IslandState): Size | undefined {
    return state === 'compact' && !this.tour ? this.layout.satellite?.compact?.satellite?.size : undefined;
  }

  /** What the host is told: the pill, plus the satellite and the gap when one is showing. */
  private sizeOf(state: IslandState): Size {
    const pill = this.pillSize(state);
    const satellite = this.satelliteSize(state);
    if (!satellite) return pill;
    return { width: pill.width + SATELLITE_GAP + satellite.width, height: Math.max(pill.height, satellite.height) };
  }

  /** The state the island rests in when nobody has opened it. */
  private restingState(): IslandState {
    return this.fullscreen && this.hideOnFullscreen ? 'tucked' : 'compact';
  }

  private toggle(): void {
    void this.go(this.state === 'expanded' ? this.restingState() : 'expanded');
  }

  private dismiss(): void {
    if (this.state !== 'expanded') return;
    this.tourEvent('closed');
    void this.go(this.restingState());
  }

  /** Something the tour may be waiting for happened. */
  private tourEvent(event: TourEvent): void {
    const before = this.tour;
    if (!before) return;
    const after = advanceTour(before, event);
    if (!after) {
      this.endTour();
      return;
    }
    this.tour = after;
    if (after.step === before.step) return;
    this.refreshTour();
    // The last card has things to click, so the panel opens by itself.
    if (after.step === 'done' && this.restingState() === 'compact') void this.go('expanded');
  }

  /** Draws the tour's current step: the closed pill's text and, when the panel is open, its card. */
  private refreshTour(): void {
    clearTimeout(this.swapTimer);
    this.compactEl.classList.remove('swapping');
    this.mountCompact();
    this.mountSatellite();
    if (this.state === 'expanded') {
      this.unmountExpanded();
      this.mountExpanded();
    }
  }

  /** Done or skipped: remember that, and give the island back to the widgets. */
  private endTour(): void {
    this.tour = undefined;
    void patchSettings(this.bridge, { tourSeen: true });
    this.mountCompact();
    this.mountSatellite();
    if (this.state === 'expanded') void this.go(this.restingState());
    else void this.present(this.state);
  }

  /** Starts the tour over (the tray and the Help page), from the closed pill. */
  private restartTour(): void {
    this.tour = startTour();
    // Close first (`go` folds the panel at once), so the first card does not flash up in an open one.
    void (this.state === 'expanded' ? this.go(this.restingState()) : this.present(this.state));
    this.refreshTour();
  }

  private async go(next: IslandState): Promise<void> {
    if (next === this.state) return;
    const previous = this.state;
    this.state = next;

    // Stop accepting clicks the moment we start folding up, so the island never blocks what is behind it.
    if (previous === 'expanded') this.setInteractive(false);

    // Opening is the tour's first step, so the panel opens on the one after it.
    if (next === 'expanded' && this.tour?.step === 'open') {
      this.tour = advanceTour(this.tour, 'opened') ?? undefined;
      this.mountCompact();
    }

    await this.present(next);
  }

  /** Moves the island to `state`'s size in the right order (see the class comment). */
  private async present(state: IslandState): Promise<void> {
    clearTimeout(this.shrinkTimer);
    const target = this.sizeOf(state);
    const growing = target.height > this.size.height || target.width > this.size.width;

    if (growing) {
      // Growing: report the size, then accept clicks, then animate.
      await this.bridge.request('island.setSize', target);
      if (this.state !== state) return;
      if (state === 'expanded') {
        await this.bridge.request('island.setInteractive', { interactive: true });
        if (this.state !== state) return;
      }
      this.apply(state);
    } else {
      // Shrinking: animate first, then report.
      this.apply(state);
      this.shrinkTimer = setTimeout(() => {
        if (this.state === state) void this.bridge.request('island.setSize', this.sizeOf(state));
      }, TRANSITION_MS);
    }
  }

  private setInteractive(interactive: boolean): void {
    this.bridge.request('island.setInteractive', { interactive }).catch((error: unknown) => {
      console.error('island.setInteractive failed', error);
    });
  }

  private apply(state: IslandState): void {
    this.size = this.sizeOf(state);
    const pill = this.pillSize(state);
    this.pill.style.width = `${pill.width}px`;
    this.pill.style.height = `${pill.height}px`;
    this.pill.dataset.state = state;
    this.applyShape();
    this.applySatellite(this.satelliteSize(state));
    this.setCompactVisible(state === 'compact');

    if (state === 'expanded') this.mountExpanded();
    else this.unmountExpanded();
  }

  /** Grows the satellite pill to its size, or folds it away (CSS animates both) when there is none. */
  private applySatellite(size: Size | undefined): void {
    if (size) {
      this.satelliteEl.style.width = `${size.width}px`;
      this.satelliteEl.style.height = `${size.height}px`;
    }
    this.satelliteEl.dataset.shown = String(size !== undefined);
  }

  private setCompactVisible(visible: boolean): void {
    if (visible === this.compactVisible) return;
    this.compactVisible = visible;
    this.visibilityListeners.forEach((listener) => listener(visible));
  }

  /** Widgets that can claim the compact pill tell us when they have something to show. */
  private observeCompactWidgets(): void {
    for (const widget of this.widgets) {
      const spec = widget.compact;
      if (!spec) continue;
      this.observerDisposers.push(
        spec.observe({ bridge: this.bridge }, (isActive, options) => {
          if (isActive) this.active.set(widget.id, { urgent: options?.urgent === true, wide: options?.wide === true });
          else this.active.delete(widget.id);
          this.reselectCompact();
        }),
      );
    }
  }

  /** Works out what the compact pill should show now and moves to it. */
  private reselectCompact(immediate = false): void {
    const next = this.computeLayout();
    clearTimeout(this.releaseTimer);
    if (next.main === this.layout.main && next.satellite === this.layout.satellite) {
      // Same owner, but a small pill may have something to show in full now, or be done showing it.
      if (this.state === 'compact' && this.wantedShape() !== this.shownShape) void this.present('compact');
      return;
    }

    // Taking the pill is immediate; giving it back waits a moment so flapping sources do not make it jump.
    const losing = [this.layout.main, this.layout.satellite].some(
      (widget) => widget?.compact !== undefined && !this.active.has(widget.id),
    );
    if (losing && !immediate) {
      this.releaseTimer = setTimeout(() => this.applyLayout(this.computeLayout()), COMPACT_RELEASE_DELAY_MS);
    } else {
      this.applyLayout(next);
    }
  }

  private applyLayout(next: CompactLayout): void {
    const mainChanged = next.main !== this.layout.main;
    const satelliteChanged = next.satellite !== this.layout.satellite;
    if (!mainChanged && !satelliteChanged) return;
    this.layout = next;
    if (this.tour) return; // the tour has the island; the widgets are mounted when it ends
    clearTimeout(this.swapTimer);

    if (this.state !== 'compact') {
      // Expanded or tucked: nobody is looking at the compact views, so just prepare them for next time.
      if (mainChanged) this.mountCompact();
      if (satelliteChanged) this.mountSatellite();
      return;
    }

    if (mainChanged) {
      // Fade the old view out, change the pill's size while it is invisible, then fade the new view in.
      this.compactEl.classList.add('swapping');
      this.swapTimer = setTimeout(() => {
        this.mountCompact();
        this.compactEl.classList.remove('swapping');
      }, COMPACT_SWAP_MS);
    }
    if (satelliteChanged) {
      if (next.satellite) this.mountSatellite();
      else this.retireSatellite();
    }
    void this.present('compact');
  }

  private mountCompact(): void {
    this.compactDisposers.forEach((dispose) => dispose());
    this.compactDisposers = [];
    this.compactEl.replaceChildren();
    if (this.tour) {
      this.compactDisposers.push(renderTourPill(this.compactEl, this.bridge, this.tour.step));
      return;
    }
    const owner = this.layout.main;
    if (!owner) return;
    this.compactDisposers.push(owner.renderCompact(this.compactEl, { bridge: this.bridge, visibility: this.compactVisibility, shape: this.compactShape }));
  }

  private mountSatellite(): void {
    clearTimeout(this.satelliteTimer);
    this.clearSatellite();
    const widget = this.layout.satellite;
    if (this.tour || !widget?.renderSatellite) return;
    this.satelliteDisposers.push(
      widget.renderSatellite(this.satelliteEl, { bridge: this.bridge, visibility: this.compactVisibility }),
    );
  }

  /** The satellite folds away; its content stays until the fold is done so it does not vanish mid-animation. */
  private retireSatellite(): void {
    clearTimeout(this.satelliteTimer);
    this.satelliteTimer = setTimeout(() => {
      if (!this.layout.satellite) this.clearSatellite();
    }, TRANSITION_MS);
  }

  private clearSatellite(): void {
    this.satelliteDisposers.forEach((dispose) => dispose());
    this.satelliteDisposers = [];
    this.satelliteEl.replaceChildren();
  }

  /**
   * The expanded island is a vertical pager: one page per widget, in the user's order, then Settings. It is a scroll
   * container with snap points (`.pager`), moved a page at a time by the wheel or by the dots (`.dots`). It opens on
   * the page of whatever owns the compact pill, or on Settings when the tray asked for it; `targetId` is the page to
   * stay on when the pages are rebuilt (see `setWidgets`).
   */
  private mountExpanded(targetId?: string): void {
    if (this.expandedDisposers.length > 0) return;
    this.expandedEl.replaceChildren();
    this.pinButtons.clear();
    this.pages = [];
    if (this.tour) {
      this.mountTourCard(this.tour);
      return;
    }
    const pager = el('div', 'pager');

    for (const widget of this.widgets) {
      const page = el('section', 'page');
      const slot = el('div', 'widget');
      slot.dataset.widget = widget.id;
      page.append(slot);
      pager.append(page);
      this.expandedDisposers.push(widget.renderExpanded(slot, { bridge: this.bridge }));
      if (widget.compact) this.addPin(slot, widget); // after the widget, whose render replaces the slot's children
      this.pages.push({ id: widget.id, label: this.catalog.find((info) => info.id === widget.id)?.displayName ?? widget.id });
    }

    const settingsPage = el('section', 'page');
    const settingsSlot = el('div', 'widget');
    settingsSlot.dataset.widget = SETTINGS_PAGE;
    settingsPage.append(settingsSlot);
    pager.append(settingsPage);
    this.expandedDisposers.push(
      renderSettingsPage(settingsSlot, {
        catalog: this.catalog,
        enabled: () => this.widgets.map((widget) => widget.id),
        change: (ids) => this.applyEnabled(ids),
      }),
    );
    this.pages.push({ id: SETTINGS_PAGE, label: 'Settings' });

    const appearancePage = el('section', 'page');
    const appearanceSlot = el('div', 'widget');
    appearanceSlot.dataset.widget = APPEARANCE_PAGE;
    appearancePage.append(appearanceSlot);
    pager.append(appearancePage);
    this.expandedDisposers.push(
      renderAppearancePage(appearanceSlot, {
        current: () => this.appearance,
        change: (next) => this.changeAppearance(next),
      }),
    );
    this.pages.push({ id: APPEARANCE_PAGE, label: 'Appearance' });

    const shortcutsPage = el('section', 'page');
    const shortcutsSlot = el('div', 'widget');
    shortcutsSlot.dataset.widget = SHORTCUTS_PAGE;
    shortcutsPage.append(shortcutsSlot);
    pager.append(shortcutsPage);
    this.expandedDisposers.push(renderShortcutsPage(shortcutsSlot, this.bridge));
    this.pages.push({ id: SHORTCUTS_PAGE, label: 'Shortcuts' });

    const updatesPage = el('section', 'page');
    const updatesSlot = el('div', 'widget');
    updatesSlot.dataset.widget = UPDATES_PAGE;
    updatesPage.append(updatesSlot);
    pager.append(updatesPage);
    this.expandedDisposers.push(renderUpdatesPage(updatesSlot, this.bridge));
    this.pages.push({ id: UPDATES_PAGE, label: 'Updates' });

    const helpPage = el('section', 'page');
    const helpSlot = el('div', 'widget');
    helpSlot.dataset.widget = HELP_PAGE;
    helpPage.append(helpSlot);
    pager.append(helpPage);
    this.expandedDisposers.push(renderHelpPage(helpSlot, this.bridge, () => this.restartTour()));
    this.pages.push({ id: HELP_PAGE, label: 'Help' });

    pager.addEventListener('scroll', () => this.onPagerScroll(), { passive: true });
    pager.addEventListener('wheel', (event) => this.onWheel(event), { passive: false });
    const dots = this.createDots();
    this.expandedEl.append(pager, dots);
    this.pagerEl = pager;

    const ids = this.pages.map((page) => page.id);
    const wanted = ids.indexOf(targetId ?? this.landOn ?? '');
    this.landOn = undefined;
    this.currentPage = wanted >= 0 ? wanted : landingPage(ids, this.layout.main?.id);
    this.currentPage = clampPage(this.currentPage + this.landDelta, ids.length);
    this.landDelta = 0;
    pager.scrollTo({ top: this.currentPage * PAGE_HEIGHT, behavior: 'instant' });
    this.refreshDots();
    this.refreshPins();
  }

  /** While the tour runs the panel shows its card instead of the pages. */
  private mountTourCard(tour: TourState): void {
    this.landOn = undefined;
    this.landDelta = 0;
    const card = el('div', 'widget');
    this.expandedEl.append(card);
    this.expandedDisposers.push(
      renderTourCard(card, {
        bridge: this.bridge,
        step: tour.step,
        scrolled: () => this.tourEvent('scrolled'),
        next: () => this.tourEvent('next'),
        skip: () => this.tourEvent('skip'),
      }),
    );
  }

  /** The column of dots in the right margin: one per page, the last one a gear (Settings). */
  private createDots(): HTMLElement {
    const dots = el('nav', 'dots');
    dots.setAttribute('aria-label', 'Pages');
    this.dotButtons = this.pages.map((page, index) => {
      const iconPath = ICONS[page.id];
      const dot = button(page.label, dots, iconPath ? 'dot gear' : 'dot');
      if (iconPath) dot.append(icon(iconPath));
      if (page.id === UPDATES_PAGE) {
        // A badge while a newer version waits, so the user notices without opening the page.
        this.expandedDisposers.push(
          getUpdateStore(this.bridge).subscribe((state) => dot.classList.toggle('badge', state?.status === 'available')),
        );
      }
      dot.addEventListener('click', () => this.goToPage(index));
      return dot;
    });
    return dots;
  }

  private refreshDots(): void {
    this.dotButtons.forEach((dot, index) => {
      const current = index === this.currentPage;
      dot.classList.toggle('on', current);
      if (current) dot.setAttribute('aria-current', 'page');
      else dot.removeAttribute('aria-current');
    });
  }

  /** Scrolls to a page, smoothly unless the user asked for reduced motion. */
  private goToPage(index: number): void {
    const pager = this.pagerEl;
    if (!pager) return;
    const target = clampPage(index, this.pages.length);
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    pager.scrollTo({ top: target * PAGE_HEIGHT, behavior: reduced ? 'instant' : 'smooth' });
    this.currentPage = target;
    this.refreshDots();
  }

  /** Keeps the dots in step with the scroll position (also when a touchpad or the snap moves it). */
  private onPagerScroll(): void {
    if (this.scrollFrame !== undefined) return;
    this.scrollFrame = requestAnimationFrame(() => {
      this.scrollFrame = undefined;
      if (!this.pagerEl) return;
      const page = pageFromScroll(this.pagerEl.scrollTop, PAGE_HEIGHT, this.pages.length);
      if (page === this.currentPage) return;
      this.currentPage = page;
      this.refreshDots();
    });
  }

  /** One wheel gesture, one page: the movement builds up to a threshold, then a short lock swallows the momentum. */
  private onWheel(event: WheelEvent): void {
    const now = performance.now();

    // A list inside the page (marked `data-wheel-scroll`) gets the wheel first, until it reaches its first or last row.
    const list = event.target instanceof Element ? event.target.closest<HTMLElement>('[data-wheel-scroll]') : null;
    if (list && canScrollFurther(list.scrollTop, list.clientHeight, list.scrollHeight, event.deltaY)) {
      this.wheelBuildup = 0;
      this.wheelLockedUntil = now + LIST_SCROLL_LOCK_MS;
      return; // not prevented: the list scrolls itself
    }

    event.preventDefault();
    if (now < this.wheelLockedUntil) return;
    const { accumulated, step } = wheelStep(this.wheelBuildup, wheelPixels(event.deltaY, event.deltaMode, PAGE_HEIGHT));
    this.wheelBuildup = accumulated;
    if (step === 0) return;
    this.wheelLockedUntil = now + WHEEL_COOLDOWN_MS;
    this.goToPage(this.currentPage + step);
  }

  /**
   * The Settings page changed the widget list: save it and rebuild the island with it, at once. (The host replaces the
   * whole settings record on `settings.update`, so `patchSettings` reads, merges and writes.)
   */
  private applyEnabled(ids: string[]): void {
    this.setWidgets(resolveWidgets(ids));
    void patchSettings(this.bridge, { enabledWidgets: ids });
  }

  /** The Appearance page changed the look or size: draw the look at once, then save it (which also tells the host). */
  private changeAppearance(next: Appearance): void {
    this.appearance = next;
    applyAppearance(this.stage, next);
    void patchSettings(this.bridge, { appearance: next });
  }

  /**
   * Replaces the widgets at runtime: which there are and in what order. The compact pill is worked out again and the
   * pages rebuilt, staying on the page the user is on. All timer and media state lives in the host, so nothing is lost.
   */
  setWidgets(next: readonly Widget[]): void {
    if (sameWidgets(next.map((widget) => widget.id), this.widgets.map((widget) => widget.id))) return;
    const staying = this.pages[this.currentPage]?.id;

    this.observerDisposers.forEach((dispose) => dispose());
    this.observerDisposers = [];
    this.active.clear();
    this.widgets = next;

    if (this.state === 'expanded') {
      this.unmountExpanded();
      this.mountExpanded(staying);
    }
    this.observeCompactWidgets();
    this.reselectCompact(true);
  }

  /** A small pin in the margin beside a widget: on means the widget may take the compact pill. */
  private addPin(slot: HTMLElement, widget: Widget): void {
    const label = widget.compact?.label ?? widget.id;
    const pin = button(`Show ${label} in the compact pill`, slot, 'pin');
    pin.append(icon(PIN_ICON));
    pin.addEventListener('click', () => this.pins.toggle(widget.id));
    this.pinButtons.set(widget.id, pin);
  }

  private refreshPins(): void {
    for (const [id, pin] of this.pinButtons) {
      const on = this.pins.has(id);
      const label = this.widgets.find((widget) => widget.id === id)?.compact?.label ?? id;
      pin.classList.toggle('on', on);
      pin.setAttribute('aria-pressed', String(on));
      pin.title = on ? `Showing ${label} in the compact pill` : `Show ${label} in the compact pill`;
    }
  }

  private unmountExpanded(): void {
    this.expandedDisposers.forEach((dispose) => dispose());
    this.expandedDisposers = [];
    this.pinButtons.clear();
    this.pagerEl = undefined;
    this.dotButtons = [];
    this.wheelBuildup = 0;
  }

  dispose(): void {
    clearTimeout(this.shrinkTimer);
    clearTimeout(this.releaseTimer);
    clearTimeout(this.swapTimer);
    clearTimeout(this.satelliteTimer);
    this.stopWatchingPins();
    this.stopListening.forEach((stop) => stop());
    this.stopListening.length = 0;
    this.unmountExpanded();
    this.observerDisposers.forEach((dispose) => dispose());
    this.observerDisposers = [];
    this.compactDisposers.forEach((dispose) => dispose());
    this.compactDisposers = [];
    this.clearSatellite();
  }
}

function el<K extends keyof HTMLElementTagNameMap>(tag: K, className: string): HTMLElementTagNameMap[K] {
  const element = document.createElement(tag);
  element.className = className;
  return element;
}

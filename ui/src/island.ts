import type { Bridge } from './bridge';
import type { CompactPins } from './compactPins';
import { button, icon } from './dom';
import { SATELLITE_GAP, SIZES, TRANSITION_MS, type IslandState, type Size } from './layout';
import { inExpandedOrder, pickCompactLayout, type CompactLayout } from './widgets/registry';
import type { Disposer, Visibility, Widget } from './widgets/types';

/** How long a widget that stopped being active keeps the compact pill, so quick flapping does not make it jump. */
const COMPACT_RELEASE_DELAY_MS = 1000;
/** Fade-out time of the old compact view before the new one is mounted (see `.compact.swapping`). */
const COMPACT_SWAP_MS = 120;

const PIN_ICON =
  'M16 9V4h1c.55 0 1-.45 1-1s-.45-1-1-1H7c-.55 0-1 .45-1 1s.45 1 1 1h1v5c0 1.66-1.34 3-3 3v2h5.97v7l1 1 1-1v-7H19v-2c-1.66 0-3-1.34-3-3z';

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
  private readonly active = new Map<string, { urgent: boolean }>();
  private readonly pinButtons = new Map<string, HTMLButtonElement>();
  private layout: CompactLayout = { main: undefined, satellite: undefined };
  private releaseTimer: ReturnType<typeof setTimeout> | undefined;
  private swapTimer: ReturnType<typeof setTimeout> | undefined;
  private shrinkTimer: ReturnType<typeof setTimeout> | undefined;
  private satelliteTimer: ReturnType<typeof setTimeout> | undefined;
  private fullscreen = false;
  private readonly visibilityListeners = new Set<(visible: boolean) => void>();
  private compactVisible = true;
  private readonly stopWatchingPins: () => void;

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

  constructor(
    private readonly root: HTMLElement,
    private readonly bridge: Bridge,
    private readonly widgets: readonly Widget[],
    private readonly hideOnFullscreen: boolean,
    private readonly pins: CompactPins,
  ) {
    this.pill.append(this.compactEl, this.expandedEl);
    this.satelliteEl.dataset.shown = 'false';
    this.stage.append(this.pill, this.satelliteEl);
    this.root.replaceChildren(this.stage);

    this.bridge.on('host.toggleRequested', () => this.toggle());
    this.bridge.on('host.dismissRequested', () => this.dismiss());
    this.bridge.on('host.fullscreenChanged', (payload) => {
      this.fullscreen = (payload as { active?: boolean } | undefined)?.active === true;
      void this.go(this.restingState());
    });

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
    this.size = this.sizeOf('compact');

    // The host only ever grows its window, so announce the largest size first: the window is then sized
    // once and never resizes while the pill animates (resizing a transparent window flickers).
    await this.bridge.request('island.setSize', SIZES.expanded);
    await this.bridge.request('island.setSize', this.size);
    this.apply('compact');
    this.mountCompact();
    this.mountSatellite();
    this.observeCompactWidgets();
  }

  private computeLayout(): CompactLayout {
    return pickCompactLayout(this.widgets, this.active, this.pins.ids);
  }

  /** The pill alone: the compact size depends on which widget owns it. */
  private pillSize(state: IslandState): Size {
    return state === 'compact' ? (this.layout.main?.compact?.size ?? SIZES.compact) : SIZES[state];
  }

  /** The small pill beside the main one, when there is one (compact only). */
  private satelliteSize(state: IslandState): Size | undefined {
    return state === 'compact' ? this.layout.satellite?.compact?.satellite?.size : undefined;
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
    if (this.state === 'expanded') void this.go(this.restingState());
  }

  private async go(next: IslandState): Promise<void> {
    if (next === this.state) return;
    const previous = this.state;
    this.state = next;

    // Stop accepting clicks the moment we start folding up, so the island never blocks what is behind it.
    if (previous === 'expanded') this.setInteractive(false);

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
          if (isActive) this.active.set(widget.id, { urgent: options?.urgent === true });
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
    if (next.main === this.layout.main && next.satellite === this.layout.satellite) return;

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
    const owner = this.layout.main;
    if (!owner) return;
    this.compactDisposers.push(owner.renderCompact(this.compactEl, { bridge: this.bridge, visibility: this.compactVisibility }));
  }

  private mountSatellite(): void {
    clearTimeout(this.satelliteTimer);
    this.clearSatellite();
    const widget = this.layout.satellite;
    if (!widget?.renderSatellite) return;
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

  private mountExpanded(): void {
    if (this.expandedDisposers.length > 0) return;
    this.expandedEl.replaceChildren();
    this.pinButtons.clear();
    for (const widget of inExpandedOrder(this.widgets)) {
      const slot = el('section', 'widget');
      slot.dataset.widget = widget.id;
      this.expandedEl.append(slot);
      this.expandedDisposers.push(widget.renderExpanded(slot, { bridge: this.bridge }));
      if (widget.compact) this.addPin(slot, widget); // after the widget, whose render replaces the slot's children
    }
    this.refreshPins();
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
  }

  dispose(): void {
    clearTimeout(this.shrinkTimer);
    clearTimeout(this.releaseTimer);
    clearTimeout(this.swapTimer);
    clearTimeout(this.satelliteTimer);
    this.stopWatchingPins();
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

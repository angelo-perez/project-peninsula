import type { Bridge } from './bridge';
import { SIZES, TRANSITION_MS, type IslandState, type Size } from './layout';
import { inExpandedOrder, pickCompact } from './widgets/registry';
import type { Disposer, Visibility, Widget } from './widgets/types';

/** How long a widget that stopped being active keeps the compact pill, so quick flapping does not make it jump. */
const COMPACT_RELEASE_DELAY_MS = 1000;
/** Fade-out time of the old compact view before the new one is mounted (see `.compact.swapping`). */
const COMPACT_SWAP_MS = 120;

/**
 * Owns the island's state machine and the lifecycle of widget views.
 *
 * Input model (see docs/ARCHITECTURE.md, ADR-7): the island is click-through, so it never reacts to
 * hover or ordinary clicks. The host watches for a middle click on the island and sends
 * `host.toggleRequested`; while expanded, a click anywhere else sends `host.dismissRequested`.
 *
 * Compact pill (ADR-9): the widget that has something to show (for example a playing track) owns it,
 * the first widget (the clock) is the fallback. The pill's size follows the owner.
 *
 * Sizing (ADR-5): the host window is sized once to the expanded island and never resizes; `island.setSize`
 * only reports the pill's size so the host knows where the pill is. Growing reports first, then animates;
 * shrinking animates first, then reports.
 */
export class Island {
  private state: IslandState = 'compact';
  private size: Size = SIZES.compact;
  private readonly compactEl = el('div', 'compact');
  private readonly expandedEl = el('div', 'expanded');
  private readonly pill = el('div', 'island');
  private compactDisposers: Disposer[] = [];
  private expandedDisposers: Disposer[] = [];
  private observerDisposers: Disposer[] = [];
  private readonly activeCompact = new Set<string>();
  private compactOwner: Widget | undefined;
  private releaseTimer: ReturnType<typeof setTimeout> | undefined;
  private swapTimer: ReturnType<typeof setTimeout> | undefined;
  private shrinkTimer: ReturnType<typeof setTimeout> | undefined;
  private fullscreen = false;
  private readonly visibilityListeners = new Set<(visible: boolean) => void>();
  private compactVisible = true;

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
  ) {
    this.pill.append(this.compactEl, this.expandedEl);
    this.root.replaceChildren(this.pill);

    this.bridge.on('host.toggleRequested', () => this.toggle());
    this.bridge.on('host.dismissRequested', () => this.dismiss());
    this.bridge.on('host.fullscreenChanged', (payload) => {
      this.fullscreen = (payload as { active?: boolean } | undefined)?.active === true;
      void this.go(this.restingState());
    });

    // Inside the real host a middle click is swallowed before it reaches the page, so this only
    // matters in a plain browser (`npm run dev`), where it stands in for the host's gesture.
    this.pill.addEventListener('auxclick', (event) => {
      if (event.button === 1) this.toggle();
    });
  }

  async start(): Promise<void> {
    this.compactOwner = pickCompact(this.widgets, this.activeCompact);
    this.size = this.sizeOf('compact');

    // The host only ever grows its window, so announce the largest size first: the window is then sized
    // once and never resizes while the pill animates (resizing a transparent window flickers).
    await this.bridge.request('island.setSize', SIZES.expanded);
    await this.bridge.request('island.setSize', this.size);
    this.apply('compact');
    this.mountCompact();
    this.observeCompactWidgets();
  }

  /** The pill size for a state; the compact size depends on which widget owns the compact pill. */
  private sizeOf(state: IslandState): Size {
    return state === 'compact' ? (this.compactOwner?.compact?.size ?? SIZES.compact) : SIZES[state];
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

  /** Moves the pill to `state`'s size in the right order (see the class comment). */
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
    this.pill.style.width = `${this.size.width}px`;
    this.pill.style.height = `${this.size.height}px`;
    this.pill.dataset.state = state;
    this.setCompactVisible(state === 'compact');

    if (state === 'expanded') this.mountExpanded();
    else this.unmountExpanded();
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
        spec.observe({ bridge: this.bridge }, (active) => {
          if (active) this.activeCompact.add(widget.id);
          else this.activeCompact.delete(widget.id);
          this.reselectCompact();
        }),
      );
    }
  }

  /** Hands the compact pill to whichever widget should own it now. */
  private reselectCompact(): void {
    const next = pickCompact(this.widgets, this.activeCompact);
    clearTimeout(this.releaseTimer);
    if (next === this.compactOwner) return;

    // Taking the pill is immediate; giving it back waits a moment so flapping sources do not make it jump.
    const losing = this.compactOwner?.compact !== undefined && !this.activeCompact.has(this.compactOwner.id);
    if (losing) {
      this.releaseTimer = setTimeout(() => this.swapCompact(pickCompact(this.widgets, this.activeCompact)), COMPACT_RELEASE_DELAY_MS);
    } else {
      this.swapCompact(next);
    }
  }

  private swapCompact(next: Widget | undefined): void {
    if (next === this.compactOwner) return;
    this.compactOwner = next;
    clearTimeout(this.swapTimer);

    if (this.state === 'compact') {
      // Fade the old view out, change the pill's size while it is invisible, then fade the new view in.
      this.compactEl.classList.add('swapping');
      this.swapTimer = setTimeout(() => {
        this.mountCompact();
        this.compactEl.classList.remove('swapping');
      }, COMPACT_SWAP_MS);
      void this.present('compact');
    } else {
      // Expanded or tucked: nobody is looking at the compact view, so just prepare it for next time.
      this.mountCompact();
    }
  }

  private mountCompact(): void {
    this.compactDisposers.forEach((dispose) => dispose());
    this.compactDisposers = [];
    this.compactEl.replaceChildren();
    const owner = this.compactOwner;
    if (!owner) return;
    this.compactDisposers.push(owner.renderCompact(this.compactEl, { bridge: this.bridge, visibility: this.compactVisibility }));
  }

  private mountExpanded(): void {
    if (this.expandedDisposers.length > 0) return;
    this.expandedEl.replaceChildren();
    for (const widget of inExpandedOrder(this.widgets)) {
      const slot = el('section', 'widget');
      slot.dataset.widget = widget.id;
      this.expandedEl.append(slot);
      this.expandedDisposers.push(widget.renderExpanded(slot, { bridge: this.bridge }));
    }
  }

  private unmountExpanded(): void {
    this.expandedDisposers.forEach((dispose) => dispose());
    this.expandedDisposers = [];
  }

  dispose(): void {
    clearTimeout(this.shrinkTimer);
    clearTimeout(this.releaseTimer);
    clearTimeout(this.swapTimer);
    this.unmountExpanded();
    this.observerDisposers.forEach((dispose) => dispose());
    this.observerDisposers = [];
    this.compactDisposers.forEach((dispose) => dispose());
    this.compactDisposers = [];
  }
}

function el<K extends keyof HTMLElementTagNameMap>(tag: K, className: string): HTMLElementTagNameMap[K] {
  const element = document.createElement(tag);
  element.className = className;
  return element;
}

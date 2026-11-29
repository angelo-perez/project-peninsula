import type { Bridge } from './bridge';
import { SIZES, TRANSITION_MS, type IslandState } from './layout';
import { inExpandedOrder } from './widgets/registry';
import type { Disposer, Widget } from './widgets/types';

/**
 * Owns the island's state machine and the lifecycle of widget views.
 *
 * Input model (see docs/ARCHITECTURE.md, ADR-7): the island is click-through, so it never reacts to
 * hover or ordinary clicks. The host watches for a middle click on the island and sends
 * `host.toggleRequested`; while expanded, a click anywhere else sends `host.dismissRequested`.
 *
 * Window sizing rule (ADR-5): grow the native window first, then animate the pill; animate the pill
 * down first, then shrink the window. That keeps the animation inside the window and the window free
 * of invisible click-blocking area.
 */
export class Island {
  private state: IslandState = 'compact';
  private readonly compactEl = el('div', 'compact');
  private readonly expandedEl = el('div', 'expanded');
  private readonly pill = el('div', 'island');
  private compactDisposers: Disposer[] = [];
  private expandedDisposers: Disposer[] = [];
  private shrinkTimer: ReturnType<typeof setTimeout> | undefined;
  private fullscreen = false;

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
    // The host only ever grows its window, so announce the largest size first: the window is then sized
    // once and never resizes while the pill animates (resizing a transparent window flickers).
    await this.bridge.request('island.setSize', SIZES.expanded);
    await this.bridge.request('island.setSize', SIZES.compact);
    this.apply('compact');
    this.mountCompact();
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
    clearTimeout(this.shrinkTimer);
    const previous = this.state;
    this.state = next;

    // Stop accepting clicks the moment we start folding up, so the island never blocks what is behind it.
    if (previous === 'expanded') this.setInteractive(false);

    if (SIZES[next].height > SIZES[previous].height) {
      // Growing: window first, then accept clicks, then animate.
      await this.bridge.request('island.setSize', SIZES[next]);
      if (this.state !== next) return;
      if (next === 'expanded') {
        await this.bridge.request('island.setInteractive', { interactive: true });
        if (this.state !== next) return;
      }
      this.apply(next);
    } else {
      // Shrinking: animate first, then window.
      this.apply(next);
      this.shrinkTimer = setTimeout(() => {
        if (this.state === next) void this.bridge.request('island.setSize', SIZES[next]);
      }, TRANSITION_MS);
    }
  }

  private setInteractive(interactive: boolean): void {
    this.bridge.request('island.setInteractive', { interactive }).catch((error: unknown) => {
      console.error('island.setInteractive failed', error);
    });
  }

  private apply(state: IslandState): void {
    const { width, height } = SIZES[state];
    this.pill.style.width = `${width}px`;
    this.pill.style.height = `${height}px`;
    this.pill.dataset.state = state;

    if (state === 'expanded') this.mountExpanded();
    else this.unmountExpanded();
  }

  private mountCompact(): void {
    const first = this.widgets[0];
    if (!first) return;
    this.compactDisposers.push(first.renderCompact(this.compactEl, { bridge: this.bridge }));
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
    this.unmountExpanded();
    this.compactDisposers.forEach((dispose) => dispose());
    this.compactDisposers = [];
  }
}

function el<K extends keyof HTMLElementTagNameMap>(tag: K, className: string): HTMLElementTagNameMap[K] {
  const element = document.createElement(tag);
  element.className = className;
  return element;
}

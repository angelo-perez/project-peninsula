import type { Bridge } from './bridge';
import { SIZES, TRANSITION_MS, type IslandState } from './layout';
import type { Disposer, Widget } from './widgets/types';

const COLLAPSE_DELAY_MS = 250;

/**
 * Owns the island's state machine and the lifecycle of widget views.
 *
 * Window sizing rule (see docs/ARCHITECTURE.md): grow the native window first, then animate the
 * pill; animate the pill down first, then shrink the window. That keeps the animation inside the
 * window and the window free of invisible click-blocking area.
 */
export class Island {
  private state: IslandState = 'compact';
  private readonly compactEl = el('div', 'compact');
  private readonly expandedEl = el('div', 'expanded');
  private readonly pill = el('div', 'island');
  private compactDisposers: Disposer[] = [];
  private expandedDisposers: Disposer[] = [];
  private collapseTimer: ReturnType<typeof setTimeout> | undefined;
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

    this.pill.addEventListener('mouseenter', () => {
      this.hover(true);
      // WebView2 doesn't reliably deliver `mouseleave` when the pointer exits the native window,
      // so the host watches the cursor for us and replies with `host.pointerLeft`.
      this.bridge.request('island.watchPointer').catch(() => {});
    });
    this.pill.addEventListener('mouseleave', () => this.hover(false));
    this.bridge.on('host.pointerLeft', () => this.hover(false));
    this.bridge.on('host.fullscreenChanged', (payload) => {
      this.fullscreen = (payload as { active?: boolean } | undefined)?.active === true;
      void this.go(this.fullscreen && this.hideOnFullscreen ? 'tucked' : 'compact');
    });
  }

  async start(): Promise<void> {
    await this.bridge.request('island.setSize', SIZES.compact);
    this.apply('compact');
    this.mountCompact();
  }

  private hover(inside: boolean): void {
    clearTimeout(this.collapseTimer);
    if (inside) {
      // A tucked island only "peeks" (compact) so it never covers a fullscreen app by surprise.
      void this.go(this.state === 'tucked' ? 'compact' : 'expanded');
    } else {
      this.collapseTimer = setTimeout(
        () => void this.go(this.fullscreen && this.hideOnFullscreen ? 'tucked' : 'compact'),
        COLLAPSE_DELAY_MS,
      );
    }
  }

  private async go(next: IslandState): Promise<void> {
    if (next === this.state) return;
    clearTimeout(this.shrinkTimer);
    const previous = this.state;
    this.state = next;

    if (SIZES[next].height > SIZES[previous].height) {
      // Growing: window first, then animate.
      await this.bridge.request('island.setSize', SIZES[next]);
      if (this.state !== next) return;
      this.apply(next);
    } else {
      // Shrinking: animate first, then window.
      this.apply(next);
      this.shrinkTimer = setTimeout(() => {
        if (this.state === next) void this.bridge.request('island.setSize', SIZES[next]);
      }, TRANSITION_MS);
    }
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
    for (const widget of this.widgets) {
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
    clearTimeout(this.collapseTimer);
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

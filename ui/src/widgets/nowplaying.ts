import type { Widget } from './types';

/** Mirrors `MediaStateDto` in src/Peninsula.Core/Media/MediaBridge.cs. */
export interface MediaState {
  title?: string;
  artist?: string;
  sourceApp?: string;
  isPlaying: boolean;
  positionSeconds: number;
  durationSeconds: number;
  artworkDataUrl?: string;
  canGoNext: boolean;
  canGoPrevious: boolean;
}

/** "3:07", or "1:02:03" for long tracks. Negative and non-finite values show as "0:00". */
export function formatTrackTime(seconds: number): string {
  const total = Number.isFinite(seconds) && seconds > 0 ? Math.floor(seconds) : 0;
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  const ss = String(s).padStart(2, '0');
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${ss}` : `${m}:${ss}`;
}

/**
 * Where playback is now: the host's position advanced by the time since it was received, while playing.
 * Clamped to the track length when one is known.
 */
export function currentPosition(state: MediaState, receivedAtMs: number, nowMs: number): number {
  const elapsed = state.isPlaying ? Math.max(0, nowMs - receivedAtMs) / 1000 : 0;
  const position = Math.max(0, state.positionSeconds + elapsed);
  return state.durationSeconds > 0 ? Math.min(position, state.durationSeconds) : position;
}

/** 0 to 1 for the progress bar; 0 when the length is unknown (live streams). */
export function progressFraction(positionSeconds: number, durationSeconds: number): number {
  if (!(durationSeconds > 0)) return 0;
  return Math.min(1, Math.max(0, positionSeconds / durationSeconds));
}

/** Line shown under the title: "Artist" plus the app when there is room for context. */
export function subtitle(state: MediaState): string {
  return [state.artist, state.sourceApp].filter((part): part is string => Boolean(part)).join(' · ');
}

const ICONS = {
  previous: 'M6 6h2v12H6zM9.5 12l8.5 6V6z',
  next: 'M16 6h2v12h-2zM6 18l8.5-6L6 6z',
  play: 'M8 5v14l11-7z',
  pause: 'M6 5h4v14H6zM14 5h4v14h-4z',
} as const;

function icon(path: string): SVGSVGElement {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('aria-hidden', 'true');
  const shape = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  shape.setAttribute('d', path);
  svg.append(shape);
  return svg;
}

function div(className: string, parent?: HTMLElement): HTMLDivElement {
  const element = document.createElement('div');
  element.className = className;
  parent?.append(element);
  return element;
}

function button(label: string, parent: HTMLElement): HTMLButtonElement {
  const element = document.createElement('button');
  element.type = 'button';
  element.className = 'np-button';
  element.title = label;
  element.setAttribute('aria-label', label);
  parent.append(element);
  return element;
}

export const nowPlayingWidget: Widget = {
  id: 'nowplaying',
  expandedOrder: 0,

  /** A one-line "title - artist" for when this widget leads the pill. */
  renderCompact(root, { bridge }) {
    const line = document.createElement('span');
    line.className = 'np-compact';
    root.replaceChildren(line);

    let disposed = false;
    const show = (state: MediaState | undefined | null): void => {
      if (disposed) return;
      line.textContent = state?.title ? `♪ ${state.title}` : '';
    };
    bridge.request<MediaState | undefined>('media.getState').then(show).catch(() => show(null));
    const off = bridge.on('media.changed', (payload) => show(payload as MediaState | undefined));
    return () => {
      disposed = true;
      off();
    };
  },

  renderExpanded(root, { bridge }) {
    const view = div('np');
    const art = div('np-art', view);
    const image = document.createElement('img');
    image.alt = '';
    image.hidden = true;
    art.append(image);

    const text = div('np-text', view);
    const title = div('np-title', text);
    const sub = div('np-sub', text);

    const controls = div('np-controls', view);
    const previous = button('Previous', controls);
    previous.append(icon(ICONS.previous));
    const playPause = button('Play or pause', controls);
    playPause.classList.add('np-main');
    const next = button('Next', controls);
    next.append(icon(ICONS.next));

    const progress = div('np-progress', view);
    const elapsedLabel = div('np-time', progress);
    const bar = div('np-bar', progress);
    const fill = div('np-fill', bar);
    const durationLabel = div('np-time', progress);

    root.replaceChildren(view);

    let state: MediaState | null = null;
    let receivedAt = performance.now();
    let ticker: ReturnType<typeof setInterval> | undefined;
    let disposed = false;
    let sawEvent = false;

    const paintProgress = (): void => {
      if (!state) {
        elapsedLabel.textContent = '';
        durationLabel.textContent = '';
        fill.style.transform = 'scaleX(0)';
        return;
      }
      const position = currentPosition(state, receivedAt, performance.now());
      elapsedLabel.textContent = formatTrackTime(position);
      durationLabel.textContent = state.durationSeconds > 0 ? formatTrackTime(state.durationSeconds) : '';
      fill.style.transform = `scaleX(${progressFraction(position, state.durationSeconds)})`;
    };

    const apply = (next_: MediaState | null): void => {
      if (disposed) return;
      state = next_;
      receivedAt = performance.now();

      view.classList.toggle('np-idle', state === null);
      title.textContent = state?.title ?? 'Nothing playing';
      sub.textContent = state ? subtitle(state) : '';

      if (state?.artworkDataUrl) {
        image.src = state.artworkDataUrl;
        image.hidden = false;
      } else {
        image.removeAttribute('src');
        image.hidden = true;
      }

      previous.disabled = !state?.canGoPrevious;
      next.disabled = !state?.canGoNext;
      playPause.disabled = state === null;
      playPause.replaceChildren(icon(state?.isPlaying ? ICONS.pause : ICONS.play));
      playPause.title = state?.isPlaying ? 'Pause' : 'Play';

      // Only tick while something is actually advancing.
      clearInterval(ticker);
      ticker = state?.isPlaying ? setInterval(paintProgress, 500) : undefined;
      paintProgress();
    };

    const send = (channel: string): void => {
      bridge.request(channel).catch((error: unknown) => console.error(`${channel} failed`, error));
    };

    playPause.addEventListener('click', () => {
      // Flip immediately so the button feels instant; the host's media.changed event is the truth.
      if (state) {
        const position = currentPosition(state, receivedAt, performance.now());
        apply({ ...state, isPlaying: !state.isPlaying, positionSeconds: position });
      }
      send('media.playPause');
    });
    previous.addEventListener('click', () => send('media.previous'));
    next.addEventListener('click', () => send('media.next'));

    apply(null);
    bridge
      .request<MediaState | undefined>('media.getState')
      .then((initial) => {
        if (!sawEvent) apply(initial ?? null);
      })
      .catch((error: unknown) => console.error('media.getState failed', error));
    const off = bridge.on('media.changed', (payload) => {
      sawEvent = true;
      apply((payload as MediaState | undefined) ?? null);
    });

    return () => {
      disposed = true;
      clearInterval(ticker);
      off();
    };
  },
};

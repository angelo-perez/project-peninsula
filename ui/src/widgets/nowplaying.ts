import { getMediaStore, isCompactActive, trackKey, type MediaSnapshot, type MediaState } from './mediaStore';
import type { Widget } from './types';

export type { MediaState } from './mediaStore';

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

/** Radius of the progress ring around the compact disc (CSS pixels, in a 40x40 viewBox). */
export const RING_RADIUS = 19;
export const RING_CIRCUMFERENCE = 2 * Math.PI * RING_RADIUS;

/** `stroke-dashoffset` that draws `fraction` (0 to 1) of the ring, starting at the top. */
export function ringOffset(fraction: number): number {
  const clamped = Math.min(1, Math.max(0, Number.isFinite(fraction) ? fraction : 0));
  return RING_CIRCUMFERENCE * (1 - clamped);
}

/**
 * How a title that is too wide scrolls: how far to travel and how long a full there-and-back pass takes
 * (about 28 px/s plus a pause at each end). Null when the text fits, so it just sits still.
 */
export function marqueeSpec(textWidth: number, boxWidth: number): { shift: number; seconds: number } | null {
  const overflow = textWidth - boxWidth;
  if (!(overflow > 4)) return null;
  return { shift: Math.ceil(overflow), seconds: Math.round((overflow / 28 + 4) * 10) / 10 };
}

/** Size of the compact player pill. Keep in sync with `.npc` in styles.css. */
const COMPACT_PLAYER_SIZE = { width: 300, height: 48 } as const;

const ICONS = {
  previous: 'M6 6h2v12H6zM9.5 12l8.5 6V6z',
  next: 'M16 6h2v12h-2zM6 18l8.5-6L6 6z',
  play: 'M8 5v14l11-7z',
  pause: 'M6 5h4v14H6zM14 5h4v14h-4z',
  note: 'M12 3v10.55A4 4 0 1 0 14 17V7h4V3h-6z',
} as const;

const SVG_NS = 'http://www.w3.org/2000/svg';

function icon(path: string): SVGSVGElement {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('aria-hidden', 'true');
  const shape = document.createElementNS(SVG_NS, 'path');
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

  /** While something is playing (or recently paused) the compact pill becomes the player. */
  compact: {
    priority: 10,
    size: COMPACT_PLAYER_SIZE,
    observe: ({ bridge }, setActive) =>
      getMediaStore(bridge).subscribe((snapshot) => setActive(isCompactActive(snapshot, performance.now()))),
  },

  /** The compact player pill: spinning disc with a progress ring, scrolling title, equalizer. */
  renderCompact(root, { bridge }) {
    const view = div('npc');

    const disc = div('npc-disc', view);
    const ring = document.createElementNS(SVG_NS, 'svg');
    ring.setAttribute('class', 'npc-ring');
    ring.setAttribute('viewBox', '0 0 40 40');
    ring.setAttribute('aria-hidden', 'true');
    const track = document.createElementNS(SVG_NS, 'circle');
    const bar = document.createElementNS(SVG_NS, 'circle');
    for (const circle of [track, bar]) {
      circle.setAttribute('cx', '20');
      circle.setAttribute('cy', '20');
      circle.setAttribute('r', String(RING_RADIUS));
      circle.setAttribute('fill', 'none');
      circle.setAttribute('stroke-width', '2');
    }
    track.setAttribute('class', 'npc-ring-track');
    bar.setAttribute('class', 'npc-ring-bar');
    bar.setAttribute('stroke-linecap', 'round');
    bar.setAttribute('transform', 'rotate(-90 20 20)');
    bar.setAttribute('stroke-dasharray', String(RING_CIRCUMFERENCE));
    ring.append(track, bar);
    disc.append(ring);

    const record = div('npc-record', disc);
    const image = document.createElement('img');
    image.alt = '';
    image.hidden = true;
    const placeholder = div('npc-placeholder', record);
    placeholder.append(icon(ICONS.note));
    record.append(image);
    div('npc-hole', record);

    const text = div('npc-text', view);
    const title = div('npc-title', text);
    const titleText = document.createElement('span');
    titleText.className = 'npc-title-text';
    title.append(titleText);
    const sub = div('npc-sub', text);

    const eq = div('npc-eq', view);
    for (let i = 0; i < 3; i++) eq.append(document.createElement('i'));

    root.replaceChildren(view);

    let lastKey = '';
    let ticker: ReturnType<typeof setInterval> | undefined;
    let flashTimer: ReturnType<typeof setTimeout> | undefined;
    let latest: MediaSnapshot | undefined;
    let disposed = false;

    const paintRing = (): void => {
      const state = latest?.state;
      const fraction = state
        ? progressFraction(currentPosition(state, latest!.receivedAt, performance.now()), state.durationSeconds)
        : 0;
      bar.setAttribute('stroke-dashoffset', String(ringOffset(fraction)));
    };

    /** Scroll the title only when it does not fit; measured after layout. */
    const measureTitle = (): void => {
      requestAnimationFrame(() => {
        if (disposed) return;
        const spec = marqueeSpec(titleText.scrollWidth, title.clientWidth);
        title.classList.toggle('npc-scroll', spec !== null);
        if (spec) {
          title.style.setProperty('--shift', `-${spec.shift}px`);
          title.style.setProperty('--duration', `${spec.seconds}s`);
        }
      });
    };

    const flash = (): void => {
      view.classList.remove('npc-flash');
      void view.offsetWidth; // restart the animation if it is already running
      view.classList.add('npc-flash');
      clearTimeout(flashTimer);
      flashTimer = setTimeout(() => view.classList.remove('npc-flash'), 900);
    };

    const paint = (snapshot: MediaSnapshot): void => {
      if (disposed) return;
      latest = snapshot;
      const state = snapshot.state;

      view.classList.toggle('npc-idle', state === null);
      view.classList.toggle('npc-paused', state !== null && !state.isPlaying);
      titleText.textContent = state?.title ?? 'Nothing playing';
      sub.textContent = state ? subtitle(state) : '';

      if (state?.artworkDataUrl) {
        image.src = state.artworkDataUrl;
        image.hidden = false;
        placeholder.hidden = true;
      } else {
        image.removeAttribute('src');
        image.hidden = true;
        placeholder.hidden = false;
      }

      const key = trackKey(state);
      if (key !== lastKey) {
        // A new track: refit the title and restart the ring from empty without animating backwards.
        const changedTrack = lastKey !== '' && key !== '';
        lastKey = key;
        title.classList.remove('npc-scroll');
        measureTitle();
        bar.style.transition = 'none';
        paintRing();
        void view.offsetWidth;
        bar.style.transition = '';
        if (changedTrack) flash();
      }

      // Only tick while something is advancing.
      clearInterval(ticker);
      ticker = state?.isPlaying ? setInterval(paintRing, 1000) : undefined;
      paintRing();
    };

    const unsubscribe = getMediaStore(bridge).subscribe(paint);
    return () => {
      disposed = true;
      clearInterval(ticker);
      clearTimeout(flashTimer);
      unsubscribe();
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

    const store = getMediaStore(bridge);
    let latest: MediaSnapshot = store.snapshot;
    let ticker: ReturnType<typeof setInterval> | undefined;
    let disposed = false;

    const paintProgress = (): void => {
      const state = latest.state;
      if (!state) {
        elapsedLabel.textContent = '';
        durationLabel.textContent = '';
        fill.style.transform = 'scaleX(0)';
        return;
      }
      const position = currentPosition(state, latest.receivedAt, performance.now());
      elapsedLabel.textContent = formatTrackTime(position);
      durationLabel.textContent = state.durationSeconds > 0 ? formatTrackTime(state.durationSeconds) : '';
      fill.style.transform = `scaleX(${progressFraction(position, state.durationSeconds)})`;
    };

    const paint = (snapshot: MediaSnapshot): void => {
      if (disposed) return;
      latest = snapshot;
      const state = snapshot.state;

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
      const state = latest.state;
      if (state) {
        const position = currentPosition(state, latest.receivedAt, performance.now());
        store.setLocal({ ...state, isPlaying: !state.isPlaying, positionSeconds: position });
      }
      send('media.playPause');
    });
    previous.addEventListener('click', () => send('media.previous'));
    next.addEventListener('click', () => send('media.next'));

    const unsubscribe = store.subscribe(paint);
    return () => {
      disposed = true;
      clearInterval(ticker);
      unsubscribe();
    };
  },
};

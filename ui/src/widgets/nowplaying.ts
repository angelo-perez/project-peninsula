import { button, div, icon, SVG_NS } from '../dom';
import { getSpectrumStore, type SpectrumSnapshot } from './spectrumStore';
import type { PillShape } from '../compactSize';
import {
  createBarsCanvas,
  createVisualizerCanvas,
  DEFAULT_VISUALIZER,
  FLAT_LEVELS,
  ringStyle,
  simLevels,
  smoothLevels,
  STILL_LEVELS,
  VISUALIZER_STYLES,
  type VisualizerStyle,
} from './visualizer';
import { getVisualizerStyleStore, SENSITIVITY } from './visualizerStyle';
import {
  getMediaStore,
  isCompactActive,
  trackKey,
  type MediaSession,
  type MediaSnapshot,
  type MediaState,
  type RepeatMode,
} from './mediaStore';
import { createPeek } from './peek';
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

/** 0 to 1 along a bar for a pointer at `clientX`; 0 for a bar with no width. */
export function fractionFromPointer(clientX: number, left: number, width: number): number {
  if (!(width > 0)) return 0;
  return Math.min(1, Math.max(0, (clientX - left) / width));
}

/** The position, in seconds, that a bar fraction stands for. */
export function seekSeconds(fraction: number, durationSeconds: number): number {
  if (!(durationSeconds > 0)) return 0;
  return Math.min(1, Math.max(0, fraction)) * durationSeconds;
}

/** Where a seek key press lands (5 s steps, Home, End), or null for any other key. Stays inside the track. */
export function keyboardSeek(key: string, positionSeconds: number, durationSeconds: number): number | null {
  const step = 5;
  let target: number;
  switch (key) {
    case 'ArrowLeft':
    case 'ArrowDown':
      target = positionSeconds - step;
      break;
    case 'ArrowRight':
    case 'ArrowUp':
      target = positionSeconds + step;
      break;
    case 'Home':
      target = 0;
      break;
    case 'End':
      target = durationSeconds;
      break;
    default:
      return null;
  }
  return Math.min(Math.max(0, durationSeconds), Math.max(0, target));
}

/** The next player after `currentId`, wrapping round; undefined when there is nothing to switch to. */
export function nextSessionId(sessions: readonly MediaSession[] | undefined, currentId: string | undefined): string | undefined {
  if (!sessions || sessions.length < 2) return undefined;
  const index = sessions.findIndex((session) => session.id === currentId);
  return sessions[(index + 1) % sessions.length]?.id;
}

/** Mirrors the host's cycle (none, all, one) so the button can answer before the host does. */
export function nextRepeat(mode: RepeatMode): RepeatMode {
  return mode === 'none' ? 'list' : mode === 'list' ? 'track' : 'none';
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
const COMPACT_PLAYER_SIZE = { width: 208, height: 38 } as const;
/** The player in the small layouts. Keep in sync with the `data-pill` rules in styles.css. */
const PLAYER_SHAPE_SIZES = {
  // The disc and the look concentric with the pill's round ends: 3px inside the border, 10px between them.
  mini: { width: 78, height: 38 },
  circle: { width: 38, height: 38 },
  disc: { width: 38, height: 38 },
  wave: { width: 140, height: 38 },
} as const;

/** What draws the beat in each layout; the disc alone has nothing, so it never listens to the audio. */
function createCompactViz(shape: PillShape): ReturnType<typeof createVisualizerCanvas> | undefined {
  switch (shape) {
    case 'full':
    case 'mini':
      return createVisualizerCanvas();
    case 'wave':
      return createBarsCanvas(16, 84, 20);
    case 'circle': {
      // The pill's height inside its borders, with the disc on top of the middle.
      const ring = createVisualizerCanvas(36);
      return { canvas: ring.canvas, draw: (style, levels, t, color) => ring.draw(ringStyle(style), levels, t, color) };
    }
    case 'disc':
      return undefined;
  }
}

const ICONS = {
  previous: 'M6 6h2v12H6zM9.5 12l8.5 6V6z',
  next: 'M16 6h2v12h-2zM6 18l8.5-6L6 6z',
  play: 'M8 5v14l11-7z',
  pause: 'M6 5h4v14H6zM14 5h4v14h-4z',
  note: 'M12 3v10.55A4 4 0 1 0 14 17V7h4V3h-6z',
  shuffle: 'M10.59 9.17 5.41 4 4 5.41l5.17 5.17 1.42-1.41zM14.5 4l2.04 2.04L4 18.59 5.41 20 17.96 7.46 20 9.5V4h-5.5zm.33 9.41-1.41 1.41 3.13 3.13L14.5 20H20v-5.5l-2.04 2.04-3.13-3.13z',
  repeat: 'M7 7h10v3l4-4-4-4v3H5v6h2V7zm10 10H7v-3l-4 4 4 4v-3h12v-6h-2v4z',
  repeatOne: 'M7 7h10v3l4-4-4-4v3H5v6h2V7zm10 10H7v-3l-4 4 4 4v-3h12v-6h-2v4zm-4-2V9h-1l-2 1v1h1.5v4H13z',
  swap: 'M6.99 11 3 15l3.99 4v-3H14v-2H6.99v-3zM21 9l-3.99-4v3H10v2h7.01v3L21 9z',
  wave: 'M7 18h2V6H7v12zm4 4h2V2h-2v20zm-8-8h2v-4H3v4zm12 4h2V6h-2v12zm4-8v4h2v-4h-2z',
} as const;

export const nowPlayingWidget: Widget = {
  id: 'nowplaying',

  /** While something is playing (or recently paused) the compact pill becomes the player. */
  compact: {
    label: 'music',
    priority: 10,
    size: COMPACT_PLAYER_SIZE,
    shapeSizes: PLAYER_SHAPE_SIZES,
    observe: ({ bridge }, setActive) => {
      // A new track (or music starting) is worth a look at its title, even on a small pill.
      let active = false;
      const peek = createPeek(() => setActive(active, { wide: false }));
      const unsubscribe = getMediaStore(bridge).subscribe((snapshot) => {
        active = isCompactActive(snapshot, performance.now());
        setActive(active, { wide: peek.update(active ? trackKey(snapshot.state) : '') });
      });
      return () => {
        peek.stop();
        unsubscribe();
      };
    },
  },

  /** The compact player pill: spinning disc with a progress ring, scrolling title, equalizer. */
  renderCompact(root, { bridge, visibility, shape }) {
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

    const text = div('npc-text', view);
    const title = div('npc-title', text);
    const titleText = document.createElement('span');
    titleText.className = 'npc-title-text';
    title.append(titleText);
    const sub = div('npc-sub', text);

    root.replaceChildren(view);

    // The visualizer mirrors the disc on the other side of the pill. Its look is the user's choice (see
    // visualizer.ts) and its form follows the pill's layout; real audio drives it when the host can supply a
    // spectrum, see setMode.
    let layout: PillShape = 'full';
    let viz: ReturnType<typeof createVisualizerCanvas> | undefined;

    let lastKey = '';
    let ticker: ReturnType<typeof setInterval> | undefined;
    let flashTimer: ReturnType<typeof setTimeout> | undefined;
    let latest: MediaSnapshot | undefined;
    let disposed = false;

    const spectrum = getSpectrumStore(bridge);
    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    let visible = visibility?.isVisible() ?? true;
    let releaseSpectrum: (() => void) | undefined;

    let vizStyle: VisualizerStyle = DEFAULT_VISUALIZER;
    let vizColor = '#fff';
    let vizMode: 'flat' | 'live' | 'sim' | 'still' = 'flat';
    let vizTarget: readonly number[] = FLAT_LEVELS;
    let vizShown: number[] = [...FLAT_LEVELS];
    let vizFrame: number | undefined;
    let vizLastAt = 0;

    const drawViz = (now: number): void => viz?.draw(vizStyle, vizShown, now / 1000, vizColor);

    /** One animation frame (about 30 a second). Goes on while the levels move and stops once they have settled. */
    const vizStep = (now: number): void => {
      vizFrame = undefined;
      if (disposed) return;
      if (now - vizLastAt < 28) {
        vizFrame = requestAnimationFrame(vizStep);
        return;
      }
      const dt = vizLastAt === 0 ? 1 / 30 : Math.min(0.25, (now - vizLastAt) / 1000);
      vizLastAt = now;
      const target = vizMode === 'sim' ? simLevels(now / 1000) : vizTarget;
      vizShown = smoothLevels(vizShown, target, dt);
      drawViz(now);
      const settled = vizShown.every((level, i) => Math.abs(level - (target[i] ?? 0)) < 0.01);
      if (vizMode === 'live' || vizMode === 'sim' || !settled) vizFrame = requestAnimationFrame(vizStep);
      else vizLastAt = 0;
    };

    /** Wakes the loop: it draws a frame, and carries on only while the levels are moving. */
    const refreshViz = (): void => {
      if (!disposed) vizFrame ??= requestAnimationFrame(vizStep);
    };

    const stopWatchingStyle = getVisualizerStyleStore(bridge).subscribe((next) => {
      vizStyle = next;
      refreshViz();
    });

    /**
     * What the visualizer shows: the real spectrum when the host supplies one ('live'), made-up levels when it
     * cannot ('sim'), a steady frame for reduced motion ('still'), and the resting look when nothing is playing
     * or the host has not answered yet ('flat').
     */
    const setMode = (snapshot: SpectrumSnapshot | undefined): void => {
      const playing = latest?.state?.isPlaying === true;
      let mode: typeof vizMode = 'flat';
      if (playing && reducedMotion.matches) mode = 'still';
      else if (playing && snapshot?.available === true) mode = 'live';
      else if (playing && snapshot?.available === false) mode = 'sim';

      vizMode = mode;
      if (viz) viz.canvas.dataset.mode = mode;
      vizTarget = mode === 'live' ? (snapshot?.bands ?? FLAT_LEVELS) : mode === 'still' ? STILL_LEVELS : FLAT_LEVELS;
      refreshViz();
    };

    /** Listen to the audio only while the visualizer is on screen, moving, and allowed to. */
    const syncSpectrum = (): void => {
      const wanted = latest?.state?.isPlaying === true && visible && !reducedMotion.matches && viz !== undefined;
      if (wanted && !releaseSpectrum) {
        releaseSpectrum = spectrum.acquire(setMode);
      } else if (!wanted && releaseSpectrum) {
        releaseSpectrum();
        releaseSpectrum = undefined;
      }
      if (!wanted) setMode(undefined);
    };

    const stopWatchingVisibility = visibility?.subscribe((nowVisible) => {
      visible = nowVisible;
      syncSpectrum();
    });

    /** Swaps the canvas for the one the layout draws the beat on. */
    const setLayout = (next: PillShape): void => {
      layout = next;
      viz?.canvas.remove();
      viz = createCompactViz(layout);
      if (viz) {
        viz.canvas.className = 'npc-viz';
        viz.canvas.dataset.mode = vizMode;
        view.append(viz.canvas);
      }
      syncSpectrum();
      refreshViz();
    };
    setLayout(shape?.get() ?? 'full');
    const stopWatchingShape = shape?.subscribe(setLayout);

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

    // A small pill hides the title, so it cannot be measured then: fit it again whenever its box gets a width.
    const titleResized = new ResizeObserver(() => {
      title.classList.remove('npc-scroll');
      measureTitle();
    });
    titleResized.observe(title);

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
      view.style.setProperty('--accent', snapshot.accent ?? '#fff');
      vizColor = snapshot.accent ?? '#fff';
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
      syncSpectrum();
    };

    const unsubscribe = getMediaStore(bridge).subscribe(paint);
    return () => {
      disposed = true;
      clearInterval(ticker);
      clearTimeout(flashTimer);
      titleResized.disconnect();
      releaseSpectrum?.();
      releaseSpectrum = undefined;
      if (vizFrame !== undefined) cancelAnimationFrame(vizFrame);
      stopWatchingStyle();
      stopWatchingVisibility?.();
      stopWatchingShape?.();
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
    const artistEl = document.createElement('span');
    artistEl.className = 'np-artist';
    // The app name doubles as the player switcher when more than one player is open.
    const playerEl = document.createElement('button');
    playerEl.type = 'button';
    playerEl.className = 'np-player';
    sub.append(artistEl, playerEl);

    const controls = div('np-controls', view);
    const previous = button('Previous', controls);
    previous.append(icon(ICONS.previous));
    const playPause = button('Play or pause', controls);
    playPause.classList.add('np-main');
    const next = button('Next', controls);
    next.append(icon(ICONS.next));

    // [shuffle] 0:05 ───●─── 11:31 [repeat]; the two buttons only exist for players that support them.
    const progress = div('np-progress', view);
    const shuffleBtn = button('Shuffle', progress);
    shuffleBtn.classList.add('np-mode');
    shuffleBtn.append(icon(ICONS.shuffle));
    const elapsedLabel = div('np-time', progress);
    const seek = div('np-seek', progress);
    seek.setAttribute('role', 'slider');
    seek.setAttribute('aria-label', 'Seek');
    seek.tabIndex = 0;
    const bar = div('np-bar', seek);
    const fill = div('np-fill', bar);
    const thumb = div('np-thumb', seek);
    const durationLabel = div('np-time np-duration', progress);
    const repeatBtn = button('Repeat', progress);
    repeatBtn.classList.add('np-mode');

    root.replaceChildren(view);

    const store = getMediaStore(bridge);
    let latest: MediaSnapshot = store.snapshot;
    let ticker: ReturnType<typeof setInterval> | undefined;
    let dragFraction: number | null = null;
    let disposed = false;

    // Visualizer style: a small button in the gutter opens a strip of live previews over the title and controls.
    // The previews use made-up levels and never listen to the audio: only the visible compact pill may start
    // the capture (ADR-10).
    const styleStore = getVisualizerStyleStore(bridge);
    const vizButton = button('Visualizer style', view, 'np-viz-button');
    vizButton.append(icon(ICONS.wave));
    vizButton.setAttribute('aria-expanded', 'false');
    const vizPanel = div('np-viz-panel', view);
    vizPanel.hidden = true;
    vizPanel.setAttribute('role', 'group');
    vizPanel.setAttribute('aria-label', 'Visualizer style');
    const tileRow = div('np-viz-tiles', vizPanel);
    const tiles = VISUALIZER_STYLES.map(({ id, label }) => {
      const tile = button(label, tileRow, 'np-viz-tile');
      const art = createVisualizerCanvas();
      tile.append(art.canvas);
      tile.addEventListener('click', () => {
        styleStore.set(id);
        closePicker();
      });
      return { id, tile, art };
    });
    // Sensitivity: how hard the visualizer reacts to the beat. The host applies it to the real audio the next time
    // the pill listens; the previews bend their made-up levels the same way, so the slider has a visible effect.
    const sensitivityRow = div('np-viz-sens', vizPanel);
    const sensitivityLabel = document.createElement('label');
    sensitivityLabel.textContent = 'Sensitivity';
    const slider = document.createElement('input');
    slider.type = 'range';
    slider.min = String(SENSITIVITY.min);
    slider.max = String(SENSITIVITY.max);
    slider.step = String(SENSITIVITY.step);
    slider.value = String(styleStore.sensitivity);
    slider.setAttribute('aria-label', 'Visualizer sensitivity');
    sensitivityLabel.append(slider);
    const sensitivityValue = div('np-viz-sens-value', sensitivityRow);
    sensitivityRow.prepend(sensitivityLabel);
    slider.addEventListener('input', () => styleStore.setSensitivity(Number(slider.value), false));
    slider.addEventListener('change', () => styleStore.setSensitivity(Number(slider.value)));
    let shownSensitivity: number = styleStore.sensitivity;

    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    let previewFrame: number | undefined;
    let shownStyle: VisualizerStyle = styleStore.style;

    const drawPreviews = (now: number): void => {
      const base = reducedMotion.matches ? STILL_LEVELS : simLevels(now / 1000);
      const levels = base.map((level) => level ** shownSensitivity);
      const color = latest.accent ?? '#fff';
      for (const { id, art } of tiles) art.draw(id, levels, now / 1000, color);
    };
    const previewLoop = (now: number): void => {
      previewFrame = undefined;
      if (disposed || vizPanel.hidden) return;
      drawPreviews(now);
      if (!reducedMotion.matches) previewFrame = requestAnimationFrame(previewLoop);
    };
    const markCurrent = (): void => {
      for (const { id, tile } of tiles) {
        tile.classList.toggle('on', id === shownStyle);
        tile.setAttribute('aria-pressed', String(id === shownStyle));
      }
    };
    const onEscape = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') closePicker();
    };
    function closePicker(): void {
      vizPanel.hidden = true;
      vizButton.classList.remove('on');
      vizButton.setAttribute('aria-expanded', 'false');
      document.removeEventListener('keydown', onEscape);
      if (previewFrame !== undefined) cancelAnimationFrame(previewFrame);
      previewFrame = undefined;
    }
    function openPicker(): void {
      vizPanel.hidden = false;
      vizButton.classList.add('on');
      vizButton.setAttribute('aria-expanded', 'true');
      document.addEventListener('keydown', onEscape);
      drawPreviews(performance.now());
      previewFrame ??= requestAnimationFrame(previewLoop);
    }
    vizButton.addEventListener('click', () => (vizPanel.hidden ? openPicker() : closePicker()));
    const stopWatchingStyle = styleStore.subscribe((style, sensitivity) => {
      shownStyle = style;
      shownSensitivity = sensitivity;
      slider.value = String(sensitivity);
      sensitivityValue.textContent = sensitivity.toFixed(1);
      markCurrent();
      if (reducedMotion.matches && !vizPanel.hidden) drawPreviews(performance.now());
    });

    const paintProgress = (): void => {
      const state = latest.state;
      if (!state) {
        elapsedLabel.textContent = '';
        durationLabel.textContent = '';
        fill.style.transform = 'scaleX(0)';
        thumb.style.left = '0%';
        return;
      }
      const duration = state.durationSeconds;
      const fraction = dragFraction ?? progressFraction(currentPosition(state, latest.receivedAt, performance.now()), duration);
      elapsedLabel.textContent = formatTrackTime(fraction * duration);
      durationLabel.textContent = duration > 0 ? formatTrackTime(duration) : '';
      fill.style.transform = `scaleX(${fraction})`;
      thumb.style.left = `${fraction * 100}%`;
      seek.setAttribute('aria-valuenow', String(Math.round(fraction * duration)));
    };

    const paint = (snapshot: MediaSnapshot): void => {
      if (disposed) return;
      latest = snapshot;
      const state = snapshot.state;
      const sessions = state?.sessions ?? [];
      const canSwitch = sessions.length > 1;
      const canSeek = state?.canSeek === true && state.durationSeconds > 0;

      view.classList.toggle('np-idle', state === null);
      view.style.setProperty('--accent', snapshot.accent ?? '#fff');
      title.textContent = state?.title ?? 'Nothing playing';
      artistEl.textContent = state?.artist ?? '';

      playerEl.hidden = !state?.sourceApp;
      playerEl.replaceChildren(document.createTextNode(state?.sourceApp ?? ''));
      if (canSwitch) playerEl.append(icon(ICONS.swap));
      playerEl.disabled = !canSwitch;
      playerEl.classList.toggle('np-player-multi', canSwitch);
      playerEl.title = canSwitch ? `Switch player (${sessions.length} open)` : '';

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

      seek.classList.toggle('np-readonly', !canSeek);
      seek.setAttribute('aria-disabled', String(!canSeek));
      seek.setAttribute('aria-valuemin', '0');
      seek.setAttribute('aria-valuemax', String(Math.round(state?.durationSeconds ?? 0)));

      // The mode buttons keep their grid cells while either one exists, so the bar does not shift.
      const hasShuffle = state?.shuffle !== undefined;
      const hasRepeat = state?.repeat !== undefined;
      const anyMode = hasShuffle || hasRepeat;
      progress.classList.toggle('np-with-modes', anyMode);
      shuffleBtn.hidden = !anyMode;
      repeatBtn.hidden = !anyMode;
      shuffleBtn.style.visibility = hasShuffle ? '' : 'hidden';
      repeatBtn.style.visibility = hasRepeat ? '' : 'hidden';
      shuffleBtn.classList.toggle('on', state?.shuffle === true);
      shuffleBtn.setAttribute('aria-pressed', String(state?.shuffle === true));
      shuffleBtn.title = state?.shuffle ? 'Shuffle: on' : 'Shuffle: off';
      const repeat = state?.repeat ?? 'none';
      repeatBtn.replaceChildren(icon(repeat === 'track' ? ICONS.repeatOne : ICONS.repeat));
      repeatBtn.classList.toggle('on', repeat !== 'none');
      repeatBtn.title = repeat === 'none' ? 'Repeat: off' : repeat === 'list' ? 'Repeat: all' : 'Repeat: one';

      // Only tick while something is actually advancing.
      clearInterval(ticker);
      ticker = state?.isPlaying ? setInterval(paintProgress, 500) : undefined;
      paintProgress();
    };

    const send = (channel: string, payload?: unknown): void => {
      bridge.request(channel, payload).catch((error: unknown) => console.error(`${channel} failed`, error));
    };

    /** Jumps to a position now (so it feels instant); the host's media.changed event confirms it. */
    const seekTo = (seconds: number): void => {
      const state = latest.state;
      if (!state?.canSeek) return;
      store.setLocal({ ...state, positionSeconds: seconds });
      send('media.seek', { positionSeconds: seconds });
    };

    const fractionAt = (event: PointerEvent): number => {
      const rect = bar.getBoundingClientRect();
      return fractionFromPointer(event.clientX, rect.left, rect.width);
    };

    seek.addEventListener('pointerdown', (event) => {
      const state = latest.state;
      if (!state?.canSeek || !(state.durationSeconds > 0)) return;
      seek.setPointerCapture(event.pointerId);
      dragFraction = fractionAt(event);
      paintProgress();
    });
    seek.addEventListener('pointermove', (event) => {
      if (dragFraction === null) return;
      dragFraction = fractionAt(event);
      paintProgress();
    });
    seek.addEventListener('pointerup', (event) => {
      if (dragFraction === null) return;
      const state = latest.state;
      const fraction = fractionAt(event);
      dragFraction = null;
      if (state) seekTo(seekSeconds(fraction, state.durationSeconds));
    });
    seek.addEventListener('pointercancel', () => {
      dragFraction = null;
      paintProgress();
    });
    seek.addEventListener('keydown', (event) => {
      const state = latest.state;
      if (!state?.canSeek || !(state.durationSeconds > 0)) return;
      const position = currentPosition(state, latest.receivedAt, performance.now());
      const target = keyboardSeek(event.key, position, state.durationSeconds);
      if (target === null) return;
      event.preventDefault();
      seekTo(target);
    });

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

    shuffleBtn.addEventListener('click', () => {
      const state = latest.state;
      if (state?.shuffle === undefined) return;
      store.setLocal({ ...state, shuffle: !state.shuffle });
      send('media.toggleShuffle');
    });
    repeatBtn.addEventListener('click', () => {
      const state = latest.state;
      if (state?.repeat === undefined) return;
      store.setLocal({ ...state, repeat: nextRepeat(state.repeat) });
      send('media.cycleRepeat');
    });
    playerEl.addEventListener('click', () => {
      const state = latest.state;
      const target = nextSessionId(state?.sessions, state?.sessionId);
      if (target) send('media.selectSession', { sessionId: target });
    });

    const unsubscribe = store.subscribe(paint);
    return () => {
      disposed = true;
      clearInterval(ticker);
      closePicker();
      stopWatchingStyle();
      unsubscribe();
    };
  },
};

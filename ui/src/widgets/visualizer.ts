/**
 * The audio visualizer next to the disc in the player pill. Six looks share one tiny renderer: each look turns five
 * band levels (bass first, 0..1) into a list of simple shapes in a 30x30 space, and one function paints them on a
 * canvas. Keeping the geometry pure makes the looks easy to test and to tune.
 */

export const VISUALIZER_STYLES = [
  { id: 'framed', label: 'Framed bars' },
  { id: 'sunburst', label: 'Sunburst' },
  { id: 'segments', label: 'Segmented ring' },
  { id: 'breathing', label: 'Breathing ring' },
  { id: 'blob', label: 'Soft blob' },
  { id: 'dots', label: 'Dot ring' },
] as const;

export type VisualizerStyle = (typeof VISUALIZER_STYLES)[number]['id'];

/** Matches `VisualizerStyles.Default` in Core. */
export const DEFAULT_VISUALIZER: VisualizerStyle = 'framed';

/** Side of the square the looks are drawn in, in CSS pixels. Same footprint as the disc. */
export const VISUALIZER_SIZE = 30;
const C = VISUALIZER_SIZE / 2;

export function isVisualizerStyle(value: unknown): value is VisualizerStyle {
  return VISUALIZER_STYLES.some((style) => style.id === value);
}

/** What `visualizerStyle` in the settings means for the page: a known look, otherwise the default. */
export function visualizerStyleOrDefault(value: unknown): VisualizerStyle {
  return isVisualizerStyle(value) ? value : DEFAULT_VISUALIZER;
}

export type Shape =
  | { kind: 'line'; x1: number; y1: number; x2: number; y2: number; width: number; alpha: number }
  | { kind: 'arc'; r: number; from: number; to: number; width: number; alpha: number }
  | { kind: 'ring'; r: number; width: number; alpha: number }
  | { kind: 'disc'; x: number; y: number; r: number; alpha: number }
  | { kind: 'blob'; points: readonly (readonly [number, number])[]; fillAlpha: number; width: number };

const rad = (deg: number): number => (deg * Math.PI) / 180;
const clamp01 = (n: number): number => Math.min(1, Math.max(0, Number.isFinite(n) ? n : 0));

/** A point `r` from the centre, `deg` clockwise from the top. */
const at = (r: number, deg: number): [number, number] => [C + r * Math.sin(rad(deg)), C - r * Math.cos(rad(deg))];

/**
 * The level at `deg` clockwise from the top. The bands are mirrored about the vertical axis: bass at the top,
 * treble at the bottom, so every look is left-right symmetrical.
 */
export function interpLevel(bands: readonly number[], deg: number): number {
  const last = bands.length - 1;
  if (last < 0) return 0;
  const wrapped = ((deg % 360) + 360) % 360;
  const x = (Math.min(wrapped, 360 - wrapped) / 180) * last;
  const i = Math.floor(x);
  const f = x - i;
  const a = clamp01(bands[i] ?? 0);
  const b = clamp01(bands[Math.min(i + 1, last)] ?? 0);
  return a + (b - a) * f;
}

type Look = (levels: readonly number[], t: number) => Shape[];

/** Five classic bars in a faint circle. Bass in the middle, treble toward the edges. */
const framed: Look = (b) => {
  const order = [3, 1, 0, 2, 4];
  const shapes: Shape[] = [{ kind: 'ring', r: 13.6, width: 1, alpha: 0.35 }];
  order.forEach((band, i) => {
    const h = 2.4 + clamp01(b[band] ?? 0) * 13;
    const x = C - 6.8 + i * 3.4;
    // A line with round caps, so the bar is `h` tall including the caps.
    shapes.push({ kind: 'line', x1: x, y1: C - h / 2 + 0.9, x2: x, y2: C + h / 2 - 0.9, width: 1.8, alpha: 1 });
  });
  return shapes;
};

/**
 * Rays around an empty centre. Few and thin enough that neighbours never touch, even at the inner end where they sit
 * closest (18 rays 1.3 wide on a radius of 7.5 leave 1.3 between them).
 */
const sunburst: Look = (b) => {
  const count = 18;
  return Array.from({ length: count }, (_, i): Shape => {
    const deg = (i * 360) / count;
    const [x1, y1] = at(7.5, deg);
    const [x2, y2] = at(7.5 + 1.2 + interpLevel(b, deg) * 5.4, deg);
    return { kind: 'line', x1, y1, x2, y2, width: 1.3, alpha: 1 };
  });
};

/**
 * Ten short arcs of a ring that swing outward, thicken a little and brighten with the sound. The widest an arc gets
 * (2.6) still leaves a gap to its neighbour, so the ring never melts into one band.
 */
const segments: Look = (b) =>
  Array.from({ length: 10 }, (_, i): Shape => {
    const centre = i * 36;
    const level = interpLevel(b, centre);
    return {
      kind: 'arc',
      r: 10.8 + level * 1.8,
      from: rad(centre - 90 - 9),
      to: rad(centre - 90 + 9),
      width: 1.2 + level * 1.4,
      alpha: 0.4 + level * 0.6,
    };
  });

/** One ring that swells with the bass, a faint outer echo that follows the mids and a dot for the highs. */
const breathing: Look = (b) => {
  const bass = clamp01(b[0] ?? 0);
  const mid = (clamp01(b[1] ?? 0) + clamp01(b[2] ?? 0)) / 2;
  const high = (clamp01(b[3] ?? 0) + clamp01(b[4] ?? 0)) / 2;
  return [
    { kind: 'ring', r: 13.3, width: 0.8, alpha: 0.18 + mid * 0.4 },
    { kind: 'ring', r: 7.4 + bass * 3.6, width: 1.2 + bass * 0.8, alpha: 1 },
    { kind: 'disc', x: C, y: C, r: 1.3 + high * 1.7, alpha: 0.5 + high * 0.5 },
  ];
};

/** Like `interpLevel` but eased between bands, so a shape drawn from it has no corners at the bands. */
export function softLevel(bands: readonly number[], deg: number): number {
  const last = bands.length - 1;
  if (last < 0) return 0;
  const wrapped = ((deg % 360) + 360) % 360;
  const x = (Math.min(wrapped, 360 - wrapped) / 180) * last;
  const i = Math.floor(x);
  const f = x - i;
  const eased = f * f * (3 - 2 * f);
  const a = clamp01(bands[i] ?? 0);
  const c = clamp01(bands[Math.min(i + 1, last)] ?? 0);
  return a + (c - a) * eased;
}

/**
 * A soft closed shape that morphs with the music. Half of each point's reach comes from the overall loudness, so the
 * shape stays round and breathes rather than lurching to one side, and a slow wobble keeps it alive.
 */
const blob: Look = (b, t) => {
  const count = 72;
  const avg = b.length > 0 ? b.reduce((sum, level) => sum + clamp01(level), 0) / b.length : 0;
  const points = Array.from({ length: count }, (_, i): [number, number] => {
    const deg = (i * 360) / count;
    const level = 0.5 * avg + 0.5 * softLevel(b, deg);
    return at(6.8 + level * 5.6 + 0.35 * Math.sin(rad(deg) * 2 + t * 1.6), deg);
  });
  return [{ kind: 'blob', points, fillAlpha: 0.28, width: 1.2 }];
};

/** Twelve dots that swell and brighten. Even at their biggest (4.4 across) they sit 1.6 apart. */
const dots: Look = (b) =>
  Array.from({ length: 12 }, (_, i): Shape => {
    const deg = (i * 360) / 12;
    const level = interpLevel(b, deg);
    const [x, y] = at(12, deg);
    return { kind: 'disc', x, y, r: 0.9 + level * 1.3, alpha: 0.4 + level * 0.6 };
  });

const LOOKS: Record<VisualizerStyle, Look> = { framed, sunburst, segments, breathing, blob, dots };

/** The shapes for a look at the given band levels. `t` (seconds) only matters to looks with a slow wobble. */
export function visualizerShapes(style: VisualizerStyle, levels: readonly number[], t = 0): Shape[] {
  return LOOKS[style](levels, t);
}

/** How far from the centre a shape reaches, including its stroke, to check that a look stays inside the square. */
export function shapeReach(shape: Shape): number {
  switch (shape.kind) {
    case 'line':
      return Math.max(
        Math.hypot(shape.x1 - C, shape.y1 - C),
        Math.hypot(shape.x2 - C, shape.y2 - C),
      ) + shape.width / 2;
    case 'arc':
    case 'ring':
      return shape.r + shape.width / 2;
    case 'disc':
      return Math.hypot(shape.x - C, shape.y - C) + shape.r;
    case 'blob':
      return Math.max(...shape.points.map(([x, y]) => Math.hypot(x - C, y - C))) + shape.width / 2;
  }
}

/** The part of the 2D canvas API the painter uses, so tests can pass a recording stand-in. */
export type PaintContext = Pick<
  CanvasRenderingContext2D,
  | 'clearRect'
  | 'beginPath'
  | 'moveTo'
  | 'lineTo'
  | 'arc'
  | 'closePath'
  | 'stroke'
  | 'fill'
  | 'lineWidth'
  | 'lineCap'
  | 'lineJoin'
  | 'strokeStyle'
  | 'fillStyle'
  | 'globalAlpha'
>;

/** Paints `shapes` in `color`, after clearing the box (by default the 30x30 square of the looks). */
export function paintShapes(
  ctx: PaintContext,
  shapes: readonly Shape[],
  color: string,
  width = VISUALIZER_SIZE,
  height = VISUALIZER_SIZE,
): void {
  ctx.clearRect(0, 0, width, height);
  ctx.strokeStyle = color;
  ctx.fillStyle = color;
  ctx.lineCap = 'round';
  ctx.lineJoin = 'round';

  for (const shape of shapes) {
    ctx.globalAlpha = shape.kind === 'blob' ? 1 : shape.alpha;
    ctx.beginPath();
    switch (shape.kind) {
      case 'line':
        ctx.lineWidth = shape.width;
        ctx.moveTo(shape.x1, shape.y1);
        ctx.lineTo(shape.x2, shape.y2);
        ctx.stroke();
        break;
      case 'arc':
        ctx.lineWidth = shape.width;
        ctx.arc(C, C, shape.r, shape.from, shape.to);
        ctx.stroke();
        break;
      case 'ring':
        ctx.lineWidth = shape.width;
        ctx.arc(C, C, shape.r, 0, Math.PI * 2);
        ctx.stroke();
        break;
      case 'disc':
        ctx.arc(shape.x, shape.y, shape.r, 0, Math.PI * 2);
        ctx.fill();
        break;
      case 'blob':
        shape.points.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y)));
        ctx.closePath();
        ctx.globalAlpha = shape.fillAlpha;
        ctx.fill();
        ctx.globalAlpha = 1;
        ctx.lineWidth = shape.width;
        ctx.stroke();
        break;
    }
  }
  ctx.globalAlpha = 1;
}

/** The ring around the disc (Circle layout) needs an empty middle, which the framed bars do not have. */
export function ringStyle(style: VisualizerStyle): VisualizerStyle {
  return style === 'framed' ? 'sunburst' : style;
}

/**
 * Plain bars for the Wave layout, in a box of `width` by `height` CSS pixels. Bass in the middle, treble
 * toward the edges, like the framed look. There are more bars than bands, so each gets its own slow ripple, which
 * scales with the level and therefore keeps silence flat.
 */
export function barShapes(levels: readonly number[], count: number, width: number, height: number, t = 0): Shape[] {
  const pitch = width / count;
  const thickness = Math.min(3, pitch * 0.55);
  const rest = thickness + 0.6;
  return Array.from({ length: count }, (_, i): Shape => {
    const fromMiddle = count > 1 ? Math.abs((i / (count - 1)) * 2 - 1) : 0;
    const ripple = 0.8 + 0.2 * Math.sin(i * 2.3 + t * 5);
    const h = rest + softLevel(levels, fromMiddle * 180) * ripple * (height - rest);
    const x = pitch * (i + 0.5);
    const half = (h - thickness) / 2;
    return { kind: 'line', x1: x, y1: height / 2 - half, x2: x, y2: height / 2 + half, width: thickness, alpha: 1 };
  });
}

/** Draws one frame of a look. */
export function drawVisualizer(
  ctx: PaintContext,
  style: VisualizerStyle,
  levels: readonly number[],
  t: number,
  color: string,
): void {
  paintShapes(ctx, visualizerShapes(style, levels, t), color);
}

/**
 * Moves displayed levels toward their targets: quickly up, a little slower down, independent of the frame rate
 * (`dtSeconds` is the time since the last step). The host already smooths the levels it sends, so this only has to
 * fill in between its frames (about 30 a second); more smoothing here would make the look lag the music.
 * Always returns levels in 0..1.
 */
export function smoothLevels(
  shown: readonly number[],
  target: readonly number[],
  dtSeconds: number,
  attackSeconds = 0.02,
  releaseSeconds = 0.07,
): number[] {
  const dt = Math.max(0, Number.isFinite(dtSeconds) ? dtSeconds : 0);
  return target.map((goal, i) => {
    const from = clamp01(shown[i] ?? 0);
    const to = clamp01(goal);
    const tau = to > from ? attackSeconds : releaseSeconds;
    return clamp01(from + (to - from) * (1 - Math.exp(-dt / tau)));
  });
}

/** Made-up but music-like levels for when no real audio is available (and for the picker's previews). */
export function simLevels(t: number): number[] {
  const beat = Math.max(0, Math.sin(t * 6.2)) ** 3;
  const raw = [
    0.35 + 0.55 * beat,
    0.4 + 0.3 * Math.sin(t * 3.1) + 0.2 * beat,
    0.35 + 0.3 * Math.sin(t * 4.3 + 1),
    0.3 + 0.3 * Math.sin(t * 5.7 + 2),
    0.25 + 0.3 * Math.sin(t * 7.9 + 3),
  ];
  return raw.map((level, i) => clamp01(level + 0.1 * Math.sin(t * 23 + i * 2.1)));
}

/** A steady mid-level frame, for reduced motion. */
export const STILL_LEVELS: readonly number[] = [0.5, 0.5, 0.5, 0.5, 0.5];

/** Resting levels: paused, idle, or nothing heard yet. */
export const FLAT_LEVELS: readonly number[] = [0, 0, 0, 0, 0];

/**
 * A canvas of `cssWidth` by `cssHeight` whose shapes are given in a `width` by `height` space, sized for the
 * screen's pixel density.
 */
function createShapeCanvas(
  cssWidth: number,
  cssHeight: number,
  width: number,
  height: number,
): { canvas: HTMLCanvasElement; paint(shapes: readonly Shape[], color: string): void } {
  const canvas = document.createElement('canvas');
  canvas.style.width = `${cssWidth}px`;
  canvas.style.height = `${cssHeight}px`;
  canvas.setAttribute('aria-hidden', 'true');
  let ratio = 0;
  return {
    canvas,
    paint(shapes, color) {
      const ctx = canvas.getContext('2d');
      if (!ctx) return;
      const dpr = window.devicePixelRatio || 1;
      if (dpr !== ratio) {
        ratio = dpr;
        canvas.width = Math.round(cssWidth * dpr);
        canvas.height = Math.round(cssHeight * dpr);
      }
      ctx.setTransform((cssWidth * dpr) / width, 0, 0, (cssHeight * dpr) / height, 0, 0);
      paintShapes(ctx, shapes, color, width, height);
    },
  };
}

/** A canvas for one look, drawn in the 30x30 space whatever its CSS size. Call `draw` for each frame. */
export function createVisualizerCanvas(cssSize: number = VISUALIZER_SIZE): {
  canvas: HTMLCanvasElement;
  draw(style: VisualizerStyle, levels: readonly number[], t: number, color: string): void;
} {
  const { canvas, paint } = createShapeCanvas(cssSize, cssSize, VISUALIZER_SIZE, VISUALIZER_SIZE);
  return { canvas, draw: (style, levels, t, color) => paint(visualizerShapes(style, levels, t), color) };
}

/** A canvas for the plain bars, with the same `draw` as a look's; the chosen style does not change them. */
export function createBarsCanvas(
  count: number,
  width: number,
  height: number,
): ReturnType<typeof createVisualizerCanvas> {
  const { canvas, paint } = createShapeCanvas(width, height, width, height);
  return { canvas, draw: (_style, levels, t, color) => paint(barShapes(levels, count, width, height, t), color) };
}

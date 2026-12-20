import type { Bridge } from '../bridge';
import { button, div, span } from '../dom';
import type { Disposer } from '../widgets/types';
import { getShortcutsStore } from './shortcutsStore';
import { describeRow, firstProblem, secondsLeft } from './shortcutsView';

/** How long a message about the last change stays in the header before it goes back to the usual hint. */
const NOTICE_MS = 5000;
const HINT = 'Click Record, then press the keys. Esc cancels.';
const NO_RECORDER_HINT = 'Recording is not available here. Edit "shortcuts" in settings.json.';

/**
 * The Shortcuts page of the expanded island: one row per action with its key combination, a Record button (the host
 * listens for the next combination you press, because the island never takes keyboard focus), and Clear / Reset. The host
 * checks every combination against its safety rules and says why one was refused; that text shows in the header.
 */
export function renderShortcutsPage(root: HTMLElement, bridge: Bridge): Disposer {
  const store = getShortcutsStore(bridge);
  let recording: { id: string; startedAt: number } | undefined;
  let countdown: ReturnType<typeof setInterval> | undefined;
  let notice: { text: string; error: boolean } | undefined;
  let noticeTimer: ReturnType<typeof setTimeout> | undefined;
  let disposed = false;

  const view = div('set');
  const head = div('set-head', view);
  span('set-title', head).textContent = 'Shortcuts';
  const hint = span('set-hint sc-hint', head);
  const list = div('sc-list', view);
  list.dataset.wheelScroll = '';
  root.replaceChildren(view);

  const say = (text: string, error: boolean): void => {
    notice = { text, error };
    clearTimeout(noticeTimer);
    noticeTimer = setTimeout(() => {
      notice = undefined;
      drawHint();
    }, NOTICE_MS);
    drawHint();
  };

  const drawHint = (): void => {
    const state = store.state;
    const problem = state ? firstProblem(state.items) : undefined;
    let text = HINT;
    let error = false;
    if (notice) {
      ({ text, error } = notice);
    } else if (recording) {
      text = 'Press the keys you want (with Win, or Ctrl+Alt+Shift)...';
    } else if (problem) {
      text = `${problem.name}: ${problem.message ?? 'this shortcut does not work.'}`;
      error = true;
    } else if (state && !state.canRecord) {
      text = NO_RECORDER_HINT;
    }
    hint.textContent = text;
    hint.title = text;
    hint.classList.toggle('error', error);
  };

  const stopRecording = (): void => {
    recording = undefined;
    clearInterval(countdown);
    countdown = undefined;
  };

  const startRecording = (id: string): void => {
    recording = { id, startedAt: Date.now() };
    countdown = setInterval(draw, 250);
    draw();
    void store.record().then(async (binding) => {
      if (disposed) return;
      stopRecording();
      draw();
      if (binding === null) return;
      const problem = await store.set(id, binding);
      if (!disposed && problem) say(problem, true);
    });
  };

  const draw = (): void => {
    const state = store.state;
    list.replaceChildren();
    if (!state) {
      drawHint();
      return;
    }

    for (const item of state.items) {
      const row = describeRow(item);
      const isRecording = recording?.id === item.id;
      const line = div(row.problem ? 'sc-row bad' : 'sc-row', list);
      span('sc-name', line).textContent = item.name;

      const keys = div(row.problem ? 'sc-keys bad' : 'sc-keys', line);
      if (row.keys.length === 0) span('sc-none', keys).textContent = 'Not set';
      for (const key of row.keys) span('sc-key', keys).textContent = key;
      if (row.problem) {
        keys.title = row.detail ?? row.problem;
        keys.setAttribute('role', 'img');
        keys.setAttribute('aria-label', `${row.problem}: ${row.detail ?? ''}`);
      }

      const record = button(isRecording ? 'Cancel recording' : `Record a shortcut for ${item.name}`, line, isRecording ? 'sc-btn rec' : 'sc-btn');
      record.textContent = isRecording && recording ? `Press keys... ${secondsLeft(recording.startedAt, Date.now())}` : 'Record';
      record.disabled = !state.canRecord || (recording !== undefined && !isRecording);
      record.addEventListener('click', () => {
        if (isRecording) store.cancelRecord();
        else startRecording(item.id);
      });

      const clear = button(`Clear the shortcut for ${item.name}`, line, 'sc-icon');
      clear.textContent = '×';
      clear.disabled = !row.canClear || recording !== undefined;
      clear.addEventListener('click', () => {
        void store.set(item.id, null).then((problem) => {
          if (!disposed && problem) say(problem, true);
        });
      });

      const reset = button(`Use the default shortcut for ${item.name}`, line, 'sc-icon');
      reset.textContent = '↺';
      reset.disabled = !row.canReset || recording !== undefined;
      reset.addEventListener('click', () => {
        void store.reset(item.id).then((problem) => {
          if (!disposed && problem) say(problem, true);
        });
      });
    }
    drawHint();
  };

  const stop = store.subscribe(draw);
  return () => {
    // Leaving the page (or closing the island) must not leave the host listening to the keyboard.
    if (recording !== undefined) store.cancelRecord();
    disposed = true;
    stop();
    stopRecording();
    clearTimeout(noticeTimer);
    view.remove();
  };
}

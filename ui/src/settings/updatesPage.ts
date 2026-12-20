import type { Bridge } from '../bridge';
import { button, div, span } from '../dom';
import { patchSettings } from '../settingsWriter';
import { getUpdateStore } from '../updates/updateStore';
import { describeUpdate } from '../updates/updateView';
import type { Disposer } from '../widgets/types';

/**
 * The Updates page of the expanded island: whether Peninsula looks for a new version once a day (off until you turn it
 * on, because that is the only thing the app ever sends over the network), the state of the last check, and a button
 * to check now or install what was found. Clicks only: the island never takes keyboard focus.
 */
export function renderUpdatesPage(root: HTMLElement, bridge: Bridge): Disposer {
  const store = getUpdateStore(bridge);
  let checksOn = false;
  let disposed = false;

  const view = div('set');
  const head = div('set-head', view);
  span('set-title', head).textContent = 'Updates';
  const version = span('set-hint', head);

  const row = div('set-row', view);
  const toggle = button('Check for updates once a day', row, 'set-switch');
  toggle.setAttribute('role', 'switch');
  toggle.append(span('set-knob'));
  span('set-name', row).textContent = 'Check for updates once a day';

  const status = div('upd-status', view);
  const note = div('upd-note', view);
  const bar = div('upd-bar', view);
  const fill = div('upd-fill', bar);
  const actions = div('upd-actions', view);
  const check = button('Check now', actions, 'upd-button');
  check.textContent = 'Check now';
  const install = button('Install and restart', actions, 'upd-button primary');
  install.textContent = 'Install and restart';
  root.replaceChildren(view);

  const draw = (): void => {
    const state = store.state;
    const described = describeUpdate(state, checksOn);
    toggle.setAttribute('aria-checked', String(checksOn));
    toggle.disabled = state !== null && !state.supported;
    version.textContent = state ? `Version ${state.currentVersion}` : '';
    status.textContent = described.status;
    note.textContent = described.note ?? '';
    bar.hidden = described.percent === null;
    fill.style.width = `${described.percent ?? 0}%`;
    check.disabled = !described.canCheck;
    install.hidden = !described.canInstall;
  };

  toggle.addEventListener('click', () => {
    checksOn = !checksOn;
    draw();
    void patchSettings(bridge, { checkForUpdates: checksOn });
  });
  check.addEventListener('click', () => store.check());
  install.addEventListener('click', () => store.install());

  bridge
    .request<{ checkForUpdates?: boolean }>('settings.get')
    .then((settings) => {
      if (disposed) return;
      checksOn = settings.checkForUpdates === true;
      draw();
    })
    .catch((error: unknown) => console.error('Reading settings failed', error));

  const stop = store.subscribe(draw);
  return () => {
    disposed = true;
    stop();
    view.remove();
  };
}

import { button, div, icon, span } from '../dom';
import { ageLabel, getClipboardStore, oneLine, summary, type ClipboardItem, type ClipboardState } from './clipboardStore';
import type { Widget } from './types';

const ICONS = {
  clipboard:
    'M19 2h-4.18C14.4.84 13.3 0 12 0c-1.3 0-2.4.84-2.82 2H5c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zm-7 0c.55 0 1 .45 1 1s-.45 1-1 1-1-.45-1-1 .45-1 1-1zm7 18H5V4h2v3h10V4h2v16z',
  pin: 'M16 9V4h1c.55 0 1-.45 1-1s-.45-1-1-1H7c-.55 0-1 .45-1 1s.45 1 1 1h1v5c0 1.66-1.34 3-3 3v2h5.97v7l1 1 1-1v-7H19v-2c-1.66 0-3-1.34-3-3z',
  close: 'M19 6.41 17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z',
  sweep: 'M15 16h4v2h-4zm0-8h7v2h-7zm0 4h6v2h-6zM3 18c0 1.1.9 2 2 2h6c1.1 0 2-.9 2-2V8H3v10zM14 5h-3l-1-1H6L5 5H2v2h12z',
} as const;

/** How long a row shows that it was pasted. */
const PASTED_FLASH_MS = 650;

export const clipboardWidget: Widget = {
  id: 'clipboard',

  /** The clipboard never claims the compact pill, so this is only a fallback the island never normally mounts. */
  renderCompact(root, { bridge }) {
    const pill = div('cb-pill');
    pill.append(icon(ICONS.clipboard));
    const label = span('cb-pill-text', pill);
    root.replaceChildren(pill);
    return getClipboardStore(bridge).subscribe((state) => {
      label.textContent = state ? String(state.items.length) : '';
    });
  },

  renderExpanded(root, { bridge }) {
    const view = div('cb');
    const head = div('cb-head', view);
    const mark = span('cb-mark', head);
    mark.append(icon(ICONS.clipboard));
    span('cb-title', head).textContent = 'Clipboard';
    const count = span('cb-count', head);
    const clear = button('Clear everything except pinned items', head, 'cb-clear');
    clear.append(icon(ICONS.sweep));
    const list = div('cb-list', view);
    list.dataset.wheelScroll = ''; // the island lets the wheel scroll this list before it turns the page
    root.replaceChildren(view);

    const store = getClipboardStore(bridge);
    let flashId: string | undefined;
    let flashTimer: ReturnType<typeof setTimeout> | undefined;
    let latest: ClipboardState | null = null;

    const renderRow = (item: ClipboardItem): HTMLElement => {
      const row = div('cb-row');
      row.setAttribute('role', 'button');
      row.tabIndex = -1;
      row.title = 'Paste';
      row.classList.toggle('cb-pinned', item.pinned);
      row.classList.toggle('cb-pasted', item.id === flashId);

      const pin = button(item.pinned ? 'Unpin' : 'Pin', row, 'cb-pin');
      pin.append(icon(ICONS.pin));
      pin.setAttribute('aria-pressed', String(item.pinned));
      span('cb-text', row).textContent = oneLine(item.preview) || '(blank)';
      span('cb-age', row).textContent = ageLabel(item.capturedAt, Date.now());
      const remove = button('Remove', row, 'cb-remove');
      remove.append(icon(ICONS.close));

      pin.addEventListener('click', (event) => {
        event.stopPropagation();
        store.pin(item.id, !item.pinned);
      });
      remove.addEventListener('click', (event) => {
        event.stopPropagation();
        store.remove(item.id);
      });
      row.addEventListener('click', () => {
        flashId = item.id;
        clearTimeout(flashTimer);
        flashTimer = setTimeout(() => {
          flashId = undefined;
          paint(latest);
        }, PASTED_FLASH_MS);
        store.paste(item.id);
        paint(latest);
      });
      return row;
    };

    const paint = (state: ClipboardState | null): void => {
      latest = state;
      count.textContent = summary(state);
      const items = state?.supported && state.capturing ? state.items : [];
      clear.disabled = !items.some((item) => !item.pinned);
      const scroll = list.scrollTop;
      if (items.length === 0) {
        const note = div('cb-empty');
        note.textContent = !state
          ? ''
          : !state.supported
            ? 'Clipboard history needs Windows.'
            : !state.capturing
              ? 'Clipboard history is off.'
              : 'Copy some text and it shows up here. Click an item to paste it.';
        list.replaceChildren(note);
      } else {
        list.replaceChildren(...items.map(renderRow));
        list.scrollTop = scroll;
      }
    };

    clear.addEventListener('click', () => store.clear());
    const unsubscribe = store.subscribe(paint);
    const ageTimer = setInterval(() => paint(latest), 30_000); // keeps "5m" honest while the page stays open
    return () => {
      clearTimeout(flashTimer);
      clearInterval(ageTimer);
      unsubscribe();
    };
  },
};

import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import { createMockBridge } from '../bridge';
import { ShortcutsStore } from './shortcutsStore';
import type { ShortcutsState } from './shortcutsView';

describe('ShortcutsStore', () => {
  it('reads the state when the first listener appears and follows shortcuts.changed', async () => {
    const bridge = createMockBridge();
    const store = new ShortcutsStore(bridge);
    const seen: Array<ShortcutsState | null> = [];

    const stop = store.subscribe((state) => seen.push(state));
    await vi.waitFor(() => expect(store.state).not.toBeNull());
    expect(seen[0]).toBeNull();

    await store.set('nextPage', 'Win+Alt+J');
    expect(store.state?.items.find((item) => item.id === 'nextPage')?.binding).toBe('Win+Alt+J');

    bridge.emit('shortcuts.changed', { canRecord: false, items: [] });
    expect(store.state).toEqual({ canRecord: false, items: [] });

    stop();
    bridge.emit('shortcuts.changed', { canRecord: true, items: [] });
    expect(store.state?.canRecord).toBe(false); // no longer listening
  });

  it('answers a refused change with the host reason and keeps the state', async () => {
    const store = new ShortcutsStore(createMockBridge());
    store.subscribe(() => {});
    await vi.waitFor(() => expect(store.state).not.toBeNull());

    const problem = await store.set('nextPage', 'Ctrl+C');

    expect(problem).toMatch(/Windows key/);
    expect(store.state?.items.find((item) => item.id === 'nextPage')?.binding).toBeNull();
  });

  it('resolves null when a change worked, and record gives the combination or null', async () => {
    const bridge: Bridge = {
      request: async <T>(channel: string) => {
        if (channel === 'shortcuts.record') return { binding: 'Win+Alt+K' } as T;
        return { canRecord: true, items: [] } as T;
      },
      on: () => () => {},
    };
    const store = new ShortcutsStore(bridge);

    expect(await store.set('x', 'Win+Alt+J')).toBeNull();
    expect(await store.reset('x')).toBeNull();
    expect(await store.record()).toBe('Win+Alt+K');
  });

  it('treats a failed recording as cancelled', async () => {
    const quiet = vi.spyOn(console, 'error').mockImplementation(() => {});
    const store = new ShortcutsStore({ request: () => Promise.reject(new Error('boom')), on: () => () => {} });

    expect(await store.record()).toBeNull();
    quiet.mockRestore();
  });
});

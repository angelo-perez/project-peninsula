import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from './bridge';
import { patchSettings } from './settingsWriter';

function slowBridge(initial: Record<string, unknown>) {
  let stored = { ...initial };
  const updates: Record<string, unknown>[] = [];
  const bridge: Bridge = {
    request: async <T>(channel: string, payload?: unknown) => {
      await new Promise((resolve) => setTimeout(resolve, 5));
      if (channel === 'settings.get') return { ...stored } as T;
      if (channel === 'settings.update') {
        stored = { ...(payload as Record<string, unknown>) };
        updates.push(stored);
        return stored as T;
      }
      throw new Error(`unexpected ${channel}`);
    },
    on: () => () => {},
  };
  return { bridge, updates, current: () => stored };
}

describe('patchSettings', () => {
  it('changes only the given keys', async () => {
    const { bridge, current } = slowBridge({ a: 1, b: { c: 2 } });
    await patchSettings(bridge, { a: 9 });
    expect(current()).toEqual({ a: 9, b: { c: 2 } });
  });

  it('runs overlapping patches one after another, so none is lost', async () => {
    const { bridge, current, updates } = slowBridge({ base: true });
    await Promise.all([patchSettings(bridge, { x: 1 }), patchSettings(bridge, { y: 2 }), patchSettings(bridge, { x: 3 })]);

    expect(updates).toHaveLength(3);
    expect(current()).toEqual({ base: true, x: 3, y: 2 });
  });

  it('logs a failure instead of throwing, and keeps the queue going', async () => {
    const quiet = vi.spyOn(console, 'error').mockImplementation(() => {});
    let failing = true;
    const { bridge, current } = slowBridge({});
    const flaky: Bridge = {
      ...bridge,
      request: (channel, payload) => {
        if (failing) {
          failing = false;
          return Promise.reject(new Error('offline'));
        }
        return bridge.request(channel, payload);
      },
    };

    await patchSettings(flaky, { a: 1 });
    expect(quiet).toHaveBeenCalled();
    await patchSettings(flaky, { b: 2 });
    expect(current()).toEqual({ b: 2 });
    quiet.mockRestore();
  });
});

import type { Bridge } from './bridge';

type SettingsRecord = Record<string, unknown>;

/** One queue per bridge, so every writer in the page saves in turn and none can overwrite another's change. */
const queues = new WeakMap<Bridge, Promise<void>>();

/**
 * Changes some settings and leaves the rest as they are. The host replaces the whole record on `settings.update`,
 * so this reads the settings fresh, merges `patch` over them and writes the result back. Saves run one after
 * another. A failure is logged, never thrown: the choice already applies in the page.
 */
export function patchSettings(bridge: Bridge, patch: SettingsRecord): Promise<void> {
  const save = async (): Promise<void> => {
    try {
      const settings = await bridge.request<SettingsRecord>('settings.get');
      await bridge.request('settings.update', { ...settings, ...patch });
    } catch (error) {
      console.error('Saving settings failed', error);
    }
  };
  const next = (queues.get(bridge) ?? Promise.resolve()).then(save);
  queues.set(bridge, next);
  return next;
}

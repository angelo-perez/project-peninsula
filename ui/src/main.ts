import './styles.css';
import { getBridge } from './bridge';
import { CompactPins } from './compactPins';
import { Island } from './island';
import type { WidgetInfo } from './settings/widgetList';
import { resolveWidgets } from './widgets/registry';

interface Settings {
  enabledWidgets: string[];
  hideOnFullscreen: boolean;
  compactWidgets?: string[];
}

async function main(): Promise<void> {
  const root = document.getElementById('island-root');
  if (!root) throw new Error('Missing #island-root.');

  const bridge = getBridge();
  const [settings, catalog] = await Promise.all([
    bridge.request<Settings>('settings.get'),
    bridge.request<WidgetInfo[]>('widgets.list'),
  ]);

  const pins = new CompactPins(bridge, settings.compactWidgets ?? ['nowplaying', 'pomodoro']);
  const island = new Island(root, bridge, resolveWidgets(settings.enabledWidgets), catalog, settings.hideOnFullscreen, pins);
  await island.start();
}

main().catch((error: unknown) => {
  console.error('Peninsula UI failed to start', error);
});

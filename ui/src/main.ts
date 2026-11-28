import './styles.css';
import { getBridge } from './bridge';
import { Island } from './island';
import { resolveWidgets } from './widgets/registry';

interface Settings {
  enabledWidgets: string[];
  hideOnFullscreen: boolean;
}

async function main(): Promise<void> {
  const root = document.getElementById('island-root');
  if (!root) throw new Error('Missing #island-root.');

  const bridge = getBridge();
  const settings = await bridge.request<Settings>('settings.get');

  const island = new Island(root, bridge, resolveWidgets(settings.enabledWidgets), settings.hideOnFullscreen);
  await island.start();
}

main().catch((error: unknown) => {
  console.error('Peninsula UI failed to start', error);
});

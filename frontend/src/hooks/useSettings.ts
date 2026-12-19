import { useCallback, useEffect, useState } from 'react';
import { loadSettings, saveSettings, type AppSettings } from '../utils/settings';

const EVENT = 'lb-settings-changed';

// Definições partilhadas: qualquer ecrã que as altere notifica os restantes.
export function useSettings() {
  const [settings, setSettings] = useState<AppSettings>(() => loadSettings());

  useEffect(() => {
    const sync = () => setSettings(loadSettings());
    window.addEventListener(EVENT, sync);
    return () => window.removeEventListener(EVENT, sync);
  }, []);

  const update = useCallback((patch: Partial<AppSettings>) => {
    const next = { ...loadSettings(), ...patch };
    saveSettings(next);
    window.dispatchEvent(new Event(EVENT));
  }, []);

  return { settings, update };
}

import { useCallback, useEffect, useRef, useState } from 'react';
import { isNativePlatform, isBiometricAvailable } from '../api/biometric';
import { refreshSession } from '../api/client';
import { loadSettings, type AppSettings } from '../utils/settings';
import { autoInstall, fetchRemoteVersion, isNewerVersion, type RemoteVersion } from '../utils/updates';

// Bloqueia a app quando volta do fundo depois de X minutos (só na app nativa com biometria ativa).
export function useInactivityLock(settings: AppSettings) {
  const [locked, setLocked] = useState(false);
  const hiddenAt = useRef<number | null>(null);

  useEffect(() => {
    if (!isNativePlatform()) return;

    function onVisibility() {
      if (document.visibilityState === 'hidden') {
        hiddenAt.current = Date.now();
        return;
      }
      const since = hiddenAt.current;
      hiddenAt.current = null;
      if (!since || !settings.biometricEnabled) return;
      const limit = settings.lockAfterMinutes * 60_000;
      if (Date.now() - since < limit) return;
      isBiometricAvailable().then((available) => {
        if (available) setLocked(true);
      });
    }

    document.addEventListener('visibilitychange', onVisibility);
    return () => document.removeEventListener('visibilitychange', onVisibility);
  }, [settings.biometricEnabled, settings.lockAfterMinutes]);

  const unlock = useCallback(() => setLocked(false), []);
  return { locked, unlock };
}

// Renova a sessão ao arrancar, ao voltar à app e de 20 em 20 minutos (antes dos 60 min do token).
export function useSessionRefresh() {
  useEffect(() => {
    refreshSession();
    const timer = window.setInterval(refreshSession, 20 * 60_000);
    function onVisible() {
      if (document.visibilityState === 'visible') refreshSession();
    }
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      window.clearInterval(timer);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, []);
}

// Ativa quando a API recusa a versão da app (426): obriga a atualizar.
export function useUpgradeRequired(): boolean {
  const [required, setRequired] = useState(false);
  useEffect(() => {
    const onRequired = () => setRequired(true);
    window.addEventListener('lb-upgrade-required', onRequired);
    return () => window.removeEventListener('lb-upgrade-required', onRequired);
  }, []);
  return required;
}

// Verifica uma versão nova no VPS ao arrancar e de X em X horas (só na app nativa).
export function useUpdateCheck() {
  const [update, setUpdate] = useState<RemoteVersion | null>(null);

  useEffect(() => {
    if (!isNativePlatform()) return;

    let timer: number | undefined;

    async function check() {
      const { updateCheckHours } = loadSettings();
      const remote = await fetchRemoteVersion();
      if (remote && isNewerVersion(remote.version)) {
        setUpdate(remote);
        // Transfere e abre o instalador sozinho; o Android pede sempre confirmação ao utilizador.
        autoInstall(remote);
      }
      timer = window.setTimeout(check, updateCheckHours * 3_600_000);
    }

    check();
    return () => window.clearTimeout(timer);
  }, []);

  return { update, dismiss: () => setUpdate(null) };
}

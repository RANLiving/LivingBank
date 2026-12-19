import { useEffect, useState } from 'react';
import { isBiometricAvailable, isNativePlatform } from '../api/biometric';
import { useSettings } from '../hooks/useSettings';
import { APP_VERSION } from '../version';
import { isNewerVersion, fetchRemoteVersion } from '../utils/updates';
import type { AppSettings } from '../utils/settings';

export default function SettingsPage() {
  const { settings, update } = useSettings();
  const [bioAvailable, setBioAvailable] = useState(false);
  const [checking, setChecking] = useState(false);
  const [status, setStatus] = useState<string | null>(null);

  useEffect(() => {
    isBiometricAvailable().then(setBioAvailable);
  }, []);

  function set<K extends keyof AppSettings>(key: K, value: AppSettings[K]) {
    update({ [key]: value } as Partial<AppSettings>);
  }

  async function checkNow() {
    setChecking(true);
    setStatus(null);
    const remote = await fetchRemoteVersion();
    setChecking(false);
    if (!remote) setStatus('Não foi possível contactar o servidor.');
    else if (isNewerVersion(remote.version)) setStatus(`Nova versão disponível: ${remote.version}`);
    else setStatus('Já tens a versão mais recente.');
  }

  return (
    <div className="lb-page">
      <h1>Definições</h1>

      <section className="lb-card">
        <h2>Segurança</h2>
        <label className="lb-field">
          <span>Bloquear após inatividade</span>
          <select
            value={settings.lockAfterMinutes}
            onChange={(e) => set('lockAfterMinutes', Number(e.target.value) as AppSettings['lockAfterMinutes'])}
            disabled={!isNativePlatform()}
          >
            <option value={0}>Imediato</option>
            <option value={1}>1 minuto</option>
            <option value={5}>5 minutos</option>
            <option value={15}>15 minutos</option>
            <option value={30}>30 minutos</option>
          </select>
        </label>
        <label className="lb-field lb-check">
          <input
            type="checkbox"
            checked={settings.biometricEnabled}
            onChange={(e) => set('biometricEnabled', e.target.checked)}
            disabled={!isNativePlatform() || !bioAvailable}
          />
          <span>Desbloquear com impressão digital ou rosto</span>
        </label>
        {!isNativePlatform() && <p className="lb-muted">O bloqueio por biometria só existe na app.</p>}
        {isNativePlatform() && !bioAvailable && (
          <p className="lb-muted">Este dispositivo não tem biometria configurada.</p>
        )}
      </section>

      <section className="lb-card">
        <h2>Atualizações</h2>
        <label className="lb-field">
          <span>Verificar nova versão</span>
          <select
            value={settings.updateCheckHours}
            onChange={(e) => set('updateCheckHours', Number(e.target.value) as AppSettings['updateCheckHours'])}
          >
            <option value={6}>A cada 6 horas</option>
            <option value={12}>A cada 12 horas</option>
            <option value={24}>Diariamente</option>
          </select>
        </label>
        <p>
          Versão instalada: <strong>{APP_VERSION}</strong>
        </p>
        <button className="lb-btn-outline" onClick={checkNow} disabled={checking}>
          {checking ? 'A verificar…' : 'Verificar agora'}
        </button>
        {status && <p className="lb-muted">{status}</p>}
      </section>

      <section className="lb-card">
        <h2>Idioma</h2>
        <label className="lb-field">
          <span>Idioma da interface</span>
          <select value={settings.language} onChange={(e) => set('language', e.target.value as AppSettings['language'])}>
            <option value="pt">Português</option>
            <option value="en">English</option>
          </select>
        </label>
        <p className="lb-muted">A tradução completa da interface chega numa versão seguinte; a escolha já fica guardada.</p>
      </section>

      <section className="lb-card">
        <h2>Modo de leitura</h2>
        <label className="lb-field">
          <span>Tamanho do texto</span>
          <select value={settings.fontScale} onChange={(e) => set('fontScale', e.target.value as AppSettings['fontScale'])}>
            <option value="normal">Normal</option>
            <option value="large">Grande</option>
            <option value="xlarge">Muito grande</option>
          </select>
        </label>
        <label className="lb-field lb-check">
          <input type="checkbox" checked={settings.highContrast} onChange={(e) => set('highContrast', e.target.checked)} />
          <span>Contraste elevado</span>
        </label>
      </section>
    </div>
  );
}

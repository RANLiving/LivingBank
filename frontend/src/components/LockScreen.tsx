import { useState } from 'react';
import { verifyUnlock } from '../api/biometric';

interface Props {
  onUnlock: () => void;
  onLogout: () => void;
}

// Ecrã mostrado quando a app volta do fundo depois de X minutos de inatividade.
export default function LockScreen({ onUnlock, onLogout }: Props) {
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);

  async function handleUnlock() {
    setBusy(true);
    setFailed(false);
    const ok = await verifyUnlock();
    setBusy(false);
    if (ok) onUnlock();
    else setFailed(true);
  }

  return (
    <div className="lb-lock">
      <div className="lb-lock-card">
        <img src="/logo.ico" alt="" width={40} height={40} />
        <h2>LivingBank bloqueada</h2>
        <p className="lb-muted">Confirma a tua identidade para continuar.</p>
        <button className="lb-btn" onClick={handleUnlock} disabled={busy}>
          {busy ? 'A confirmar…' : 'Desbloquear'}
        </button>
        {failed && <p className="lb-error">Não foi possível confirmar. Tenta de novo.</p>}
        <button className="lb-btn-outline" onClick={onLogout} disabled={busy}>
          Sair
        </button>
      </div>
    </div>
  );
}

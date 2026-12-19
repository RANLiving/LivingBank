import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import { formatCurrency } from '../utils/format';

interface BalanceAlert {
  bankAccountId: string;
  minAmount: number;
  isActive: boolean;
  isTriggered: boolean;
  lastTriggeredAt: string | null;
}

// Alerta de saldo mínimo da conta (Admin). Quando o saldo desce abaixo do limite, é enviado email.
export default function BalanceAlertSettings({ accountId, currency }: { accountId: string; currency: string }) {
  const [alert, setAlert] = useState<BalanceAlert | null>(null);
  const [minAmount, setMinAmount] = useState('');
  const [isActive, setIsActive] = useState(true);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.get<BalanceAlert>(`/api/bank-accounts/${accountId}/alert`).then(({ data }) => {
      setAlert(data);
      setMinAmount(data.minAmount ? String(data.minAmount) : '');
      setIsActive(data.isActive);
    }).catch(() => setAlert(null));
  }, [accountId]);

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setMessage(null);
    const value = Number(minAmount.replace(',', '.'));
    if (Number.isNaN(value) || value < 0) {
      setError('Indica um limite válido.');
      return;
    }
    try {
      const { data } = await api.put<BalanceAlert>(`/api/bank-accounts/${accountId}/alert`, { minAmount: value, isActive });
      setAlert(data);
      setMessage('Alerta guardado.');
    } catch (err: any) {
      setError(err?.response?.data?.error ?? 'Não foi possível guardar o alerta.');
    }
  }

  if (!alert) return null;

  return (
    <div className="lb-card">
      <strong>Alerta de saldo mínimo</strong>
      <form onSubmit={handleSubmit} style={{ display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'flex-end', marginTop: 8 }}>
        <div className="lb-field" style={{ marginBottom: 0 }}>
          <label>Limite ({currency})</label>
          <input className="lb-input" type="number" min="0" step="0.01" value={minAmount} onChange={(e) => setMinAmount(e.target.value)} />
        </div>
        <label className="lb-field lb-check" style={{ marginBottom: 0 }}>
          <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
          <span>Ativo</span>
        </label>
        <button className="lb-btn" type="submit">Guardar</button>
      </form>
      {alert.isTriggered && (
        <p className="lb-error-banner" style={{ marginTop: 8 }}>
          Saldo abaixo do limite desde {alert.lastTriggeredAt ? new Date(alert.lastTriggeredAt).toLocaleString('pt-PT') : '—'}.
        </p>
      )}
      {alert.minAmount > 0 && <p className="lb-muted">Limite atual: {formatCurrency(alert.minAmount, currency)}</p>}
      {message && <p className="lb-muted">{message}</p>}
      {error && <p className="lb-error">{error}</p>}
    </div>
  );
}

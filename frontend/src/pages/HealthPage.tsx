import { useEffect, useState } from 'react';
import { api } from '../api/client';
import { formatCurrency } from '../utils/format';

interface SyncHealth {
  bankAccountId: string;
  displayName: string;
  isActive: boolean;
  lastSyncAt: string | null;
  lastStatus: string | null;
  failuresLast24h: number;
  consentValidUntil: string | null;
  consentWarning: boolean;
}
interface Health {
  errorsLast24h: number;
  accounts: SyncHealth[];
}
interface DuplicateItem {
  id: number;
  bookingDate: string;
  amount: number;
  currency: string;
  counterpartyName: string | null;
  description: string;
}
interface DuplicateGroup {
  bankAccountId: string;
  bookingDate: string;
  amount: number;
  counterpartyName: string | null;
  count: number;
  items: DuplicateItem[];
}

// Saúde do sistema e possíveis duplicados (Admin).
export default function HealthPage() {
  const [health, setHealth] = useState<Health | null>(null);
  const [duplicates, setDuplicates] = useState<DuplicateGroup[]>([]);
  const [error, setError] = useState<string | null>(null);

  // Marca o grupo como "não é duplicado" no servidor e tira-o da lista.
  async function dismiss(g: DuplicateGroup, index: number) {
    await api.post('/api/reports/duplicates/dismiss', {
      bankAccountId: g.bankAccountId,
      bookingDate: g.bookingDate,
      amount: g.amount,
      counterpartyName: g.counterpartyName,
    });
    setDuplicates((prev) => prev.filter((_, j) => j !== index));
  }

  useEffect(() => {
    api
      .get<Health>('/api/reports/health')
      .then(({ data }) => setHealth(data))
      .catch(() => setError('Não foi possível carregar o estado.'));
    api
      .get<DuplicateGroup[]>('/api/reports/duplicates')
      .then(({ data }) => setDuplicates(data))
      .catch(() => setDuplicates([]));
  }, []);

  return (
    <div>
      <h1 style={{ fontSize: 24, marginBottom: 16 }}>Saúde do sistema</h1>
      {error && <p className="lb-error">{error}</p>}
      {health && (
        <>
          <p className="lb-muted">
            Erros nas últimas 24 h: <strong>{health.errorsLast24h}</strong>
          </p>
          <table className="lb-table">
            <thead>
              <tr>
                <th>Conta</th>
                <th>Última sync</th>
                <th>Estado</th>
                <th>Falhas 24 h</th>
                <th>Consentimento até</th>
              </tr>
            </thead>
            <tbody>
              {health.accounts.map((a) => (
                <tr key={a.bankAccountId}>
                  <td>
                    {a.displayName}
                    {!a.isActive && ' (inativa)'}
                  </td>
                  <td>{a.lastSyncAt ? new Date(a.lastSyncAt).toLocaleString('pt-PT') : '—'}</td>
                  <td>{a.lastStatus ?? '—'}</td>
                  <td>{a.failuresLast24h}</td>
                  <td className={a.consentWarning ? 'lb-error' : undefined}>
                    {a.consentValidUntil ? new Date(a.consentValidUntil).toLocaleDateString('pt-PT') : '—'}
                    {a.consentWarning && ' · renovar'}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}

      <h2 style={{ fontSize: 18, margin: '24px 0 8px' }}>Possíveis duplicados</h2>
      <p className="lb-muted">Mesma data, valor absoluto e contraparte. Podem ser legítimos: confirma antes de agir.</p>
      <table className="lb-table">
        <thead>
          <tr>
            <th>Data</th>
            <th>Valor</th>
            <th>Contraparte</th>
            <th>Ocorrências</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {duplicates.map((g, i) => (
            <tr key={i}>
              <td>{new Date(g.bookingDate).toLocaleDateString('pt-PT')}</td>
              <td>{formatCurrency(g.amount, g.items[0]?.currency ?? 'EUR')}</td>
              <td>{g.counterpartyName ?? '—'}</td>
              <td>{g.count}</td>
              <td>
                <button className="lb-btn-outline" onClick={() => dismiss(g, i)}>
                  Não é duplicado
                </button>
              </td>
            </tr>
          ))}
          {duplicates.length === 0 && (
            <tr>
              <td colSpan={5} className="lb-muted">
                Nenhum possível duplicado.
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  );
}

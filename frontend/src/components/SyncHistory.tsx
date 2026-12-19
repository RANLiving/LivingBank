import { useEffect, useState } from 'react';
import { api } from '../api/client';

interface SyncLog {
  id: number;
  syncTrigger: string;
  status: string;
  errorMessage: string | null;
  startedAt: string;
}

// Últimas sincronizações da conta. Só Admin tem acesso aos logs: para os outros perfis não mostra nada.
export default function SyncHistory({ accountId }: { accountId: string }) {
  const [logs, setLogs] = useState<SyncLog[] | null>(null);

  useEffect(() => {
    api
      .get<SyncLog[]>('/api/sync/logs', { params: { bankAccountId: accountId, take: 5 } })
      .then(({ data }) => setLogs(data))
      .catch(() => setLogs(null));
  }, [accountId]);

  if (!logs || logs.length === 0) return null;

  return (
    <div className="lb-card">
      <strong>Últimas sincronizações</strong>
      <ul style={{ margin: '8px 0 0', paddingLeft: 18 }}>
        {logs.map((l) => (
          <li key={l.id}>
            {new Date(l.startedAt).toLocaleString('pt-PT')} · {l.syncTrigger} ·{' '}
            <span className={l.status === 'Success' ? 'lb-badge lb-badge-success' : 'lb-badge lb-badge-error'}>
              {l.status}
            </span>
            {l.errorMessage && <span className="lb-muted"> — {l.errorMessage}</span>}
          </li>
        ))}
      </ul>
    </div>
  );
}

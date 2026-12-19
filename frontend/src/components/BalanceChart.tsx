import { useEffect, useState } from 'react';
import { api } from '../api/client';
import { formatCurrency } from '../utils/format';

interface BalancePoint {
  amount: number;
  currency: string;
  fetchedAt: string;
}

// Gráfico simples (SVG) dos últimos saldos guardados da conta.
export default function BalanceChart({ accountId }: { accountId: string }) {
  const [points, setPoints] = useState<BalancePoint[] | null>(null);

  useEffect(() => {
    api
      .get<BalancePoint[]>(`/api/bank-accounts/${accountId}/balances`, { params: { take: 60 } })
      .then(({ data }) => {
        // A API devolve do mais recente para o mais antigo; o gráfico segue o tempo.
        setPoints([...data].reverse());
      })
      .catch(() => setPoints([]));
  }, [accountId]);

  if (!points) return null;
  if (points.length < 2) {
    return <p className="lb-muted">Ainda não há saldos suficientes para mostrar um gráfico.</p>;
  }

  const width = 640;
  const height = 160;
  const pad = 8;
  const values = points.map((p) => p.amount);
  const min = Math.min(...values);
  const max = Math.max(...values);
  const span = max - min || 1;
  const step = (width - pad * 2) / (points.length - 1);
  const coords = points.map((p, i) => {
    const x = pad + i * step;
    const y = pad + (height - pad * 2) * (1 - (p.amount - min) / span);
    return `${x.toFixed(1)},${y.toFixed(1)}`;
  });
  const last = points[points.length - 1];

  return (
    <div className="lb-card">
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 8 }}>
        <strong>Evolução do saldo</strong>
        <span className="lb-muted">
          {formatCurrency(last.amount, last.currency)} · {new Date(last.fetchedAt).toLocaleDateString('pt-PT')}
        </span>
      </div>
      <svg viewBox={`0 0 ${width} ${height}`} width="100%" role="img" aria-label="Gráfico de evolução do saldo">
        <polyline fill="none" stroke="#e10a0a" strokeWidth="2" points={coords.join(' ')} />
      </svg>
      <div className="lb-muted" style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12 }}>
        <span>Mín. {formatCurrency(min, last.currency)}</span>
        <span>Máx. {formatCurrency(max, last.currency)}</span>
      </div>
    </div>
  );
}

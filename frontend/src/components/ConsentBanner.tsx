import { useEffect, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import type { BankAccount } from '../types';

// Começa a avisar 10 dias antes de o consentimento expirar (igual ao backend: ReportMath.ConsentNeedsWarning).
const WARNING_DAYS = 10;

function daysUntil(iso: string, now: number): number {
  return Math.floor((new Date(iso).getTime() - now) / 86_400_000);
}

// Linha de estado do consentimento para os cartões (mesma regra do aviso).
export function ConsentLine({ account }: { account: BankAccount }) {
  if (account.consentRevoked) {
    return <div className="lb-error" style={{ marginBottom: 4 }}>Consentimento fechado pelo banco · volta a ligar a conta</div>;
  }
  if (!account.consentValidUntil) return null;
  const date = new Date(account.consentValidUntil).toLocaleDateString('pt-PT');
  const days = daysUntil(account.consentValidUntil, Date.now());
  if (days < 0) {
    return <div className="lb-error" style={{ marginBottom: 4 }}>Consentimento expirou em {date} · volta a ligar a conta</div>;
  }
  if (days <= WARNING_DAYS) {
    return <div style={{ marginBottom: 4, color: '#b45309' }}>Consentimento até {date} · expira em {days} {days === 1 ? 'dia' : 'dias'}</div>;
  }
  return <div className="lb-muted" style={{ marginBottom: 4 }}>Consentimento até {date}</div>;
}

export default function ConsentBanner() {
  const { hasRole } = useAuth();
  const location = useLocation();
  const [accounts, setAccounts] = useState<BankAccount[]>([]);

  // Refaz a verificação a cada navegação: o aviso repete-se em todas as páginas até a conta ser ligada outra vez.
  useEffect(() => {
    let cancelled = false;
    api
      .get<BankAccount[]>('/api/bank-accounts')
      .then(({ data }) => {
        if (!cancelled) setAccounts(data);
      })
      .catch(() => {
        if (!cancelled) setAccounts([]);
      });
    return () => {
      cancelled = true;
    };
  }, [location.pathname]);

  const now = Date.now();
  const items = accounts.flatMap((a) => {
    if (a.consentRevoked) {
      return [{ account: a, text: 'O banco fechou o consentimento desta conta. Os dados deixaram de ser atualizados.' }];
    }
    if (a.consentValidUntil) {
      const days = daysUntil(a.consentValidUntil, now);
      if (days < 0) {
        return [{ account: a, text: 'O consentimento desta conta expirou. Os dados deixaram de ser atualizados.' }];
      }
      if (days <= WARNING_DAYS) {
        const when = days === 0 ? 'expira hoje' : `expira em ${days} ${days === 1 ? 'dia' : 'dias'}`;
        return [{ account: a, text: `O consentimento desta conta ${when}.` }];
      }
    }
    return [];
  });

  if (items.length === 0) return null;

  const canRelink = hasRole('Admin');
  return (
    <div className="lb-consent-banner" role="alert">
      {items.map(({ account, text }) => (
        <div key={account.id} className="lb-consent-item">
          <span>
            <strong>{account.displayName}</strong> ({account.bankName}): {text}{' '}
            {canRelink ? 'Volta a ligar a conta para continuar.' : 'Pede a um Admin para voltar a ligar a conta.'}
          </span>
          {canRelink && (
            <Link className="lb-btn" to="/link">
              Ligar conta
            </Link>
          )}
        </div>
      ))}
    </div>
  );
}

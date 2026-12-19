import { useEffect, useState } from 'react';
import { api } from '../api/client';
import { formatCurrency } from '../utils/format';
import { Capacitor } from '@capacitor/core';
import { shareNativeFile } from '../api/native';

interface PlannedForecast {
  currentBalance: number;
  currency: string;
  in30Days: number;
  in60Days: number;
  in90Days: number;
  approvedOutflowsNext30: number;
  approvedInflowsNext30: number;
}
interface CompanyRow {
  company: string;
  currency: string;
  income: number;
  expenses: number;
  net: number;
  accounts: number;
}
interface AuditRow {
  timestamp: string;
  userName: string | null;
  action: string;
  details: string | null;
}

interface AccountItem {
  id: string;
  displayName: string;
  currency: string;
}
interface Forecast {
  currentBalance: number;
  currency: string;
  averageDailyNet: number;
  in30Days: number;
  in60Days: number;
  in90Days: number;
  runwayDays: number | null;
  asOf: string | null;
}
interface TrafficLight {
  bankAccountId: string;
  displayName: string;
  status: 'green' | 'amber' | 'red';
  runwayDays: number | null;
  alertTriggered: boolean;
  consentExpired: boolean;
  consentWarning: boolean;
}
interface Stress {
  incomeDrop: number;
  stressedDailyNet: number;
  in90Days: number;
  runwayDays: number | null;
}
const LIGHT_COLOR: Record<TrafficLight['status'], string> = { green: '#2e7d32', amber: '#f9a825', red: '#c62828' };
const LIGHT_TEXT: Record<TrafficLight['status'], string> = { green: 'Estável', amber: 'Atenção', red: 'Risco' };

// Movimento previsto num cenário: valor negativo = saída, positivo = entrada; "days" = daqui a quantos dias.
interface ScenarioItem {
  label: string;
  amount: number;
  days: number;
}
interface MonthlyRow {
  month: string;
  income: number;
  expenses: number;
  net: number;
  currency: string;
}

// Relatórios para a direção: previsão de saldo e fluxo mensal por conta.
export default function ReportsPage() {
  const [accounts, setAccounts] = useState<AccountItem[]>([]);
  const [accountId, setAccountId] = useState('');
  const [forecast, setForecast] = useState<Forecast | null>(null);
  const [monthly, setMonthly] = useState<MonthlyRow[]>([]);
  const [scenario, setScenario] = useState<ScenarioItem[]>([]);
  const [label, setLabel] = useState('');
  const [amount, setAmount] = useState('');
  const [inDays, setInDays] = useState('30');
  const [lights, setLights] = useState<TrafficLight[]>([]);
  const [incomeDrop, setIncomeDrop] = useState(20);
  const [stress, setStress] = useState<Stress | null>(null);
  const [planned, setPlanned] = useState<PlannedForecast | null>(null);
  const [companies, setCompanies] = useState<CompanyRow[]>([]);
  const [audit, setAudit] = useState<AuditRow[]>([]);
  const [exportMessage, setExportMessage] = useState<string | null>(null);

  useEffect(() => {
    api.get<CompanyRow[]>('/api/reports/by-company').then(({ data }) => setCompanies(data)).catch(() => setCompanies([]));
    api.get<AuditRow[]>('/api/reports/audit-trail', { params: { days: 30 } }).then(({ data }) => setAudit(data)).catch(() => setAudit([]));
  }, []);

  async function exportAccounting() {
    setExportMessage(null);
    const to = new Date();
    const from = new Date(to.getFullYear() - 1, to.getMonth(), to.getDate());
    const iso = (d: Date) => d.toISOString().slice(0, 10);
    const fileName = `movimentos-${iso(from)}-${iso(to)}.csv`;
    try {
      const { data } = await api.get<Blob>('/api/reports/accounting-export', {
        params: { from: iso(from), to: iso(to) },
        responseType: 'blob',
      });
      const blob = new Blob([data], { type: 'text/csv;charset=utf-8' });
      if (Capacitor.isNativePlatform()) {
        await shareNativeFile(fileName, blob, 'text/csv');
      } else {
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
        link.click();
        URL.revokeObjectURL(url);
      }
      setExportMessage('Exportação pronta para o contabilista.');
    } catch {
      setExportMessage('Não foi possível exportar.');
    }
  }

  useEffect(() => {
    api.get<TrafficLight[]>('/api/reports/traffic-light').then(({ data }) => setLights(data)).catch(() => setLights([]));
  }, []);

  useEffect(() => {
    if (!accountId) return;
    api
      .get<Stress>('/api/reports/stress', { params: { accountId, incomeDrop: incomeDrop / 100 } })
      .then(({ data }) => setStress(data));
  }, [accountId, incomeDrop]);

  useEffect(() => {
    api.get<AccountItem[]>('/api/bank-accounts').then(({ data }) => {
      setAccounts(data);
      if (data.length > 0) setAccountId(data[0].id);
    });
  }, []);

  useEffect(() => {
    if (!accountId) return;
    api.get<Forecast>('/api/reports/forecast', { params: { accountId } }).then(({ data }) => setForecast(data));
    api.get<PlannedForecast>('/api/reports/planned-forecast', { params: { accountId } }).then(({ data }) => setPlanned(data)).catch(() => setPlanned(null));
    api.get<MonthlyRow[]>('/api/reports/monthly', { params: { accountId } }).then(({ data }) => setMonthly(data));
  }, [accountId]);

  const currency = forecast?.currency ?? 'EUR';

  // Saldo projetado com os movimentos do cenário que já aconteceram até ao horizonte (dias).
  function withScenario(base: number | undefined, horizon: number): number {
    const extra = scenario.filter((s) => s.days <= horizon).reduce((sum, s) => sum + s.amount, 0);
    return (base ?? 0) + extra;
  }

  function addScenarioItem(e: React.FormEvent) {
    e.preventDefault();
    const value = Number(amount.replace(',', '.'));
    const days = Number(inDays);
    if (!label.trim() || Number.isNaN(value) || Number.isNaN(days) || days < 0) return;
    setScenario((prev) => [...prev, { label: label.trim(), amount: value, days }]);
    setLabel('');
    setAmount('');
  }
  const maxFlow = Math.max(1, ...monthly.map((m) => Math.max(m.income, m.expenses)));

  return (
    <div>
      <h1 style={{ fontSize: 24, marginBottom: 16 }}>Relatórios</h1>

      <h2 style={{ fontSize: 18, margin: '0 0 8px' }}>Semáforo das contas</h2>
      <div className="lb-groups" style={{ marginBottom: 16 }}>
        {lights.map((l) => (
          <div key={l.bankAccountId} className="lb-card" style={{ borderLeft: `6px solid ${LIGHT_COLOR[l.status]}` }}>
            <strong>{l.displayName}</strong>
            <p style={{ color: LIGHT_COLOR[l.status], margin: '4px 0' }}>{LIGHT_TEXT[l.status]}</p>
            <p className="lb-muted">
              {l.runwayDays !== null ? `Zero em ~${l.runwayDays} dias ao ritmo atual` : 'Sem descida de saldo'}
              {l.alertTriggered && ' · alerta de saldo ativo'}
              {l.consentExpired && ' · consentimento expirado'}
              {l.consentWarning && ' · consentimento a expirar'}
            </p>
          </div>
        ))}
      </div>

      <div className="lb-field" style={{ maxWidth: 360 }}>
        <label>Conta</label>
        <select className="lb-input" value={accountId} onChange={(e) => setAccountId(e.target.value)}>
          {accounts.map((a) => (
            <option key={a.id} value={a.id}>{a.displayName}</option>
          ))}
        </select>
      </div>

      {forecast && (
        <div className="lb-groups" style={{ marginTop: 16 }}>
          <div className="lb-card">
            <p className="lb-muted">Saldo atual</p>
            <strong style={{ fontSize: 22 }}>{formatCurrency(forecast.currentBalance, currency)}</strong>
          </div>
          <div className="lb-card">
            <p className="lb-muted">Previsão a 30 / 60 / 90 dias (ritmo dos últimos 90 dias)</p>
            <strong>{formatCurrency(forecast.in30Days, currency)}</strong>
            <span className="lb-muted"> · {formatCurrency(forecast.in60Days, currency)} · {formatCurrency(forecast.in90Days, currency)}</span>
          </div>
          <div className="lb-card">
            <p className="lb-muted">Fluxo médio diário</p>
            <strong>{formatCurrency(forecast.averageDailyNet, currency)}</strong>
            {forecast.runwayDays !== null && (
              <p className="lb-error" style={{ marginTop: 6 }}>
                Ao ritmo atual, o saldo chega a zero em cerca de {forecast.runwayDays} dias.
              </p>
            )}
          </div>
        </div>
      )}

      {stress && (
        <div className="lb-card" style={{ marginTop: 16 }}>
          <strong>Simulação de stress</strong>
          <div style={{ display: 'flex', gap: 12, alignItems: 'center', marginTop: 8, flexWrap: 'wrap' }}>
            <label>Entradas caem</label>
            <input type="range" min={0} max={80} step={5} value={incomeDrop} onChange={(e) => setIncomeDrop(Number(e.target.value))} />
            <span>{incomeDrop}%</span>
          </div>
          <p style={{ marginTop: 8 }}>
            Saldo a 90 dias: <strong>{formatCurrency(stress.in90Days, currency)}</strong>
            {stress.runwayDays !== null
              ? ` · zero em ~${stress.runwayDays} dias`
              : ' · sem descida de saldo'}
          </p>
        </div>
      )}

      {forecast && (
        <>
          <h2 style={{ fontSize: 18, margin: '24px 0 8px' }}>Cenários de tesouraria</h2>
          <p className="lb-muted">
            Acrescenta faturas ou cobranças previstas (saída: valor negativo). Não é guardado: só existe nesta página.
          </p>
          <form onSubmit={addScenarioItem} style={{ display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'flex-end' }}>
            <div className="lb-field" style={{ marginBottom: 0 }}>
              <label>Descrição</label>
              <input className="lb-input" value={label} onChange={(e) => setLabel(e.target.value)} required />
            </div>
            <div className="lb-field" style={{ marginBottom: 0 }}>
              <label>Valor ({currency})</label>
              <input className="lb-input" value={amount} onChange={(e) => setAmount(e.target.value)} placeholder="-1500" required />
            </div>
            <div className="lb-field" style={{ marginBottom: 0 }}>
              <label>Daqui a (dias)</label>
              <input className="lb-input" type="number" min="0" value={inDays} onChange={(e) => setInDays(e.target.value)} />
            </div>
            <button className="lb-btn" type="submit">Acrescentar</button>
            {scenario.length > 0 && (
              <button className="lb-btn-outline" type="button" onClick={() => setScenario([])}>Limpar</button>
            )}
          </form>
          {scenario.length > 0 && (
            <table className="lb-table" style={{ marginTop: 10 }}>
              <thead>
                <tr>
                  <th>Descrição</th>
                  <th>Valor</th>
                  <th>Dias</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {scenario.map((s, i) => (
                  <tr key={i}>
                    <td>{s.label}</td>
                    <td>{formatCurrency(s.amount, currency)}</td>
                    <td>{s.days}</td>
                    <td>
                      <button className="lb-btn-outline" onClick={() => setScenario((prev) => prev.filter((_, j) => j !== i))}>
                        Remover
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          <p style={{ marginTop: 10 }}>
            Saldo projetado com o cenário:{' '}
            <strong>30 dias {formatCurrency(withScenario(forecast.in30Days, 30), currency)}</strong> ·{' '}
            <strong>60 dias {formatCurrency(withScenario(forecast.in60Days, 60), currency)}</strong> ·{' '}
            <strong>90 dias {formatCurrency(withScenario(forecast.in90Days, 90), currency)}</strong>
          </p>
        </>
      )}

      {planned && (
        <div className="lb-card" style={{ marginTop: 16 }}>
          <strong>Previsão com contas a pagar e a receber aprovadas</strong>
          <p style={{ marginTop: 8 }}>
            30 dias: <strong>{formatCurrency(planned.in30Days, planned.currency)}</strong> · 60 dias:{' '}
            <strong>{formatCurrency(planned.in60Days, planned.currency)}</strong> · 90 dias:{' '}
            <strong>{formatCurrency(planned.in90Days, planned.currency)}</strong>
          </p>
          <p className="lb-muted">
            Próximos 30 dias: a pagar {formatCurrency(planned.approvedOutflowsNext30, planned.currency)}, a receber{' '}
            {formatCurrency(planned.approvedInflowsNext30, planned.currency)}.
          </p>
        </div>
      )}

      <h2 style={{ fontSize: 18, margin: '24px 0 8px' }}>Consolidado por empresa</h2>
      <table className="lb-table">
        <thead>
          <tr>
            <th>Empresa</th>
            <th>Moeda</th>
            <th>Contas</th>
            <th>Entradas</th>
            <th>Saídas</th>
            <th>Líquido</th>
          </tr>
        </thead>
        <tbody>
          {companies.map((c) => (
            <tr key={`${c.company}-${c.currency}`}>
              <td>{c.company}</td>
              <td>{c.currency}</td>
              <td>{c.accounts}</td>
              <td>{formatCurrency(c.income, c.currency)}</td>
              <td>{formatCurrency(c.expenses, c.currency)}</td>
              <td className={c.net < 0 ? 'lb-error' : undefined}>{formatCurrency(c.net, c.currency)}</td>
            </tr>
          ))}
          {companies.length === 0 && (
            <tr>
              <td colSpan={6} className="lb-muted">Sem movimentos.</td>
            </tr>
          )}
        </tbody>
      </table>
      <p className="lb-muted">Moedas diferentes não são somadas. Cada linha é uma empresa numa moeda.</p>

      <div style={{ display: 'flex', gap: 10, alignItems: 'center', marginTop: 16, flexWrap: 'wrap' }}>
        <button className="lb-btn" onClick={exportAccounting}>Exportar movimentos para o contabilista (últimos 12 meses)</button>
        {exportMessage && <span className="lb-muted">{exportMessage}</span>}
      </div>

      <h2 style={{ fontSize: 18, margin: '24px 0 8px' }}>Trilha de auditoria (últimos 30 dias)</h2>
      <table className="lb-table">
        <thead>
          <tr>
            <th>Quando</th>
            <th>Quem</th>
            <th>Ação</th>
            <th>Detalhe</th>
          </tr>
        </thead>
        <tbody>
          {audit.map((a, i) => (
            <tr key={i}>
              <td>{new Date(a.timestamp).toLocaleString('pt-PT')}</td>
              <td>{a.userName ?? 'sistema'}</td>
              <td>{a.action}</td>
              <td className="lb-muted">{a.details ?? ''}</td>
            </tr>
          ))}
          {audit.length === 0 && (
            <tr>
              <td colSpan={4} className="lb-muted">Sem ações sensíveis.</td>
            </tr>
          )}
        </tbody>
      </table>

      <h2 style={{ fontSize: 18, margin: '24px 0 8px' }}>Fluxo mensal</h2>
      <table className="lb-table">
        <thead>
          <tr>
            <th>Mês</th>
            <th>Entradas</th>
            <th>Saídas</th>
            <th>Líquido</th>
            <th style={{ width: '30%' }}>Proporção</th>
          </tr>
        </thead>
        <tbody>
          {monthly.map((m) => (
            <tr key={m.month}>
              <td>{m.month}</td>
              <td>{formatCurrency(m.income, m.currency)}</td>
              <td>{formatCurrency(m.expenses, m.currency)}</td>
              <td className={m.net < 0 ? 'lb-error' : undefined}>{formatCurrency(m.net, m.currency)}</td>
              <td>
                <div style={{ height: 8, background: 'var(--lb-ok, #2e7d32)', width: `${(m.income / maxFlow) * 100}%`, marginBottom: 2 }} />
                <div style={{ height: 8, background: 'var(--lb-err, #c62828)', width: `${(m.expenses / maxFlow) * 100}%` }} />
              </td>
            </tr>
          ))}
          {monthly.length === 0 && (
            <tr>
              <td colSpan={5} className="lb-muted">Sem movimentos para esta conta.</td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  );
}

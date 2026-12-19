import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { formatCurrency } from '../utils/format';

interface PlannedItem {
  id: number;
  description: string;
  counterparty: string | null;
  amount: number;
  currency: string;
  dueDate: string;
  status: 'Pending' | 'Approved' | 'Rejected' | 'Paid';
  requiresApproval: boolean;
  approvedAt: string | null;
}
interface Budget {
  id: number;
  companyId: string | null;
  category: string;
  year: number;
  month: number;
  amount: number;
  currency: string;
}
interface BudgetRow {
  category: string;
  budget: number;
  actual: number;
  variance: number;
  executionPercent: number;
  currency: string;
}

const STATUS_LABEL: Record<PlannedItem['status'], string> = {
  Pending: 'Por aprovar',
  Approved: 'Aprovado',
  Rejected: 'Rejeitado',
  Paid: 'Liquidado',
};

// Contas a pagar e a receber com aprovação, e orçamento vs real (Admin/Manager).
export default function PlanningPage() {
  const { hasRole } = useAuth();
  const isAdmin = hasRole('Admin');
  const canEdit = hasRole('Admin', 'Manager');

  const now = new Date();
  const [items, setItems] = useState<PlannedItem[]>([]);
  const [year, setYear] = useState(now.getFullYear());
  const [month, setMonth] = useState(now.getMonth() + 1);
  const [budgetRows, setBudgetRows] = useState<BudgetRow[]>([]);
  const [budgets, setBudgets] = useState<Budget[]>([]);

  const [description, setDescription] = useState('');
  const [counterparty, setCounterparty] = useState('');
  const [amount, setAmount] = useState('');
  const [dueDate, setDueDate] = useState(now.toISOString().slice(0, 10));
  const [error, setError] = useState<string | null>(null);

  const [budgetCategory, setBudgetCategory] = useState('');
  const [budgetAmount, setBudgetAmount] = useState('');

  function loadItems() {
    api.get<PlannedItem[]>('/api/planning').then(({ data }) => setItems(data));
  }
  function loadBudgets() {
    api.get<Budget[]>('/api/planning/budgets', { params: { year, month } }).then(({ data }) => setBudgets(data));
    api.get<BudgetRow[]>('/api/reports/budget-vs-actual', { params: { year, month } }).then(({ data }) => setBudgetRows(data));
  }

  useEffect(loadItems, []);
  useEffect(loadBudgets, [year, month]);

  async function handleCreate(e: FormEvent) {
    e.preventDefault();
    setError(null);
    const value = Number(amount.replace(',', '.'));
    if (!description.trim() || Number.isNaN(value) || value === 0) {
      setError('Indica descrição e um valor diferente de zero (negativo = a pagar).');
      return;
    }
    try {
      await api.post('/api/planning', { description, counterparty: counterparty || null, amount: value, dueDate });
      setDescription('');
      setCounterparty('');
      setAmount('');
      loadItems();
    } catch (err: any) {
      setError(err?.response?.data?.error ?? 'Não foi possível criar o item.');
    }
  }

  async function act(id: number, action: 'approve' | 'reject' | 'paid') {
    setError(null);
    try {
      await api.post(`/api/planning/${id}/${action}`);
      loadItems();
    } catch (err: any) {
      setError(err?.response?.data?.error ?? 'Ação não permitida.');
    }
  }

  async function remove(id: number) {
    if (!window.confirm('Apagar este item por aprovar?')) return;
    await api.delete(`/api/planning/${id}`);
    loadItems();
  }

  async function saveBudget(e: FormEvent) {
    e.preventDefault();
    const value = Number(budgetAmount.replace(',', '.'));
    if (!budgetCategory.trim() || Number.isNaN(value) || value < 0) return;
    await api.put('/api/planning/budgets', { companyId: null, category: budgetCategory.trim(), year, month, amount: value, currency: 'EUR' });
    setBudgetCategory('');
    setBudgetAmount('');
    loadBudgets();
  }

  const pending = items.filter((i) => i.status === 'Pending');
  const approved = items.filter((i) => i.status === 'Approved');

  return (
    <div>
      <h1 style={{ fontSize: 24, marginBottom: 16 }}>Planeamento</h1>
      {error && <p className="lb-error">{error}</p>}

      <h2 style={{ fontSize: 18, margin: '8px 0' }}>Contas a pagar e a receber</h2>
      <p className="lb-muted">
        Pagamentos de 1 000 EUR ou mais precisam de aprovação de um segundo responsável. Quem cria não pode aprovar.
      </p>

      {canEdit && (
        <form className="lb-card" onSubmit={handleCreate} style={{ display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'flex-end' }}>
          <div className="lb-field" style={{ marginBottom: 0 }}>
            <label>Descrição</label>
            <input className="lb-input" value={description} onChange={(e) => setDescription(e.target.value)} required />
          </div>
          <div className="lb-field" style={{ marginBottom: 0 }}>
            <label>Contraparte</label>
            <input className="lb-input" value={counterparty} onChange={(e) => setCounterparty(e.target.value)} />
          </div>
          <div className="lb-field" style={{ marginBottom: 0 }}>
            <label>Valor (− a pagar, + a receber)</label>
            <input className="lb-input" value={amount} onChange={(e) => setAmount(e.target.value)} placeholder="-1500" required />
          </div>
          <div className="lb-field" style={{ marginBottom: 0 }}>
            <label>Data prevista</label>
            <input className="lb-input" type="date" value={dueDate} onChange={(e) => setDueDate(e.target.value)} required />
          </div>
          <button className="lb-btn" type="submit">Acrescentar</button>
        </form>
      )}

      {pending.length > 0 && (
        <p style={{ marginTop: 12 }}>
          <strong>{pending.length}</strong> item(ns) à espera de aprovação.
        </p>
      )}

      <table className="lb-table" style={{ marginTop: 12 }}>
        <thead>
          <tr>
            <th>Data</th>
            <th>Descrição</th>
            <th>Contraparte</th>
            <th>Valor</th>
            <th>Estado</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {items.map((i) => (
            <tr key={i.id}>
              <td>{new Date(i.dueDate).toLocaleDateString('pt-PT')}</td>
              <td>{i.description}</td>
              <td>{i.counterparty ?? '—'}</td>
              <td className={i.amount < 0 ? 'lb-error' : undefined}>{formatCurrency(i.amount, i.currency)}</td>
              <td>{STATUS_LABEL[i.status]}</td>
              <td style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                {i.status === 'Pending' && isAdmin && (
                  <>
                    <button className="lb-btn" onClick={() => act(i.id, 'approve')}>Aprovar</button>
                    <button className="lb-btn-outline" onClick={() => act(i.id, 'reject')}>Rejeitar</button>
                  </>
                )}
                {i.status === 'Approved' && canEdit && (
                  <button className="lb-btn-outline" onClick={() => act(i.id, 'paid')}>Marcar pago</button>
                )}
                {i.status === 'Pending' && canEdit && (
                  <button className="lb-btn-outline" onClick={() => remove(i.id)}>Apagar</button>
                )}
              </td>
            </tr>
          ))}
          {items.length === 0 && (
            <tr>
              <td colSpan={6} className="lb-muted">Sem itens planeados.</td>
            </tr>
          )}
        </tbody>
      </table>
      {approved.length > 0 && (
        <p className="lb-muted" style={{ marginTop: 6 }}>
          {approved.length} item(ns) aprovado(s) entram na previsão de saldo da página Relatórios.
        </p>
      )}

      <h2 style={{ fontSize: 18, margin: '24px 0 8px' }}>Orçamento vs real</h2>
      <div style={{ display: 'flex', gap: 10, alignItems: 'flex-end', marginBottom: 10, flexWrap: 'wrap' }}>
        <div className="lb-field" style={{ marginBottom: 0 }}>
          <label>Ano</label>
          <input className="lb-input" type="number" value={year} onChange={(e) => setYear(Number(e.target.value))} />
        </div>
        <div className="lb-field" style={{ marginBottom: 0 }}>
          <label>Mês</label>
          <input className="lb-input" type="number" min={1} max={12} value={month} onChange={(e) => setMonth(Number(e.target.value))} />
        </div>
      </div>
      <table className="lb-table">
        <thead>
          <tr>
            <th>Categoria</th>
            <th>Orçamento</th>
            <th>Real</th>
            <th>Variância</th>
            <th>Execução</th>
          </tr>
        </thead>
        <tbody>
          {budgetRows.map((r) => (
            <tr key={r.category}>
              <td>{r.category}</td>
              <td>{formatCurrency(r.budget, r.currency)}</td>
              <td>{formatCurrency(r.actual, r.currency)}</td>
              <td className={r.variance < 0 ? 'lb-error' : undefined}>{formatCurrency(r.variance, r.currency)}</td>
              <td>{r.budget > 0 ? `${r.executionPercent}%` : '—'}</td>
            </tr>
          ))}
          {budgetRows.length === 0 && (
            <tr>
              <td colSpan={5} className="lb-muted">Sem despesas nem orçamentos neste mês.</td>
            </tr>
          )}
        </tbody>
      </table>

      {isAdmin && (
        <form onSubmit={saveBudget} style={{ display: 'flex', gap: 10, alignItems: 'flex-end', marginTop: 12, flexWrap: 'wrap' }}>
          <div className="lb-field" style={{ marginBottom: 0 }}>
            <label>Categoria</label>
            <input className="lb-input" value={budgetCategory} onChange={(e) => setBudgetCategory(e.target.value)} required />
          </div>
          <div className="lb-field" style={{ marginBottom: 0 }}>
            <label>Orçamento mensal (EUR)</label>
            <input className="lb-input" value={budgetAmount} onChange={(e) => setBudgetAmount(e.target.value)} required />
          </div>
          <button className="lb-btn" type="submit">Guardar orçamento</button>
          <span className="lb-muted">{budgets.length} orçamento(s) definido(s) neste mês.</span>
        </form>
      )}
    </div>
  );
}

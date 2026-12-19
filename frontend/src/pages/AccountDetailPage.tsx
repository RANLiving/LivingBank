import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { api } from '../api/client';
import type { PagedTransactions, Transaction } from '../types';
import ExportTransactionsModal from '../components/ExportTransactionsModal';
import { formatCurrency } from '../utils/format';
import BalanceChart from '../components/BalanceChart';
import BalanceAlertSettings from '../components/BalanceAlertSettings';
import { useAuth } from '../context/AuthContext';
import SyncHistory from '../components/SyncHistory';

type TypeFilter = 'All' | 'CRDT' | 'DBIT';

const PAGE_SIZE_OPTIONS = [50, 100, 200, 500] as const;

export default function AccountDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasRole } = useAuth();
  const [categories, setCategories] = useState<string[]>([]);
  const [category, setCategory] = useState('All');
  const [transactions, setTransactions] = useState<Transaction[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<number>(PAGE_SIZE_OPTIONS[0]);
  const [loading, setLoading] = useState(true);
  const [showExport, setShowExport] = useState(false);

  const [searchInput, setSearchInput] = useState('');
  const [search, setSearch] = useState('');
  const [type, setType] = useState<TypeFilter>('All');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [minAmount, setMinAmount] = useState('');

  useEffect(() => {
    api.get<string[]>('/api/category-rules/categories').then(({ data }) => setCategories(data)).catch(() => setCategories([]));
  }, []);
  const [maxAmount, setMaxAmount] = useState('');
  const [refreshKey, setRefreshKey] = useState(0);
  // true enquanto a API responder no formato antigo (array simples, sem total nem paginação
  // real) — acontece numa janela de deploy em que o backend ainda não atualizou.
  const [legacyApi, setLegacyApi] = useState(false);

  // Pesquisa por texto com debounce — evita um pedido por tecla.
  useEffect(() => {
    const timeout = setTimeout(() => setSearch(searchInput.trim()), 350);
    return () => clearTimeout(timeout);
  }, [searchInput]);

  // Qualquer alteração aos filtros (ou ao tamanho da página) volta à primeira página.
  useEffect(() => setPage(1), [search, type, from, to, pageSize, minAmount, maxAmount, category]);

  useEffect(() => {
    if (!id) return;
    setLoading(true);
    api
      .get<PagedTransactions | Transaction[]>(`/api/bank-accounts/${id}/transactions`, {
        params: {
          page,
          pageSize,
          search: search || undefined,
          type: type === 'All' ? undefined : type,
          from: from || undefined,
          to: to || undefined,
          minAmount: minAmount || undefined,
          maxAmount: maxAmount || undefined,
          category: category === 'All' ? undefined : category,
        },
      })
      .then(({ data }) => {
        // Tolerante ao formato antigo (array simples) durante uma janela de deploy em que o
        // backend possa ainda não ter atualizado — evita ecrã em branco por "items" undefined.
        const items = Array.isArray(data) ? data : (data.items ?? []);
        setTransactions(items);
        setTotal(Array.isArray(data) ? items.length : (data.total ?? items.length));
        setLegacyApi(Array.isArray(data));
        setLoading(false);
      });
  }, [id, page, pageSize, search, type, from, to, minAmount, maxAmount, category, refreshKey]);

  const totalPages = Math.max(1, Math.ceil(total / pageSize));
  const hasFilters = search || type !== 'All' || from || to || minAmount || maxAmount || category !== 'All';

  function clearFilters() {
    setSearchInput('');
    setType('All');
    setFrom('');
    setTo('');
    setMinAmount('');
    setMaxAmount('');
    setCategory('All');
  }

  async function changeCategory(txId: number, value: string) {
    await api.put(`/api/bank-accounts/${id}/transactions/${txId}/category`, { category: value });
    setTransactions((prev) => prev.map((t) => (t.id === txId ? { ...t, category: value } : t)));

    // Admin: sugere criar regra para contrapartes parecidas.
    if (hasRole('Admin')) {
      const { data, status } = await api.get<{ keyword: string; category: string; matchingTransactions: number }>(
        '/api/category-rules/suggest',
        { params: { transactionId: txId } },
      ).catch(() => ({ data: null, status: 204 }));
      if (status !== 204 && data && window.confirm(
        `Criar regra "${data.keyword}" → ${data.category}? Afeta ${data.matchingTransactions} movimento(s) semelhante(s) sem categoria manual.`,
      )) {
        await api.post('/api/category-rules', { keyword: data.keyword, category: data.category, priority: 100, isActive: true });
      }
    }
  }

  return (
    <div>
      <Link to="/" className="lb-muted">← Voltar às contas</Link>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', margin: '12px 0 20px' }}>
        <h1 style={{ fontSize: 24 }}>Movimentos</h1>
        <button className="lb-btn" onClick={() => setShowExport(true)}>Exportar para Excel</button>
      </div>

      {id && (
        <div className="lb-two-col" style={{ marginBottom: 16 }}>
          <BalanceChart accountId={id} />
          <SyncHistory accountId={id} />
          {hasRole('Admin') && <BalanceAlertSettings accountId={id} currency={transactions[0]?.currency ?? 'EUR'} />}
        </div>
      )}

      <div className="lb-card" style={{ display: 'flex', gap: 12, flexWrap: 'wrap', alignItems: 'flex-end' }}>
        <div className="lb-field" style={{ flex: '2 1 220px', marginBottom: 0 }}>
          <label>Pesquisar</label>
          <input
            className="lb-input"
            type="text"
            placeholder="Descrição ou contraparte…"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
          />
        </div>
        <div className="lb-field" style={{ flex: '1 1 140px', marginBottom: 0 }}>
          <label>Tipo</label>
          <select className="lb-input" value={type} onChange={(e) => setType(e.target.value as TypeFilter)}>
            <option value="All">Todos</option>
            <option value="CRDT">Crédito</option>
            <option value="DBIT">Débito</option>
          </select>
        </div>
        <div className="lb-field" style={{ flex: '1 1 150px', marginBottom: 0 }}>
          <label>De</label>
          <input className="lb-input" type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
        </div>
        <div className="lb-field" style={{ flex: '1 1 150px', marginBottom: 0 }}>
          <label>Até</label>
          <input className="lb-input" type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </div>
        <div className="lb-field" style={{ flex: '1 1 140px', marginBottom: 0 }}>
          <label>Categoria</label>
          <select className="lb-input" value={category} onChange={(e) => setCategory(e.target.value)}>
            <option value="All">Todas</option>
            {categories.map((c) => (
              <option key={c} value={c}>{c}</option>
            ))}
          </select>
        </div>
        <div className="lb-field" style={{ flex: '1 1 110px', marginBottom: 0 }}>
          <label>Valor mín.</label>
          <input className="lb-input" type="number" min="0" step="0.01" value={minAmount} onChange={(e) => setMinAmount(e.target.value)} />
        </div>
        <div className="lb-field" style={{ flex: '1 1 110px', marginBottom: 0 }}>
          <label>Valor máx.</label>
          <input className="lb-input" type="number" min="0" step="0.01" value={maxAmount} onChange={(e) => setMaxAmount(e.target.value)} />
        </div>
        <div className="lb-field" style={{ flex: '0 1 110px', marginBottom: 0 }}>
          <label>Por página</label>
          <select className="lb-input" value={pageSize} onChange={(e) => setPageSize(Number(e.target.value))}>
            {PAGE_SIZE_OPTIONS.map((n) => (
              <option key={n} value={n}>{n}</option>
            ))}
          </select>
        </div>
        {hasFilters && (
          <button className="lb-btn-outline" onClick={clearFilters} style={{ height: 40 }}>
            Limpar filtros
          </button>
        )}
      </div>

      {legacyApi ? (
        <p className="lb-error-banner">
          O servidor está a atualizar — filtros, pesquisa e paginação ainda não estão disponíveis
          e só se mostram os primeiros {total} movimentos. Atualiza a página daqui a pouco.
        </p>
      ) : (
        <p className="lb-muted" style={{ margin: '4px 0 12px' }}>
          {total === 0 ? 'Sem movimentos.' : `${total} movimento${total === 1 ? '' : 's'} encontrado${total === 1 ? '' : 's'}`}
        </p>
      )}

      {loading ? (
        <p>A carregar…</p>
      ) : (
        <table className="lb-table">
          <thead>
            <tr>
              <th>Data</th>
              <th>Descrição</th>
              <th>Contraparte</th>
              <th style={{ textAlign: 'right' }}>Montante</th>
              <th>Categoria</th>
              <th>Estado</th>
              <th>Exportado</th>
            </tr>
          </thead>
          <tbody>
            {transactions.map((t) => (
              <tr key={t.id}>
                <td>{t.bookingDate}</td>
                <td>{t.description || '—'}</td>
                <td>{t.counterpartyName || '—'}</td>
                <td style={{ textAlign: 'right', color: t.creditDebitIndicator === 'CRDT' ? '#0a8a2e' : '#e10a0a' }}>
                  {t.creditDebitIndicator === 'CRDT' ? '+' : '-'}{formatCurrency(t.amount, t.currency)}
                </td>
                <td>
                  <select className="lb-input" value={t.category ?? 'Outros'} onChange={(e) => changeCategory(t.id, e.target.value)}>
                    {[...new Set([...categories, t.category ?? 'Outros'])].map((c) => (
                      <option key={c} value={c}>{c}</option>
                    ))}
                  </select>
                </td>
                <td>{t.status}</td>
                <td>
                  {t.isExported ? <span className="lb-badge lb-badge-success">Sim</span> : <span className="lb-muted">Não</span>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {!loading && !legacyApi && total > pageSize && (
        <div style={{ display: 'flex', justifyContent: 'center', alignItems: 'center', gap: 14, margin: '18px 0' }}>
          <button className="lb-btn-outline" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
            ← Anterior
          </button>
          <span className="lb-muted">Página {page} de {totalPages}</span>
          <button className="lb-btn-outline" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>
            Seguinte →
          </button>
        </div>
      )}

      {showExport && id && (
        <ExportTransactionsModal
          accountId={id}
          onClose={() => {
            setShowExport(false);
            setRefreshKey((k) => k + 1);
          }}
        />
      )}
    </div>
  );
}

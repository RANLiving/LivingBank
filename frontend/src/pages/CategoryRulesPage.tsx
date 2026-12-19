import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';

interface CategoryRule {
  id: number;
  keyword: string;
  category: string;
  priority: number;
  isActive: boolean;
}

// Regras de categorização automática (Admin). A primeira regra por prioridade que casar com a descrição ou contraparte ganha.
export default function CategoryRulesPage() {
  const [rules, setRules] = useState<CategoryRule[]>([]);
  const [keyword, setKeyword] = useState('');
  const [category, setCategory] = useState('');
  const [priority, setPriority] = useState(100);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  function load() {
    api.get<CategoryRule[]>('/api/category-rules').then(({ data }) => setRules(data));
  }

  useEffect(load, []);

  async function handleAdd(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      await api.post('/api/category-rules', { keyword, category, priority, isActive: true });
      setKeyword('');
      setCategory('');
      load();
    } catch (err: any) {
      setError(err?.response?.data?.error ?? 'Não foi possível criar a regra.');
    }
  }

  async function handleDelete(id: number) {
    if (!window.confirm('Apagar esta regra? Os movimentos já categorizados não mudam.')) return;
    await api.delete(`/api/category-rules/${id}`);
    load();
  }

  async function handleRecalculate() {
    setMessage(null);
    const { data } = await api.post<{ updated: number; skippedManual: number }>('/api/category-rules/recalculate');
    setMessage(`${data.updated} movimento(s) recategorizado(s). ${data.skippedManual} com categoria manual preservados.`);
    load();
  }

  return (
    <div>
      <h1 style={{ fontSize: 24, marginBottom: 16 }}>Regras de categoria</h1>

      <form className="lb-card" onSubmit={handleAdd} style={{ display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'flex-end' }}>
        <div className="lb-field" style={{ marginBottom: 0 }}>
          <label>Palavra-chave</label>
          <input className="lb-input" value={keyword} onChange={(e) => setKeyword(e.target.value)} required />
        </div>
        <div className="lb-field" style={{ marginBottom: 0 }}>
          <label>Categoria</label>
          <input className="lb-input" value={category} onChange={(e) => setCategory(e.target.value)} required />
        </div>
        <div className="lb-field" style={{ marginBottom: 0 }}>
          <label>Prioridade</label>
          <input className="lb-input" type="number" value={priority} onChange={(e) => setPriority(Number(e.target.value))} />
        </div>
        <button className="lb-btn" type="submit">Adicionar</button>
        <button className="lb-btn-outline" type="button" onClick={handleRecalculate}>Recalcular movimentos</button>
      </form>
      {error && <p className="lb-error">{error}</p>}
      {message && <p className="lb-muted">{message}</p>}

      <table className="lb-table" style={{ marginTop: 16 }}>
        <thead>
          <tr>
            <th>Prioridade</th>
            <th>Palavra-chave</th>
            <th>Categoria</th>
            <th>Ativa</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {rules.map((r) => (
            <tr key={r.id}>
              <td>{r.priority}</td>
              <td>{r.keyword}</td>
              <td>{r.category}</td>
              <td>{r.isActive ? 'Sim' : 'Não'}</td>
              <td><button className="lb-btn-outline" onClick={() => handleDelete(r.id)}>Apagar</button></td>
            </tr>
          ))}
          {rules.length === 0 && (
            <tr><td colSpan={5} className="lb-muted">Sem regras. Sem regras, todos os movimentos ficam em "Outros".</td></tr>
          )}
        </tbody>
      </table>
    </div>
  );
}

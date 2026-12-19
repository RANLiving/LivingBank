import { useEffect, useState, type ReactElement } from "react";
import axios from 'axios';
import { API_BASE_URL } from '../api/client';
import { APP_VERSION } from '../version';

// Renderização mínima do CHANGELOG.md: títulos (##), listas (-) e parágrafos.
function renderChangelog(md: string) {
  const blocks: ReactElement[] = [];
  let items: string[] = [];
  const flush = () => {
    if (items.length) {
      blocks.push(
        <ul key={`ul-${blocks.length}`}>
          {items.map((t, i) => (
            <li key={i}>{t}</li>
          ))}
        </ul>,
      );
      items = [];
    }
  };
  md.split('\n').forEach((raw, i) => {
    const line = raw.trim();
    if (line.startsWith('- ')) {
      items.push(line.slice(2));
      return;
    }
    flush();
    if (line.startsWith('## ')) blocks.push(<h2 key={i}>{line.slice(3)}</h2>);
    else if (line && !line.startsWith('# ')) blocks.push(<p key={i}>{line}</p>);
  });
  flush();
  return blocks;
}

export default function ChangelogPage() {
  const [md, setMd] = useState<string | null>(null);
  const [error, setError] = useState(false);

  useEffect(() => {
    axios
      .get<string>(`${API_BASE_URL}/CHANGELOG.md`, { responseType: 'text', params: { t: Date.now() } })
      .then((r) => setMd(r.data))
      .catch(() => setError(true));
  }, []);

  return (
    <div className="lb-page">
      <h1>Histórico de versões</h1>
      <p className="lb-muted">Versão instalada: {APP_VERSION}</p>
      {error && <p className="lb-error">Não foi possível carregar o changelog.</p>}
      {!md && !error && <p className="lb-muted">A carregar…</p>}
      {md && <section className="lb-card lb-changelog">{renderChangelog(md)}</section>}
    </div>
  );
}

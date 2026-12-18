import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import axios from 'axios';
import { API_BASE_URL, setStoredToken } from '../api/client';
import { useAuth } from '../context/AuthContext';
import type { LoginResponse } from '../types';

/** Só caminhos deste site ("/..." mas não "//" nem "/\"). */
function safeNext(next: string | null): string {
  return next && /^\/(?![/\\])/.test(next) ? next : '/';
}

/**
 * Entrada a partir da LivingAPP.
 * - `/sso#token=...&expired=0|1&next=...` — vindo de GET /api/auth/livingapp (mesma origem):
 *   guarda o JWT tal como o login normal e segue para `next`.
 * - `/sso?ticket=...&next=...` — quando o frontend está noutra origem que a API: envia o
 *   bilhete para POST /api/auth/livingapp e faz o mesmo com a resposta.
 */
export default function SsoPage() {
  const { refreshUser } = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const started = useRef(false);

  useEffect(() => {
    if (started.current) return; // o bilhete só vale uma vez (StrictMode corre o efeito duas vezes)
    started.current = true;

    const hash = new URLSearchParams(window.location.hash.slice(1));
    const query = new URLSearchParams(window.location.search);
    // Tira o token/bilhete da barra de endereço e do histórico.
    window.history.replaceState(null, '', window.location.pathname);

    async function finish(token: string, passwordExpired: boolean, next: string) {
      setStoredToken(token);
      await refreshUser();
      navigate(passwordExpired ? '/change-password' : next, { replace: true });
    }

    async function run() {
      const token = hash.get('token');
      if (token) {
        await finish(token, hash.get('expired') === '1', safeNext(hash.get('next')));
        return;
      }
      const ticket = query.get('ticket');
      if (!ticket) {
        setError('Pedido de entrada inválido.');
        return;
      }
      try {
        // Sem o interceptor do cliente "api": um 401 aqui deve mostrar a mensagem, não saltar para /login.
        const { data } = await axios.post<LoginResponse>(`${API_BASE_URL}/api/auth/livingapp`, { ticket });
        await finish(data.token, data.passwordExpired, safeNext(query.get('next')));
      } catch (e) {
        const msg = axios.isAxiosError(e) ? (e.response?.data as { error?: string } | undefined)?.error : undefined;
        setError(msg ?? 'Não foi possível entrar a partir da LivingAPP.');
      }
    }

    run();
  }, [navigate, refreshUser]);

  return (
    <div className="lb-login-wrap">
      <div className="lb-login-card">
        <h1 style={{ fontSize: 28, marginBottom: 4 }}>LivingBank</h1>
        {error ? (
          <>
            <div className="lb-error-banner">{error}</div>
            <Link to="/login">Iniciar sessão com utilizador e password</Link>
          </>
        ) : (
          <p className="lb-muted">A entrar a partir da LivingAPP…</p>
        )}
      </div>
    </div>
  );
}

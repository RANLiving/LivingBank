import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { useSettings } from '../hooks/useSettings';
import { useInactivityLock, useSessionRefresh, useUpdateCheck, useUpgradeRequired } from '../hooks/useAppLifecycle';
import { installNow } from '../utils/updates';
import { useState } from 'react';
import { APP_VERSION } from '../version';
import LockScreen from './LockScreen';
import ConsentBanner from './ConsentBanner';

export default function Layout() {
  const { user, logout, hasRole } = useAuth();
  const navigate = useNavigate();
  const { settings } = useSettings();
  const { locked, unlock } = useInactivityLock(settings);
  const { update, dismiss } = useUpdateCheck();
  const upgradeRequired = useUpgradeRequired();
  useSessionRefresh();
  const [installMsg, setInstallMsg] = useState<string | null>(null);

  function handleLogout() {
    logout();
    navigate('/login');
  }

  return (
    <div className="lb-app">
      {locked && (
        <LockScreen
          onUnlock={unlock}
          onLogout={() => {
            unlock();
            handleLogout();
          }}
        />
      )}
      {upgradeRequired && (
        <div className="lb-lock">
          <div className="lb-lock-card">
            <h2>Atualização obrigatória</h2>
            <p className="lb-muted">Esta versão da app já não é suportada. Instala a versão nova para continuar.</p>
            <button className="lb-btn" onClick={() => installNow()}>Instalar</button>
          </div>
        </div>
      )}
      {update && (
        <div className="lb-update-banner">
          <span>Nova versão disponível: {update.version} (tu tens {APP_VERSION})</span>
          <button
            className="lb-btn"
            onClick={async () => {
              const status = await installNow();
              setInstallMsg(
                status === 'permission-required'
                  ? 'Permite instalar esta app nas definições que se abriram e toca de novo.'
                  : 'A transferir… confirma a instalação quando o Android pedir.',
              );
            }}
          >
            Instalar
          </button>
          <button className="lb-btn-outline" onClick={dismiss}>Mais tarde</button>
          {installMsg && <span className="lb-muted">{installMsg}</span>}
        </div>
      )}
      <header className="lb-topbar">
        <NavLink to="/" className="lb-brand">
          <img src="/logo.ico" alt="" width={24} height={24} style={{ verticalAlign: 'middle', marginRight: 8 }} />
          LivingBank
        </NavLink>
        <nav className="lb-nav">
          <NavLink to="/" end>Contas</NavLink>
          {hasRole('Admin', 'Manager') && <NavLink to="/companies">Empresas</NavLink>}
          {hasRole('Admin') && <NavLink to="/link">Ligar conta</NavLink>}
          {hasRole('Admin') && <NavLink to="/users">Utilizadores</NavLink>}
          {hasRole('Admin') && <NavLink to="/logs">Logs</NavLink>}
          {hasRole('Admin') && <NavLink to="/schedule">Agendamento</NavLink>}
          {hasRole('Admin') && <NavLink to="/category-rules">Categorias</NavLink>}
          {hasRole('Admin') && <NavLink to="/health">Saúde</NavLink>}
          <NavLink to="/reports">Relatórios</NavLink>
          <a href="/manual/Manual-LivingBank.pdf" target="_blank" rel="noopener">Manual (PDF)</a>
          <a href="/manual/Manual-LivingBank.docx" target="_blank" rel="noopener">Manual (Word)</a>
          {hasRole('Admin', 'Manager') && <NavLink to="/planning">Planeamento</NavLink>}
          <NavLink to="/change-password">Mudar password</NavLink>
          <NavLink to="/settings">Definições</NavLink>
          <span className="lb-muted">{user?.fullName}</span>
          <button className="lb-btn-outline" onClick={handleLogout}>Sair</button>
        </nav>
      </header>
      <main className="lb-main">
        <ConsentBanner />
        <Outlet />
      </main>
      <footer className="lb-footer lb-muted">
        LivingBank v{APP_VERSION} · <NavLink to="/changelog">Histórico de versões</NavLink>
      </footer>
    </div>
  );
}

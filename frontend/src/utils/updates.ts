import axios from 'axios';
import { API_BASE_URL } from '../api/client';
import { installAppUpdate } from '../api/native';
import { APP_VERSION, compareVersions } from '../version';

// Ficheiro publicado pelo VPS junto com o APK (scripts/publish-vps.ps1): { version, builtAt }.
export interface RemoteVersion {
  version: string;
  builtAt: string;
}

// APK e version.json da app ficam em /app/ no VPS (só existem quando há APK publicado).
export const APK_URL = `${API_BASE_URL}/app/livingbank.apk`;

const AUTO_INSTALL_KEY = 'lb_auto_install_version';

export async function fetchRemoteVersion(): Promise<RemoteVersion | null> {
  try {
    const { data } = await axios.get<RemoteVersion>(`${API_BASE_URL}/app/version.json`, {
      timeout: 15000,
      params: { t: Date.now() },
    });
    return data?.version ? data : null;
  } catch {
    return null;
  }
}

export function isNewerVersion(remote: string): boolean {
  return compareVersions(remote, APP_VERSION) > 0;
}

// Transfere e abre o instalador para uma versão nova. Tenta uma vez por versão
// (evita abrir o instalador em ciclo se o utilizador recusar).
export async function autoInstall(remote: RemoteVersion): Promise<'downloading' | 'permission-required' | 'unsupported' | 'skipped'> {
  if (localStorage.getItem(AUTO_INSTALL_KEY) === remote.version) return 'skipped';
  localStorage.setItem(AUTO_INSTALL_KEY, remote.version);
  return installAppUpdate(APK_URL);
}

// Instalação pedida pelo utilizador (botão do banner): não usa o limite de uma tentativa.
export function installNow(): Promise<'downloading' | 'permission-required' | 'unsupported'> {
  return installAppUpdate(APK_URL);
}

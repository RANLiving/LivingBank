import axios from 'axios';
import { Capacitor } from '@capacitor/core';
import { APP_VERSION } from '../version';
import { syncWidgetSession } from './native';

export const API_BASE_URL = import.meta.env.VITE_API_URL || 'http://localhost:5000';

export const api = axios.create({
  baseURL: API_BASE_URL,
});

const TOKEN_KEY = 'livingbank_token';

export function setStoredToken(token: string | null) {
  if (token) localStorage.setItem(TOKEN_KEY, token);
  else localStorage.removeItem(TOKEN_KEY);
  syncWidgetSession(token);
}

// Ao arrancar, reenvia a sessão para o widget (o token pode ter sido guardado antes do widget existir).
syncWidgetSession(localStorage.getItem(TOKEN_KEY));

export function getStoredToken(): string | null {
  return localStorage.getItem(TOKEN_KEY);
}

api.interceptors.request.use((config) => {
  const token = getStoredToken();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  // Só a app nativa envia a versão: a API usa-a para recusar versões antigas (426).
  if (Capacitor.isNativePlatform()) {
    config.headers['X-App-Version'] = APP_VERSION;
  }
  return config;
});

// Renova o token (sessão deslizante). Se falhar, o interceptor de 401 trata do logout.
export async function refreshSession(): Promise<void> {
  if (!getStoredToken()) return;
  try {
    // Corpo vazio explícito: o IIS responde 411 a POST sem Content-Length.
    const { data } = await api.post<{ token: string }>('/api/auth/refresh', {});
    setStoredToken(data.token);
  } catch {
    // sem rede ou sessão expirada: não faz nada aqui
  }
}

api.interceptors.response.use(
  (response) => response,
  (error) => {
    if (error.response?.status === 426) {
      window.dispatchEvent(new Event('lb-upgrade-required'));
    }
    if (error.response?.status === 401) {
      setStoredToken(null);
      window.location.href = '/login';
    }
    return Promise.reject(error);
  },
);

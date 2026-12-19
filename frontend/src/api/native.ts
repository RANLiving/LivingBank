import { Capacitor, registerPlugin } from '@capacitor/core';

// Pontes para o código Android (frontend/android/.../LbNativePlugin.java).
// Na web não existem: todas as funções são no-op.
interface LbNativePlugin {
  installUpdate(options: { url: string }): Promise<{ status: 'downloading' | 'permission-required' }>;
  saveWidgetSession(options: { token: string; apiUrl: string }): Promise<void>;
  clearWidgetSession(): Promise<void>;
  shareFile(options: { fileName: string; base64: string; mimeType: string }): Promise<void>;
  shareText(options: { title: string; text: string }): Promise<void>;
}

const LbNative = registerPlugin<LbNativePlugin>('LbNative');

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5000';

// Guarda (ou limpa) o token para o widget. Chamado em login, logout e arranque.
export function syncWidgetSession(token: string | null): void {
  if (!Capacitor.isNativePlatform()) return;
  const call = token
    ? LbNative.saveWidgetSession({ token, apiUrl: API_URL })
    : LbNative.clearWidgetSession();
  call.catch(() => {
    // falha silenciosa: o widget mostra "Inicia sessão na app"
  });
}

// Partilha um ficheiro (ex.: Excel de movimentos) pelo menu de partilha do Android.
export async function shareNativeFile(fileName: string, blob: Blob, mimeType: string): Promise<void> {
  const bytes = new Uint8Array(await blob.arrayBuffer());
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) {
    binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  }
  await LbNative.shareFile({ fileName, base64: btoa(binary), mimeType });
}

// Partilha texto (ex.: resumo de saldos) pelo menu de partilha do Android.
export async function shareNativeText(title: string, text: string): Promise<void> {
  await LbNative.shareText({ title, text });
}

export async function installAppUpdate(url: string): Promise<'downloading' | 'permission-required' | 'unsupported'> {
  if (!Capacitor.isNativePlatform()) return 'unsupported';
  const result = await LbNative.installUpdate({ url });
  return result.status;
}

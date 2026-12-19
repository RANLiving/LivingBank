// Preferências do utilizador, guardadas no dispositivo (localStorage).
// Leitura e escrita protegidas: se o armazenamento estiver bloqueado, usa os valores por omissão.

export type Language = 'pt' | 'en';

export interface AppSettings {
  lockAfterMinutes: 0 | 1 | 5 | 15 | 30; // 0 = bloqueia logo ao voltar à app
  biometricEnabled: boolean;
  updateCheckHours: 6 | 12 | 24;
  language: Language;
  fontScale: 'normal' | 'large' | 'xlarge';
  highContrast: boolean;
}

export const DEFAULT_SETTINGS: AppSettings = {
  lockAfterMinutes: 5,
  biometricEnabled: true,
  updateCheckHours: 12,
  language: 'pt',
  fontScale: 'normal',
  highContrast: false,
};

const KEY = 'livingbank_settings';

export function loadSettings(): AppSettings {
  try {
    const raw = localStorage.getItem(KEY);
    if (!raw) return DEFAULT_SETTINGS;
    return { ...DEFAULT_SETTINGS, ...JSON.parse(raw) };
  } catch {
    return DEFAULT_SETTINGS;
  }
}

export function saveSettings(settings: AppSettings): void {
  try {
    localStorage.setItem(KEY, JSON.stringify(settings));
  } catch {
    // armazenamento indisponível: a preferência fica só para esta sessão
  }
}

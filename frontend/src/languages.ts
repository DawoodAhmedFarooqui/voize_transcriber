/** Languages offered in the UI. `''` means "let the server auto-detect / use its configured default". */
export const LANGUAGES = [
  { code: '', label: 'Auto-detect' },
  { code: 'de', label: 'Deutsch' },
  { code: 'en', label: 'English' },
] as const;

export type LanguageCode = (typeof LANGUAGES)[number]['code'];

const STORAGE_KEY = 'transcriber.language';

function isLanguageCode(value: unknown): value is LanguageCode {
  return LANGUAGES.some((language) => language.code === value);
}

/** The last choice survives a reload. Storage may be unavailable (private mode), so failures are ignored. */
export function loadLanguage(): LanguageCode {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY);
    return isLanguageCode(stored) ? stored : '';
  } catch {
    return '';
  }
}

export function saveLanguage(language: LanguageCode): void {
  try {
    window.localStorage.setItem(STORAGE_KEY, language);
  } catch {
    // Not persisted; the selection still applies for this session.
  }
}

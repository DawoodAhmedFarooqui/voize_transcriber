import { LANGUAGES, type LanguageCode } from '../languages';

interface LanguageSelectProps {
  value: LanguageCode;
  disabled: boolean;
  onChange: (language: LanguageCode) => void;
}

export function LanguageSelect({ value, disabled, onChange }: LanguageSelectProps) {
  return (
    <label className="language-select">
      <span className="language-select__label">Language</span>
      <select
        className="language-select__input"
        value={value}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value as LanguageCode)}
      >
        {LANGUAGES.map(({ code, label }) => (
          <option key={code} value={code}>
            {label}
          </option>
        ))}
      </select>
    </label>
  );
}

import type { Status } from '../useTranscriber';

interface RecordButtonProps {
  phase: Status['phase'];
  disabled: boolean;
  onStart: () => void;
  onStop: () => void;
}

/** One button: start when idle, stop while recording, a spinner while busy. */
export function RecordButton({ phase, disabled, onStart, onStop }: RecordButtonProps) {
  const recording = phase === 'recording';
  const busy = phase === 'starting' || phase === 'transcribing';

  const label = recording
    ? 'Stop recording'
    : phase === 'starting'
      ? 'Waiting for microphone access'
      : phase === 'transcribing'
        ? 'Transcribing'
        : 'Start recording';

  return (
    <button
      type="button"
      className={`record-button${recording ? ' is-recording' : ''}${busy ? ' is-busy' : ''}`}
      aria-label={label}
      title={label}
      disabled={disabled || busy}
      onClick={recording ? onStop : onStart}
    >
      {busy ? <span className="spinner" aria-hidden="true" /> : recording ? <StopIcon /> : <MicIcon />}
    </button>
  );
}

function MicIcon() {
  return (
    <svg viewBox="0 0 24 24" width="36" height="36" aria-hidden="true" focusable="false">
      <path
        fill="currentColor"
        d="M12 14a3 3 0 0 0 3-3V5a3 3 0 1 0-6 0v6a3 3 0 0 0 3 3Zm5-3a1 1 0 1 1 2 0 7 7 0 0 1-6 6.93V20h3a1 1 0 1 1 0 2H8a1 1 0 1 1 0-2h3v-2.07A7 7 0 0 1 5 11a1 1 0 1 1 2 0 5 5 0 0 0 10 0Z"
      />
    </svg>
  );
}

function StopIcon() {
  return (
    <svg viewBox="0 0 24 24" width="30" height="30" aria-hidden="true" focusable="false">
      <rect x="6" y="6" width="12" height="12" rx="2.5" fill="currentColor" />
    </svg>
  );
}

import { useState } from 'react';
import { ErrorBanner } from './components/ErrorBanner';
import { LanguageSelect } from './components/LanguageSelect';
import { RecordButton } from './components/RecordButton';
import { TranscriptList, formatDuration } from './components/TranscriptList';
import { loadLanguage, saveLanguage, type LanguageCode } from './languages';
import { isRecordingSupported } from './recorder';
import { MAX_RECORDING_MS, useTranscriber, type Status } from './useTranscriber';

export default function App() {
  const [supported] = useState(isRecordingSupported);
  const [language, setLanguage] = useState<LanguageCode>(loadLanguage);
  const { status, transcripts, elapsedMs, start, stop, retry, dismiss } = useTranscriber(language);

  const changeLanguage = (next: LanguageCode) => {
    setLanguage(next);
    saveLanguage(next);
  };

  return (
    <div className="app">
      <header className="app__header">
        <h1>Voice Transcriber</h1>
        <p>Record a note and get the text back in seconds.</p>
      </header>

      <main className="app__main">
        <section className="recorder-card" aria-label="Recorder">
          {!supported && <ErrorBanner errorCode="unsupported" />}

          <LanguageSelect value={language} disabled={status.phase === 'transcribing'} onChange={changeLanguage} />

          <RecordButton
            phase={status.phase}
            disabled={!supported}
            onStart={() => void start()}
            onStop={() => void stop()}
          />

          <p className="status" role="status" aria-live="polite">
            <StatusText status={status} elapsedMs={elapsedMs} />
          </p>

          {status.phase === 'error' && (
            <ErrorBanner
              errorCode={status.errorCode}
              onRetry={status.canRetry ? () => void retry() : undefined}
              onDismiss={dismiss}
            />
          )}
        </section>

        <TranscriptList transcripts={transcripts} />
      </main>
    </div>
  );
}

function StatusText({ status, elapsedMs }: { status: Status; elapsedMs: number }) {
  switch (status.phase) {
    case 'idle':
    case 'error':
      return <>Tap the microphone to start</>;
    case 'starting':
      return <>Waiting for microphone access…</>;
    case 'recording':
      return (
        <>
          <span className="status__dot" aria-hidden="true" /> Recording{' '}
          <span className="status__time">
            {formatDuration(elapsedMs)} / {formatDuration(MAX_RECORDING_MS)}
          </span>
        </>
      );
    case 'transcribing':
      return <>Transcribing…</>;
  }
}

import { useState } from 'react';
import type { Transcript } from '../useTranscriber';

/** 75_400 → "1:15" */
export function formatDuration(ms: number): string {
  const totalSeconds = Math.max(0, Math.floor(ms / 1000));
  return `${Math.floor(totalSeconds / 60)}:${(totalSeconds % 60).toString().padStart(2, '0')}`;
}

export function TranscriptList({ transcripts }: { transcripts: Transcript[] }) {
  if (transcripts.length === 0) {
    return <p className="empty-state">Your transcripts will appear here.</p>;
  }

  return (
    <section aria-labelledby="transcripts-heading">
      <h2 id="transcripts-heading" className="transcripts__heading">
        Transcripts
      </h2>
      <ol className="transcripts__list">
        {transcripts.map((transcript, index) => (
          <TranscriptCard key={transcript.id} transcript={transcript} isLatest={index === 0} />
        ))}
      </ol>
    </section>
  );
}

function TranscriptCard({ transcript, isLatest }: { transcript: Transcript; isLatest: boolean }) {
  const hasSpeech = transcript.text.trim().length > 0;

  return (
    <li className={`transcript-card${isLatest ? ' is-latest' : ''}`}>
      {hasSpeech ? (
        <p className="transcript-card__text">{transcript.text}</p>
      ) : (
        <p className="transcript-card__text is-muted">No speech detected in this recording.</p>
      )}
      <div className="transcript-card__footer">
        <span className="transcript-card__meta">
          {transcript.createdAt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })} ·{' '}
          {formatDuration(transcript.durationMs)} recorded
        </span>
        {hasSpeech && <CopyButton text={transcript.text} />}
      </div>
    </li>
  );
}

function CopyButton({ text }: { text: string }) {
  const [copied, setCopied] = useState(false);

  if (!navigator.clipboard) return null;

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1500);
    } catch {
      // Clipboard access denied: the text can still be selected by hand.
    }
  };

  return (
    <button type="button" className="button button--ghost button--small" onClick={() => void copy()}>
      {copied ? 'Copied ✓' : 'Copy'}
    </button>
  );
}

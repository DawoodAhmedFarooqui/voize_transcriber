import { useCallback, useEffect, useRef, useState } from 'react';
import { TranscriptionError, transcribe } from './api';
import { describeError } from './errors';
import { RecorderError, startRecording, type Recording } from './recorder';

/** Caps uploads at about 2 MB of Opus audio, well under the backend's 25 MB limit. */
export const MAX_RECORDING_MS = 5 * 60_000;

/**
 * Exactly one phase at a time, so the UI cannot show impossible combinations:
 *   idle → starting (permission prompt) → recording → transcribing → idle
 * Any step can fail into `error`. A retryable error re-sends the kept recording.
 */
export type Status =
  | { phase: 'idle' }
  | { phase: 'starting' }
  | { phase: 'recording'; startedAt: number }
  | { phase: 'transcribing' }
  | { phase: 'error'; errorCode: string; canRetry: boolean };

export interface Transcript {
  id: number;
  text: string;
  createdAt: Date;
  durationMs: number;
}

interface Audio {
  blob: Blob;
  durationMs: number;
}

/** `language` is read at upload time, so a "Try again" after changing it uses the new choice. */
export function useTranscriber(language = '') {
  const [status, setStatus] = useState<Status>({ phase: 'idle' });
  const [transcripts, setTranscripts] = useState<Transcript[]>([]);
  const [elapsedMs, setElapsedMs] = useState(0);

  const recordingRef = useRef<Recording | null>(null);
  const startedAtRef = useRef(0);
  const lastAudioRef = useRef<Audio | null>(null); // kept so a failed upload can be retried
  const nextIdRef = useRef(1);
  const languageRef = useRef(language);
  languageRef.current = language;

  const upload = useCallback(async (audio: Audio) => {
    setStatus({ phase: 'transcribing' });
    try {
      const text = await transcribe(audio.blob, languageRef.current || undefined);
      lastAudioRef.current = null;
      const transcript = { id: nextIdRef.current++, text, createdAt: new Date(), durationMs: audio.durationMs };
      setTranscripts((previous) => [transcript, ...previous]);
      setStatus({ phase: 'idle' });
    } catch (error) {
      const errorCode = error instanceof TranscriptionError ? error.code : 'unknown';
      setStatus({ phase: 'error', errorCode, canRetry: describeError(errorCode).canRetry });
    }
  }, []);

  const start = useCallback(async () => {
    lastAudioRef.current = null;
    setElapsedMs(0);
    setStatus({ phase: 'starting' });
    try {
      recordingRef.current = await startRecording();
      startedAtRef.current = Date.now();
      setStatus({ phase: 'recording', startedAt: startedAtRef.current });
    } catch (error) {
      const errorCode = error instanceof RecorderError ? error.code : 'recording_failed';
      setStatus({ phase: 'error', errorCode, canRetry: false });
    }
  }, []);

  const stop = useCallback(async () => {
    const recording = recordingRef.current;
    if (!recording) return; // already stopped (e.g. a click and the auto-stop at the same moment)
    recordingRef.current = null;
    const durationMs = Date.now() - startedAtRef.current;
    setStatus({ phase: 'transcribing' });

    let blob: Blob;
    try {
      blob = await recording.stop();
    } catch {
      setStatus({ phase: 'error', errorCode: 'recording_failed', canRetry: false });
      return;
    }
    if (blob.size === 0) {
      setStatus({ phase: 'error', errorCode: 'empty_audio', canRetry: false });
      return;
    }

    lastAudioRef.current = { blob, durationMs };
    await upload(lastAudioRef.current);
  }, [upload]);

  const retry = useCallback(async () => {
    if (lastAudioRef.current) await upload(lastAudioRef.current);
  }, [upload]);

  const dismiss = useCallback(() => setStatus({ phase: 'idle' }), []);

  // Elapsed-time display, plus an automatic stop at the maximum length.
  useEffect(() => {
    if (status.phase !== 'recording') return;
    const { startedAt } = status;
    const timer = window.setInterval(() => {
      const elapsed = Date.now() - startedAt;
      setElapsedMs(elapsed);
      if (elapsed >= MAX_RECORDING_MS) void stop();
    }, 250);
    return () => window.clearInterval(timer);
  }, [status, stop]);

  // Release the microphone if the component goes away mid-recording.
  useEffect(() => () => recordingRef.current?.cancel(), []);

  return { status, transcripts, elapsedMs, start, stop, retry, dismiss };
}

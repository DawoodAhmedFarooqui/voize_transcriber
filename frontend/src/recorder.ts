/** Microphone recording on top of getUserMedia + MediaRecorder. */

export type RecorderErrorCode = 'unsupported' | 'permission_denied' | 'no_microphone' | 'mic_busy' | 'recording_failed';

export class RecorderError extends Error {
  readonly code: RecorderErrorCode;

  constructor(code: RecorderErrorCode) {
    super(code);
    this.name = 'RecorderError';
    this.code = code;
  }
}

/** A recording in progress. */
export interface Recording {
  /** Stops recording, releases the microphone and resolves with the audio. */
  stop(): Promise<Blob>;
  /** Stops recording and discards the audio. Releases the microphone. */
  cancel(): void;
}

export function isRecordingSupported(): boolean {
  return (
    window.isSecureContext !== false &&
    typeof navigator.mediaDevices?.getUserMedia === 'function' &&
    typeof MediaRecorder !== 'undefined'
  );
}

/** Asks for microphone access (the browser may show a prompt) and starts recording. */
export async function startRecording(): Promise<Recording> {
  if (!isRecordingSupported()) throw new RecorderError('unsupported');

  let stream: MediaStream;
  try {
    stream = await navigator.mediaDevices.getUserMedia({
      audio: { echoCancellation: true, noiseSuppression: true, channelCount: 1 },
    });
  } catch (error) {
    throw toRecorderError(error);
  }
  const releaseMicrophone = () => stream.getTracks().forEach((track) => track.stop());

  let recorder: MediaRecorder;
  try {
    const mimeType = pickMimeType();
    recorder = new MediaRecorder(stream, mimeType ? { mimeType } : undefined);
  } catch {
    releaseMicrophone();
    throw new RecorderError('recording_failed');
  }

  const chunks: Blob[] = [];
  recorder.ondataavailable = (event) => {
    if (event.data.size > 0) chunks.push(event.data);
  };
  recorder.start();

  return {
    stop: () =>
      new Promise<Blob>((resolve, reject) => {
        recorder.onstop = () => {
          releaseMicrophone();
          resolve(new Blob(chunks, { type: recorder.mimeType || 'audio/webm' }));
        };
        recorder.onerror = () => {
          releaseMicrophone();
          reject(new RecorderError('recording_failed'));
        };
        recorder.stop();
      }),
    cancel: () => {
      recorder.onstop = null;
      if (recorder.state !== 'inactive') recorder.stop();
      releaseMicrophone();
    },
  };
}

/**
 * Formats in order of preference. Chrome and Firefox record Opus in WebM/Ogg; Safari only supports MP4.
 * The backend accepts all of them.
 */
const PREFERRED_MIME_TYPES = ['audio/webm;codecs=opus', 'audio/webm', 'audio/ogg;codecs=opus', 'audio/mp4'];

export function pickMimeType(
  isTypeSupported: (type: string) => boolean = (type) => MediaRecorder.isTypeSupported(type),
): string | undefined {
  return PREFERRED_MIME_TYPES.find((type) => {
    try {
      return isTypeSupported(type);
    } catch {
      return false;
    }
  });
}

/** Turns getUserMedia's DOMException names into codes the UI can explain to the user. */
export function toRecorderError(error: unknown): RecorderError {
  const name = error instanceof Error || error instanceof DOMException ? error.name : '';
  switch (name) {
    case 'NotAllowedError':
    case 'SecurityError':
      return new RecorderError('permission_denied');
    case 'NotFoundError':
    case 'OverconstrainedError':
      return new RecorderError('no_microphone');
    case 'NotReadableError':
    case 'AbortError':
      return new RecorderError('mic_busy');
    default:
      return new RecorderError('recording_failed');
  }
}

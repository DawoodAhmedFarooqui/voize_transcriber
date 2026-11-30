/**
 * The API and the recorder return stable error codes, and the UI owns the wording.
 * `canRetry` means re-sending the same recording might work, so the user does not have to record again.
 */
export interface UserFacingError {
  title: string;
  detail: string;
  canRetry: boolean;
}

const MESSAGES: Record<string, UserFacingError> = {
  // From the recorder
  unsupported: {
    title: 'Recording isn’t supported here',
    detail: 'This browser can’t record audio. Try a current Chrome, Firefox, Edge or Safari over HTTPS.',
    canRetry: false,
  },
  permission_denied: {
    title: 'Microphone access is blocked',
    detail: 'Allow microphone access for this site in your browser’s address bar or settings, then try again.',
    canRetry: false,
  },
  no_microphone: {
    title: 'No microphone found',
    detail: 'Connect a microphone and try again.',
    canRetry: false,
  },
  mic_busy: {
    title: 'Microphone is unavailable',
    detail: 'Another app may be using your microphone. Close it and try again.',
    canRetry: false,
  },
  recording_failed: {
    title: 'Recording failed',
    detail: 'Something went wrong while recording. Please try again.',
    canRetry: false,
  },
  // From the server or the network
  network: {
    title: 'Can’t reach the server',
    detail: 'Check your connection. Your recording is kept, so you can try again.',
    canRetry: true,
  },
  transcription_failed: {
    title: 'Transcription failed',
    detail: 'Your recording is kept. Please try again.',
    canRetry: true,
  },
  empty_audio: {
    title: 'No audio captured',
    detail: 'The recording was empty. Check that the right microphone is selected and try again.',
    canRetry: false,
  },
  audio_too_large: {
    title: 'Recording too long',
    detail: 'This recording is too large to transcribe. Try a shorter one.',
    canRetry: false,
  },
  unsupported_audio_format: {
    title: 'Unsupported audio format',
    detail: 'The server couldn’t accept the audio your browser recorded. Try another browser.',
    canRetry: false,
  },
  unsupported_language: {
    title: 'Unsupported language',
    detail: 'The server didn’t accept the selected language. Pick another one or use Auto-detect.',
    canRetry: true,
  },
};

const FALLBACK: UserFacingError = { title: 'Something went wrong', detail: 'Please try again.', canRetry: true };

export function describeError(code: string): UserFacingError {
  return MESSAGES[code] ?? FALLBACK;
}

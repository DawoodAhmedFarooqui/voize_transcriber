/**
 * Client for POST /api/transcriptions.
 * Errors carry the server's stable problem+json `code`, or `network` / `unknown` from the client side.
 */
export class TranscriptionError extends Error {
  readonly code: string;

  constructor(code: string) {
    super(code);
    this.name = 'TranscriptionError';
    this.code = code;
  }
}

export async function transcribe(audio: Blob): Promise<string> {
  const form = new FormData();
  form.append('audio', audio, 'recording');

  let response: Response;
  try {
    response = await fetch('/api/transcriptions', { method: 'POST', body: form });
  } catch {
    throw new TranscriptionError('network');
  }

  // Error bodies from a proxy may not be JSON. That case falls back to "unknown".
  const body = (await response.json().catch(() => null)) as { text?: unknown; code?: unknown } | null;

  if (!response.ok) {
    throw new TranscriptionError(typeof body?.code === 'string' ? body.code : 'unknown');
  }
  if (typeof body?.text !== 'string') {
    throw new TranscriptionError('unknown');
  }
  return body.text;
}

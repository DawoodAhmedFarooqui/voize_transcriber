import { TranscriptionError, transcribe } from './api';

const audio = new Blob(['opus-bytes'], { type: 'audio/webm;codecs=opus' });
const fetchMock = vi.fn<typeof fetch>();

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

async function errorCode(promise: Promise<unknown>): Promise<string> {
  const error = await promise.catch((e: unknown) => e);
  expect(error).toBeInstanceOf(TranscriptionError);
  return (error as TranscriptionError).code;
}

beforeEach(() => vi.stubGlobal('fetch', fetchMock));
afterEach(() => {
  vi.unstubAllGlobals();
  fetchMock.mockReset();
});

describe('transcribe', () => {
  it('uploads the recording as multipart form data in the "audio" field and returns the text', async () => {
    fetchMock.mockResolvedValue(json(200, { text: 'Hallo Welt' }));

    await expect(transcribe(audio)).resolves.toBe('Hallo Welt');

    const [url, init] = fetchMock.mock.calls[0]!;
    expect(url).toBe('/api/transcriptions');
    expect(init?.method).toBe('POST');
    const file = (init?.body as FormData).get('audio') as File;
    expect(file.type).toBe('audio/webm;codecs=opus');
    expect((init?.body as FormData).has('language')).toBe(false); // server auto-detects
  });

  it('sends the selected language in the "language" field', async () => {
    fetchMock.mockResolvedValue(json(200, { text: 'Hello world' }));

    await transcribe(audio, 'en');

    const [, init] = fetchMock.mock.calls[0]!;
    expect((init?.body as FormData).get('language')).toBe('en');
  });

  it('surfaces the error code from a problem+json response', async () => {
    fetchMock.mockResolvedValue(json(502, { status: 502, code: 'transcription_failed' }));

    expect(await errorCode(transcribe(audio))).toBe('transcription_failed');
  });

  it('falls back to "unknown" when the error body is not JSON (e.g. from a proxy)', async () => {
    fetchMock.mockResolvedValue(new Response('<html>Bad gateway</html>', { status: 502 }));

    expect(await errorCode(transcribe(audio))).toBe('unknown');
  });

  it('reports network failures as "network"', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'));

    expect(await errorCode(transcribe(audio))).toBe('network');
  });

  it('rejects a success response with an unexpected shape', async () => {
    fetchMock.mockResolvedValue(json(200, { transcript: 'wrong field' }));

    expect(await errorCode(transcribe(audio))).toBe('unknown');
  });
});

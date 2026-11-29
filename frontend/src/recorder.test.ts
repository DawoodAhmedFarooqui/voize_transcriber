import { pickMimeType, toRecorderError } from './recorder';

describe('pickMimeType', () => {
  it('prefers Opus in WebM (Chrome, Firefox, Edge)', () => {
    expect(pickMimeType(() => true)).toBe('audio/webm;codecs=opus');
  });

  it('falls back to MP4 on Safari', () => {
    expect(pickMimeType((type) => type === 'audio/mp4')).toBe('audio/mp4');
  });

  it('returns undefined so the browser default is used when nothing matches', () => {
    expect(pickMimeType(() => false)).toBeUndefined();
  });
});

describe('toRecorderError', () => {
  it.each([
    ['NotAllowedError', 'permission_denied'],
    ['NotFoundError', 'no_microphone'],
    ['NotReadableError', 'mic_busy'],
    ['SomethingElse', 'recording_failed'],
  ])('maps getUserMedia %s to %s', (name, code) => {
    expect(toRecorderError(new DOMException('x', name)).code).toBe(code);
  });
});

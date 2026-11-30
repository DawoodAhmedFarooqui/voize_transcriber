import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import App from './App';
import { TranscriptionError, transcribe } from './api';
import { RecorderError, isRecordingSupported, startRecording, type Recording } from './recorder';

// Replace only the browser-facing functions. The error classes stay real.
vi.mock('./recorder', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./recorder')>()),
  isRecordingSupported: vi.fn(),
  startRecording: vi.fn(),
}));
vi.mock('./api', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./api')>()),
  transcribe: vi.fn(),
}));

const audio = new Blob(['audio'], { type: 'audio/webm' });
const fakeRecording = (blob = audio): Recording => ({ stop: vi.fn().mockResolvedValue(blob), cancel: vi.fn() });

beforeEach(() => {
  vi.resetAllMocks();
  window.localStorage.clear();
  vi.mocked(isRecordingSupported).mockReturnValue(true);
  vi.mocked(startRecording).mockImplementation(async () => fakeRecording());
  vi.mocked(transcribe).mockResolvedValue('Patient ist wach und orientiert.');
});

async function recordAndStop() {
  const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Start recording' }));
  await user.click(await screen.findByRole('button', { name: 'Stop recording' }));
  return user;
}

describe('App', () => {
  it('records, uploads and shows the transcript', async () => {
    render(<App />);

    await recordAndStop();

    expect(await screen.findByText('Patient ist wach und orientiert.')).toBeInTheDocument();
    expect(transcribe).toHaveBeenCalledWith(audio, undefined); // auto-detect by default
    expect(screen.getByRole('button', { name: 'Start recording' })).toBeEnabled();
  });

  it('sends the selected language and remembers it', async () => {
    const { unmount } = render(<App />);

    await userEvent.setup().selectOptions(screen.getByRole('combobox', { name: 'Language' }), 'de');
    await recordAndStop();

    await screen.findByText('Patient ist wach und orientiert.');
    expect(transcribe).toHaveBeenCalledWith(audio, 'de');

    unmount();
    render(<App />);
    expect(screen.getByRole('combobox', { name: 'Language' })).toHaveValue('de');
  });

  it('shows the newest transcript first', async () => {
    vi.mocked(transcribe).mockResolvedValueOnce('first').mockResolvedValueOnce('second');
    render(<App />);

    await recordAndStop();
    await screen.findByText('first');
    await recordAndStop();
    await screen.findByText('second');

    const items = screen.getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('second');
    expect(items[1]).toHaveTextContent('first');
  });

  it('keeps the recording after a server failure so "Try again" re-sends it without re-recording', async () => {
    vi.mocked(transcribe)
      .mockRejectedValueOnce(new TranscriptionError('transcription_failed'))
      .mockResolvedValueOnce('Second time lucky');
    render(<App />);

    const user = await recordAndStop();
    expect(await screen.findByRole('alert')).toHaveTextContent('Transcription failed');

    await user.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Second time lucky')).toBeInTheDocument();
    expect(transcribe).toHaveBeenCalledTimes(2);
    expect(vi.mocked(transcribe).mock.calls[1]![0]).toBe(audio); // the same recording
    expect(startRecording).toHaveBeenCalledTimes(1); // no second recording
  });

  it('explains how to fix a blocked microphone, without offering a retry', async () => {
    vi.mocked(startRecording).mockRejectedValue(new RecorderError('permission_denied'));
    render(<App />);

    await userEvent.setup().click(screen.getByRole('button', { name: 'Start recording' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Microphone access is blocked');
    expect(screen.queryByRole('button', { name: 'Try again' })).not.toBeInTheDocument();
  });

  it('does not upload an empty recording', async () => {
    vi.mocked(startRecording).mockImplementation(async () => fakeRecording(new Blob([], { type: 'audio/webm' })));
    render(<App />);

    await recordAndStop();

    expect(await screen.findByRole('alert')).toHaveTextContent('No audio captured');
    expect(transcribe).not.toHaveBeenCalled();
  });

  it('disables recording and explains why when the browser cannot record', () => {
    vi.mocked(isRecordingSupported).mockReturnValue(false);
    render(<App />);

    expect(screen.getByRole('button', { name: 'Start recording' })).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('Recording isn’t supported here');
  });
});

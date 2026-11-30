# Voice Transcriber

Record audio in the browser, upload it, get a transcript back.

- **Frontend:** React 19 + TypeScript (Vite), tested with Vitest + Testing Library
- **Backend:** C# / ASP.NET Core 10 minimal API, tested with xUnit + `WebApplicationFactory`
- **Transcription:** three interchangeable providers behind one interface:
  - **OpenAI** `gpt-4o-mini-transcribe` (hosted, needs an API key)
  - **Whisper**: free, open-source, **self-hosted** Whisper via [Speaches](https://speaches.ai) in Docker, so audio never leaves your machine
  - **Fake**: canned transcript, so everything runs with no key and no Docker

> The brief prefers Kotlin + Ktor but allows another language. I used C# / ASP.NET Core because it is the backend stack I'm most productive in. The design (thin endpoint, provider interface, typed config, problem+json errors) maps directly onto Ktor.

## How it works

```
Browser                                   Backend                                 OpenAI
───────                                   ───────                                 ──────
MediaRecorder ─► Blob (webm/opus or mp4)
               POST /api/transcriptions ─► validate (size, type) ─► ITranscriptionService ─► /audio/transcriptions
               multipart, field "audio"                                              ◄── { text }
  show text  ◄── 200 { "text": "…" }     ◄─
  or message ◄── 4xx/5xx problem+json { "code": "…" }
```

```
backend/
  src/Transcriber.Api/
    Program.cs                    DI, config validation, routes
    TranscriptionEndpoint.cs      POST /api/transcriptions: read form → validate → transcribe → respond
    AudioUploadValidator.cs       pure validation + MIME type → file extension mapping
    TranscriptionOptions.cs       typed configuration
    Transcription/                ITranscriptionService, OpenAI + Whisper + Fake implementations
  tests/Transcriber.Api.Tests/    validator unit tests, OpenAI + Whisper client tests, endpoint integration tests
whisper.compose.yml               starts the self-hosted Whisper server (optional)
frontend/src/
  App.tsx                         page layout
  useTranscriber.ts               the flow: status, start / stop / retry, transcript history
  recorder.ts                     getUserMedia + MediaRecorder, format choice, error mapping
  api.ts                          fetch client for the endpoint
  errors.ts                       error code → user-facing message
  components/                     RecordButton, ErrorBanner, TranscriptList
```

## Run it locally

**Prerequisites:** [.NET SDK 10](https://dotnet.microsoft.com/download), Node.js 20.19+ or 22, and an OpenAI API key (optional, see the Fake provider).

**1. Backend** (http://localhost:5080)

```bash
cd backend

# Real transcription
export OPENAI_API_KEY=sk-...
dotnet run --project src/Transcriber.Api

# Or, without a key: canned transcript, same request/response path
Transcription__Provider=Fake dotnet run --project src/Transcriber.Api

# Or, free self-hosted Whisper (start the Whisper server first, see below)
Transcription__Provider=Whisper dotnet run --project src/Transcriber.Api
```

Check: `curl http://localhost:5080/healthz` → `Healthy`. If the provider is OpenAI and no key is set, the app refuses to start and says what to set.

**Optional: the self-hosted Whisper server** (http://localhost:8000). Needs [Docker Desktop](https://www.docker.com/products/docker-desktop/).

```bash
# from the repo root
docker compose -f whisper.compose.yml up -d                                  # first start downloads the image
curl -X POST http://localhost:8000/v1/models/Systran/faster-whisper-small    # one-time model download (~500 MB)
curl http://localhost:8000/v1/models                                         # the model should be listed
docker compose -f whisper.compose.yml down                                   # stop it
```

The model is kept in a Docker volume, so the download is only needed once. If transcriptions fail and the backend log shows `Whisper server returned 404 ... is not installed locally`, the model step was skipped.

It runs on the CPU. On a laptop a short note takes a few seconds, and the first request after startup is slower. `Systran/faster-whisper-small` is multilingual (German + English). For better accuracy, download `Systran/faster-whisper-medium` the same way and set `Transcription__Whisper__Model=Systran/faster-whisper-medium`.

**2. Frontend** (http://localhost:5173)

```bash
cd frontend
npm install
npm run dev
```

Open http://localhost:5173, click the microphone, speak, then click again to stop. Vite proxies `/api` to the backend (override the target with `API_URL=http://host:port npm run dev`), so the browser sees one origin and no CORS setup is needed. `localhost` counts as a secure context, which browsers require for microphone access.

**Call the API directly**

```bash
curl -F "audio=@sample.webm;type=audio/webm" http://localhost:5080/api/transcriptions
# {"text":"…"}
```

**Tests**

```bash
cd backend  && dotnet test Transcriber.slnx
cd frontend && npm test        # also: npm run typecheck, npm run build
```

CI (`.github/workflows/ci.yml`) builds and tests both projects on every push and PR.

## Configuration

Settings live in the `Transcription` section of `appsettings.json`. Override them with environment variables, where `__` separates sections (see `backend/.env.example`).

| Env var | Default | Notes |
|---|---|---|
| `OPENAI_API_KEY` | none | Required unless the provider is `Fake` |
| `Transcription__Provider` | `OpenAI` | `OpenAI`, `Whisper` or `Fake` |
| `Transcription__OpenAI__Model` | `gpt-4o-mini-transcribe` | or `gpt-4o-transcribe`, `whisper-1` |
| `Transcription__OpenAI__Language` | auto-detect | e.g. `de`; improves accuracy. The language picked in the UI overrides it |
| `Transcription__OpenAI__TimeoutSeconds` | `60` | |
| `Transcription__Whisper__BaseUrl` | `http://localhost:8000/v1/` | The Speaches server |
| `Transcription__Whisper__Model` | `Systran/faster-whisper-small` | Must match the model the server downloaded |
| `Transcription__Whisper__Language` | auto-detect | e.g. `de`. The language picked in the UI overrides it |
| `Transcription__Whisper__TimeoutSeconds` | `120` | Higher because CPU inference is slower |
| `Transcription__Whisper__ApiKey` | none | Only if the server was started with `API_KEY` |
| `Transcription__MaxUploadBytes` | `26214400` (25 MB) | Same as OpenAI's limit |

No key is committed: `appsettings.json` ships with an empty key, and `.env*` is git-ignored.

## API

`POST /api/transcriptions`: `multipart/form-data` with the recording in a field named `audio`, plus an optional `language` field (ISO-639-1, e.g. `de`, `en`). Without it, or when it is empty, the configured `Language` is used, or the provider auto-detects.

- **200** `{ "text": "Blutdruck 120 zu 80." }`
- **Errors** are [RFC 7807](https://www.rfc-editor.org/rfc/rfc7807) `application/problem+json` with a stable `code`:

| Status | `code` | When |
|---|---|---|
| 400 | `invalid_upload` | Not multipart, malformed form, or no `audio` field |
| 400 | `empty_audio` | The file is empty |
| 400 | `unsupported_language` | `language` is not a two-letter ISO-639-1 code |
| 413 | `audio_too_large` | Over `MaxUploadBytes` |
| 415 | `unsupported_audio_format` | Not an accepted audio type |
| 502 | `transcription_failed` | Provider error, timeout, bad key, unexpected response |

Accepted formats: WebM/Opus and Ogg/Opus (Chrome, Edge, Firefox), MP4 (Safari), MP3, M4A, WAV.

## Architecture decisions

**Backend**

- **Provider behind an interface.** The endpoint only knows `ITranscriptionService`. All OpenAI details (multipart format, file extension, error handling) stay in `OpenAiTranscriptionService`, which turns every failure into a `TranscriptionException`. The self-hosted **Whisper** provider was added exactly this way: one new class and one config value, with no changes to the endpoint, the frontend or the other providers.
- **Fail fast on bad config.** Options are validated at startup (`ValidateOnStart`), so a missing key stops the app immediately instead of failing on the first request.
- **Pure, unit-tested validation.** `AudioUploadValidator` has no ASP.NET dependencies. It also maps `audio/webm;codecs=opus` → `webm`, because OpenAI detects the format from the file extension. Getting this wrong is the classic "works in Chrome, fails in Safari" bug.
- **Stable error codes, client-owned wording.** The API returns machine-readable codes, and the frontend decides the text. Provider error bodies are logged (truncated), never returned to the client.
- **The form is read by hand** instead of binding `IFormFile`, so every failure mode returns our own problem response, and the body-size limit follows configuration.
- **Privacy by default.** Logs contain only metadata (size, format, latency), never transcript text, which could contain patient data. Audio is not stored. ASP.NET may buffer large uploads to a temp file during the request, and it deletes that file when the request ends.

**Frontend**

- **One `status` value as a discriminated union** (`idle | starting | recording | transcribing | error`). The UI renders from it, and the button is disabled while busy, so impossible states (two recordings, uploading while recording) can't happen.
- **`useTranscriber` owns the flow.** Components are presentational. `recorder.ts` and `api.ts` are thin wrappers around browser APIs, so tests mock those two modules and exercise the real hook and UI.
- **Format negotiation.** `pickMimeType` prefers Opus/WebM and falls back to MP4 for Safari.

**UX**

- One record/stop button with a clear state, a spinner while waiting, and an elapsed timer with a 5-minute cap (auto-stop)
- Specific, actionable errors: blocked permission (and how to fix it), no microphone, mic in use, unsupported browser, server unreachable
- **Retry without re-recording:** after a network or provider failure the recording is kept, and "Try again" re-sends it
- Transcript history (newest first), copy to clipboard, and a "No speech detected" state
- `aria-live` status, labelled controls, focus rings, dark mode, `prefers-reduced-motion`

## Assumptions & trade-offs

- **Request/response, not streaming.** Simple and robust, and latency is fine for short notes, but nothing appears until the user stops. Streaming is the natural next step.
- **Hosted vs self-hosted.** OpenAI gives strong German and English accuracy with no ops work, but real patient data would need a DPA and EU residency. Self-hosted Whisper keeps audio on our own machines and costs nothing per request. In exchange we run the server, and on a CPU it is slower, with somewhat lower accuracy for the smaller models. In production it would run on a GPU (`latest-cuda` image).
- **Whisper was tested end to end** with spoken English in both browser formats (webm/opus and mp4/aac). On an Apple Silicon laptop CPU it took roughly 6–11 s per short note.
- **Whisper and OpenAI clients are separate classes** even though the APIs look alike. That keeps the existing OpenAI provider untouched, and they can diverge (auth, models, error bodies). If they stay identical, I could extract a shared base later.
- **One generic provider error (502).** Timeouts, provider rate limits and outages all show "try again" in the UI, so I didn't split them into separate codes yet.
- **No auth, persistence or rate limiting.** Transcripts live in browser memory for the session. Before exposing this publicly, I would add auth and per-user rate limiting, because every request costs money.
- **Content type is trusted after allow-listing.** Corrupt audio is rejected by the provider (→ 502). Magic-byte sniffing would catch it earlier.
- **No `package-lock.json` committed yet.** Run `npm install` once, commit the lockfile, then switch CI to `npm ci`.

## Next steps

1. **Streaming transcription** over a WebSocket, with partial results while the user speaks
2. **Hardening:** auth, rate limiting (ASP.NET `RateLimiter` or at the gateway), retry with backoff for transient provider errors, and more specific error codes (busy vs timeout)
3. **UX:** a live input-level meter (so users see the mic is picking them up), keyboard shortcuts, cancel during upload
4. **Domain vocabulary:** pass a prompt or glossary (medication names, care terms) to improve accuracy, then post-process into structured fields
5. **Production packaging:** serve the built frontend from ASP.NET, add a Dockerfile, structured logging and OpenTelemetry traces
6. **E2E test** with Playwright against the Fake provider, using Chromium's fake microphone (`--use-fake-device-for-media-stream`)
7. **Offline tolerance:** queue recordings in IndexedDB and upload them when the connection returns

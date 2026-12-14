# Epidemic Sound SFX Sourcing Toolkit

Lightweight, reusable Python toolkit for searching, ranking, budgeting, downloading, and documenting sound effects from the official **Epidemic Sound Developer API** (`https://api.epidemicsound.com`).

Built to live outside Unity's `Assets/` directory so runtime game builds never depend on external APIs or credentials.

## Setup

1. Install Python dependencies:
   ```powershell
   pip install -r Tools/SoundSourcing/requirements.txt
   ```
2. Configure your API key as an environment variable (never commit keys):
   ```powershell
   setx EPIDEMIC_SOUND_API_KEY "<your-key>"
   ```
   The toolkit checks the current process environment first and falls back to Windows User environment variables (`HKCU\Environment`) on Windows without printing or logging the credential.

## Verified API Economics (Free Developer Plan)

Verified against `https://developers.epidemicsound.com/docs/report-usage/` and the official OpenAPI specification:

- **Search, category browsing, metadata**: **0 credits** (counts only toward the daily rate limit: 1,500 requests/day, 10 req/s burst on Free plan).
- **Sound effect preview** (`GET /v0/sound-effects/{id}/preview`, 128 kbps MP3): **100 credits** on the Free plan (included on paid Scale/Custom plans).
- **Sound effect download** (`GET /v0/sound-effects/{id}/download`, `quality=high` = 320 kbps MP3, `quality=normal` = 128 kbps MP3): **100 credits** per call.
- **Highest available official SFX format**: `mp3` at `quality=high` (`320 kbps`).

> **Budget Note**: Because previews and high-quality downloads both cost 100 credits on the Free plan, downloading approved top candidates directly at `quality=high` avoids paying 200 credits for the same asset (100 preview + 100 download).

## Safety & Credit Management

- **Dry-run by default**: paid commands (`preview`, `download`) refuse to call credit-consuming endpoints unless `--execute-paid` is explicitly provided.
- **Hard programmatic caps** (configurable per project, default experiment limits):
  - Max 200 search requests
  - Max 30 paid previews
  - Max 50 paid downloads
  - Max 8,000 total credits
- **Deduplication**: already-downloaded sound effect IDs are skipped automatically.
- **Conservative failure accounting**: ambiguous network failures on paid endpoints reserve credits conservatively and are never blindly retried.
- **HTTP 402 halt**: stops all paid operations immediately upon insufficient-credit responses.
- **Caching policy compliance**: metadata cache TTL is capped at 55 minutes (strictly under the official 60-minute limit).
- **CDN pacing**: jittered >= 2s spacing and backoff on HTTP 406 (`pdn.epidemicsound.com`) per official rate-limit guidance.

## Usage

```powershell
# 1. Verify authentication and rate limits (0 credits)
python Tools/SoundSourcing/main.py --config Tools/SoundSourcing/treeclimb_config.json verify

# 2. Browse categories (0 credits)
python Tools/SoundSourcing/main.py --config Tools/SoundSourcing/treeclimb_config.json categories --type all

# 3. Run semantic search plan for a project (0 credits)
python Tools/SoundSourcing/main.py --config Tools/SoundSourcing/treeclimb_config.json search

# 4. Rank candidates from metadata and semantic rank (0 credits)
python Tools/SoundSourcing/main.py --config Tools/SoundSourcing/treeclimb_config.json rank

# 5. Inspect credit ledger / dry-run expenditure estimate (0 credits)
python Tools/SoundSourcing/main.py --config Tools/SoundSourcing/treeclimb_config.json budget --selection <selection.json>

# 6. Execute approved downloads (spends credits; requires explicit --execute-paid)
python Tools/SoundSourcing/main.py --config Tools/SoundSourcing/treeclimb_config.json download --selection <selection.json> --execute-paid
```

## Licensing Reminder

The Epidemic Sound **Free Developer Plan** is strictly for local development, prototyping, and evaluation. Do **not** commit downloaded audio files, raw archives, or provenance archives to public repositories, and do **not** redistribute downloaded audio assets unless covered by an appropriate commercial license.

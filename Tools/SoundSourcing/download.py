"""Budget-guarded sound effect previewing and downloading with deduplication."""

from __future__ import annotations

import re
from pathlib import Path
from typing import Any, Dict, List

from credit_tracker import BudgetGuardError, CreditTracker
from epidemic_client import EpidemicSoundClient
from provenance import ProvenanceStore


SAFE_NAME_RE = re.compile(r"[^a-zA-Z0-9_-]+")


def sanitize_filename(text: str, max_len: int = 56) -> str:
    cleaned = SAFE_NAME_RE.sub("_", text).strip("_")
    return cleaned[:max_len] or "sfx"


def plan_downloads(
    selection_entries: List[Dict[str, Any]],
    tracker: CreditTracker,
) -> Dict[str, Any]:
    """Deduplicate requested selection entries and produce a dry-run expenditure plan."""
    unique_map: Dict[str, Dict[str, Any]] = {}
    for entry in selection_entries:
        sid = entry["id"]
        if sid not in unique_map:
            unique_map[sid] = {
                "id": sid,
                "title": entry.get("title", ""),
                "length": entry.get("length", 0),
                "events": list(entry.get("events") or ([entry["event"]] if "event" in entry else [])),
                "already_downloaded": tracker.has_downloaded(sid),
            }
        else:
            evts = entry.get("events") or ([entry["event"]] if "event" in entry else [])
            for ev in evts:
                if ev not in unique_map[sid]["events"]:
                    unique_map[sid]["events"].append(ev)

    all_ids = list(unique_map.keys())
    estimate = tracker.estimate_batch_cost(preview_ids=[], download_ids=all_ids)
    return {
        "unique_assets": list(unique_map.values()),
        "estimate": estimate,
        "tracker_summary": tracker.summary(),
    }


def execute_downloads(
    selection_entries: List[Dict[str, Any]],
    client: EpidemicSoundClient,
    tracker: CreditTracker,
    provenance: ProvenanceStore,
    raw_dir: Path,
    quality: str = "high",
    audio_format: str = "mp3",
) -> List[Dict[str, Any]]:
    """Download approved unique sound effects using highest official quality (320kbps MP3).

    Requires tracker.execute_paid=True and tracker.dry_run=False.
    Never re-downloads assets already present locally.
    """
    if tracker.dry_run or not tracker.execute_paid:
        raise BudgetGuardError("Download refused: pass --execute-paid (and disable dry-run) to spend credits.")

    plan = plan_downloads(selection_entries, tracker)
    if not plan["estimate"]["within_budget"]:
        raise BudgetGuardError(
            f"Requested batch exceeds configured budget: {plan['estimate']}"
        )

    raw_dir.mkdir(parents=True, exist_ok=True)
    source_format_label = f"{audio_format}_{'320kbps' if quality == 'high' else '128kbps'}"
    results: List[Dict[str, Any]] = []

    for asset in plan["unique_assets"]:
        sid = asset["id"]
        title = asset["title"]
        events = asset["events"]

        if tracker.has_downloaded(sid):
            existing = tracker.get_downloaded_record(sid)
            results.append(
                {
                    "id": sid,
                    "title": title,
                    "status": "skipped_already_downloaded",
                    "local_path": existing.get("local_path") if existing else None,
                    "credit_cost": 0,
                }
            )
            continue

        short_id = sid.split("-")[0]
        filename = f"{short_id}_{sanitize_filename(title)}.{audio_format}"
        dest_path = raw_dir / filename

        # 1. Request signed download URL (charges 100 credits)
        url_resp = client.request_download_url(
            sound_effect_id=sid,
            quality=quality,
            audio_format=audio_format,
            allow_duplicate=False,
        )
        signed_url = url_resp.get("url")
        expires = url_resp.get("expires")
        if not signed_url:
            tracker.record_paid_download(
                sound_effect_id=sid,
                http_status=200,
                succeeded=False,
                ambiguous=True,
                quality=quality,
                audio_format=audio_format,
                note="API returned 200 without signed URL",
            )
            raise RuntimeError(f"Download endpoint did not return a URL for {sid}")

        # 2. Fetch audio binary from CDN (unmodified signed URL, 0 additional credits)
        byte_count = client.fetch_signed_audio_file(
            signed_url=signed_url,
            expires_iso=expires,
            destination_path=dest_path,
        )

        # 3. Record charge + provenance (NEVER recording signed_url)
        tracker.record_paid_download(
            sound_effect_id=sid,
            http_status=200,
            succeeded=True,
            ambiguous=False,
            local_path=str(dest_path),
            quality=quality,
            audio_format=audio_format,
            expires=expires,
            note=f"Downloaded {byte_count} bytes ({source_format_label})",
        )
        provenance.record_asset(
            sound_effect_id=sid,
            original_title=title,
            source_format=source_format_label,
            intended_events=events,
            local_raw_path=str(dest_path),
            credit_cost=tracker.limits.download_credit_cost,
            duration_seconds=asset.get("length"),
            assessment_basis="metadata_and_semantic_rank",
        )
        results.append(
            {
                "id": sid,
                "title": title,
                "status": "downloaded",
                "local_path": str(dest_path),
                "bytes": byte_count,
                "source_format": source_format_label,
                "credit_cost": tracker.limits.download_credit_cost,
            }
        )

    return results


def execute_previews(
    selection_entries: List[Dict[str, Any]],
    client: EpidemicSoundClient,
    tracker: CreditTracker,
    preview_dir: Path,
) -> List[Dict[str, Any]]:
    """Fetch 128kbps MP3 previews (100 credits each on Free plan). Strictly guarded."""
    if tracker.dry_run or not tracker.execute_paid:
        raise BudgetGuardError("Preview refused: pass --execute-paid (and disable dry-run) to spend credits.")

    preview_dir.mkdir(parents=True, exist_ok=True)
    results: List[Dict[str, Any]] = []
    seen = set()

    for entry in selection_entries:
        sid = entry["id"]
        if sid in seen:
            continue
        seen.add(sid)
        title = entry.get("title", "")
        if tracker.has_previewed(sid) or tracker.has_downloaded(sid):
            results.append({"id": sid, "title": title, "status": "skipped_existing", "credit_cost": 0})
            continue

        short_id = sid.split("-")[0]
        dest_path = preview_dir / f"preview_{short_id}_{sanitize_filename(title)}.mp3"
        resp = client.request_preview_url(sound_effect_id=sid, allow_duplicate=False)
        signed_url = resp.get("url")
        expires = resp.get("expires")
        byte_count = client.fetch_signed_audio_file(
            signed_url=signed_url,
            expires_iso=expires,
            destination_path=dest_path,
        )
        results.append(
            {
                "id": sid,
                "title": title,
                "status": "previewed",
                "local_path": str(dest_path),
                "bytes": byte_count,
                "credit_cost": tracker.limits.preview_credit_cost,
            }
        )

    return results

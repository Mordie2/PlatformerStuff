"""Provenance tracking for downloaded Epidemic Sound assets.

Maintains a clean, auditable provenance manifest without ever storing API keys
or signed download URLs.
"""

from __future__ import annotations

import json
import os
from pathlib import Path
from typing import Any, Dict, List, Optional

from credit_tracker import utc_now_iso


DEFAULT_LICENSE_TEXT = (
    "Epidemic Sound API Developer License (Free Plan — strictly restricted to local "
    "development, evaluation, and prototyping; no commercial licence, no public "
    "distribution or redistribution of source audio)."
)


class ProvenanceStore:
    """Persistent provenance manifest manager."""

    def __init__(self, manifest_path: Path) -> None:
        self.manifest_path = Path(manifest_path)
        self.manifest_path.parent.mkdir(parents=True, exist_ok=True)
        self._data = self._load()

    def _default(self) -> Dict[str, Any]:
        return {
            "schema_version": 1,
            "source_provider": "Epidemic Sound Developer API",
            "applicable_license": DEFAULT_LICENSE_TEXT,
            "updated_at": utc_now_iso(),
            "assets": {},
        }

    def _load(self) -> Dict[str, Any]:
        if not self.manifest_path.exists():
            return self._default()
        with self.manifest_path.open("r", encoding="utf-8") as handle:
            data = json.load(handle)
        if "assets" not in data:
            data["assets"] = {}
        return data

    def _save(self) -> None:
        self._data["updated_at"] = utc_now_iso()
        tmp = self.manifest_path.with_suffix(".tmp")
        with tmp.open("w", encoding="utf-8") as handle:
            json.dump(self._data, handle, indent=2, ensure_ascii=False)
        os.replace(tmp, self.manifest_path)

    def record_asset(
        self,
        sound_effect_id: str,
        original_title: str,
        source_format: str,
        intended_events: List[str],
        local_raw_path: str,
        credit_cost: int,
        local_destination: Optional[str] = None,
        processing_performed: Optional[List[str]] = None,
        duration_seconds: Optional[float] = None,
        assessment_basis: str = "metadata_and_semantic_rank",
        technical_metrics: Optional[Dict[str, Any]] = None,
    ) -> None:
        # Guard against accidentally storing signed URLs or bearer credentials
        for val in (local_raw_path, local_destination or "", original_title):
            if "signature=" in val or "epidemic_live_" in val or "https://" in val:
                raise ValueError("Refusing to write sensitive URL or credential into provenance manifest.")

        existing = self._data["assets"].get(sound_effect_id) or {}
        merged_events = sorted(set(existing.get("intended_gameplay_events", [])) | set(intended_events))
        self._data["assets"][sound_effect_id] = {
            "source_provider": "Epidemic Sound Developer API",
            "sound_effect_id": sound_effect_id,
            "original_title": original_title,
            "source_format": source_format,
            "duration_seconds": duration_seconds if duration_seconds is not None else existing.get("duration_seconds"),
            "download_date": existing.get("download_date") or utc_now_iso(),
            "intended_gameplay_events": merged_events,
            "applicable_license": DEFAULT_LICENSE_TEXT,
            "processing_performed": processing_performed if processing_performed is not None else existing.get("processing_performed", ["none (original raw master preserved)"]),
            "local_raw_path": local_raw_path,
            "local_destination": local_destination or existing.get("local_destination") or "",
            "credit_cost": existing.get("credit_cost", credit_cost),
            "assessment_basis": assessment_basis,
            "technical_metrics": technical_metrics if technical_metrics is not None else existing.get("technical_metrics"),
        }
        self._save()

    def update_processing(
        self,
        sound_effect_id: str,
        local_destination: str,
        processing_performed: List[str],
        assessment_basis: str = "technical_audio_analysis",
        technical_metrics: Optional[Dict[str, Any]] = None,
    ) -> None:
        if sound_effect_id not in self._data["assets"]:
            raise KeyError(f"Unknown sound_effect_id in provenance: {sound_effect_id}")
        rec = self._data["assets"][sound_effect_id]
        rec["local_destination"] = local_destination
        rec["processing_performed"] = processing_performed
        rec["assessment_basis"] = assessment_basis
        if technical_metrics is not None:
            rec["technical_metrics"] = technical_metrics
        self._save()

    def all_assets(self) -> Dict[str, Any]:
        return dict(self._data.get("assets", {}))

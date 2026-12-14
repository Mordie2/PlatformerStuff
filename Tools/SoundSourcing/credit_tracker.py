"""Strict credit accounting and budget enforcement for Epidemic Sound API calls.

Never stores API keys or signed download URLs. Persists a local JSON ledger
tracking every search, paid preview, and paid download along with conservative
accounting for ambiguous failures.
"""

from __future__ import annotations

import json
import os
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional


class BudgetGuardError(RuntimeError):
    """Raised when an operation is blocked by dry-run mode or credit/request caps."""


class OutOfCreditsError(RuntimeError):
    """Raised when the Epidemic Sound API returns HTTP 402 (insufficient credits)."""


@dataclass(frozen=True)
class BudgetLimits:
    max_search_requests: int = 200
    max_paid_previews: int = 30
    max_paid_downloads: int = 50
    max_total_credits: int = 8000
    preview_credit_cost: int = 100
    download_credit_cost: int = 100

    @classmethod
    def from_dict(cls, data: Dict[str, Any]) -> "BudgetLimits":
        return cls(
            max_search_requests=int(data.get("max_search_requests", 200)),
            max_paid_previews=int(data.get("max_paid_previews", 30)),
            max_paid_downloads=int(data.get("max_paid_downloads", 50)),
            max_total_credits=int(data.get("max_total_credits", 8000)),
            preview_credit_cost=int(data.get("preview_credit_cost", 100)),
            download_credit_cost=int(data.get("download_credit_cost", 100)),
        )


def utc_now_iso() -> str:
    return datetime.now(timezone.utc).isoformat().replace("+00:00", "Z")


class CreditTracker:
    """Persistent credit and request-budget guardian."""

    def __init__(
        self,
        ledger_path: Path,
        limits: BudgetLimits,
        dry_run: bool = True,
        execute_paid: bool = False,
    ) -> None:
        self.ledger_path = Path(ledger_path)
        self.limits = limits
        self.dry_run = dry_run
        self.execute_paid = execute_paid and not dry_run
        self.ledger_path.parent.mkdir(parents=True, exist_ok=True)
        self._state = self._load()

    def _default_state(self) -> Dict[str, Any]:
        return {
            "schema_version": 1,
            "created_at": utc_now_iso(),
            "updated_at": utc_now_iso(),
            "counts": {
                "search_requests": 0,
                "free_browse_requests": 0,
                "paid_previews": 0,
                "paid_downloads": 0,
                "credits_spent": 0,
                "ambiguous_credits_reserved": 0,
            },
            "halted_out_of_credits": False,
            "downloaded_assets": {},
            "previewed_assets": {},
            "audit_log": [],
        }

    def _load(self) -> Dict[str, Any]:
        if not self.ledger_path.exists():
            return self._default_state()
        with self.ledger_path.open("r", encoding="utf-8") as handle:
            data = json.load(handle)
        defaults = self._default_state()
        for key, value in defaults.items():
            if key not in data:
                data[key] = value
        for key, value in defaults["counts"].items():
            if key not in data["counts"]:
                data["counts"][key] = value
        return data

    def _save(self) -> None:
        self._state["updated_at"] = utc_now_iso()
        temp_path = self.ledger_path.with_suffix(".tmp")
        with temp_path.open("w", encoding="utf-8") as handle:
            json.dump(self._state, handle, indent=2, ensure_ascii=False)
        os.replace(temp_path, self.ledger_path)

    @property
    def counts(self) -> Dict[str, int]:
        return dict(self._state["counts"])

    @property
    def effective_credits_used(self) -> int:
        c = self._state["counts"]
        return int(c["credits_spent"]) + int(c["ambiguous_credits_reserved"])

    @property
    def remaining_credit_budget(self) -> int:
        return max(0, self.limits.max_total_credits - self.effective_credits_used)

    def has_downloaded(self, sound_effect_id: str) -> bool:
        record = self._state["downloaded_assets"].get(sound_effect_id)
        if not record:
            return False
        local_path = record.get("local_path")
        return bool(local_path and Path(local_path).exists())

    def get_downloaded_record(self, sound_effect_id: str) -> Optional[Dict[str, Any]]:
        return self._state["downloaded_assets"].get(sound_effect_id)

    def has_previewed(self, sound_effect_id: str) -> bool:
        return sound_effect_id in self._state["previewed_assets"]

    def assert_can_search(self) -> None:
        used = int(self._state["counts"]["search_requests"])
        if used >= self.limits.max_search_requests:
            raise BudgetGuardError(
                f"Search request cap reached ({used}/{self.limits.max_search_requests})."
            )

    def assert_can_preview(self, sound_effect_id: str, allow_duplicate: bool = False) -> None:
        if self.dry_run or not self.execute_paid:
            raise BudgetGuardError(
                "Paid preview blocked: dry-run mode is active or --execute-paid was not set."
            )
        if self._state.get("halted_out_of_credits"):
            raise OutOfCreditsError(
                "Paid operations halted because the API previously returned HTTP 402."
            )
        if not allow_duplicate and self.has_previewed(sound_effect_id):
            raise BudgetGuardError(
                f"Sound effect {sound_effect_id} was already previewed. Refusing duplicate charge."
            )
        used_previews = int(self._state["counts"]["paid_previews"])
        if used_previews >= self.limits.max_paid_previews:
            raise BudgetGuardError(
                f"Paid preview cap reached ({used_previews}/{self.limits.max_paid_previews})."
            )
        projected = self.effective_credits_used + self.limits.preview_credit_cost
        if projected > self.limits.max_total_credits:
            raise BudgetGuardError(
                f"Credit cap would be exceeded ({projected}/{self.limits.max_total_credits})."
            )

    def assert_can_download(self, sound_effect_id: str, allow_duplicate: bool = False) -> None:
        if self.dry_run or not self.execute_paid:
            raise BudgetGuardError(
                "Paid download blocked: dry-run mode is active or --execute-paid was not set."
            )
        if self._state.get("halted_out_of_credits"):
            raise OutOfCreditsError(
                "Paid operations halted because the API previously returned HTTP 402."
            )
        if not allow_duplicate and self.has_downloaded(sound_effect_id):
            raise BudgetGuardError(
                f"Sound effect {sound_effect_id} is already downloaded locally. Refusing duplicate charge."
            )
        used_downloads = int(self._state["counts"]["paid_downloads"])
        if used_downloads >= self.limits.max_paid_downloads:
            raise BudgetGuardError(
                f"Paid download cap reached ({used_downloads}/{self.limits.max_paid_downloads})."
            )
        projected = self.effective_credits_used + self.limits.download_credit_cost
        if projected > self.limits.max_total_credits:
            raise BudgetGuardError(
                f"Credit cap would be exceeded ({projected}/{self.limits.max_total_credits})."
            )

    def record_search(self, endpoint: str, query_summary: str, http_status: int, cached: bool = False) -> None:
        if not cached:
            if "/search" in endpoint:
                self._state["counts"]["search_requests"] += 1
            else:
                self._state["counts"]["free_browse_requests"] += 1
        self._append_log(
            operation="search" if "/search" in endpoint else "browse",
            endpoint=endpoint,
            sound_effect_id=None,
            http_status=http_status,
            credit_cost=0,
            ambiguous=False,
            note=f"{'cached: ' if cached else ''}{query_summary[:120]}",
        )
        self._save()

    def record_paid_preview(
        self,
        sound_effect_id: str,
        http_status: int,
        succeeded: bool,
        ambiguous: bool = False,
        local_path: Optional[str] = None,
        note: str = "",
    ) -> None:
        cost = 0
        if succeeded:
            cost = self.limits.preview_credit_cost
            self._state["counts"]["paid_previews"] += 1
            self._state["counts"]["credits_spent"] += cost
            self._state["previewed_assets"][sound_effect_id] = {
                "previewed_at": utc_now_iso(),
                "local_path": local_path,
                "credit_cost": cost,
            }
        elif ambiguous:
            cost = self.limits.preview_credit_cost
            self._state["counts"]["paid_previews"] += 1
            self._state["counts"]["ambiguous_credits_reserved"] += cost
        self._append_log(
            operation="preview",
            endpoint=f"/v0/sound-effects/{sound_effect_id}/preview",
            sound_effect_id=sound_effect_id,
            http_status=http_status,
            credit_cost=cost,
            ambiguous=ambiguous,
            note=note,
        )
        self._save()

    def record_paid_download(
        self,
        sound_effect_id: str,
        http_status: int,
        succeeded: bool,
        ambiguous: bool = False,
        local_path: Optional[str] = None,
        quality: str = "high",
        audio_format: str = "mp3",
        expires: Optional[str] = None,
        note: str = "",
    ) -> None:
        cost = 0
        if succeeded:
            cost = self.limits.download_credit_cost
            self._state["counts"]["paid_downloads"] += 1
            self._state["counts"]["credits_spent"] += cost
            self._state["downloaded_assets"][sound_effect_id] = {
                "downloaded_at": utc_now_iso(),
                "local_path": local_path,
                "quality": quality,
                "format": audio_format,
                "expires": expires,
                "credit_cost": cost,
            }
        elif ambiguous:
            cost = self.limits.download_credit_cost
            self._state["counts"]["paid_downloads"] += 1
            self._state["counts"]["ambiguous_credits_reserved"] += cost
        self._append_log(
            operation="download",
            endpoint=f"/v0/sound-effects/{sound_effect_id}/download",
            sound_effect_id=sound_effect_id,
            http_status=http_status,
            credit_cost=cost,
            ambiguous=ambiguous,
            note=note,
        )
        self._save()

    def mark_out_of_credits(self, endpoint: str, sound_effect_id: Optional[str]) -> None:
        self._state["halted_out_of_credits"] = True
        self._append_log(
            operation="halt_402",
            endpoint=endpoint,
            sound_effect_id=sound_effect_id,
            http_status=402,
            credit_cost=0,
            ambiguous=False,
            note="API returned HTTP 402 Out of credits; paid operations halted.",
        )
        self._save()

    def _append_log(
        self,
        operation: str,
        endpoint: str,
        sound_effect_id: Optional[str],
        http_status: int,
        credit_cost: int,
        ambiguous: bool,
        note: str,
    ) -> None:
        self._state["audit_log"].append(
            {
                "timestamp": utc_now_iso(),
                "operation": operation,
                "endpoint": endpoint,
                "sound_effect_id": sound_effect_id,
                "http_status": http_status,
                "credit_cost": credit_cost,
                "ambiguous": ambiguous,
                "note": note,
            }
        )

    def summary(self) -> Dict[str, Any]:
        c = self._state["counts"]
        return {
            "dry_run": self.dry_run,
            "execute_paid": self.execute_paid,
            "halted_out_of_credits": bool(self._state.get("halted_out_of_credits")),
            "search_requests": f"{c['search_requests']}/{self.limits.max_search_requests}",
            "free_browse_requests": c["free_browse_requests"],
            "paid_previews": f"{c['paid_previews']}/{self.limits.max_paid_previews}",
            "paid_downloads": f"{c['paid_downloads']}/{self.limits.max_paid_downloads}",
            "credits_spent": c["credits_spent"],
            "ambiguous_credits_reserved": c["ambiguous_credits_reserved"],
            "effective_credits_used": f"{self.effective_credits_used}/{self.limits.max_total_credits}",
            "remaining_credit_budget": self.remaining_credit_budget,
            "unique_downloaded_assets": len(self._state["downloaded_assets"]),
            "unique_previewed_assets": len(self._state["previewed_assets"]),
        }

    def estimate_batch_cost(
        self,
        preview_ids: List[str],
        download_ids: List[str],
    ) -> Dict[str, Any]:
        unique_previews = [sid for sid in dict.fromkeys(preview_ids) if not self.has_previewed(sid)]
        unique_downloads = [sid for sid in dict.fromkeys(download_ids) if not self.has_downloaded(sid)]
        preview_cost = len(unique_previews) * self.limits.preview_credit_cost
        download_cost = len(unique_downloads) * self.limits.download_credit_cost
        total_new_cost = preview_cost + download_cost
        projected_total = self.effective_credits_used + total_new_cost
        within_limits = (
            self._state["counts"]["paid_previews"] + len(unique_previews) <= self.limits.max_paid_previews
            and self._state["counts"]["paid_downloads"] + len(unique_downloads) <= self.limits.max_paid_downloads
            and projected_total <= self.limits.max_total_credits
        )
        return {
            "new_previews": len(unique_previews),
            "new_downloads": len(unique_downloads),
            "skipped_existing_downloads": len(dict.fromkeys(download_ids)) - len(unique_downloads),
            "preview_credits": preview_cost,
            "download_credits": download_cost,
            "total_new_credits": total_new_cost,
            "projected_total_credits": projected_total,
            "max_total_credits": self.limits.max_total_credits,
            "within_budget": within_limits,
        }

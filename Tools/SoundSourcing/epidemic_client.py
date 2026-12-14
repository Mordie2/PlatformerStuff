"""Official Epidemic Sound Developer API client for Sound Effects.

Implements only documented /v0/sound-effects/* endpoints on
https://api.epidemicsound.com using Bearer API key authentication.
Never logs, prints, or persists credentials or signed audio URLs.
"""

from __future__ import annotations

import hashlib
import json
import os
import random
import re
import time
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import requests

from credit_tracker import CreditTracker, OutOfCreditsError


RETRYABLE_API_STATUSES = {429, 502, 503, 504}
TRANSIENT_BACKOFF_SECONDS = [0.005, 0.010, 0.020, 0.040, 0.080]
DEFAULT_BASE_URL = "https://api.epidemicsound.com"


class EpidemicApiError(RuntimeError):
    """Structured error from Epidemic Sound API without sensitive headers."""

    def __init__(self, status_code: int, message: str, endpoint: str) -> None:
        super().__init__(f"HTTP {status_code} on {endpoint}: {message}")
        self.status_code = status_code
        self.message = message
        self.endpoint = endpoint


@dataclass
class RateLimitState:
    burst_remaining: Optional[int] = None
    burst_limit: Optional[int] = None
    burst_reset_seconds: Optional[int] = None
    daily_remaining: Optional[int] = None
    daily_limit: Optional[int] = None
    daily_reset_seconds: Optional[int] = None

    def to_dict(self) -> Dict[str, Optional[int]]:
        return {
            "burst_remaining": self.burst_remaining,
            "burst_limit": self.burst_limit,
            "burst_reset_seconds": self.burst_reset_seconds,
            "daily_remaining": self.daily_remaining,
            "daily_limit": self.daily_limit,
            "daily_reset_seconds": self.daily_reset_seconds,
        }


def load_api_key_from_env(env_var_name: str = "EPIDEMIC_SOUND_API_KEY") -> Tuple[str, str]:
    """Read API key from process environment, falling back to Windows User env if needed.

    Returns (api_key, source_label). Never logs or echoes the key value.
    """
    proc_val = os.environ.get(env_var_name, "").strip()
    if proc_val:
        return proc_val, "process_env"

    if os.name == "nt":
        try:
            import winreg

            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Environment") as reg_key:
                val, _ = winreg.QueryValueEx(reg_key, env_var_name)
                if isinstance(val, str) and val.strip():
                    return val.strip(), "windows_user_registry_env"
        except OSError:
            pass

    raise RuntimeError(
        f"Environment variable '{env_var_name}' was not found in the current process "
        f"or Windows user environment. Configure '{env_var_name}' and retry."
    )


def _parse_rate_limit_headers(
    rate_limit_header: Optional[str],
    policy_header: Optional[str],
) -> RateLimitState:
    state = RateLimitState()
    if rate_limit_header:
        burst_m = re.search(r'"burst"\s*;\s*r=(\d+)\s*;\s*t=(\d+)', rate_limit_header)
        if burst_m:
            state.burst_remaining = int(burst_m.group(1))
            state.burst_reset_seconds = int(burst_m.group(2))
        daily_m = re.search(r'"daily"\s*;\s*r=(\d+)\s*;\s*t=(\d+)', rate_limit_header)
        if daily_m:
            state.daily_remaining = int(daily_m.group(1))
            state.daily_reset_seconds = int(daily_m.group(2))
    if policy_header:
        burst_q = re.search(r'"burst"\s*;\s*q=(\d+)', policy_header)
        if burst_q:
            state.burst_limit = int(burst_q.group(1))
        daily_q = re.search(r'"daily"\s*;\s*q=(\d+)', policy_header)
        if daily_q:
            state.daily_limit = int(daily_q.group(1))
    return state


class EpidemicSoundClient:
    """Rate-limited, budget-enforced client for Epidemic Sound SFX endpoints."""

    def __init__(
        self,
        tracker: CreditTracker,
        api_config: Dict[str, Any],
        cache_dir: Optional[Path] = None,
    ) -> None:
        self.tracker = tracker
        self.base_url = str(api_config.get("base_url", DEFAULT_BASE_URL)).rstrip("/")
        self.api_key_env = str(api_config.get("api_key_env", "EPIDEMIC_SOUND_API_KEY"))
        self.partner_user_id = str(api_config.get("partner_user_id", "local-dev-sound-sourcing"))
        self.timeout_seconds = float(api_config.get("timeout_seconds", 25))
        self.min_request_interval = float(api_config.get("min_request_interval_seconds", 0.25))
        self.cdn_download_interval = float(api_config.get("cdn_download_interval_seconds", 2.0))
        # Official API policy caps catalog caching at 60 minutes. Enforce <= 55 minutes.
        requested_ttl = float(api_config.get("cache_ttl_minutes", 55))
        self.cache_ttl_seconds = min(55.0, max(0.0, requested_ttl)) * 60.0
        self.cache_dir = Path(cache_dir) if cache_dir else None
        if self.cache_dir:
            self.cache_dir.mkdir(parents=True, exist_ok=True)

        self._api_key, self.key_source = load_api_key_from_env(self.api_key_env)
        self._last_api_request_ts = 0.0
        self._last_cdn_request_ts = 0.0
        self.last_rate_limit = RateLimitState()

        self._session = requests.Session()
        self._session.headers.update(
            {
                "Accept": "application/json",
                "User-Agent": "TreeClimbSoundSourcing/1.0",
                "x-partner-user-id": self.partner_user_id,
            }
        )

    def _auth_headers(self) -> Dict[str, str]:
        return {"Authorization": f"Bearer {self._api_key}"}

    def _pace_api_request(self) -> None:
        elapsed = time.monotonic() - self._last_api_request_ts
        if elapsed < self.min_request_interval:
            time.sleep(self.min_request_interval - elapsed)
        if (
            self.last_rate_limit.burst_remaining is not None
            and self.last_rate_limit.burst_remaining <= 1
            and self.last_rate_limit.burst_reset_seconds
        ):
            time.sleep(max(0.25, float(self.last_rate_limit.burst_reset_seconds)))

    def _pace_cdn_request(self) -> None:
        elapsed = time.monotonic() - self._last_cdn_request_ts
        target = self.cdn_download_interval + random.uniform(0.15, 0.75)
        if elapsed < target:
            time.sleep(target - elapsed)

    def _cache_file(self, cache_key: str) -> Optional[Path]:
        if not self.cache_dir or self.cache_ttl_seconds <= 0:
            return None
        digest = hashlib.sha256(cache_key.encode("utf-8")).hexdigest()[:24]
        return self.cache_dir / f"cache_{digest}.json"

    def _read_cache(self, cache_key: str) -> Optional[Dict[str, Any]]:
        path = self._cache_file(cache_key)
        if not path or not path.exists():
            return None
        try:
            with path.open("r", encoding="utf-8") as handle:
                payload = json.load(handle)
            cached_at = float(payload.get("cached_at_epoch", 0.0))
            if (time.time() - cached_at) <= self.cache_ttl_seconds:
                return payload.get("data")
            # Expired per 60-minute caching policy: remove stale cache file.
            path.unlink(missing_ok=True)
        except Exception:
            return None
        return None

    def _write_cache(self, cache_key: str, data: Dict[str, Any]) -> None:
        path = self._cache_file(cache_key)
        if not path:
            return
        payload = {"cached_at_epoch": time.time(), "data": data}
        with path.open("w", encoding="utf-8") as handle:
            json.dump(payload, handle, ensure_ascii=False)

    def _request_json(
        self,
        endpoint: str,
        params: Optional[Dict[str, Any]] = None,
        is_paid: bool = False,
    ) -> Tuple[int, Dict[str, Any]]:
        url = f"{self.base_url}{endpoint}"
        max_attempts = 1 if is_paid else 6
        last_error: Optional[Exception] = None

        for attempt in range(max_attempts):
            self._pace_api_request()
            try:
                self._last_api_request_ts = time.monotonic()
                resp = self._session.get(
                    url,
                    params=params,
                    headers=self._auth_headers(),
                    timeout=self.timeout_seconds,
                )
            except requests.RequestException as exc:
                last_error = exc
                if is_paid:
                    # Do NOT auto-retry paid requests on ambiguous network error;
                    # let caller account conservatively.
                    raise
                if attempt + 1 < max_attempts:
                    time.sleep(TRANSIENT_BACKOFF_SECONDS[min(attempt, len(TRANSIENT_BACKOFF_SECONDS) - 1)])
                    continue
                raise

            self.last_rate_limit = _parse_rate_limit_headers(
                resp.headers.get("RateLimit"),
                resp.headers.get("RateLimit-Policy"),
            )

            if resp.status_code == 200:
                return 200, resp.json()

            if resp.status_code == 402:
                raise OutOfCreditsError(
                    f"HTTP 402 Out of credits on {endpoint}. Stopping paid operations."
                )

            if resp.status_code in RETRYABLE_API_STATUSES and not is_paid and attempt + 1 < max_attempts:
                retry_after = resp.headers.get("Retry-After")
                if retry_after and retry_after.isdigit():
                    wait_s = max(0.5, float(retry_after))
                else:
                    wait_s = TRANSIENT_BACKOFF_SECONDS[min(attempt, len(TRANSIENT_BACKOFF_SECONDS) - 1)]
                    if resp.status_code == 429:
                        wait_s = max(1.0, wait_s)
                time.sleep(wait_s)
                continue

            try:
                err_body = resp.json()
                err_msg = err_body.get("message") or json.dumps(err_body)
            except Exception:
                err_msg = resp.text[:300]
            raise EpidemicApiError(resp.status_code, err_msg, endpoint)

        raise RuntimeError(f"Request failed after retries on {endpoint}: {last_error}")

    # --- Free catalog endpoints (0 credits) ---

    def list_categories(
        self,
        category_type: str = "all",
        limit: int = 50,
        offset: int = 0,
        use_cache: bool = True,
    ) -> Dict[str, Any]:
        endpoint = "/v0/sound-effects/categories"
        params = {"type": category_type, "limit": int(limit), "offset": int(offset)}
        cache_key = f"{endpoint}:{json.dumps(params, sort_keys=True)}"
        if use_cache:
            cached = self._read_cache(cache_key)
            if cached is not None:
                self.tracker.record_search(endpoint, f"type={category_type} offset={offset}", 200, cached=True)
                return cached
        status, data = self._request_json(endpoint, params=params, is_paid=False)
        self.tracker.record_search(endpoint, f"type={category_type} offset={offset}", status, cached=False)
        if use_cache:
            self._write_cache(cache_key, data)
        return data

    def get_category(self, category_id: str) -> Dict[str, Any]:
        endpoint = f"/v0/sound-effects/categories/{category_id}"
        status, data = self._request_json(endpoint, is_paid=False)
        self.tracker.record_search(endpoint, f"category={category_id}", status, cached=False)
        return data

    def list_category_tracks(
        self,
        category_id: str,
        limit: int = 50,
        offset: int = 0,
        sort: str = "newest",
        order: str = "desc",
        include_explicit: bool = False,
        use_cache: bool = True,
    ) -> Dict[str, Any]:
        endpoint = f"/v0/sound-effects/categories/{category_id}/tracks"
        params = {
            "limit": min(60, max(1, int(limit))),
            "offset": max(0, int(offset)),
            "sort": sort,
            "order": order,
            "includeExplicit": str(bool(include_explicit)).lower(),
        }
        cache_key = f"{endpoint}:{json.dumps(params, sort_keys=True)}"
        if use_cache:
            cached = self._read_cache(cache_key)
            if cached is not None:
                self.tracker.record_search(endpoint, f"cat={category_id} offset={offset}", 200, cached=True)
                return cached
        status, data = self._request_json(endpoint, params=params, is_paid=False)
        self.tracker.record_search(endpoint, f"cat={category_id} offset={offset}", status, cached=False)
        if use_cache:
            self._write_cache(cache_key, data)
        return data

    def search_sound_effects(
        self,
        term: str,
        limit: int = 50,
        offset: int = 0,
        sort: str = "best-match",
        order: Optional[str] = None,
        include_explicit: bool = False,
        use_cache: bool = True,
    ) -> Dict[str, Any]:
        clean_term = " ".join(term.strip().split())
        if not clean_term:
            raise ValueError("Search term is required and cannot be empty.")
        if len(clean_term) > 500:
            clean_term = clean_term[:500]

        # Official API pitfall: best-match defaults to asc (least relevant) unless desc is explicit.
        resolved_order = order if order is not None else ("desc" if sort == "best-match" else "asc")
        if sort == "best-match" and resolved_order != "desc":
            resolved_order = "desc"

        endpoint = "/v0/sound-effects/search"
        params = {
            "term": clean_term,
            "limit": min(60, max(1, int(limit))),
            "offset": max(0, int(offset)),
            "sort": sort,
            "order": resolved_order,
            "includeExplicit": str(bool(include_explicit)).lower(),
        }
        cache_key = f"{endpoint}:{json.dumps(params, sort_keys=True)}"
        if use_cache:
            cached = self._read_cache(cache_key)
            if cached is not None:
                self.tracker.record_search(endpoint, clean_term, 200, cached=True)
                return cached

        self.tracker.assert_can_search()
        status, data = self._request_json(endpoint, params=params, is_paid=False)
        self.tracker.record_search(endpoint, clean_term, status, cached=False)
        if use_cache:
            self._write_cache(cache_key, data)
        return data

    # --- Paid audio endpoints (strictly guarded by CreditTracker) ---

    def request_preview_url(
        self,
        sound_effect_id: str,
        allow_duplicate: bool = False,
    ) -> Dict[str, Any]:
        """Request signed 128kbps MP3 preview URL (100 credits on Free plan)."""
        self.tracker.assert_can_preview(sound_effect_id, allow_duplicate=allow_duplicate)
        endpoint = f"/v0/sound-effects/{sound_effect_id}/preview"
        try:
            status, data = self._request_json(endpoint, is_paid=True)
        except OutOfCreditsError:
            self.tracker.mark_out_of_credits(endpoint, sound_effect_id)
            raise
        except EpidemicApiError as exc:
            self.tracker.record_paid_preview(
                sound_effect_id=sound_effect_id,
                http_status=exc.status_code,
                succeeded=False,
                ambiguous=False,
                note=exc.message[:160],
            )
            raise
        except requests.RequestException as exc:
            # Ambiguous network failure: reserve credits conservatively.
            self.tracker.record_paid_preview(
                sound_effect_id=sound_effect_id,
                http_status=0,
                succeeded=False,
                ambiguous=True,
                note=f"Ambiguous network error: {type(exc).__name__}",
            )
            raise

        self.tracker.record_paid_preview(
            sound_effect_id=sound_effect_id,
            http_status=status,
            succeeded=True,
            ambiguous=False,
            note="Preview URL issued",
        )
        return data

    def request_download_url(
        self,
        sound_effect_id: str,
        quality: str = "high",
        audio_format: str = "mp3",
        allow_duplicate: bool = False,
    ) -> Dict[str, Any]:
        """Request signed MP3 download URL (100 credits per call)."""
        self.tracker.assert_can_download(sound_effect_id, allow_duplicate=allow_duplicate)
        endpoint = f"/v0/sound-effects/{sound_effect_id}/download"
        params = {"format": audio_format, "quality": quality}
        try:
            status, data = self._request_json(endpoint, params=params, is_paid=True)
        except OutOfCreditsError:
            self.tracker.mark_out_of_credits(endpoint, sound_effect_id)
            raise
        except EpidemicApiError as exc:
            self.tracker.record_paid_download(
                sound_effect_id=sound_effect_id,
                http_status=exc.status_code,
                succeeded=False,
                ambiguous=False,
                quality=quality,
                audio_format=audio_format,
                note=exc.message[:160],
            )
            raise
        except requests.RequestException as exc:
            self.tracker.record_paid_download(
                sound_effect_id=sound_effect_id,
                http_status=0,
                succeeded=False,
                ambiguous=True,
                quality=quality,
                audio_format=audio_format,
                note=f"Ambiguous network error: {type(exc).__name__}",
            )
            raise

        return data

    def fetch_signed_audio_file(
        self,
        signed_url: str,
        expires_iso: Optional[str],
        destination_path: Path,
        max_retries: int = 3,
    ) -> int:
        """Download binary audio from unmodified signed CDN URL.

        Respects URL expiration and handles CDN HTTP 406 firewall delays (>= 2s backoff).
        Never logs or persists the signed URL.
        """
        if expires_iso:
            try:
                exp_dt = datetime.fromisoformat(expires_iso.replace("Z", "+00:00"))
                if datetime.now(timezone.utc) >= exp_dt:
                    raise RuntimeError("Signed audio URL has already expired; refusing fetch.")
            except ValueError:
                pass

        destination_path.parent.mkdir(parents=True, exist_ok=True)
        temp_path = destination_path.with_suffix(destination_path.suffix + ".part")

        for attempt in range(max_retries + 1):
            self._pace_cdn_request()
            self._last_cdn_request_ts = time.monotonic()
            # Pass signed URL unmodified; do NOT send Authorization header to CDN.
            resp = requests.get(
                signed_url,
                headers={"User-Agent": "TreeClimbSoundSourcing/1.0"},
                stream=True,
                timeout=max(30.0, self.timeout_seconds),
            )
            if resp.status_code == 200:
                total_bytes = 0
                with temp_path.open("wb") as handle:
                    for chunk in resp.iter_content(chunk_size=65536):
                        if chunk:
                            handle.write(chunk)
                            total_bytes += len(chunk)
                if total_bytes == 0:
                    temp_path.unlink(missing_ok=True)
                    raise RuntimeError("Downloaded audio file was empty (0 bytes).")
                os.replace(temp_path, destination_path)
                return total_bytes

            if resp.status_code == 406 and attempt < max_retries:
                # Official docs: HTTP 406 on pdn.epidemicsound.com means rate/pattern block;
                # wait at least 2s with exponential backoff.
                retry_after = resp.headers.get("Retry-After")
                wait_s = float(retry_after) if (retry_after and retry_after.isdigit()) else (2.5 * (2 ** attempt))
                time.sleep(wait_s + random.uniform(0.2, 0.8))
                continue

            if resp.status_code in RETRYABLE_API_STATUSES and attempt < max_retries:
                time.sleep(1.5 * (2 ** attempt))
                continue

            raise EpidemicApiError(resp.status_code, "CDN audio fetch failed", "cdn_download")

        raise RuntimeError("CDN audio fetch exhausted retries.")

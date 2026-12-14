"""Semantic search, category browsing, duration filtering, and candidate deduplication."""

from __future__ import annotations

import json
import re
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

from credit_tracker import utc_now_iso
from epidemic_client import EpidemicSoundClient


VARIANT_SUFFIX_RE = re.compile(r"^(.*?)(?:\s+(\d{1,3}))?$")


def parse_ucs_title(title: str) -> Dict[str, Any]:
    """Parse display structure of an Epidemic Sound SFX title (display heuristic only).

    Per official docs, titles follow: Category, Subcategory, Keywords [VariantNumber].
    """
    parts = [p.strip() for p in title.split(",") if p.strip()]
    category = parts[0] if len(parts) >= 1 else ""
    subcategory = parts[1] if len(parts) >= 2 else ""
    keywords = parts[2:] if len(parts) >= 3 else []
    m = VARIANT_SUFFIX_RE.match(title.strip())
    family_base = (m.group(1) if m else title).strip()
    variant_number = int(m.group(2)) if (m and m.group(2)) else None
    return {
        "ucs_category": category,
        "ucs_subcategory": subcategory,
        "keywords": keywords,
        "family_base": family_base,
        "variant_number": variant_number,
    }


def fetch_all_categories(
    client: EpidemicSoundClient,
    category_type: str = "all",
    page_limit: int = 50,
    max_pages: int = 25,
) -> List[Dict[str, Any]]:
    """Fetch paginated sound effect categories (0 credits)."""
    collected: List[Dict[str, Any]] = []
    offset = 0
    for _ in range(max_pages):
        data = client.list_categories(
            category_type=category_type,
            limit=page_limit,
            offset=offset,
        )
        items = data.get("categories") or []
        if not items:
            break
        collected.extend(items)
        next_link = (data.get("links") or {}).get("next")
        if not next_link or len(items) < page_limit:
            break
        offset += page_limit
    return collected


def filter_by_duration(
    candidates: List[Dict[str, Any]],
    min_length: Optional[float] = None,
    max_length: Optional[float] = None,
) -> List[Dict[str, Any]]:
    """Filter SFX candidates by integer duration in seconds returned by API.

    Note: API reports sub-second effects as length=0.
    """
    filtered: List[Dict[str, Any]] = []
    for item in candidates:
        length = float(item.get("length", 0))
        if min_length is not None and length < min_length:
            continue
        if max_length is not None and length > max_length:
            continue
        filtered.append(item)
    return filtered


def run_event_queries(
    client: EpidemicSoundClient,
    event_spec: Dict[str, Any],
    limit_per_query: int = 30,
    include_explicit: bool = False,
) -> Tuple[List[Dict[str, Any]], List[Dict[str, Any]]]:
    """Run all semantic queries for one gameplay event and deduplicate by sound effect ID."""
    by_id: Dict[str, Dict[str, Any]] = {}
    query_logs: List[Dict[str, Any]] = []

    queries: List[str] = list(event_spec.get("queries") or [])
    for query_idx, term in enumerate(queries):
        resp = client.search_sound_effects(
            term=term,
            limit=limit_per_query,
            offset=0,
            sort="best-match",
            order="desc",
            include_explicit=include_explicit,
        )
        effects = resp.get("soundEffects") or []
        query_logs.append(
            {
                "query_index": query_idx,
                "term": term,
                "returned_count": len(effects),
            }
        )
        for rank_zero, item in enumerate(effects):
            sid = item.get("id")
            if not sid:
                continue
            rank = rank_zero + 1
            if sid not in by_id:
                parsed = parse_ucs_title(item.get("title", ""))
                by_id[sid] = {
                    "id": sid,
                    "title": item.get("title", ""),
                    "length": item.get("length", 0),
                    "added": item.get("added"),
                    "ucs_category": parsed["ucs_category"],
                    "ucs_subcategory": parsed["ucs_subcategory"],
                    "family_base": parsed["family_base"],
                    "variant_number": parsed["variant_number"],
                    "best_api_rank": rank,
                    "matched_queries": [{"term": term, "rank": rank}],
                    "assessment_basis": "metadata_and_semantic_rank",
                }
            else:
                existing = by_id[sid]
                existing["best_api_rank"] = min(existing["best_api_rank"], rank)
                existing["matched_queries"].append({"term": term, "rank": rank})

    # Optional category browse supplementation if configured
    for cat_id in event_spec.get("browse_category_ids") or []:
        resp = client.list_category_tracks(
            category_id=cat_id,
            limit=limit_per_query,
            offset=0,
            sort="newest",
            order="desc",
            include_explicit=include_explicit,
        )
        effects = resp.get("soundEffects") or []
        query_logs.append(
            {
                "category_id": cat_id,
                "returned_count": len(effects),
            }
        )
        for rank_zero, item in enumerate(effects):
            sid = item.get("id")
            if not sid:
                continue
            rank = rank_zero + 1
            if sid not in by_id:
                parsed = parse_ucs_title(item.get("title", ""))
                by_id[sid] = {
                    "id": sid,
                    "title": item.get("title", ""),
                    "length": item.get("length", 0),
                    "added": item.get("added"),
                    "ucs_category": parsed["ucs_category"],
                    "ucs_subcategory": parsed["ucs_subcategory"],
                    "family_base": parsed["family_base"],
                    "variant_number": parsed["variant_number"],
                    "best_api_rank": rank + 10,
                    "matched_queries": [{"category_id": cat_id, "rank": rank}],
                    "assessment_basis": "metadata_and_semantic_rank",
                }

    return list(by_id.values()), query_logs


def run_project_search(
    client: EpidemicSoundClient,
    config: Dict[str, Any],
    output_path: Path,
    event_filter: Optional[List[str]] = None,
    limit_per_query: int = 25,
) -> Dict[str, Any]:
    """Execute full project search plan (0 credits) and save deduplicated candidate pool."""
    include_explicit = bool((config.get("api") or {}).get("include_explicit", False))
    events_cfg = config.get("events") or []
    results_by_event: Dict[str, Any] = {}
    global_unique_ids: Dict[str, List[str]] = {}

    for spec in events_cfg:
        event_key = spec.get("slot_id") or spec.get("event_id")
        if event_filter and event_key not in event_filter and spec.get("event_id") not in event_filter:
            continue
        candidates, query_logs = run_event_queries(
            client=client,
            event_spec=spec,
            limit_per_query=limit_per_query,
            include_explicit=include_explicit,
        )
        results_by_event[event_key] = {
            "event_id": spec.get("event_id"),
            "slot_id": event_key,
            "display_name": spec.get("display_name", event_key),
            "category": spec.get("category", "SFX"),
            "query_logs": query_logs,
            "candidate_count": len(candidates),
            "candidates": candidates,
        }
        for c in candidates:
            global_unique_ids.setdefault(c["id"], []).append(event_key)

    payload = {
        "project_name": config.get("project_name", "UnknownProject"),
        "searched_at": utc_now_iso(),
        "note": (
            "Metadata-only semantic search snapshot (0 credits). Subject to Epidemic Sound "
            "60-minute catalog caching limit; refresh from API before reusing after 60 minutes."
        ),
        "unique_sound_ids_total": len(global_unique_ids),
        "rate_limit": client.last_rate_limit.to_dict(),
        "events": results_by_event,
    }
    output_path.parent.mkdir(parents=True, exist_ok=True)
    with output_path.open("w", encoding="utf-8") as handle:
        json.dump(payload, handle, indent=2, ensure_ascii=False)
    return payload

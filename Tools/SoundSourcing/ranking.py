"""Explainable metadata and semantic-rank candidate scoring.

Explicitly distinguishes metadata-based ranking from technical audio analysis
and human audible review.
"""

from __future__ import annotations

import json
import re
from pathlib import Path
from typing import Any, Dict, List, Optional

from credit_tracker import utc_now_iso


WORD_RE = re.compile(r"[a-z0-9]+")


def _tokenize(text: str) -> List[str]:
    return WORD_RE.findall(text.lower())


def score_candidate(
    candidate: Dict[str, Any],
    event_spec: Dict[str, Any],
    global_negatives: List[str],
) -> Dict[str, Any]:
    """Compute a transparent, deterministic suitability score from API metadata."""
    title = str(candidate.get("title", ""))
    title_lower = title.lower()
    tokens = set(_tokenize(title))
    length = float(candidate.get("length", 0))

    # 1. Semantic API relevance rank (0..45 pts)
    best_rank = int(candidate.get("best_api_rank", 50))
    rank_score = max(0.0, 45.0 - (best_rank - 1) * 1.6)

    # 2. Multi-query consensus bonus (0..18 pts)
    matched_queries = candidate.get("matched_queries") or []
    consensus_score = min(18.0, max(0, len(matched_queries) - 1) * 9.0)

    # 3. Duration fit (-35..+22 pts)
    dur_min = float(event_spec.get("target_duration_min", 0))
    dur_max = float(event_spec.get("target_duration_max", 3))
    is_loop = bool(event_spec.get("is_loop", False))

    if dur_min <= length <= dur_max:
        duration_score = 22.0
    elif length < dur_min:
        gap = dur_min - length
        duration_score = max(-30.0, 10.0 - gap * (12.0 if is_loop else 8.0))
    else:
        excess = length - dur_max
        # Frequent short actions strongly penalize overly long recordings.
        penalty_rate = 1.5 if is_loop else 4.5
        duration_score = max(-35.0, 14.0 - excess * penalty_rate)

    # 4. Positive keyword alignment (0..24 pts)
    pos_hits: List[str] = []
    for kw in event_spec.get("positive_keywords") or []:
        kw_l = kw.lower().strip()
        if not kw_l:
            continue
        if (" " in kw_l and kw_l in title_lower) or (kw_l in tokens):
            pos_hits.append(kw)
    positive_score = min(24.0, len(pos_hits) * 4.5)

    # 5. Negative keyword / aesthetic mismatch penalties
    neg_hits: List[str] = []
    all_negatives = list(global_negatives) + list(event_spec.get("negative_keywords") or [])
    for kw in all_negatives:
        kw_l = kw.lower().strip()
        if not kw_l:
            continue
        if (" " in kw_l and kw_l in title_lower) or (kw_l in tokens):
            neg_hits.append(kw)
    negative_penalty = min(50.0, len(neg_hits) * 14.0)

    # 6. Bonus for loop cue words when slot is a loop
    loop_bonus = 0.0
    if is_loop and any(w in title_lower for w in ("loop", "continuous", "steady", "ambience", "hum", "drone", "constant", "sustained")):
        loop_bonus = 8.0

    total_score = round(rank_score + consensus_score + duration_score + positive_score + loop_bonus - negative_penalty, 2)

    enriched = dict(candidate)
    enriched["score"] = total_score
    enriched["score_breakdown"] = {
        "api_rank": round(rank_score, 2),
        "multi_query_consensus": round(consensus_score, 2),
        "duration_fit": round(duration_score, 2),
        "positive_keywords": round(positive_score, 2),
        "loop_bonus": round(loop_bonus, 2),
        "negative_penalty": round(-negative_penalty, 2),
        "matched_positive": pos_hits,
        "matched_negative": neg_hits,
    }
    enriched["assessment_basis"] = "metadata_and_semantic_rank"
    return enriched


def rank_project_candidates(
    search_results: Dict[str, Any],
    config: Dict[str, Any],
    output_path: Path,
    top_n_per_event: int = 12,
) -> Dict[str, Any]:
    """Rank all searched candidates per event slot and write shortlist report."""
    global_negatives = list(config.get("global_negative_keywords") or [])
    specs_by_key = {
        (s.get("slot_id") or s.get("event_id")): s
        for s in (config.get("events") or [])
    }

    ranked_events: Dict[str, Any] = {}
    for slot_key, event_data in (search_results.get("events") or {}).items():
        spec = specs_by_key.get(slot_key, {})
        scored = [
            score_candidate(c, spec, global_negatives)
            for c in (event_data.get("candidates") or [])
        ]
        scored.sort(key=lambda item: (-item["score"], item["best_api_rank"], item["length"]))

        # Optional hard duration filter summary
        hard_max = spec.get("hard_duration_max")
        if hard_max is not None:
            preferred = [c for c in scored if float(c.get("length", 0)) <= float(hard_max)]
            if len(preferred) >= 3:
                scored = preferred

        ranked_events[slot_key] = {
            "event_id": event_data.get("event_id"),
            "slot_id": slot_key,
            "display_name": event_data.get("display_name", slot_key),
            "category": event_data.get("category", "SFX"),
            "desired_variations": spec.get("desired_variations", 1),
            "is_loop": bool(spec.get("is_loop", False)),
            "target_duration": [
                spec.get("target_duration_min", 0),
                spec.get("target_duration_max", 3),
            ],
            "total_candidates_evaluated": len(event_data.get("candidates") or []),
            "top_candidates": scored[:top_n_per_event],
        }

    report = {
        "project_name": config.get("project_name", "UnknownProject"),
        "ranked_at": utc_now_iso(),
        "assessment_basis": "metadata_and_semantic_rank",
        "disclaimer": (
            "Scores are derived solely from Epidemic Sound semantic search rank, "
            "multi-query consensus, UCS title metadata, and duration. No audio files "
            "were downloaded, analyzed, or audibly listened to at this stage."
        ),
        "events": ranked_events,
    }
    output_path.parent.mkdir(parents=True, exist_ok=True)
    with output_path.open("w", encoding="utf-8") as handle:
        json.dump(report, handle, indent=2, ensure_ascii=False)
    return report

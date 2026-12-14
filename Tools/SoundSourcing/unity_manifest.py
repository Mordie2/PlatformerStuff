"""Generate Unity implementation manifests for safe Editor ScriptableObject authoring.

Produces a structured JSON manifest matching TreeClimb's ClimbAudioProfile schema
so a Unity Editor utility can create/populate AgentSoundDesign.asset safely via
AssetDatabase without hand-editing YAML GUIDs.
"""

from __future__ import annotations

import json
from pathlib import Path
from typing import Any, Dict, List

from credit_tracker import utc_now_iso


VALID_EVENT_IDS = {
    "Land",
    "Spring",
    "RocketStart",
    "RocketEnd",
    "FreezeStart",
    "FreezeEnd",
    "BranchBreak",
    "EnemyStomp",
    "EnemyAnticipation",
    "ProjectileFired",
    "PlayerKnockback",
    "PlayerDeath",
    "DeathImpact",
    "DeathCauseRevealed",
    "DeathResultsPresented",
    "PatternEntered",
    "PatternCompleted",
}

VALID_LOOP_IDS = {"RocketLoop", "FreezeLoop"}

VALID_CATEGORIES = {
    "Master",
    "SFX",
    "Player",
    "Platforms",
    "Enemies",
    "Powerups",
    "DeathAndCinematics",
    "UI",
    "Ambience",
    "Music",
}


def validate_unity_manifest(manifest: Dict[str, Any]) -> List[str]:
    """Validate event IDs, loop IDs, mixer categories, and value ranges."""
    errors: List[str] = []
    if not manifest.get("profile_name"):
        errors.append("Missing profile_name")

    for mix in manifest.get("category_mixes") or []:
        cat = mix.get("category")
        if cat not in VALID_CATEGORIES:
            errors.append(f"Invalid mixer category: {cat}")
        gain = float(mix.get("gain_db", 0.0))
        if not (-60.0 <= gain <= 6.0):
            errors.append(f"Mixer gain out of [-60, 6] dB for {cat}: {gain}")

    for event in manifest.get("events") or []:
        eid = event.get("event_id")
        if eid not in VALID_EVENT_IDS:
            errors.append(f"Invalid event_id: {eid}")
        cat = event.get("category")
        if cat not in VALID_CATEGORIES:
            errors.append(f"Invalid category for {eid}: {cat}")
        gain = float(event.get("gain_db", 0.0))
        if not (-60.0 <= gain <= 12.0):
            errors.append(f"Event gain out of [-60, 12] dB for {eid}: {gain}")

    for loop in manifest.get("loops") or []:
        lid = loop.get("loop_id")
        if lid not in VALID_LOOP_IDS:
            errors.append(f"Invalid loop_id: {lid}")
        cat = loop.get("category")
        if cat not in VALID_CATEGORIES:
            errors.append(f"Invalid category for loop {lid}: {cat}")

    return errors


def write_unity_manifest(manifest: Dict[str, Any], output_path: Path) -> Path:
    """Validate and serialize Unity implementation manifest JSON."""
    errors = validate_unity_manifest(manifest)
    if errors:
        raise ValueError("Invalid Unity audio manifest:\n- " + "\n- ".join(errors))

    payload = dict(manifest)
    payload["generated_at"] = utc_now_iso()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    with output_path.open("w", encoding="utf-8") as handle:
        json.dump(payload, handle, indent=2, ensure_ascii=False)
    return output_path

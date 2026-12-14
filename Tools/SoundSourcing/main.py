"""CLI entry point for the reusable Epidemic Sound SFX sourcing toolkit."""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path
from typing import Any, Dict, List

from credit_tracker import BudgetLimits, CreditTracker
from download import execute_downloads, execute_previews, plan_downloads
from epidemic_client import EpidemicSoundClient
from provenance import ProvenanceStore
from ranking import rank_project_candidates
from search import fetch_all_categories, run_project_search


TOOLKIT_ROOT = Path(__file__).resolve().parent


def load_config(config_path: Path) -> Dict[str, Any]:
    with config_path.open("r", encoding="utf-8") as handle:
        return json.load(handle)


def resolve_path(base_dir: Path, raw_path: str) -> Path:
    p = Path(raw_path)
    return p if p.is_absolute() else (base_dir / p)


def build_runtime(config: Dict[str, Any], config_dir: Path, execute_paid: bool):
    paths_cfg = config.get("paths") or {}
    state_dir = resolve_path(config_dir, paths_cfg.get("state_dir", "local_state"))
    ledger_path = state_dir / "credit_ledger.json"
    cache_dir = state_dir / "http_cache"
    limits = BudgetLimits.from_dict(config.get("budget") or {})
    tracker = CreditTracker(
        ledger_path=ledger_path,
        limits=limits,
        dry_run=not execute_paid,
        execute_paid=execute_paid,
    )
    client = EpidemicSoundClient(
        tracker=tracker,
        api_config=config.get("api") or {},
        cache_dir=cache_dir,
    )
    provenance_path = resolve_path(
        config_dir,
        paths_cfg.get("provenance_path", "local_state/provenance_manifest.json"),
    )
    provenance = ProvenanceStore(provenance_path)
    return state_dir, tracker, client, provenance


def cmd_verify(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    _, tracker, client, _ = build_runtime(config, cfg_path.parent, execute_paid=False)

    cat_resp = client.list_categories(category_type="featured", limit=5, use_cache=False)
    search_resp = client.search_sound_effects(
        term="short soft wooden tap on tree branch",
        limit=5,
        sort="best-match",
        order="desc",
        use_cache=False,
    )
    output = {
        "status": "ok",
        "key_source": client.key_source,
        "credits_consumed_by_verify": 0,
        "featured_categories_sample": len(cat_resp.get("categories") or []),
        "semantic_search_sample": [
            {"id": s.get("id"), "length": s.get("length"), "title": s.get("title")}
            for s in (search_resp.get("soundEffects") or [])[:5]
        ],
        "rate_limit": client.last_rate_limit.to_dict(),
        "budget_summary": tracker.summary(),
    }
    print(json.dumps(output, indent=2, ensure_ascii=False))
    return 0


def cmd_categories(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    state_dir, _, client, _ = build_runtime(config, cfg_path.parent, execute_paid=False)
    cats = fetch_all_categories(client, category_type=args.type)
    if args.out:
        out_path = Path(args.out)
    else:
        out_path = state_dir / f"categories_{args.type}.json"
    out_path.parent.mkdir(parents=True, exist_ok=True)
    with out_path.open("w", encoding="utf-8") as handle:
        json.dump(cats, handle, indent=2, ensure_ascii=False)
    print(f"Fetched {len(cats)} categories ({args.type}) -> {out_path}")
    return 0


def cmd_search(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    state_dir, tracker, client, _ = build_runtime(config, cfg_path.parent, execute_paid=False)

    if args.term:
        resp = client.search_sound_effects(
            term=args.term,
            limit=args.limit,
            sort="best-match",
            order="desc",
            include_explicit=bool((config.get("api") or {}).get("include_explicit", False)),
        )
        print(json.dumps(resp, indent=2, ensure_ascii=False))
        return 0

    out_path = Path(args.out) if args.out else (state_dir / "search_results.json")
    event_filter = args.events.split(",") if args.events else None
    payload = run_project_search(
        client=client,
        config=config,
        output_path=out_path,
        event_filter=event_filter,
        limit_per_query=args.limit,
    )
    print(
        json.dumps(
            {
                "output_path": str(out_path),
                "events_searched": len(payload["events"]),
                "unique_sound_ids_total": payload["unique_sound_ids_total"],
                "rate_limit": payload["rate_limit"],
                "budget_summary": tracker.summary(),
            },
            indent=2,
        )
    )
    return 0


def cmd_rank(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    state_dir = resolve_path(cfg_path.parent, (config.get("paths") or {}).get("state_dir", "local_state"))
    search_path = Path(args.input) if args.input else (state_dir / "search_results.json")
    out_path = Path(args.out) if args.out else (state_dir / "ranked_shortlist.json")
    with search_path.open("r", encoding="utf-8") as handle:
        search_results = json.load(handle)
    report = rank_project_candidates(
        search_results=search_results,
        config=config,
        output_path=out_path,
        top_n_per_event=args.top,
    )
    print(f"Ranked {len(report['events'])} event slots -> {out_path}")
    return 0


def cmd_budget(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    state_dir = resolve_path(cfg_path.parent, (config.get("paths") or {}).get("state_dir", "local_state"))
    limits = BudgetLimits.from_dict(config.get("budget") or {})
    tracker = CreditTracker(state_dir / "credit_ledger.json", limits=limits, dry_run=True, execute_paid=False)

    if args.selection:
        with Path(args.selection).open("r", encoding="utf-8") as handle:
            sel = json.load(handle)
        entries = sel.get("selections") if isinstance(sel, dict) else sel
        plan = plan_downloads(entries, tracker)
        print(json.dumps(plan, indent=2, ensure_ascii=False))
    else:
        print(json.dumps(tracker.summary(), indent=2, ensure_ascii=False))
    return 0


def cmd_download(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    execute_paid = bool(args.execute_paid) and not bool(args.dry_run)
    state_dir, tracker, client, provenance = build_runtime(config, cfg_path.parent, execute_paid=execute_paid)

    with Path(args.selection).open("r", encoding="utf-8") as handle:
        sel = json.load(handle)
    entries = sel.get("selections") if isinstance(sel, dict) else sel

    if not execute_paid:
        plan = plan_downloads(entries, tracker)
        print("DRY-RUN MODE (0 credits spent). Pass --execute-paid to execute:")
        print(json.dumps(plan["estimate"], indent=2, ensure_ascii=False))
        return 0

    api_cfg = config.get("api") or {}
    raw_dir = resolve_path(
        cfg_path.parent,
        (config.get("paths") or {}).get("raw_downloads_dir", "local_state/raw_downloads"),
    )
    results = execute_downloads(
        selection_entries=entries,
        client=client,
        tracker=tracker,
        provenance=provenance,
        raw_dir=raw_dir,
        quality=str(api_cfg.get("download_quality", "high")),
        audio_format=str(api_cfg.get("download_format", "mp3")),
    )
    print(
        json.dumps(
            {
                "results": results,
                "budget_summary": tracker.summary(),
            },
            indent=2,
            ensure_ascii=False,
        )
    )
    return 0


def cmd_preview(args: argparse.Namespace) -> int:
    cfg_path = Path(args.config).resolve()
    config = load_config(cfg_path)
    execute_paid = bool(args.execute_paid) and not bool(args.dry_run)
    state_dir, tracker, client, _ = build_runtime(config, cfg_path.parent, execute_paid=execute_paid)

    with Path(args.selection).open("r", encoding="utf-8") as handle:
        sel = json.load(handle)
    entries = sel.get("selections") if isinstance(sel, dict) else sel

    if not execute_paid:
        ids = [e["id"] for e in entries]
        est = tracker.estimate_batch_cost(preview_ids=ids, download_ids=[])
        print("DRY-RUN MODE (0 credits spent). Pass --execute-paid to execute:")
        print(json.dumps(est, indent=2, ensure_ascii=False))
        return 0

    preview_dir = state_dir / "previews"
    results = execute_previews(entries, client, tracker, preview_dir)
    print(json.dumps({"results": results, "budget_summary": tracker.summary()}, indent=2, ensure_ascii=False))
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Reusable Epidemic Sound SFX Sourcing Toolkit")
    parser.add_argument(
        "--config",
        default=str(TOOLKIT_ROOT / "config.example.json"),
        help="Path to project JSON configuration.",
    )
    sub = parser.add_subparsers(dest="command", required=True)

    p_verify = sub.add_parser("verify", help="Verify authentication and rate limits (0 credits).")
    p_verify.set_defaults(func=cmd_verify)

    p_cat = sub.add_parser("categories", help="List SFX categories (0 credits).")
    p_cat.add_argument("--type", choices=["all", "featured"], default="all")
    p_cat.add_argument("--out", default=None)
    p_cat.set_defaults(func=cmd_categories)

    p_search = sub.add_parser("search", help="Run semantic SFX search (0 credits).")
    p_search.add_argument("--term", default=None, help="Ad-hoc single semantic query.")
    p_search.add_argument("--events", default=None, help="Comma-separated slot/event IDs from config.")
    p_search.add_argument("--limit", type=int, default=25)
    p_search.add_argument("--out", default=None)
    p_search.set_defaults(func=cmd_search)

    p_rank = sub.add_parser("rank", help="Rank searched candidates by metadata and semantic score (0 credits).")
    p_rank.add_argument("--input", default=None)
    p_rank.add_argument("--out", default=None)
    p_rank.add_argument("--top", type=int, default=12)
    p_rank.set_defaults(func=cmd_rank)

    p_budget = sub.add_parser("budget", help="Show credit ledger and optional dry-run cost estimate (0 credits).")
    p_budget.add_argument("--selection", default=None)
    p_budget.set_defaults(func=cmd_budget)

    p_dl = sub.add_parser("download", help="Download approved SFX (dry-run by default; requires --execute-paid).")
    p_dl.add_argument("--selection", required=True, help="JSON selection file listing approved SFX IDs.")
    p_dl.add_argument("--dry-run", action="store_true", help="Force dry-run mode (0 credits).")
    p_dl.add_argument("--execute-paid", action="store_true", help="Explicit opt-in required to spend credits.")
    p_dl.set_defaults(func=cmd_download)

    p_prev = sub.add_parser("preview", help="Fetch 128kbps SFX previews (100 credits on Free plan; requires --execute-paid).")
    p_prev.add_argument("--selection", required=True)
    p_prev.add_argument("--dry-run", action="store_true")
    p_prev.add_argument("--execute-paid", action="store_true")
    p_prev.set_defaults(func=cmd_preview)

    return parser


def main(argv: List[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    return int(args.func(args))


if __name__ == "__main__":
    sys.exit(main())

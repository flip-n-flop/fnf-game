#!/usr/bin/env python3
"""
CI versioning and changelog generator for FlipNflop.

Rules:
- MAJOR is NEVER incremented automatically (blocked in CI; must be tagged manually e.g. v1.0.0).
- `develop` mode (patch): keeps MAJOR.MINOR from the latest `vX.Y.0` tag and sets PATCH
  to the count of real (non-merge, non-bot) commits since that base tag. Updates only
  ProjectSettings/ProjectSettings.asset.
- `main` mode (minor): increments MINOR from the latest `vX.Y.0` tag, resets PATCH to 0,
  updates ProjectSettings/ProjectSettings.asset, prepends categorized release notes to
  CHANGELOG.md, and writes the release body to a file for GitHub Releases.
"""

from __future__ import annotations

import argparse
import datetime
import os
import re
import subprocess
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

PROJECT_SETTINGS_PATH = Path("ProjectSettings/ProjectSettings.asset")
CHANGELOG_PATH = Path("CHANGELOG.md")
README_PATH = Path("README.md")

TAG_MINOR_RE = re.compile(r"^v(\d+)\.(\d+)\.0$")
COMMIT_HEADER_RE = re.compile(
    r"^(?P<type>[a-zA-ZÀ-ÿ]+)(?:\((?P<scope>[^)]+)\))?(?P<breaking>!)?:\s*(?P<subject>.+)$"
)

# Order and display titles for changelog sections.
SECTION_ORDER: List[Tuple[str, str]] = [
    ("feat", "Features"),
    ("fix", "Fixes & Adjustments"),
    ("art", "Art & UI"),
    ("level", "Level & Gameplay"),
    ("perf", "Performance & Refactor"),
    ("docs", "Documentation"),
]

# Maps commit types (case-insensitive) to a section key above.
TYPE_TO_SECTION: Dict[str, str] = {
    "feat": "feat",
    "feature": "feat",
    "add": "feat",
    "new": "feat",
    "fix": "fix",
    "bugfix": "fix",
    "adjust": "fix",
    "update": "fix",
    "improve": "fix",
    "tweak": "fix",
    "ajuste": "fix",
    "correcao": "fix",
    "correção": "fix",
    "art": "art",
    "arte": "art",
    "ui": "art",
    "ux": "art",
    "visual": "art",
    "level": "level",
    "fase": "level",
    "balance": "level",
    "gameplay": "level",
    "perf": "perf",
    "refactor": "perf",
    "docs": "docs",
    "doc": "docs",
}

# Types intentionally omitted from player/team-facing changelog sections.
IGNORED_TYPES = {"chore", "ci", "style", "test", "build", "revert"}


def run_git(args: List[str]) -> str:
    result = subprocess.run(
        ["git", *args],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=True,
    )
    return result.stdout.strip()


def get_repo_url() -> str:
    env_repo = os.environ.get("GITHUB_REPOSITORY")
    if env_repo:
        return f"https://github.com/{env_repo}"
    try:
        remote = run_git(["remote", "get-url", "origin"])
        remote = re.sub(r"\.git$", "", remote)
        if remote.startswith("git@github.com:"):
            remote = "https://github.com/" + remote[len("git@github.com:") :]
        return remote
    except subprocess.CalledProcessError:
        return ""


def get_latest_minor_tag() -> Tuple[Optional[str], int, int]:
    """Return (tag_name, major, minor) for the highest vX.Y.0 tag."""
    raw = run_git(["tag", "--list", "v*.*.0"])
    best: Optional[Tuple[int, int, str]] = None
    for line in raw.splitlines():
        tag = line.strip()
        m = TAG_MINOR_RE.match(tag)
        if not m:
            continue
        major, minor = int(m.group(1)), int(m.group(2))
        if best is None or (major, minor) > (best[0], best[1]):
            best = (major, minor, tag)
    if best is None:
        return None, 0, 0
    return best[2], best[0], best[1]


def get_real_commits(base_tag: Optional[str]) -> List[Tuple[str, str]]:
    """Return list of (full_hash, subject) for real non-merge, non-bot commits."""
    rev_range = f"{base_tag}..HEAD" if base_tag else "HEAD"
    raw = run_git(
        [
            "log",
            rev_range,
            "--no-merges",
            "--format=%H%x1f%an%x1f%s",
        ]
    )
    commits: List[Tuple[str, str]] = []
    for line in raw.splitlines():
        if not line.strip():
            continue
        parts = line.split("\x1f", 2)
        if len(parts) != 3:
            continue
        commit_hash, author, subject = parts
        if "[skip ci]" in subject.lower():
            continue
        if author.strip().lower() == "github-actions[bot]":
            continue
        commits.append((commit_hash, subject.strip()))
    return commits


def read_unity_version() -> str:
    content = PROJECT_SETTINGS_PATH.read_text(encoding="utf-8")
    m = re.search(r"^\s*bundleVersion:\s*(.+?)\s*$", content, re.MULTILINE)
    if not m:
        raise RuntimeError(f"'bundleVersion' not found in {PROJECT_SETTINGS_PATH}")
    return m.group(1).strip()


def update_unity_version(version: str, dry_run: bool) -> bool:
    """Update bundleVersion in ProjectSettings.asset. Returns True if changed."""
    content = PROJECT_SETTINGS_PATH.read_text(encoding="utf-8")
    new_content, count = re.subn(
        r"^(\s*bundleVersion:\s*).*$",
        lambda m: f"{m.group(1)}{version}",
        content,
        count=1,
        flags=re.MULTILINE,
    )
    if count == 0:
        raise RuntimeError(f"'bundleVersion' not found in {PROJECT_SETTINGS_PATH}")
    if new_content == content:
        return False
    if not dry_run:
        PROJECT_SETTINGS_PATH.write_text(new_content, encoding="utf-8", newline="")
    return True


def update_readme_version(version: str, dry_run: bool) -> bool:
    """Update the Dev version badge in README.md if present. Returns True if changed."""
    if not README_PATH.exists():
        return False
    content = README_PATH.read_text(encoding="utf-8")
    new_content, count = re.subn(
        r"(https://img\.shields\.io/badge/Dev-)[^-]+(-[a-zA-Z0-9]+)",
        lambda m: f"{m.group(1)}{version}{m.group(2)}",
        content,
        count=1,
    )
    if count == 0 or new_content == content:
        return False
    if not dry_run:
        README_PATH.write_text(new_content, encoding="utf-8", newline="")
    return True


def build_release_notes(
    version: str,
    base_tag: Optional[str],
    commits: List[Tuple[str, str]],
    repo_url: str,
) -> Tuple[str, str]:
    """
    Build markdown release notes.
    Returns (changelog_entry, release_body).
    """
    grouped: Dict[str, List[str]] = {key: [] for key, _ in SECTION_ORDER}
    other: List[str] = []

    for full_hash, subject in commits:
        short_hash = full_hash[:7]
        commit_ref = (
            f"([{short_hash}]({repo_url}/commit/{full_hash}))"
            if repo_url
            else f"(`{short_hash}`)"
        )

        m = COMMIT_HEADER_RE.match(subject)
        if m:
            ctype = m.group("type").lower()
            scope = m.group("scope")
            desc = m.group("subject").strip()
            if ctype in IGNORED_TYPES:
                continue
            prefix = f"**{scope}:** " if scope else ""
            bullet = f"* {prefix}{desc} {commit_ref}"
            section_key = TYPE_TO_SECTION.get(ctype)
            if section_key:
                grouped[section_key].append(bullet)
            else:
                other.append(bullet)
        else:
            other.append(f"* {subject} {commit_ref}")

    body_lines: List[str] = []
    for key, title in SECTION_ORDER:
        items = grouped[key]
        if items:
            body_lines.append(f"### {title}")
            body_lines.append("")
            body_lines.extend(items)
            body_lines.append("")

    if other:
        body_lines.append("### General Updates")
        body_lines.append("")
        body_lines.extend(other)
        body_lines.append("")

    if not body_lines:
        body_lines = ["* Maintenance and internal updates.", ""]

    release_body = "\n".join(body_lines).strip() + "\n"

    today = datetime.date.today().isoformat()
    new_tag = f"v{version}"
    if repo_url and base_tag:
        header = f"## [{version}]({repo_url}/compare/{base_tag}...{new_tag}) ({today})"
    else:
        header = f"## [{version}] ({today})"

    changelog_entry = f"{header}\n\n{release_body}\n"
    return changelog_entry, release_body


def prepend_changelog(entry: str, dry_run: bool) -> None:
    existing = CHANGELOG_PATH.read_text(encoding="utf-8") if CHANGELOG_PATH.exists() else ""
    new_content = entry + "\n" + existing.lstrip("\r\n")
    if not dry_run:
        CHANGELOG_PATH.write_text(new_content, encoding="utf-8", newline="\n")


def write_github_outputs(outputs: Dict[str, str]) -> None:
    gh_output = os.environ.get("GITHUB_OUTPUT")
    if not gh_output:
        return
    with open(gh_output, "a", encoding="utf-8") as f:
        for k, v in outputs.items():
            f.write(f"{k}={v}\n")


def main() -> int:
    parser = argparse.ArgumentParser(description="FlipNflop CI version & changelog tool.")
    parser.add_argument(
        "--mode",
        choices=["patch", "minor"],
        required=True,
        help="'patch' for develop (counts commits since last vX.Y.0); 'minor' for main (bumps MINOR).",
    )
    parser.add_argument(
        "--release-notes-file",
        default="",
        help="Optional path to write release body markdown (used in minor mode).",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Compute version and preview changes without modifying files.",
    )
    args = parser.parse_args()

    base_tag, major, minor = get_latest_minor_tag()
    commits = get_real_commits(base_tag)
    current_unity_version = read_unity_version()

    if args.mode == "patch":
        patch = len(commits)
        new_version = f"{major}.{minor}.{patch}"
        unity_changed = update_unity_version(new_version, dry_run=args.dry_run)
        readme_changed = update_readme_version(new_version, dry_run=args.dry_run)
        changed = unity_changed or readme_changed
        print(
            f"[patch] base={base_tag or 'none'} commits={patch} "
            f"unity={current_unity_version} -> {new_version} changed={changed}"
        )
        write_github_outputs(
            {
                "version": new_version,
                "tag": f"v{new_version}",
                "changed": "true" if changed else "false",
            }
        )
        return 0

    # Minor mode (main)
    if not commits:
        print(f"[minor] No new commits since {base_tag}. Skipping release.")
        write_github_outputs({"changed": "false", "version": "", "tag": ""})
        return 0

    new_version = f"{major}.{minor + 1}.0"
    new_tag = f"v{new_version}"
    repo_url = get_repo_url()
    changelog_entry, release_body = build_release_notes(
        new_version, base_tag, commits, repo_url
    )

    update_unity_version(new_version, dry_run=args.dry_run)
    update_readme_version(new_version, dry_run=args.dry_run)
    prepend_changelog(changelog_entry, dry_run=args.dry_run)

    if args.release_notes_file and not args.dry_run:
        Path(args.release_notes_file).write_text(release_body, encoding="utf-8", newline="\n")

    print(
        f"[minor] base={base_tag or 'none'} commits={len(commits)} "
        f"unity={current_unity_version} -> {new_version} tag={new_tag}"
    )
    if args.dry_run:
        print("\n--- CHANGELOG PREVIEW ---\n")
        print(changelog_entry)

    write_github_outputs(
        {
            "version": new_version,
            "tag": new_tag,
            "changed": "true",
        }
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())

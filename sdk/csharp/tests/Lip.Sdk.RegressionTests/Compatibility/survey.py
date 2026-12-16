#!/usr/bin/env python3
"""Compatibility corpus survey: tooth.json packages resolved through git.

Enumerates every (package, variant, version) that is published with a ``tooth.json`` and checks
whether lip resolves it through git (tag ``v<semver>`` on ``https://<path>.git`` + root
``tooth.json`` at that tag) together with its direct dependencies.

Sources surveyed:
  * the levimc.org v5 catalogue: the mods of https://levimc.org/api/v5/mods/index.json and the
    ``versions[]`` of each one's file ``https://levimc.org/api/v5/mods/<id>/index.json``;
  * LiteLDev org repositories (non-fork) with a root ``tooth.json`` or ``lip.toml`` on the
    default branch, with all of their ``v<semver>`` tags (and their catalogue file, when they
    have one, as LeviLamina has without being listed).

Versions that are published with a ``lip.toml`` (``format: 4`` in the catalogue, or a ``lip.toml``
and no ``tooth.json`` at the tag) are counted, but are not entries of this corpus. Each entry is
one variant that the ``tooth.json`` at the tag declares (the catalogue's variant names are folded
for the client and are kept as ``detail.catalogue_variants``).

Writes ``corpus.json`` and ``README.md`` next to this script.

Requirements: Python 3.10+ (stdlib only), ``git`` and an authenticated ``gh``
CLI on PATH. HTTP responses are cached under ``--cache`` (default: a
``lip-compat-survey`` directory in the system temp dir) so re-runs are cheap
and deterministic; pass ``--refresh`` to ignore the cache. The catalogue files are always read
anew.

``--prune`` surveys nothing new. It reads the ``corpus.json`` that is there, lists the tags of
every repository in it again, removes the entries whose tag ``v<version>``, or whose root
``tooth.json`` at that tag, is gone upstream (the repository was deleted, made private or replaced
by another one, or its tags were deleted, or made again without a ``tooth.json``), and writes
``corpus.json`` and ``README.md`` again. What the survey recorded about the entries that are left
stays as it was. Use it when upstream deleted something and a full survey, which would also drop
what the sources no longer list, is not wanted. It needs ``git`` only, and always asks upstream
anew, whatever the cache holds. It refuses a ``corpus.json`` made by the earlier survey against the
lipr/goproxy baseline (one whose entries have ``baseline_installable``), which it cannot recount.

Usage:
  python survey.py [--cache DIR] [--refresh] [--jobs N] [--prune]
"""

from __future__ import annotations

import argparse
import base64
import concurrent.futures as cf
import datetime as dt
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass, field
from pathlib import Path

CATALOGUE_INDEX = "https://levimc.org/api/v5/mods/index.json"
CATALOGUE_FILE = "https://levimc.org/api/v5/mods/{id}/index.json"
RAW = "https://raw.githubusercontent.com"
API = "https://api.github.com"
ORG = "LiteLDev"
USER_AGENT = "lip-compat-survey/2.0"

SEMVER_RE = re.compile(
    r"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)"
    r"(?:-((?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?"
    r"(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$")
GLOB_CHARS = set("*?[{")


# --------------------------------------------------------------------------- utils

def semver_key(v: str):
    """Sort key implementing SemVer 2.0 precedence (build metadata ignored)."""
    m = SEMVER_RE.match(v)
    if not m:
        return (1, (0, 0, 0), (), v)
    major, minor, patch, pre, _ = m.groups()
    if pre is None:
        pre_key: tuple = ((2,),)  # release sorts after any pre-release
    else:
        pre_key = tuple((0, int(p), "") if p.isdigit() else (1, 0, p) for p in pre.split("."))
    return (0, (int(major), int(minor), int(patch)), pre_key, v)



def pkg_key(path: str, variant: str) -> str:
    return f"{path}#{variant}" if variant else path


# --------------------------------------------------------------------------- HTTP with on-disk cache

@dataclass
class Resp:
    status: int | None  # None = network error
    body: bytes | None
    final_url: str
    error: str = ""


class Http:
    def __init__(self, cache: Path, refresh: bool, gh_token: str):
        self.cache = cache / "http"
        self.cache.mkdir(parents=True, exist_ok=True)
        self.refresh = refresh
        self.gh_token = gh_token
        self._memo: dict[str, Resp] = {}
        self._locks: dict[str, threading.Lock] = {}
        self._guard = threading.Lock()

    def _path(self, method: str, url: str) -> Path:
        h = hashlib.sha256(f"{method} {url}".encode()).hexdigest()
        return self.cache / h[:2] / f"{h}.json"

    def request(self, url: str, method: str = "GET", allow_cache: bool = True) -> Resp:
        key = f"{method} {url}"
        with self._guard:
            lock = self._locks.setdefault(key, threading.Lock())
        with lock:  # de-duplicates concurrent requests for the same URL
            if key not in self._memo:
                self._memo[key] = self._request(url, method, allow_cache)
            return self._memo[key]

    def _request(self, url: str, method: str, allow_cache: bool) -> Resp:
        p = self._path(method, url)
        if allow_cache and not self.refresh and p.exists():
            d = json.loads(p.read_text(encoding="utf-8"))
            return Resp(d["status"], base64.b64decode(d["body"]) if d["body"] is not None else None,
                        d["final_url"], d.get("error", ""))
        resp = self._fetch(url, method)
        # Only cache definitive answers: success, or "does not exist" (403 may be a rate limit, so never cached).
        if allow_cache and resp.status is not None and (resp.status < 400 or resp.status in (400, 404, 410)):
            p.parent.mkdir(parents=True, exist_ok=True)
            tmp = p.with_suffix(f".{threading.get_ident()}.tmp")
            tmp.write_text(json.dumps({
                "url": url, "status": resp.status, "final_url": resp.final_url, "error": resp.error,
                "body": base64.b64encode(resp.body).decode() if resp.body is not None else None,
            }), encoding="utf-8")
            os.replace(tmp, p)
        return resp

    def _fetch(self, url: str, method: str) -> Resp:
        headers = {"User-Agent": USER_AGENT}
        if url.startswith(API):
            headers["Accept"] = "application/vnd.github+json"
            if self.gh_token:
                headers["Authorization"] = f"Bearer {self.gh_token}"
        last = Resp(None, None, url, "unknown")
        attempts = 5
        for attempt in range(attempts):
            final = attempt == attempts - 1
            req = urllib.request.Request(url, method=method, headers=headers)
            try:
                with urllib.request.urlopen(req, timeout=60) as r:
                    body = r.read() if method == "GET" else None
                    return Resp(r.status, body, r.geturl())
            except urllib.error.HTTPError as e:
                body = None
                try:
                    body = e.read() if method == "GET" else None
                except Exception:
                    pass
                last = Resp(e.code, body, e.geturl() or url, str(e))
                if final:
                    break
                if e.code == 403 and url.startswith(API):  # primary or secondary rate limit
                    if e.headers.get("X-RateLimit-Remaining") == "0":
                        reset = int(e.headers.get("X-RateLimit-Reset", time.time() + 60))
                        time.sleep(max(1, min(900, reset - time.time() + 1)))
                    else:
                        time.sleep(int(e.headers.get("Retry-After", 2 ** (attempt + 2))))
                    continue
                if e.code in (429, 500, 502, 503, 504):
                    time.sleep(2 ** attempt)
                    continue
                return last
            except Exception as e:  # URLError, timeouts, resets
                last = Resp(None, None, url, f"{type(e).__name__}: {e}")
                if not final:
                    time.sleep(2 ** attempt)
        return last


# --------------------------------------------------------------------------- git

@dataclass
class Tag:
    name: str
    sha: str           # object the ref points to (tag object for annotated tags)
    commit: str        # peeled commit
    annotated: bool


def ls_remote_tags(cache: Path, refresh: bool, url: str) -> tuple[bool, str, dict[str, Tag]]:
    """Returns (ok, error, tags). Cached on disk."""
    p = cache / "git" / (hashlib.sha256(url.encode()).hexdigest() + ".json")
    if p.exists() and not refresh:
        d = json.loads(p.read_text(encoding="utf-8"))
        return d["ok"], d["error"], {k: Tag(**v) for k, v in d["tags"].items()}
    env = dict(os.environ, GIT_TERMINAL_PROMPT="0", GCM_INTERACTIVE="never", GIT_ASKPASS="", SSH_ASKPASS="")
    ok, err, out = False, "", ""
    for attempt in range(3):
        try:
            r = subprocess.run(
                ["git", "-c", "credential.helper=", "-c", "core.askPass=", "ls-remote", "--tags", url],
                capture_output=True, text=True, env=env, timeout=120, stdin=subprocess.DEVNULL)
            ok, out, err = r.returncode == 0, r.stdout, r.stderr.strip()
        except subprocess.TimeoutExpired:
            ok, out, err = False, "", "timeout"
        transient = ("Could not resolve host" in err or "timed out" in err or "timeout" in err
                     or "SSL" in err or "early EOF" in err or "Connection" in err)
        if ok or not transient or attempt == 2:
            break
        time.sleep(2 ** attempt)
    raw: dict[str, str] = {}
    for line in out.splitlines():
        if "\t" not in line:
            continue
        sha, ref = line.split("\t", 1)
        if ref.startswith("refs/tags/"):
            raw[ref[len("refs/tags/"):]] = sha
    tags: dict[str, Tag] = {}
    for name, sha in raw.items():
        if name.endswith("^{}"):
            continue
        peeled = raw.get(name + "^{}")
        tags[name] = Tag(name, sha, peeled or sha, peeled is not None)
    # Cache everything except a bare timeout: after three attempts a dead host (DNS/TLS failure) is treated as
    # definitive so cached re-runs are fast and deterministic. Use --refresh to re-probe.
    if err != "timeout":
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(json.dumps({"ok": ok, "error": err, "tags": {k: v.__dict__ for k, v in tags.items()}}),
                     encoding="utf-8")
    return ok, err, tags


# --------------------------------------------------------------------------- manifest analysis

@dataclass
class ManifestInfo:
    present: bool = False
    status: int | None = None
    valid_json: bool = False
    bom: bool = False
    format_version: object = None
    tooth: str | None = None
    version: str | None = None
    labels: list[str] = field(default_factory=list)
    self_glob_srcs: list[str] = field(default_factory=list)
    errors: list[str] = field(default_factory=list)  # v3 content lip's deserializer would reject
    deps: dict[str, set[str]] = field(default_factory=dict)  # variant label -> dependency package paths
    parsed: object = None

    def deps_for(self, variant: str) -> set[str]:
        return self.deps.get(variant, set()) if self.declares(variant) else set()

    def declares(self, variant: str) -> bool:
        if not self.valid_json or self.errors:
            return False
        if self.format_version in (1, 2):
            return variant == ""  # migration emits label "" only
        return variant in self.labels


def _dict(x: object) -> dict:
    return x if isinstance(x, dict) else {}


def _list(x: object) -> list:
    return x if isinstance(x, list) else []


def analyse_manifest(status: int | None, body: bytes | None) -> ManifestInfo:
    mi = ManifestInfo(status=status)
    if status != 200 or body is None:
        return mi
    mi.present = True
    mi.bom = body.startswith(b"\xef\xbb\xbf")
    try:
        d = json.loads(body.decode("utf-8-sig"))
    except Exception:
        return mi
    if not isinstance(d, dict):
        return mi
    mi.valid_json = True
    mi.parsed = d
    fv = d.get("format_version")
    # bool is an int subclass in Python; lip's GetInt32() rejects true/false and non-integral numbers.
    mi.format_version = fv if isinstance(fv, int) and not isinstance(fv, bool) else None
    if mi.format_version not in (1, 2, 3):
        mi.errors.append(f"unsupported format_version {fv!r}")
    mi.tooth = d.get("tooth") if isinstance(d.get("tooth"), str) else None
    mi.version = d.get("version") if isinstance(d.get("version"), str) else None
    globs: list[str] = []

    def glob_src(pl: object, key: str) -> None:
        src = pl.get(key) if isinstance(pl, dict) else None
        if isinstance(src, str) and any(c in GLOB_CHARS for c in src):
            globs.append(src)

    if mi.format_version == 3:
        model = {k: v for k, v in d.items() if isinstance(v, (str, int, float))}
        if d.get("format_uuid") != "289f771f-2c9a-4d73-9f3f-8492495a924d":
            mi.errors.append("missing/unknown format_uuid")
        if not mi.tooth:
            mi.errors.append("missing tooth")
        if not mi.version:
            mi.errors.append("missing version")
        for v in _list(d.get("variants")):
            if not isinstance(v, dict):
                mi.errors.append("variant is not an object")
                continue
            label = v.get("label", "")
            if not isinstance(label, str) or not LABEL_RE.match(label):
                mi.errors.append(f"invalid variant label {label!r}")
                continue
            mi.labels.append(label)
            deps = v.get("dependencies")
            if deps is not None and not isinstance(deps, dict):
                mi.errors.append("dependencies is not an object")
            for dep, rng in _dict(deps).items():
                dep_path, _, dep_variant = dep.partition("#")
                mi.deps.setdefault(label, set()).add(dep_path)
                if not LABEL_RE.match(dep_variant) or "/" not in dep_path or "." not in dep_path.split("/")[0]:
                    mi.errors.append(f"invalid dependency id {dep!r}")
                rendered = TEMPLATE_RE.sub(lambda m: str(model.get(m.group(1), m.group(0))), str(rng))
                if not isinstance(rng, str) or not SEMVER3_RANGE_RE.match(rendered):
                    mi.errors.append(f"invalid range {dep}: {rng!r}")
            for a in _list(v.get("assets")):
                if isinstance(a, dict) and a.get("type") == "self":
                    for pl in _list(a.get("placements")):
                        glob_src(pl, "src")
    elif mi.format_version == 2:
        places = list(_list(_dict(d.get("files")).get("place")))
        dep_maps = [_dict(d.get("dependencies"))]
        for p in _list(d.get("platforms")):
            if isinstance(p, dict):
                places += _list(_dict(p.get("files")).get("place"))
                dep_maps.append(_dict(p.get("dependencies")))
        mi.deps[""] = {k.partition("#")[0] for dm in dep_maps for k in dm}
        for pl in places:
            glob_src(pl, "src")
    elif mi.format_version == 1:
        mi.deps[""] = {k.partition("#")[0] for k in _dict(d.get("dependencies"))}
        for pl in _list(d.get("placement")):
            glob_src(pl, "source")
    mi.labels = sorted(set(mi.labels))
    mi.errors = sorted(set(mi.errors))
    mi.self_glob_srcs = sorted(set(globs))
    return mi


_NUM = r"(?:0|[1-9]\d*)"
_PRE = r"(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?"
# Approximation of Semver 3.0.0 SemVersionRange.Parse (used by lip for v3 `dependencies`), cross-checked
# against the real library on every range string found in the surveyed manifests: full M.m.p versions or
# `*`-wildcard partials, optional =,<,<=,>,>=,^,~ operator (whitespace allowed after it), space = AND,
# `||` = OR. Rejected: `1.2.x`, `1.2`, `^1`, `v1.0.0`, `a - b`, build metadata, commas.
_VER = rf"(?:\*|{_NUM}\.\*(?:\.\*)?|{_NUM}\.{_NUM}\.\*|{_NUM}\.{_NUM}\.{_NUM}{_PRE})"
_CMP = rf"(?:(?:<=|>=|<|>|=|\^|~)\s*)?{_VER}"
SEMVER3_RANGE_RE = re.compile(rf"^\s*{_CMP}(?:\s+{_CMP})*(?:\s*\|\|\s*{_CMP}(?:\s+{_CMP})*)*\s*$")
LABEL_RE = re.compile(r"^([a-z0-9_]+(/[a-z0-9_]+)?)?$")

TEMPLATE_RE = re.compile(r"\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}")


# --------------------------------------------------------------------------- survey

@dataclass
class Package:
    path: str
    origin: set[str] = field(default_factory=set)        # "catalogue-index" / "liteldev-org"
    catalogue_file: bool = False  # https://levimc.org/api/v5/mods/<id>/index.json exists
    # Versions the catalogue file reads from a tooth.json -> the catalogue's variant names (folded).
    catalogue_versions: dict[str, list[str]] = field(default_factory=dict)
    # Versions published with a lip.toml: the catalogue's format 4, or a lip.toml (and no tooth.json)
    # at a LiteLDev tag. Not entries of this corpus.
    lip_toml_versions: list[str] = field(default_factory=list)
    repo_status: str = ""        # ok / renamed / case-mismatch / not-found / not-github
    canonical: str | None = None  # owner/repo as GitHub reports it
    archived: bool = False
    git_ok: bool = False
    git_error: str = ""
    tags: dict[str, Tag] = field(default_factory=dict)
    notes: list[str] = field(default_factory=list)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--cache", type=Path, default=Path(tempfile.gettempdir()) / "lip-compat-survey")
    ap.add_argument("--refresh", action="store_true", help="ignore cached responses")
    ap.add_argument("--jobs", type=int, default=16)
    ap.add_argument("--out", type=Path, default=Path(__file__).resolve().parent)
    ap.add_argument("--prune", action="store_true",
                    help="only remove the entries of the existing corpus.json whose tag is gone upstream")
    args = ap.parse_args()
    if args.prune:
        return prune(args)

    token = subprocess.run(["gh", "auth", "token"], capture_output=True, text=True).stdout.strip()
    if not token:
        print("warning: `gh auth token` returned nothing; api.github.com calls are unauthenticated", file=sys.stderr)
    http = Http(args.cache, args.refresh, token)
    pool = cf.ThreadPoolExecutor(max_workers=args.jobs)

    def log(msg: str) -> None:
        print(msg, file=sys.stderr, flush=True)

    # ---- 1. the catalogue's list of mods
    packages = catalogue_packages(http)
    log(f"catalogue: {len(packages)} mods")

    # ---- 2. LiteLDev org repos with a root tooth.json or lip.toml
    org_cache = args.cache / "liteldev-repos.json"
    if org_cache.exists() and not args.refresh:
        repos = json.loads(org_cache.read_text(encoding="utf-8"))
    else:
        out = subprocess.run(
            ["gh", "api", "--paginate", f"orgs/{ORG}/repos?per_page=100",
             "--jq", ".[] | {full_name, default_branch, fork, archived}"],
            capture_output=True, text=True, check=True).stdout
        repos = sorted((json.loads(l) for l in out.splitlines() if l.strip()), key=lambda x: x["full_name"].lower())
        org_cache.parent.mkdir(parents=True, exist_ok=True)
        org_cache.write_text(json.dumps(repos), encoding="utf-8")
    non_fork = [x for x in repos if not x["fork"]]

    def org_manifest(repo: dict) -> tuple[dict, bool, ManifestInfo]:
        base = f"{RAW}/{repo['full_name']}/refs/heads/{urllib.parse.quote(repo['default_branch'])}"
        rr = http.request(f"{base}/tooth.json")
        mi = analyse_manifest(rr.status, rr.body)
        if mi.present:
            return repo, True, mi
        return repo, http.request(f"{base}/lip.toml").status == 200, mi

    org_with_manifest = 0
    index_lower = {k.lower(): k for k in packages}
    for repo, has_manifest, mi in pool.map(org_manifest, non_fork):
        if not has_manifest:
            continue
        org_with_manifest += 1
        path = f"github.com/{repo['full_name']}"
        existing = index_lower.get(path.lower())
        pkg = packages.setdefault(existing or path, Package(existing or path))
        pkg.origin.add("liteldev-org")
        if mi.tooth and mi.tooth != path:
            pkg.notes.append(f"default-branch tooth.json declares tooth={mi.tooth!r}")
    log(f"LiteLDev: {len(repos)} repos, {len(non_fork)} non-fork, {org_with_manifest} with root tooth.json or lip.toml")

    # ---- 3. per-package: catalogue file, GitHub metadata, git tags
    def survey_package(pkg: Package) -> Package:
        read_catalogue_file(http, pkg)
        parts = pkg.path.split("/")
        if parts[0] != "github.com" or len(parts) != 3:
            pkg.repo_status = "not-github"
            pkg.notes.append(f"host {parts[0]!r} is not github.com (typo?)" if parts[0] != "github.com"
                             else "path is not github.com/<owner>/<repo>")
        else:
            rr = http.request(f"{API}/repos/{parts[1]}/{parts[2]}")
            if rr.status == 200 and rr.body:
                meta = json.loads(rr.body)
                pkg.canonical = meta["full_name"]
                pkg.archived = bool(meta.get("archived"))
                want = f"{parts[1]}/{parts[2]}"
                if pkg.canonical == want:
                    pkg.repo_status = "ok"
                elif pkg.canonical.lower() == want.lower():
                    pkg.repo_status = "case-mismatch"
                    pkg.notes.append(f"GitHub canonical name is {pkg.canonical} (case differs)")
                else:
                    pkg.repo_status = "renamed"
                    pkg.notes.append(f"repo redirects to {pkg.canonical} (renamed/transferred)")
                if pkg.archived:
                    pkg.notes.append("repo archived")
            elif rr.status == 404:
                pkg.repo_status = "not-found"
                pkg.notes.append("GitHub repo not found (deleted or private)")
            else:
                pkg.repo_status = f"api-error-{rr.status}"
                pkg.notes.append(f"GitHub API error {rr.status} {rr.error}")
        pkg.git_ok, pkg.git_error, pkg.tags = ls_remote_tags(args.cache, args.refresh, f"https://{pkg.path}.git")
        if not pkg.git_ok:
            pkg.notes.append("git ls-remote failed: " + pkg.git_error.splitlines()[-1][:160] if pkg.git_error
                             else "git ls-remote failed")
        return pkg

    list(pool.map(survey_package, sorted(packages.values(), key=lambda p: p.path)))
    log("package survey done")

    # ---- 4. enumerate (package, version) entries; the variants are those declared at the tag
    @dataclass
    class Entry:
        pkg: Package
        version: str
        source: str                   # "catalogue" / "liteldev-org"
        catalogue_variants: list[str] | None

    entries: list[Entry] = []
    for pkg in packages.values():
        covered: set[str] = set(pkg.lip_toml_versions)
        for v, variants in pkg.catalogue_versions.items():
            entries.append(Entry(pkg, v, "catalogue", variants))
            covered.add(v)
        if "liteldev-org" in pkg.origin:
            for tname in pkg.tags:
                if tname.startswith("v") and SEMVER_RE.match(tname[1:]) and tname[1:] not in covered:
                    entries.append(Entry(pkg, tname[1:], "liteldev-org", None))

    # ---- 5. per-version checks
    lip_toml_lock = threading.Lock()

    def tag_alternatives(pkg: Package, version: str) -> list[str]:
        alts = []
        m = SEMVER_RE.match(version)
        cands = {version, "V" + version}
        if m and m.group(4) is None and m.group(5) is None:
            ma, mi_, pa = m.group(1), m.group(2), m.group(3)
            if pa == "0":
                cands |= {f"v{ma}.{mi_}", f"{ma}.{mi_}"}
                if mi_ == "0":
                    cands |= {f"v{ma}", ma}
        lower = {t.lower(): t for t in pkg.tags}
        for c in sorted(cands):
            if c in pkg.tags:
                alts.append(c)
            elif c.lower() in lower and lower[c.lower()] != f"v{version}":
                alts.append(lower[c.lower()])
        return sorted(set(alts))

    def check(e: Entry) -> list[dict]:
        pkg, version = e.pkg, e.version
        repo = pkg.canonical or "/".join(pkg.path.split("/")[1:3])
        tag = pkg.tags.get(f"v{version}")
        tooth = ManifestInfo()
        if tag is not None and pkg.path.split("/")[0] == "github.com":
            at_tag = f"{RAW}/{repo}/refs/tags/{urllib.parse.quote('v' + version)}"
            rr = http.request(f"{at_tag}/tooth.json")
            tooth = analyse_manifest(rr.status, rr.body)
            if e.source == "liteldev-org" and rr.status == 404 and http.request(f"{at_tag}/lip.toml").status == 200:
                with lip_toml_lock:  # a lip.toml version: not an entry of this corpus
                    pkg.lip_toml_versions.append(version)
                return []

        if tooth.valid_json:
            variants = (tooth.labels or [""]) if tooth.format_version == 3 else [""]
        else:  # nothing at the tag says which variants: those of the catalogue, if it lists the version
            variants = e.catalogue_variants or [""]

        out = []
        for variant in variants:
            notes: list[str] = []
            git_tag = tag is not None
            git_ok = git_tag and tooth.valid_json and tooth.declares(variant)
            if not git_tag:
                alts = tag_alternatives(pkg, version)
                notes.append(f"no tag v{version}" + (f" (similar tags: {', '.join(alts)})" if alts else ""))
            else:
                if tag.annotated:
                    notes.append("annotated tag")
                if not tooth.present:
                    notes.append(f"no root tooth.json at tag (HTTP {tooth.status})")
                elif not tooth.valid_json:
                    notes.append("tooth.json at tag is not valid JSON")
                else:
                    if tooth.bom:
                        notes.append("tooth.json has UTF-8 BOM")
                    if tooth.format_version != 3:
                        notes.append(f"format_version {tooth.format_version} (needs migration)")
                    if tooth.errors:
                        notes.append("tooth.json at tag rejected by lip's manifest parser: " + "; ".join(tooth.errors[:3]))
                    elif not tooth.declares(variant):
                        notes.append(f"variant {variant!r} not declared at tag (labels: {tooth.labels})")
                    if tooth.tooth != pkg.path:
                        if tooth.tooth and tooth.tooth.lower() == pkg.path.lower():
                            notes.append(f"tooth path case mismatch: {tooth.tooth}")
                        else:
                            notes.append(f"tooth path mismatch: {tooth.tooth}")
                    if tooth.version is not None and tooth.version.lstrip("v") != version:
                        notes.append(f"manifest version {tooth.version!r} != tag")
                    if tooth.self_glob_srcs:
                        notes.append("self placements with globs: " + ", ".join(tooth.self_glob_srcs[:3]))
            out.append({
                "package": pkg_key(pkg.path, variant),
                "version": version,
                "candidate": e.source == "catalogue" or git_ok,
                "git_tag": git_tag,
                "tooth_json_at_tag": tooth.valid_json,
                "git_resolvable": git_ok,
                "notes": "; ".join(notes),
                "source": e.source,
                "detail": {
                    "catalogue_variants": e.catalogue_variants,
                    "annotated_tag": bool(tag and tag.annotated),
                    "format_version": tooth.format_version if tooth.valid_json else None,
                    "variant_declared_at_tag": tooth.declares(variant),
                    "manifest_errors_at_tag": tooth.errors,
                    "tooth_path_at_tag": tooth.tooth,
                },
                "_deps_tag": tooth.deps_for(variant) if git_ok else set(),
            })
        return out

    done = 0
    results: list[dict] = []
    futs = [pool.submit(check, e) for e in entries]
    for f in cf.as_completed(futs):
        results.extend(f.result())
        done += 1
        if done % 200 == 0:
            log(f"  checked {done}/{len(entries)} versions")

    # ---- 5b. direct dependencies: does every dependency *path* have a v<semver> tag? (versions not checked)
    def dep_status(path: str) -> tuple[str, bool]:
        if path in packages:  # already ls-remoted in step 3
            ok, tags = packages[path].git_ok, packages[path].tags
        else:
            ok, _, tags = ls_remote_tags(args.cache, args.refresh, f"https://{path}.git")
        return path, ok and any(t.startswith("v") and SEMVER_RE.match(t[1:]) for t in tags)

    dep_paths = sorted({d for r in results for d in r["_deps_tag"]})
    dep_git = dict(pool.map(dep_status, dep_paths))
    pool.shutdown()
    for r in results:
        git_bad = sorted(d for d in r.pop("_deps_tag") if not dep_git[d])
        if git_bad:
            notes = [r["notes"]] if r["notes"] else []
            r["notes"] = "; ".join(notes + ["dependency not resolvable via git: " + ", ".join(git_bad)])
        r["git_deps_resolvable"] = r["git_resolvable"] and not git_bad
        r["risk"] = r["candidate"] and not r["git_deps_resolvable"]
        r["detail"]["unresolvable_deps_via_git"] = git_bad
    log(f"dependency survey done ({len(dep_paths)} paths)")

    def entry_sort(x: dict):
        path, _, variant = x["package"].partition("#")
        return (path.lower(), path, variant, semver_key(x["version"]))
    results.sort(key=entry_sort)
    # The same keys, in the same order, in every entry.
    keys = ["package", "version", "candidate", "git_tag", "tooth_json_at_tag", "git_resolvable",
            "git_deps_resolvable", "risk", "notes", "source", "detail"]
    results = [{k: r[k] for k in keys} for r in results]

    # ---- 6. package-level reconciliation
    pkg_out = {}
    for pkg in sorted(packages.values(), key=lambda p: p.path.lower()):
        git_versions = {t[1:] for t in pkg.tags if t.startswith("v") and SEMVER_RE.match(t[1:])}
        non_semver = sorted(t for t in pkg.tags if not (t.startswith("v") and SEMVER_RE.match(t[1:])))
        pkg_out[pkg.path] = {
            "origin": sorted(pkg.origin),
            "catalogue_file": pkg.catalogue_file,
            "repo_status": pkg.repo_status,
            "canonical": f"github.com/{pkg.canonical}" if pkg.canonical else None,
            "archived": pkg.archived,
            "git_ls_remote_ok": pkg.git_ok,
            "catalogue_versions_without_tag": sorted(
                (v for v in pkg.catalogue_versions if v not in git_versions), key=semver_key),
            "lip_toml_versions": sorted(set(pkg.lip_toml_versions), key=semver_key),
            "non_semver_tags": non_semver[:20] + (["..."] if len(non_semver) > 20 else []),
            "notes": "; ".join(sorted(set(pkg.notes))),
        }

    corpus = {
        "generated_at": dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat(),
        "generator": "sdk/csharp/tests/Lip.Sdk.RegressionTests/Compatibility/survey.py",
        "sources": {
            "catalogue_index": CATALOGUE_INDEX,
            "catalogue_file": CATALOGUE_FILE.format(id="<id>") + " (versions[]; format 4 is a lip.toml)",
            "liteldev_org": f"{API}/orgs/{ORG}/repos (non-fork, root tooth.json or lip.toml on default branch)",
            "git": "git ls-remote --tags https://<path>.git",
            "tooth_json": f"{RAW}/<owner>/<repo>/refs/tags/v<version>/tooth.json",
        },
        "definitions": DEFINITIONS,
        "counts": {},
        "unresolvable_dependency_paths": sorted(d for d, ok in dep_git.items() if not ok),
        "packages": pkg_out,
        "entries": results,
    }
    corpus["counts"] = counts(results, pkg_out, len(repos), len(non_fork), org_with_manifest)
    args.out.mkdir(parents=True, exist_ok=True)
    (args.out / "corpus.json").write_text(dump_corpus(corpus), encoding="utf-8", newline="\n")
    (args.out / "README.md").write_text(render_readme(corpus), encoding="utf-8", newline="\n")
    log(f"wrote {args.out / 'corpus.json'} and README.md")
    return 0


DEFINITIONS = {
    "candidate": "the catalogue lists this version (from a tooth.json), or it is a LiteLDev tag whose tooth.json "
                 "passes lip's parser/migration and declares the variant",
    "git_tag": "refs/tags/v<version> exists on https://<path>.git",
    "tooth_json_at_tag": "root tooth.json exists at the tag and is valid JSON",
    "git_resolvable": "git_tag && tooth_json_at_tag && the manifest passes lip's parser/migration and "
                      "declares the variant",
    "git_deps_resolvable": "git_resolvable && every direct dependency path in the tag's manifest has at "
                           "least one v<semver> tag in git (dependency version ranges are not checked)",
    "risk": "candidate && !git_deps_resolvable (lip cannot install it from git: upstream breakage)",
}


def catalogue_packages(http: Http) -> dict[str, Package]:
    """The mods that https://levimc.org/api/v5/mods/index.json lists, by id."""
    r = http.request(CATALOGUE_INDEX, allow_cache=False)
    if r.status != 200 or r.body is None:
        raise SystemExit(f"failed to fetch {CATALOGUE_INDEX}: {r.status} {r.error}")
    packages: dict[str, Package] = {}
    for mod in json.loads(r.body.decode("utf-8"))["mods"]:
        packages.setdefault(mod["id"], Package(mod["id"])).origin.add("catalogue-index")
    return packages


def read_catalogue_file(http: Http, pkg: Package) -> None:
    """Reads the versions[] of the package's catalogue file, https://levimc.org/api/v5/mods/<id>/index.json.
    A package without one (404) is not in the catalogue; that is a finding only for a listed mod."""
    url = CATALOGUE_FILE.format(id=urllib.parse.quote(pkg.path, safe="/"))
    r = http.request(url, allow_cache=False)
    if r.status == 404 and "catalogue-index" not in pkg.origin:
        return
    if r.status != 200 or r.body is None:
        pkg.notes.append(f"catalogue file HTTP {r.status} {r.error}".rstrip())
        return
    pkg.catalogue_file = True
    for v in json.loads(r.body.decode("utf-8"))["versions"]:
        if v.get("format") == 4:
            pkg.lip_toml_versions.append(v["version"])
        else:
            pkg.catalogue_versions[v["version"]] = sorted(v.get("variants") or {})


def is_baseline_corpus(corpus: dict) -> bool:
    """A corpus.json made by the earlier survey against the lipr/goproxy baseline (kept as a historical snapshot)."""
    return any("baseline_installable" in e for e in corpus.get("entries", [])[:1])


def prune(args: argparse.Namespace) -> int:
    """Removes the entries of the existing corpus whose tag, or tooth.json at it, is gone upstream."""
    path = args.out / "corpus.json"
    corpus = json.loads(path.read_text(encoding="utf-8"))
    if is_baseline_corpus(corpus):
        raise SystemExit(f"{path} is the historical snapshot of the lipr/goproxy baseline, which --prune "
                         "cannot recount; run a full survey (without --prune) to replace it")
    repos = sorted({e["package"].split("#")[0] for e in corpus["entries"]})
    with cf.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        listed = dict(zip(repos, pool.map(
            lambda repo: ls_remote_tags(args.cache, True, f"https://{repo}.git"), repos)))
    # git asks for a user name, or finds no repository, when the repository is deleted or private.
    # Any other failure says nothing about the tags of the repository.
    gone = ("could not read Username", "Repository not found", "not found")
    unreachable = [f"{repo} ({err})" for repo, (ok, err, _) in listed.items()
                   if not ok and not any(g in err for g in gone)]
    if unreachable:
        raise SystemExit("could not list the tags of: " + ", ".join(unreachable))

    http = Http(args.cache, True, "")

    def tooth_url(e: dict) -> str:
        path = e["package"].split("#")[0]
        repo = "/".join((corpus["packages"][path]["canonical"] or path).split("/")[1:3])
        return f"{RAW}/{repo}/refs/tags/{urllib.parse.quote('v' + e['version'])}/tooth.json"

    def survives(e: dict) -> bool:
        path = e["package"].split("#")[0]
        if f"v{e['version']}" not in listed[path][2]:
            return False
        if not (e["tooth_json_at_tag"] and path.split("/")[0] == "github.com"):
            return True
        status = http.request(tooth_url(e)).status
        if status not in (200, 404):
            # Neither there nor gone: says nothing about the file.
            raise SystemExit(f"HTTP {status} reading {tooth_url(e)}")
        return status == 200

    with cf.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        alive = list(pool.map(survives, corpus["entries"]))
    kept = [e for e, ok in zip(corpus["entries"], alive) if ok]
    removed = [e for e, ok in zip(corpus["entries"], alive) if not ok]
    for e in removed:
        print(f"removed {e['package']}@{e['version']}", file=sys.stderr)
    # The packages that lost every entry they had.
    emptied = ({e["package"].split("#")[0] for e in removed}
               - {e["package"].split("#")[0] for e in kept})
    old = corpus["counts"]
    pruned: dict = {}
    for key, value in corpus.items():
        if key == "pruned_at":
            continue
        pruned[key] = value
        if key == "generated_at" and (removed or "pruned_at" in corpus):
            pruned["pruned_at"] = (
                dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat()
                if removed else corpus["pruned_at"])
    pruned["entries"] = kept
    pruned["packages"] = {k: v for k, v in corpus["packages"].items() if k not in emptied}
    pruned["counts"] = counts(
        kept, pruned["packages"], old["liteldev_repos_total"], old["liteldev_repos_non_fork"],
        old["liteldev_repos_with_manifest"])
    path.write_text(dump_corpus(pruned), encoding="utf-8", newline="\n")
    (args.out / "README.md").write_text(render_readme(pruned), encoding="utf-8", newline="\n")
    print(f"removed {len(removed)} entries, kept {len(kept)}", file=sys.stderr)
    return 0


def dump_corpus(corpus: dict) -> str:
    """Pretty top level, one line per package / entry (keeps the file small and diff-friendly)."""
    def one(v) -> str:
        return json.dumps(v, ensure_ascii=False, separators=(", ", ": "))
    out = ["{"]
    keys = list(corpus)
    for i, k in enumerate(keys):
        comma = "," if i < len(keys) - 1 else ""
        v = corpus[k]
        if k == "entries":
            body = ",\n".join("    " + one(e) for e in v)
            out.append(f'  "{k}": [\n{body}\n  ]{comma}')
        elif k == "packages":
            body = ",\n".join(f"    {one(pk)}: {one(pv)}" for pk, pv in v.items())
            out.append(f'  "{k}": {{\n{body}\n  }}{comma}')
        else:
            out.append(f'  "{k}": ' + json.dumps(v, ensure_ascii=False, indent=2).replace("\n", "\n  ") + comma)
    out.append("}")
    return "\n".join(out) + "\n"


def counts(results: list[dict], pkgs: dict, n_repos: int, n_non_fork: int, n_org_manifest: int) -> dict:
    def c(pred):
        return sum(1 for r in results if pred(r))
    return {
        "packages": len(pkgs),
        "packages_in_catalogue_index": sum(1 for p in pkgs.values() if "catalogue-index" in p["origin"]),
        "packages_with_catalogue_file": sum(1 for p in pkgs.values() if p["catalogue_file"]),
        "packages_from_liteldev_org": sum(1 for p in pkgs.values() if "liteldev-org" in p["origin"]),
        "liteldev_repos_total": n_repos,
        "liteldev_repos_non_fork": n_non_fork,
        "liteldev_repos_with_manifest": n_org_manifest,
        "lip_toml_versions": sum(len(p["lip_toml_versions"]) for p in pkgs.values()),
        "entries": len(results),
        "entries_from_catalogue": c(lambda r: r["source"] == "catalogue"),
        "candidates": c(lambda r: r["candidate"]),
        "git_tag": c(lambda r: r["git_tag"]),
        "tooth_json_at_tag": c(lambda r: r["tooth_json_at_tag"]),
        "git_resolvable": c(lambda r: r["git_resolvable"]),
        "git_deps_resolvable": c(lambda r: r["git_deps_resolvable"]),
        "regression_candidates": c(lambda r: r["candidate"] and r["git_tag"]),
        "regression_candidates_expected_to_pass": c(lambda r: r["candidate"] and r["git_deps_resolvable"]),
        "risk": c(lambda r: r["risk"]),
        "annotated_tags": c(lambda r: r["detail"]["annotated_tag"]),
        "non_v3_manifests_at_tag": c(lambda r: r["tooth_json_at_tag"] and r["detail"]["format_version"] != 3),
        "tooth_path_mismatch_at_tag": c(lambda r: r["tooth_json_at_tag"]
                                        and r["detail"]["tooth_path_at_tag"] != r["package"].split("#")[0]),
        "manifest_rejected_at_tag": c(lambda r: bool(r["detail"]["manifest_errors_at_tag"])),
        "manifest_version_mismatch_at_tag": c(lambda r: "manifest version " in r["notes"]),
        "self_placement_globs_at_tag": c(lambda r: "self placements with globs" in r["notes"]),
        "renamed_packages": sum(1 for p in pkgs.values() if p["repo_status"] == "renamed"),
        "case_mismatch_packages": sum(1 for p in pkgs.values() if p["repo_status"] == "case-mismatch"),
    }


def md_escape(s: str) -> str:
    return s.replace("|", "\\|").replace("\n", " ")


def risk_cause(r: dict, pkg: dict) -> str:
    if pkg["repo_status"] == "not-found":
        return "repo deleted/private"
    if not r["git_tag"]:
        return "tag missing in git"
    if not r["tooth_json_at_tag"]:
        return "no valid tooth.json at tag"
    if r["detail"]["manifest_errors_at_tag"]:
        return "tooth.json at tag rejected by lip's manifest parser"
    if not r["detail"]["variant_declared_at_tag"]:
        return "variant not declared in tooth.json at tag"
    if r["detail"]["unresolvable_deps_via_git"]:
        return "direct dependency not resolvable via git: " + ", ".join(r["detail"]["unresolvable_deps_via_git"])
    return "other"


def render_readme(corpus: dict) -> str:
    c = corpus["counts"]
    pk = corpus["packages"]
    E = corpus["entries"]
    L: list[str] = []
    a = L.append
    a("# Compatibility corpus: tooth.json packages resolved through git")
    a("")
    a("Generated by `survey.py` (this directory). Do not edit `corpus.json` by hand; re-run")
    a("`python sdk/csharp/tests/Lip.Sdk.RegressionTests/Compatibility/survey.py` instead.")
    a("")
    a(f"Generated at: `{corpus['generated_at']}`")
    if "pruned_at" in corpus:
        a("")
        a(f"Pruned at: `{corpus['pruned_at']}` (`survey.py --prune`): the entries whose tag, or whose")
        a("`tooth.json` at the tag, was gone upstream by then were removed, and the numbers below count what is left.")
    a("")
    a("## What is checked")
    a("")
    a(f"For every version that the levimc.org v5 catalogue reads from a `tooth.json` (the mods of `{CATALOGUE_INDEX}`")
    a(f"and the `versions[]` of each one's file `{CATALOGUE_FILE.format(id='<id>')}`), and every `v<semver>` tag")
    a("of LiteLDev repos that carry a root `tooth.json` or `lip.toml`, one entry per variant that the `tooth.json` at")
    a("the tag declares. Versions published with a `lip.toml` are counted (`lip_toml_versions`), but are not entries.")
    a("An earlier corpus compared lip v3's lipr/goproxy baseline with git; lipr is gone, and nothing here reads it.")
    a("")
    a("- **candidate** - the catalogue lists the version, or it is a LiteLDev tag whose `tooth.json` passes lip's")
    a("  parser and declares the variant.")
    a("- **git_tag** - `refs/tags/v<version>` exists (`git ls-remote --tags https://<path>.git`).")
    a("- **tooth_json_at_tag** - root `tooth.json` at that tag exists and is valid JSON.")
    a("- **git_resolvable** - `git_tag && tooth_json_at_tag`, the manifest passes lip's parser (v3: ranges, ids,")
    a("  labels; v1/v2 are migrated) and declares the variant.")
    a("- **git_deps_resolvable** - `git_resolvable` and every direct dependency path in the tag's manifest has a")
    a("  `v<semver>` tag in git (ranges are not solved; transitive deps are covered by their own entries).")
    a("- **risk** - `candidate && !git_deps_resolvable`: lip cannot install it from git (upstream breakage).")
    a("")
    a("`CorpusTests` run every entry with `candidate && git_tag` and skip the `risk` entries.")
    a("")
    a("## Summary")
    a("")
    a("| Metric | Count |")
    a("|---|---:|")
    for k, v in c.items():
        a(f"| {k} | {v} |")
    a("")

    risks = [r for r in E if r["risk"]]
    a(f"## RISK entries ({len(risks)})")
    a("")
    if not risks:
        a("None.")
    else:
        a("Candidates that do NOT resolve through git with their direct dependencies.")
        a("")
        a("### Grouped by package and root cause")
        a("")
        a("| Package (all variants) | Root cause | Entries | Versions |")
        a("|---|---|---:|---|")
        groups: dict[tuple[str, str], list[str]] = {}
        for r in risks:
            path = r["package"].split("#")[0]
            groups.setdefault((path, risk_cause(r, pk[path])), []).append(r["version"])
        for (path, cause), vs in sorted(groups.items(), key=lambda kv: (kv[0][0].lower(), kv[0][1])):
            uniq = sorted(set(vs), key=semver_key)
            a(f"| `{path}` | {md_escape(cause)} | {len(vs)} | {', '.join(uniq)} |")
        a("")
        a("### All RISK entries")
        a("")
        a("| Package | Version | Source | Root cause | Entry notes | Repo notes |")
        a("|---|---|---|---|---|---|")
        for r in risks:
            p = pk[r["package"].split("#")[0]]
            a(f"| `{r['package']}` | {r['version']} | {r['source']} | {risk_cause(r, p)} | {md_escape(r['notes'])} | "
              f"{md_escape(p['notes']) or '-'} |")
    a("")

    mismatch = [r for r in E if r["candidate"] and r["git_resolvable"]
                and r["detail"]["tooth_path_at_tag"] != r["package"].split("#")[0]]
    a(f"## Resolvable, but tooth path != package path ({len(mismatch)})")
    a("")
    a("Git-resolvable entries whose `tooth.json` at the tag declares a different `tooth` path (renamed or")
    a("transferred repos, copy-pasted manifests). A strict `manifest.tooth == requested path` check would")
    a("break these.")
    a("")
    if mismatch:
        a("| Package | Version | Notes |")
        a("|---|---|---|")
        for r in mismatch:
            a(f"| `{r['package']}` | {r['version']} | {md_escape(r['notes'])} |")
    else:
        a("None.")
    a("")
    org_other = [r for r in E if not r["candidate"]]
    a(f"LiteLDev tags that are not candidates: {len(org_other)} "
      f"(mostly tags that predate the repo's `tooth.json`; see `corpus.json`).")
    a("")

    udp = corpus["unresolvable_dependency_paths"]
    a(f"## Dependency paths that do not resolve ({len(udp)})")
    a("")
    a("Dependency package paths referenced by surveyed manifests that have no `v<semver>` tag reachable via git.")
    a("")
    for d in udp:
        a(f"- `{d}`")
    if not udp:
        a("None.")
    a("")

    a("## Package-level anomalies")
    a("")
    a("| Package | Repo status | Catalogue file | Catalogue versions w/o tag | Notes |")
    a("|---|---|---|---|---|")
    for path, p in pk.items():
        listed = "catalogue-index" in p["origin"]
        interesting = (p["repo_status"] != "ok" or p["catalogue_versions_without_tag"] or p["notes"]
                       or not p["git_ls_remote_ok"] or (listed and not p["catalogue_file"]))
        if not interesting:
            continue
        a(f"| `{path}` | {p['repo_status']} | {'yes' if p['catalogue_file'] else 'no'} | "
          f"{', '.join(p['catalogue_versions_without_tag']) or '-'} | {md_escape(p['notes']) or '-'} |")
    a("")
    a(re.sub(r"<<(\w+)>>", lambda m: str(c[m.group(1)]), NOTES))
    return "\n".join(L).rstrip() + "\n"


NOTES = """## Reading the results

<!-- Hand-written; maintained in survey.py (NOTES constant). Re-check after regenerating. -->

1. **Dependency paths that are gone.** Most RISK entries are not caused by the package itself but by a *direct
   dependency* whose path has no tag in git any more: self-hosted hosts that are gone and deleted or moved GitHub
   repos (see "Dependency paths that do not resolve").
2. **`manifest.tooth` is not the package path.** <<tooth_path_mismatch_at_tag>> entries declare a different `tooth`
   (renames, transfers, copied manifests). The requested path stays the package identity. `{{tooth}}` in v3 asset
   URLs renders from the manifest's own `tooth`, so such URLs rely on GitHub's rename redirects.
3. **Redirects and case.** <<renamed_packages>> paths are renamed/transferred repos and <<case_mismatch_packages>>
   differ only in case from the canonical name. The git client follows HTTP redirects on `info/refs` and
   `git-upload-pack`; caches are keyed by the requested path, never by the redirect target.
4. **Annotated tags.** <<annotated_tags>> entries use annotated tags, peeled to the commit before the tree is read.
5. **Tag syntax.** Only `refs/tags/v<semver>` (SemVer 2.0, prerelease and build metadata allowed) is a version;
   short tags (`v1.2`) and upper-case `V` tags are not.
6. **Migration and templates.** <<non_v3_manifests_at_tag>> tag manifests are format v1/v2 (migration incl.
   `$(var)`/`{{var}}` rendering and `src: "Dir/*"` -> directory placements; <<self_placement_globs_at_tag>> entries use
   such self-placement globs/dirs). Manifest `version` may disagree with the tag
   (<<manifest_version_mismatch_at_tag>> entries); the tag's version is used.
7. **Strict v3 parsing.** Semver 3 rejects `1.2.x`-style ranges; <<manifest_rejected_at_tag>> tag manifests fail.
8. **Test selection.** `CorpusTests` run `candidate && git_tag` from `corpus.json` and skip the `risk` entries;
   `regression_candidates_expected_to_pass` in the summary is the count that should pass.
"""


if __name__ == "__main__":
    sys.exit(main())

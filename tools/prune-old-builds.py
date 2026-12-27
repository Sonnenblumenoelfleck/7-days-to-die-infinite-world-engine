#!/usr/bin/env python3
"""Remove obsolete build binaries, preserving worlds, preferences and registered runtimes.
Dry-run by default; --apply performs the reported cleanup. Never follows symlinks.
"""
import argparse
import json
import pathlib
import os
import time

REPO = pathlib.Path(__file__).resolve().parents[1]

def plan(repo):
    artifacts = repo / 'artifacts'
    pointer = json.loads((artifacts / 'releases/client/latest.json').read_text())
    latest = pointer['source_build']
    protected = set()
    for record in (artifacts / 'dashboard/worlds').glob('*.json'):
        data = json.loads(record.read_text())
        for key in ('root', 'clientRoot', 'sourceRoot'):
            if isinstance(data.get(key), str):
                protected.add(pathlib.Path(data[key]).resolve())
    candidates = []
    for root in (artifacts / 'integration').iterdir():
        if root.is_symlink() or not root.is_dir() or root.name.startswith('managed-') or root.resolve() in protected:
            continue
        package = root / 'runtime/Mods/InfiniteWorldEngine/IWE.Package.json'
        if package.exists() and json.loads(package.read_text()).get('modBuild') == latest:
            continue
        runtime = root / 'runtime'
        if not runtime.is_dir() or runtime.is_symlink():
            continue
        for folder, dirs, files in os.walk(runtime, followlinks=False):
            base = pathlib.Path(folder)
            # Never touch world rasters, settings, profiles, save data or native data.
            dirs[:] = [d for d in dirs if d != 'Data' and not (base / d).is_symlink()]
            for name in files:
                path = base / name
                if not path.is_symlink() and (name.endswith(('.dll', '.exe', '.so', '.x86_64')) or '.so.' in name):
                    candidates.append(path)
    for path in (artifacts / 'releases').glob('IWE-Multiplayer-Client-*.zip'):
        if latest not in path.name:
            candidates.append(path)
            checksum = pathlib.Path(str(path) + '.sha256')
            if checksum.exists():
                candidates.append(checksum)
    return latest, candidates

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    latest, paths = plan(REPO)
    total = sum(p.stat().st_size for p in paths)
    report = dict(latestBuild=latest, bytes=total, files=[str(p.relative_to(REPO)) for p in paths], applied=args.apply)
    if args.apply:
        # Refuse cleanup while a game process may be using a staged test runtime.
        for entry in pathlib.Path('/proc').iterdir():
            if entry.name.isdigit():
                try:
                    comm = (entry / 'comm').read_text().strip()
                except (OSError, PermissionError):
                    continue
                if comm.startswith('7DaysToDie'):
                    raise SystemExit('Stop the game/server gracefully before pruning builds.')
        audit = REPO / 'artifacts/cleanup'
        audit.mkdir(exist_ok=True)
        (audit / ('build-prune-' + str(time.time_ns()) + '.json')).write_text(json.dumps(report, indent=2) + '\n')
        for path in paths:
            path.unlink()
    print(json.dumps(dict(latestBuild=latest, files=len(paths), freedGiB=round(total / 2**30, 3), applied=args.apply)))

if __name__ == '__main__':
    main()

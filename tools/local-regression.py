#!/usr/bin/env python3
"""Build the current source in a NEW snapshot, preserving historical artifacts."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parent.parent


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path, help="new disposable directory")
    parser.add_argument("--client", type=Path, default=os.environ.get("CLIENT_DIR"))
    args = parser.parse_args()
    destination = args.destination.resolve()
    if destination.exists() or destination.is_symlink():
        parser.error("destination already exists; choose a fresh directory")
    if destination == ROOT or ROOT in destination.parents:
        parser.error("snapshot must be outside the source repository")
    destination.mkdir(parents=True)
    source = destination / "source"
    shutil.copytree(ROOT, source, ignore=shutil.ignore_patterns(
        ".git", ".agents", ".codex", ".aws", "artifacts", "bin", "obj", "__pycache__"))
    env = os.environ.copy()
    if args.client:
        env["CLIENT_DIR"] = str(args.client.resolve())
    commands = [["bash", "tools/" + name + ".sh"] for name in (
        "build", "test-integration-unit", "test-milestone3", "test-generation",
        "test-coherent", "test-version-compatibility", "test-dashboard",
        "test-world-bootstrap", "test-m8", "test-natural-worldgen", "test-lod",
        "test-server-streaming", "test-stability", "test-compatibility")]
    if args.client:
        # Role-specific compilation is independent of an installed server.
        env["IWE_BUILD_ROLE"] = "client"
        commands[5:5] = [["bash", "tools/build-mods.sh"],
                         ["bash", "tools/build-terrain-experiment.sh"]]
    # The M7 suite's second stage requires freshly compiled native client mods.
    commands += [["bash", "-c", "source tools/compiler-env.sh && "
                  '"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll '
                  '-r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/InfiniteWorld.M7Tests.exe '
                  'InfiniteWorld.M7Tests/*.cs && mono artifacts/InfiniteWorld.M7Tests.exe']]
    commands += [["python3", "tools/" + name + ".py"] for name in (
        "test-boundary-diagnostics", "test-native-log-validation",
        "test-expansion-evidence", "test-playable-live-validator", "test-m6-architecture",
        "test-world-bootstrap") if not (args.client and name == "test-boundary-diagnostics")]
    if args.client:
        commands.append(["bash", "tools/test-boundary.sh"])
        commands.append(["bash", "tools/test-m7-coverage.sh"])
        commands.append(["python3", "tools/test-decoration-assets.py"])
    commands.append(["python3", "tools/test-build-identity.py"])
    results = []
    for index, command in enumerate(commands):
        log = destination / ("%02d.log" % index)
        started = time.monotonic()
        with log.open("w") as output:
            status = subprocess.run(command, cwd=source, env=env,
                                    stdout=output, stderr=subprocess.STDOUT).returncode
        result = dict(command=command, status=status, seconds=round(time.monotonic()-started, 3), log=str(log))
        results.append(result)
        (destination / "results.json").write_text(json.dumps(results, indent=2) + "\n")
        print(("PASS" if status == 0 else "FAIL") + " " + str(log), flush=True)
    return int(any(r["status"] for r in results))


if __name__ == "__main__":
    raise SystemExit(main())

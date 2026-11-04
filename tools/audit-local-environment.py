#!/usr/bin/env python3
"""Read-only installation/source inventory. Writes only to a new report path."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
from inspect_integration import inspect

ROOT = Path(__file__).resolve().parent.parent


def command(*args):
    result = subprocess.run(args, cwd=ROOT, capture_output=True, text=True)
    return dict(status=result.returncode, stdout=result.stdout.strip(), stderr=result.stderr.strip())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    parser.add_argument("--client", required=True, type=Path)
    parser.add_argument("--server", type=Path)
    args = parser.parse_args()
    if args.report.exists():
        parser.error("report already exists; historical reports are immutable")
    data = dict(os_release=Path("/etc/os-release").read_text(), cwd=str(ROOT),
                commit=command("git", "rev-parse", "HEAD"),
                git_status=command("git", "status", "--short"),
                projects=sorted(str(p.relative_to(ROOT)) for p in ROOT.glob("*/*.csproj")),
                tools={name:shutil.which(name) for name in ("mono", "mcs", "dotnet", "python3", "sqlite3", "node", "steamcmd")},
                gpu_device_available=Path("/dev/dri").exists())
    data["versions"] = {name:command(*args) for name,args in {
        "mono":["mono", "--version"], "compiler":["mcs", "--version"],
        "sdk":["dotnet", "--list-sdks"], "python":["python3", "--version"],
        "sqlite":["sqlite3", "--version"]}.items() if shutil.which(args[0])}
    for role, path in (("client", args.client), ("server", args.server)):
        if path:
            try:
                report=inspect(role,path)
                if report["profile"]["build"] != 10:
                    raise ValueError("Installed profile is reviewed but is not the required b10 build")
                data[role]=dict(path=str(path.resolve()), profile=report["profile"],
                                version=report["version_constants"], harmony=report["harmony"]["sha256"])
            except (OSError,ValueError,KeyError) as error:
                data[role]=dict(path=str(path), error=str(error))
        else:
            data[role]=dict(verified=False, reason="No installation supplied")
    steam = Path.home()/".local/share/Steam/steamapps/libraryfolders.vdf"
    libraries = re.findall(r'"path"\s+"([^"]+)"',steam.read_text()) if steam.is_file() else []
    data["steam_libraries"]=libraries
    data["server_manifests"]=[str(Path(p)/"steamapps/appmanifest_294420.acf") for p in libraries
                              if (Path(p)/"steamapps/appmanifest_294420.acf").is_file()]
    docs = sorted(ROOT.glob("*.md"))
    data["documents"]={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in docs}
    links=[]
    for directory, _, files in os.walk(ROOT/"artifacts"):
        for name in files:
            path=Path(directory)/name
            if path.is_symlink():
                links.append(dict(path=str(path.relative_to(ROOT)), kind="symlink", target=os.readlink(path), valid=path.exists()))
            elif path.stat().st_size <= 2048:
                raw=path.read_bytes()
                if raw.startswith(b"IntxLNK\x01"):
                    links.append(dict(path=str(path.relative_to(ROOT)), kind="serialized-symlink", target=raw[8:].decode("utf-16le")))
    data["artifact_links"]=links
    data["historical_artifacts_executed"]=False
    with args.report.open("x") as output:
        json.dump(data,output,indent=2);output.write("\n")
    print("Inventory written:",args.report,"artifact links:",len(links))
    return int(any("error" in data[role] for role in ("client","server")))


if __name__ == "__main__":
    raise SystemExit(main())

#!/usr/bin/env python3
"""Write THIRD-PARTY-LICENSES.txt from the packages that ship inside TrueBalance.exe (TD-091).

Run after `npm ci` in OfflineCPA/frontend and `dotnet restore OfflineCPA/OfflineCPA.sln`.
Every text is read from a package or a file on this machine; none is typed here.
LicenseFilesTests fails when a locked package version is missing from the output.

    python3 .agent/scripts/build_third_party_licenses.py
"""

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NUGET = Path.home() / ".nuget" / "packages"
FRONTEND = ROOT / "OfflineCPA" / "frontend"
DESKTOP = ROOT / "OfflineCPA" / "src" / "Desktop"
# The Npgsql packages ship no license file. These are the LICENSE files of the main branch of
# github.com/npgsql/npgsql and github.com/npgsql/efcore.pg, saved unchanged.
UPSTREAM = Path(__file__).resolve().parent / "licenses"
LICENSE_FILE = re.compile(r"(?i)^(licen[cs]e|notice|third-party-notices|copying)(\.\w+)?$")


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig", errors="replace").replace("\r\n", "\n").strip()


def tag(spec: str, name: str) -> str:
    found = re.search(rf"<{name}(?:\s[^>]*)?>(.*?)</{name}>", spec, re.S)
    return found.group(1).strip() if found else ""


def npm_packages() -> list[tuple[str, str, Path]]:
    lock = json.loads(read(FRONTEND / "package-lock.json"))["packages"]
    return sorted(
        (key.rsplit("node_modules/", 1)[1], info["version"], FRONTEND / key)
        for key, info in lock.items()
        if key and not info.get("dev")
    )


def nuget_packages() -> list[tuple[str, str]]:
    lock = json.loads(read(DESKTOP / "packages.lock.json"))["dependencies"]
    found = {
        (name, info["resolved"])
        for framework in lock.values()
        for name, info in framework.items()
        if info["type"] != "Project"
    }
    # The self-contained runtime is not in the lock file; the restore records its version.
    assets = json.loads(read(DESKTOP / "obj" / "project.assets.json"))
    for framework in assets["project"]["frameworks"].values():
        for item in framework.get("downloadDependencies", []):
            if re.search(r"\.App\.(Runtime|Host)\.win-x64$", item["name"]):
                found.add((item["name"], item["version"].strip("[]").split(",")[0]))
    return sorted(found, key=lambda p: p[0].lower())


def main() -> int:
    index: list[str] = []
    texts: dict[str, list[str]] = {}  # text -> packages that carry it
    used: set[str] = set()

    def keep(owner: str, path: Path) -> None:
        texts.setdefault(read(path), []).append(f"{owner}: {path.name}")

    for name, version, folder in npm_packages():
        files = [f for f in sorted(folder.iterdir()) if LICENSE_FILE.match(f.name)]
        if not files:
            sys.exit(f"{name} has no license file")
        index.append(f"{name} {version}")
        for f in files:
            keep(f"{name} {version}", f)

    for name, version in nuget_packages():
        folder = NUGET / name.lower() / version.lower()
        spec = read(next(folder.glob("*.nuspec")))
        kind = tag(spec, "license")
        holder = tag(spec, "copyright") or f"authors: {tag(spec, 'authors')} (the package has no copyright line)"
        index.append(f"{name} {version} | {kind} | {holder}")
        files = [f for f in sorted(folder.iterdir()) if LICENSE_FILE.match(f.name)]
        for f in files:
            keep(f"{name} {version}", f)
        used.add(kind)

    unknown = used - {"MIT", "Apache-2.0", "PostgreSQL", "LICENSE.txt", "LICENSE.TXT", "LICENSE", ""}
    if unknown:
        sys.exit(f"no license text for: {unknown}")

    # Packages that name their license but ship no text get the text below.
    dotnet = next(
        t for t, owners in texts.items() if any(o.startswith("Microsoft.NETCore.App.Runtime") and ": LICENSE" in o for o in owners)
    )
    mit = dotnet[dotnet.index("Permission is hereby granted") :]
    # ClosedXML carries the Carlito fonts inside its assembly.
    closed = next(v for n, v in nuget_packages() if n == "ClosedXML")
    dll = sorted((NUGET / "closedxml" / closed / "lib").glob("*/ClosedXML.dll"))[0].read_bytes()
    # The font name table is big-endian UTF-16; an odd or even offset decides which decode reads it.
    wide = dll.decode("utf-16-be", "ignore") + dll[1:].decode("utf-16-be", "ignore")
    carlito = re.search(r"Copyright \d{4} The Carlito Project Authors \([^)]*\)", wide).group(0)
    ofl = read(FRONTEND / "node_modules" / "@fontsource" / "geist" / "LICENSE")
    ofl = ofl[ofl.index("This Font Software is licensed") :]

    # PdfPig carries Adobe's font metrics for the 14 standard PDF fonts inside its assemblies.
    pig = next(v for n, v in nuget_packages() if n == "PdfPig")
    adobe = sorted({
        line.decode("latin-1")
        for dll in sorted((NUGET / "pdfpig" / pig / "lib" / "net8.0").glob("*.dll"))
        for line in re.findall(rb"Copyright \(c\) [\d, ]+Adobe Systems[^\r\n]*", dll.read_bytes())
    })
    if not adobe:
        sys.exit("PdfPig: the Adobe font metric notices are gone; check this section")

    rule = "\n\n" + "=" * 72 + "\n"
    out = [
        "THIRD-PARTY LICENSES for TrueBalance.exe",
        "Generated by .agent/scripts/build_third_party_licenses.py from the packages themselves.",
        "TrueBalance's own license is in LICENSE; the summary of names is in NOTICE.",
        rule + "Packages (.NET entries: name version | license | copyright)\n",
        *index,
        rule + "MIT License text, for the MIT packages above (copyright lines are listed with each package)\n",
        mit,
        rule + "Apache License 2.0 text, for the Apache-2.0 packages above\n",
        read(ROOT / "LICENSE"),
        *(
            part
            for f in sorted(UPSTREAM.glob("*.txt"))
            for part in (rule + f"PostgreSQL License, from the {f.stem} repository\n", read(f))
        ),
        rule + "Carlito fonts, inside ClosedXML\n",
        carlito + "\n\n" + ofl,
        rule + "Adobe font metrics, inside PdfPig\n",
        *adobe,
    ]
    for text, owners in texts.items():
        out += [rule + "From " + "; ".join(owners) + "\n", text]
    (ROOT / "THIRD-PARTY-LICENSES.txt").write_text("\n".join(out) + "\n", encoding="utf-8")
    print(f"wrote THIRD-PARTY-LICENSES.txt: {len(index)} packages, {len(texts)} package texts")
    return 0


if __name__ == "__main__":
    sys.exit(main())

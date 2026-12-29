#!/usr/bin/env bash
# 릴리스 zip 과 SHA-256 을 dist/ 에 만든다
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")/.."
export PATH="${DOTNET_DIR:-$HOME/.local/opt/dotnet}:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/JjokPin/JjokPin.csproj)"
dotnet test tests/JjokPin.Tests
rm -rf src/JjokPin/bin src/JjokPin/obj dist && mkdir -p dist
dotnet build src/JjokPin -c Release -p:PathMap="$PWD=/src"
python3 - "$VERSION" <<'PY'
import hashlib, sys, zipfile
name = "JjokPin-%s.zip" % sys.argv[1]
with zipfile.ZipFile("dist/" + name, "w", zipfile.ZIP_DEFLATED) as z:
    for path, arc in (("src/JjokPin/bin/Release/net48/JjokPin.exe", "JjokPin.exe"), ("LICENSE", "LICENSE"), ("README.md", "README.md"), ("README.en.md", "README.en.md"),
                      ("docs/banner.svg", "docs/banner.svg"), ("docs/logo.svg", "docs/logo.svg"), ("docs/screen-notes.png", "docs/screen-notes.png"), ("docs/screen-menu.png", "docs/screen-menu.png"), ("docs/screen-dark.png", "docs/screen-dark.png"), ("docs/screen-list.png", "docs/screen-list.png"), ("docs/screen-markdown.png", "docs/screen-markdown.png")):
        z.write(path, "JjokPin/" + arc)
digest = hashlib.sha256(open("dist/" + name, "rb").read()).hexdigest()
open("dist/" + name + ".sha256", "w").write("%s  %s\n" % (digest, name))
print(name, digest)
PY

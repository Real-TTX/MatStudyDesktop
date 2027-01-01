#!/bin/sh
# Writes matstudy-update.json for the packages in a folder: MatStudy itself and MatLauncher find new versions by it.
#   scripts/write-manifest.sh <folder> <version> <channel> <build number>
set -eu
cd "$1"
sum() { sha256sum "$1" | cut -d' ' -f1; }
for file in MatStudySetup.exe MatStudy-macOS-arm64.zip MatStudy-macOS-x64.zip MatStudy-macOS-arm64.dmg MatStudy-macOS-x64.dmg MatStudy-linux-x64.tar.gz; do [ -s "$file" ] || { echo "$file is missing" >&2; exit 1; }; done
cat > matstudy-update.json <<JSON
{
  "version": "$2",
  "channel": "$3",
  "buildNumber": $4,
  "setup": "MatStudySetup.exe",
  "sha256": "$(sum MatStudySetup.exe)",
  "publishedAt": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "packages": {
    "win-x64": { "file": "MatStudySetup.exe", "sha256": "$(sum MatStudySetup.exe)" },
    "osx-arm64": { "file": "MatStudy-macOS-arm64.zip", "sha256": "$(sum MatStudy-macOS-arm64.zip)" },
    "osx-x64": { "file": "MatStudy-macOS-x64.zip", "sha256": "$(sum MatStudy-macOS-x64.zip)" },
    "linux-x64": { "file": "MatStudy-linux-x64.tar.gz", "sha256": "$(sum MatStudy-linux-x64.tar.gz)" }
  }
}
JSON
jq -e . matstudy-update.json

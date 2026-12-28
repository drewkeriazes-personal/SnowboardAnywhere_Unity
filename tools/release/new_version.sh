#!/usr/bin/env bash
# The release workflow's first check (.github/workflows/release-build.yml, job version), before the PC does anything:
#   bash tools/release/new_version.sh X.Y.Z     (in a checkout, gh signed in; GH_REPO picks the repo)
# Fails unless X.Y.Z can be published: no such tag (the TS tags 0.0.1 to 0.1.2 came with the copied history, so a tag
# can exist with no release), no such release (a draft counts), and above every published release, since the new one
# is marked Latest.
set -euo pipefail
ver=${1:-}
fail() { echo "::error::$1"; exit 1; }

[[ "$ver" =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || fail "version is '$ver', not X.Y.Z (like 0.2.2, no v)"
# exit 2 is "no such tag"; anything else (the network) must not pass as that
git ls-remote --exit-code --tags origin "refs/tags/$ver" > /dev/null && rc=0 || rc=$?
[ "$rc" = 0 ] && fail "Tag $ver already exists, and a release is never overwritten: pick a higher version"
[ "$rc" = 2 ] || fail "Could not read the tags (git ls-remote exit $rc)"
# drafts are listed only through the releases list
state='.[] | "\(.tag_name) \(if .draft then "draft" else "published" end)"'
releases=$(gh api --paginate "repos/{owner}/{repo}/releases" --jq "$state" | tr -d '\r')
found=$(grep "^$ver " <<< "$releases" | cut -d' ' -f2 || true)
[ -z "$found" ] || fail "A release $ver already exists ($found): pick a higher version, or delete the draft"
latest=$(grep ' published$' <<< "$releases" | cut -d' ' -f1 | sort -V | tail -1 || true)
if [ -n "$latest" ] && [ "$(printf '%s\n%s\n' "$latest" "$ver" | sort -V | tail -1)" != "$ver" ]; then
  fail "$ver is not above the latest release, $latest"
fi
echo "$ver is new (latest release: ${latest:-none})"

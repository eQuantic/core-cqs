#!/usr/bin/env bash
# Finishes the version the branch ships when an earlier run stopped half way.
#
# semantic-release pushes the release commit and the tag BEFORE it publishes, so a run whose push
# to NuGet.org fails leaves a tag with no packages and no GitHub release, and the next run finds no
# commit to release and publishes nothing. This step runs before semantic-release. When the newest
# version tag on the branch has no GitHub release, it packs that tag's own tree, pushes the packages
# (one NuGet.org already holds is skipped), and creates the release from the tag's CHANGELOG
# section. The release is the last thing a full run makes, so it is what says a version is complete.
#
# Needs NUGET_KEY, GH_TOKEN and GITHUB_REPOSITORY. GITHUB_TOKEN also pushes to GitHub Packages.
set -euo pipefail

scripts="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

tag="$(git describe --tags --abbrev=0 --match 'v[0-9]*' HEAD 2>/dev/null || true)"
if [ -z "$tag" ]; then
  echo "No version tag on this branch: nothing to finish."
  exit 0
fi

if answer="$(gh api "repos/${GITHUB_REPOSITORY}/releases/tags/${tag}" 2>&1)"; then
  echo "${tag} is complete: its GitHub release exists."
  exit 0
elif [[ "$answer" != *"HTTP 404"* ]]; then
  echo "Could not tell whether ${tag} has a GitHub release: ${answer}" >&2
  exit 1
fi

echo "${tag} has no GitHub release: an earlier run stopped before publishing it. Finishing it."
bash "$scripts/release-verify.sh"

version="${tag#v}"
tree="$(mktemp -d)"
trap 'git worktree remove --force "$tree" >/dev/null 2>&1 || true' EXIT
git worktree add --detach "$tree" "$tag"

(
  cd "$tree"
  bash "$scripts/release-prepare.sh" "$version"
  bash "$scripts/release-publish.sh"
)

notes="$(mktemp)"
awk -v heading="## [${version}]" '
  index($0, heading) == 1 { printing = 1; print; next }
  printing && /^## \[/ { exit }
  printing { print }
' "$tree/CHANGELOG.md" > "$notes"
if [ ! -s "$notes" ]; then
  echo "CHANGELOG.md at ${tag} has no section for ${version}, so its release has no notes." >&2
  exit 1
fi

shopt -s nullglob
assets=("$tree"/artifacts/packages/*.nupkg "$tree"/artifacts/packages/*.snupkg)
gh release create "$tag" --repo "$GITHUB_REPOSITORY" --verify-tag --title "$tag" \
  --notes-file "$notes" "${assets[@]}"
echo "${tag} is complete: published and released."

#!/usr/bin/env bash
# What Controller-Release and Client-Release have in common. They run it in the root folder:
#
#     release.sh check PART            may this commit add PART to the release of its version?
#     release.sh publish PART FOLDER   the same check again, then publish the files of PART in FOLDER
#
# PART is "controller" or "client". Firmware and app have one version, that in version.txt, and so
# they have one release on GitHub as well: "Luminance 0.2.1" with the tag v0.2.1. The part that is
# ready first creates it, the other one adds its files. Two rules hold for every release: all of its
# files come from the same commit, and a file that is published is never replaced.
set -euo pipefail

stop() {
  echo "::error::$1"
  exit 1
}

version=$(tr -d '[:space:]' < version.txt) || stop "version.txt is missing."
[[ $version =~ ^[0-9]+\.[0-9]{1,3}\.[0-9]{1,3}$ ]] ||
  stop "version.txt: expected a version like 1.2.3, minor and patch up to 999, found '$version'."
tag=v$version
commit=$(git rev-parse HEAD)

case $2 in
  controller) files=("Luminance_$version.bin" "Luminance_${version}_full.bin") ;;
  client)     files=("Luminance-$version.apk") ;;
  *)          stop "There is no part '$2', only controller and client." ;;
esac

if [ "$GITHUB_REF_TYPE" = tag ] && [ "$GITHUB_REF_NAME" != "$tag" ]; then
  stop "The tag $GITHUB_REF_NAME does not fit version.txt, which says $version. \
Delete the tag, then push $tag or raise version.txt first."
fi

# The commit of the tag, or nothing if GitHub has no such tag. An annotated tag is listed twice; the
# second line, which ends in ^{}, names the commit.
tagged=$(git ls-remote origin "refs/tags/$tag" "refs/tags/$tag^{}" | tail -n 1 | cut -f 1)
if [ -n "$tagged" ] && [ "$tagged" != "$commit" ]; then
  stop "$tag exists already and belongs to commit ${tagged:0:7}, but this run is for ${commit:0:7}. \
Raise version.txt for a new release. To add a missing part to $tag, start this workflow from that tag."
fi

# A line with the tag if the release exists, followed by a line for each of its files.
release=$(gh api "repos/$GITHUB_REPOSITORY/releases" --paginate \
  --jq ".[] | select(.tag_name == \"$tag\" and (.draft | not)) | .tag_name, .assets[].name")
for file in "${files[@]}"; do
  if grep -qxF "$file" <<< "$release"; then
    stop "The release $tag has $file already, and a published file is never replaced. \
Raise version.txt for a new release."
  fi
done

if [ "$1" = check ]; then
  echo "Commit ${commit:0:7} may add ${files[*]} to the release $tag."
  echo "version=$version" >> "$GITHUB_OUTPUT"
  exit
fi

# In the template every paragraph is one line, because GitHub shows each line break of a release.
notes=$(sed "s|{version}|$version|g; s|{repository}|$GITHUB_REPOSITORY|g" \
  .github/scripts/release-notes.md)
cd "$3"
if [ -n "$release" ]; then
  gh release upload "$tag" "${files[@]}" --repo "$GITHUB_REPOSITORY"
else
  gh release create "$tag" "${files[@]}" --repo "$GITHUB_REPOSITORY" --target "$commit" \
    --title "Luminance $version" --notes "$notes" --generate-notes
fi
echo "::notice::Published ${files[*]}: https://github.com/$GITHUB_REPOSITORY/releases/tag/$tag"

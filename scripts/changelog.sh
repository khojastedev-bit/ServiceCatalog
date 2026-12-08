#!/usr/bin/env bash
# Release notes for a commit range, grouped by Conventional Commit type. Used as the tag annotation.
# Usage: scripts/changelog.sh <range>   e.g. v3.0.0..HEAD (or HEAD for the first release)
set -euo pipefail

range="${1:-HEAD}"
declare -A sections=()
order=(breaking feat fix perf refactor revert docs build ci test style chore other)
declare -A titles=(
  [breaking]="Breaking changes" [feat]="Features" [fix]="Fixes" [perf]="Performance" [refactor]="Refactoring"
  [revert]="Reverts" [docs]="Documentation" [build]="Build" [ci]="CI" [test]="Tests" [style]="Style"
  [chore]="Chores" [other]="Other"
)

while IFS= read -r -d $'\x1e' record; do
  record="${record#$'\n'}"
  hash="${record%%$'\x1f'*}"
  message="${record#*$'\x1f'}"
  subject="${message%%$'\n'*}"
  type=other
  if [[ "$subject" =~ ^([a-z]+)(\([^\)]*\))?(!)?:\ (.*)$ ]]; then
    type="${BASH_REMATCH[1]}"
    [ "$type" = doc ] && type=docs
    [ -n "${BASH_REMATCH[3]}" ] && type=breaking
  fi
  [[ "$message" =~ (^|$'\n')BREAKING[\ -]CHANGE: ]] && type=breaking
  [ -n "${titles[$type]:-}" ] || type=other
  sections[$type]+="- $subject (${hash:0:7})"$'\n'
done < <(git log --no-merges --format='%H%x1f%B%x1e' $range)

for type in "${order[@]}"; do
  [ -n "${sections[$type]:-}" ] || continue
  printf '%s\n%s\n' "${titles[$type]}" "${sections[$type]}"
done

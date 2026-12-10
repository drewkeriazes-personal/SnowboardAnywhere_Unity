#!/usr/bin/env bash
# pr-shepherd survey (FEAT-324, FEAT-326, FEAT-645). Lists every open PR in every repo of
# repos.sh (by default each repo where Drew has an open PR) with its mergeable state, failed checks,
# unanswered claude[bot] review items and worktree, waiting until GitHub has
# finished computing `mergeable` (it reads UNKNOWN for 20 s or more after each
# merge to main).
# Usage: bash survey.sh [tries] [seconds-between]   (default 6 x 20 s)
tries=${1:-6}
gap=${2:-20}
. "$(dirname "$0")/repos.sh"
q='.[] | [.number, .mergeable, (if .isDraft then "draft" else "-" end), .headRefName,
  ([.statusCheckRollup[]? | select(.conclusion=="FAILURE" or .conclusion=="TIMED_OUT") | .name] | unique | join(",") | if .=="" then "-" else . end)] | @tsv'
# One row per inline comment: id, the comment it replies to (0 for top level), author.
q_inline='.[] | [.id, (.in_reply_to_id // 0), .user.login] | @tsv'
# One row per issue comment: author type, then the summary's Blocking+Suggestions+Nits
# for a claude[bot] "## Review" comment, or -1 for any other comment.
q_summary='.[] | [.user.type, (if .user.login == "claude[bot]" and (.body | startswith("## Review"))
  then ([.body | scan("\\*\\*(?:Blocking|Suggestions|Nits):\\*\\* *([0-9]+)") | .[0] | tonumber] | add // 0)
  else -1 end)] | @tsv'

# Unanswered claude[bot] items on PR $2 of repo $1: each top-level inline comment
# with no reply from another author, plus 1 for the latest "## Review" summary when
# it has items and no human commented after it (one reply comment answers it all).
# Prints "?" when gh fails, so a broken count reads as unknown rather than clean.
review_count() {
  local inline summary a b
  # </dev/null: this runs inside a while-read loop, and gh must not eat its input.
  inline=$(gh api "repos/$1/pulls/$2/comments" --paginate -q "$q_inline" </dev/null 2>/dev/null) || { echo '?'; return; }
  summary=$(gh api "repos/$1/issues/$2/comments" --paginate -q "$q_summary" </dev/null 2>/dev/null) || { echo '?'; return; }
  a=$(printf '%s\n' "$inline" | awk -F'\t' '
    $2 == 0 && $3 == "claude[bot]" { top[$1] = 1 }
    $2 != 0 && $3 != "claude[bot]" { answered[$2] = 1 }
    END { n = 0; for (id in top) if (!(id in answered)) n++; print n }')
  # Comments come oldest first: a later review resets the state, a later human comment answers it.
  b=$(printf '%s\n' "$summary" | awk -F'\t' '
    NF < 2 { next }
    $2 >= 0 { pending = ($2 > 0); next }
    $1 != "Bot" { pending = 0 }
    END { print pending ? 1 : 0 }')
  echo $((a + b))
}

printf 'repo\tPR\tmergeable\tdraft\tbranch\tfailed\treview\tworktree\n'
any_unknown=0
while IFS='|' read -r tag repo path; do
  ok=0
  for i in $(seq 1 "$tries"); do
    if out=$(gh pr list -R "$repo" --state open --limit 100 \
          --json number,mergeable,isDraft,headRefName,statusCheckRollup -q "$q" 2>/dev/null); then ok=1; else ok=0; out=""; fi
    if [ "$ok" = 1 ] && ! printf '%s\n' "$out" | grep -q $'\tUNKNOWN\t'; then break; fi
    [ "$i" -lt "$tries" ] && sleep "$gap"
  done
  main=$(gh api "repos/$repo/commits/main" -q '.sha[0:7] + " " + (.commit.message | split("\n")[0])' 2>/dev/null)
  echo "# $tag $repo main: $main"
  [ "$ok" = 1 ] || { echo "# $tag: gh failed (check gh auth status)"; continue; }
  [ -z "$out" ] && { echo "# $tag: no open PRs"; continue; }
  # Worktree per branch, from that repo's own clone ("-" when this PC has none).
  wt=$(git -C "$path" worktree list --porcelain 2>/dev/null | awk '/^worktree /{p=substr($0,10)} /^branch /{sub("refs/heads/","",$2); print $2"\t"p}')
  while IFS=$'\t' read -r n m d b f; do
    w=$(printf '%s\n' "$wt" | awk -F'\t' -v b="$b" '$1==b{print $2; exit}')
    # An agent-team draft belongs to its office lead until it is marked ready: dispatch skips it.
    if [ "$d" = draft ] && [[ "$b" =~ ^issue-[0-9]+-office$ ]]; then
      d=office-draft r=-
    else
      r=$(review_count "$repo" "$n")
    fi
    printf '%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$tag" "$n" "$m" "$d" "$b" "$f" "$r" "${w:--}"
  done <<< "$out"
  printf '%s\n' "$out" | grep -q $'\tUNKNOWN\t' && any_unknown=1
done < <(repo_lines)
[ "$any_unknown" = 1 ] && echo "still UNKNOWN after $tries tries: treat those as needing an agent"
exit 0

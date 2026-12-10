# pr-shepherd repo list, sourced by watch.sh and survey.sh. One line per repo: tag|owner/repo|main checkout ("-" if
# none on this PC). Default: every repo with an open PR Drew authored (`gh search prs --author @me`), so a new repo
# needs no edit here. SHEPHERD_REPOS="tag|owner/repo|path;..." overrides it (tests, or to watch only some repos).
KNOWN_REPOS="SA|drewkeriazes-personal/SnowboardAnywhere|C:/Users/Drew/git/SnowboardAnywhere
UN|drewkeriazes-personal/SnowboardAnywhere_Unity|C:/Users/Drew/Projects/SA_Unity/SnowboardAnywhere_Unity
MP|drewkeriazes-personal/MapPacker-SnowboardAnywhere|C:/Users/Drew/git/MapPacker-SnowboardAnywhere
RL|drewkeriazes/releases|C:/Users/Drew/git/releases"

# One line for a repo: its KNOWN_REPOS entry, else its name as the tag and ~/git/<name> if that clone exists.
repo_line() {
  local hit name
  hit=$(printf '%s\n' "$KNOWN_REPOS" | awk -F'|' -v r="$1" '$2 == r { print; exit }')
  if [ -n "$hit" ]; then printf '%s\n' "$hit"; return; fi
  name=${1#*/}
  if [ -d "$HOME/git/$name/.git" ]; then printf '%s|%s|%s\n' "$name" "$1" "$HOME/git/$name"
  else printf '%s|%s|-\n' "$name" "$1"; fi
}

repo_lines() {
  if [ -n "$SHEPHERD_REPOS" ]; then printf '%s\n' "$SHEPHERD_REPOS" | tr ';' '\n' | sed '/^$/d'; return; fi
  local repos
  # </dev/null: callers read repo_lines in a while-read loop, and gh must not eat its input.
  if repos=$(gh search prs --author @me --state open --limit 200 --json repository \
      -q '.[].repository.nameWithOwner' </dev/null 2>/dev/null); then
    printf '%s\n' "$repos" | sed '/^$/d' | sort -u | while read -r r; do repo_line "$r"; done
  else
    echo "# gh search failed; watching the known repos" >&2
    printf '%s\n' "$KNOWN_REPOS"
  fi
}

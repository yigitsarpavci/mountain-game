#!/bin/zsh
# ski side views: skishot.sh "secs,throttle,angle" ... -> devir/goruntuler/ski-N.png (play must be running)
cd "$(dirname "$0")/.."
U=~/.unity/bin/unity; P="$PWD"; n=0
for a in "$@"; do n=$((n+1)); $U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.SkiSide --args "[$a]" --timeout 120 --format json | grep -o '"result":"[^"]*"\|"error":"[^"]\{0,200\}'; $U --no-banner command --project-path "$P" capture game_view --width 960 --height 540 --output-path "$P/devir/goruntuler/ski-$n.png" >/dev/null; $U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.Release >/dev/null; done

#!/bin/zsh
# Opens this project in Unity if it isn't open, and waits until it answers. Fails instead of hanging.
cd "$(dirname "$0")/.."
U=~/.unity/bin/unity
if ! pgrep -f "Unity.app/Contents/MacOS/Unity.*mountain-game" >/dev/null; then
  echo "Unity is not running: opening it"
  $U --no-banner open "$PWD" >/dev/null 2>&1
fi
$U --no-banner status --until-ready --project-path "$PWD" --timeout 420 | grep -q ready || { echo "UNITY NOT READY"; exit 1; }

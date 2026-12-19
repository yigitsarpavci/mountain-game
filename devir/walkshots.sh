#!/bin/zsh
# side-view walk frames: walkshots.sh <Map> seconds...
cd "$(dirname "$0")/.."
U=~/.unity/bin/unity; P="$PWD"; map=$1; shift
$U --no-banner command --project-path "$P" script eval 'UnityEditor.EditorApplication.isPaused=false; return "x";' >/dev/null 2>&1
$U --no-banner command --project-path "$P" editor.playmode stop >/dev/null 2>&1; $U --no-banner status --until-ready --project-path "$P" --timeout 200 >/dev/null
$U --no-banner command --project-path "$P" script eval "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"Assets/Game/$map.unity\"); return \"ok\";" >/dev/null
$U --no-banner command --project-path "$P" editor.playmode start >/dev/null; $U --no-banner status --until-ready --project-path "$P" --timeout 200 >/dev/null; sleep 3
for s in "$@"; do $U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.WalkSide --args "[$s]" --timeout 120 --format json | grep -o '"result":"[^"]*"\|"error":"[^"]\{0,200\}'; $U --no-banner command --project-path "$P" capture game_view --width 960 --height 540 --output-path "$P/devir/goruntuler/walk-$s.png" >/dev/null; $U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.Release >/dev/null; done

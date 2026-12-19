#!/bin/zsh
# walk film strip: strip.sh <Map> me|crowd [gap] -> devir/goruntuler/strip-<who>.png
cd "$(dirname "$0")/.."
U=~/.unity/bin/unity; P="$PWD"; map=$1; who=$2; gap=${3:-0.08}
$U --no-banner command --project-path "$P" script eval 'UnityEditor.EditorApplication.isPaused=false; return "x";' >/dev/null 2>&1
$U --no-banner command --project-path "$P" editor.playmode stop >/dev/null 2>&1; $U --no-banner status --until-ready --project-path "$P" --timeout 200 >/dev/null
$U --no-banner command --project-path "$P" script eval "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"Assets/Game/$map.unity\"); return \"ok\";" >/dev/null
$U --no-banner command --project-path "$P" editor.playmode start >/dev/null; $U --no-banner status --until-ready --project-path "$P" --timeout 200 >/dev/null; sleep 3
$U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.WalkStrip --args "[\"$who\",$gap,\"$P/devir/goruntuler/strip-$who.png\"]" --timeout 120 --format json | grep -o '"result":"[^"]*"\|"error":"[^"]\{0,200\}'

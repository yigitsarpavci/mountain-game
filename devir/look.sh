#!/bin/zsh
# look.sh <Map> name "[right,up,back,lookUp]" ...  (pairs) : still views around the rider in the village
cd "$(dirname "$0")/.."
U=~/.unity/bin/unity; P="$PWD"; map=$1; shift
$U --no-banner command --project-path "$P" script eval 'UnityEditor.EditorApplication.isPaused=false; return "x";' >/dev/null 2>&1
$U --no-banner command --project-path "$P" editor.playmode stop >/dev/null 2>&1; $U --no-banner status --until-ready --project-path "$P" --timeout 200 >/dev/null
$U --no-banner command --project-path "$P" script eval "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"Assets/Game/$map.unity\"); return \"ok\";" >/dev/null
$U --no-banner command --project-path "$P" editor.playmode start >/dev/null; $U --no-banner status --until-ready --project-path "$P" --timeout 200 >/dev/null; sleep 3
while [[ $# -ge 2 ]]; do name=$1; args=$2; shift 2
$U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.Look --args "$args" --timeout 120 --format json | grep -o '"error":"[^"]\{0,200\}'
$U --no-banner command --project-path "$P" capture game_view --width 1280 --height 720 --output-path "$P/devir/goruntuler/look-$name.png" >/dev/null
$U --no-banner command --project-path "$P" script run --file Tools/PlayTests/Whole/Checks.cs --entry Checks.Release >/dev/null; done

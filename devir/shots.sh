#!/bin/zsh
# usage: shots.sh <Map> kind...   (captures into devir/goruntuler/<Map>-kind.png; Screenshots/ holds only the README pictures)
cd "$(dirname "$0")/.."
devir/unity.sh || exit 1
U=~/.unity/bin/unity
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null 2>&1
$U --no-banner status --until-ready --project-path "$PWD" --timeout 200 >/dev/null
$U --no-banner command --project-path "$PWD" script eval "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"Assets/Game/$1.unity\"); return \"opened\";" >/dev/null
$U --no-banner command --project-path "$PWD" editor.playmode start >/dev/null
$U --no-banner status --until-ready --project-path "$PWD" --timeout 200 >/dev/null
map=$1; shift
for k in "$@"; do $U --no-banner command --project-path "$PWD" script run --file Tools/PlayTests/Whole/Shots.cs --entry Shots.Take --args "[\"$k\"]" --timeout 120 --format json | grep -o '"result":"[^"]*"\|"error":"[^"]\{0,200\}'; $U --no-banner command --project-path "$PWD" capture game_view --width 1280 --height 720 --output-path "$PWD/devir/goruntuler/$map-$k.png" >/dev/null; done
$U --no-banner command --project-path "$PWD" script run --file Tools/PlayTests/Whole/Shots.cs --entry Shots.Take --args '["done"]' --timeout 60 >/dev/null
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null

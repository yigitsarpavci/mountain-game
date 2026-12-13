#!/bin/zsh
# usage: devir/perf.sh <Zirve|Bansko>
cd "$(dirname "$0")/.."
devir/unity.sh || exit 1
U=~/.unity/bin/unity
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null 2>&1
$U --no-banner status --until-ready --project-path "$PWD" --timeout 200 >/dev/null
$U --no-banner command --project-path "$PWD" script eval "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"Assets/Game/$1.unity\"); return \"opened\";" >/dev/null
$U --no-banner command --project-path "$PWD" editor.playmode start >/dev/null
$U --no-banner status --until-ready --project-path "$PWD" --timeout 200 >/dev/null
$U --no-banner command --project-path "$PWD" script run --file Tools/PlayTests/Perf.cs --entry Perf.Run --timeout 200 --format json | python3 -c 'import sys,json; d=json.loads(sys.stdin.read()); print(d.get("result") or str(d)[:900])'
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null

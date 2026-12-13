#!/bin/zsh
# compile only: stop play, refresh, recompile, report errors
cd "$(dirname "$0")/.."
U=~/.unity/bin/unity
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null 2>&1
$U --no-banner status --until-ready --project-path "$PWD" --timeout 300 >/dev/null 2>&1
$U --no-banner command --project-path "$PWD" script eval 'UnityEditor.AssetDatabase.Refresh(); return "r";' >/dev/null 2>&1
for t in 1 2 3; do out=$($U --no-banner recompile "$PWD" --timeout 300 2>&1); [[ "$out" == *"No Pipeline"* || "$out" == *"closed the connection"* ]] && { sleep 3; continue; }; break; done
$U --no-banner status --until-ready --project-path "$PWD" --timeout 300 >/dev/null 2>&1
echo "$out" | grep -E "error" | grep -v "^warning" | head -15
f=$($U --no-banner command --project-path "$PWD" script eval 'return "failed=" + UnityEditor.EditorUtility.scriptCompilationFailed;' 2>&1); echo "$f"

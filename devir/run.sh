#!/bin/zsh
# compile, (re)build both maps, run EditMode tests; each step waits for the Editor and retries
cd "$(dirname "$0")/.."
devir/unity.sh || exit 1
U=~/.unity/bin/unity
S=devir
ready() { $U --no-banner status --until-ready --project-path "$PWD" --timeout 300 >/dev/null 2>&1; }
ready
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null 2>&1
$U --no-banner command --project-path "$PWD" script eval 'UnityEditor.AssetDatabase.Refresh(); return "refreshed";' >/dev/null 2>&1
for try in 1 2 3 4; do
  ready
  out=$($U --no-banner recompile "$PWD" --timeout 300 2>&1); code=$?
  [[ "$out" == *"No Pipeline instance"* || "$out" == *"closed the connection"* ]] && continue
  echo "$out" | grep -E 'error|exit' | head -20
  [[ $code != 0 ]] && exit 1
  break
done
ready
failed=$($U --no-banner command --project-path "$PWD" script eval 'return "failed=" + UnityEditor.EditorUtility.scriptCompilationFailed;' 2>&1)
if [[ "$failed" == *"failed=True"* ]]; then echo "COMPILE FAILED"; tail -c 300000 Logs/Editor.log | grep -aE "error CS[0-9]{4}" | sort -u | tail -15; exit 1; fi
if [[ "$1" != "nobuild" ]]; then
  ready
  $U --no-banner command --project-path "$PWD" editor invoke_menu --path "Mountain/Build All Maps" --timeout 1500 >/dev/null; echo "build $?"
  ready
  $U --no-banner command --project-path "$PWD" console get -- --level error --format json | python3 -c 'import sys,re; t=sys.stdin.read(); f=re.findall(r"(\d+),[^{}]{0,120}?((?:Bansko|Zirve)[^\\\"]{0,90}lost their mesh[^\\\"]{0,120})",t); print("latest mesh errors:", f[-2:])' 
fi
for try in 1 2 3; do
  ready
  $U --no-banner command --project-path "$PWD" test run --mode editor --timeout 2700 --format json > devir/tests.json 2>&1
  grep -qE 'closed the connection|No Pipeline instance' devir/tests.json || break
done
python3 devir/failed.py devir/tests.json

#!/bin/zsh
# usage: play.sh <Zirve|Bansko> entry...
cd "$(dirname "$0")/.."
devir/unity.sh || exit 1
U=~/.unity/bin/unity
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null 2>&1
$U --no-banner status --until-ready --project-path "$PWD" --timeout 200 >/dev/null
$U --no-banner command --project-path "$PWD" script eval "UnityEditor.SceneManagement.EditorSceneManager.OpenScene(\"Assets/Game/$1.unity\"); return \"opened $1\";"
CUR=$($U --no-banner command --project-path "$PWD" console status | grep -E '^cursor' | awk '{print $2}')
$U --no-banner command --project-path "$PWD" editor.playmode start >/dev/null
$U --no-banner status --until-ready --project-path "$PWD" --timeout 200 >/dev/null
shift
for t in "$@"; do echo "== $t"; $U --no-banner command --project-path "$PWD" script run --file Tools/PlayTests/FullGame.cs --entry FullGame.$t --timeout 560 --format json | python3 -c 'import sys,json; d=json.loads(sys.stdin.read()); print(d.get("result") or str(d.get("error") or d.get("errors"))[:900])'; done
$U --no-banner command --project-path "$PWD" console get -- --since $CUR --level error --format json | python3 -c '
import sys,re,collections
t=sys.stdin.read()
found=re.findall(r"\"message\":\s*\"((?:[^\"\\\\]|\\\\.)*)\".*?\"stackTrace\":\s*\"((?:[^\"\\\\]|\\\\.)*)\"",t,re.S)
c=collections.Counter((m[:160],s.split("\\n")[0][:160]) for m,s in found)
print("console errors:",sum(c.values()))
for (m,s),n in c.most_common(5): print(" ",n,m,"|",s)'
$U --no-banner command --project-path "$PWD" editor.playmode stop >/dev/null

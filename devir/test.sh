#!/bin/zsh
# t.sh Filter... : EditMode tests per filter; counts, and only the failures' messages
for f in "$@"; do ~/.unity/bin/unity --no-banner command --project-path "$PWD" test run --mode editor --filter $f --timeout 200 --format json > /tmp/t.$$ 2>&1
python3 -I - "$f" /tmp/t.$$ <<'P'
import sys,re
t=open(sys.argv[2]).read().replace('\\"','"')
print(sys.argv[1],'passed',t.count('"status":"Passed"'),'failed',t.count('"status":"Failed"'))
for m in re.finditer(r'"fullName":"([^"]*)","status":"Failed".{0,60}?"message":"?(.{0,420})',t): print('  FAIL',m[1],'|',m[2][:420])
P
rm -f /tmp/t.$$; done

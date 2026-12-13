import re,sys
t=open(sys.argv[1]).read()
import collections
print(collections.Counter(re.findall(r'"status": ?"(\w+)"',t)))
found=re.findall(r'\{"fullName":"([^"]+)","status":"Failed".*?"message":"((?:[^"\\]|\\.)*)"',t)
for n,m in found[:25]: print(n.replace('Mountain.Tests.',''), '::', m.replace('\\n',' ')[:170])
if not found and 'Passed' not in t: print(t[:1200])

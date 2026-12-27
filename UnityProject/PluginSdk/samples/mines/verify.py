import sys,json,pathlib,subprocess,uuid,collections
p=pathlib.Path(sys.argv[1])
core=p/'So1MateCore.exe'
out=collections.Counter()
last=-1
trace=[]
run=0
basic=['preset:happy','preset:sad','preset:surprised','preset:relaxed','preset:angry']
def check_comments():
 # Never access credentials in these tests. All cases must be dismissed before provider I/O.
 rid=uuid.uuid4().hex
 board=dict(round=rid,game="mines",cells="?"*25,state="playing",revision=0)
 def decide(text,age=0,**options):
  args=dict(board=board,target=12,comments=[dict(id="one",text=text,age=age)],profile=dict(enabled=True),**options)
  proc=subprocess.run([core,"--arcade-chat-v1"],input=json.dumps(args)+"\n",text=True,encoding="utf8",capture_output=True,check=True)
  r=json.loads(proc.stdout)
  assert r["round"]==rid and r["revision"]==0 and "index" not in r and "text" not in r
  return r["mode"]
 assert decide("哈哈哈哈")=="skip"
 assert decide("你在看什么",age=40)=="skip"
 assert decide("你在看什么",trace=[dict(kind="audience",quote="你在看什么")])=="skip"
 assert decide("你在看什么",silent=True)=="skip"
 assert decide("你在看什么",sinceComment=3)=="later"
 assert decide("你在看什么",lastCommentRevision=0)=="later"
check_comments()
for j in range(int(sys.argv[2])):
 with subprocess.Popen([p/'So1MateMines.exe'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True,encoding='utf8') as g:
  rid=uuid.uuid4().hex
  def play(op,r,i):
   g.stdin.write(json.dumps(dict(version=1,op=op,round=rid,revision=r,index=i))+'\n');g.stdin.flush()
   return json.loads(g.stdout.readline())
  b=play('start',0,-1)
  marked=set()
  peak=0
  # Alternately run with all authored cues and a minimal imported avatar.
  skills=basic if j%2 else None
  while True:
   result=subprocess.run([core,'--arcade-v1'],input=json.dumps(dict(board=b,acting=1,marked=list(marked),previousStart=last,trace=trace[-192:],peakRisk=peak,faces=skills))+'\n',capture_output=True,check=True,text=True,encoding='utf8')
   lines=result.stdout.splitlines()
   d=json.loads(lines[-1])
   if b['state']=='playing':
    assert len(lines)==2 and lines[0].startswith('@so1-progress ')
    cue=json.loads(lines[0].split(' ',1)[1])
    assert cue['round']==rid and cue['revision']==b['revision']
    assert set(cue['marks'])==set(d['flags'])-marked
    marked.update(cue['marks'])
    assert all(b['cells'][i]=='?' for i in marked)
    assert d['index'] not in marked
    assert 1.25 <= d['delay'] <= 8
    if d['reason']=='risk':assert d['delay']>=5
    assert (d['impact']=='startled')==(d['risk']>0)==(cue['beat']=='weigh')==(d['hesitate']>0)
    if not b['revision']:
     assert last!=d['index']
     last=d['index']
   else:
    assert len(lines)==1 and d['celebrate']==(b['state']=='won')
   assert d['round']==rid and d['revision']==b['revision']
   out[d['reason']]+=1
   assert d['previousRun']==run
   if b['state']=='won':run=max(0,run)+1
   if b['state']=='lost':run=min(0,run)-1
   assert d['run']==run
   peak=max(peak,d['risk'])
   if d['reason']!='deduced':
    assert d['gesture'] and d['gesture'] not in [h['gesture'] for h in trace[-2:]]
    assert d['face'] and (skills is None or d['face'] in skills)
    assert 0<d['intensity']<=1.2
    trace.append(dict(round=rid,kind=d['reason'],gesture=d['gesture'],face=d['face'],risk=peak,steps=b['revision']))
   else:
    assert not d['gesture'] and not d['text']
   if b['state']!='playing':
    assert d['index']==-1 and (d['impact']=='startled')==(b['state']=='lost')
    assert 'error' in play('open',b['revision'],0)
    break
   assert not set('!*')&set(b['cells']) and b['cells'][d['index']]=='?'
   r=b['revision']
   b=play('open',r,d['index'])
   assert b['revision']==r+1
   assert b['state']!='lost' or d['risk']>0
   assert r or b['cells'][d['index']]=='0'
   if b['state']=='playing':
    assert 'error' in play('open',r,b['cells'].index('?'))
    assert 'error' in play('open',r+1,d['index'])
    assert 'error' in play('open',r+1,26)
   assert all(b['cells'][k] in '?*' for k in d['flags'])
  g.stdin.close()
 print(j+1,out,flush=True)
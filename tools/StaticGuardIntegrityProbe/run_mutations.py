#!/usr/bin/env python3
"""Behavioral mutation controls for guard fixes; never edits production files."""
import re,types
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
MEM=ROOT/'tools/cs_member_model.py';STATIC=ROOT/'tools/static_checks.py';CENSUS=ROOT/'tools/mirrors/mirror_r282u.py'
DEVICE=(ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs').read_text(encoding='utf-8-sig')
TYPES='class Input { public Output Decode(){return null;} } class Output { public int Error; } '
def load(path,old,new):
 text=path.read_text(encoding='utf-8-sig')
 if text.count(old)!=1:raise RuntimeError(path.name+': missing or ambiguous mutant anchor')
 mod=types.ModuleType('isolated_mutant');mod.__file__=str(path)
 exec(compile(text.replace(old,new,1),str(path),'exec'),mod.__dict__)
 return mod

def found(mod,source):return sorted((t,n) for _,_,t,n in mod.member_access_problems({'fixture.cs':source}))
def main():
 cases=[
 ('infer-constructor-instead-of-result', MEM,
  'inferred = _new_expression_type(type_name, m.end() - 1)', 'inferred = type_name',
  lambda m:found(m,TYPES+'class Test { void M(){ var x = new Input().Decode(); int y = x.Error; } }') != []),
 ('preserve-old-chain-type', MEM,
  'next_type = _resolve_member_project_type(model, rm_cache, cur, member)', 'next_type = cur',
  lambda m:found(m,TYPES+'class Test { void M(){ var x = new Input().Decode(); int y = x.Error; } }') != []),
 ('stop-checking-constructors', MEM,
  'if inferred is not None and scope is not None:', 'if False and inferred is not None and scope is not None:',
  lambda m:found(m,TYPES+'class Test { void M(){ var x = new Input(); x.Missing(); } }') != [('Input','Missing')]),
 ('forget-foreach-delegates', MEM,
  'if any(fn_c == v and lo <= cm_hit.start() <= hi for v, lo, hi in foreach_scopes):',
  'if False:',
  lambda m:found(m,'using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) { observer(1); } } }') != []),
 ('foreach-leaks-across-methods',MEM,
  'if any(fn_c == v and lo <= cm_hit.start() <= hi for v, lo, hi in foreach_scopes):',
  'if any(fn_c == v for v, lo, hi in foreach_scopes):',
  lambda m:found(m,'using System; class Test { void A(Action<int>[] a) { foreach (Action<int> observer in a) { observer(1); } } void B() { observer(2); } }') != [('Test','observer')]),
 ('foreach-try-leaks',MEM,
  'end = _statement_end(body_fg, start)',
  'end = body_fg.find(";", start)',
  lambda m:found(m,'using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) try { observer(1); } catch(Exception) { observer(2); } observer(3); } }') != [('Test','observer')]),
 ('ignore-interface-contract',STATIC,
  'if contract is None or len(re.findall(r"\\b" + signature + r"\\s*;", contract)) != 1:', 'if False:',
  lambda m:not m.r55_datagram_event_problems(DEVICE.replace('event Action<byte[], int> DatagramReceived;','event Action<byte[]> DatagramReceived;',1))),
 ('ignore-implementation-contract',STATIC,
  'events = list(re.finditer(r"\\bpublic\\s+" + signature + r"\\s*([;{])", impl))',
  'events = list(re.finditer(r"\\bpublic\\s+event\\s+Action\\s*<[^>]*>\\s+DatagramReceived\\s*([;{])", impl))',
  lambda m:not m.r55_datagram_event_problems(DEVICE.replace('public event Action<byte[], int> DatagramReceived','public event Action<byte[]> DatagramReceived',1))),
 ('ignore-custom-accessors',STATIC,
  'if not re.search(r"\\badd\\s*\\{", event_body) or not re.search(r"\\bremove\\s*\\{", event_body):','if False:',
  lambda m:not m.r55_datagram_event_problems(DEVICE.replace('remove { lock (_datagramHandlerGate) { _datagramHandlers -= value; RefreshHandlers(); } }','/* missing */',1))),
 ('empty-word-index',CENSUS,
  'return Counter(m.group(0) for m in re.finditer(r"\\b\\w+\\b", text))','return Counter()',
  lambda m:m.word_counts('word word other').get('word',0)!=2),
 ]
 for name,path,old,new,witness in cases:
  mutant=load(path,old,new)
  try:caught=witness(mutant)
  except Exception as e:raise RuntimeError(name+': mutant crashed; not a named behavioral catch: '+str(e))
  if not caught:raise RuntimeError(name+': mutant was not detected')
  print('CAUGHT:',name,flush=True)
 print('STATIC GUARD MUTATIONS: %d/%d behavioral failures caught'% (len(cases),len(cases)))
if __name__=='__main__':main()

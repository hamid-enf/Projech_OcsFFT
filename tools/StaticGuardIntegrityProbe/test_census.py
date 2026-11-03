#!/usr/bin/env python3
"""Census optimizer equivalence and synthetic negative controls."""
import importlib.util,re,sys,tempfile,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('r282u',ROOT/'tools/mirrors/mirror_r282u.py')
census=importlib.util.module_from_spec(spec);spec.loader.exec_module(census)

class CensusTests(unittest.TestCase):
 def test_word_index_matches_legacy_regex_on_real_cs_and_xaml(self):
  for text,wordmap in ((census.ALL_CS,census.ALL_CS_WORDS),(census.ALL_XAML,census.ALL_XAML_WORDS)):
   names=sorted(wordmap)
   # Dispersed corpus names: a broad, reproducible sample without quadratic
   # construction of all possible reference counts.
   sample=names[::max(1,len(names)//100)][:100]+['__not_present_503','_gate','DatagramReceived']
   for name in sample:
    self.assertEqual(census.occurrences(name,text),len(re.findall(r'\b%s\b'%re.escape(name),text)),name)
 def test_synthetic_boundaries_and_nonword_fallback(self):
  text='A A_1 A1 _A A-test β β2 naïve name.with.dot name with dot'
  counts=census.word_counts(text)
  for name in ('A','A_1','A1','_A','A-test','β','β2','naïve','name.with.dot','missing'):
   expected=len(re.findall(r'\b%s\b'%re.escape(name),text))
   if re.fullmatch(r'\w+',name):self.assertEqual(counts.get(name,0),expected)
   self.assertEqual(census.occurrences(name,text),expected)
 def test_census_finds_real_dead_shapes_and_ignores_live_names(self):
  with tempfile.TemporaryDirectory() as td:
   stem=str(Path(td)/'Sample');cs=stem+'.xaml.cs';xaml=stem+'.xaml'
   Path(cs).write_text('fixture');Path(xaml).write_text('fixture')
   source='''
class Sample {
 private void DeadR503() { }
 private void LiveR503() { }
 private void ViaMarkupR503() { }
 private void ConsumerR503() { LiveR503(); var x = _readR503; var c = AliveR503; if (_neverR503) { } _armedR503 = true; if (_armedR503) { } _writeR503 = 1; }
 private int _readR503 = 0;
 private int _writeR503 = 0;
 private bool _neverR503 = false;
 private bool _armedR503 = false;
 // DeadR503 is not a real call merely because the comment names it.
 string text = "DeadR503";
}
'''
   markup='<Grid x:Name="GhostR503" x:Name="AliveR503" Click="ViaMarkupR503" />'
   names=('DOMAINS','CS_STRIPPED','XAML_TEXT','ALL_CS','ALL_XAML','ALL_CS_WORDS','ALL_XAML_WORDS')
   saved={n:getattr(census,n) for n in names}
   try:
    census.DOMAINS=[('Fake',stem)];census.CS_STRIPPED={cs:census.strip_cs(source)};census.XAML_TEXT={xaml:markup}
    census.ALL_CS=census.CS_STRIPPED[cs];census.ALL_XAML=markup
    census.ALL_CS_WORDS=census.word_counts(census.ALL_CS);census.ALL_XAML_WORDS=census.word_counts(markup)
    findings,_=census.census();keys={(f['kind'],f['name']) for f in findings}
    for key in [('M','DeadR503'),('F','_writeR503'),('B','_neverR503'),('U','GhostR503')]:self.assertIn(key,keys)
    for key in [('M','LiveR503'),('M','ViaMarkupR503'),('F','_readR503'),('B','_armedR503'),('U','AliveR503')]:self.assertNotIn(key,keys)
   finally:
    for n,v in saved.items():setattr(census,n,v)
if __name__=='__main__':unittest.main(verbosity=2)

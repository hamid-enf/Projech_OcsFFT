#!/usr/bin/env python3
"""Targeted regression of compiler-guard scope and constructor-chain typing.

Synthetic snippets are checked against known C# result types; the suite checks
both quiet legal syntax and detection of misspelled members/calls.
"""
import sys,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools'))
import cs_member_model as m

def found(s):return sorted((t,member) for _,_,t,member in m.member_access_problems({'test.cs':s}))

TYPES='''
class Input { public Output Decode() { return null; } public Input Identity() { return this; } }
class Output { public int Error; public Sub Nested {get{return null;}} }
class Sub { public int Good; }
'''
class MemberTests(unittest.TestCase):
 def test_constructor_chain_uses_actual_result(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input().Decode(); int y = x.Error; } }'),[])
 def test_returned_type_still_catches_missing_member(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input().Decode(); int y = x.Missing; } }'),[('Output','Missing')])
 def test_chained_project_property_resolves(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input().Decode().Nested; int y = x.Good; } }'),[])
 def test_chained_project_property_catches_error(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input().Decode().Nested; int y = x.Missing; } }'),[('Sub','Missing')])
 def test_constructor_without_chain_still_detects_error(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input(); x.Missing(); } }'),[('Input','Missing')])
 def test_constructor_initializer_still_catches_error(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Output { Error = 1 }; int y = x.Missing; } }'),[('Output','Missing')])
 def test_initializer_followed_by_call_uses_return_type(self):
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input { }.Decode(); int y = x.Error; } }'),[])
  self.assertEqual(found(TYPES+'class Test { void M(){ var x = new Input { }.Decode(); int y = x.Missing; } }'),[('Output','Missing')])
 def test_unknown_external_result_is_not_assumed_constructor_type(self):
  s='class Input { public string Decode(){return "";} } class Test { void M(){ var x = new Input().Decode(); int y = x.Length; } }'
  self.assertEqual(found(s),[])
 def test_foreach_delegate_is_callable(self):
  s='''using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) { try { observer(1); } catch {} } } }'''
  self.assertEqual(found(s),[])
 def test_similar_undefined_call_still_caught(self):
  s='''using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) { observer(1); missing(2); } } }'''
  self.assertEqual(found(s),[('Test','missing')])
 def test_foreach_variable_does_not_leak_to_other_method(self):
  s="using System; class Test { void A(Action<int>[] a) { foreach (Action<int> observer in a) { observer(1); } } void B() { observer(2); } }"
  self.assertEqual(found(s),[('Test','observer')])
 def test_single_statement_foreach_has_bounded_scope(self):
  s="using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) observer(1); missing(2); } }"
  self.assertEqual(found(s),[('Test','missing')])
 def test_foreach_if_else_scope_and_post_statement_error(self):
  s="using System; class Test { void M(Action<int>[] a, bool flag) { foreach (Action<int> observer in a) if (flag) observer(1); else observer(2); observer(3); } }"
  self.assertEqual(found(s),[('Test','observer')])
 def test_foreach_nested_for_statement(self):
  s="using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) for(int i=0;i<2;i++) observer(i); } }"
  self.assertEqual(found(s),[])
 def test_foreach_try_scope_does_not_include_next_statement(self):
  s="using System; class Test { void M(Action<int>[] a) { foreach (Action<int> observer in a) try { observer(1); } catch (Exception) { observer(2); } observer(3); } }"
  self.assertEqual(found(s),[('Test','observer')])
 def test_foreach_do_while_scope_does_not_include_next_statement(self):
  s="using System; class Test { void M(Action<int>[] a, bool flag) { foreach (Action<int> observer in a) do { observer(1); } while(flag); observer(3); } }"
  self.assertEqual(found(s),[('Test','observer')])
 def test_foreach_nested_generic_delegate(self):
  s='''using System; using System.Collections.Generic; class Test { void M(Action<List<int>>[] a) { foreach (Action<List<int>> observer in a) { observer(null); } } }'''
  self.assertEqual(found(s),[])
if __name__=='__main__':unittest.main(verbosity=2)

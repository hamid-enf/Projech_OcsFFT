#!/usr/bin/env python3
"""Guard the length-carrying event: actual source, fake regressions and negatives."""
import sys,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools'))
import static_checks
SRC=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
class EventTests(unittest.TestCase):
 @classmethod
 def setUpClass(c):c.s=SRC.read_text(encoding='utf-8-sig')
 def check_mutant(self,old,new):
  self.assertEqual(self.s.count(old),1)
  self.assertTrue(static_checks.r55_datagram_event_problems(self.s.replace(old,new,1)))
 def test_current_custom_event(self):self.assertEqual(static_checks.r55_datagram_event_problems(self.s),[])
 def test_previous_field_event_also_valid(self):
  a='''public event Action<byte[], int> DatagramReceived
        {
            add { lock (_datagramHandlerGate) { _datagramHandlers += value; RefreshHandlers(); } }
            remove { lock (_datagramHandlerGate) { _datagramHandlers -= value; RefreshHandlers(); } }
        }'''
  self.assertEqual(self.s.count(a),1)
  self.assertEqual(static_checks.r55_datagram_event_problems(self.s.replace(a,'public event Action<byte[], int> DatagramReceived;',1)),[])
 def test_missing_interface(self):self.check_mutant('event Action<byte[], int> DatagramReceived;','event Action<byte[]> DatagramReceived;')
 def test_wrong_class_type(self):self.check_mutant('public event Action<byte[], int> DatagramReceived','public event Action<byte[]> DatagramReceived')
 def test_missing_remove_accessor(self):self.check_mutant('remove { lock (_datagramHandlerGate) { _datagramHandlers -= value; RefreshHandlers(); } }','/* remove accessor intentionally absent */')
 def test_missing_add_accessor(self):self.check_mutant('add { lock (_datagramHandlerGate) { _datagramHandlers += value; RefreshHandlers(); } }','/* add accessor intentionally absent */')
 def test_comment_cannot_replace_interface(self):self.check_mutant('event Action<byte[], int> DatagramReceived;','// event Action<byte[], int> DatagramReceived;')
 def test_wrong_class(self):self.check_mutant('public sealed class UdpDatagramSource :','public sealed class OldSource :')
if __name__=='__main__':unittest.main(verbosity=2)

#!/usr/bin/env python3
"""Regression controls for three static failures, not a compiler or board test."""
import sys,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT))
from tools import static_checks as checks
class StaticRegressionTests(unittest.TestCase):
    def type_issues(self, source):
        with tempfile.TemporaryDirectory(prefix='mashup-guard-') as d:
            path=Path(d)/'Fixture.cs';path.write_text(source)
            with patch.object(checks,'iter_files',return_value=[str(path)]):return checks.check_type_mashups()
    def mean_issues(self, source):
        with tempfile.TemporaryDirectory(prefix='mean-guard-') as d:
            path=Path(d)/'Fixture.cs';path.write_text(source)
            with patch.object(checks,'iter_files',return_value=[str(path)]):return checks.check_mean_locals_divided()
    def safe_issues(self, source):
        real=checks.read_text;path=Path('/synthetic-unsafe/Fixture.cs')
        def overlay(p):return source.encode() if Path(p)==path else real(p)
        with patch.object(checks.os,'walk',return_value=[(str(path.parent),[],[path.name])]),patch.object(checks,'read_text',side_effect=overlay):
            return checks.check_r282at_b31_the_autopsy()
    def test_framework_io_decl_is_not_mashup_with_import(self):
        s='using System.IO; class InvalidHexPrefixSpecial{} class RefusedFrameException{} class T { void M(){ InvalidDataException ex = null; } }'
        self.assertFalse(any('InvalidDataException' in p for p in self.type_issues(s)))
    def test_missing_io_import_is_not_blanket_exempt(self):
        s='class InvalidHexPrefixSpecial{} class RefusedFrameException{} class T { void M(){ InvalidDataException ex = null; } }'
        self.assertTrue(any('InvalidDataException' in p for p in self.type_issues(s)))
    def test_import_inside_comment_is_not_an_import(self):
        s='// using System.IO;\nclass InvalidHexPrefixSpecial{} class RefusedFrameException{} class T { void M(){ InvalidDataException ex = null; } }'
        self.assertTrue(any('InvalidDataException' in p for p in self.type_issues(s)))
    def test_other_repo_mashup_is_still_detected(self):
        s='using System.IO; class DualChannelSource{} class SignalRecipe{} class T { void M(){ DualChannelRecipe bad = null; } }'
        self.assertTrue(any('DualChannelRecipe' in p for p in self.type_issues(s)))
    def test_incremental_mean_is_already_divided(self):
        s='class T { void M(){ double refinedMean = 0; refinedMean += (value - refinedMean) / count; if (refinedMean > 2) {} } }'
        self.assertEqual([],self.mean_issues(s))
    def test_raw_sum_is_still_detected(self):
        s='class T { void M(){ double ridgeMean=0; ridgeMean += value; if (ridgeMean > 0) {} } }'
        self.assertTrue(self.mean_issues(s))
    def test_fixed_divisor_is_not_accepted_as_online_mean(self):
        s='class T { void M(){ double ridgeMean=0; ridgeMean += value / count; if (ridgeMean > 0) {} } }'
        self.assertTrue(self.mean_issues(s))
    def test_comment_cannot_supply_online_mean(self):
        s='class T { void M(){ double ridgeMean=0; ridgeMean += value; /* ridgeMean += (value - ridgeMean) / count; */ if (ridgeMean > 0) {} } }'
        self.assertTrue(self.mean_issues(s))
    def test_a_second_undivided_accumulation_is_not_hidden(self):
        s='class T { void M(){ double ridgeMean=0; ridgeMean += (value - ridgeMean) / count; ridgeMean += value; if (ridgeMean > 0) {} } }'
        self.assertTrue(self.mean_issues(s))
    def test_historical_explicit_division_is_accepted(self):
        s='class T { void M(){ double ridgeMean=0; ridgeMean += value; ridgeMean /= count; if (ridgeMean > 0) {} } }'
        self.assertEqual([],self.mean_issues(s))
    def test_unsafe_word_in_comment_and_string_is_not_code(self):
        self.assertEqual([],self.safe_issues('class T { string x="unsafe"; // unsafe\n /* unsafe */ }'))
    def test_real_unsafe_block_remains_detected(self):
        self.assertTrue(any('unsafe' in p for p in self.safe_issues('class T { unsafe void M() { int* p = null; } }')))
    def test_escaped_identifier_is_not_keyword(self):
        self.assertEqual([],self.safe_issues('class T { int @unsafe = 1; }'))
    def test_unsafe_modifier_after_verbatim_string_is_detected(self):
        self.assertTrue(any('unsafe' in p for p in self.safe_issues('class T { string s=@"unsafe"; unsafe void M(){} }')))
if __name__=='__main__':
    result=unittest.TextTestRunner(verbosity=2).run(unittest.defaultTestLoader.loadTestsFromModule(sys.modules[__name__]))
    if result.wasSuccessful() and result.testsRun==14:
        print('STATIC REGRESSION 518: 14/14 controls passed (synthetic; not Windows)');sys.exit(0)
    print('STATIC REGRESSION 518: tests failed');sys.exit(1)

#!/usr/bin/env python3
"""Regression tests for namespace-using checks and private nested types.

The tests use in-memory C# fixtures; no operator or repository files are
created or changed. This textual check is not a replacement for a compiler.
"""
from pathlib import Path
import sys
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import tools.static_checks as checks  # noqa: E402


class TypeUsingSafetyTests(unittest.TestCase):
    def scan(self, sources):
        paths = {str(ROOT / name): source.encode("utf-8") for name, source in sources.items()}
        with mock.patch.object(checks, "iter_files", side_effect=lambda *_: iter(paths)), \
             mock.patch.object(checks, "read_text", side_effect=lambda path: paths[path]):
            return checks.check_type_usings()

    def test_private_nested_channel_does_not_make_field_a_type_use(self):
        problems = self.scan({
            "store.cs": "namespace Sample.Core { public class Store { private sealed class Channel {} } }",
            "client.cs": "namespace Sample.Client { public class Client { int Channel; void F() { if (Channel < 0) {} } } }",
        })
        self.assertEqual(problems, [])

    def test_real_namespace_type_still_requires_a_using(self):
        sources = {
            "types.cs": "namespace Sample.Api { public class Sensor {} }",
            "client.cs": "namespace Sample.Client { public class Client { Sensor value; } }",
        }
        self.assertTrue(any("uses Sensor" in p and "using Sample.Api;" in p for p in self.scan(sources)))
        sources["client.cs"] = "using Sample.Api;\n" + sources["client.cs"]
        self.assertEqual(self.scan(sources), [])

    def test_private_nested_name_cannot_hide_a_public_type_collision(self):
        problems = self.scan({
            "types.cs": "namespace Sample.Api { public class Channel {} }",
            "store.cs": "namespace Sample.Core { public class Store { private\nsealed class Channel {} } }",
            "client.cs": "namespace Sample.Client { public class Client { Channel value; } }",
        })
        self.assertTrue(any("uses Channel" in p and "using Sample.Api;" in p for p in problems))

    def test_comments_and_string_literals_do_not_declare_types(self):
        problems = self.scan({
            "store.cs": "namespace Sample.Core { public class Store { // public class Channel {}\n"
                        "private sealed class Channel {} string text = \"public class Channel {}\"; } }",
            "client.cs": "namespace Sample.Client { public class Client { int Channel; void F() { if (Channel < 0) {} } } }",
        })
        self.assertEqual(problems, [])


if __name__ == "__main__":
    unittest.main()

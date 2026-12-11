#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
cs_value_null.py  --  two C# compile errors a parser checker cannot see

    CS0037: Cannot convert null to 'T' because it is a non-nullable value type
    CS0019: Operator '==' / '!=' cannot be applied to 'T' and '<null>'

Both take the same shape:

    public static AcPoint AtFrequency(...)   // AcPoint is a struct
    {
        if (!(f > 0)) return null;           // CS0037
    }
    ...
    AcPoint before = AtFrequency(...);
    if (before != null) { ... }              // CS0019

This is tedious to see by eye and invisible to a syntax check, because both
files parse perfectly.  It happened here: a method grew a `return null` path
and the call site grew a null test, and csharpcheck.py reported "0 findings"
on both, for the fourth round in a row.  The compiler knew immediately.

Why this is decidable without a semantic model: a type declared `struct` in
this solution is a value type, and so is any enum and any builtin numeric or
boolean type.  A class (or record, or interface) of the same name disqualifies
it -- but only if no struct of that name exists, since a nested struct and an
outer class can share a name.  Everything unresolved is presumed a reference
type (the safe direction: this tool stays quiet rather than guessing).

Deliberately NOT attempted: generic constraints, `T?` over an unconstrained
`T`, implicit conversions, and nullability annotations.  Those need a real
compiler.  Everything reported here is certain.

Usage:
    python3 tools/cs_value_null.py FILE.cs [FILE.cs ...]
    python3 tools/cs_value_null.py            # all of OcsFFT_Solution/src

Exit 1 if anything is reported. Needs tree_sitter + tree_sitter_c_sharp
(see tools/requirements.txt).
"""
import glob
import io
import sys
from tree_sitter import Language, Parser
import tree_sitter_c_sharp

LANG = Language(tree_sitter_c_sharp.language())

BUILTIN_VALUE = {
    "bool", "byte", "sbyte", "char", "decimal", "double", "float",
    "int", "uint", "long", "ulong", "short", "ushort",
    "nint", "nuint", "DateTime", "TimeSpan", "Guid", "IntPtr", "UIntPtr",
    "CancellationToken", "Vector2", "Vector3", "Matrix3x2", "Matrix4x4",
}

# Scopes in which a declaration stops being visible.
SCOPE_NODES = (
    "block", "method_declaration", "local_function_statement",
    "constructor_declaration", "accessor_declaration",
    "lambda_expression", "anonymous_method_expression",
)


def walk(node):
    yield node
    for child in node.children:
        yield from walk(child)


def text(src, node):
    return src[node.start_byte:node.end_byte].decode("utf-8", "replace")


def scope_end(node):
    """Byte offset at which a declaration made inside `node` goes out of view."""
    p = node
    while p is not None and p.type not in SCOPE_NODES:
        p = p.parent
    return p.end_byte if p is not None else 1 << 60


def type_name(src, type_node):
    """Declared type text, or None if it is nullable (`T?`) or has no type node."""
    if type_node is None or type_node.type == "nullable_type":
        return None
    return text(src, type_node)


def collect_value_types(paths):
    """Pass 1: every name this solution declares as a struct or an enum."""
    structs, enums, others = set(), set(), set()

    def strip_generics(name):
        return name.split("<", 1)[0].strip()

    for path in paths:
        try:
            src = io.open(path, "rb").read()
        except (IOError, OSError):
            continue
        tree = Parser(LANG).parse(src)
        for node in walk(tree.root_node):
            if node.type in ("struct_declaration", "enum_declaration",
                             "class_declaration", "interface_declaration",
                             "record_declaration", "record_struct_declaration"):
                name = node.child_by_field_name("name")
                if not name:
                    continue
                decl = strip_generics(text(src, name))
                if node.type in ("struct_declaration", "record_struct_declaration"):
                    structs.add(decl)
                elif node.type == "enum_declaration":
                    enums.add(decl)
                else:
                    others.add(decl)
    # A name declared as a struct anywhere is a value type, even if a class
    # elsewhere shares the name (nested types make that legal C#).
    return (structs | enums) - (others - structs)


def method_return_types(src, tree):
    """Map method name -> set of declared return-type names."""
    result = {}
    for node in walk(tree.root_node):
        if node.type in ("method_declaration", "local_function_statement"):
            name = node.child_by_field_name("name")
            rtype = node.child_by_field_name("returns")
            if rtype is None:
                # tree-sitter-c-sharp calls the field "returns"
                rtype = node.child_by_field_name("type")
            if name and rtype:
                result.setdefault(text(src, name), set()).add(type_name(src, rtype))
    return result


def check_file(path, value_types):
    try:
        src = io.open(path, "rb").read()
    except (IOError, OSError):
        return []
    tree = Parser(LANG).parse(src)
    problems = []

    # ---- pass 2a: `return null` from a method that returns a value type ----
    # The method's own return type is authoritative, so this needs no map.
    def visit_returns(node):
        if node.type == "method_declaration":
            rtype = node.child_by_field_name("returns") or \
                node.child_by_field_name("type")
            name = node.child_by_field_name("name")
            declared = type_name(src, rtype)
            label = text(src, name) if name else "<method>"
            if declared in value_types or declared in BUILTIN_VALUE:
                body = node.child_by_field_name("body")
                if body is not None:
                    for inner in walk(body):
                        if inner.type != "return_statement":
                            continue
                        # children are ['return', expr, ';'] -- select by named
                        # children, not by count, so a bare `return;` cannot be
                        # misread as returning null.
                        expr = None
                        named = [c for c in inner.children if c.is_named]
                        if len(named) == 1:
                            expr = named[0]
                        if expr is not None and expr.type == "null_literal":
                                problems.append(
                                    (path, inner.start_point[0] + 1,
                                     "CS0037: '%s' returns null but its return type "
                                     "'%s' is a value type" % (label, declared)))
        for child in node.children:
            visit_returns(child)

    visit_returns(tree.root_node)

    # ---- pass 2b: local of a value type compared with the null literal ----
    for method in walk(tree.root_node):
        if method.type != "method_declaration":
            continue
        body = method.child_by_field_name("body")
        if body is None:
            continue

        declared = {}  # name -> [(offset, type-or-None, scope_end)]
        for node in walk(body):
            if node.type == "parameter":
                ty = node.child_by_field_name("type")
                nm = node.child_by_field_name("name")
                if ty and nm:
                    declared.setdefault(text(src, nm), []).append(
                        (nm.start_byte, type_name(src, ty), scope_end(node)))
            elif node.type in ("variable_declaration", "declaration_expression"):
                ty = node.child_by_field_name("type")
                if ty is None:
                    continue
                tyt = type_name(src, ty)
                for inner in walk(node):
                    if inner.type in ("variable_declarator", "single_variable_designation"):
                        nm = inner.child_by_field_name("name") or \
                            inner.child_by_field_name("designation")
                        if nm:
                            declared.setdefault(text(src, nm), []).append(
                                (inner.start_byte, tyt, scope_end(node)))

        for node in walk(body):
            if node.type != "binary_expression":
                continue
            op = node.child_by_field_name("operator")
            if op is None or text(src, op) not in ("==", "!="):
                continue
            left, right = node.child_by_field_name("left"), node.child_by_field_name("right")
            # Tree-sitter gives `null` the node type null_literal; its text() is
            # empty, so an operand must be classified by type, never by text.
            for ident, other in ((left, right), (right, left)):
                if ident is None or other is None:
                    continue
                if ident.type != "identifier" or other.type != "null_literal":
                    continue
                name = text(src, ident)
                decls = declared.get(name)
                if not decls:
                    continue
                # Visible here = declared earlier AND its scope still open.
                # The INNERMOST open scope wins, not the most recent
                # declaration: `bool r` in an outer block and `Foo r` in an
                # inner block are both earlier than the use.
                visible = [d for d in decls
                           if d[0] < node.start_byte and d[2] >= node.end_byte]
                if not visible:
                    continue
                visible.sort(key=lambda d: d[2])
                ty_at_use = visible[0][1]
                if ty_at_use and (ty_at_use in value_types or ty_at_use in BUILTIN_VALUE):
                    problems.append(
                        (path, node.start_point[0] + 1,
                         "CS0019: '%s' is the value type %s and cannot be "
                         "compared with null" % (name, ty_at_use)))

    return problems


def main(argv):
    paths = list(glob.glob("OcsFFT_Solution/src/**/*.cs", recursive=True))
    paths += [p for p in argv[1:] if p not in paths]
    if not paths:
        print("cs_value_null: no files")
        return 0

    value_types = collect_value_types(paths)
    problems = []
    for path in paths:
        problems.extend(check_file(path, value_types))

    for path, line, message in problems:
        print("%-40s:%4d %s" % (path.rsplit("/", 1)[-1], line, message))
    print("--- %d finding(s); %d value types known" % (len(problems), len(value_types)))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

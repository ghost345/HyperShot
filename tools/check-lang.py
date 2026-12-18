"""Checks the interface translations in src/lang/*.txt against the strings in the code.

Every visible string is written as L.T("English", "Русский"); the other languages are looked up by the English
text in src/lang/<code>.txt. This script lists, per language, the strings that have no translation yet (they show
in English) and translations whose English text is no longer in the code. Run: python tools/check-lang.py
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "src")

# English names of translation target languages (Translator.Languages), translated through L.T(l[1], l[2])
EXTRA = ["English", "Russian", "Ukrainian", "German", "French", "Spanish", "Italian", "Portuguese",
         "Polish", "Dutch", "Turkish", "Chinese", "Japanese", "Korean"]


def literal(s, i):
    """Parses a C# string literal at s[i]; returns (value, end) or None."""
    if s.startswith('@"', i):
        j, out = i + 2, []
        while True:
            if s[j] == '"':
                if s[j + 1:j + 2] == '"':
                    out.append('"'); j += 2; continue
                return "".join(out), j + 1
            out.append(s[j]); j += 1
    if s[i] != '"':
        return None
    j, out = i + 1, []
    esc = {"n": "\n", "r": "\r", "t": "\t", '"': '"', "\\": "\\", "0": "\0", "'": "'"}
    while s[j] != '"':
        if s[j] == "\\":
            c = s[j + 1]
            if c == "u":
                out.append(chr(int(s[j + 2:j + 6], 16))); j += 6; continue
            out.append(esc[c]); j += 2; continue
        out.append(s[j]); j += 1
    return "".join(out), j + 1


def concat(s, i):
    """A literal or "a" + "b" + ...; returns (value, end) or (None, i)."""
    parts = []
    while True:
        while s[i].isspace():
            i += 1
        r = literal(s, i)
        if not r:
            return None, i
        parts.append(r[0]); i = r[1]
        while s[i].isspace():
            i += 1
        if s[i] == "+":
            i += 1; continue
        return "".join(parts), i


def code_keys():
    keys, odd = [], []
    for f in sorted(os.listdir(SRC)):
        if not f.endswith(".cs"):
            continue
        s = open(os.path.join(SRC, f), encoding="utf-8-sig").read()
        for m in re.finditer(r"\bL\.T\(", s):
            if s.startswith("l[1], l[2])", m.end()):
                continue  # language names, listed in EXTRA
            en, i = concat(s, m.end())
            ok = False
            if en is not None:
                while s[i].isspace():
                    i += 1
                if s[i] == ",":
                    ru, j = concat(s, i + 1)
                    ok = ru is not None
            if ok:
                if en not in keys:
                    keys.append(en)
            else:
                odd.append("%s:%d" % (f, s.count("\n", 0, m.start()) + 1))
    for k in EXTRA:
        if k not in keys:
            keys.append(k)
    return keys, odd


def unescape(t):
    return re.sub(r"\\(.)", lambda m: {"n": "\n", "r": "\r", "t": "\t"}.get(m.group(1), m.group(1)), t)


def lang_file(path):
    d, key = {}, None
    for line in open(path, encoding="utf-8").read().split("\n"):
        line = line.rstrip("\r")
        if not line:
            key = None; continue
        if line.startswith("#"):
            continue
        if key is None:
            key = unescape(line)
        else:
            d[key] = unescape(line); key = None
    return d


def main():
    keys, odd = code_keys()
    bad = 0
    print("%d strings in the code" % len(keys))
    for f in odd:
        print("  not a literal pair (cannot be translated by file): " + f)
    for f in sorted(os.listdir(os.path.join(SRC, "lang"))):
        d = lang_file(os.path.join(SRC, "lang", f))
        missing = [k for k in keys if k not in d]
        stale = [k for k in d if k not in keys]
        print("%s: %d missing, %d no longer used" % (f, len(missing), len(stale)))
        for k in missing:
            print("  missing: " + repr(k))
        for k in stale:
            print("  unused:  " + repr(k))
        bad += len(missing)
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())

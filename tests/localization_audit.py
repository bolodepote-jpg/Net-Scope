#!/usr/bin/env python3
"""Check that fixed strings passed to native UI drawing helpers have EN entries."""
import collections
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

def pairs(pattern, text):
    return re.findall(pattern, text)

def audit(source_path, source_pattern, dictionary_text, dictionary_pattern, excluded):
    source = (ROOT / source_path).read_text(encoding="utf-8")
    keys = set(pairs(source_pattern, source))
    translated_pairs = pairs(dictionary_pattern, dictionary_text)
    translated = {key for key, _ in translated_pairs}
    missing = sorted(keys - translated - excluded)
    duplicates = [key for key, count in collections.Counter(key for key, _ in translated_pairs).items() if count > 1]
    if missing or duplicates:
        raise AssertionError(f"{source_path}: missing={missing}; duplicate translation keys={duplicates}")

windows = (ROOT / "windows/Idioma.cs").read_text(encoding="utf-8")
windows_block = windows.split("static readonly Dictionary<string, string> en =", 1)[1].split("    };", 1)[0]
audit(
    "windows/Tela.cs",
    r'(?:Texto|Cortado|Botao|Cartao)\(g,\s*"((?:[^"\\]|\\.)*)"',
    windows_block,
    r'\{"((?:[^"\\]|\\.)*)","((?:[^"\\]|\\.)*)"',
    {"Netscope", "↑ ", "↓ "},
)

mac = (ROOT / "mac/main.swift").read_text(encoding="utf-8")
mac_block = mac.split("static func t(_ s: String)", 1)[1].split("][s]", 1)[0]
audit(
    "mac/main.swift",
    r'(?:texto|botao|cartao)\("((?:[^"\\]|\\.)*)"',
    mac_block,
    r'"((?:[^"\\]|\\.)*)":"((?:[^"\\]|\\.)*)"',
    {"Netscope", "↑ ", "↓ "},
)
print("Fixed native UI strings have English translations; translation keys are unique.")

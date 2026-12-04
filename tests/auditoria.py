#!/usr/bin/env python3
"""Checagens estáticas (não substituem compilar): chaves duplicadas nos dicionários de tradução,
balanceamento de chaves/parênteses e recursos de C# 6+ proibidos no Windows (C# 5)."""
import re, sys, glob, collections, os
raiz = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
erros = 0

def sem_texto(t):
    t = re.sub(r'@"(?:[^"]|"")*"', '""', t)
    t = re.sub(r'"(?:[^"\\\n]|\\.)*"', '""', t)
    return re.sub(r'//.*', '', t)

for f in glob.glob(raiz + '/windows/*.cs') + [raiz + '/mac/main.swift']:
    t = sem_texto(open(f, encoding='utf-8').read())
    for a, b in ['()', '{}', '[]']:
        if t.count(a) != t.count(b):
            print('DESBALANCEADO', f, a, b); erros += 1
    if f.endswith('.cs'):
        for padrao, nome in [(r'\?\.', '?.'), (r'\$"', '$""'), (r'nameof\(', 'nameof'), (r'\bout var\b', 'out var'), (r'\basync\b', 'async')]:
            if re.search(padrao, t):
                print('C# 6+ em', f, nome); erros += 1

cs = open(raiz + '/windows/Idioma.cs', encoding='utf-8').read()
pares = re.findall(r'"((?:[^"\\]|\\.)*)", "((?:[^"\\]|\\.)*)"', cs)
chaves = [k for k, _ in pares]
dup = [k for k, c in collections.Counter(chaves).items() if c > 1]
print('Windows: pares', len(pares), 'duplicados', dup)
erros += len(dup)

sw = open(raiz + '/mac/main.swift', encoding='utf-8').read()
a = sw.index('let traducoes'); b = sw.index('\n]\n', a)
ks = re.findall(r'^    "((?:[^"\\]|\\.)*)": ', sw[a:b], re.M)
dup = [k for k, c in collections.Counter(ks).items() if c > 1]
print('Mac: pares', len(ks), 'duplicados (CRASH no launch)', dup)
erros += len(dup)
sys.exit(1 if erros else 0)

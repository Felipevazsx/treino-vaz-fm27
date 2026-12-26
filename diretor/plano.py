"""Compara o onze com a tática como está no jogo e com o lado direito da M1 (ala defende DR, volante defende DM), e procura reforços para cada caso."""
import sys, json, datetime
from pathlib import Path
from collections import defaultdict
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'contratacoes'))
import contratar as C
import desktop_save_compat; desktop_save_compat.install()
import fmsave
D = C.dinheiro
t = json.loads((C.LAB/'taticas-testadas/M1-Girona.json').read_text(encoding='utf-8'))['teams'][0]
print('M1 no Lab:', t.get('name'), [(a['position'], b['position']) for a, b in zip(*t['phases'])])
C.LUGARES = Path(sys.argv[2])/'escalacao-lugares.txt'
with fmsave.open(sys.argv[1]) as s:
    hoje = s.info.game_date; cl = {c.uid: c for c in s.clubs()}; eu = cl[s.managed_clubs()[0].club_uid]
    gen = lambda u: cl[u].gender.raw if u in cl and cl[u].gender else None
    todos = [p for p in s.players() if p.name and p.ability.current and (p.club_uid is None or gen(p.team_club_uid or p.club_uid) == eu.gender.raw)]
    tat = min((x for x in s.tactics() if x.team_id == eu.teams[0].team_id), key=lambda x: x.index)
    est = [e for e in s.player_season_stats() if e.club_uid == eu.uid]
J = C.postos(tat); print('no jogo:', J)
i = next(k for k, x in enumerate(J) if x[0] == 'MR'); j = next(k for k, x in enumerate(J) if x[0] == 'DM' and x[2] == 'DR')
M = list(J); M[i] = (J[i][0], J[i][1], 'DR'); M[j] = (J[j][0], J[j][1], 'DM')
el = [p for p in todos if p.club_uid == eu.uid and p.team_slot is not None and not (p.on_loan and p.loan_parent_club_uid == eu.uid) and p.ability.current >= 80]
el += [p for p in todos if p.on_loan and p.team_club_uid == eu.uid and p not in el]
for nome, ch in (('COMO ESTÁ', J), ('LADO DIREITO DA M1', M)):
    L = [C.Posto(c, todos) for c in ch]; o = C.melhor_onze(L, el)
    print(f'\n{nome}: soma', round(sum(x.nivel(p) for x, p in zip(L, o)))); [print('  ', c[0], '->', c[2], p.name, p.ability.current, round(x.nivel(p))) for c, x, p in zip(ch, L, o)]
    for k in (i, j):
        x = L[k]; b = sorted(((x.nivel(p), p) for p in el), key=lambda z: -z[0])[:5]; print('   opções', ch[k][0], '->', ch[k][2], [(p.name, round(n)) for n, p in b])
fim = datetime.date(2028, 6, 30); L = [C.Posto(c, todos) for c in M]
def rot(c): return c[0]+'>'+c[2]
def info(n, p): return f"   {p.name} ({p.age}, {(p.loan_parent_club_name if p.on_loan else p.club_short_name or p.club_name) or 'SEM CLUBE'}) CA {p.ability.current}/{p.ability.potential} nível {n:.0f} | {D(p.transfer_value)} {'cl '+D(C.clausula(p)[0]) if C.clausula(p) else ''} | sal {D(p.contract.wage) if p.contract else '-'} | {p.contract.end if p.contract else '-'}{' (emprestado)' if p.on_loan else ''} | rep {p.reputation.current}"
vistos = set()
for c, x in zip(M, L):
    if rot(c) in vistos: continue
    vistos.add(rot(c)); print('\n##', rot(c), '| teus:', [(p.name, round(n)) for n, p in sorted(((x.nivel(p), p) for p in el), key=lambda z: -z[0])[:4]])
    cand = sorted(((x.nivel(p), p) for p in todos if p.club_uid != eu.uid and p.loan_parent_club_uid != eu.uid and x.serve(p) and p.ability.current >= 112 and (p.age or 99) <= 32 and p.reputation.current <= eu.reputation+400 and (not p.contract or (p.contract.wage or 0) <= 65000)), key=lambda z: -z[0])
    for t, f, n in (('SEM CLUBE', lambda p: p.club_uid is None, 3), ('CONTRATO ACABA 06/2028', lambda p: p.club_uid and p.contract and p.contract.end and p.contract.end <= fim and not p.on_loan, 5), ('ATÉ 5M', lambda p: p.club_uid and (C.custo(p) or 9e9) <= 5e6, 4), ('5 A 20M', lambda p: p.club_uid and 5e6 < (C.custo(p) or 9e9) <= 2e7, 4)):
        print('  '+t); [print(info(*z)) for z in [z for z in cand if f(z[1])][:n]]
print('\n# MINUTOS por competição desta época'); k = defaultdict(list)
for e in est: k[e.player_uid].append((str(e.kind.label if hasattr(e.kind, 'label') else e.kind).split('.')[-1], e.team_slot, e.starts, e.minutes, round(e.average_rating, 2) if e.average_rating else None))
for p in sorted(el, key=lambda p: -p.ability.current)[:42]: print(p.name, k.get(p.uid))

"""Testes das áreas de treino e do pedido à direção. Correr com o Python do Lab."""
import sys
from pathlib import Path
from types import SimpleNamespace as N
for n in ('diretor', 'contratacoes'): sys.path.insert(0, str(Path(__file__).resolve().parent.parent/n))
import contratar, tecnica as T, semanal

BASE = dict(attacking=30, defending=30, possession=30, technical=30, tactical=30, fitness=10, goalkeeping=10, set_pieces=10, determination=50, motivating=50, people_management=50)
def t(uid, cargo='COACH', humano=False, **k):
    return N(uid=uid, name=f'T{uid}', job=N(label=N(name=cargo)), is_human_manager=humano, attributes=None if humano else N(**{**BASE, **k}))
def treino(**c): return [N(team_slot=0, coach_assignments=[N(staff_uid=int(u[1:]), categories=[N(raw=z) for z in k]) for u, k in c.items()])]

eu = N(uid=1); P = [t(1, fitness=90), t(2, 'GOALKEEPING_COACH', goalkeeping=90), t(3, defending=90), t(4, possession=90), t(5, attacking=90), t(6, 'SET_PIECE_COACH', set_pieces=90), t(9, humano=True), t(10, 'PHYSIO', fitness=99)]
d = T.distribuir(P[:6]); assert [d[k].uid for k in range(9)] == [1, 2, 3, 3, 4, 4, 5, 5, 6]
L = T.areas(P, treino(u9=[2, 3, 5, 6, 8], u1=[0], u2=[1], u3=[], u4=[4], u5=[7], u6=[8], u10=[0]), eu)
assert 'T9 está em 5 áreas' in L[0] and any(l.startswith('  Defesa, tática: pôr T3') and 'hoje está T9' in l for l in L) and not any('Físico' in l or 'T10' in l or 'Bolas' in l for l in L)
assert 'onde rendem mais' in T.areas(P, treino(u1=[0], u2=[1], u3=[2, 3], u4=[4, 5], u5=[6, 7], u6=[8]), eu)[0]
assert T.areas(P, [], eu) == [] and T.distribuir(P[:3]) == {}          # sem leitura ou sem gente não inventa nada
assert 'ainda não' in semanal.pedido(-1, 5) and 'ainda não' in semanal.pedido(5, -1) and semanal.pedido(5, 5).startswith('pode pedir')
print('diretor: tudo certo')

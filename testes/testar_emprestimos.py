"""Testes de diretor/emprestimos.py. Correr com o Python do Lab."""
import sys
from pathlib import Path
from types import SimpleNamespace as N
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'diretor'))
import emprestimos as E


def j(uid, ca, pos='MC', clube=2, pa=150, idade=20, **k):
    return N(**{**dict(uid=uid, age=idade, ability=N(current=ca, potential=pa), natural_positions=(pos,), accomplished_positions=(), club_uid=clube, team_slot=0, on_loan=False, name=f'J{uid}', club_short_name='XX', club_name='XX'), **k})


def clube(c, ca, n=18): return [j(c*100+i, ca-i, 'MC' if i % 4 == 0 else 'DC', c) for i in range(n)]


todos = clube(2, 100)+clube(3, 135)+clube(4, 70)+clube(5, 100, 9)
G = E.por_clube(todos); assert set(G) == {2, 3, 4}, 'clube com plantel incompleto não conta'
p = j(1, 99, clube=9)
assert E.onde_joga(p, G, 9) == {2: 1}, 'joga no 2; o 3 é forte demais e o 4 fraco demais'
assert E.onde_joga(p, G, 2) == {}, 'nunca o nosso'
assert E.onde_joga(j(1, 92, clube=9), G, 9) == {}, 'dois ou mais melhores na posição: não joga'
g = [j(300+i, 90, 'DC', 6) for i in range(16)]+[j(399, 95, 'GK', 6)]
assert E.onde_joga(j(1, 94, 'GK', 9), E.por_clube(g), 9) == {}, 'guarda-redes só se for o melhor'
assert E.serve(p, 114, 0, 1000) and not E.serve(p, 114, 400, 1000), 'quem já joga fica'
assert not E.serve(j(1, 99, idade=18), 114, 0, 1000) and not E.serve(j(1, 99, pa=110), 114, 0, 1000) and not E.serve(j(1, 99, on_loan=True), 114, 0, 1000)
L = E.cedidos([j(1, 99, clube=2), j(2, 99, clube=3)], G, {1: (30, 7), 200: (1000, 7)})
assert 'NÃO JOGA' in L[0] and 'não grava' in L[1], L
print('emprestimos.py: tudo certo')

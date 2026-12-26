"""Regras do onze que se podem ver sem o jogo:  python testes/testar_escalar.py"""
import sys, datetime
from pathlib import Path
from types import SimpleNamespace as N
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'escalacao'))
import escalar as E

dia = datetime.date(2028, 1, 9)
def D(faltam): return dict(hoje=dia, jogo=N(date=dia+datetime.timedelta(faltam), competition_id=1), lesao={}, recente={}, minutos={}, ficha={}, meus=[])
def J(c, uid=1): return N(uid=uid, raw_condition=c*100, raw_match_sharpness=10000, morale='good', suspensions=())

# condição lida a 09/01 e a 15/01/2028, seis dias sem jogar
for antes, depois in ((65, 94), (69, 94), (66, 94), (73, 96), (74, 96), (68, 95), (68, 91), (63, 94), (73, 95), (76, 97)):
    assert abs(E.prever(antes, 6)-depois) <= 4, (antes, depois, E.prever(antes, 6))
assert E.prever(65, 0) == 65 and E.prever(100, 9) == 100 and E.prever(65, -3) == 65
assert E.fora(J(65), D(0)).startswith('cansado')            # em dia de jogo conta a condição de hoje
assert E.fora(J(65), D(1)) and E.fora(J(65), D(6)) is None    # um dia não chega, seis chegam
d = D(6); d['recente'] = {1: (9, 2)}; assert E.fora(J(95), d) is None; d = D(0); d['recente'] = {1: (9, 2)}; assert 'lesionado' in E.fora(J(95), d)
d = D(6); d['lesao'] = {1: 'joelho'}; assert 'lesionado' in E.fora(J(95), d)
d = D(0); d['meus'] = [J(90, i) for i in range(14)]; d['ficha'] = {i: 100+i for i in range(14)}
assert E.habituais(d) == []                                  # sem minutos ainda não se sabe
d['minutos'] = {i: (900 if i < 11 else 100, 1) for i in range(14)}; assert E.habituais(d) == [100+i for i in range(11)]
print('escalar.py: tudo certo')

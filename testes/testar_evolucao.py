"""Regras do plano de evolução que se podem ver sem o jogo:  python testes/testar_evolucao.py"""
import sys, datetime, tempfile
from pathlib import Path
from types import SimpleNamespace as N
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'escalacao'))
import evolucao as V

def J(uid, ca, pa=0, idade=20, **k):
    return N(**dict(dict(uid=uid, name=f'J{uid}', age=idade, ability=N(current=ca, potential=pa), club_uid=1, on_loan=False, team_club_uid=1, team_club_name=None, club_name='X', club_reputation=6000, personality=N(professionalism=14)), **k))
rival = lambda ca: [J(i, ca, team_club_uid=9) for i in range(14)]

# força do adversário: em casa conta 3 pontos a nosso favor, fora 3 contra
assert V.adversario(rival(137), 137, True, 9)[0] == 'MÉDIO' and V.adversario(rival(135), 137, True, 9)[0] == 'FÁCIL'
assert V.adversario(rival(135), 137, False, 9)[0] == 'MÉDIO' and V.adversario(rival(140), 137, False, 9)[0] == 'FORTE'
assert V.adversario(rival(100)[:5], 137, True, 9) == ('FORTE', None)          # sem dados jogam os melhores
estrelas = [J(50+i, 190, on_loan=True, team_club_uid=7) for i in range(5)]
assert V.adversario(rival(130)+estrelas, 137, True, 9)[0] == 'FÁCIL'          # os que eles cederam não contam

# rotação: força total contra fortes; nos outros nunca passa do limite nem do número de jogadores
custos = {1: .03, 2: .03, 3: .05, 4: .2}; base = [10, 11, 12, 13, 14]
def resolver(f): return base[:len(base)-len(f)]+list(f)
def custo(o): return sum(custos.get(j, 0) for j in o)
cand = {1: .9, 2: .5, 3: .4, 4: 1.}
assert V.rodar(base, resolver, custo, cand, 'FORTE') == (base, [])
m = V.rodar(base, resolver, custo, cand, 'MÉDIO'); assert m[1] == [1, 2] and custo(m[0]) <= .06
f = V.rodar(base, resolver, custo, cand, 'FÁCIL'); assert set(f[1]) == {1, 2, 3} and custo(f[0]) <= .15      # o 4 custa demais
assert V.rodar(base, resolver, custo, {1: 0}, 'FÁCIL') == (base, [])
assert V.cabe((.01, 14), 'MÉDIO') and not V.cabe((.01, 16), 'MÉDIO') and not V.cabe((.01, 30), 'FÁCIL')       # pouco xG não chega se a diferença de nível for grande

# plano
eu = [J(i, 140, 141, 28) for i in range(11)]; a, b, c, e, g = J(20, 120, 160), J(21, 120, 160), J(22, 80, 100), J(23, 110, 150, club_uid=3), J(24, 120, 160, on_loan=True)
d = dict(hoje=datetime.date(2028, 1, 22), clube=1, meus=eu+[a, b, c, g], cedidos=[e], ficha={21: 121}, minutos={0: (2000, 22), 21: (0, 0)}, minutos_fora={20: 2000, 23: 900}, curva={20: .83})
p = V.planos(d, {}, {121: 'VENDER'})
assert set(p) == {20, 21, 23}                                                # fora: veteranos, quem não tem potencial, quem é de outro clube
assert p[20]['prio'] == 0 and p[20]['meta'] == 900                           # 45% do mais usado; 2000 min no B já chegam
assert p[21]['prio'] == 0 and p[23]['emprestado'] and p[23]['prio'] == 0
d['minutos_fora'] = {}; p1 = V.planos(d, {}, {})[20]['prio']; assert p1 > 0
h = {20: [(datetime.date(2027, 9, 1), 120)]}; assert V.planos(d, h, {})[20]['prio'] > p1 and V.planos(d, h, {})[20]['subiu'] == 0       # parado há mais de 90 dias

# histórico: uma fotografia por dia, separada por save, e sem futuro
with tempfile.TemporaryDirectory() as t:
    f = Path(t)/'h.csv'; D = datetime.date
    V.gravar_historico(f, 'a.fm', D(2027, 1, 1), [a]); V.gravar_historico(f, 'a.fm', D(2027, 6, 1), [a]); V.gravar_historico(f, 'b.fm', D(2027, 6, 1), [a]); V.gravar_historico(f, 'a.fm', D(2027, 6, 1), [a])
    assert len(V.ler_historico(f, 'a.fm', D(2028, 1, 1))[20]) == 2
    V.gravar_historico(f, 'a.fm', D(2027, 3, 1), [a]); assert [x[0] for x in V.ler_historico(f, 'a.fm', D(2028, 1, 1))[20]] == [D(2027, 1, 1), D(2027, 3, 1)]
    assert len(V.ler_historico(f, 'b.fm', D(2028, 1, 1))[20]) == 1 and V.ler_historico(Path(t)/'nada', 'a', D(2028, 1, 1)) == {}
# v1.35.6: um histórico que existe mas não se consegue ler nunca é regravado só com o dia de hoje
with tempfile.TemporaryDirectory() as t:
    f = Path(t)/'h.csv'; V.gravar_historico(f, 'a.fm', datetime.date(2027, 1, 1), [a]); antes = f.read_bytes()
    def preso(x, m='r', **k):
        if m == 'r': raise PermissionError('preso')
        return open(x, m, **k)
    V.open = preso
    try: V.gravar_historico(f, 'a.fm', datetime.date(2027, 6, 1), [a]); falhou = False
    except PermissionError: falhou = True
    V.AVISOS.clear(); vazio = V.ler_historico(f, 'a.fm', datetime.date(2028, 1, 1)); del V.open
    assert f.read_bytes() == antes and falhou, 'apagou o histórico'
    assert vazio == {} and len(V.AVISOS) == 1 and V.ordens(Path(t)/'nada') == {} and len(V.AVISOS) == 1
print('evolucao.py: tudo certo')

# v1.37.0: previsão e quem já pode subir
assert V.prever(17, 100, 150, 0, 0) == 100 and 100 < V.prever(17, 100, 150, 0, 12) < V.prever(17, 100, 150, 1, 12) < 150
assert V.prever(25, 100, 150, 1, 24) == 100 and V.chega(24, 100, 150, 1) is None and V.chega(20, 146, 150, 0) == 20 and V.chega(25, 100, 150, 1) is None
assert V.chega(16, 110, 140, 1) < 25 and V.chega(18, 100, 150, 0) is None
xs = dict(p=J(30, 110, 150, 19, personality=N(professionalism=8)), minutos=0, outros=0, meta=900, subiu=-1, desde=None, emprestado=False, ordem=None)
assert V.atrasa(xs) == ['poucos minutos', 'profissionalismo 8', 'treina e não sobe'] and 'trava: poucos minutos' in V.previsao(xs) and 'a jogar' in V.previsao(xs)
assert V.atrasa({**xs, 'emprestado': True})[0] == 'sem minutos registados lá'
assert V.pronto(xs, [(.1, 20)]) and not V.pronto(xs, [(.1, 40)]) and not V.pronto(xs, None) and not V.pronto({**xs, 'ordem': 'EMPRESTAR'}, [(0, 0)]) and not V.pronto({**xs, 'por_inscrever': True}, [(0, 0)])
print('previsão: tudo certo')

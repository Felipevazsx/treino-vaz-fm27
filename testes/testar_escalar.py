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
# na seleção até 24/01/2028: não joga antes nem no próprio dia; depois sim
volta = datetime.date(2028, 1, 24)
for faltam, joga in ((0, False), (6, False), (15, False), (16, True)):
    d = D(faltam); d['vivo'] = {1: (95, 95, 0, None, volta)}; assert (E.fora(J(95), d) is None) == joga, faltam
d = D(30); d['vivo'] = {1: (95, 95, 0, None, datetime.date.max)}; assert E.fora(J(95), d) == 'na seleção'
# não inscrito: o jogo aceita-o na tática mas não o põe a jogar
d = D(2); d['vivo'] = {1: (99, 100, 0, None, None, True)}; assert 'NÃO INSCRITO' in E.fora(J(99), d)
d['vivo'] = {1: (99, 100, 0, None, None, False)}; assert E.fora(J(99), d) is None
d['vivo'] = {1: (99, 100, 0, None, None, 2)}; assert 'prazo já fechou' in E.fora(J(99), d)      # Léo Maná contra o BRA, 22/02/2026
# v1.35.4: jogo sorteado depois do save. O save só conhece um adiado e o REM a 15/03; o jogo diz BRA a 22/02
cal = dict(clube=['COR'], equipas={'266': ['BRA', 317]}, jogos=[dict(data='2026-02-20', comp=124, casa=True, adversario='X', clube_adv=9), dict(data='2026-03-15', comp=124, casa=True, adversario='REM', clube_adv=334)])
hj, bra = datetime.date(2026, 2, 14), (datetime.date(2026, 2, 22), 126, 266, True)
g = E.proximo(E.com_vivo(cal, bra), hj); assert (g['data'], g['adversario'], g['comp'], g['datas']) == ('2026-02-22', 'BRA', 126, ['2026-02-22', '2026-03-15'])
assert E.com_vivo(cal, None) is cal and len(cal['jogos']) == 2
g = E.proximo(E.com_vivo(cal, (datetime.date(2026, 3, 15), 124, 282, True)), hj); assert g['adversario'] == 'REM' and g['clube_adv'] == 334      # o mesmo jogo do save fica com os dados do save
g = E.proximo(E.com_vivo(cal, (bra[0], 126, 999, False)), hj); assert g['adversario'] is None and g['casa'] is False      # equipa desconhecida: conta como forte
# v1.35.2: emprestado pelo adversário (Allan contra o FLA) não joga nem vai para o banco
d['vivo'] = {1: (99, 100, 0, None, None, False, 165, False, True)}; assert 'inelegível' in E.fora(J(99), d)
d['vivo'] = {1: (99, 100, 0, None, None, False, 165, False, False)}; assert E.fora(J(99), d) is None
import tempfile
with tempfile.TemporaryDirectory() as t:
    f = Path(t)/'v.txt'; f.write_text('15/01/2028\n1\t96\t99\t0\t?\t24/01/2028\n2\t90\t90\t0\t?\t0\n3\t90\t90\t0\t?\t1\n4\t90\t90\t0\t?\n', encoding='utf-8')
    v = E.ler_vivo(f)[1]; assert [v[i][4] for i in (1, 2, 3, 4)] == [volta, None, datetime.date.max, None] and not any(v[i][5] for i in v)      # a linha 4 é da versão anterior
# v1.33.0: risco (385 = muito alto, 275 = alto, 165 = elevado) e teste físico
def desc(risco, tf): d = D(0); d['vivo'] = {1: (95, 95, 0, None, None, False, risco, tf)}; return E.estado(J(95), d)
assert desc(385, False)[0]-desc(165, False)[0] == E.DESC_RISCO and 'risco de lesão MUITO ALTO' in desc(385, False)[1]
assert desc(275, False)[0] == desc(165, False)[0] and 'risco de lesão alto' in desc(275, False)[1]
assert desc(84, True)[0]-desc(84, False)[0] == E.DESC_TESTE and desc(None, False) == desc(84, False)
with tempfile.TemporaryDirectory() as t:
    f = Path(t)/'v.txt'; f.write_text('15/01/2028\n1\t96\t99\t0\t?\t0\t0\t275\t1\n2\t96\t99\t0\t?\t0\t0\t?\t0\n', encoding='utf-8')
    f2 = Path(t)/'w.txt'; f2.write_text('22/02/2026\t22/02/2026\t126\t266\t1\n1\t99\t53\t0\t?\t0\t2\t165\t0\t0\n', encoding='utf-8'); w = E.ler_vivo(f2); assert w[0] == bra[0] and w[2] == bra and w[1][1][5] == 2 and E.ler_vivo(f)[2] is None
    v = E.ler_vivo(f)[1]; assert v[1][6:] == (275, True, False) and v[2][6:] == (None, False, False)
    f.write_text('01/02/2026\n1\t99\t53\t0\t?\t0\t0\t165\t0\t1\n', encoding='utf-8'); assert E.ler_vivo(f)[1][1][8] is True
# v1.35.3: a regra dos jovens não pode afundar um posto nem mexer na baliza (Longo, 47 pontos abaixo do Hugo, contra o SAN em 08/02/2026)
_fam = E.C.fam; E.C.fam = lambda p, posto: 20 if posto in p else 1
val = [[132, 85, 0, 0, 0], [0, 0, 120, 108, 95]]; ch = [('GK',), ('DC',)]; quem = [('GK',), ('GK',), ('DC',), ('DC',), ('DC',)]; liv = [0, 2]
cabe = lambda j, tipo: E.jovem_cabe(j, val, liv, ch, quem, tipo)
assert not cabe(1, 'MÉDIO') and not cabe(1, 'FÁCIL')          # guarda-redes suplente nunca
assert cabe(3, 'MÉDIO') and not cabe(4, 'MÉDIO') and cabe(4, 'FÁCIL') and cabe(2, 'MÉDIO')
E.C.fam = _fam

# v1.35.6: a tabela dos clubes encontrada no sítio errado (save de 17/03/2026: só 1 de 47.294 clubes com reputação)
def leitor(maus): return lambda base, clubes, formato: ([(7000+c, 1) if clubes[0] >= maus else (None, None) for c in clubes], len(clubes), 0)
c = list(range(40)); E.C.AVISOS.clear()
assert [x[0] for x in E.C.estados_dos_clubes(leitor(0), None, c, None)[0]] == [7000+x for x in c]
r = E.C.estados_dos_clubes(leitor(2), None, c, None)[0]; assert len(r) == 40 and r[:2] == [(None, None)]*2 and r[39][0] == 7039 and not E.C.AVISOS
E.C.estados_dos_clubes(leitor(99), None, c, None); assert len(E.C.AVISOS) == 1, 'tem de avisar quando não consegue'
E.C.AVISOS.clear()
print('escalar.py: tudo certo')

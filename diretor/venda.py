"""Vale a pena vender um jogador? python venda.py <save.fm> <pasta lugares> <nome>. Valores em milhões de reais (R$ = libra x 6.6, taxa tirada do valor do Asprilla no ecrã)."""
import sys, datetime, copy, dataclasses
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'contratacoes'))
import contratar as C
import desktop_save_compat; desktop_save_compat.install()
import fmsave
R = 6.6; C.LUGARES = Path(sys.argv[2])/'escalacao-lugares.txt'
with fmsave.open(sys.argv[1]) as s:
    hoje = s.info.game_date; cl = {c.uid: c for c in s.clubs()}; eu = cl[s.managed_clubs()[0].club_uid]
    gen = lambda u: cl[u].gender.raw if u in cl and cl[u].gender else None
    todos = [p for p in s.players() if p.name and p.ability.current and (p.club_uid is None or gen(p.team_club_uid or p.club_uid) == eu.gender.raw)]
    tat = min((x for x in s.tactics() if x.team_id == eu.teams[0].team_id), key=lambda x: x.index)
    nac = {getattr(n, 'nation_id', None) or getattr(n, 'id', None): next((str(getattr(n, k)) for k in ('short_name', 'code', 'three_letter_code', 'name_en', 'fifa_code') if getattr(n, k, None)), str(n)[:60]) for n in s.nations()}
J = C.postos(tat); i = next(k for k, x in enumerate(J) if x[0] == 'MR'); j = next(k for k, x in enumerate(J) if x[0] == 'DM' and x[2] == 'DR')
M = list(J); M[i] = ('MR', None, 'DR'); M[j] = ('DM', None, 'DM'); L = [C.Posto(c, todos) for c in M]; W = [C.PESO[C.setor(c[0], c[2])] for c in M]
el = [p for p in todos if p.club_uid == eu.uid and not (p.on_loan and p.loan_parent_club_uid == eu.uid) and p.ability.current >= 80 or (p.on_loan and p.team_club_uid == eu.uid)]
A = next(p for p in el if sys.argv[3] in p.name)
def forca(x):
    o = C.melhor_onze(L, x); return sum(w*l.nivel(p) for w, l, p in zip(W, L, o)), o
f0, o0 = forca(el); f1, _ = forca([p for p in el if p is not A])
print('onze atual:', [(c[0]+'>'+c[2], p.name, round(l.nivel(p))) for c, l, p in zip(M, L, o0)]); print(f'perda de xG por jogo sem {A.name}: {f0-f1:.3f}')
q = A.personality; print(A.name, 'CA', A.ability.current, 'PA', A.ability.potential, 'prof', q.professionalism, 'amb', q.ambition, 'det', A.attributes.determination, 'consist', A.attributes.consistency, 'nasc', A.birth_date)
m = next(k for k, c in enumerate(M) if c[2] == 'AMC')
for ca in (135, 140, 145, 150, 155, 165):      # nível sobe com o CA, atributos relativos iguais
    n = L[m].nivel(A)+ca-A.ability.current; print(f'  se chegar a CA {ca}: nível {n:.0f} no lugar do Abel Ruiz ({L[m].nivel(o0[m]):.0f}) -> +{max(0, n-L[m].nivel(o0[m]))*W[m]:.3f} xG')
ganhou = [p for p in todos if p.age == 26 and p.ability.current and p.ability.potential and 160 <= p.ability.potential <= 170 and (p.club_reputation or 0) > 6000]
xs = sorted(p.ability.current for p in ganhou); print('jogadores de 26 anos com potencial 160-170:', len(xs), 'CA quartis', [xs[int(len(xs)*f)] for f in (.1, .25, .5, .75, .9)] if xs else None)
rec = hoje-datetime.timedelta(days=150); G = {}
for k, c in enumerate(M): G.setdefault(c[0]+'>'+c[2], []).append(k)
base = {g: min(L[k].nivel(o0[k]) for k in ks) for g, ks in G.items()}; cand = {}
for g, ks in G.items():
    l = L[ks[0]]; Z = []
    for p in todos:
        if eu.uid in (p.club_uid, p.loan_parent_club_uid) or p.on_loan or not p.club_uid or p.ability.current < 120 or (p.age or 99) > 30 or not l.serve(p): continue
        if p.reputation.current > eu.reputation+250 or (p.contract and (p.contract.wage or 0) > 60000) or (p.club_join_date and p.club_join_date > rec): continue
        pr = C.custo(p); n = l.nivel(p)
        if pr is None or n < base[g]+4: continue
        Z.append(((n-base[g])*W[ks[0]], pr*R/1e6, n, p))
    Z.sort(key=lambda z: (z[1], -z[0])); F = []; best = 0
    for z in Z:
        if z[0] > best: F.append(z); best = z[0]
    cand[g] = F
def melhor(verba, passo=2):
    N = int(verba/passo); dp = [(0, ())]*(N+1)
    for g, F in cand.items():
        nd = list(dp)
        for z in F:
            c = max(1, int(-(-z[1]//passo)))
            for b in range(c, N+1):
                v = dp[b-c][0]+z[0]
                if v > nd[b][0]+1e-9: nd[b] = (v, dp[b-c][1]+((g, z),))
        dp = nd
    return dp[N]
def p_(p):
    c = C.clausula(p); return f"{p.name} ({p.age}, {p.club_short_name or p.club_name}, {nac.get(p.nation_id)}{'/'+'/'.join(str(nac.get(n)) for n in p.second_nation_ids) if p.second_nation_ids else ''}) CA {p.ability.current}/{p.ability.potential}, valor R${(p.transfer_value or 0)*R/1e6:.0f}M {'cláusula R$%.0fM %s' % (c[0]*R/1e6, c[1]) if c else ''}, sal £{p.contract.wage if p.contract else 0}, rep {p.reputation.current}, clube rep {p.club_reputation}, entrou {p.club_join_date}"
for v in (25, 50, 75, 100, 175, 280, 350, 450):
    g, e = melhor(v); print(f'\nVERBA R${v}M: +{g:.3f} xG/jogo, gasta R${sum(z[1] for _, z in e):.0f}M, salários £{sum(z[3].contract.wage or 0 for _, z in e)/1e3:.0f}k/sem')
    for a, z in e: print(f'   {a} {base[a]:.0f}->{z[2]:.0f} +{z[0]:.3f} R${z[1]:.0f}M', p_(z[3]))
print('\nALVOS JÁ CITADOS')
for n in ('Vinicius Tobias', 'Rui Araki', 'Josué Caicedo', 'Adrià Altimira', 'Alejandro Catena', 'Dodo'):
    for p in todos:
        if p.name == n and p.ability.current > 110: print('  ', p_(p))
print('extracomunitários no plantel:', [(p.name, nac.get(p.nation_id), [nac.get(n) for n in p.second_nation_ids]) for p in el if p.team_id == eu.teams[0].team_id and nac.get(p.nation_id) not in ('Spain', 'Espanha')])

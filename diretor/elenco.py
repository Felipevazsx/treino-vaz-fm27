"""Ficar, vender ou emprestar, para todo o plantel. python elenco.py <save.fm> <pasta lugares>. R$ = libra x 6.6.
Para cada jogador: perda de xG se sair, previsão de CA (curva idade/potencial tirada dos jogadores do próprio save) e o melhor onze que o dinheiro dele compra."""
import sys, datetime, statistics as st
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
    MIN = {}
    for e in s.player_season_stats():
        if str(e.kind.label if hasattr(e.kind, 'label') else e.kind).split('.')[-1] == 'overall': MIN[e.player_uid] = (e.minutes, round(e.average_rating or 0, 2))
J = C.postos(tat); i = next(k for k, x in enumerate(J) if x[0] == 'MR'); j = next(k for k, x in enumerate(J) if x[0] == 'DM' and x[2] == 'DR')
M = list(J); M[i] = ('MR', None, 'DR'); M[j] = ('DM', None, 'DM'); L = [C.Posto(c, todos) for c in M]; W = [C.PESO[C.setor(c[0], c[2])] for c in M]
rot = [c[0]+'>'+c[2] for c in M]; pri = {g: rot.index(g) for g in rot}
meus = [p for p in todos if eu.uid in (p.club_uid, p.loan_parent_club_uid)]
el = [p for p in todos if (p.club_uid == eu.uid and not (p.on_loan and p.loan_parent_club_uid == eu.uid) or p.on_loan and p.team_club_uid == eu.uid) and p.ability.current >= 80]
NV = {}
def nv(p, k):
    x = (p.uid, rot[k])
    if x not in NV: NV[x] = L[k].nivel(p)
    return NV[x]
def forca(x):
    from desktop_ideal_squad import assign
    o = [x[a] for a in assign([[nv(p, k) for p in x] for k in range(11)])]; return sum(w*nv(p, k) for k, (w, p) in enumerate(zip(W, o))), o
f0, o0 = forca(el); tit = {p.uid: k for k, p in enumerate(o0)}
# curva: CA/potencial mediano por idade, entre jogadores de clubes de nível parecido
curva = {}
for a in range(15, 36):
    r = [p.ability.current/p.ability.potential for p in todos if p.age == a and p.ability.potential and 110 <= p.ability.potential <= 170 and (p.club_reputation or 0) >= 5500]
    curva[a] = st.median(r) if len(r) > 20 else None
def prev(p, anos):
    a, b = curva.get(p.age), curva.get(min(35, p.age+anos)); return round(min(p.ability.potential, p.ability.current+((b or 0)-(a or 0))*p.ability.potential)) if a and b else p.ability.current
rec = hoje-datetime.timedelta(days=150)
CAND = {g: [] for g in pri}
for p in todos:
    if eu.uid in (p.club_uid, p.loan_parent_club_uid) or p.on_loan or not p.club_uid or p.ability.current < 120 or (p.age or 99) > 30: continue
    if p.reputation.current > eu.reputation+250 or (p.contract and (p.contract.wage or 0) > 60000) or (p.club_join_date and p.club_join_date > rec): continue
    pr = C.custo(p)
    if pr is None: continue
    for g, k in pri.items():
        if L[k].serve(p): CAND[g].append((pr*R/1e6, nv(p, k), p))
for g in CAND:
    best = 0; F = []
    for z in sorted(CAND[g], key=lambda z: (z[0], -z[1])):
        if z[1] > best: F.append(z); best = z[1]
    CAND[g] = F
def compra(o, verba, passo=2):
    N = int(verba/passo); dp = [(0, ())]*(N+1)
    for g, k0 in pri.items():
        base = min(nv(o[k], k) for k in range(11) if rot[k] == g); nd = list(dp)
        for pr, n, p in CAND[g]:
            if n < base+4: continue
            c = max(1, int(-(-pr//passo))); v0 = (n-base)*W[k0]
            for b in range(c, N+1):
                v = dp[b-c][0]+v0
                if v > nd[b][0]+1e-9: nd[b] = (v, dp[b-c][1]+((p, g, round(base), round(n), round(pr)),))
        dp = nd
    return dp[N]
print('curva CA/potencial por idade', {a: round(v, 2) for a, v in curva.items() if v}); print('onze', [(rot[k], p.name, round(nv(p, k))) for k, p in enumerate(o0)])
print('nome|idade|CA/PA|prev 1a/3a|papel|min,nota|valor R$M|sal £k|perda se sair|saldo reinvestindo 50%|100%|o que 50% compra')
for p in sorted(meus, key=lambda p: -p.ability.current):
    if p.ability.current < 95 and (p.ability.potential or 0) < 140: continue
    fora = p.on_loan and p.loan_parent_club_uid == eu.uid; val = (p.transfer_value or 0)*R/1e6
    f, o = forca([q for q in el if q is not p]); perda = f0-f
    ops = sorted(((nv(p, k), g) for g, k in pri.items() if L[k].serve(p)), reverse=True); ord_ = ''
    if ops: g = ops[0][1]; ord_ = f"{g} {ops[0][0]:.0f}, {1+sum(nv(q, pri[g]) > ops[0][0]+1e-9 for q in el)}º de {rot.count(g)}"
    a, ea = compra(o, val*.5) if val >= 4 else (0, ()); b, _ = compra(o, val) if val >= 2 else (0, ())
    c = p.contract
    print(f"{p.name}{' (EMPRESTADO FORA)' if fora else ' (é do '+str(p.loan_parent_club_name)+')' if p.on_loan else ''}|{p.age}|{p.ability.current}/{p.ability.potential}|{prev(p, 1)}/{prev(p, 3)}|{'TITULAR ' if p.uid in tit else ''}{ord_ or 'sem lugar: '+'/'.join(p.natural_positions)}|{MIN.get(p.uid, '-')}|{val:.0f}|{(c.wage or 0)/1e3 if c else 0:.0f}|{perda:.3f}|{a-perda:+.3f}|{b-perda:+.3f}|" + '; '.join(f"{q.name} {g} {x}->{y} R${pr}M" for q, g, x, y, pr in ea))

"""Relatório semanal de toda a direção e equipa técnica, lido do save (só leitura; não vende nem compra).
   python semanal.py <pasta dos saves ou .fm> <saída diretor.txt>
Escreve diretor.txt (completo), diretor-painel.txt (resumo para o painel; 1ª linha = data do save) e diretor-estado.json (para comparar com a semana seguinte).
Valores em reais, à taxa que o jogo usa no ecrã (R$ 6,97 por libra: 150M de libras aparecem como R$1,05MM e 300M como R$2,09MM)."""
import sys, os, json, datetime, statistics as st
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'contratacoes'))
import contratar as C
import tecnica, emprestimos as E
TAXA = 6.97
JOIA_MESES = 30        # v1.37.0: um jovem de potencial renova-se dois anos e meio antes; quanto mais cresce, mais caro fica
SALARIO_MAX, MARGEM_REP, IDADE_MAX = 60000, 250, 27      # salário (libras/semana), reputação acima da do clube e idade: quem tem até 27 ainda se revende sem perder dinheiro


def na_lista(p):
    """Está na lista de transferências? Campo achado em 26/12/2026 comparando dois saves: só mudou nos quatro que pusemos na lista."""
    return bool(p.contract and (getattr(p.contract, 'unknown', None) or {}).get('e39') == 1)


PISO = {'Yaser Asprilla': 350e6}      # reais: decisão do utilizador, nunca sai por menos


def minimo(p, s, titular, futuro, aperto=False):
    """(% do valor a partir da qual o plugin aceita vender, pode ser emprestado). Quanto mais falta faz, mais caro.
    aperto = conta negativa e a cair: quem já está na lista sai pelo valor de mercado, mesmo sendo titular."""
    v = (p.transfer_value or 0)*TAXA
    pct = (60 if v < 1e7 else 90) if s == 'NA LISTA' else 90 if s == 'VENDER' else 125 if s == 'OUVIR' else 200 if futuro else 150 if titular else 125 if v >= 3e7 else 100
    if titular and not (aperto and s == 'NA LISTA'): pct = max(pct, 110)
    if p.name in PISO: pct = max(150, round(115*PISO[p.name]/v)+1) if v else 999      # folga: o valor ao vivo no jogo pode ser mais baixo do que o do save
    return pct, s == 'EMPRESTAR'


def pedido(saldo, ritmo):
    """Centro de treinos e formação. O save não diz o nível atual deles, só o dinheiro: pedir com a conta negativa costuma dar um não."""
    if (saldo or 0) < 0: return f'ainda não: conta em {reais(saldo)}. Quando ficar positiva, pedir o centro de treinos e depois a formação'
    if ritmo is not None and ritmo < 0: return f'ainda não: o clube perde {reais(-ritmo)} num mês normal'
    return 'pode pedir: primeiro melhorar o centro de treinos, depois as instalações dos jovens'


def reais(v):
    if v is None: return '?'
    r = v*TAXA; s = '-' if r < 0 else ''; r = abs(r)
    return f'{s}R${r/1e6:.0f}M' if r >= 1e7 else f'{s}R${r/1e6:.1f}M'.replace('.', ',') if r >= 1e6 else f'{s}R${r/1e3:.0f} mil'


def ler(origem):
    import desktop_save_compat; desktop_save_compat.install(); C.reparar_leitor()
    import fmsave
    origem = Path(origem)
    if origem.is_dir(): origem = max((f for f in origem.glob('*.fm') if 'overwrite backup' not in f.name), key=lambda f: f.stat().st_mtime)
    with fmsave.open(origem) as s:
        d = dict(hoje=s.info.game_date); cl = {c.uid: c for c in s.clubs()}; eu = d['eu'] = cl[s.managed_clubs()[0].club_uid]
        gen = lambda u: cl[u].gender.raw if u in cl and cl[u].gender else None
        d['todos'] = [p for p in s.players() if p.name and p.ability.current and (p.club_uid is None or gen(p.team_club_uid or p.club_uid) == eu.gender.raw)]
        d['taticas'] = [t for t in s.tactics() if t.team_id == eu.teams[0].team_id]; d['tatica'] = min(d['taticas'], key=lambda t: t.index)
        d['fin'] = [f for f in s.finances() if f.club_uid == eu.uid]; d['contas'] = d['fin'][-1] if d['fin'] else None; d['save'] = origem.name
        try: reg = s._context.player_records(); d['ficha'] = {u: (reg.pindexes[i]+1) | 0x01000000 for u, i in reg.position_by_uid.items()}
        except Exception as e: raise RuntimeError(f'não liguei os jogadores do save aos do jogo ({e}); sem isso os preços mínimos saíam vazios') from e
        d['clube_ficha'] = {u: i | 0x03000000 for i, u in s._context.club_index().uid_by_club_index.items()}      # visto em duas carreiras: 175 -> 50331823, 5456 -> 50337104
        d['clubes'] = cl; d['staff'] = list(s.staff()); d['livres'] = [x for x in s.staff_candidates() if str(x.employment) == 'free_agent']; d['lesoes'] = list(s.injuries()); d['min'] = {}
        try: d['treinos'] = [t for t in s.training() if t.club_uid == eu.uid]
        except Exception as e: d['treinos'] = []; C.avisar(f'não li quem treina cada área ({e})')
        for e in s.player_season_stats():
            k = str(e.kind.label if hasattr(e.kind, 'label') else e.kind).split('.')[-1]
            if k == 'overall': d['min'][e.player_uid] = (e.minutes or 0, e.average_rating)
    return d


class Plantel:
    def __init__(self, d):
        from desktop_ideal_squad import assign
        self.assign = assign; eu, todos = d['eu'], d['todos']
        self.J = C.postos(d['tatica']); self.L = [C.Posto(c, todos) for c in self.J]; self.W = [C.PESO[C.setor(c[0], c[2])] for c in self.J]
        self.rot = [C.rotulo(c) for c in self.J]; self.pri = {g: self.rot.index(g) for g in self.rot}; self.cache = {}
        self.meus = [p for p in todos if eu.uid in (p.club_uid, p.loan_parent_club_uid)]
        fora = lambda p: p.on_loan and p.loan_parent_club_uid == eu.uid
        self.el = [p for p in todos if p.ability.current >= 80 and (p.club_uid == eu.uid and not fora(p) or p.on_loan and p.team_club_uid == eu.uid)]
        self.f0, self.onze = self.forca(self.el)

    def nv(self, p, k):
        x = p.uid, self.rot[k]
        if x not in self.cache: self.cache[x] = self.L[k].nivel(p)
        return self.cache[x]

    def forca(self, x):
        o = [x[a] for a in self.assign([[self.nv(p, k) for p in x] for k in range(11)])]
        return sum(w*self.nv(p, k) for k, (w, p) in enumerate(zip(self.W, o))), o


def candidatos(P, d):
    """Por posto, os jogadores ao nosso alcance que dão mais nível por cada preço."""
    eu, rec = d['eu'], d['hoje']-datetime.timedelta(days=150); S = {g: [] for g in P.pri}
    for p in d['todos']:
        if eu.uid in (p.club_uid, p.loan_parent_club_uid) or p.on_loan or p.ability.current < 115 or (p.age or 99) > IDADE_MAX: continue
        if p.reputation.current > eu.reputation+MARGEM_REP or (p.contract and (p.contract.wage or 0) > SALARIO_MAX) or (p.club_uid and p.club_join_date and p.club_join_date > rec): continue
        pr = C.custo(p)
        if pr is None: continue
        for g, k in P.pri.items():
            if P.L[k].serve(p): S[g].append((pr*TAXA/1e6, P.nv(p, k), p))
    for g in S:
        F, best = [], 0
        for z in sorted(S[g], key=lambda z: (z[0], -z[1])):
            if z[1] > best: F.append(z); best = z[1]
        S[g] = F
    return S


def compra(P, onze, cand, verba, passo=1):
    """Melhor conjunto de reforços (um por posto) para `verba` em milhões de reais. Devolve (ganho de xG, reforços)."""
    N = max(0, int(verba/passo)); dp = [(0, ())]*(N+1)
    for g, k0 in P.pri.items():
        k = min((k for k in range(11) if P.rot[k] == g), key=lambda k: P.nv(onze[k], k)); base = P.nv(onze[k], k); nd = list(dp)
        for pr, n, p in cand[g]:
            if n < base+4: continue
            c = int(-(-pr//passo)); v0 = (n-base)*P.W[k0]
            for b in range(c, N+1):
                v = dp[b-c][0]+v0
                if v > nd[b][0]+1e-9: nd[b] = (v, dp[b-c][1]+((p, g, onze[k], v0, pr),))
        dp = nd
    return dp[N]


def main(origem, saida):
    saida = Path(saida); C.LUGARES = saida.with_name('escalacao-lugares.txt')
    d = ler(origem) if not isinstance(origem, dict) else origem; P = Plantel(d); hoje, eu = d['hoje'], d['eu']
    est = saida.with_name('diretor-estado.json')
    # guarda duas fotografias: a desta semana e a anterior, para o botão poder correr várias vezes sem perder a comparação
    try: fotos = json.loads(est.read_text(encoding='utf-8'))
    except FileNotFoundError: fotos = {}
    except ValueError as e: fotos = {}; os.replace(est, est.with_suffix('.estragado')); C.avisar(f'a fotografia da semana anterior estava estragada ({e}); guardei-a à parte e esta semana não há comparação')
    ant = fotos.get('atual', {}); dias = (hoje-datetime.date.fromisoformat(ant['data'])).days if ant else 0
    if ant and 0 <= dias < 6: ant = fotos.get('anterior', {})
    elif dias < 0: ant = {}         # voltaste a um save mais antigo
    f = d['fin'][-1]; verba = max(0, f.transfer_budget_remaining or 0)
    ritmo = st.median(m) if (m := [x.net for x in d['fin'][-6:] if x.net is not None]) else None      # mediana: ignora o mês do prémio ou de uma venda grande
    folga = (f.wage_budget_weekly or 0)-(f.wage_payroll_weekly or 0)
    cand = candidatos(P, d); tit = {p.uid for p in P.onze}; fora = lambda p: p.on_loan and p.loan_parent_club_uid == eu.uid
    # curva de crescimento tirada dos jogadores do próprio save
    curva = {}
    for a in range(15, 36):
        r = [p.ability.current/p.ability.potential for p in d['todos'] if p.age == a and p.ability.potential and 110 <= p.ability.potential <= 170 and (p.club_reputation or 0) >= 5500]
        curva[a] = st.median(r) if len(r) > 20 else None
    def daqui(p, anos):
        a, b = curva.get(p.age), curva.get(min(35, (p.age or 0)+anos))
        return round(min(p.ability.potential, p.ability.current+(b-a)*p.ability.potential)) if a and b and p.ability.potential else p.ability.current
    ref = max((d['min'].get(p.uid, (0,))[0] for p in P.el), default=0)      # quem mais jogou: medida do tempo de jogo possível
    G = {k: [] for k in ('LISTA', 'VENDER', 'OUVIR', 'EMPRESTAR', 'RENOVAR', 'USAR')}; tudo = []; M = []; ordens = []
    grupos = E.por_clube(d['todos']); chao = E.chao(P.el); onde = {}
    for p in P.meus:
        if p.club_uid == eu.uid and E.serve(p, chao, d['min'].get(p.uid, (0,))[0], ref) and p.name not in PISO and not na_lista(p):
            c = E.onde_joga(p, grupos, eu.uid)
            if len(c) >= E.CLUBES_MIN: onde[p.uid] = c
    def emprestar(p): G['EMPRESTAR'].append((p.ability.potential, f"{p.name} ({p.age}), {p.ability.current} hoje, pode chegar a {p.ability.potential}: {d['min'].get(p.uid, (0,))[0]} minutos cá, jogava em {len(onde[p.uid])} clubes")); ordens.append((p, 'EMPRESTAR'))
    for p in sorted(P.meus, key=lambda p: -p.ability.current):
        if p.uid in onde and p.ability.current < 95: emprestar(p); M.append((p, *minimo(p, 'EMPRESTAR', False, True))); continue
        if p.ability.current < 95 and (p.ability.potential or 0) < 140:
            if not p.on_loan: M.append((p, *minimo(p, 'fica', False, False)))
            continue
        do_clube = not (p.on_loan and not fora(p)); val = p.transfer_value or 0; c = p.contract; mn, nota = d['min'].get(p.uid, (0, None))
        perda = P.f0-P.forca([q for q in P.el if q is not p])[0] if p.uid in tit else 0
        ops = sorted(((P.nv(p, k), g) for g, k in P.pri.items() if P.L[k].serve(p)), reverse=True); g = ops[0][1] if ops else None
        lugar = 1+sum(P.nv(q, P.pri[g]) > ops[0][0]+1e-9 for q in P.el) if g else 99; vagas = P.rot.count(g) if g else 0
        meses = round((c.end-hoje).days/30.4) if c and c.end else None; f3 = daqui(p, 3); pot = p.ability.potential or 0
        futuro = pot >= 145 and (p.age or 99) <= 22 or f3 >= p.ability.current+12
        s = 'fica'
        if fora(p): s = 'emprestado'
        elif not do_clube: s = 'é de outro clube'
        elif p.name in PISO: s = 'OUVIR'; G[s].append((val, f"{p.name} ({p.age}): só acima de {reais(PISO[p.name]/TAXA)}, fora da lista"))
        elif na_lista(p): s = 'NA LISTA'; G['LISTA'].append((val, f"{p.name}: vale {reais(val)}, não aceitar menos de {reais(val*.9)}"+(' (ATENÇÃO: é do melhor onze)' if p.uid in tit else '')))
        elif p.uid in onde and p.uid not in tit and lugar > vagas+1: s = 'EMPRESTAR'; emprestar(p)
        elif p.uid not in tit and lugar > 2*vagas and not futuro and (p.age or 0) >= 20 and mn < .35*ref and val*TAXA >= 3e6: s = 'VENDER'; G[s].append((val, f"{p.name} ({p.age}), vale {reais(val)}: " + (f"é o {lugar}º para {g.lower()}, só há {vagas} lugar{'es' if vagas > 1 else ''}" if g else 'não tem lugar na tática')+'; há melhores para o lugar'))
        elif val*TAXA >= 3e7:
            ganho = compra(P, P.forca([q for q in P.el if q is not p])[1], cand, val*.5*TAXA/1e6, 2)[0]-perda
            if p.uid not in tit and ganho > .08: s = 'OUVIR'; G[s].append((val, f"{p.name} ({p.age}): só acima de {reais(val*1.25)}; não está no melhor onze"))
        if do_clube and not fora(p) and (s == 'VENDER' or p.name in PISO): ordens.append((p, 'TIRAR' if p.name in PISO else s))      # quem tem piso nunca vai para a lista: estar lá baixa o preço
        if do_clube: M.append((p, *minimo(p, s, p.uid in tit or mn >= .35*ref > 0, futuro, bool(ritmo and ritmo < 0 and f.balance < 0))))
        if do_clube and not fora(p) and meses is not None and (meses <= 14 or meses <= JOIA_MESES and pot >= chao+10 and (p.age or 99) <= 22) and s not in ('VENDER', 'NA LISTA') and (p.uid in tit or futuro or lugar <= 2*vagas): G['RENOVAR'].append(((1e6 if pot >= chao+10 and (p.age or 99) <= 22 else 0)-meses+perda*1000+p.ability.current, f"{p.name} ({p.age}): contrato acaba em {c.end:%m/%Y}" + (f', joia {p.ability.current}/{pot}, renovar já enquanto é barato' if pot >= chao+10 and (p.age or 99) <= 22 else '') + (', é do melhor onze' if p.uid in tit else '')))
        if p.uid in tit and do_clube and mn < 300 and hoje.month in (10, 11, 12, 1, 2, 3, 4): G['USAR'].append((perda, f"{p.name}: está no melhor onze e só tem {mn} minutos"))
        a = ant.get('ca', {}).get(str(p.uid)); dif = f" ({p.ability.current-a:+d})" if a and a != p.ability.current else ''
        tudo.append(f"  {p.name} ({p.age}) | {p.ability.current}{dif}/{pot or '?'}, em 3 anos {f3} | {'TITULAR ' if p.uid in tit else ''}{f'{g} nível {ops[0][0]:.0f}, {lugar}º para {vagas}' if g else 'sem lugar na tática'} | {mn} min{f', nota {nota:.2f}' if nota else ''} | {reais(val)} | {f'contrato {c.end:%m/%Y}' if c and c.end else 'sem data'} | sair custa {perda:.3f} xG/jogo | {s}")
    for v in G.values(): v.sort(key=lambda z: -z[0])
    vendas = sum(v for k in ('LISTA', 'VENDER') for v, _ in G[k])
    planos = [('Com a verba de hoje', verba), ('Se saírem todos os de cima', verba+vendas), ('Se a direção só te der metade das vendas', verba+vendas/2)]
    mud = [f"Dinheiro: {reais(ant['saldo'])} → {reais(f.balance)}"] if ant.get('saldo') is not None else []
    if mud:
        x = sorted(((p.ability.current-ant['ca'][str(p.uid)], p.name) for p in P.meus if str(p.uid) in ant.get('ca', {})), key=lambda z: z[0])
        sobe = [f'{n} +{v}' for v, n in reversed(x) if v > 0][:5]; cai = [f'{n} {v}' for v, n in x if v < 0][:5]
        if sobe: mud.append('Subiram: '+', '.join(sobe))
        if cai: mud.append('Caíram: '+', '.join(cai))
    janela = {1: 'ABERTA (janeiro)', 7: 'ABERTA (verão)', 8: 'ABERTA (verão)'}.get(hoje.month, 'fechada; próxima em '+('janeiro' if hoje.month >= 9 else 'julho'))
    T = ['#JOGADORES E DINHEIRO', f"DINHEIRO: {reais(f.balance)} no último fecho do mês" + (f", num mês normal {'+' if ritmo > 0 else ''}{reais(ritmo)}" if ritmo is not None else '')+f" | verba {reais(verba)} | folga de salários {reais(folga)}/semana"]
    if ritmo and ritmo < 0 and f.balance < 0: T.append('  ATENÇÃO: conta negativa e a cair. Vender antes de comprar.')
    if mud: T.append(f"DESDE {ant['data'][8:10]}/{ant['data'][5:7]}: "+' | '.join(mud))
    for k, t, n in (('LISTA', 'JÁ NA LISTA DE TRANSFERÊNCIAS', 6), ('VENDER', 'VENDER (não fazem falta)', 5), ('OUVIR', 'OUVIR PROPOSTAS', 3), ('EMPRESTAR', 'EMPRESTAR (só para clubes onde joga)', 8), ('RENOVAR', 'RENOVAR CONTRATO', 5)):
        if G[k]: T.append(t); T += ['  '+x for _, x in G[k][:n]]
    ced = E.cedidos([p for p in P.meus if fora(p)], grupos, d['min'])
    if ced: T.append('JÁ EMPRESTADOS'); T += ['  '+x for x in ced]
    T.append(f'CONTRATAR (janela {janela})'); completo = []; vistos = None
    for t, v in planos:
        gan, L = compra(P, P.onze, cand, v*TAXA/1e6); L = sorted(L, key=lambda z: -z[3])
        chave = [z[0].uid for z in L]
        if chave == vistos: continue
        vistos = chave; T.append(f"  {t}, {reais(v)}: "+(', '.join(f"{p.name} ({g.lower()}, {'cláusula ' if C.clausula(p) and C.clausula(p)[0]*TAXA/1e6 <= pr+.01 else 'cerca de ' if pr else 'sem clube'}{f'R${pr:.0f}M' if pr else ''})" for p, g, _, _, pr in L[:3])+f" = +{gan:.2f} xG/jogo, salários {reais(sum(z[0].contract.wage or 0 for z in L if z[0].contract))}/semana" if L else 'ninguém que melhore o onze'))
        completo += [f'{t}: {reais(v)}, +{gan:.3f} xG/jogo']+[f"  {p.name} ({p.age}, {p.club_short_name or p.club_name or 'sem clube'}) {p.ability.current}/{p.ability.potential}, {g} no lugar de {q.name}, R${pr:.0f}M, +{x:.3f} xG, salário {reais(p.contract.wage) if p.contract else '-'}/semana, até {p.contract.end if p.contract else '-'}" for p, g, q, x, pr in L]
    tr, ren, tec = tecnica.analisar(d['staff'], d['livres'], d['clubes'], eu, hoje, reais, TAXA)
    T.append('#EQUIPA TÉCNICA'); T.append('TROCAS QUE MAIS MELHORAM (nota de 0 a 100 no cargo)'); T += tr or ['  ninguém a trocar']; T += ['  Renovar: '+x for x in ren[:3]]
    T.append('TREINADORES POR ÁREA (time principal)'); T += tecnica.areas(d['staff'], d['treinos'], eu) or ['  não consegui ler']
    T.append('PEDIR À DIREÇÃO'); T.append('  '+pedido(f.balance, ritmo))
    A = [x for _, x in G['USAR'][:3]]      # treinador adjunto
    triste = [p for p in P.el if str(p.morale) in ('extremely_poor', 'very_poor', 'poor', 'quite_poor', 'really_poor') and not na_lista(p) and d['min'].get(p.uid, (0,))[0] >= .2*ref]
    if triste: A.append('Moral baixa, falar com: '+', '.join(p.name for p in sorted(triste, key=lambda p: -p.ability.current)[:5]))
    # recrutamento: quem acaba contrato no fim da época e melhora o onze
    fim = datetime.date(hoje.year+(hoje.month >= 7), 6, 30); gr = []
    for p in d['todos']:
        if eu.uid in (p.club_uid, p.loan_parent_club_uid) or p.on_loan or p.ability.current < 115 or (p.age or 99) > 30 or p.reputation.current > eu.reputation+MARGEM_REP or not p.contract or (p.contract.wage or 0) > SALARIO_MAX: continue
        if p.club_uid and not (p.contract.end and p.contract.end <= fim): continue
        for g, k in P.pri.items():
            k1 = min((k for k in range(11) if P.rot[k] == g), key=lambda k: P.nv(P.onze[k], k)); dn = P.nv(p, k)-P.nv(P.onze[k1], k1)
            if P.L[k].serve(p) and dn >= 3: gr.append((dn*P.W[k], f"{p.name} ({p.age}, {p.club_short_name or p.club_name}) {p.ability.current}/{p.ability.potential}: {g.lower()} no lugar de {P.onze[k1].name}, +{dn*P.W[k]:.2f} xG/jogo", p.uid))
    gr.sort(key=lambda z: -z[0]); vis = set(); gr = [z for z in gr if not (z[2] in vis or vis.add(z[2]))]
    T.insert(T.index('#EQUIPA TÉCNICA'), f"SEM TAXA NO VERÃO (assinar a partir de 01/{fim.year}; pagam-se prémio de assinatura e agente)"); i0 = T.index('#EQUIPA TÉCNICA')
    T[i0:i0] = ['  '+x for _, x, _ in gr[:3]] or ['  ninguém que melhore o onze']
    # equipa médica: quem está fora e quem se lesiona muito
    nomes = {p.uid: p for p in P.el}; Md = []; vezes = {}
    for x in d['lesoes']:
        if x.player_uid not in nomes: continue
        if str(x.kind) == 'typed':      # a data é a do regresso previsto
            if x.date is None or x.date > hoje: Md.append(f"{nomes[x.player_uid].name}: {x.type_name or 'lesão'}"+(f", volta por volta de {x.date:%d/%m}" if x.date else ''))
        elif x.date and 0 <= (hoje-x.date).days <= 365: vezes[x.player_uid] = vezes.get(x.player_uid, 0)+1
    fr = sorted(((n, nomes[u].name) for u, n in vezes.items() if n >= 3), reverse=True)
    if fr: Md.append('Lesionam-se muito (último ano): '+', '.join(f'{n} {v}x' for v, n in fr[:4])+'. Não jogar com condição abaixo de 85%')
    # preparação física
    Pf = []; frios = sorted((p for p in P.onze if p.raw_match_sharpness and p.raw_match_sharpness < 7000), key=lambda p: p.raw_match_sharpness)
    if frios: Pf.append('Sem ritmo, dar minutos: '+', '.join(f'{p.name} {p.raw_match_sharpness//100}%' for p in frios[:5]))
    cansa = sorted((p for p in P.onze if p.raw_condition and p.raw_condition < 8000), key=lambda p: p.raw_condition)
    if cansa: Pf.append('Cansados no dia do save, descansar: '+', '.join(f'{p.name} {p.raw_condition//100}%' for p in cansa[:5]))
    k = min((k for k in range(11)), key=lambda k: P.nv(P.onze[k], k)); A.append(f"Posto mais fraco do onze: {P.rot[k].lower()}, {P.onze[k].name} (nível {P.nv(P.onze[k], k):.0f})")
    T.append('#CAMPO E MÉDICOS')
    for t, L in (('TREINADOR ADJUNTO: ONZE', A), ('PREPARAÇÃO FÍSICA', Pf), ('EQUIPA MÉDICA', Md)): T.append(t); T += ['  '+x for x in L] or ['  tudo em ordem']
    cab = f"DIRETOR - {eu.name} - save de {hoje:%d/%m/%Y}"
    S = [cab, '']+T+['', '######## REFORÇOS EM DETALHE ########']+completo+['', 'MELHOR ONZE (sem contar cansaço): '+', '.join(f'{r}: {p.name} {P.nv(p, k):.0f}' for k, (r, p) in enumerate(zip(P.rot, P.onze))), '', '######## PLANTEL ########']+tudo+['', '######## EQUIPA TÉCNICA ########']+tec+['',
         'Preço = valor + 25%, ou a cláusula se for mais barata. Não consigo ler no save: interesse do jogador, propostas abertas, quanto a direção liberta de cada venda, indemnização para tirar um técnico de outro clube.', '']
    foto = dict(data=str(hoje), saldo=f.balance, ca={str(p.uid): p.ability.current for p in P.meus})
    estado = dict(atual=fotos['atual'] if fotos.get('atual') and 0 <= dias < 6 else foto, anterior=ant)
    # uma linha curta para o aviso no ecrã: só o que pede uma decisão
    so = lambda k: G[k][0][1].split(' (')[0].split(':')[0]
    av = ' | '.join([f'{t}: {so(k)}'+(f' +{len(G[k])-1}' if len(G[k]) > 1 else '') for k, t in (('RENOVAR', 'Renovar'), ('VENDER', 'Vender'), ('EMPRESTAR', 'Emprestar'), ('USAR', 'Dar minutos')) if G[k]]) or 'Nada urgente esta semana'
    acc = [(d['ficha'][p.uid], o, p.name) for p, s in ordens for o in [s] if p.uid in d['ficha']]
    lista = [f"CLUBE\t{d['clube_ficha'][eu.uid]}"]+[f"{d['ficha'][p.uid]}\t{','.join(str(d['clube_ficha'][c]) for c in onde[p.uid])}" for p, o in ordens if o == 'EMPRESTAR' and p.uid in d['ficha']]
    for a, t in ((saida.with_name('emprestimos-clubes.txt'), '\n'.join(lista)+'\n'), (saida.with_name('diretor-accoes.txt'), ''.join(f'{i}\t{o}\t{n}\n' for i, o, n in acc)), (saida.with_name('propostas-minimos.txt'), ''.join(f'{d["ficha"][p.uid]}\t{pc}\t{int(em)}\t{p.name}\n' for p, pc, em in M if p.uid in d['ficha'])), (saida.with_name('diretor-aviso.txt'), av+'\n'), (saida, '\n'.join(S)), (saida.with_name('diretor-painel.txt'), '\n'.join([f'{hoje:%d/%m/%Y}']+T)+'\n'), (est, json.dumps(estado))):
        x = a.with_suffix('.tmp'); x.write_text(t, encoding='utf-8'); os.replace(x, a)
    # as contratações saem da mesma leitura
    try: C.main(d, saida.with_name('contratacoes.txt'))
    except Exception as e: C.avisar(f'a lista de contratações não foi atualizada ({e})')
    if C.AVISOS: S += [f'AVISO: {x}' for x in C.AVISOS]; x = saida.with_suffix('.tmp'); x.write_text('\n'.join(S), encoding='utf-8'); os.replace(x, saida)
    return S


if __name__ == '__main__':
    try: print('\n'.join(main(sys.argv[1], sys.argv[2])))
    except Exception as erro:
        Path(sys.argv[2]).write_text(f'ERRO no relatório do diretor: {erro}\n', encoding='utf-8'); raise

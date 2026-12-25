"""Sugestão de onze e banco para o próximo jogo, lida do save do FM27 (só leitura).
   python escalar.py <pasta dos saves ou arquivo .fm> <arquivo de saída .txt>
Regras do treinador: jogam sempre os melhores; pelo menos 3 jovens da casa (até 21 anos) no onze, os que custam menos nível;
quem já tem minutos no time principal (conhece a tática) leva vantagem. Sem rodízio por adversário fraco: só sai quem não está em condições.
Nível do posto = o do contratar.py (habilidade atual + posição + atributos da função) menos os descontos de estado abaixo.
Os descontos são estimativas minhas, não medidas no motor."""
import sys, os, itertools, datetime, warnings
from pathlib import Path
warnings.simplefilter('ignore')
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'contratacoes'))
import contratar as C

JOVENS, IDADE_JOVEM, BANCO = 3, 21, 12
COND_MIN = 75          # abaixo disto não começa o jogo
MORAL = {'extremely_poor': 4, 'very_poor': 3, 'poor': 2}


def ler(origem):
    import desktop_save_compat; desktop_save_compat.install()
    import fmsave
    origem = Path(origem)
    if origem.is_dir():
        origem = max((f for f in origem.glob('*.fm') if 'overwrite backup' not in f.name), key=lambda f: f.stat().st_mtime)
    with fmsave.open(origem) as s:
        hoje = s.info.game_date; clubes = {c.uid: c for c in s.clubs()}
        eu = clubes[s.managed_clubs()[0].club_uid]; eq = eu.teams[0].team_id
        gen = lambda u: clubes[u].gender.raw if u in clubes and clubes[u].gender else None
        todos = [p for p in s.players() if p.name and p.ability.current and p.ability.current >= 80
                 and (p.club_uid is None or gen(p.team_club_uid or p.club_uid) == eu.gender.raw)]
        meus = [p for p in todos if p.club_uid == eu.uid or p.team_id == eq]
        ids = {p.uid for p in meus}
        minutos = {}
        for x in s.player_season_stats():
            if x.player_uid in ids and x.team_id == eq and str(x.kind) == 'overall':
                m, n = minutos.get(x.player_uid, (0, 0)); minutos[x.player_uid] = (m+(x.minutes or 0), n+(x.starts or 0)+(x.substitute_appearances or 0))
        lesao = {x.player_uid: x.type_name or 'lesão' for x in s.injuries() if str(x.kind) == 'typed' and x.player_uid in ids}
        nomes = {t.team_id: c.short_name or c.name for c in clubes.values() for t in c.teams}
        jogo = min((f for f in s.fixtures() if eq in (f.home_team_id, f.away_team_id) and not f.played and f.date >= hoje), key=lambda f: f.date, default=None)
        tatica = min((t for t in s.tactics() if t.team_id == eq), key=lambda t: t.index)
        atual = [x for x in s.selections() if x.team_id == eq]
        try:
            reg = s._context.player_records(); ficha = {u: (reg.pindexes[i]+1) | 0x01000000 for u, i in reg.position_by_uid.items() if u in ids}
        except Exception: ficha = {}
    return dict(save=origem.name, hoje=hoje, clube=eu.uid, nome=eu.name, eq=eq, todos=todos, meus=meus, minutos=minutos, lesao=lesao, jogo=jogo,
                adversario=(nomes.get(jogo.away_team_id if jogo.home_team_id == eq else jogo.home_team_id), jogo.home_team_id == eq) if jogo else None,
                tatica=tatica, atual=atual, ficha=ficha)


def rotulo(c):
    """Nome do lugar pela posição COM bola, que é a que se vê no campo do jogo."""
    n = {'GK': 'Goleiro', 'DC': 'Zagueiro', 'DM': 'Volante', 'MC': 'Meia', 'ST': 'Atacante', 'AMC': 'Meia ofensivo'}.get(c[0])
    n = n or ('Ala ' if c[0][0] in 'MW' else 'Lateral ' if c[0][0] == 'D' else 'Ponta ')+('direito' if c[0][-1] == 'R' else 'esquerdo')
    return n if c[0] == c[2] else f'{n} (sem bola {c[2]})'


def nivel(x, p):
    """Nível no posto. Posição com bola pesa o dobro da sem bola; quem não joga ali com bola fica quase fora."""
    a, b = C.fam(p, x.com), C.fam(p, x.sem)
    return p.ability.current-3*max(0, 15-a)-1.5*max(0, 15-b)*(x.com != x.sem)-(25 if a < 10 else 0)+3*(x.aptidao(p)-x.a-x.b*p.ability.current)


def estado(p, d):
    """(desconto de nível, avisos)"""
    c, r = p.raw_condition/100, p.raw_match_sharpness/100; m, _ = d['minutos'].get(p.uid, (0, 0)); t, a = 0, []
    if c < 90: t += .8*(90-c); a.append(f'condição {c:.0f}%')
    if r < 80: t += .15*(80-r)
    if r < 65: a.append(f'ritmo {r:.0f}%')
    k = MORAL.get(str(p.morale), 0); t += k
    if k: a.append('moral baixa')
    t += 6*max(0, 1-m/600)                      # conhece a tática: desconto some aos 600 minutos no time principal
    if m < 200: a.append(f'pouco habituado à tática ({m} min)')
    return t, a


def fora(p, d):
    """Motivo para não poder começar, ou None."""
    if p.uid in d['lesao']: return 'lesionado ('+d['lesao'][p.uid]+')'
    for s in p.suspensions or ():
        comp = getattr(s, 'competition_id', None)
        if comp is None or d['jogo'] is None or comp == d['jogo'].competition_id: return 'suspenso'
    if p.raw_condition < COND_MIN*100: return f'cansado (condição {p.raw_condition/100:.0f}%)'


def escolher(d):
    from desktop_ideal_squad import assign
    chaves = C.postos(d['tatica']); L = [C.Posto(c, d['todos']) for c in chaves]
    chamados = {x.player_uid for x in d['atual']}      # quem tu já convocaste, mesmo do Sub-19 ou do B
    principal = [p for p in d['meus'] if p.team_id == d['eq'] or p.uid in chamados or d['minutos'].get(p.uid, (0, 0))[0] > 0]
    fora_ = {p.uid: m for p in principal if (m := fora(p, d))}
    E = [p for p in principal if p.uid not in fora_]
    desc = {p.uid: estado(p, d) for p in E}
    val = [[nivel(x, p)-desc[p.uid][0] for p in E] for x in L]
    jovem = lambda p: p.age is not None and p.age <= IDADE_JOVEM and not p.on_loan and p.club_uid == d['clube']
    def resolve(forcar=()):
        t = [[v+(1000 if j in forcar else 0) for j, v in enumerate(l)] for l in val]
        r = list(assign(t)); return sum(val[i][j] for i, j in enumerate(r)), r
    livre_v, livre = resolve(); total, onze = livre_v, livre
    J = [j for j, p in enumerate(E) if jovem(p) and p.ability.potential]
    J = sorted(J, key=lambda j: -max(l[j] for l in val))[:9]
    if sum(j in J for j in livre) < JOVENS and len(J) >= JOVENS:
        # entre os trios, conta um pouco o potencial: 1 ponto de nível por 10 de potencial
        opc = []
        for tri in itertools.combinations(J, JOVENS):
            v, r = resolve(tri)
            if all(j in r for j in tri): opc.append((v+.1*sum(E[j].ability.potential for j in tri), v, r))
        if opc: _, total, onze = max(opc, key=lambda o: o[0])
    return dict(E=E, L=L, chaves=chaves, val=val, desc=desc, fora=fora_, livre=livre, livre_v=livre_v, onze=onze, total=total, jovem=jovem)


def banco(r):
    E, val, ch = r['E'], r['val'], r['chaves']; usados = set(r['onze']); B = []
    resto = lambda: [j for j in range(len(E)) if j not in usados and j not in B]
    gk = next(i for i, c in enumerate(ch) if c[0] == 'GK')
    g = [j for j in resto() if C.fam(E[j], 'GK') >= 15]
    if g: B.append(max(g, key=lambda j: val[gk][j]))
    campo = [i for i in range(11) if i != gk]
    linha = lambda: [j for j in resto() if C.fam(E[j], 'GK') < 15]
    for s in dict.fromkeys(rotulo(ch[i]) for i in campo):          # um suplente por setor
        ii = [i for i in campo if rotulo(ch[i]) == s]
        c = [j for j in linha() if any(C.fam(E[j], ch[i][0]) >= 10 for i in ii)]
        if c and len(B) < BANCO: B.append(max(c, key=lambda j: max(val[i][j] for i in ii)))
    # o resto: os melhores, com um empurrão para jovens de potencial alto
    f = lambda j: max(val[i][j] for i in campo)+(.15*max(0, E[j].ability.potential-130)+4 if r['jovem'](E[j]) and E[j].ability.potential else 0)
    B += sorted(linha(), key=lambda j: -f(j))[:BANCO-len(B)]
    return B


def main(origem, saida):
    C.LUGARES = Path(saida).with_name('escalacao-lugares.txt')      # antes de escolher: posições sem bola lidas do jogo
    d = origem if isinstance(origem, dict) else ler(origem); r = escolher(d); E, val = r['E'], r['val']; B = banco(r)
    adv = f"{d['adversario'][0] or '?'} ({'casa' if d['adversario'][1] else 'fora'}, {d['jogo'].date:%d/%m})" if d['jogo'] else 'sem jogo marcado'
    n = sum(r['jovem'](E[j]) for j in r['onze'])
    S = [f"ONZE para {adv} - {d['tatica'].name} - save de {d['hoje']:%d/%m/%Y}", f"Jovens da casa no onze: {n}" + (f" (custam {r['livre_v']-r['total']:.0f} pontos de nível no total)" if r['total'] < r['livre_v']-.5 else ' (já entram pelo nível)'), '']
    T = [f"{adv}\t{d['hoje']:%d/%m/%Y}\t{n}"]
    def linha(tipo, i, j, onde):
        p = E[j]; m = d['minutos'].get(p.uid, (0, 0))[0]; av = list(r['desc'][p.uid][1])
        if r['jovem'](p): av.insert(0, f'JOVEM, potencial {p.ability.potential}')
        S.append(f"  {onde:<27} {p.name} ({p.age}) CA {p.ability.current} | nível {val[i][j]:.0f} | cond {p.raw_condition/100:.0f}% ritmo {p.raw_match_sharpness/100:.0f}% | {m} min" + (' | '+', '.join(av) if av else ''))
        T.append('\t'.join(map(str, (tipo, i, onde, p.name, p.age, p.ability.current, round(p.raw_condition/100), m, ', '.join(av), d['ficha'].get(p.uid, 0)))))
    for i, j in enumerate(r['onze']): linha('ONZE', i, j, rotulo(r['chaves'][i]))
    S.append('BANCO')
    for j in B:
        i = max((i for i in range(11) if (r['chaves'][i][0] == 'GK') == (C.fam(E[j], 'GK') >= 15)), key=lambda i: val[i][j]); linha('BANCO', i, j, rotulo(r['chaves'][i]))
    S.append('NÃO PODEM COMEÇAR')
    for p in d['meus']:
        if p.uid in r['fora']: S.append(f"  {p.name}: {r['fora'][p.uid]}"); T.append(f"FORA\t\t\t{p.name}\t{p.age}\t{p.ability.current}\t{p.raw_condition//100}\t\t{r['fora'][p.uid]}\t{d['ficha'].get(p.uid, 0)}")
    # comparação com o onze gravado no save
    pos = {p.uid: j for j, p in enumerate(E)}; at = sorted((x for x in d['atual'] if not x.substitute and x.slot is not None and 0 <= x.slot < 11), key=lambda x: x.slot)
    S += ['', 'ONZE GRAVADO NO SAVE']
    for x in at:
        j = pos.get(x.player_uid); S.append(f"  {rotulo(r['chaves'][x.slot]):<27} {x.player_name}" + (f" | nível {val[x.slot][j]:.0f}" if j is not None else ' | '+r['fora'].get(x.player_uid, 'fora do elenco principal')) + ('' if j is None or j in r['onze'] else '  <- sai'))
    if len(at) == 11 and all(x.player_uid in pos for x in at): S.append(f"  soma {sum(val[x.slot][pos[x.player_uid]] for x in at):.0f}; sugerido {r['total']:.0f}; sem a regra dos jovens {r['livre_v']:.0f}")
    saida = Path(saida)
    for f, l in ((saida, S), (saida.with_name('escalacao-painel.txt'), T)):
        t = f.with_suffix('.tmp'); t.write_text('\n'.join(l)+'\n', encoding='utf-8'); os.replace(t, f)
    return d, r, B, S


if __name__ == '__main__':
    try: print('\n'.join(main(sys.argv[1], sys.argv[2])[3]))
    except Exception as erro:
        Path(sys.argv[2]).write_text(f'ERRO na escalação: {erro}\n', encoding='utf-8'); raise

"""Plano de evolução (v1.29.0): quanto falta a cada jogador para o potencial, os minutos de que precisa e quem deve jogar contra quem.
Só contas, sem ler o save (quem lê é o escalar.py).
As metas de minutos, as fronteiras fácil/médio/forte e os limites de xG são escolhas de treinador, não foram medidos no motor."""
import csv, os, statistics as st, datetime
from pathlib import Path

CASA = 3               # jogar em casa vale isto em habilidade média
FACIL, FORTE = -4, 4   # adversário (média dos 11 melhores, já com o campo) menos o nosso onze disponível
# quantos entram para ganhar minutos, quanto xG por jogo se aceita perder ao todo e quantos pontos de nível cada um pode ter a menos do que o titular
REGRAS = {'FORTE': (0, 0, 0), 'MÉDIO': (2, .06, 15), 'FÁCIL': (4, .15, 25)}
IDADE_MAX, FALTA_MIN = 24, 8
MARGEM = 15            # o potencial tem de chegar pelo menos a isto abaixo dos nossos 11 melhores: os outros nunca vão jogar aqui
META = ((18, .35), (21, .45), (24, .60))      # parte dos minutos do mais usado que cada idade precisa; medido em 01/01/2027: abaixo de 15% não se nota, de 35% para cima rende (ver diretor/emprestimos.py)
AVISOS = []            # o que não se conseguiu ler; o escalar.py escreve-os no relatório
DIAS_PARADO = 90       # sem subir durante isto = o plano não está a render
# v1.37.0: parte do que falta para o potencial que se ganha por mês, (até à idade, sem jogar, a jogar 35% ou mais). Medido entre dois saves com um mês de diferença.
# A coluna "sem jogar" bateu certo com jogadores seguidos durante 39 meses (17 a 18 anos); a coluna "a jogar" ainda não foi confirmada num prazo longo: é estimativa.
RITMO = ((18, .0206, .0525), (20, .0101, .0476), (22, .0049, .0230), (24, .0112, .0188))
PERTO = 5              # a estes pontos do potencial conta como lá chegado


def prever(idade, ca, pa, parte, meses):
    """Habilidade daqui a `meses`, se jogar esta parte (0 a 1) dos minutos de que precisa. Depois dos 24 não há medição: fica parado."""
    falta = max(0, pa-ca)
    for m in range(meses):
        t = next((x for x in RITMO if idade+m/12 < x[0]+1), None)
        if t: falta *= 1-(t[1]+(t[2]-t[1])*min(1, max(0, parte)))
    return pa-falta


def chega(idade, ca, pa, parte):
    """Idade em que fica a PERTO pontos do potencial, ou None se não chega até aos 24."""
    return next((idade+m//12 for m in range(0, max(0, (25-idade)*12)) if pa-prever(idade, ca, pa, parte, m) <= PERTO), None)


def atrasa(x):
    """O que o está a travar, por ordem de peso."""
    p, r = x['p'], []
    if x.get('por_inscrever'): r.append('não está inscrito')
    if x['emprestado'] and not x['outros']: r.append('sem minutos registados lá')      # há ligas que o save não conta
    elif x['meta'] and x['minutos']+x['outros'] < .8*x['meta']: r.append('poucos minutos')
    if (p.personality.professionalism or 10) < 12: r.append(f'profissionalismo {p.personality.professionalism}')
    if x['subiu'] is not None and x['subiu'] <= 0: r.append('treina e não sobe')
    return r


def previsao(x):
    p = x['p']; parte = min(1, (x['minutos']+x['outros'])/x['meta']) if x['meta'] else 0; ca, pa = p.ability.current, p.ability.potential
    v = lambda f: round(prever(p.age, ca, pa, f, 12)); i = chega(p.age, ca, pa, parte); j = chega(p.age, ca, pa, 1)
    fim = f'chega perto do potencial aos {i}' if i else 'a este ritmo não chega ao potencial até aos 24'
    if j and j != i: fim += f' (a jogar, aos {j})'
    t = atrasa(x); return f"previsão para daqui a um ano: {v(parte)}"+(f', a jogar {v(1)}' if v(1) > v(parte) else '')+f"; {fim}"+(f" | trava: {', '.join(t)}" if t else '')


def pronto(x, custos):
    """v1.37.0: já pode ter minutos no principal sem prejudicar o jogo (pelo menos contra adversários fáceis)?"""
    return not x['emprestado'] and not x.get('por_inscrever') and x['ordem'] not in ('VENDER', 'EMPRESTAR') and any(cabe(c, 'FÁCIL') for c in custos or ())


def curva(todos):
    """Parte do potencial que o jogador do meio já atingiu em cada idade, tirada dos clubes do próprio save."""
    r = {}
    for a in range(15, 36):
        x = [p.ability.current/p.ability.potential for p in todos if p.age == a and p.ability.potential and 130 <= p.ability.potential <= 175 and (p.club_reputation or 0) >= 5500]
        if len(x) > 20: r[a] = st.median(x)
    return r


def adversario(rivais, nosso, casa, clube=None):
    """(FÁCIL, MÉDIO ou FORTE; média dos 11 melhores deles). Sem dados conta como FORTE: na dúvida jogam os melhores."""
    ca = sorted((p.ability.current for p in rivais if p.ability.current and not (p.on_loan and p.team_club_uid not in (None, clube))), reverse=True)[:11]
    if len(ca) < 11: return 'FORTE', None
    m = sum(ca)/11; dif = m-nosso+(-CASA if casa else CASA)
    return ('FORTE' if dif > FORTE else 'FÁCIL' if dif <= FACIL else 'MÉDIO'), m


def meta(idade, ref):
    return round(next((f for a, f in META if idade <= a), 0)*ref)


def ler_historico(f, save, hoje):
    """{uid: [(dia, habilidade)]}, só deste save e sem o que ficou "no futuro" se se voltou a um save antigo."""
    r = {}
    try:
        with open(f, encoding='utf-8', newline='') as h:
            for s, dia, uid, ca in csv.reader(h, delimiter=';'):
                dia = datetime.date.fromisoformat(dia)
                if s == save and dia < hoje: r.setdefault(int(uid), []).append((dia, int(ca)))
    except FileNotFoundError: pass
    except (OSError, ValueError) as e: AVISOS.append(f'não li o histórico de evolução todo ({e})')
    return r


def gravar_historico(f, save, dia, jogadores):
    """Uma fotografia por dia de save. Tira as deste save com data igual ou posterior. Se existir e não se conseguir ler, falha: gravar por cima apagava-o."""
    linhas = []
    try:
        with open(f, encoding='utf-8', newline='') as h: linhas = [x for x in csv.reader(h, delimiter=';') if len(x) == 4 and not (x[0] == save and x[1] >= dia.isoformat())]
    except FileNotFoundError: pass
    linhas += [[save, dia.isoformat(), p.uid, p.ability.current] for p in jogadores]
    t = Path(f).with_suffix('.tmp')
    with open(t, 'w', encoding='utf-8', newline='') as h: csv.writer(h, delimiter=';').writerows(linhas)
    os.replace(t, f)


def ordens(f):
    """{ficha: VENDER/EMPRESTAR/TIRAR} do último relatório do diretor."""
    try: return {int(c[0]): c[1] for c in (l.split('\t') for l in Path(f).read_text(encoding='utf-8').splitlines()) if len(c) > 2}
    except FileNotFoundError: return {}
    except (OSError, ValueError) as e: AVISOS.append(f'não li as ordens do diretor ({e}): quem está para sair pode contar como jogador a evoluir'); return {}


def planos(d, historico, ordem):
    """{uid: plano} de quem é do clube e ainda tem para onde crescer."""
    ref = max((d['minutos'].get(p.uid, (0, 0))[0] for p in d['meus']), default=0); cv = d.get('curva') or {}; dia = d.get('save_de', d['hoje']); r = {}
    onze = sorted((p.ability.current for p in d['meus']), reverse=True)[:11]; chao = sum(onze)/max(1, len(onze))-MARGEM; cedidos = d.get('cedidos', [])
    for p in d['meus']+cedidos:
        ca, pa = p.ability.current, p.ability.potential or 0
        emprestado = p in cedidos
        if not emprestado and (p.club_uid != d['clube'] or p.on_loan) or pa < chao or p.age is None or p.age > IDADE_MAX or pa-ca < FALTA_MIN: continue
        m = d['minutos'].get(p.uid, (0, 0))[0]; outros = d.get('minutos_fora', {}).get(p.uid, 0); alvo = meta(p.age, ref); o = ordem.get(d['ficha'].get(p.uid))
        conta = m+outros*(1 if emprestado else .5)      # um jogo no B ensina menos do que um no principal
        normal = cv.get(p.age); dif = ca/pa-normal if normal else 0
        velhas = [x for x in historico.get(p.uid, []) if (dia-x[0]).days >= DIAS_PARADO]; antes = max(velhas) if velhas else None
        subiu = ca-antes[1] if antes else None
        falta = max(0, 1-conta/alvo) if alvo else 0
        prio = min(pa-ca, 40)/40*falta*(1 if p.age <= 21 else .85)*(.7+.3*(p.personality.professionalism or 10)/20)
        if subiu is not None and subiu <= 0 and falta > 0: prio *= 1.25
        if o == 'VENDER' or emprestado: prio = 0
        r[p.uid] = dict(p=p, falta=pa-ca, dif=dif, minutos=m, outros=outros, meta=alvo, prio=min(1, prio), subiu=subiu, desde=antes[0] if antes else None, ordem=o, emprestado=emprestado, por_inscrever=p.uid in d.get('por_inscrever', ()))
    return r


def rodar(base, resolver, custo, candidatos, tipo):
    """Põe jogadores do plano no onze, um a um, enquanto a perda de força couber no limite do adversário.
    resolver(forçados) -> onze; custo(onze) -> xG por jogo perdido; candidatos = {índice: prioridade}."""
    n, limite, _ = REGRAS[tipo]; onze, dentro = base, []
    if custo(base) > limite: return base, []
    while len(dentro) < n:
        opc = []
        for j, pr in candidatos.items():
            if j in onze or pr <= 0: continue
            novo = resolver(tuple(dentro)+(j,))
            if novo and j in novo and all(x in novo for x in dentro) and custo(novo) <= limite: opc.append((pr/(max(0, custo(novo)-custo(onze))+.02), j, novo))
        if not opc: break
        _, j, onze = max(opc, key=lambda x: x[0]); dentro.append(j)
    return onze, dentro


def cabe(custo, tipo):
    """custo = (xG perdido, pontos de nível a menos do que o titular)."""
    _, xg, queda = REGRAS[tipo]; return custo[0] <= xg and custo[1] <= queda


def destino(x, custos):
    """O que fazer com ele. custos = um (xG, pontos) por cada posto onde ele joga, ou None se não tem lugar na tática."""
    p = x['p']
    if x['emprestado']: return f"emprestado a {p.team_club_name or p.club_name or 'outro clube'}, {x['outros']} min"
    if x.get('por_inscrever'): return 'NÃO INSCRITO: não pode jogar até o inscreveres'
    if x['ordem'] == 'VENDER': return 'o diretor quer vendê-lo, não gasto minutos com ele'
    if x['subiu'] is not None and x['subiu'] <= 0 and x['prio'] == 0: return 'joga o suficiente e não sobe: rever o treino'
    if x['prio'] == 0: return 'já joga o suficiente'
    if x['ordem'] == 'EMPRESTAR': return 'emprestar, já está nas ordens do diretor'
    if not custos: return 'sem lugar na tática: só cresce emprestado' if p.age >= 19 else 'continua nas camadas jovens, sem lugar na tática'
    if any(cabe(c, 'MÉDIO') for c in custos): return 'onze contra fáceis e médios'
    if any(cabe(c, 'FÁCIL') for c in custos): return 'onze contra fáceis, banco no resto'
    return 'banco e camadas jovens' if p.age <= 18 else 'longe do onze, fica como reserva da posição ou à espera das ordens do diretor'


def texto(planos_, custos, calendario):
    """Linhas do painel. Título com # como no relatório do diretor."""
    L = ['#PLANO DE EVOLUÇÃO', 'Quem tem mais a ganhar com minutos vem primeiro. Habilidade atual / potencial. O save não guarda os minutos do Sub-19. A previsão é uma estimativa, não uma promessa.']
    for u, x in sorted(planos_.items(), key=lambda z: (-z[1]['prio'], -z[1]['falta'])):
        p = x['p']; r = 'atrasado para a idade' if x['dif'] < -.05 else 'adiantado para a idade' if x['dif'] > .05 else 'no ritmo da idade'
        s = '' if x['subiu'] is None else f", {x['subiu']:+d} desde {x['desde']:%d/%m/%Y}"
        L.append(f"  {p.name} ({p.age}) {p.ability.current}/{p.ability.potential}{s} | {r} | " + ('' if x['emprestado'] else f"{x['minutos']} min"+(f" +{x['outros']} noutra equipa" if x['outros'] else '')+f" de {x['meta']} | ")+f"{destino(x, custos.get(u))}")
        L.append('      '+previsao(x))
    if calendario: L += ['#PRÓXIMOS JOGOS']+['  '+c for c in calendario]
    return L

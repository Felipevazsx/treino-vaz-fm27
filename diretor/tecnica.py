"""Equipa técnica: nota de cada um no seu cargo, quem está fraco e quem o pode substituir. Usado pelo semanal.py (só leitura).
A nota (0-100) é uma média minha dos atributos que cada cargo usa; o jogo não publica a conta dele, por isso serve para comparar, não como valor exato.
Os que estão sem clube vêm de staff_candidates(); como não têm cargo, contam para os cargos que o próprio jogo lhes dá 15+ em 20."""
import datetime
TREINO = ('attacking', 'defending', 'possession', 'technical', 'tactical')
# cargo: (nome, vagas que contam na equipa principal, {atributo: peso})
CARGOS = {
    'ASSISTANT_MANAGER': ('treinador adjunto', 1, dict(people_management=3, motivating=2, tactical_knowledge=3, judging_player_ability=2, judging_player_potential=1, determination=1)),
    'COACH': ('treinador', 5, None),
    'GOALKEEPING_COACH': ('treinador de goleiros', 1, dict(goalkeeping=5, technical=1, determination=1, motivating=1)),
    'FITNESS_COACH': ('preparador físico', 2, dict(fitness=5, determination=1, motivating=1)),
    'SET_PIECE_COACH': ('treinador de bolas paradas', 1, dict(set_pieces=5, tactical_knowledge=1, determination=1)),
    'HEAD_OF_YOUTH_DEVELOPMENT': ('chefe da formação', 1, dict(judging_player_potential=3, judging_player_ability=1, working_with_youngsters=3, people_management=1, motivating=1)),
    'HEAD_PHYSIO': ('chefe dos fisioterapeutas', 1, dict(physiotherapy=5, determination=1)),
    'PHYSIO': ('fisioterapeuta', 4, dict(physiotherapy=5, determination=1)),
    'HEAD_OF_SPORTS_SCIENCE': ('chefe da ciência do desporto', 1, dict(sports_science=5, determination=1)),
    'SPORTS_SCIENTIST': ('cientista do desporto', 3, dict(sports_science=5, determination=1)),
    'CHIEF_SCOUT': ('chefe dos olheiros', 1, dict(judging_player_ability=3, judging_player_potential=3, adaptability=1, determination=1)),
    'SCOUT': ('olheiro', 5, dict(judging_player_ability=3, judging_player_potential=3, adaptability=1, determination=1)),
    'HEAD_PERFORMANCE_ANALYST': ('chefe dos analistas', 1, dict(analysing_data=4, tactical_knowledge=1, determination=1)),
    'PERFORMANCE_ANALYST': ('analista', 3, dict(analysing_data=4, tactical_knowledge=1, determination=1)),
    'RECRUITMENT_ANALYST': ('analista de contratações', 2, dict(analysing_data=4, judging_player_ability=1, judging_player_potential=1)),
    'DIRECTOR_OF_FOOTBALL': ('diretor de futebol', 1, dict(negotiating=3, judging_player_ability=2, judging_player_potential=2, people_management=1)),
    'TECHNICAL_DIRECTOR': ('diretor técnico', 1, dict(judging_staff_ability=3, negotiating=1, people_management=2, judging_player_potential=1)),
    'LOAN_MANAGER': ('gestor de empréstimos', 1, dict(people_management=2, judging_player_potential=2, judging_player_ability=1)),
}
NATIVOS = ('adaptability', 'working_with_youngsters', 'authority')       # já vêm de 1 a 20
# o que mexe mais nos resultados primeiro: treino e lesões antes de olheiros
PRIORIDADE = {'ASSISTANT_MANAGER': 1.2, 'COACH': 1.3, 'FITNESS_COACH': 1.2, 'GOALKEEPING_COACH': 1.1, 'SET_PIECE_COACH': 1.1, 'HEAD_PHYSIO': 1.1, 'PHYSIO': 1, 'HEAD_OF_YOUTH_DEVELOPMENT': 1.1}


def cargo(x):
    return x.job.label.name if x.job and x.job.label else None


def nota(x, c=None):
    a, c = x.attributes, c or cargo(x)
    if a is None or c not in CARGOS: return None
    v = lambda n: (getattr(a, n) or 0)*(5 if n in NATIVOS else 1)
    if c == 'COACH':        # um treinador vale pelas suas três melhores áreas
        return .7*sum(sorted((v(n) for n in TREINO), reverse=True)[:3])/3+.3*(v('determination')+v('motivating')+v('people_management'))/3
    p = CARGOS[c][2]; return sum(v(n)*w for n, w in p.items())/sum(p.values())


# v1.37.0: área de treino do jogo -> (nome, atributos que contam a dobrar)
AREAS = {0: ('físico', ('fitness',)), 1: ('goleiros', ('goalkeeping',)), 2: ('defesa, tática', ('defending', 'tactical')), 3: ('defesa, técnica', ('defending', 'technical')), 4: ('posse, tática', ('possession', 'tactical')),
         5: ('posse, técnica', ('possession', 'technical')), 6: ('ataque, tática', ('attacking', 'tactical')), 7: ('ataque, técnica', ('attacking', 'technical')), 8: ('bolas paradas', ('set_pieces', 'tactical'))}
TREINAM = ('ASSISTANT_MANAGER', 'COACH', 'GOALKEEPING_COACH', 'FITNESS_COACH', 'SET_PIECE_COACH', 'HEAD_OF_YOUTH_DEVELOPMENT')
MAX_AREAS = 2          # mais áreas por pessoa cansa-a e baixa a qualidade de todas


def nota_area(x, k):
    """Conta minha, para comparar: o que a área pede vale o dobro de determinação, motivação e gestão de pessoas."""
    a = x.attributes; v = lambda n: getattr(a, n) or 0; p = AREAS[k][1]
    return (2*sum(v(n) for n in p)/len(p)+(v('determination')+v('motivating')+v('people_management'))/3)/3


def distribuir(pessoas):
    """{área: pessoa}: a melhor soma de notas com no máximo MAX_AREAS por pessoa."""
    from desktop_ideal_squad import assign
    lug = [x for x in pessoas for _ in range(MAX_AREAS)]
    if len(lug) < len(AREAS): return {}
    return {k: lug[i] for k, i in zip(AREAS, assign([[nota_area(x, k) for x in lug] for k in AREAS]))}


def areas(staff, treinos, eu):
    t = next((t for t in treinos if t.team_slot == 0), None)
    if t is None: return []
    de = {c.staff_uid: [z.raw for z in c.categories] for c in t.coach_assignments or ()}
    meus = {x.uid: x for x in staff if x.uid in de}
    bons = [x for x in meus.values() if not x.is_human_manager and x.attributes and cargo(x) in TREINAM]
    L = [f"  {x.name} está em {len(de[u])} áreas: deixar no máximo {MAX_AREAS}" for u, x in meus.items() if len(de[u]) > MAX_AREAS]
    for k, x in distribuir(bons).items():
        hoje = [meus[u] for u, c in de.items() if k in c and u in meus]
        if x in hoje: continue
        L.append(f"  {AREAS[k][0].capitalize()}: pôr {x.name} (nota {nota_area(x, k):.0f})"+(', hoje está '+' e '.join(h.name+('' if h.is_human_manager or not h.attributes else f' ({nota_area(h, k):.0f})') for h in hoje) if hoje else ', hoje não está ninguém'))
    return L or ['  já estão todos onde rendem mais']


def area(x):
    n = {'attacking': 'ataque', 'defending': 'defesa', 'possession': 'posse', 'technical': 'técnica', 'tactical': 'tática'}
    return ', '.join(n[k] for k in sorted(TREINO, key=lambda k: -(getattr(x.attributes, k) or 0))[:2])


# cargo -> campo da aptidão do jogo (job_ratings)
APTIDAO = {'HEAD_PHYSIO': 'physio', 'HEAD_OF_SPORTS_SCIENCE': 'sports_scientist', 'CHIEF_SCOUT': 'scout', 'HEAD_PERFORMANCE_ANALYST': 'chief_data_analyst', 'PERFORMANCE_ANALYST': 'chief_data_analyst', 'RECRUITMENT_ANALYST': 'chief_data_analyst'}
RECUSARAM = {'Holger Broich', 'Carmen Márquez Sánchez'}       # disseram que não ao Girona em 27/10/2027 (época do save)
CUSTO_MAX = 3e6         # reais: acima disto não compensa despedir, espera-se pelo fim do contrato


def analisar(staff, livres, clubes, eu, hoje, reais, taxa):
    """(linhas de resumo, linhas completas). `staff` = pessoas com contrato; `livres` = sem clube."""
    genero = lambda u: clubes[u].gender.raw if u in clubes and clubes[u].gender else None
    meus = [x for x in staff if eu.uid in (x.club_uid, x.listed_club_uid) and not x.is_human_manager and nota(x) is not None and x.has_contract]
    maior = max((x.wage or 0 for x in meus), default=0)
    mercado = {}
    for x in staff:
        c = cargo(x)
        if c not in CARGOS or eu.uid in (x.club_uid, x.listed_club_uid) or not x.has_contract or x.club_uid not in clubes: continue
        if genero(x.club_uid) != eu.gender.raw or (clubes[x.club_uid].reputation or 0) > eu.reputation or (x.wage or 0) > maior or (x.age or 99) > 60: continue
        # quem assinou há menos de seis meses quase nunca sai
        if x.contract_start and (hoje-x.contract_start).days < 180: continue
        n = nota(x)
        if n is not None: mercado.setdefault(c, []).append((n, x))
    for x in livres:
        if x.name in RECUSARAM or (x.age or 99) > 60 or x.attributes is None or x.job_ratings is None: continue
        for c in CARGOS:
            if (getattr(x.job_ratings, APTIDAO.get(c, c.lower()), 0) or 0) >= 15:
                n = nota(x, c)
                if n is not None: mercado.setdefault(c, []).append((n, x))
    custo = lambda x: (x.wage or 0)*max(0, (x.contract_end-hoje).days/7) if x.contract_end else 0
    trocas, tudo, renovar = [], [], []
    for c, (nome, vagas, _) in CARGOS.items():
        g = sorted(((nota(x), x) for x in meus if cargo(x) == c), key=lambda z: -z[0]); princ = g[:vagas]
        for n, x in g:
            tudo.append(f"  {nome}: {x.name} ({x.age}) nota {n:.0f} | {reais(x.wage)}/semana | até {x.contract_end:%m/%Y}" .replace('None', '?')+f" | despedir custa até {reais(custo(x))}"+('' if any(x is y for _, y in princ) else ' | fora da equipa principal ou a mais'))
            if any(x is y for _, y in princ) and x.contract_end and (x.contract_end-hoje).days <= 400: renovar.append(f"{x.name} ({nome}): contrato acaba em {x.contract_end:%m/%Y}")
        cand = sorted(mercado.get(c, []), key=lambda z: -z[0])
        if not cand: continue
        if len(princ) < vagas: trocas.append((40*PRIORIDADE.get(c, .5), c, nome, None, vagas-len(princ), cand[:4])); continue      # aqui n0 = quantos faltam
        n0, fraco = princ[-1]; bons = [z for z in cand if z[0] >= n0+6]
        m = bons[:2]+[z for z in bons[2:] if not getattr(z[1], 'has_contract', False)][:2]        # e os melhores sem clube
        if m: trocas.append(((m[0][0]-n0)*PRIORIDADE.get(c, .5), c, nome, fraco, n0, m))
    trocas.sort(key=lambda z: -z[0]); T = []; usados = set(); saem = set()
    def quem(n, x, c):
        if not getattr(x, 'has_contract', False): return f"{x.name} ({x.age}, SEM CLUBE) nota {n:.0f}"+(f', forte em {area(x)}' if c == 'COACH' else '')
        return f"{x.name} ({x.age}, {clubes[x.club_uid].short_name or x.club_name}) nota {n:.0f}, ganha {reais(x.wage)}/semana, contrato até {x.contract_end:%m/%Y}"+(f", forte em {area(x)}" if c == 'COACH' else '') if x.contract_end else f"{x.name} ({x.age}) nota {n:.0f}"
    for i, (_, c, nome, fraco, n0, m) in enumerate(trocas):
        cab = f"  {nome.capitalize()}: "+(f"falta{'m' if n0 > 1 else ''} {n0}, chamar" if fraco is None else f"trocar {fraco.name} (nota {n0:.0f})")
        m1 = [z for z in m if z[1].name not in usados] or m      # a mesma pessoa não serve para dois cargos
        livre = next((z for z in m1 if not getattr(z[1], 'has_contract', False)), None); alvo = livre if livre and livre[0] >= m1[0][0]-6 else m1[0]
        if i < 6:
            T.append(cab+(' ' if fraco is None else ' por ')+quem(*alvo, c)); usados.add(alvo[1].name)
            if fraco is not None and custo(fraco)*taxa <= CUSTO_MAX: saem.add(fraco.name)
            if fraco is not None: T.append(f"      despedir custa até {reais(custo(fraco))}: "+('compensa' if custo(fraco)*taxa <= CUSTO_MAX else f'esperar pelo fim do contrato ({fraco.contract_end:%m/%Y}) ou acordo mais barato'))
        tudo += [f'MELHORIA - {cab.strip()}']+['     '+quem(n, x, c) for n, x in m]
    return T, [r for r in renovar if r.split(' (')[0] not in saem], tudo

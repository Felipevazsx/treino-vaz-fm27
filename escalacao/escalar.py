"""Sugestão de onze e banco para o próximo jogo, lida do save do FM27 (só leitura).
   python escalar.py <pasta dos saves ou arquivo .fm> <arquivo de saída .txt>
Regras do treinador: contra adversário forte jogam os melhores, sem exceções; contra médio e fácil há pelo menos 3 jovens da casa (até 21 anos)
e entram jogadores do plano de evolução (evolucao.py) enquanto a perda de força couber no limite. Quem já tem minutos no time principal leva vantagem.
Nível do posto = o do contratar.py (habilidade atual + posição + atributos da função) menos os descontos de estado abaixo.
Os descontos são estimativas minhas, não medidas no motor."""
import sys, os
import arranque      # antes dos outros: evita compilar a biblioteca padrão em cada arranque
import gc, collections, itertools, datetime, warnings, json, pickle, shutil, subprocess, tempfile, time
from types import SimpleNamespace
from pathlib import Path
warnings.simplefilter('ignore')
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'contratacoes'))
import contratar as C, evolucao as V

JOVENS, IDADE_JOVEM, BANCO = 3, 21, 12
COND_MIN = 75          # abaixo disto não começa o jogo
PARADO = {1: 5, 2: 14, 3: 21}      # dias sem jogar depois de uma lesão pequena, média ou grave (estimativa: o save não diz bem quando volta)
RISCO_ALTO, RISCO_MUITO_ALTO, DESC_RISCO, DESC_TESTE = 220, 330, 12, 10     # 275 = "Alto" no ecrã do jogo (18/01/2026); "Muito Alto" é estimado. Descontos: escolha minha, não medidos
RECUPERA = .78         # por dia sobra 78% do cansaço. Medido no Girona de 09 para 15/01/2028: 65→94, 63→94, 73→96, 68→91 (previsto 92, 92, 94, 93)
MORAL = {'extremely_poor': 4, 'very_poor': 3, 'poor': 2}


def _jogo(caminho):
    """Os jogos que faltam. Corre num processo à parte (--jogo), ao mesmo tempo que os jogadores: o calendário demora tanto como eles."""
    import desktop_save_compat; desktop_save_compat.install(); C.reparar_leitor()
    import fmsave
    with fmsave.open(caminho) as s:
        hoje = s.info.game_date; clubes = {c.uid: c for c in s.clubs()}
        eq = clubes[s.managed_clubs()[0].club_uid].teams[0].team_id
        nomes = {t.team_id: c.short_name or c.name for c in clubes.values() for t in c.teams}
        todos = [f for f in s.fixtures() if eq in (f.home_team_id, f.away_team_id) and not f.played and f.date >= hoje]
        dono = {t.team_id: c.uid for c in reversed(list(clubes.values())) for t in c.teams}
        eu = clubes[s.managed_clubs()[0].club_uid]
        def um(f):
            casa = f.home_team_id == eq; adv = f.away_team_id if casa else f.home_team_id
            return dict(data=f.date.isoformat(), comp=f.competition_id, casa=casa, adversario=nomes.get(adv), clube_adv=dono.get(adv))
        # v1.35.4: quem anda nas nossas provas. Um jogo sorteado depois do save só chega com o número da equipa
        prov = {f.competition_id for f in s.fixtures() if eq in (f.home_team_id, f.away_team_id)}
        eqs = {t for f in s.fixtures() if f.competition_id in prov for t in (f.home_team_id, f.away_team_id)}-{eq}
        return dict(jogos=[um(f) for f in todos], equipas={str(t): [nomes.get(t), dono.get(t)] for t in eqs}, clube=[n for n in (eu.name, eu.short_name, eu.teams[0].name if hasattr(eu.teams[0], 'name') else None) if n])


def com_vivo(j, v):
    """Junta ao calendário do save o próximo jogo dito pelo jogo (data, prova, equipa, casa). Antes dele não há mais nenhum: o que o save lá tinha foi adiado."""
    if not v: return j
    data, comp, eq, casa = v; nome, clube = j.get('equipas', {}).get(str(eq), (None, None)); dia = data.isoformat()
    velho = next((f for f in j['jogos'] if f['data'] == dia and f['comp'] == comp and f['casa'] == casa and (clube is None or f['clube_adv'] == clube)), None)
    return dict(j, jogos=[velho or dict(data=dia, comp=comp, casa=casa, adversario=nome, clube_adv=clube)]+[f for f in j['jogos'] if f['data'] > dia])


def proximo(j, hoje, dia=None):
    """O jogo que vem a seguir ao dia do save ou, se for depois, ao dia em que o jogo vai agora."""
    hoje = max(hoje, dia) if dia else hoje; todos = [f for f in j['jogos'] if datetime.date.fromisoformat(f['data']) >= hoje]; f = min(todos, key=lambda f: f['data'], default=None)
    return dict(f, datas=sorted({x['data'] for x in todos}), clube=j['clube']) if f else None


CACHE = None      # escalacao-cache.pkl: o save já lido. Enquanto o save for o mesmo não se volta a ler (a leitura leva quase 1 minuto)


def chave_cache(f):
    """Muda se o save, este script ou o leitor mudarem."""
    e = f.stat(); cod = [Path(__file__), Path(C.__file__), Path(V.__file__), C.FONTE/'desktop_save_compat.py']
    return ('v3', f.name, e.st_mtime_ns, e.st_size, tuple(x.stat().st_mtime_ns for x in cod if x.is_file()))


def guardar(ch, d, j):
    try:
        t = CACHE.with_suffix('.tmp')
        with open(t, 'wb') as f: pickle.dump(ch, f, 5); pickle.dump((d, j), f, 5)
        os.replace(t, CACHE)
    except Exception as e: print('cache:', e, file=sys.stderr)


def _repor_depressa():
    """Cada jogador guardado são dezenas de campos e o dataclasses volta a procurar a lista deles por objeto. Aqui a lista é vista uma vez por classe."""
    import dataclasses
    for nome, m in list(sys.modules.items()):
        if not nome.startswith('fmsave.models'): continue
        for c in list(vars(m).values()):
            if not isinstance(c, type) or getattr(c.__dict__.get('__setstate__'), '__name__', '') != '_dataclass_setstate': continue
            n = [f.name for f in dataclasses.fields(c)]
            if not n: continue
            g = {f'd{i}': getattr(c, x).__set__ for i, x in enumerate(n)}
            exec('def repor(o, e):\n '+', '.join(f'v{i}' for i in range(len(n)))+', = e\n'+''.join(f' d{i}(o, v{i})\n' for i in range(len(n))), g)
            c.__setstate__ = g['repor']


def guardado(ch):
    try:
        with open(CACHE, 'rb') as f:
            if pickle.load(f) != ch: return None      # save novo: nem vale a pena carregar o resto
            import desktop_save_compat; desktop_save_compat.install()
            import fmsave.models; _repor_depressa()
            return pickle.load(f)
    except Exception: return None      # sem aviso: lê o save outra vez, só demora mais


def ler_vivo(f):
    """escalacao-vivo.txt, escrito pelo plugin: (dia, {ficha: (condição, ritmo, lesionado, suspenso, seleção, por inscrever, risco, teste físico, inelegível)}); None = o jogo não respondeu."""
    try: l = Path(f).read_text(encoding='utf-8').splitlines()
    except FileNotFoundError: return None
    except OSError as e: C.avisar(f'não li o estado de hoje ({e}): usei só o save'); return None
    n = lambda x: None if x == '?' else int(x); dia = lambda x: datetime.datetime.strptime(x.strip(), '%d/%m/%Y').date()
    # seleção: None = não está; a data de regresso; date.max = está e não se sabe quando volta
    sel = lambda x: None if x == '0' else dia(x) if '/' in x else datetime.date.max
    cab = l[0].split('\t'); jogo = (dia(cab[1]), int(cab[2]), int(cab[3]), cab[4].strip() == '1') if len(cab) > 4 else None
    return dia(cab[0]), {int(c[0]): tuple(map(n, c[1:5]))+(sel(c[5]) if len(c) > 5 else None, int(c[6]) if len(c) > 6 else 0, n(c[7]) if len(c) > 7 else None, len(c) > 8 and c[8] == '1', len(c) > 9 and c[9] == '1') for c in (x.split('\t') for x in l[1:]) if len(c) >= 5}, jogo


def aplicar_vivo(d, vivo):
    """Troca o estado do save pelo de hoje. O nível, as posições e os minutos continuam a ser os do save."""
    d['save_de'] = d['hoje']
    if not vivo or vivo[0] < d['hoje']: return
    dias = (vivo[0]-d['hoje']).days; d['hoje'] = vivo[0]; d['vivo'] = {}
    for p in d['meus']:
        v = vivo[1].get(d['ficha'].get(p.uid))
        d['vivo'][p.uid] = v
        if not v: continue
        if v[0] is not None: object.__setattr__(p, 'raw_condition', v[0]*100)
        if v[1] is not None: object.__setattr__(p, 'raw_match_sharpness', v[1]*100)
        if v[2] == 1: d['lesao'].setdefault(p.uid, 'lido agora no jogo')
        elif v[2] == 0: d['lesao'].pop(p.uid, None)
    d['recente'] = {u: (n+dias, g) for u, (n, g) in d['recente'].items() if n+dias <= 30}


def ler(origem, vivo=None):
    origem = Path(origem)
    if origem.is_dir():
        origem = max((f for f in origem.glob('*.fm') if 'overwrite backup' not in f.name), key=lambda f: f.stat().st_mtime)
    ch = chave_cache(origem); m = origem.stat().st_mtime_ns; lido = guardado(ch) if CACHE else None
    if not lido:
        m, d, j = _ler_save(origem); lido = d, j
        if CACHE and origem.stat().st_mtime_ns == m: guardar(chave_cache(origem), d, j)
    d, j = lido; j = com_vivo(j, vivo[2] if vivo and vivo[2] and vivo[2][0] >= vivo[0] >= d['hoje'] else None); g = proximo(j, d['hoje'], vivo[0] if vivo else None)
    d.update(datas=g['datas'] if g else [], clube_nomes=g['clube'] if g else [], save=origem.name, mtime=m//1000000, jogo=SimpleNamespace(date=datetime.date.fromisoformat(g['data']), competition_id=g['comp']) if g else None,
             adversario=(g['adversario'], g['casa']) if g else None, clube_adv=g['clube_adv'] if g else None, jogos=j['jogos'], por_clube=d['por_clube'], rivais=d['por_clube'].get(g['clube_adv'] if g else None, []))
    aplicar_vivo(d, vivo)
    return d


def _ler_save(origem):
    # lê uma cópia: se o jogo gravar a meio, a leitura não falha nem mistura dois saves
    pasta = Path(tempfile.mkdtemp(prefix='treinovaz-'))
    try:
        for vez in range(5):
            m = origem.stat().st_mtime_ns; shutil.copyfile(origem, pasta/'save.fm')
            if origem.stat().st_mtime_ns == m and time.time()-m/1e9 > 2: break
            time.sleep(3)
        else: raise RuntimeError('o jogo está sempre a gravar; tenta outra vez')
        filho = subprocess.Popen([sys.executable, '-X', 'utf8', str(Path(__file__).resolve()), '--jogo', str(pasta/'save.fm')],
                                 stdout=subprocess.PIPE, stderr=subprocess.PIPE, creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0) | getattr(subprocess, 'BELOW_NORMAL_PRIORITY_CLASS', 0))
        try:
            d = _jogadores(pasta/'save.fm'); out, err = filho.communicate(timeout=120)
        finally:
            if filho.poll() is None: filho.kill(); filho.wait()
        if filho.returncode: raise RuntimeError('calendário: '+err.decode('utf-8', 'replace').strip().splitlines()[-1])
        g = json.loads(out.decode('utf-8'))
    finally: shutil.rmtree(pasta, ignore_errors=True)
    # só o que a conta usa: os rivais dos jogos que faltam e a amostra com que se mede cada posto (Posto só olha para 110 ou mais)
    d['por_clube'] = {c: d['por_clube'].get(c, []) for c in {f['clube_adv'] for f in g['jogos']} | {c for _, c in g['equipas'].values()}}
    d['curva'] = V.curva(d['todos']); d['todos'] = [p for p in d['todos'] if p.ability.current >= 110]
    return m, d, g


def _so_estes(ids):
    """As estatísticas da época só fazem falta para os nossos: sem isto o leitor monta 275 mil linhas para se usarem umas dezenas."""
    from fmsave import _save
    montar = getattr(_save.build_season_stats, '_todos', _save.build_season_stats)
    def nossos(andar, corpo, jogadores, *a): return montar(andar, corpo, {k: v for k, v in jogadores.items() if v.uid in ids}, *a)
    nossos._todos = montar; _save.build_season_stats = nossos


def _jogadores(caminho):
    import desktop_save_compat; desktop_save_compat.install(); C.reparar_leitor()
    import fmsave
    with fmsave.open(caminho) as s:
        hoje = s.info.game_date; clubes = {c.uid: c for c in s.clubs()}
        eu = clubes[s.managed_clubs()[0].club_uid]; eq = eu.teams[0].team_id
        gen = lambda u: clubes[u].gender.raw if u in clubes and clubes[u].gender else None
        gente = [p for p in s.players() if p.name]
        por_clube = collections.defaultdict(list)          # para as instruções ao adversário: só se sabe qual é quando o calendário acabar
        for p in gente:
            if p.club_uid is not None: por_clube[p.club_uid].append(p)
        todos = [p for p in gente if p.ability.current and p.ability.current >= 80
                 and (p.club_uid is None or gen(p.team_club_uid or p.club_uid) == eu.gender.raw)]
        meus = [p for p in todos if p.club_uid == eu.uid or p.team_id == eq]
        cedidos = [p for p in todos if p.on_loan and p.loan_parent_club_uid == eu.uid and p not in meus]
        ids = {p.uid for p in meus+cedidos}
        minutos, minutos_fora = {}, collections.Counter(); _so_estes(ids)
        for x in s.player_season_stats():
            if x.player_uid not in ids or str(x.kind) != 'overall': continue
            if x.team_id != eq: minutos_fora[x.player_uid] += x.minutes or 0
            else:
                m, n = minutos.get(x.player_uid, (0, 0)); minutos[x.player_uid] = (m+(x.minutes or 0), n+(x.starts or 0)+(x.substitute_appearances or 0))
        lesao, recente = {}, {}
        for x in s.injuries():
            if x.player_uid not in ids: continue
            if str(x.kind) == 'typed':      # a data é a do regresso previsto: se já passou, está curado
                if x.date is None or x.date > hoje: lesao[x.player_uid] = x.type_name or 'lesão'
            elif x.date and 0 <= (hoje-x.date).days <= 30:
                n, g = (hoje-x.date).days, x.severity.raw if x.severity else 0
                if x.player_uid not in recente or n < recente[x.player_uid][0]: recente[x.player_uid] = (n, g)
        tatica = min((t for t in s.tactics() if t.team_id == eq), key=lambda t: t.index)
        atual = [x for x in s.selections() if x.team_id == eq]
        try:
            reg = s._context.player_records(); ficha = {u: (reg.pindexes[i]+1) | 0x01000000 for u, i in reg.position_by_uid.items()}
        except Exception as e: raise RuntimeError(f'não liguei os jogadores do save aos do jogo ({e})') from e
    return dict(cedidos=cedidos, hoje=hoje, clube=eu.uid, nome=eu.name, eq=eq, todos=todos, meus=meus, minutos=minutos, minutos_fora=minutos_fora, lesao=lesao, recente=recente, tatica=tatica, atual=atual, ficha=ficha, por_clube=por_clube)


def rotulo(c):
    """Nome do lugar pela posição COM bola, que é a que se vê no campo do jogo."""
    n = {'GK': 'Goleiro', 'DC': 'Zagueiro', 'DM': 'Volante', 'MC': 'Meia', 'ST': 'Atacante', 'AMC': 'Meia ofensivo'}.get(c[0])
    n = n or ('Ala ' if c[0][0] in 'MW' else 'Lateral ' if c[0][0] == 'D' else 'Ponta ')+('direito' if c[0][-1] == 'R' else 'esquerdo')
    return n if c[0] == c[2] else f'{n} (sem bola {c[2]})'


def nivel(x, p):
    """Nível no posto. Posição com bola pesa o dobro da sem bola; quem não joga ali com bola fica quase fora."""
    a, b = C.fam(p, x.com), C.fam(p, x.sem)
    return p.ability.current-3*max(0, 15-a)-1.5*max(0, 15-b)*(x.com != x.sem)-(25 if a < 10 else 0)+3*(x.aptidao(p)-x.a-x.b*p.ability.current)


def prever(condicao, dias):
    """Condição (0 a 100) daqui a tantos dias sem jogar."""
    return 100-(100-condicao)*RECUPERA**max(0, dias)


def faltam(d):
    """Dias do estado que temos até ao jogo que se está a escalar."""
    return max(0, (d['jogo'].date-d['hoje']).days) if d.get('jogo') else 0


def cond(p, d):
    """Condição esperada no dia do jogo. Em dia de jogo é a de hoje."""
    return prever(p.raw_condition/100, faltam(d))


def habituais(d):
    """Fichas de quem costuma jogar (pelo menos 35% dos minutos do mais usado). Vazio no início da época, quando ainda não se sabe."""
    m = {p.uid: d['minutos'].get(p.uid, (0, 0))[0] for p in d['meus']}; alto = max(m.values(), default=0)
    r = [d['ficha'][u] for u, n in m.items() if n >= .35*alto and u in d['ficha']] if alto >= 450 else []
    return r if len(r) >= 9 else []


def estado(p, d):
    """(desconto de nível, avisos)"""
    c, r = cond(p, d), p.raw_match_sharpness/100; m, _ = d['minutos'].get(p.uid, (0, 0)); t, a = 0, []
    if c < 90: t += .8*(90-c); a.append(f'condição {c:.0f}%' + (' prevista' if faltam(d) else ''))
    if r < 80: t += .15*(80-r)
    if r < 65: a.append(f'ritmo {r:.0f}%')
    k = MORAL.get(str(p.morale), 0); t += k
    if k: a.append('moral baixa')
    les = d.get('recente', {}).get(p.uid)
    if les and les[1] > 1: t += 5; a.append(f'lesão há {les[0]} dias')
    v = (d.get('vivo') or {}).get(p.uid) or ()
    if len(v) > 6 and v[6] is not None and v[6] >= RISCO_MUITO_ALTO: t += DESC_RISCO; a.append('risco de lesão MUITO ALTO')
    elif len(v) > 6 and v[6] is not None and v[6] >= RISCO_ALTO: a.append('risco de lesão alto')      # sem desconto: a condição baixa, que é a causa, já desconta
    if len(v) > 7 and v[7]: t += DESC_TESTE; a.append('em teste físico')
    t += 6*max(0, 1-m/600)                      # conhece a tática: desconto some aos 600 minutos no time principal
    if m < 200: a.append(f'pouco habituado à tática ({m} min)')
    return t, a


def fora(p, d):
    """Motivo para não poder começar, ou None."""
    v = d.get('vivo', {}).get(p.uid, ()) if 'vivo' in d else ()
    if v is None: return 'não está disponível no jogo'
    if p.uid in d['lesao']: return 'lesionado ('+d['lesao'][p.uid]+')'
    les = d.get('recente', {}).get(p.uid)
    if les and les[0]+faltam(d) < PARADO.get(les[1], 0): return f'lesionado há {les[0]} dias'
    if v and v[3] == 1: return 'suspenso'
    if v and len(v) > 5 and v[5] == 2: return 'NÃO INSCRITO nesta competição, o prazo já fechou'
    if v and len(v) > 5 and v[5]: return 'NÃO INSCRITO na competição: inscreve-o'
    if v and len(v) > 8 and v[8]: return 'inelegível para este jogo (emprestado pelo adversário)'
    # o regresso é uma estimativa: se for no próprio dia, não conto com ele
    if v and len(v) > 4 and v[4] and v[4] >= (d['jogo'].date if d.get('jogo') else d['hoje']): return 'na seleção' + (f' até {v[4]:%d/%m}' if v[4] != datetime.date.max else '')
    for s in () if v and v[3] == 0 else p.suspensions or ():
        comp = getattr(s, 'competition_id', None)
        if comp is None or d['jogo'] is None or comp == d['jogo'].competition_id: return 'suspenso'
    if cond(p, d) < COND_MIN: return f'cansado (condição {cond(p, d):.0f}%' + (' prevista)' if faltam(d) else ')')


def perda(i, j, val, livre):
    """Pontos de nível que o posto i perde com o jogador j em vez do melhor onze."""
    return val[i][livre[i]]-val[i][j]


def jovem_cabe(j, val, livre, chaves, E, tipo):
    return j in livre or any(chaves[i][0] != 'GK' and C.fam(E[j], chaves[i][0]) >= 10 and perda(i, j, val, livre) <= V.REGRAS[tipo][2] for i in range(len(chaves)))


def escolher(d):
    from desktop_ideal_squad import assign
    chaves = C.postos(d['tatica']); L = [C.Posto(c, d['todos']) for c in chaves]
    chamados = {x.player_uid for x in d['atual']}      # quem tu já convocaste, mesmo do Sub-19 ou do B
    # qualquer plantel do clube conta (o jogo deixa chamar do B e do Sub-19); ficam fora só os cedidos a outros clubes, que aparecem isolados
    n_plantel = collections.Counter(p.team_id for p in d['meus'])
    principal = [p for p in d['meus'] if p.team_id == d['eq'] or n_plantel[p.team_id] >= 5 or p.uid in chamados]
    fora_ = {p.uid: m for p in principal if (m := fora(p, d))}
    E = [p for p in principal if p.uid not in fora_]
    desc = {p.uid: estado(p, d) for p in E}
    val = [[nivel(x, p)-desc[p.uid][0] for p in E] for x in L]
    jovem = lambda p: p.age is not None and p.age <= IDADE_JOVEM and not p.on_loan and p.club_uid == d['clube']
    def resolve(forcar=()):
        t = [[v+(1000 if j in forcar else 0) for j, v in enumerate(l)] for l in val]
        r = list(assign(t)); return sum(val[i][j] for i, j in enumerate(r)), r
    livre_v, livre = resolve(); total, onze = livre_v, livre
    W = [C.PESO[C.setor(c[0], c[2])] for c in chaves]; forca = lambda r: sum(w*val[i][j] for i, (w, j) in enumerate(zip(W, r))); custo = lambda r: max(0, forca(livre)-forca(r))
    tipo, eles = V.adversario(d.get('rivais') or [], sum(E[j].ability.current for j in livre)/11, d['adversario'][1], d.get('clube_adv')) if d.get('adversario') else ('FORTE', None)
    J = [j for j, p in enumerate(E) if jovem(p) and p.ability.potential]
    # v1.35.3: só conta para a regra dos jovens quem cabe sem afundar um posto. A baliza fica de fora: contra o SAN (08/02/2026) pôs o Longo, 47 pontos abaixo do Hugo
    J = [j for j in J if jovem_cabe(j, val, livre, chaves, E, tipo)]
    J = sorted(J, key=lambda j: -max(l[j] for l in val))[:9]; n_jovens = min(JOVENS, len(J))
    if tipo != 'FORTE' and sum(j in J for j in livre) < n_jovens:
        # entre os trios, conta um pouco o potencial: 1 ponto de nível por 10 de potencial
        opc = []
        for tri in itertools.combinations(J, n_jovens):
            v, r = resolve(tri)
            if all(j in r for j in tri) and all(j in livre or perda(i, j, val, livre) <= V.REGRAS[tipo][2] for i, j in enumerate(r) if j in tri): opc.append((v+.1*sum(E[j].ability.potential for j in tri), v, r))
        if opc: _, total, onze = max(opc, key=lambda o: o[0])
    # minutos para quem precisa de crescer: nunca quem volta de lesão a sério nem num posto que não é o dele
    pl = d.get('planos', {}); cand = {j: pl[p.uid]['prio'] for j, p in enumerate(E) if p.uid in pl and d['recente'].get(p.uid, (0, 0))[1] < 2}
    ja = tuple(j for j in onze if jovem(E[j]))[:JOVENS] if tipo != 'FORTE' else ()
    def com(forcar):
        o = resolve(set(ja) | set(forcar))[1]
        return o if all(C.fam(E[j], chaves[i][0]) >= 10 and val[i][livre[i]]-val[i][j] <= V.REGRAS[tipo][2] for i, j in enumerate(o) if j in forcar) else None
    onze, crescer = V.rodar(onze, com, custo, cand, tipo)
    total = sum(val[i][j] for i, j in enumerate(onze))
    custos = {}
    for j, p in enumerate(E):
        if p.uid in pl: custos[p.uid] = [(W[i]*q, q) for i in range(11) if C.fam(p, chaves[i][0]) >= 10 for q in [max(0, val[i][livre[i]]-val[i][j])]]
    return dict(principal=[p for p in d['meus'] if p.team_id == d['eq']], tipo=tipo, eles=eles, crescer=crescer, custo=custo(onze), custos=custos, planos=pl, E=E, L=L, chaves=chaves, val=val, desc=desc, fora=fora_, livre=livre, livre_v=livre_v, onze=onze, total=total, jovem=jovem)


def banco(r, BANCO=BANCO):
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
    f = lambda j: max(val[i][j] for i in campo)+(.15*max(0, E[j].ability.potential-130)+4 if r['jovem'](E[j]) and E[j].ability.potential else 0)+15*r.get('planos', {}).get(E[j].uid, {}).get('prio', 0)
    B += sorted(linha(), key=lambda j: -f(j))[:BANCO-len(B)]
    return B


def vagas(d):
    """Lugares no banco: os que a convocatória gravada tem (a Taça e a Liga podem ter números diferentes)."""
    n = sum(1 for x in d['atual'] if x.substitute)
    return min(n, 15) if n >= 5 else BANCO


PE_FRACO = False      # ver instrucoes()


def instrucoes(d, r):
    """Uma linha por jogador do clube adversário: ficha, nome, pé (1 = forçar o pé mais fraco), pressão, marcação, desarme suave, motivo.
    Pressão e marcação vão como nota (0 = não): é o plugin que escolhe as mais altas entre os que vão mesmo jogar.
    Medido no Lab em 25/12/2026 (M1 com o Girona, 3.600 jogos por versão contra os seis grandes ingleses): forçar o pé mais fraco tirou
    pontos (-0,071 ± 0,056 por jogo), por isso está desligado em PE_FRACO; as outras não mostraram ganho nem perda. Contra equipas fracas não foi medido."""
    media = lambda *v: sum(v)/len(v)
    veloz = lambda p: media(p.attributes.pace, p.attributes.acceleration)
    z = [veloz(r['E'][j]) for i, j in enumerate(r['onze']) if r['chaves'][i][0] == 'DC']
    limite = min(z) if z else 0
    L = []
    for p in d.get('rivais', []):
        a, u = p.attributes, d['ficha'].get(p.uid)
        if a is None or not u: continue
        gr = C.fam(p, 'GK') >= 15; mot = []
        pe = int(PE_FRACO and not gr and abs((p.left_foot or 0)-(p.right_foot or 0)) >= 6 and min(p.left_foot or 0, p.right_foot or 0) <= 12)
        if pe: mot.append('pé fraco: '+('esquerdo' if p.left_foot < p.right_foot else 'direito'))
        saida = media(a.composure, a.first_touch, a.passing, a.decisions)         # como sai a jogar sob pressão
        press = round(20-saida, 1) if saida < 13 else 0
        perigo = media(a.off_the_ball, a.first_touch, max(a.finishing, a.vision))
        marca = round(perigo, 1) if not gr and veloz(p) <= limite else 0          # colar num mais rápido do que os teus zagueiros abre as costas
        suave = int(not gr and media(a.dribbling, a.agility, veloz(p)) >= 14)     # driblador rápido: não ir ao chão
        L.append((u, p.name, pe, press, marca, suave, ', '.join(mot)))
    return L


def frase(r):
    """Uma linha para o painel: que adversário é e o que se fez por isso."""
    por = [p.name for p in r.get('principal', []) if 'NÃO INSCRITO' in r['fora'].get(p.uid, '')]; cauda = '. POR INSCREVER: '+', '.join(por) if por else ''
    f = 'sem dados do adversário' if r['eles'] is None else f"adversário {r['tipo']} (11 melhores {r['eles']:.0f}, nós {sum(r['E'][j].ability.current for j in r['livre'])/11:.0f})"
    if r['tipo'] == 'FORTE': return f+': força total'+cauda
    return f+': '+('minutos para '+', '.join(r['E'][j].name for j in r['crescer']) if r['crescer'] else 'ninguém do plano cabe sem enfraquecer a equipa')+f", custa {r['custo']:.2f} xG"+cauda


def calendario(d, r):
    """Os próximos jogos e o que se espera de cada um, com o melhor onze sem contar o cansaço de hoje."""
    from desktop_ideal_squad import assign
    eu = [p for p in d['meus'] if p.team_id == d['eq'] and p.uid not in d['lesao']]
    if len(eu) < 11: return []
    nosso = sum(eu[j].ability.current for j in assign([[nivel(x, p) for p in eu] for x in r['L']]))/11; L = []
    for f in sorted((f for f in d.get('jogos', []) if f['data'] >= d['hoje'].isoformat()), key=lambda f: f['data'])[:8]:
        t, m = V.adversario(d['por_clube'].get(f['clube_adv'], []), nosso, f['casa'], f['clube_adv'])
        L.append(f"{datetime.date.fromisoformat(f['data']):%d/%m} {'casa' if f['casa'] else 'fora'} {f['adversario'] or '?'}: {t}" + (f' ({m:.0f} contra {nosso:.0f})' if m else ''))
    return L


def valores(d, r):
    """Para o aviso de inscrições: ficha, nome, guarda-redes, nível no melhor posto dele e minutos. Sem descontos de forma: a inscrição vale meses."""
    L = []
    for p in d['meus']:
        gr = C.fam(p, 'GK') >= 15; n = [nivel(x, p) for x, c in zip(r['L'], r['chaves']) if (c[0] == 'GK') == gr]
        if n and p.uid in d['ficha']: L.append(f"{d['ficha'][p.uid]}\t{p.name}\t{int(gr)}\t{max(n):.1f}\t{d['minutos'].get(p.uid, (0, 0))[0]}")
    return L


def lugares(d, r):
    """v1.34.0, para o aviso de substituições: ficha, nome e o nível em cada lugar 0 a 10 da tática. Sem descontos: a condição lê-se ao vivo."""
    return ['\t'.join([str(d['ficha'][p.uid]), p.name.replace('\t', ' ')]+[f'{nivel(x, p):.1f}' for x in r['L']]) for p in d['meus'] if p.uid in d['ficha']]


def main(origem, saida):
    global CACHE; CACHE = Path(saida).with_name('escalacao-cache.pkl')
    C.LUGARES = Path(saida).with_name('escalacao-lugares.txt')      # antes de escolher: posições sem bola lidas do jogo
    vivo = ler_vivo(Path(saida).with_name('escalacao-vivo.txt')); d = origem if isinstance(origem, dict) else ler(origem, vivo)
    hist = Path(saida).with_name('evolucao-habilidade.csv'); dia = d.get('save_de', d['hoje'])
    d['por_inscrever'] = {u for u, v in (d.get('vivo') or {}).items() if v and len(v) > 5 and v[5]}
    d['planos'] = V.planos(d, V.ler_historico(hist, d['save'], dia), V.ordens(Path(saida).with_name('diretor-accoes.txt'))); r = escolher(d); E, val = r['E'], r['val']; B = banco(r, vagas(d))
    adv = f"{d['adversario'][0] or '?'} ({'casa' if d['adversario'][1] else 'fora'}, {d['jogo'].date:%d/%m})" if d['jogo'] else 'sem jogo marcado'
    n = sum(r['jovem'](E[j]) for j in r['onze'])
    S = [f"ONZE para {adv} - {d['tatica'].name} - {d['hoje']:%d/%m/%Y}, save de {d.get('save_de', d['hoje']):%d/%m/%Y}", f"Jovens da casa no onze: {n}", frase(r), '']
    T = [f"{adv}\t{d['hoje']:%d/%m/%Y}\t{n}\t{d.get('mtime', 0)}\t{d.get('save_de', d['hoje']):%d/%m/%Y}\t{frase(r)}"]
    def linha(tipo, i, j, onde):
        p = E[j]; m = d['minutos'].get(p.uid, (0, 0))[0]; av = list(r['desc'][p.uid][1])
        if r['jovem'](p): av.insert(0, f'JOVEM, potencial {p.ability.potential}')
        x = r['planos'].get(p.uid)
        if x and x['prio'] > 0: av.insert(0, ('PARA CRESCER, ' if j in r['crescer'] else 'plano: ')+f"{x['minutos']} de {x['meta']} min")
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
    try: V.gravar_historico(hist, d['save'], dia, [p for p in d['meus'] if p.club_uid == d['clube']])
    except OSError as e: C.avisar(f'não gravei o histórico de evolução ({e})')
    S += [f'AVISO: {x}' for x in dict.fromkeys(C.AVISOS+V.AVISOS)]
    saida = Path(saida)
    A = [T[0]]+['\t'.join(map(str, x)) for x in instrucoes(d, r)]
    J = ['/'.join(reversed(x.split('-'))) for x in d.get('datas') or []]      # dias de jogo: o plugin escala sozinho nesses dias
    for f, l in ((saida.with_name('inscricao-valor.txt'), valores(d, r)), (saida.with_name('substituicoes.txt'), lugares(d, r)), (saida.with_name('escalacao-datas.txt'), J), (saida.with_name('escalacao-habituais.txt'), [str(x) for x in habituais(d)]), (saida, S), (saida.with_name('escalacao-adversario.txt'), A), (saida.with_name('escalacao-painel.txt'), T),
                 (saida.with_name('evolucao-prioridade.txt'), [f"{d['ficha'][u]}\t{x['prio']:.3f}\t{x['falta']}\t{int(V.pronto(x, r['custos'].get(u)))}" for u, x in d['planos'].items() if u in d['ficha']]),
                 (saida.with_name('personalidade.txt'), [f"{d['ficha'][p.uid]}\t{p.personality.professionalism}" for p in d['meus'] if p.uid in d['ficha'] and p.personality and p.personality.professionalism]),
                 (saida.with_name('evolucao-painel.txt'), [f"{d['hoje']:%d/%m/%Y}"]+V.texto(d['planos'], r['custos'], calendario(d, r)))):
        t = f.with_suffix('.tmp'); t.write_text('\n'.join(l)+'\n', encoding='utf-8'); os.replace(t, f)
    return d, r, B, S


if __name__ == '__main__':
    gc.disable()      # processo curto que cria milhões de objetos e quase nenhum lixo: procurá-lo só gasta tempo
    if sys.argv[1] == '--jogo': sys.stdout.buffer.write(json.dumps(_jogo(sys.argv[2])).encode()); sys.exit()
    if Path(sys.argv[2]).name == 'escalacao-aquecer.txt':      # só deixa o save lido, não mexe na sugestão
        CACHE = Path(sys.argv[2]).with_name('escalacao-cache.pkl'); ler(sys.argv[1]); sys.exit()
    try: print('\n'.join(main(sys.argv[1], sys.argv[2])[3]))
    except Exception as erro:
        Path(sys.argv[2]).write_text(f'ERRO na escalação: {erro}\n', encoding='utf-8'); raise

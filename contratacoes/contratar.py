"""Sugestões de contratação para a tática ativa, lidas do save do FM27 (só leitura).
   python contratar.py <pasta dos saves ou arquivo .fm> <arquivo de saída .txt>
Nível efetivo de um jogador num posto = habilidade atual (CA, 0-200) - 3 por ponto de posição abaixo de 15
+ 3 x quanto os atributos da função passam do normal para esse CA. O CA manda: escalar só pela aptidão perdeu pontos nos testes.
Ganho = diferença de nível x efeito medido no Lab (reforcos.py, 9.216 jogos da M1 contra o Big Six)."""
import sys, os, json, glob, datetime, warnings
from pathlib import Path
warnings.simplefilter('ignore')
AQUI = Path(__file__).resolve().parent
LAB = AQUI.parent.parent/'FM27-Tactics-Lab-PT-3'
FONTE = LAB/'app'/'source'
sys.path[:0] = [str(FONTE), str(FONTE/'vendor')]
NEEDS = json.loads((FONTE/'funcoes-atributos.json').read_text(encoding='utf-8'))

# saldo de xG por jogo por 1 ponto de nível a mais no posto (efeito do setor / diferença de nível usada no teste).
# Goleiro: medido em gols sofridos, porque o xG não enxerga defesa de goleiro.
PESO = {'GK': .0051, 'ALA': .0058, 'ATA': .0042, 'ZAG': .0032, 'VOL': .0022}
BASE = {1: 'GK', 4: 'DR', 8: 'DL', 16: 'DC', 32: 'WBR', 64: 'WBL', 128: 'DM', 256: 'MR', 512: 'ML', 1024: 'MC',
        2048: 'AMR', 4096: 'AML', 8192: 'AMC', 16384: 'ST', 32768: 'ST', 65536: 'ST'}
NOME = {'GK': 'Goleiro', 'ZAG': 'Zagueiro', 'VOL': 'Volante/meia', 'ATA': 'Atacante'}


AVISOS = []      # v1.35.6: o que correu mal sem parar a conta. Vai no fim do relatório como "AVISO: ..." e o plugin mostra-o no painel


def avisar(t):
    if t not in AVISOS: AVISOS.append(t)


def estados_dos_clubes(ler, base, clubes, formato, saltos=16):
    """Reputação de cada clube. O fmsave procura a tabela pelo número do primeiro clube; no save de 17/03/2026 esse número apareceu antes, por acaso,
    e 47.293 de 47.294 clubes vieram sem reputação e sem erro. Se falta a mais de metade, recomeça sem os primeiros clubes."""
    tem = lambda r: sum(x[0] is not None for x in r[0])
    r = ler(base, clubes, formato); k = 0
    while tem(r) <= len(clubes)/2 and k < min(saltos, len(clubes)-1):
        k += 1; q = ler(base, clubes[k:], formato)
        if tem(q) > tem(r): r = ([(None, None)]*k+list(q[0]), q[1], q[2])
    if tem(r) <= len(clubes)/2: avisar('não li a reputação dos clubes: o filtro de quem aceita vir e a curva de crescimento ficam errados')
    return r


def reparar_leitor():
    """Chamar depois do desktop_save_compat.install() e antes de abrir o save."""
    from fmsave.readers import clubs as K
    if getattr(K, '_treinovaz', False): return
    ler = K._read_statuses; K._treinovaz = True
    K._read_statuses = lambda base, clubes, formato: estados_dos_clubes(ler, base, clubes, formato)


def posicao(mask):
    return BASE.get(mask & ~0x300000)


LUGARES = None      # escalacao-lugares.txt: posições com e sem bola lidas do jogo pelo plugin (lugar, máscara com, máscara sem)


def sem_bola_do_jogo(com, brutas):
    """Posição sem bola de cada lugar, tal como o jogo a mostra, ou None. Em 25/12/2026 o índice do save trocava 3 lugares
    (dizia Litherland lateral direito; no jogo era o Beltrán). Só vale se for a mesma tática: mesmas posições com bola e a mesma formação sem bola."""
    if not LUGARES or not Path(LUGARES).is_file(): return None
    try: L = sorted(tuple(map(int, l.split('\t'))) for l in Path(LUGARES).read_text(encoding='utf-8').splitlines() if l.strip())
    except Exception as e: avisar(f'não li as posições sem bola ({e}); uso as do save, que já trocaram lugares'); return None
    sem = [posicao(x[2]) for x in L]
    if [x[0] for x in L] == list(range(11)) and [posicao(x[1]) for x in L] == com and None not in sem and sorted(sem) == sorted(map(str, brutas)): return sem


def postos(tatica):
    """[(posição com bola, função, posição sem bola)] da tática ativa; a função só vem se o Lab conhece a tática."""
    s = list(tatica.slots)
    com = [posicao(x.in_possession_mask) for x in s]
    indice = [(x.unknown or {}).get('out_of_possession_position_index') for x in s]
    if sorted(i for i in indice if i is not None) != list(range(11)):
        indice = list(range(11))
    # o índice diz a que posto sem bola este jogador vai
    sem = sem_bola_do_jogo(com, [posicao(x.out_of_possession_mask) for x in s]) or [posicao(s[i].out_of_possession_mask) for i in indice]
    funcoes = [None]*11
    nome = (tatica.name or '').lower()
    for chave, arq in (('muralha', 'Muralha-completa-Girona'), ('m2 ', 'M2-onze-da-M1-Girona'), ('m1 ', 'M1-Girona')):
        f = LAB/'taticas-testadas'/(arq+'.json')
        if chave in nome+' ' and f.is_file():
            t = json.loads(f.read_text(encoding='utf-8'))['teams'][0]
            lab = [(a['position'].rstrip('0'), a['role'], b['position']) for a, b in zip(*t['phases'])]
            livres = list(range(11))
            for i in range(11):
                j = next((j for j in livres if simples(lab[j][0]) == com[i] and simples(lab[j][2]) == sem[i]), None)
                if j is not None:
                    funcoes[i] = lab[j][1]; livres.remove(j)
            break
    return list(zip(com, funcoes, sem))


def simples(p):
    for n in ('AMC', 'DC', 'DM', 'MC', 'ST'):
        if p.startswith(n):
            return n
    return p


def setor(com, sem):
    if com == 'GK': return 'GK'
    if com == 'DC': return 'ZAG'
    if com in ('MR', 'ML', 'WBR', 'WBL', 'DR', 'DL', 'AMR', 'AML') and sem in ('DR', 'DL', 'WBR', 'WBL', 'MR', 'ML'): return 'ALA'
    if com in ('DM', 'MC'): return 'VOL'
    return 'ATA'


def rotulo(posto):
    s = setor(posto[0], posto[2])
    if s == 'ALA': return 'Ala direito' if posto[0].endswith('R') else 'Ala esquerdo'
    if s == 'ATA' and posto[2] == 'AMC': return 'Atacante que vira meia'
    return NOME[s]


def media(raw, needs):
    a, b = needs
    return (2*sum(getattr(raw, x) for x in a)+sum(getattr(raw, x) for x in b))/(2*len(a)+len(b))/5


def fam(p, pos):
    return getattr(p.positions, 'stc' if pos == 'ST' else pos.lower())


class Posto:
    """Avalia jogadores num posto."""
    def __init__(self, chave, jogadores):
        self.com, self.funcao, self.sem = chave
        amostra = [p for p in jogadores if p.ability.current >= 110 and fam(p, self.com) >= 15]
        xs = [p.ability.current for p in amostra]; ys = [self.aptidao(p) for p in amostra]
        mx, my = sum(xs)/len(xs), sum(ys)/len(ys)
        self.b = sum((x-mx)*(y-my) for x, y in zip(xs, ys))/sum((x-mx)**2 for x in xs); self.a = my-self.b*mx

    def aptidao(self, p):
        n = NEEDS['roles'].get(self.funcao) or NEEDS['positions'][self.com]
        return .6*media(p.raw_attributes, n)+.4*media(p.raw_attributes, NEEDS['positions'][self.sem])

    def serve(self, p):
        f = fam(p, self.com), fam(p, self.sem)
        return max(f) >= 15 and min(f) >= 8

    def nivel(self, p):
        falta = sum(max(0, 15-fam(p, q)) for q in {self.com, self.sem})
        return p.ability.current-3*falta+3*(self.aptidao(p)-self.a-self.b*p.ability.current)


def melhor_onze(lista, elenco):
    """Atribuição ótima do elenco aos 11 postos."""
    from desktop_ideal_squad import assign
    tab = [[x.nivel(p) for p in elenco] for x in lista]
    return [elenco[i] for i in assign(tab)]


def dinheiro(v):
    if v is None: return '?'
    return f'{v/1e6:.1f}M' if v >= 1e6 else f'{v/1e3:.0f}k' if v >= 1e4 else f'{v:.0f}'


def joia(p):
    """Promessa que não se vende."""
    return p.age is not None and p.age <= 21 and (p.ability.potential or 0) >= 155


def clausula(p):
    for c in (p.contract.clauses if p.contract else ()):
        if 'RELEASE' in getattr(c.kind.label, 'name', '') and 'FEE' in c.kind.label.name and c.value:
            return c.value, c.kind.label.name
    return None


def custo(p):
    """Preço provável: valor + 25%, ou a cláusula de rescisão se for mais barata. None = sem preço conhecido."""
    if p.club_uid is None: return 0
    c = clausula(p); v = p.transfer_value*1.25 if p.transfer_value_state.value == 'ok' else None
    return min((x for x in (v, c[0] if c else None) if x is not None), default=None)


def promessas(todos, eu, lista, hoje, verba, com_vendas, teto):
    """Jovens (até 21) com potencial 165+, os mais perto de 200 primeiro."""
    def pos(p):
        nomes = []
        for x in lista:
            n = rotulo((x.com, x.funcao, x.sem))
            if n not in nomes and max(fam(p, x.com), fam(p, x.sem)) >= 14: nomes.append(n)
        return ', '.join(nomes)
    def nota(p):       # potencial manda; profissionalismo, ambição e determinação dizem se ele chega lá
        q = p.personality
        return p.ability.potential+(.7*(q.professionalism-10)+.4*(q.ambition-10) if q else 0)+.4*(p.attributes.determination-10)+.1*(p.ability.current-90)
    def aos18(p):
        d = p.birth_date; return datetime.date(d.year+18, d.month, min(d.day, 28))
    def linha(p):
        q = p.personality; c = clausula(p); d = aos18(p)
        dono = p.loan_parent_club_name if p.on_loan else p.club_short_name or p.club_name or 'sem clube'
        preco = 'livre' if p.club_uid is None else dinheiro(p.transfer_value) if p.transfer_value_state.value == 'ok' else 'sem preço'
        idade18 = '' if d <= hoje else ' | clube do nosso país, pode vir já' if p.club_nation_id == eu.nation_id else f' | faz 18 em {d:%m/%Y}'
        return (f"   {p.name} ({p.age}, {dono}) CA {p.ability.current} -> {p.ability.potential} | {pos(p) or 'fora da tática'} | {preco}"
                + (f" (cláusula {dinheiro(c[0])})" if c else '')+f" | sal. {dinheiro(p.contract.wage) if p.contract and p.contract.wage else '?'}"
                f" | prof {q.professionalism if q else '?'} det {p.attributes.determination}{idade18}")
    J = sorted((p for p in todos if p.age is not None and p.age <= 21 and (p.ability.potential or 0) >= 165), key=lambda p: -nota(p))
    fora = [p for p in J if p.club_uid != eu.uid and p.loan_parent_club_uid != eu.uid]
    util = [p for p in fora if custo(p) is not None and pos(p) and p.reputation.current <= eu.reputation+400 and (not p.contract or (p.contract.wage or 0) <= teto)]
    S = ['', '######## PROMESSAS (até 21 anos, potencial 165 ou mais) ########',
         f"No save há {sum(p.ability.potential >= 190 for p in J)} com 190+, {sum(p.ability.potential >= 180 for p in J)} com 180+, {sum(p.ability.potential >= 170 for p in J)} com 170+. Nenhum chega a 200."
         if not any(p.ability.potential >= 200 for p in J) else 'Há jogadores com potencial 200.']
    for t, L, n in ((f'CABE NA VERBA ({dinheiro(verba)})', [p for p in util if custo(p) <= verba], 15),
                    (f'JUNTANDO DINHEIRO (até {dinheiro(com_vendas)})', [p for p in util if verba < custo(p) <= com_vendas], 15),
                    ('OS MAIORES DO MUNDO (para saberes quem são)', sorted(fora, key=lambda p: -p.ability.potential), 12),
                    ('JÁ SÃO TEUS - não vender', sorted((p for p in todos if joia(p) and p.club_uid == eu.uid), key=lambda p: -p.ability.potential), 8)):
        S.append(t+':'); S += [linha(p) for p in L[:n]] or ['   ninguém']
    S += ['Menor de 18 de outro país: em regra só chega aos 18 (entre clubes da UE pode ser aos 16). O jogo mostra a data na proposta.',
          'Potencial é teto, não garantia: precisa de jogar, treinar e ter profissionalismo alto.']
    cabe = [p for p in util if custo(p) <= verba]
    # no topo primeiro quem pode vir já: maior de 18 ou de clube do nosso país
    ja = lambda p: aos18(p) <= hoje or p.club_nation_id == eu.nation_id
    escolha = sorted(cabe, key=lambda p: not ja(p))[:5]+sorted((p for p in util if verba < custo(p) <= com_vendas), key=lambda p: not ja(p))[:1]+[p for p in util if verba < custo(p) <= com_vendas and not ja(p)][:2]
    # v1.37.0: 180+ que se conseguem pagar entram sempre, mesmo sem lugar na tática de hoje; quem chega mais cedo vem primeiro
    estrelas = sorted((p for p in fora if p.ability.potential >= 180 and custo(p) is not None and custo(p) <= com_vendas and p.reputation.current <= eu.reputation+400 and (not p.contract or (p.contract.wage or 0) <= teto)),
                      key=lambda p: (custo(p) > verba, max(aos18(p), hoje) if not ja(p) else hoje, -p.ability.potential))[:4]
    i = next(i for i, l in enumerate(S) if l.startswith('CABE NA VERBA'))
    S[i:i] = ['POTENCIAL 180+ AO NOSSO ALCANCE (o preço é estimado, o clube pode pedir mais):']+([linha(p) for p in estrelas] or ['   ninguém'])
    escolha = estrelas+[p for p in escolha if p not in estrelas]
    topo = [(p, pos(p) or 'fora da tática', '' if ja(p) else f'só pode vir aos 18 ({aos18(p):%m/%Y}): combinar já'+(', ou aos 16 entre clubes da UE' if eu.nation_id == 170 else '')) for p in escolha]
    return S, topo


def oferta(p, hoje, fim_epoca, verba):
    """O que pedir ao Diretor Desportivo."""
    if p.club_uid is None: return 'sem clube: só contrato'
    if p.contract and p.contract.end and p.contract.end <= fim_epoca and not p.on_loan:
        return ('sem taxa, mas com prémio e agente: oferece contrato agora' if hoje.month <= 6 else f'sem taxa, mas com prémio e agente: oferece contrato em 01/{hoje.year+1}')
    c = clausula(p); v = p.transfer_value if p.transfer_value_state.value == 'ok' else None
    t = f'paga a cláusula, {dinheiro(c[0])}' if c and (v is None or c[0] <= v*1.25) else f'oferece {dinheiro(v)}, vai até {dinheiro(v*1.25)}'
    return t if custo(p) <= verba else t+' (vende antes)'


def escreve_topo(saida, dados, jovens, hoje, fim_epoca, verba, ficha):
    """sugestoes-topo.txt: uma linha por sugestão, campos separados por tabulação, para o painel do plugin."""
    L, vistos = [], set()
    def campo(*c): L.append('\t'.join(str(x).replace('\t', ' ') for x in c))
    dono = lambda p: (p.loan_parent_club_name if p.on_loan else p.club_short_name or p.club_name) or 'sem clube'
    for d in dados:
        for grupo in (sorted(d['gratis']+d['cabe'], key=lambda t: -t[0]), d['venda']):
            e = next(((n, p) for n, p in grupo if p.uid not in vistos), None)
            if e: break
        if not e: continue
        n, p = e; vistos.add(p.uid)
        campo('JA', p.name, p.age, dono(p), d['grupo'], p.ability.current, p.ability.potential or '?', oferta(p, hoje, fim_epoca, verba), f"+{n-d['nivel0']:.0f} sobre {d['fraco'].name}", ficha.get(p.uid, 0))
    for p, onde, nota in jovens:
        if p.uid in vistos: continue
        vistos.add(p.uid)
        campo('PROMESSA', p.name, p.age, dono(p), onde.split(', ')[0], p.ability.current, p.ability.potential, oferta(p, hoje, fim_epoca, verba), nota, ficha.get(p.uid, 0))
    f = Path(saida).with_name('sugestoes-topo.txt'); t = f.with_suffix('.tmp')
    t.write_text(f'{hoje:%d/%m/%Y}\t{dinheiro(verba)}\n'+'\n'.join(L)+'\n', encoding='utf-8'); os.replace(t, f)


def ler(origem):
    import desktop_save_compat
    desktop_save_compat.install(); reparar_leitor()
    import fmsave
    origem = Path(origem)
    if origem.is_dir():
        saves = [f for f in origem.glob('*.fm') if 'overwrite backup' not in f.name]
        origem = max(saves, key=lambda f: f.stat().st_mtime)
    with fmsave.open(origem) as save:
        hoje = save.info.game_date
        clube = save.managed_clubs()[0]
        clubes = {c.uid: c for c in save.clubs()}
        eu = clubes[clube.club_uid]
        # o FM27 guarda o futebol feminino no mesmo banco: fica só quem é de clube do mesmo género do meu
        genero = lambda uid: clubes[uid].gender.raw if uid in clubes and clubes[uid].gender else None
        todos = [p for p in save.players() if p.name and p.ability.current
                 and (p.club_uid is None or genero(p.team_club_uid or p.club_uid) == eu.gender.raw)]
        # número interno da pessoa no jogo (posição na base + 1, com o tipo 1 no byte de cima; conferido em 71 de 71 jogadores do Girona): serve para o painel abrir a ficha com um clique
        ficha = {}
        try:
            reg = save._context.player_records()
            ficha = {uid: (reg.pindexes[i]+1) | 0x01000000 for uid, i in reg.position_by_uid.items()}
        except Exception as e:
            avisar(f'não liguei os jogadores às fichas do jogo ({e}): os cliques na lista não abrem a ficha')
        equipa = eu.teams[0].team_id
        try:
            from fmsave.readers import tactics as _t  # noqa: F401
            taticas = [t for t in save.tactics() if t.team_id == equipa]
        except Exception as e:
            taticas = []; avisar(f'não li as táticas ({e})')
        try:
            contas = [f for f in save.finances() if f.club_uid == eu.uid][-1]
        except Exception as e:
            contas = None; avisar(f'não li as contas do clube ({e}): a verba aparece como zero')
    return dict(hoje=hoje, clubes=clubes, eu=eu, todos=todos, ficha=ficha, taticas=taticas, contas=contas, save=origem.name)


def main(origem, saida):
    """origem: o save, ou o que o relatório do diretor já leu dele (assim não se lê duas vezes)."""
    global LUGARES; LUGARES = Path(saida).with_name('escalacao-lugares.txt')
    d = origem if isinstance(origem, dict) else ler(origem)
    hoje, clubes, eu, todos, ficha, taticas, contas = (d[k] for k in ('hoje', 'clubes', 'eu', 'todos', 'ficha', 'taticas', 'contas'))
    if not taticas:
        raise ValueError('Não achei a tática do teu time no save')
    ativa = min(taticas, key=lambda t: t.index)
    verba = max(0, contas.transfer_budget_remaining or 0) if contas else 0
    folga = max(0, (contas.wage_budget_weekly or 0)-(contas.wage_payroll_weekly or 0)) if contas else 0

    elenco = [p for p in todos if p.club_uid == eu.uid and p.ability.current >= 80]
    chaves = postos(ativa)
    lista = [Posto(c, todos) for c in chaves]
    onze = melhor_onze(lista, elenco)
    # quanto entraria vendendo os 3 reservas mais valiosos
    reservas = sorted((p for p in elenco if p not in onze and not p.on_loan and not joia(p)), key=lambda p: -(p.transfer_value or 0))[:3]
    com_vendas = verba+sum(p.transfer_value or 0 for p in reservas)

    grupos = {}
    for c, x, p in zip(chaves, lista, onze):
        g = grupos.setdefault(rotulo(c), [])
        g.append((x, p, x.nivel(p)))
    fim_epoca = datetime.date(hoje.year+(hoje.month >= 7), 6, 30)
    # quem aceitaria vir: reputação do jogador até um pouco acima da do clube
    limite_rep = eu.reputation+400
    # teto salarial: o maior salário que o clube já paga ou a folga da folha, o que for maior, com 20% de margem
    maior = max((p.contract.wage or 0 for p in elenco if p.contract), default=0)
    teto = 1.2*max(maior, folga)
    recente = hoje-datetime.timedelta(days=150)
    dados = []
    for g, titulares in grupos.items():
        x, fraco, nivel0 = min(titulares, key=lambda t: t[2])
        cands = []
        for p in todos:
            if p.club_uid == eu.uid or p.loan_parent_club_uid == eu.uid or not x.serve(p) or p.ability.current < 100: continue
            if p.age is not None and p.age > 32: continue
            n = x.nivel(p)
            if n < nivel0+4: continue
            cands.append((n, p))
        cands.sort(key=lambda t: -t[0])
        peso = PESO[setor(x.com, x.sem)]
        dados.append(dict(grupo=g, posto=x, fraco=fraco, nivel0=nivel0, cands=cands, peso=peso, titulares=titulares))

    def possivel(p):
        # chegou há pouco: o clube quase nunca vende
        if p.contract and (p.contract.wage or 0) > teto: return False
        return p.reputation.current <= limite_rep and not (p.club_join_date and p.club_join_date > recente and p.club_uid)

    def linha(n, p, d):
        fim = p.contract.end if p.contract else None
        dono = p.loan_parent_club_name if p.on_loan else p.club_short_name or p.club_name
        pot = p.ability.potential if p.ability.potential is not None else '?'
        preco = 'livre' if p.club_uid is None else dinheiro(p.transfer_value) if p.transfer_value_state.value == 'ok' else 'sem preço'
        sal = dinheiro(p.contract.wage) if p.contract and p.contract.wage else '?'
        c = clausula(p)
        if c: preco += f' (cláusula {dinheiro(c[0])})'
        return (f"   {p.name} ({p.age}, {dono or 'sem clube'}) CA {p.ability.current}/{pot} | nível {n:.0f} (+{n-d['nivel0']:.0f}) | {preco} | "
                f"sal. {sal}/sem | contrato {fim.strftime('%m/%Y') if fim else '-'} | +{(n-d['nivel0'])*d['peso']:.2f}")

    S = [f"CONTRATAÇÕES para \"{ativa.name}\" - {eu.name}, {hoje:%d/%m/%Y} (save {d['save']})",
         f"Verba {dinheiro(verba)} | folga salarial {dinheiro(folga)}/semana (maior salário atual {dinheiro(maior)}) | vendendo {', '.join(p.name for p in reservas)}: até {dinheiro(com_vendas)}",
         "PROMESSAS de potencial alto: no fim desta lista.",
         "Valores em libras. O último número é o ganho estimado de saldo de xG por jogo contra o Big Six.", ""]
    resumo = []
    for d in dados:
        p1 = [(n, p) for n, p in d['cands'] if possivel(p)]
        # o que falta para o nível dos bons do posto
        gratis = [(n, p) for n, p in p1 if p.club_uid is None or (p.contract and not p.on_loan and p.contract.end and p.contract.end <= fim_epoca)]
        ids = {p.uid for _, p in gratis[:4]}
        ok = lambda p: custo(p) is not None and p.club_uid is not None and p.uid not in ids
        cabe = [(n, p) for n, p in p1 if ok(p) and custo(p) <= verba]
        venda = [(n, p) for n, p in p1 if ok(p) and verba < custo(p) <= com_vendas]
        melhor = max([n for n, _ in gratis[:1]+cabe[:1]+venda[:1]], default=d['nivel0'])
        d.update(gratis=gratis[:4], cabe=cabe[:4], venda=venda[:4], ganho=(melhor-d['nivel0'])*d['peso'])
    dados.sort(key=lambda d: -d['ganho'])
    S.append('PRIORIDADE (onde um reforço possível rende mais)')
    for i, d in enumerate(dados, 1):
        S.append(f"{i}. {d['grupo']}: hoje {d['fraco'].name} (CA {d['fraco'].ability.current}, nível {d['nivel0']:.0f}) -> ganho até +{d['ganho']:.2f}")
    S.append('')
    for i, d in enumerate(dados, 1):
        S.append(f"== {i}. {d['grupo'].upper()} - teus: " + ', '.join(f"{p.name} {n:.0f}" for _, p, n in d['titulares']))
        for t, k in ((f"Contrato a acabar até {fim_epoca:%m/%Y} (acerto sem pagar ao clube) ou livre", 'gratis'), ('Cabe na verba', 'cabe'), ('Só vendendo os reservas acima', 'venda')):
            S.append('  '+t+':')
            S += [linha(n, p, d) for n, p in d[k]] or ['   ninguém melhor que o teu titular']
        S.append('')
    S += ['Como ler: CA = habilidade atual/potencial (0-200). "Nível" já desconta posição fraca e soma atributos da função.',
          f'Filtro: até 32 anos, reputação compatível com o clube, salário atual até {dinheiro(teto)}/semana, sem quem trocou de clube há menos de 5 meses.',
          'Não verifico: interesse real do jogador, vaga de extracomunitário, licença, taxa do agente. O clube costuma pedir acima do valor.']
    extra, jovens = promessas(todos, eu, lista, hoje, verba, com_vendas, teto); S += extra
    escreve_topo(saida, dados, jovens, hoje, fim_epoca, verba, ficha)
    saida = Path(saida); tmp = saida.with_suffix('.tmp')
    S += [f'AVISO: {x}' for x in AVISOS]
    tmp.write_text('\n'.join(S)+'\n', encoding='utf-8'); os.replace(tmp, saida)
    print('\n'.join(S)); return chaves


if __name__ == '__main__':
    try:
        r = main(sys.argv[1], sys.argv[2])
        if '--postos' in sys.argv: print(r)
    except Exception as erro:
        Path(sys.argv[2]).write_text(f'ERRO nas contratações: {erro}\n', encoding='utf-8')
        raise

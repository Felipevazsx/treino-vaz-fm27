"""v1.36.0: quem emprestar e para que clubes, para os jovens terem minutos. Só contas, sem ler o save.
Medido em 01/01/2027 entre dois saves (14/02 e 17/03/2026), só com clubes que têm minutos gravados, 3.516 jogadores até 24 anos:
subida da habilidade por mês, quase sem jogar -> a jogar 60% ou mais: até 18 anos 0,67 -> 1,81; 19 e 20: 0,32 -> 1,22; 21 e 22: 0,11 -> 0,54. Abaixo de 15% dos minutos não se nota.
E em 641 emprestados, jogaram 35% ou mais: 83% dos que eram o melhor da posição no clube novo, 59% com um melhor, 38% com dois, 15% com três."""
import collections

IDADE, FALTA_MIN, MARGEM = (19, 23), 8, 15     # até aos 18 ficam: jogam no Sub-20 e treinam cá
DIF = (-8, 15)                                 # habilidade dele menos a média do onze do clube: abaixo não joga, acima o clube é fraco demais
CLUBES_MIN = 10                                # com menos clubes possíveis não aparece proposta
JOGA, PARADO = .35, .15                        # parte dos minutos do mais usado do clube


def por_clube(todos):
    r = collections.defaultdict(list)
    for p in todos:
        if p.club_uid is not None and not p.team_slot: r[p.club_uid].append(p)
    return {c: g for c, g in r.items() if len(g) >= 15}


def melhores(p, gente):
    """Quantos do clube jogam numa posição natural dele e são melhores."""
    pos = set(p.natural_positions) or set(p.accomplished_positions)
    return sum(q.ability.current > p.ability.current and bool(pos & set(q.natural_positions)) for q in gente if q.uid != p.uid)


def onde_joga(p, clubes, nosso):
    """{clube: quantos melhores} só dos clubes onde é provável que jogue."""
    r = {}
    for c, gente in clubes.items():
        if c == nosso: continue
        ca = sorted((q.ability.current for q in gente), reverse=True)[:11]
        if DIF[0] <= p.ability.current-sum(ca)/11 <= DIF[1]:
            m = melhores(p, gente)
            if m <= (0 if 'GK' in p.natural_positions else 1): r[c] = m
    return r


def chao(nossos):
    """Potencial mínimo para valer a pena: 15 abaixo da média dos nossos 11 melhores."""
    ca = sorted((p.ability.current for p in nossos), reverse=True)[:11]
    return sum(ca)/max(1, len(ca))-MARGEM


def serve(p, minimo, minutos, ref):
    """Precisa de sair para jogar? (o lugar no plantel vê-se à parte)"""
    pa = p.ability.potential or 0
    return bool(p.age and IDADE[0] <= p.age <= IDADE[1] and not p.on_loan and pa >= minimo and pa-p.ability.current >= FALTA_MIN and minutos < JOGA*ref)


def cedidos(fora, clubes, minutos):
    """Linhas do painel sobre os nossos que estão emprestados, os que não jogam primeiro."""
    L = []
    for p in fora:
        ref = max((minutos.get(q.uid, (0,))[0] for q in clubes.get(p.club_uid, [])), default=0); m = minutos.get(p.uid, (0,))[0]; onde = p.club_short_name or p.club_name or 'outro clube'
        if (p.ability.potential or 0)-p.ability.current < FALTA_MIN or (p.age or 99) > 24: continue
        f = m/ref if ref else None
        t = 'essa liga não grava minutos' if ref < 180 else 'NÃO JOGA: pede o regresso ou troca de clube' if f < PARADO else 'joga pouco' if f < JOGA else 'joga bem'
        L.append((9 if ref < 180 else f, f"{p.name} ({p.age}) em {onde}: {m} min de {ref}, {t}"))
    return [t for _, t in sorted(L, key=lambda z: z[0])]

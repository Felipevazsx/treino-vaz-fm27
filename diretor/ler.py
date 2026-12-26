"""Relatório do diretor: finanças, contratos, plantel completo, propostas e equipa técnica, lidos do save (só leitura).
   python ler.py <arquivo .fm> <pasta com escalacao-lugares.txt>"""
import sys, datetime
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'contratacoes'))
import contratar as C
import desktop_save_compat; desktop_save_compat.install()
import fmsave
D = C.dinheiro


def tenta(nome, f):
    try: return list(f())
    except Exception as e: print(f'!! {nome}: {type(e).__name__} {e}'); return []


def main(origem, pasta):
    C.LUGARES = Path(pasta)/'escalacao-lugares.txt'
    with fmsave.open(origem) as s:
        hoje = s.info.game_date; clubes = {c.uid: c for c in s.clubs()}; eu = clubes[s.managed_clubs()[0].club_uid]
        gen = lambda u: clubes[u].gender.raw if u in clubes and clubes[u].gender else None
        todos = [p for p in s.players() if p.name and p.ability.current and (p.club_uid is None or gen(p.team_club_uid or p.club_uid) == eu.gender.raw)]
        tat = min((t for t in s.tactics() if t.team_id == eu.teams[0].team_id), key=lambda t: t.index)
        fin = [f for f in tenta('finanças', s.finances) if f.club_uid == eu.uid]
        pat = [x for x in tenta('patrocínios', s.sponsorships) if x.club_uid == eu.uid]
        of = [x for x in tenta('propostas', s.transfer_offers) if eu.uid in (x.buyer_club_uid, x.seller_club_uid)]
        em = [x for x in tenta('empréstimos', s.loan_offers) if eu.uid in (x.borrower_club_uid, x.lender_club_uid)]
        ren = [x for x in tenta('renovações', s.pending_contract_renewals) if x.club_uid == eu.uid]
        con = [x for x in tenta('conversas', s.agent_contract_discussions) if x.club_uid == eu.uid]
        prom = tenta('promessas', s.player_promises)
        est = tenta('minutos', s.player_season_stats)
        staff = [x for x in tenta('staff', s.staff) if eu.uid in (x.club_uid, x.listed_club_uid)]
        ob = tenta('objetivos', s.competition_objectives)
    print(f'HOJE {hoje} {eu.name} rep {eu.reputation} | equipas', [(t.team_id, getattr(t, 'name', None) or getattr(t, 'slot', None)) for t in eu.teams])
    print('\n# FINANÇAS (mês | saldo | verba dada/resta | folha orçamento/gasta sem | receita s/transf | transf | total)')
    for f in fin[-14:]: print(f.month, *(D(x) if x is None or x >= 0 else '-'+D(-x) for x in (f.balance, f.transfer_budget_allocated, f.transfer_budget_remaining, f.wage_budget_weekly, f.wage_payroll_weekly, f.income_excluding_transfers, f.net_transfers, f.net)), sep=' | ')
    print('patrocínios', [(x.kind.label.name if x.kind.label else x.kind.raw, D(x.annual_value), str(x.end)) for x in pat])
    print('\n# OBJETIVOS'); [print(' ', str(x)[:260]) for x in ob[:12]]
    nome = {p.uid: p.name for p in todos}
    print('\n# PROPOSTAS'); [print(' ', x.player_name, x.seller_club_name, '->', x.buyer_club_name, D(x.fee), x.submitted_on, x.transfer_date, x.status.raw) for x in of]
    print('# EMPRÉSTIMOS PROPOSTOS'); [print(' ', x.player_name, x.lender_club_name, '->', x.borrower_club_name, x.status.raw) for x in em]
    print('# RENOVAÇÕES'); [print(' ', nome.get(x.player_uid), x.submitted_on, x.proposed_end, D(x.weekly_wage)) for x in ren]
    print('# CONVERSAS COM AGENTES'); [print(' ', nome.get(x.player_uid), x.discussed_on, x.proposed_end, D(x.weekly_wage_min), D(x.weekly_wage_max), x.playing_time.label) for x in con]
    if prom: print('promessas', prom[0].__class__.__annotations__.keys()); [print(' ', str(x)[:300]) for x in prom[:12]]
    chaves = C.postos(tat); L = [C.Posto(c, todos) for c in chaves]; nm = [C.rotulo(c) for c in chaves]
    MIN = {}
    if est:
        print('campos est', [k for k in est[0].__class__.__annotations__][:40])
        for e in est:
            m = getattr(e, 'minutes', None) or getattr(e, 'minutes_played', None) or 0; MIN[e.player_uid] = MIN.get(e.player_uid, 0)+m
    meus = sorted((p for p in todos if eu.uid in (p.club_uid, p.loan_parent_club_uid) and p.ability.current >= 60), key=lambda p: (p.on_loan or False, -p.ability.current))
    print(f'\n# PLANTEL {len(meus)}: nome | idade | CA/PA | melhor lugar | equipa | min | salário | contrato | valor | estatuto | moral')
    for p in meus:
        b = sorted(((x.nivel(p), n) for x, n in zip(L, nm) if x.serve(p)), reverse=True); vis = {}
        for n, r in b: vis.setdefault(r, n)
        c = p.contract; q = p.personality; cl = C.clausula(p)
        emp = '' if not p.on_loan else (f' EMPRESTADO A {p.team_club_name}' if p.loan_parent_club_uid == eu.uid else f' EMPRESTADO POR {p.loan_parent_club_name}')+f' até {p.loan_end}'
        print(f"{p.name} | {p.age} | {p.ability.current}/{p.ability.potential} | {', '.join(f'{r} {n:.0f}' for r, n in vis.items()) or 'fora: '+'/'.join(p.natural_positions)} | eq{p.team_slot} | {MIN.get(p.uid, 0)} | {D(c.wage) if c else '?'} | {c.end if c else '?'} | {D(p.transfer_value) if p.transfer_value_state.value == 'ok' else p.transfer_value_state.value}{' cl '+D(cl[0]) if cl else ''} | {c.squad_status.label.name if c and c.squad_status and c.squad_status.label else '?'} | {p.raw_morale} | prof {q.professionalism if q else '?'} | entrou {p.club_join_date}{emp}")
    print(f'\n# EQUIPA TÉCNICA {len(staff)}')
    for x in sorted(staff, key=lambda x: -(x.wage or 0)):
        r = x.job_ratings; j = x.job.label.name if x.job and x.job.label else (x.job.raw if x.job else '?')
        rr = {k: getattr(r, k) for k in r.__class__.__annotations__ if getattr(r, k)} if r else {}
        print(f"{x.name} | {x.age} | {j} | eq{x.team_slot} | CA {x.ability.current if x.ability else '?'} | {D(x.wage)} | {x.contract_end} | {dict(sorted(rr.items(), key=lambda t: -t[1])[:4])}")


main(sys.argv[1], sys.argv[2])

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FM.UI;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.27.0: lê a folha da proposta (compra) e a do contrato de cada sugestão e diz quanto custa mesmo. SÓ LÊ: este ficheiro não envia nada ao jogo.
/// O jogo só entrega as folhas a quem disser quem propõe e que clubes entram (contextos human, BuyingClub, SellingClub, TargetClub).
internal static class Compras
{
    const uint CTipo = 825307168u, CCarreira = 1198877028u, CId = 1685218662u, CNumero = 1886680684u, CTexto = 1903577654u, CTrava = 1265967226u, CExcede = 829581688u;
    static readonly string[] DaPessoa = { "Name", "Club", "ContractClub", "CanHumanMakeTransferOffer", "CanBeOfferedContract", "TransferValueRange" };
    static readonly string[] DaCompra = { "CanMakeTransferOffer", "TotalTransferCostValue", "TransferBudgetCostValue", "TransferOfferWageBudgetRemainingValue" };
    static readonly string[] DoContrato = { "IsWillingToEnterNegotiations", "Wage", "LoyaltyBonus", "AgentFee", "StartDate", "WeeklyWageComponentInfo", "LoyaltyBonusComponentInfo", "AgentFeeComponentInfo" };
    public static readonly Dictionary<long, string> Vistos = new();     // ficha -> texto para o painel
    static float ate;
    public static bool ACorrer { get => UnityEngine.Time.unscaledTime < ate; private set => ate = value ? UnityEngine.Time.unscaledTime + 30f : 0f; }

    static bool Ha(TypedValue v) => v != null && !v.IsNull;

    public static void Ver(List<Contratacoes.Sugestao> quem, Action<string> fim)
    {
        if (ACorrer) return;
        if (Partida.Impede() is string porque) { fim("Compras: agora não, " + porque); return; }
        ACorrer = true; Vistos.Clear(); var linhas = new List<string>(); int cabem = 0;
        string[] eu = { "Human", "Human.Club", "Human.Club.TransferBudget" };
        LerTodos(eu, v =>
        {
            var humano = Pegar(v, eu[0]); var clube = Pegar(v, eu[1]); long? verba = Numero(Pegar(v, eu[2])), carreira = RefCampo(clube, CCarreira), folga = null;
            if (!Ha(humano) || carreira == null) { ACorrer = false; fim("Compras: o jogo não disse quem é o clube"); return; }
            Uma(0);

            void Uma(int i)
            {
                if (i >= quem.Count) { Acabar(); return; }
                ate = UnityEngine.Time.unscaledTime + 30f;
                var q = quem[i]; void Seguinte() => Depois(0.1f, () => Uma(i + 1));
                void Nota(CompraRegra.Veredito r, string modo, string t)
                {
                    if (r == CompraRegra.Veredito.Cabe) cabem++;
                    string x = $"{CompraRegra.Rotulo(r)} {modo}: {t}";
                    Vistos[q.Id] = Vistos.TryGetValue(q.Id, out var a) ? a + "  |  " + x : x;
                    linhas.Add($"{q.Nome} ({q.Idade}, {q.Clube}, {q.Posicao}) {x}"); Plugin.Log.LogInfo("[Treino] compras, só ver: " + linhas[^1]);
                }
                if (q.Id <= 0) { Seguinte(); return; }
                var ids = new Il2CppSystem.Collections.Generic.List<InteropReference.Pair>();
                foreach (var (c, n) in new[] { (CTipo, 28L), (CCarreira, carreira.Value), (CId, q.Id) }) ids.Add(new InteropReference.Pair(c, (int)n));
                var pessoa = TypedValue.Create<PersonReference>(new PersonReference(ids));
                string e = NovoEscopo() + ".person"; Segurar(e, pessoa);
                LerTodos(DaPessoa.Select(c => $"{e}.{c}").ToList(), w =>
                {
                    TypedValue P(string c) => Pegar(w, $"{e}.{c}");
                    string nome = LimparNome(Texto(P("Name")) ?? "?");
                    if (nome != q.Nome) { Nota(CompraRegra.Veredito.SemDados, "", $"o número é de {nome}"); Seguinte(); return; }
                    // emprestado: negoceia-se com o dono do contrato, não com o clube onde joga
                    var dono = Ha(P("ContractClub")) ? P("ContractClub") : P("Club");
                    if (RefCampo(dono, CId) is long d0 && d0 == RefCampo(clube, CId)) { Nota(CompraRegra.Veredito.NaoDa, "", "já é nosso"); Seguinte(); return; }
                    bool compra = Ha(dono) && Verdade(P("CanHumanMakeTransferOffer")), contrato = Verdade(P("CanBeOfferedContract"));
                    if (!compra && !contrato) { Nota(CompraRegra.Veredito.NaoDa, "", "o jogo não deixa fazer proposta nem contrato"); Seguinte(); return; }
                    long? minimo = Numero(Campo(P("TransferValueRange"), 1903577653u)) is long vr && vr > 0 ? (vr >= 1000000000 ? vr / 1000000000 : vr) : null;     // mínimo e máximo no mesmo número
                    // a folha da compra também diz a folga de salários, por isso vem primeiro
                    if (compra) Folha("TransferOfferEditSession", DaCompra, dono, L =>
                    {
                        folga = Numero(L("TransferOfferWageBudgetRemainingValue")) ?? folga;
                        var (r, t) = CompraRegra.Ver(new CompraRegra.Dados { PodePropor = Verdade(L("CanMakeTransferOffer")), ValorMin = minimo, AcabaContrato = contrato, Verba = verba, FolgaSemanal = folga, Total = Numero(L("TotalTransferCostValue")), Agora = Numero(L("TransferBudgetCostValue")) });
                        Nota(r, "compra", t);
                        if (contrato) VerContrato(); else Seguinte();
                    });
                    else VerContrato();

                    void VerContrato() => Folha("ContractEditSession", DoContrato, null, L =>
                    {
                        long? V(string c) => Numero(Campo(L(c), CNumero));
                        var d = new CompraRegra.Dados
                        {
                            PodePropor = true, Contrato = true, AceitaNegociar = Ha(L("IsWillingToEnterNegotiations")) ? Verdade(L("IsWillingToEnterNegotiations")) : null,
                            Verba = verba, FolgaSemanal = folga, Salario = V("Wage"), Premio = V("LoyaltyBonus"), Agente = V("AgentFee"), Inicio = Texto(Campo(L("StartDate"), CTexto)) ?? "",
                        };
                        foreach (var (c, n) in new[] { ("WeeklyWageComponentInfo", "o salário"), ("LoyaltyBonusComponentInfo", "o prémio"), ("AgentFeeComponentInfo", "a comissão do agente") })
                            if (Verdade(Campo(Campo(L(c), CTrava), CExcede))) d.Direcao.Add(n);
                        var (r, t) = CompraRegra.Ver(d); Nota(r, "contrato", t); Seguinte();
                    });

                    void Folha(string qual, string[] campos, TypedValue vende, Action<Func<string, TypedValue>> pronto)
                    {
                        string f = NovoEscopo(); Segurar(f + ".person", pessoa); Segurar(f + ".human", humano); Segurar(f + ".BuyingClub", clube);
                        if (vende != null) { Segurar(f + ".SellingClub", vende); Segurar(f + ".TargetClub", vende); }
                        LerTodos(new[] { $"{f}.person.{qual}" }, z =>
                        {
                            var folha = Pegar(z, $"{f}.person.{qual}");
                            if (!Ha(folha)) { pronto(_ => null); return; }
                            string g = NovoEscopo() + ".folha"; Segurar(g, folha);
                            LerTodos(campos.Select(c => $"{g}.{c}").ToList(), k => pronto(c => Pegar(k, $"{g}.{c}")), 4f);
                        }, 4f);
                    }
                });
            }

            void Acabar()
            {
                ACorrer = false;
                string topo = $"Verba {(verba is long b ? CompraRegra.Reais(b) : "?")}, folga de salários {(folga is long s ? CompraRegra.Reais(s) + "/semana" : "?")}. Termos iniciais do jogo; o clube e o jogador podem pedir mais. Nada foi enviado.";
                try { File.WriteAllLines(Path.Combine(Plugin.Pasta, "compras.txt"), new[] { topo }.Concat(linhas), new UTF8Encoding(false)); } catch (Exception x) { Plugin.Log.LogWarning("[Treino] compras: " + x.Message); }
                fim($"Compras, só ver: {quem.Count} jogadores, {cabem} propostas cabem. {topo}");
            }
        });
    }
}

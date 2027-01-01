using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FM.GamePlugin;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.22.0: responde a TODAS as propostas por jogadores nossos (ele deu autonomia em 26/12). O mínimo de cada um vem do diretor.
/// Formato gravado do jogo em 26/12/2026 (EspiaoTatica, 3 respostas reais).
internal static class Propostas
{
    const uint Aceitar = 1832014419u, Rejeitar = 929649002u;
    const uint CTipo = 825307168u, CClubeNosso = 1668052322u, CNumero = 1768842360u, CId = 1685218662u, CValores = 1903577653u, CNome = 1886680684u, CTexto = 1903577654u;
    const string Raiz = "Human.Club.TransferActivity.";
    static readonly string[] DaProposta = { "ActiveTransferDirection", "BuyingClub", "OfferRequiresResponse", "CanAcceptOffer", "CanRejectCancelWithdrawOffer", "TotalTransferCost", "TransferActivityTableFeeString1", "TransferOfferTypeString", "TransferFeesTooltipList", "TransferClausesTooltipList", "LoanFutureFeesTooltipList", "LoanToBuyFeesTooltipList", "SellingClub", "BuyingClub.Name" };
    static readonly string[] DaPessoa = { "Name", "TransferValueRange", "ContextContractWeeklyWage" };
    static readonly HashSet<long> vistas = new();      // cada proposta é decidida uma vez por sessão
    static float ate;                                   // com prazo: se uma leitura falhar a meio, não fica preso
    public static bool ACorrer { get => UnityEngine.Time.unscaledTime < ate; private set => ate = value ? UnityEngine.Time.unscaledTime + 45f : 0f; }
    static string Registo => Path.Combine(Plugin.Pasta, "propostas-log.txt");

    /// Quantas propostas de saída esperam resposta (leitura barata, para chamar de poucos em poucos segundos).
    public static void Pendentes(Action<long> pronto) => LerTodos(new[] { Raiz + "TransferOffersRequireResponseCountOut" }, v => pronto(Numero(Pegar(v, Raiz + "TransferOffersRequireResponseCountOut")) ?? 0));

    /// propostas-minimos.txt (semanal.py): ficha, % mínima do valor, 1 = pode ser emprestado.
    /// null = o ficheiro existe mas não se leu: sem os mínimos não se responde a ninguém (podia vender quem não está à venda).
    static Dictionary<long, (int Pct, bool Emprestar)> Minimos()
    {
        var r = new Dictionary<long, (int, bool)>();
        bool lido = Falhas.LerMemoria("preços mínimos de venda", Path.Combine(Plugin.Pasta, "propostas-minimos.txt"), t =>
        {
            foreach (var l in t) { var c = l.Split('\t'); if (c.Length > 2 && long.TryParse(c[0], out var id) && int.TryParse(c[1], out var p)) r[id] = (Math.Max(p, 50), c[2] == "1"); }
        });
        return lido ? r : null;
    }

    /// null = não há lista ou não é deste clube: aceita-se como antes, sem filtro.
    static Dictionary<long, HashSet<long>> OndeJoga(long nosso)
    {
        Dictionary<long, HashSet<long>> r = null; bool havia = false;
        Falhas.LerMemoria("clubes para emprestar", Path.Combine(Plugin.Pasta, "emprestimos-clubes.txt"), t => { var l = t.ToList(); havia = l.Count > 0; r = PropostaRegra.ClubesOndeJoga(l, nosso); });
        if (havia && r == null) Falhas.Registar("clubes para emprestar", "a lista é de outro clube; aceito sem ver se ele joga lá", false);
        return r;
    }

    static List<(string, string)> Pares(TypedValue l) => Linhas(l).Select(x => (Texto(Campo(x, CNome)) ?? "?", Texto(Campo(x, CTexto)) ?? "")).ToList();

    /// soVer = diz o que faria com todas as propostas de saída, mesmo já respondidas, e não envia nada.
    public static void Tratar(bool soVer, Action<string> fim)
    {
        if (ACorrer) return;
        var minimos = Minimos(); if (minimos == null) { fim(""); return; }
        ACorrer = true; var notas = new List<string>();
        void Acabar() { ACorrer = false; fim(string.Join("  |  ", notas)); }
        string lista = Raiz + "TransferActivityPlayerListOut";
        LerTodos(new[] { lista }, v0 =>
        {
            var gente = Linhas(Pegar(v0, lista)); string e = NovoEscopo();
            for (int i = 0; i < gente.Count; i++) Segurar($"{e}.G{i}", gente[i]);
            var cam = new List<string>();
            for (int i = 0; i < gente.Count; i++) { cam.Add($"{e}.G{i}.TransferOffers"); foreach (var c in DaPessoa) cam.Add($"{e}.G{i}.Person.{c}"); }
            if (cam.Count == 0) { Acabar(); return; }
            LerTodos(cam, v1 =>
            {
                var props = new List<(TypedValue Ref, int Dono, long Num)>();
                for (int i = 0; i < gente.Count; i++)
                    foreach (var o in Linhas(Pegar(v1, $"{e}.G{i}.TransferOffers"))) if (RefCampo(o, CTipo) == 134 && RefCampo(o, CNumero) is long n && props.All(x => x.Num != n)) props.Add((o, i, n));
                if (props.Count == 0) { Acabar(); return; }
                for (int k = 0; k < props.Count; k++) Segurar($"{e}.P{k}", props[k].Ref);
                LerTodos(props.SelectMany((_, k) => DaProposta.Select(c => $"{e}.P{k}.{c}")).ToList(), v2 =>
                {
                    var enviadas = new List<(int K, bool Sim, string Texto)>();
                    for (int k = 0; k < props.Count; k++)
                    {
                        TypedValue O(string c) => Pegar(v2, $"{e}.P{k}.{c}"); TypedValue Q(string c) => Pegar(v1, $"{e}.G{props[k].Dono}.Person.{c}");
                        long? nosso = RefCampo(props[k].Ref, CClubeNosso);
                        // só saídas do nosso clube: direção 2 e o vendedor somos nós
                        if (Numero(O("ActiveTransferDirection")) != 2 || nosso == null || RefCampo(O("SellingClub"), CId) != nosso) continue;
                        if (!soVer && (!Verdade(O("OfferRequiresResponse")) || !vistas.Add(props[k].Num))) continue;
                        long val = Numero(Campo(Q("TransferValueRange"), CValores)) ?? 0, a = val / 1000000000, b = val % 1000000000;      // mínimo e máximo no mesmo número
                        var d = new PropostaRegra.Dados
                        {
                            Jogador = LimparNome(Texto(Q("Name")) ?? "?"), Tipo = Texto(O("TransferOfferTypeString")) ?? "",
                            Taxa = Texto(O("TransferActivityTableFeeString1")) ?? "", Salario = Texto(Campo(Q("ContextContractWeeklyWage"), CTexto)) ?? "", ValorBruto = a > 0 ? (a + b) / 2 : b, TotalBruto = Numero(O("TotalTransferCost")) ?? 0,
                            PodeAceitar = soVer || Verdade(O("CanAcceptOffer")), PodeRejeitar = soVer || Verdade(O("CanRejectCancelWithdrawOffer")),
                            Extras = Pares(O("TransferFeesTooltipList")), Clausulas = Pares(O("TransferClausesTooltipList")),
                        };
                        d.ComOpcaoDeCompra = Linhas(O("LoanFutureFeesTooltipList")).Count + Linhas(O("LoanToBuyFeesTooltipList")).Count > 0;
                        if (RefCampo(props[k].Ref, 1348825715u) is long quem && minimos.TryGetValue(quem, out var m)) { d.Minimo = m.Pct; d.PodeEmprestar = m.Emprestar; }
                        if (d.PodeEmprestar && d.Tipo.StartsWith("Empréstimo") && RefCampo(props[k].Ref, 1348825715u) is long jog)
                        {
                            d.JogaLa = PropostaRegra.JogaNo(OndeJoga(nosso.Value), jog, RefCampo(O("BuyingClub"), CId));
                            Plugin.Log.LogInfo($"[Treino] empréstimo de {d.Jogador}: clube {RefCampo(O("BuyingClub"), CId)}, joga lá = {(d.JogaLa is bool jl ? jl ? "sim" : "não" : "não se sabe")}");
                        }
                        var (dec, porque) = PropostaRegra.Decidir(d);
                        string clube = LimparNome(Texto(O("BuyingClub.Name")) ?? "?"), txt = $"{d.Jogador} para {clube}: {porque}";
                        Plugin.Log.LogInfo($"[Treino] proposta {props[k].Num}{(soVer ? " (só ver)" : "")}: {dec} - {txt}");
                        if (d.Tipo == "Informações") Plugin.Log.LogInfo($"[Treino] pedido de informações, para aprender o formato: aceitar={d.PodeAceitar} rejeitar={d.PodeRejeitar} taxa={d.Taxa} ref={Descrever(props[k].Ref)}");
                        if (soVer) { notas.Add($"{dec}: {txt}"); continue; }
                        if (dec is PropostaRegra.Decisao.SemBotao or PropostaRegra.Decisao.Esperar) { notas.Add("ESPERA POR TI: " + txt); Anotar("espera por ti: " + txt); continue; }
                        bool sim = dec == PropostaRegra.Decisao.Aceitar;
                        try
                        {
                            GameSubsystems.Get<GameInteropSubsystem>().SendEvent(sim ? Aceitar : Rejeitar, props[k].Ref.Get().TryCast<InteropReference>(), TypedValue.Create<NullReference>(NullReference.Instance));
                            enviadas.Add((k, sim, txt));
                        }
                        catch (Exception x) { Plugin.Log.LogError("[Treino] proposta: " + x.Message); notas.Add("ESPERA POR TI: não consegui responder, " + txt); }
                    }
                    if (enviadas.Count == 0) { Acabar(); return; }
                    // confirma no próprio jogo: a proposta deixou de pedir resposta
                    Depois(2f, () =>
                    {
                        string f = NovoEscopo(); foreach (var x in enviadas) Segurar($"{f}.P{x.K}", props[x.K].Ref);
                        LerTodos(new[] { lista }.Concat(enviadas.SelectMany(x => new[] { $"{f}.P{x.K}.OfferRequiresResponse", $"{f}.P{x.K}.CanAcceptOffer" })).ToList(), v3 =>
                        {
                            foreach (var x in enviadas)
                            {
                                bool falhou = Verdade(Pegar(v3, $"{f}.P{x.K}.OfferRequiresResponse")) || Verdade(Pegar(v3, $"{f}.P{x.K}.CanAcceptOffer"));
                                string r = falhou ? "ESPERA POR TI: o jogo não registou a minha resposta, " + x.Texto : (x.Sim ? "ACEITE: " : "REJEITADA: ") + x.Texto;
                                notas.Add(r); Anotar(r); Plugin.Log.LogInfo("[Treino] " + r);
                            }
                            Acabar();
                        });
                    });
                });
            });
        });
    }

    static void Anotar(string t) => Falhas.Tentar("gravar o registo das propostas", () => File.AppendAllText(Registo, $"{System.DateTime.Now:dd/MM/yyyy HH:mm} {t}\n", new UTF8Encoding(false)));
}

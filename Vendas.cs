using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FM.GamePlugin;
using FM.UI;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.23.0: põe e tira jogadores nossos das listas de transferências e de empréstimos sem abrir ecrã nenhum.
/// As ordens vêm de diretor-accoes.txt (semanal.py). Usa a mesma folha que o ecrã "Situação de transferência" (gravado em 26/12, Vanat).
internal static class Vendas
{
    const uint CTipo = 825307168u, CCarreira = 1198877028u, CEu = 1348620377u, CClube = 1668052322u, CId = 1685218662u, CJogador = 1483434337u;
    const uint CNumero = 1886680684u, CTexto = 1903577654u, CSituacao = 2054573177u, CRotulo = 1952807028u;
    const uint Confirmar = 29u;
    const string TOpcoes = "SetTransferStatusTransferStatusOptionsList", TValor = "SetTransferStatusTransferStatus", LOpcoes = "SetTransferStatusLoanStatusOptionsList", LValor = "SetTransferStatusLoanStatus";
    public sealed class Ordem { public long Id; public string O = "", Nome = ""; public bool Emprestimo => O == "EMPRESTAR"; public bool Por => O != "TIRAR"; }
    static float ate;
    public static bool ACorrer { get => UnityEngine.Time.unscaledTime < ate; private set => ate = value ? UnityEngine.Time.unscaledTime + 60f : 0f; }
    static string Registo => Path.Combine(Plugin.Pasta, "propostas-log.txt");

    public static List<Ordem> LerOrdens()
    {
        var r = new List<Ordem>();
        Falhas.LerMemoria("ordens de venda do diretor", Path.Combine(Plugin.Pasta, "diretor-accoes.txt"), t => { foreach (var l in t) { var c = l.Split('\t'); if (c.Length > 2 && long.TryParse(c[0], out var id) && c[1] is "VENDER" or "EMPRESTAR" or "TIRAR") r.Add(new Ordem { Id = long.Parse(c[0]), O = c[1], Nome = c[2] }); } });
        return r;
    }

    static InteropReference.Pair Par(uint id, long v) => new(id, (int)v);
    static Il2CppSystem.Collections.Generic.List<InteropReference.Pair> Pares(params (uint Id, long V)[] p)
    {
        var l = new Il2CppSystem.Collections.Generic.List<InteropReference.Pair>(); foreach (var (id, v) in p) l.Add(Par(id, v)); return l;
    }

    // números das opções, vistos no jogo em 26/12: venda 0/1; empréstimo 0 = sem estatuto, 2 = disponível, 64 = indisponível
    static long Alvo(Ordem o) => !o.Por ? 0 : o.Emprestimo ? 2 : 1;
    static string Situacao(TypedValue v) => Texto(Campo(Campo(v, CSituacao), CRotulo)) ?? "?";

    /// soVer = abre as folhas, diz o que faria e não confirma nada.
    public static void Executar(List<Ordem> ordens, bool soVer, Action<string> fim)
    {
        if (ACorrer || ordens.Count == 0) { fim(""); return; }
        ACorrer = true; var notas = new List<string>();
        const string raiz = "Human.Club.TransferActivity";
        LerTodos(new[] { raiz }, v =>
        {
            var r = Pegar(v, raiz); long? car = RefCampo(r, CCarreira), eu = RefCampo(r, CEu), clube = RefCampo(r, CClube);
            if (car == null || eu == null || clube == null) { ACorrer = false; fim("Vendas: o jogo não disse quem é o clube"); return; }
            // o Girona B e o Sub-19 podem ter número de clube próprio: vale qualquer equipa que o clube treina
            var nossos = new HashSet<long> { clube.Value };
            Leitor.Equipes(eqs =>
            {
                string q = NovoEscopo(); for (int i = 0; i < eqs.Count; i++) Segurar($"{q}.T{i}.team", eqs[i].Ref);
                var cs = eqs.Select((_, i) => $"{q}.T{i}.team.Club").ToList();
                LerTodos(cs, w => { foreach (var c in cs) if (RefCampo(Pegar(w, c), CId) is long n) nossos.Add(n); Plugin.Log.LogInfo("[Treino] vendas, clubes nossos: " + string.Join(", ", nossos)); Uma(0); });
            });
            void Uma(int i)
            {
                if (i >= ordens.Count) { ACorrer = false; fim(string.Join("  |  ", notas)); return; }
                ate = UnityEngine.Time.unscaledTime + 60f;
                var o = ordens[i]; string e = NovoEscopo();
                void Nota(string t, bool guardar = true) { notas.Add(t); Plugin.Log.LogInfo("[Treino] vendas: " + t); if (guardar && !soVer) Falhas.Tentar("gravar o registo das vendas", () => File.AppendAllText(Registo, $"{System.DateTime.Now:dd/MM/yyyy HH:mm} {t}\n", new UTF8Encoding(false))); }
                void Seguinte() => Depois(0.3f, () => Uma(i + 1));
                var pessoa = TypedValue.Create<PersonReference>(new PersonReference(Pares((CTipo, 28), (CCarreira, car.Value), (CId, o.Id))));
                var folha = new SetTransferStatusReference(Pares((CTipo, 100), (CCarreira, car.Value), (CEu, eu.Value), (CJogador, o.Id), (CClube, clube.Value)));
                Segurar(e + ".person", pessoa); Segurar(e + ".player", pessoa); Segurar(e + ".folha", TypedValue.Create<SetTransferStatusReference>(folha));
                string opc = $"{e}.folha.{(o.Emprestimo ? LOpcoes : TOpcoes)}", val = $"{e}.folha.{(o.Emprestimo ? LValor : TValor)}", nome = e + ".person.Name", clb = e + ".person.Club", est = $"{e}.person.{(o.Emprestimo ? "LoanStatusDetails" : "TransferStatusDetails")}";
                LerTodos(new[] { opc, val, nome, clb, est }, w =>
                {
                    string quem = LimparNome(Texto(Pegar(w, nome)) ?? "?"), agora = Situacao(Pegar(w, est)); var linhas = Linhas(Pegar(w, opc));
                    Plugin.Log.LogInfo($"[Treino] vendas, folha de {quem} ({o.O}): situação={agora}; valor={Descrever(Pegar(w, val))}; opções={Descrever(Pegar(w, opc))}");
                    // o número tem de ser mesmo este jogador e ele tem de ser nosso
                    if (quem != o.Nome) { Nota($"não mexi em {o.Nome}: o número é de {quem}"); Seguinte(); return; }
                    if (RefCampo(Pegar(w, clb), CId) is not long dono || !nossos.Contains(dono)) { Nota($"não mexi em {quem}: não é nosso ({Descrever(Pegar(w, clb))})"); Seguinte(); return; }
                    bool listado = Numero(Campo(Pegar(w, val), CNumero)) is long at ? at == (o.Emprestimo ? 2 : 1) : agora.StartsWith("Listado");
                    if (listado == o.Por) { Seguinte(); return; }                       // já está como deve
                    var linha = linhas.FirstOrDefault(x => Numero(Campo(x, CNumero)) == Alvo(o));
                    string rot = Texto(Campo(linha, CTexto)) ?? "";
                    if (linha == null || o.Por && rot.IndexOf(o.Emprestimo ? "Disponível" : "lista", StringComparison.Ordinal) < 0) { Nota($"não consegui {o.O.ToLower()} {quem}: opção não encontrada"); Seguinte(); return; }
                    if (soVer) { Nota($"faria: {quem} -> {rot}"); Seguinte(); return; }
                    if (Partida.Impede() is string porque) { Nota($"não mexi em {quem}: {porque}", false); Seguinte(); return; }
                    Escutar(val, _ => { }, 6f);
                    Segurar(val, linha, 0f);
                    Depois(0.6f, () => LerTodos(new[] { val }, z =>
                    {
                        if (Numero(Campo(Pegar(z, val), CNumero)) is long n && n != Alvo(o)) { Nota($"não consegui {o.O.ToLower()} {quem}: a escolha não pegou"); Seguinte(); return; }
                        try { GameSubsystems.Get<GameInteropSubsystem>().SendEvent(Confirmar, folha, TypedValue.Create<NullReference>(NullReference.Instance)); }
                        catch (Exception x) { Nota($"não consegui {o.O.ToLower()} {quem}: {x.Message}"); Seguinte(); return; }
                        Depois(1.5f, () =>
                        {
                            string f = NovoEscopo(); Segurar(f + ".person", pessoa); string est2 = $"{f}.person.{(o.Emprestimo ? "LoanStatusDetails" : "TransferStatusDetails")}";
                            LerTodos(new[] { est2 }, k =>
                            {
                                string s = Situacao(Pegar(k, est2)); bool feito = o.Emprestimo ? s != agora && s != "?" : s.StartsWith("Listado") == o.Por;
                                Nota(feito ? o.O switch { "VENDER" => $"{quem} posto à venda", "EMPRESTAR" => $"{quem} posto na lista de empréstimos", _ => $"{quem} saiu da lista" } : $"{quem}: o jogo não registou ({s})");
                                Seguinte();
                            });
                        });
                    }));
                });
            }
        });
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SI.Core;
using UnityEngine;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.34.0: durante a partida lê o relógio, o resultado e os jogadores e avisa quem tirar e quem pôr. v1.35.0: faz sozinho as trocas claras.
/// O jogo dá a partida aberta no caminho "match". A condição da ficha do jogador fica parada no valor de antes do jogo; a do momento está no jogador da partida.
internal static class Substituicoes
{
    const uint CampoIdPessoa = 1685218662u, CampoLinha = 1886157170u, IdEquipa = 1414095992u;
    static readonly string[] DoJogo = { "MatchStatePeriod", "MatchTime", "MatchHomeScore", "MatchAwayScore", "MatchHumanFixtureTeam", "IsManaging", "MatchPlayers", "MatchHumanTeam", "MatchHomeTeamPlayers", "MatchAwayTeamPlayers" };
    static readonly string[] DoJogador = { "Person", "Condition", "MatchRating", "YellowCardedInMatch", "RedCardedInMatch", "MatchInjuryType", "CameOnMinute", "CameOffMinute", "IsSub", "ConditionString" };

    // Vistos no jogo em 25/01/2026 (EspiaoTatica), numa troca feita à mão ao intervalo.
    const uint EvAbrir = 1365342289u;      // abre também o painel no ecrã; quem confirma (1937405795), cancela (846559841) e fecha (1953719148) é o painel
    public static bool Sozinho = true; static bool aTrocar; static float trocarAte;
    static readonly HashSet<long> pedidos = new();      // já saíram ou vão sair na próxima paragem

    public static bool Ligado = true; public static int Limite = 70;      // condição prevista no fim do jogo abaixo da qual vale a pena trocar

    static float proximo, ate; static bool aLer;
    static readonly HashSet<string> avisados = new();
    static readonly Dictionary<long, int> inicial = new();
    static Dictionary<long, (string Nome, double[] Niveis)> tabela = new(); static System.DateTime tabelaDe;

    static float lesaoDesde;      // desde quando o painel está aberto por causa de uma lesão
    const float EsperaLesao = 8f;

    static void Esquecer() { avisados.Clear(); lesaoDesde = 0; inicial.Clear(); pedidos.Clear(); }

    /// Chamado a cada quadro. Fora da partida custa uma conta por 5 segundos.
    public static void Ver(Func<bool> emPartida, Action<string, string, float> avisar)
    {
        float t = Time.unscaledTime;
        if (!Ligado || t < proximo || aLer && t < ate || aTrocar && t < trocarAte) return;
        proximo = t + 5f; aLer = aTrocar = false;
        if (!emPartida()) { if (avisados.Count + inicial.Count > 0) Esquecer(); return; }
        aLer = true; ate = t + 20f;
        Ler(false, avisar, () => aLer = false);
    }

    /// Comando "partida": lê uma vez e escreve tudo o que viu em partida-lida.txt.
    public static void Mostrar(Action<string, string, float> avisar, Action<string> fim) => Ler(true, avisar, () => fim("partida lida"));

    /// Comando "partida trocar": esquece as janelas já vistas e tenta outra vez, com os mesmos travões. Para provar sem reiniciar o jogo.
    public static void Repetir(Action<string, string, float> avisar, Action<string> fim) { avisados.Clear(); Ler(false, avisar, () => fim("partida lida outra vez")); }

    static double? Valor(long id, int lugar) => tabela.TryGetValue(id, out var x) && lugar is >= 0 and < 11 ? x.Niveis[lugar] : null;

    static void LerTabela()
    {
        string f = Path.Combine(Plugin.Pasta, "substituicoes.txt"); if (!File.Exists(f)) { tabela.Clear(); return; }
        var de = File.GetLastWriteTimeUtc(f); if (de == tabelaDe) return;
        var nova = new Dictionary<long, (string, double[])>();
        foreach (var l in File.ReadAllLines(f)) if (SubstituicaoRegra.Ler(l, out long id, out string nome, out var n)) nova[id] = (nome, n);
        tabela = nova; tabelaDe = de;
    }

    static void Ler(bool mostrar, Action<string, string, float> avisar, Action fim)
    {
        LerTodos(DoJogo.Select(c => "match." + c).ToList(), v =>
        {
            TypedValue J(string c) => Pegar(v, "match." + c);
            string periodo = Texto(J("MatchStatePeriod")) ?? "?"; int minuto = SubstituicaoRegra.Minuto(Texto(J("MatchTime")));
            long? lado = Numero(J("MatchHumanFixtureTeam")); var linhas = Linhas(J("MatchPlayers"));
            if (lado is not (0 or 1) || linhas.Count == 0 || minuto < 0) { if (mostrar) Plugin.Log.LogInfo($"[Treino] partida: sem dados (lado {lado}, {linhas.Count} jogadores, minuto {minuto})"); fim(); return; }
            int nos = (int)(Numero(J(lado == 0 ? "MatchHomeScore" : "MatchAwayScore")) ?? 0), eles = (int)(Numero(J(lado == 0 ? "MatchAwayScore" : "MatchHomeScore")) ?? 0);
            var nossos = linhas.Select(l => Campo(l, CampoLinha)).Where(p => p != null && RefCampo(p, IdEquipa) == lado).ToList();
            var fichas = Linhas(J(lado == 0 ? "MatchHomeTeamPlayers" : "MatchAwayTeamPlayers"));
            string e = NovoEscopo(); var cam = new List<string>();
            for (int i = 0; i < nossos.Count; i++) { Segurar($"{e}.p{i}", nossos[i]); cam.AddRange(DoJogador.Select(c => $"{e}.p{i}.{c}")); }
            for (int i = 0; i < fichas.Count; i++) { Segurar($"{e}.f{i}", fichas[i]); cam.Add($"{e}.f{i}.Player"); cam.Add($"{e}.f{i}.PlayerTeamSelectionIndex"); }
            // a tática da partida só responde com a equipa no contexto
            bool comEquipa = J("MatchHumanTeam") != null;
            if (comEquipa) { Segurar(e + ".team", J("MatchHumanTeam")); LerTodos(new[] { "match" }, m => { if (Pegar(m, "match") is TypedValue x) { Segurar(e + ".match", x); cam.Add(e + ".match.Tactic"); cam.Add(e + ".match.Tactic.SubsRemaining"); cam.Add(e + ".match.Tactic.StoppagesRemaining"); } Jogadores(); }, 2f); }
            else Jogadores();

            void Jogadores() => LerTodos(cam, w =>
            {
                try
                {
                    LerTabela();
                    var lugar = new Dictionary<long, int>(); var pessoas = new Dictionary<long, TypedValue>();
                    for (int i = 0; i < fichas.Count; i++)
                        if (RefCampo(Pegar(w, $"{e}.f{i}.Player"), CampoIdPessoa) is long id && Numero(Pegar(w, $"{e}.f{i}.PlayerTeamSelectionIndex")) is long k) lugar[id] = (int)k;
                    var onze = new List<SubstituicaoRegra.Titular>(); var banco = new List<SubstituicaoRegra.Suplente>(); var entradas = new List<int>(); var s = new StringBuilder();
                    s.AppendLine($"{periodo}\t{minuto}\t{nos}-{eles}\tlado {lado}\t{nossos.Count} jogadores\ttabela {tabela.Count}");
                    for (int i = 0; i < nossos.Count; i++)
                    {
                        TypedValue C(string c) => Pegar(w, $"{e}.p{i}.{c}");
                        if (RefCampo(C("Person"), CampoIdPessoa) is not long id) continue;
                        pessoas[id] = C("Person");
                        int cond = (int)(Numero(C("Condition")) ?? -1), entrou = (int)(Numero(C("CameOnMinute")) ?? 0), saiu = (int)(Numero(C("CameOffMinute")) ?? 0);
                        bool supl = Verdade(C("IsSub")), verm = Verdade(C("RedCardedInMatch")), les = (Numero(C("MatchInjuryType")) ?? 0) > 0; double nota = Dados.Decimal(C("MatchRating")) ?? 0;
                        int k = lugar.TryGetValue(id, out int kk) ? kk : -1; string nome = tabela.TryGetValue(id, out var tt) ? tt.Nome : "ficha " + id;
                        s.AppendLine(string.Join("\t", id, nome, k, cond, Texto(C("ConditionString")), nota.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Verdade(C("YellowCardedInMatch")) ? "amarelo" : "", verm ? "vermelho" : "", les ? "lesão " + Texto(C("MatchInjuryType")) : "", supl ? "suplente" : "titular", entrou, saiu));
                        if (entrou > 0) { entradas.Add(entrou); if (pedidos.Contains(id) && avisados.Add("entrou " + id)) Plugin.Log.LogInfo($"[Treino] troca cumprida: {nome} entrou aos {entrou}'"); }
                        var papel = cond < 0 ? SubstituicaoRegra.Papel.Fora : SubstituicaoRegra.Onde(k, supl, entrou, saiu, verm);
                        if (papel == SubstituicaoRegra.Papel.Fora) continue;
                        if (papel == SubstituicaoRegra.Papel.Campo) { if (!inicial.ContainsKey(id)) inicial[id] = cond; onze.Add(new(k, id, nome, cond, nota, Verdade(C("YellowCardedInMatch")), les, entrou)); }
                        else if (!les) banco.Add(new(id, nome, cond));
                    }
                    var (feitas, paragens) = SubstituicaoRegra.Feitas(entradas);
                    long? restamJogo = Numero(Pegar(w, e + ".match.Tactic.SubsRemaining")), paramJogo = Numero(Pegar(w, e + ".match.Tactic.StoppagesRemaining"));
                    int restam = (int)(restamJogo ?? Math.Max(0, 5 - feitas)), param = (int)(paramJogo ?? Math.Max(0, 3 - paragens));
                    var janela = SubstituicaoRegra.Qual(periodo, minuto);
                    if (janela != SubstituicaoRegra.Janela.Intervalo && param <= 0) restam = 0;
                    var l = SubstituicaoRegra.Sugerir(janela, minuto, nos - eles, restam, onze.Where(x => !pedidos.Contains(x.Id)).ToList(), banco.Where(x => !pedidos.Contains(x.Id)).ToList(), Valor, x => inicial.TryGetValue(x, out int c) ? c : null, Limite);
                    s.AppendLine($"janela {janela}\trestam {restam} (jogo: {restamJogo?.ToString() ?? "?"})\tparagens {param} (jogo: {paramJogo?.ToString() ?? "?"})\t{onze.Count} em campo, {banco.Count} no banco\t{(l.Count == 0 ? "nenhuma troca" : SubstituicaoRegra.Texto(l))}");
                    if (banco.Count == 0 && onze.Count > 0 && avisados.Add("sem banco")) Plugin.Log.LogWarning("[Treino] partida: não vi ninguém no banco, assim não há trocas");
                    // uma vez por janela; uma lesão avisa logo, uma vez por jogador
                    string chave = l.Any(x => x.Sai.Lesao) ? "lesao" + l.First(x => x.Sai.Lesao).Sai.Id : janela.ToString();
                    bool novo = (janela != SubstituicaoRegra.Janela.Nenhuma || l.Count > 0) && onze.Count >= 7 && avisados.Add(chave);
                    if (novo || mostrar)
                    {
                        Falhas.Tentar("gravar partida-lida.txt", () => File.AppendAllText(Path.Combine(Plugin.Pasta, "partida-lida.txt"), $"===== {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{s}\n", new UTF8Encoding(false)));
                        Plugin.Log.LogInfo($"[Treino] partida {minuto}' {nos}-{eles}, {janela}, restam {restam}: {(l.Count == 0 ? "nenhuma troca" : SubstituicaoRegra.Texto(l))}");
                    }
                    if (!novo || l.Count == 0) { fim(); return; }
                    var tatica = Pegar(w, e + ".match.Tactic");
                    var (fazer, _) = SubstituicaoRegra.Separar(l, onze.Count, restamJogo, paramJogo, janela, nos - eles, Valor);
                    if (Sozinho && fazer.Count > 0 && tatica != null && fazer.All(x => pessoas.ContainsKey(x.Entra.Id)))
                    {
                        // numa lesão é o jogo que abre o painel: dou 8 segundos ao treinador e, se ele não mexer, troco só o lesionado
                        var feridos = fazer.Where(x => x.Sai.Lesao).ToList();
                        if (feridos.Count > 0 && Partida.AbertaSemMexer())
                        {
                            if (lesaoDesde <= 0) lesaoDesde = Time.unscaledTime;
                            if (Time.unscaledTime - lesaoDesde >= EsperaLesao) { lesaoDesde = 0; Trocar(tatica, feridos, l.Except(feridos).ToList(), onze, pessoas, minuto, avisar, true); fim(); return; }
                        }
                        else lesaoDesde = 0;
                        // com a tática aberta avisa uma vez e volta a tentar na leitura seguinte, em vez de perder a janela
                        if (Partida.TaticaAberta()) { avisados.Remove(chave); if (!avisados.Add("ocupada " + chave)) { fim(); return; } }
                        else { Trocar(tatica, fazer, l.Except(fazer).ToList(), onze, pessoas, minuto, avisar); fim(); return; }
                    }
                    avisar($"TREINO VAZ, {minuto}': {(l.Count == 1 ? "sugiro 1 troca" : $"sugiro {l.Count} trocas")} (restam {restam})", string.Join("\n", l.Select(x => SubstituicaoRegra.Texto(new[] { x }))), 25f);
                }
                catch (Exception ex) { Plugin.Log.LogWarning("[Treino] partida: " + ex.Message); }
                fim();
            }, 3f);
        }, 3f);
    }

    /// Faz o mesmo que o treinador no ecrã: abre a tática da partida, escolhe quem entra, relê os 11 lugares e só confirma se estiverem certos. Senão cancela tudo.
    static void Trocar(TypedValue tatica, List<SubstituicaoRegra.Troca> l, List<SubstituicaoRegra.Troca> soAvisar, List<SubstituicaoRegra.Titular> onze, Dictionary<long, TypedValue> pessoas, int minuto, Action<string, string, float> avisar, bool jaAberta = false)
    {
        aTrocar = true; trocarAte = Time.unscaledTime + 30f; bool aberta = false;
        string Linhas_(IEnumerable<SubstituicaoRegra.Troca> x) => string.Join("\n", x.Select(t => SubstituicaoRegra.Texto(new[] { t })));
        void Passo(Action a) { try { a(); } catch (Exception ex) { Desistir(ex.Message); } }
        void Desistir(string porque)
        {
            Plugin.Log.LogWarning($"[Treino] troca {minuto}': cancelei, {porque}");
            if (aberta) { aberta = false; try { Partida.FecharTatica(false); } catch (Exception ex) { Plugin.Log.LogError("[Treino] troca, cancelar: " + ex); } }
            aTrocar = false; avisar($"TREINO VAZ, {minuto}': não consegui trocar, faz tu", Linhas_(l.Concat(soAvisar)), 25f);
        }
        static Dictionary<int, long> Onze(List<(int Indice, long Id, long Posicao, TypedValue Pessoa)> s) => s.Where(x => x.Indice < 11).ToDictionary(x => x.Indice, x => x.Id);
        var antes = onze.GroupBy(x => x.Lugar).ToDictionary(x => x.Key, x => x.First().Id);
        var quer = SubstituicaoRegra.Esperado(antes, l); var jaTrocados = onze.Where(x => x.Entrou > 0).Select(x => x.Lugar).ToHashSet();
        Passo(() =>
        {
            if (!jaAberta) Escalacao.Enviar(tatica, EvAbrir, null); aberta = true;
            Depois(0.4f, () => Passo(() => Tatica.SelecaoDe(tatica, 11, (_, s) => Passo(() =>
            {
                var lido = Onze(s);
                // quem está em campo vem da partida; a tática tem de dizer o mesmo, menos nos lugares onde já houve troca
                if (quer == null || !SubstituicaoRegra.Serve(antes, lido, jaTrocados)) { Desistir($"a tática não bate com a partida: li {lido.Count} lugares, {jaTrocados.Count} já trocados"); return; }
                // o jogo só diz o lugar de quem está em campo (-1 a todo o banco): o lugar de cada suplente vem da própria tática
                Tatica.Banco(tatica, lido, 23, todos => Passo(() =>
                {
                    if (todos == null || l.Any(t => !todos.Any(x => x.Key > 10 && x.Value == t.Entra.Id))) { Desistir("não encontrei no banco da tática quem ia entrar"); return; }
                    Pedir(0, l.ToDictionary(t => t.Entra.Id, t => todos.First(x => x.Key > 10 && x.Value == t.Entra.Id).Key));
                }));
            }))));
        });
        void Pedir(int i, Dictionary<long, int> lugar) => Passo(() =>
        {
            if (i == l.Count) { Depois(0.3f, () => Conferir(0)); return; }
            var t = l[i]; Escalacao.Por(tatica, t.Sai.Lugar, pessoas[t.Entra.Id], t.Entra.Id, lugar[t.Entra.Id]);
            Depois(0.2f, () => Pedir(i + 1, lugar));
        });
        void Conferir(int vez) => Passo(() => Tatica.SelecaoDe(tatica, 11, (_, s) => Passo(() =>
        {
            var agora = Onze(s);
            if (SubstituicaoRegra.Serve(quer, agora, jaTrocados.Concat(l.Select(x => x.Sai.Lugar)).ToHashSet())) { Confirmar($"{agora.Count} lugares lidos", vez); return; }
            if (vez < 10 && Time.unscaledTime < trocarAte - 20f) { Depois(0.4f, () => Conferir(vez + 1)); return; }
            Desistir("os lugares não ficaram como pedi: " + string.Join(", ", agora.Select(x => $"{x.Key}={x.Value}")));
        })));
        void Confirmar(string como, int vez)
        {
            Partida.FecharTatica(true); aberta = false;      // a partir daqui nunca se cancela
            foreach (var t in l) { pedidos.Add(t.Sai.Id); pedidos.Add(t.Entra.Id); }
            Depois(1.5f, () => Passo(() =>
            {
                bool presa = Partida.EcraDaTatica(); aTrocar = false;
                Plugin.Log.LogInfo($"[Treino] troca {minuto}': confirmada ({como}, leitura {vez + 1}, painel {(presa ? "ainda aberto" : "fechado")}), {SubstituicaoRegra.Texto(l)}");
                avisar($"TREINO VAZ, {minuto}': " + (presa ? "troca feita, carrega em Confirmar Alterações" : l.Count == 1 ? "fiz 1 troca" : $"fiz {l.Count} trocas") + (soAvisar.Count > 0 ? ", a última linha é contigo" : ""), Linhas_(l.Concat(soAvisar)), 20f);
            }));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// Auditor: em cada ciclo regista TODOS os números de cada jogador, aponta qualquer dado em falta ou estranho
/// e, depois de aplicar, relê o jogo para confirmar que cada mudança pegou. Nada passa em branco.
internal static class Auditor
{
    public static readonly List<string> Fichas = new(), Alertas = new();
    static readonly HashSet<long> ids = new();
    public static readonly List<(string Nome, string Mudanca)> Esperado = new();
    public static readonly List<string> QuerMudarDeNovo = new();
    public static readonly List<string> NaoPegou = new();

    /// v1.25.1: a mudança esperada passa a ser a que o fisio aceitou; a releitura seguinte confirma-a como qualquer outra.
    public static bool Esperava(string nome, string intensidade) => Esperado.Contains((nome, "intensidade " + intensidade));
    public static void Substituir(string nome, string antes, string depois)
    {
        int i = Esperado.IndexOf((nome, "intensidade " + antes)); if (i >= 0) Esperado[i] = (nome, "intensidade " + depois);
    }

    public static void Comecar() { Fichas.Clear(); Alertas.Clear(); ids.Clear(); }

    static string N(double? v, string f = "0.00") => v.HasValue ? v.Value.ToString(f) : "—";

    public static void Equipa(Equipe eq, int jogadores, int lugares, string info)
    {
        Fichas.Add($"### {eq.Nome}: {jogadores} jogadores, {lugares} lugares táticos ({info})");
        if (jogadores == 0) Alertas.Add($"[GRAVE] {eq.Nome}: nenhum jogador lido");
        if (lugares != 11) Alertas.Add($"[ATENÇÃO] {eq.Nome}: tática com {lugares} lugares lidos (esperado 11)");
    }

    public static void Jogador(Equipe eq, Jogador j, Plano p, TipoConversa tc, string motivoConversa)
    {
        string q = $"{j.Nome} ({eq.Nome})";
        void A(string nivel, string t) => Alertas.Add($"[{nivel}] {q}: {t}");
        if (j.PessoaId == 0) A("GRAVE", "sem id — memória e aprendizagem não funcionam para ele");
        else if (!ids.Add(j.PessoaId)) A("GRAVE", "id repetido no mesmo ciclo");
        if (j.Idade <= 0) A("ATENÇÃO", "sem idade");
        if (!j.Nota.HasValue || j.Nota <= 0) A("ATENÇÃO", "sem nota de treino");
        else if (j.Nota > 10) A("GRAVE", $"nota de treino impossível ({j.Nota})");
        int cond = Regras.Condicao(j);
        if (cond < 0) A("ATENÇÃO", "sem condição física");
        else if (cond < 60) A("ATENÇÃO", $"condição muito baixa ({cond}%)");
        if (j.Atributos.Count < 20) A("GRAVE", $"só {j.Atributos.Count} atributos lidos");
        foreach (var a in j.Atributos.Where(a => a.Valor < 1 || a.Valor > 20)) A("GRAVE", $"atributo fora de 1–20: {a.Nome}={a.Valor}");
        int chave = j.Atributos.Count(a => a.Categoria == "chave"), pref = j.Atributos.Count(a => a.Categoria == "preferivel");
        if (j.Atributos.Count > 0 && chave + pref == 0) A("ATENÇÃO", "nenhum atributo chave/preferível — foco escolhido sem referência da função");
        if (j.PodeFoco && j.Focos.Count == 0) A("ATENÇÃO", "pode ter foco mas a lista de focos veio vazia");
        if (string.IsNullOrWhiteSpace(j.FocoAtual)) A("INFO", "sem foco atual");
        if (j.PodeIntensidade && j.Intensidades.Count < 4) A("ATENÇÃO", $"lista de intensidades incompleta ({j.Intensidades.Count})");
        if (!j.RelatorioLido) A("INFO", "relatório de evolução não lido");
        if (string.IsNullOrWhiteSpace(j.Personalidade) || j.Determinacao <= 0) A("ATENÇÃO", "personalidade/determinação não lidas — a mentoria não o pode avaliar");
        if (j.Desceram.Count >= 15) A("INFO", $"relatório diz que caíram {j.Desceram.Count} atributos — exagero conhecido do jogo, ignorado nas decisões");
        if (p.Intensidade.HasValue && (j.IntensidadeAtual ?? "").StartsWith("Sem trabalho") && !p.MotivoIntensidade.StartsWith("reposição"))
            A("GRAVE", "regra tentou tirar do repouso médico");
        if (Travado(j, "intensidade")) A("INFO", "o jogo recusou 2 vezes mudar a intensidade dele — deixei de tentar nesta sessão");
        if (p.MotivoFoco.Contains("troca")) A("INFO", "foco trocado por não render: " + p.MotivoFoco);

        int soma = j.Atributos.Sum(a => a.Valor);
        string attrs = j.Atributos.Count == 0 ? "—" : $"{j.Atributos.Count} atrib, soma {soma}, min {j.Atributos.Min(a => a.Valor)}, máx {j.Atributos.Max(a => a.Valor)}, chave {chave}, pref {pref}";
        string fraco = string.Join(" ", j.Atributos.Where(a => a.Categoria != "").OrderBy(a => a.Valor).Take(3).Select(a => $"{a.Nome}={a.Valor}{(a.Categoria == "chave" ? "*" : "")}"));
        Fichas.Add($"{j.Nome} | id {j.PessoaId} | {j.Idade} anos | {j.Posicao} | nota {N(j.Nota)} | cond {cond}% | risco {j.Risco} | fisio {j.RecomendacaoIntensidade?.ToString() ?? "—"}"
            + $" | intens {Vz(j.IntensidadeAtual)}{(p.Intensidade.HasValue ? " → " + p.Intensidade.Value.Nome + " (" + p.MotivoIntensidade + ")" : "")}"
            + $" | foco {Vz(j.FocoAtual)}{(p.Foco != null ? " → " + p.Foco.Nome : "")}"
            + $" | treino {Vz(j.FuncaoTreino)}{(p.FuncaoComBola != null ? " → " + p.FuncaoComBola + " (" + p.MotivoFuncao + ")" : "")}"
            + $" | familiaridade {string.Join(" ", j.Familiaridade.Where(kv => kv.Value >= 10).OrderByDescending(kv => kv.Value).Select(kv => kv.Key + "=" + kv.Value))}"
            + $" | {attrs} | mais fracos {Vz(fraco)} | subiu {j.Subiram.Count} caiu {j.Desceram.Count}"
            + $" | personalidade {Vz(j.Personalidade)}, det {j.Determinacao}, lid {j.Lideranca}, hierarquia {Vz(j.Hierarquia)}"
            + (p.Segurei != null ? $" | segurei {p.Segurei}" : "")
            + $" | ofertas elogio {j.ConversasElogio.Count} crítica {j.ConversasCritica.Count} | conversa {(tc == TipoConversa.Nenhuma ? "nenhuma" : Conversa.Nome(tc))} ({motivoConversa})");
        if (p.Foco != null) Esperado.Add((j.Nome, "foco " + p.Foco.Nome));
        if (p.Intensidade.HasValue) Esperado.Add((j.Nome, "intensidade " + p.Intensidade.Value.Nome));
        if (p.FuncaoComBola != null) Esperado.Add((j.Nome, "com bola " + p.FuncaoComBola));
    }

    static string Vz(string s) => string.IsNullOrWhiteSpace(s) ? "(vazio)" : s;

    public static void Conversas(IEnumerable<string> linhasResultado)
    {
        foreach (var l in linhasResultado.Where(l => l.Contains("NÃO FEITO")))
            Alertas.Add("[ATENÇÃO] conversa não feita: " + l.Trim());
    }

    /// Resultado da releitura depois de aplicar: o que ainda aparece como mudança pendente não pegou.
    static readonly Dictionary<string, int> falhas = new();
    /// Uma mudança que o jogo recusou 2 vezes seguidas deixa de ser tentada nesta sessão (o jogo bloqueia-a).
    public static void Esquecer() => falhas.Clear();
    public static bool Travado(Jogador j, string tipo) => falhas.TryGetValue(j.Nome + "|" + tipo, out var n) && n >= 2;

    /// v1.9.0: quantas mudanças ainda não aparecem no jogo (sem contar como falha) — para reler uma vez antes de dar o veredito.
    public static int Faltam(List<string> pendentes) => Esperado.Count(x =>
    {
        string tipo = x.Mudanca.StartsWith("com bola") ? "com bola" : x.Mudanca.StartsWith("sem bola") ? "sem bola" : x.Mudanca.Split(' ')[0];
        var partes = pendentes.Where(y => y.StartsWith(x.Nome + " ")).SelectMany(y => y.Substring(x.Nome.Length + 1).Split("; ")).Where(y => y.StartsWith(tipo + " ")).ToList();
        return partes.Count > 0 && !partes.Any(y => y.StartsWith(x.Mudanca + " →"));
    });

    public static void Verificacao(List<string> pendentes)
    {
        NaoPegou.Clear(); QuerMudarDeNovo.Clear();
        foreach (var (nome, m) in Esperado)
        {
            string tipo = m.StartsWith("com bola") ? "com bola" : m.StartsWith("sem bola") ? "sem bola" : m.Split(' ')[0];
            string k = nome + "|" + tipo;
            // v1.7.0: compara o VALOR. A releitura volta a decidir; se ela quer mudar outra vez a partir do valor que eu
            // gravei ("intensidade Meia → ..."), a mudança PEGOU — só não ficou estável (antes isto contava como falha).
            var partes = pendentes.Where(x => x.StartsWith(nome + " ")).SelectMany(x => x.Substring(nome.Length + 1).Split("; "))
                                  .Where(x => x.StartsWith(tipo + " ")).ToList();
            bool naoPegou = partes.Count > 0 && !partes.Any(x => x.StartsWith(m + " →"));
            if (partes.Count > 0 && !naoPegou) QuerMudarDeNovo.Add($"{nome}: {partes[0]}");
            if (naoPegou) { falhas[k] = (falhas.TryGetValue(k, out var n) ? n : 0) + 1; NaoPegou.Add($"{nome}: {m}"); }
            else falhas.Remove(k);
        }
        foreach (var q in QuerMudarDeNovo) Alertas.Add($"[ATENÇÃO] pegou, mas a regra já quer mudar outra vez (vai-e-vem): {q}");
    }

    /// v1.33.0: visto em 13/01/2026: 31 de 31 falhas eram do Sub-20 porque quem mandava nos treinos individuais dele era o treinador dessa equipa.
    public const string Porque = "Muitas mudanças não pegaram: o mais provável é o treino individual dessa equipa estar entregue ao treinador dela. Em Treino, Responsabilidades, assume os treinos individuais e corre outra vez.";

    public static void Escrever(string titulo, bool comVerificacao)
    {
        Alertas.AddRange(Falhas.ParaAuditoria());
        var l = new List<string> { $"===== AUDITORIA {titulo} — {DateTime.Now:yyyy-MM-dd HH:mm}" };
        int graves = Alertas.Count(a => a.StartsWith("[GRAVE]")), atencao = Alertas.Count(a => a.StartsWith("[ATENÇÃO]"));
        l.Add($"Resumo: {Fichas.Count(f => !f.StartsWith("###"))} jogadores auditados; {graves} graves, {atencao} de atenção, {Alertas.Count - graves - atencao} informativos.");
        if (comVerificacao)
            l.Add(NaoPegou.Count == 0 ? $"Verificação: as {Esperado.Count} mudanças aplicadas foram confirmadas na releitura do jogo."
                                     : $"Verificação: {NaoPegou.Count} de {Esperado.Count} mudanças NÃO PEGARAM: " + string.Join("; ", NaoPegou));
        if (comVerificacao && NaoPegou.Count >= 5) l.Insert(3, Porque);
        l.Add("-- Alertas"); l.AddRange(Alertas.OrderBy(a => a.StartsWith("[GRAVE]") ? 0 : a.StartsWith("[ATENÇÃO]") ? 1 : 2));
        l.Add("-- Fichas (todos os números lidos)"); l.AddRange(Fichas);
        l.Add("");
        try
        {
            File.WriteAllLines(Path.Combine(Plugin.Pasta, "auditoria.txt"), l, new UTF8Encoding(false));
            File.AppendAllLines(Path.Combine(Plugin.Pasta, "auditoria-historico.txt"), l.Take(4 + Alertas.Count + 1), new UTF8Encoding(false));
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] auditoria: " + e.Message); }
        Plugin.Log.LogInfo("[Treino] " + l[1] + (comVerificacao ? " " + l[2] : ""));
    }
}

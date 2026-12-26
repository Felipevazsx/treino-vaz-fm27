using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.6.0 — função e posição de treino escolhidas para o jogador EVOLUIR o mais rápido possível.
///
/// O que vem do jogo (lido, não inventado):
///  • catálogo de funções: para cada código de função (bitmask da lista "Posição/Função de treino"), os atributos que o
///    jogo marca como Chave e Preferível — lidos segurando um TargetRole com esse código (ver Funcoes.ComFuncao);
///  • familiaridade do jogador em cada posição (PositionAptitudeList, 1–20).
/// Regras:
///  1. Função: entre as funções das posições que ele já domina (familiaridade ≥ 15) — e da posição nova, se for aprendiz —
///     escolhe a de maior "espaço para crescer" = média ponderada de (20 − valor) nos atributos Chave (peso 2) e Preferível (1).
///     Só troca se for > 15% melhor que a função atual e se não trocou nos últimos 28 dias.
///  2. Posição nova: posições da tática ativa com menos de 2 jogadores ≥ 15 ganham 1 aprendiz (máx. 3 no plantel):
///     idade ≤ 29, familiaridade 5–14, melhor encaixe = média dos atributos-chave da função da tática nessa posição.
///     O aprendiz fica até chegar a 15 (ou 84 dias sem subir).
internal static class Evolucao
{
    public sealed class Papel { public long Codigo; public string Nome; public HashSet<string> Chave = new(), Pref = new(); }

    public static readonly Dictionary<long, Papel> Papeis = new();
    public static bool Carregado => Papeis.Count > 0;
    static string ArqCatalogo => Path.Combine(Plugin.Pasta, "funcoes-catalogo.txt");
    static string ArqMemoria => Carreira.Arq("funcoes-memoria.txt");
    static string ArqAprendizes => Carreira.Arq("novas-posicoes.txt");

    const uint ListaDeFuncoes = 876950356u, IdDaFuncao = 1886680684u, LinhaDaOpcao = 1383036740u, NomeLinha = 1903577654u, PosicaoDaLinha = 1349481321u;
    const uint AtualComBola = 1484020313u, CodigoAlvo = 909647904u;
    public const double MargemEncaixe = 1.5;
    public const int Dominada = 15, DiasEntreTrocas = 28, MaxAprendizes = 3, IdadeMaxAprendiz = 29;

    // ---------------- catálogo (disco) ----------------
    public static void CarregarDoDisco()
    {
        Papeis.Clear();
        try
        {
            if (!File.Exists(ArqCatalogo)) return;
            foreach (var l in File.ReadAllLines(ArqCatalogo))
            {
                var c = l.Split(';');
                if (c.Length < 4 || !long.TryParse(c[0], out long cod)) continue;
                var p = new Papel { Codigo = cod, Nome = c[1] };
                foreach (var a in c[2].Split('|', StringSplitOptions.RemoveEmptyEntries)) p.Chave.Add(a);
                foreach (var a in c[3].Split('|', StringSplitOptions.RemoveEmptyEntries)) p.Pref.Add(a);
                if (p.Chave.Count > 0) Papeis[cod] = p;
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] catálogo de funções: " + e.Message); }
    }

    /// Itens (posição, função) da lista de treino do jogador.
    public static IEnumerable<(long Posicao, long Codigo, string Nome, TypedValue Item)> Itens(Jogador j)
    {
        foreach (var row in Linhas(j.ListaPosicoes))
            foreach (var it in Linhas(Campo(row, ListaDeFuncoes)))
            {
                var v = Campo(it, IdDaFuncao);
                long? pos = Numero(Campo(v, PosicaoDaLinha)), cod = Numero(Campo(v, IdDaFuncao));
                if (pos.HasValue && cod.HasValue) yield return (pos.Value, cod.Value, Texto(Campo(v, NomeLinha)) ?? "?", it);
            }
    }

    /// Lê no jogo as categorias de todas as funções ainda não catalogadas (usa o contexto de 1 jogador de campo e 1 GR).
    public static void Construir(List<Jogador> jogs, Action<string> fim)
    {
        var amostras = new List<Jogador>();
        var campo = jogs.FirstOrDefault(j => Catalogo.GrupoDe(j.MelhorPosicao, j.Posicao) != Grupo.Gr && j.AlvoFuncao != null);
        var gr = jogs.FirstOrDefault(j => Catalogo.GrupoDe(j.MelhorPosicao, j.Posicao) == Grupo.Gr && j.AlvoFuncao != null);
        if (campo != null) amostras.Add(campo);
        if (gr != null) amostras.Add(gr);
        var fila = new List<(Jogador J, long Cod, string Nome)>();
        foreach (var a in amostras)
            foreach (var it in Itens(a))
                if (!Papeis.ContainsKey(it.Codigo) && !fila.Any(f => f.Cod == it.Codigo)) fila.Add((a, it.Codigo, it.Nome));
        if (fila.Count == 0) { fim($"catálogo de funções: {Papeis.Count} funções (nada novo)"); return; }
        Proximo(0);
        void Proximo(int k)
        {
            if (k >= fila.Count)
            {
                var sb = new StringBuilder();
                foreach (var p in Papeis.Values.OrderBy(x => x.Codigo))
                    sb.AppendLine($"{p.Codigo};{p.Nome};{string.Join("|", p.Chave)};{string.Join("|", p.Pref)}");
                File.WriteAllText(ArqCatalogo, sb.ToString(), new UTF8Encoding(false));
                fim($"catálogo de funções: {Papeis.Count} funções gravadas em funcoes-catalogo.txt");
                return;
            }
            var (j, cod, nome) = fila[k];
            string e = NovoEscopo();
            Funcoes.Contexto(e, j);
            Segurar(e + ".rolemask", Funcoes.ComFuncao(j.AlvoFuncao, cod, nome));
            Funcoes.CategoriasBrutas(e, (ch, pr) =>
            {
                if (ch.Count > 0) Papeis[cod] = new Papel { Codigo = cod, Nome = nome, Chave = new HashSet<string>(ch), Pref = new HashSet<string>(pr) };
                else Plugin.Log.LogWarning($"[Treino] função {nome} ({cod}): sem atributos-chave na leitura");
                Depois(0.05f, () => Proximo(k + 1));
            });
        }
    }

    // ---------------- memória de trocas e aprendizes ----------------
    static Dictionary<long, int> trocas;
    static Dictionary<long, (long Pos, int Desde, int FamInicial)> aprendizes;

    public static void Esquecer() { trocas = null; aprendizes = null; }

    static void LerMemoria()
    {
        if (trocas != null) return;
        trocas = new(); aprendizes = new();
        try
        {
            if (File.Exists(ArqMemoria))
                foreach (var l in File.ReadAllLines(ArqMemoria)) { var c = l.Split(';'); if (c.Length >= 2 && long.TryParse(c[0], out var id) && int.TryParse(c[1], out var d)) trocas[id] = d; }
            if (File.Exists(ArqAprendizes))
                foreach (var l in File.ReadAllLines(ArqAprendizes))
                {
                    var c = l.Split(';');
                    if (c.Length >= 4 && long.TryParse(c[0], out var id) && long.TryParse(c[1], out var pos) && int.TryParse(c[2], out var d) && int.TryParse(c[3], out var f))
                        aprendizes[id] = (pos, d, f);
                }
        }
        catch { }
    }

    public static void Trocou(Jogador j)
    {
        LerMemoria();
        trocas[j.PessoaId] = Memoria.Hoje;
        try { File.WriteAllLines(ArqMemoria, trocas.Select(kv => $"{kv.Key};{kv.Value}")); } catch { }
    }

    static void GravarAprendizes()
    {
        try { File.WriteAllLines(ArqAprendizes, aprendizes.Select(kv => $"{kv.Key};{kv.Value.Pos};{kv.Value.Desde};{kv.Value.FamInicial}")); } catch { }
    }

    // ---------------- avaliação ----------------
    public static int Fam(Jogador j, long pos) => j.Familiaridade.TryGetValue(Tatica.SoLugar(pos), out var f) ? f : 0;

    static Atributo Atr(Jogador j, string nome) => j.Atributos.FirstOrDefault(a => Regras.Igual(a.Nome, nome));

    /// Espaço para crescer nesta função: média ponderada de (20 − valor) nos Chave (2) e Preferível (1).
    public static double Espaco(Jogador j, Papel p)
    {
        double soma = 0, pesos = 0;
        foreach (var n in p.Chave) { var a = Atr(j, n); if (a != null) { soma += 2 * Math.Max(0, 20 - a.Valor); pesos += 2; } }
        foreach (var n in p.Pref.Where(x => !p.Chave.Contains(x))) { var a = Atr(j, n); if (a != null) { soma += Math.Max(0, 20 - a.Valor); pesos += 1; } }
        return pesos == 0 ? 0 : soma / pesos;
    }

    /// Encaixe numa função = média dos atributos-chave (quanto já serve para ela).
    public static double Encaixe(Jogador j, Papel p)
    {
        var v = p.Chave.Select(n => Atr(j, n)).Where(a => a != null).Select(a => (double)a.Valor).ToList();
        return v.Count == 0 ? 0 : v.Average();
    }

    /// Posições novas: chamado uma vez por equipa, antes de decidir jogador a jogador.
    public static List<string> PlanearAprendizes(List<Jogador> jogs, List<Lugar> lugares)
    {
        LerMemoria();
        var rel = new List<string>();
        if (!Carregado || lugares == null || lugares.Count == 0) return rel;
        var ids = new HashSet<long>(jogs.Select(x => x.PessoaId));
        // libera quem já aprendeu, saiu do plantel ou não sobe há 84 dias
        foreach (var kv in aprendizes.ToList())
        {
            var j = jogs.FirstOrDefault(x => x.PessoaId == kv.Key);
            if (j == null) continue;   // está noutra equipa (ex.: Sub-20) — decide quando ler essa
            int f = Fam(j, kv.Value.Pos);
            if (f >= Dominada) { rel.Add($"  {j.Nome} aprendeu a posição {NomePos(kv.Value.Pos)} (familiaridade {f}) → volta ao treino normal"); aprendizes.Remove(kv.Key); }
            else if (Memoria.Hoje - kv.Value.Desde >= 84 && f <= kv.Value.FamInicial) { rel.Add($"  {j.Nome} não subiu em {NomePos(kv.Value.Pos)} em 84 dias ({f}) → desisto"); aprendizes.Remove(kv.Key); }
        }
        var posicoes = lugares.Select(l => Tatica.SoLugar(l.Posicao)).Where(p => p > 1).Distinct().ToList();
        foreach (var pos in posicoes)
        {
            if (aprendizes.Count >= MaxAprendizes) break;
            int prof = jogs.Count(x => Fam(x, pos) >= Dominada);
            int precisa = lugares.Count(l => Tatica.SoLugar(l.Posicao) == pos) + 1;   // titulares + 1 reserva
            if (prof >= precisa || aprendizes.Values.Any(a => a.Pos == pos)) continue;
            var funcTatica = lugares.First(l => Tatica.SoLugar(l.Posicao) == pos).FuncaoComBola;
            var cand = jogs.Where(x => !aprendizes.ContainsKey(x.PessoaId) && x.PodeFuncao && x.Idade > 0 && x.Idade <= IdadeMaxAprendiz
                                       && Catalogo.GrupoDe(x.MelhorPosicao, x.Posicao) != Grupo.Gr)
                           .Select(x => (J: x, F: Fam(x, pos), P: MelhorPapelNa(x, pos, funcTatica)))
                           .Where(c => c.F >= 5 && c.F < Dominada && c.P != null)
                           .Select(c => (c.J, c.F, c.P, E: Encaixe(c.J, c.P) + c.F * 0.25))
                           .OrderByDescending(c => c.E).FirstOrDefault();
            if (cand.J == null) { rel.Add($"  posição {NomePos(pos)}: só {prof} jogador(es) ≥ {Dominada} para {precisa - 1} lugar(es), mas ninguém com 5–14 e ≤ {IdadeMaxAprendiz} anos para aprender"); continue; }
            aprendizes[cand.J.PessoaId] = (pos, Memoria.Hoje, cand.F);
            rel.Add($"  NOVA POSIÇÃO: {cand.J.Nome} ({cand.J.Idade}) aprende {NomePos(pos)} (familiaridade {cand.F}, encaixe {Encaixe(cand.J, cand.P):0.0} em {cand.P.Nome}) — a tática usa {precisa - 1} lugar(es) aí e só {prof} jogador(es) dominam");
        }
        GravarAprendizes();
        return rel;
    }

    static Papel MelhorPapelNa(Jogador j, long pos, string preferida)
    {
        var lista = Itens(j).Where(i => i.Posicao == pos && Papeis.ContainsKey(i.Codigo)).Select(i => Papeis[i.Codigo]).ToList();
        return lista.FirstOrDefault(p => Regras.Igual(p.Nome, preferida)) ?? lista.OrderByDescending(p => Encaixe(j, p)).FirstOrDefault();
    }

    static string NomePos(long pos) => pos switch
    {
        1 => "GR", 4 => "D (D)", 8 => "D (E)", 16 => "D (C)", 32 => "DA (D)", 64 => "DA (E)", 128 => "MD", 256 => "M (D)", 512 => "M (E)", 1024 => "M (C)",
        2048 => "MO (D)", 4096 => "MO (E)", 8192 => "MO (C)", 16384 => "PL (C)", _ => pos.ToString(),
    };

    /// Decide a função (e posição) de treino de um jogador. Preenche p.LinhaComBola / FuncaoComBola / MotivoFuncao.
    public static void Decidir(Jogador j, Plano p, List<Lugar> lugares)
    {
        LerMemoria();
        if (!Carregado || !j.PodeFuncao || j.Atributos.Count < 20) return;
        var atual = Campo(j.EstadoPosicao, AtualComBola);
        long posAtual = Numero(Campo(atual, PosicaoDaLinha)) ?? 0;
        string nomeAtual = Texto(Campo(atual, NomeLinha)) ?? "";
        long codAtual = Numero(Campo(j.AlvoFuncao, CodigoAlvo)) ?? -1;
        bool aprendiz = aprendizes.TryGetValue(j.PessoaId, out var ap);

        // Posição-alvo (uma só): aprendiz → a posição nova; senão a posição da tática que ele domina (≥ 15) com maior
        // familiaridade; se não domina nenhuma da tática, a posição em que é mais familiar. A função varia SÓ dentro dela:
        // treinar uma função de outra posição faz subir atributos de um papel que ele não vai jogar.
        var daTatica = new HashSet<long>((lugares ?? new List<Lugar>()).Select(l => Tatica.SoLugar(l.Posicao)));
        var posicoes = Itens(j).Select(i => i.Posicao).Distinct().ToList();
        long alvoPos = aprendiz ? ap.Pos
            : posicoes.Where(x => daTatica.Contains(x) && Fam(j, x) >= Dominada).OrderByDescending(x => Fam(j, x)).ThenByDescending(x => x == posAtual).FirstOrDefault();
        if (alvoPos == 0) alvoPos = posicoes.OrderByDescending(x => Fam(j, x)).ThenByDescending(x => x == posAtual).FirstOrDefault();
        if (alvoPos == 0 || (!aprendiz && Fam(j, alvoPos) < Dominada)) return;
        bool mudaPosicaoNormal = !aprendiz && alvoPos != posAtual;
        var cands = Itens(j).Where(i => Papeis.ContainsKey(i.Codigo) && i.Posicao == alvoPos).ToList();
        if (cands.Count == 0) return;
        // só funções que combinam com o perfil: encaixe (média dos atributos-chave) até 1,5 abaixo da melhor função dele aqui
        double melhorEncaixe = cands.Max(c => Encaixe(j, Papeis[c.Codigo]));
        cands = cands.Where(c => Encaixe(j, Papeis[c.Codigo]) >= melhorEncaixe - MargemEncaixe).ToList();
        var melhor = cands.Select(c => (c, n: Espaco(j, Papeis[c.Codigo]))).OrderByDescending(x => x.n).First();
        bool jaEsta = melhor.c.Posicao == posAtual && Regras.Igual(melhor.c.Nome, nomeAtual);
        if (jaEsta) return;
        double nAtual = Papeis.TryGetValue(codAtual, out var pa) ? Espaco(j, pa) : 0;
        bool posicaoGenerica = nomeAtual.EndsWith("Posição", StringComparison.OrdinalIgnoreCase);
        bool mudaPosicao = (aprendiz && posAtual != ap.Pos) || mudaPosicaoNormal;
        if (!mudaPosicao && !posicaoGenerica && melhor.n <= nAtual * 1.15) return;
        // (no próprio dia da troca não bloqueia: a verificação precisa de ver se a mudança pegou)
        if (!mudaPosicao && trocas.TryGetValue(j.PessoaId, out int dia) && dia != Memoria.Hoje && Memoria.Hoje - dia < DiasEntreTrocas) return;

        p.LinhaComBola = melhor.c.Item;
        p.FuncaoComBola = $"{NomePos(melhor.c.Posicao)} {melhor.c.Nome}";
        var papel = Papeis[melhor.c.Codigo];
        var fracos = papel.Chave.Select(n => Atr(j, n)).Where(a => a != null).OrderBy(a => a.Valor).Take(3).Select(a => $"{a.Nome} {a.Valor}");
        p.MotivoFuncao = (aprendiz ? $"APRENDER posição nova {NomePos(ap.Pos)} (familiaridade {Fam(j, ap.Pos)}); "
                          : mudaPosicaoNormal ? $"posição da tática que domina: {NomePos(alvoPos)} ({Fam(j, alvoPos)}); " : "")
                         + $"espaço p/ crescer {melhor.n:0.0} vs atual {nAtual:0.0}; encaixe {Encaixe(j, papel):0.0} (melhor {melhorEncaixe:0.0}); chave mais fracos: {string.Join(", ", fracos)}";
        p.PapelNovo = papel;
    }
}

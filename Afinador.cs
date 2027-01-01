using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// Ciclo de aprendizagem. No fim de cada ciclo aplicado:
///  1. compara cada jogador com a fotografia do ciclo anterior (evolucao.csv): soma dos atributos, nota de treino, condição;
///  2. mede o efeito de cada decisão do ciclo anterior (elogio, crítica, dupla intensidade, foco, treinar com os mais velhos);
///  3. ajusta os parâmetros um passo pequeno na direção que rendeu mais, sempre dentro de limites seguros (afinacao.txt);
///  4. grava a fotografia de agora para o próximo ciclo comparar.
internal static class Afinador
{
    static string Pasta => Carreira.Pasta;
    static string ArqFotos => Path.Combine(Pasta, "evolucao.csv");
    static string ArqAfinacao => Path.Combine(Pasta, "afinacao.txt");
    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    public sealed class Foto
    {
        public int Dia; public long Id; public string Nome = "", Equipe = "", Intens = "", Foco = "", Conversa = "";
        public int Idade, Soma, Cond; public double Nota; public bool Principal;
    }

    static HashSet<long> promovidos;
    static string ArqProm => Path.Combine(Pasta, "promovidos.txt");
    public static bool JaPromovido(long id)
    {
        if (promovidos == null) { promovidos = new(); Falhas.LerMemoria("jogadores promovidos", ArqProm, t => { foreach (var l in t) if (long.TryParse(l.Split(';')[0], out var x)) promovidos.Add(x); }); }
        return promovidos.Contains(id);
    }
    public static void MarcarPromovido(long id) { JaPromovido(id); if (promovidos.Add(id)) Falhas.Tentar("gravar jogador promovido", () => File.AppendAllLines(ArqProm, new[] { id + ";" + Memoria.Hoje })); }

    /// Fotografia de uma leitura que falhou (nome por ler ou soma 0) não serve para comparar.
    public static bool FotoBoa(string linha) { var c = linha.Split(';'); return c.Length >= 12 && c[2].Trim() is not ("" or "?") && int.TryParse(c[6], out var s) && s > 0; }

    /// Volta ao ponto de partida (a chamar antes de Carregar, ao mudar de carreira).
    public static void Esquecer() { FocoRegra.Pesos = new(); promovidos = null; PromoverNota = PromoverPadrao; PesoFoco.Clear(); Semana.MaxTaticas = 2; }

    // parâmetros aprendidos
    const double PromoverPadrao = 8.3;
    public static double PromoverNota = PromoverPadrao;
    /// v1.37.0: o que rendeu a jogadores da mesma idade nas outras carreiras guardadas.
    public static void AprenderOutras()
    {
        string raiz = Path.GetDirectoryName(Pasta.TrimEnd(Path.DirectorySeparatorChar)) ?? "";
        var l = new List<string[]>();
        foreach (var d in Directory.Exists(raiz) ? Directory.GetDirectories(raiz) : Array.Empty<string>())
        {
            if (string.Equals(Path.GetFileName(d), Path.GetFileName(Pasta.TrimEnd(Path.DirectorySeparatorChar)), StringComparison.OrdinalIgnoreCase)) continue;
            Falhas.LerMemoria("o que rendeu noutra carreira", Path.Combine(d, "evolucao.csv"), t => l.Add(t.ToArray()));
        }
        FocoRegra.Pesos = FocoRegra.Aprender(l);
        Plugin.Log.LogInfo($"[Treino] focos por idade aprendidos noutras carreiras: {FocoRegra.Pesos.Count}");
    }

    public static readonly Dictionary<string, double> PesoFoco = new(StringComparer.OrdinalIgnoreCase);

    public static void Carregar(Config cfg)
    {
        Falhas.LerMemoria("afinação do treino", ArqAfinacao, t =>
        {
            foreach (var l in t)
            {
                var kv = l.Split('='); if (kv.Length != 2) continue;
                string k = kv[0].Trim(); if (!double.TryParse(kv[1].Trim(), NumberStyles.Float, C, out var v)) continue;
                switch (k)
                {
                    case "ElogiarAPartir": cfg.ElogiarAPartir = v; break;
                    case "CriticarAte": cfg.CriticarAte = v; break;
                    case "CondicaoMinimaDupla": cfg.CondicaoMinimaDupla = (int)v; break;
                    case "IdadeMaxDupla": cfg.IdadeMaxDupla = (int)v; break;
                    case "PromoverNota": PromoverNota = v; break;
                    case "SessoesTaticas": Semana.MaxTaticas = (int)v; break;
                    case "DiasMinimosFoco": cfg.DiasMinimosFoco = (int)v; break;
                    default: if (k.StartsWith("foco:")) PesoFoco[k.Substring(5)] = v; break;
                }
            }
            Plugin.Log.LogInfo($"[Treino] afinação carregada: elogiar≥{cfg.ElogiarAPartir:0.0} criticar≤{cfg.CriticarAte:0.0} dupla cond≥{cfg.CondicaoMinimaDupla} idade≤{cfg.IdadeMaxDupla} promover≥{PromoverNota:0.0}, {PesoFoco.Count} pesos de foco");
        });
    }

    public static void Salvar(Config cfg)
    {
        var l = new List<string>
        {
            "ElogiarAPartir=" + cfg.ElogiarAPartir.ToString("0.00", C),
            "CriticarAte=" + cfg.CriticarAte.ToString("0.00", C),
            "CondicaoMinimaDupla=" + cfg.CondicaoMinimaDupla,
            "IdadeMaxDupla=" + cfg.IdadeMaxDupla,
            "SessoesTaticas=" + Semana.MaxTaticas,
            "DiasMinimosFoco=" + cfg.DiasMinimosFoco,
            "PromoverNota=" + PromoverNota.ToString("0.00", C),
        };
        l.AddRange(PesoFoco.Select(kv => $"foco:{kv.Key}=" + kv.Value.ToString("0.000", C)));
        Falhas.GravarMemoria("afinação do treino", ArqAfinacao, l);
    }

    static List<Foto> Ler()
    {
        var r = new List<Foto>();
        if (!File.Exists(ArqFotos)) return r;
        foreach (var l in File.ReadAllLines(ArqFotos, Encoding.UTF8).Skip(1))
        {
            if (!FotoBoa(l)) continue;
            var c = l.Split(';');
            try
            {
                r.Add(new Foto { Dia = int.Parse(c[0]), Id = long.Parse(c[1]), Nome = c[2], Equipe = c[3], Principal = c[4] == "1", Idade = int.Parse(c[5]),
                    Soma = int.Parse(c[6]), Nota = double.Parse(c[7], C), Cond = int.Parse(c[8]), Intens = c[9], Foco = c[10], Conversa = c[11] });
            }
            catch (Exception e) { Falhas.Registar("ler uma fotografia de evolucao.csv", e.Message); }
        }
        return r;
    }

    /// Relatório mensal (a cada ~28 dias de jogo): quanto cada jogador subiu, por equipa, e que focos/intensidades renderam.
    static List<string> Mensal(List<Foto> todas, List<Foto> agora)
    {
        var r = new List<string>();
        if (agora.Count == 0) return r;
        int hoje = agora[0].Dia;
        string arqUlt = Path.Combine(Pasta, "mensal-ultimo.txt");
        int ult = 0;
        if (!Falhas.LerMemoria("data do relatório mensal", arqUlt, t => int.TryParse(string.Concat(t).Trim(), out ult))) return r;
        if (ult > 0 && hoje >= ult && hoje - ult < 28) return r;
        var dias = todas.Select(f => f.Dia).Where(d => d <= hoje - 24).ToList();
        if (dias.Count == 0) { if (ult == 0) File.WriteAllText(arqUlt, hoje.ToString()); return r; }
        int diaRef = dias.Max();
        var refs = todas.Where(f => f.Dia == diaRef).GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.Last());
        int n = hoje - diaRef;
        var l = new List<string> { $"===== RELATÓRIO MENSAL {DateOnly.FromDayNumber(diaRef):dd/MM/yyyy} → {DateOnly.FromDayNumber(hoje):dd/MM/yyyy} ({n} dias de jogo)" };
        foreach (var eq in agora.GroupBy(f => f.Equipe))
        {
            var pares = eq.Where(a => refs.ContainsKey(a.Id)).Select(a => (A: a, P: refs[a.Id], D: a.Soma - refs[a.Id].Soma)).OrderByDescending(x => x.D).ToList();
            if (pares.Count == 0) continue;
            l.Add($"-- {eq.Key}: {pares.Count} jogadores, soma de atributos {pares.Sum(x => x.D):+0;-0;0} (média {pares.Average(x => x.D):+0.0;-0.0;0} por jogador)");
            foreach (var x in pares) l.Add($"   {x.A.Nome,-28} {x.A.Idade,2} anos  {x.D,+4:+0;-0;0}  (nota treino {x.P.Nota:0.00}→{x.A.Nota:0.00}, foco {x.P.Foco}, {x.P.Intens})");
        }
        var todosP = agora.Where(a => refs.ContainsKey(a.Id)).Select(a => (A: a, P: refs[a.Id], D: (double)(a.Soma - refs[a.Id].Soma))).ToList();
        l.Add("-- Por intensidade (início do mês): " + string.Join(" | ", todosP.GroupBy(x => x.P.Intens).Select(g => $"{g.Key}: {g.Average(x => x.D):+0.0;-0.0;0} ({g.Count()})")));
        l.Add("-- Por foco (2+ jogadores): " + string.Join(" | ", todosP.Where(x => x.P.Foco != "").GroupBy(x => x.P.Foco).Where(g => g.Count() >= 2).OrderByDescending(g => g.Average(x => x.D)).Select(g => $"{g.Key}: {g.Average(x => x.D):+0.0;-0.0;0} ({g.Count()})")));
        l.Add("-- Conversas: " + string.Join(" | ", todosP.GroupBy(x => x.P.Conversa == "" ? "nenhuma" : x.P.Conversa).Select(g => $"{g.Key}: {g.Average(x => x.D):+0.0;-0.0;0} ({g.Count()})")));
        l.Add("");
        File.AppendAllLines(Path.Combine(Pasta, "relatorio-mensal.txt"), l, new UTF8Encoding(false));
        File.WriteAllText(arqUlt, hoje.ToString());
        r.Add($"== Relatório mensal escrito em relatorio-mensal.txt ({pares0(todosP)} jogadores, {n} dias)");
        return r;
        static int pares0<T>(List<T> x) => x.Count;
    }

    /// v1.25.1: o fisio recusou a intensidade logo a seguir; a fotografia do dia tem de dizer a que o jogador vai mesmo treinar.
    public static void CorrigirFotos(int dia, IReadOnlyDictionary<long, string> intensidades)
    {
        if (intensidades.Count == 0 || !File.Exists(ArqFotos)) return;
        var l = File.ReadAllLines(ArqFotos, Encoding.UTF8); bool mudou = false;
        for (int i = 1; i < l.Length; i++)
        {
            var c = l[i].Split(';');
            if (c.Length < 12 || c[0] != dia.ToString() || !long.TryParse(c[1], out var id) || !intensidades.TryGetValue(id, out var nova)) continue;
            c[9] = nova; l[i] = string.Join(";", c); mudou = true;
        }
        if (mudou) File.WriteAllLines(ArqFotos, l, new UTF8Encoding(false));
    }

    static double Media(IEnumerable<double> x) { var l = x.ToList(); return l.Count == 0 ? double.NaN : l.Average(); }

    static void AprenderFocos(List<(string Foco, double Ganho)> pares, double geral)
    {
        if (double.IsNaN(geral) || Math.Abs(geral) <= 0.01) return;
        foreach (var g in pares.Where(p => p.Foco != "").GroupBy(p => p.Foco).Where(g => g.Count() >= 2))
        {
            double rel1 = Math.Clamp(g.Average(p => p.Ganho) / Math.Max(0.5, Math.Abs(geral)), 0.8, 1.25);
            double velho = PesoFoco.TryGetValue(g.Key, out var w) ? w : 1.0;
            PesoFoco[g.Key] = Math.Round(velho * 0.7 + rel1 * 0.3, 3);
        }
    }

    /// Volta a calcular os pesos dos focos só com as fotografias boas desta carreira (os antigos misturavam carreiras e leituras a zero).
    public static void RefazerPesos()
    {
        PesoFoco.Clear();
        List<Foto> ant = null;
        foreach (var dia in Ler().GroupBy(f => f.Dia).OrderBy(g => g.Key))
        {
            var agora = dia.ToList();
            if (ant != null && dia.Key - ant[0].Dia >= 4)
            {
                var d = ant.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.Last());
                var pares = agora.Where(a => d.ContainsKey(a.Id) && Plausivel(a.Soma - d[a.Id].Soma, dia.Key - ant[0].Dia)).Select(a => (d[a.Id].Foco, (a.Soma - d[a.Id].Soma) * 30.0 / (dia.Key - ant[0].Dia))).ToList();
                AprenderFocos(pares, Media(pares.Select(p => p.Item2)));
            }
            ant = agora;
        }
    }

    /// v1.34.0: ninguém ganha 20 pontos de atributos numa semana. Um salto desses é o jogo a mostrar os números doutra maneira (relatório melhor, volta de lesão) e
    /// sozinho dava a média do plantel inteiro (Gustavo Henrique, +23 em 7 dias, 20/01/2026).
    public static bool Plausivel(int diferenca, int dias) => Math.Abs(diferenca) <= 10 + dias / 3;

    /// Fecha o ciclo: aprende com o anterior, ajusta, grava a fotografia de agora. Devolve linhas para o relatório.
    public static List<string> Fechar(List<Foto> agora, Config cfg)
    {
        var rel = new List<string> { "== Aprendizagem (o que o ciclo anterior rendeu)" };
        try
        {
            var todas = Ler();
            int diaAnt = todas.Where(f => f.Dia < agora.FirstOrDefault()?.Dia).Select(f => f.Dia).DefaultIfEmpty(0).Max();
            var ant = todas.Where(f => f.Dia == diaAnt).GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.Last());
            int dias = agora.Count > 0 ? agora[0].Dia - diaAnt : 0;
            if (diaAnt == 0 || dias < 4)
                rel.Add("  primeiro ciclo (ou intervalo curto): só guardei a fotografia; a partir do próximo comparo e afino.");
            else
            {
                var saltos = agora.Where(a => ant.ContainsKey(a.Id) && !Plausivel(a.Soma - ant[a.Id].Soma, dias)).ToList();
                if (saltos.Count > 0) rel.Add("  fora da conta (os atributos saltaram de uma vez, é leitura e não treino): " + string.Join(", ", saltos.Select(a => $"{a.Nome} {a.Soma - ant[a.Id].Soma:+0;-0}")));
                var pares = agora.Where(a => ant.ContainsKey(a.Id) && Plausivel(a.Soma - ant[a.Id].Soma, dias)).Select(a => (A: a, P: ant[a.Id], Ganho: (a.Soma - ant[a.Id].Soma) * 30.0 / dias, DNota: a.Nota - ant[a.Id].Nota)).ToList();
                double ganhoGeral = Media(pares.Select(p => p.Ganho));
                rel.Add($"  {pares.Count} jogadores comparados em {dias} dias de jogo: ganho médio {ganhoGeral:+0.0;-0.0} pontos de atributo/mês.");
                foreach (var t in pares.OrderByDescending(p => p.Ganho).Take(3)) rel.Add($"    sobe mais: {t.A.Nome} {t.Ganho:+0.0;-0.0}/mês (foco {t.P.Foco}, {t.P.Intens})");
                foreach (var t in pares.OrderBy(p => p.Ganho).Take(3)) rel.Add($"    sobe menos: {t.A.Nome} {t.Ganho:+0.0;-0.0}/mês (foco {t.P.Foco}, {t.P.Intens})");

                // elogio: quem foi elogiado manteve/subiu a nota mais do que quem não teve conversa?
                var elog = pares.Where(p => p.P.Conversa.StartsWith("ELOG")).Select(p => p.DNota).ToList();
                var nada = pares.Where(p => p.P.Conversa == "").Select(p => p.DNota).ToList();
                if (elog.Count >= 3 && nada.Count >= 3)
                {
                    double d = elog.Average() - nada.Average(), antes = cfg.ElogiarAPartir;
                    rel.Add($"  elogio: nota dos elogiados {d:+0.00;-0.00} vs os outros (observação; a nota de elogio é afinada pelas experiências)");
                }
                var crit = pares.Where(p => p.P.Conversa.StartsWith("CRIT")).Select(p => p.DNota).ToList();
                if (crit.Count >= 2)
                {
                    double d = crit.Average(), antes = cfg.CriticarAte;
                    rel.Add($"  crítica: nota dos criticados {d:+0.00;-0.00} (observação)");
                }
                // dupla intensidade nos jovens: rende mais do que a normal sem estourar a condição?
                var jovens = pares.Where(p => p.P.Idade <= 23).ToList();
                var dupla = jovens.Where(p => p.P.Intens.StartsWith("Dupla")).ToList();
                var normal = jovens.Where(p => p.P.Intens.Contains("Normal")).ToList();
                if (dupla.Count >= 3)
                {
                    double gD = dupla.Average(p => p.Ganho), cD = dupla.Average(p => p.A.Cond);
                    double gN = normal.Count >= 2 ? normal.Average(p => p.Ganho) : double.NaN;
                    int antes = cfg.CondicaoMinimaDupla;
                    rel.Add($"  dupla intensidade (jovens): ganho {gD:+0.0;-0.0}/mês" + (double.IsNaN(gN) ? "" : $" vs normal {gN:+0.0;-0.0}") + $", condição média {cD:0}% (observação)");
                }
                // treinar com os mais velhos
                var prom = pares.Where(p => p.P.Conversa == "PROMOVER").ToList();
                var sub = pares.Where(p => !p.P.Principal && p.P.Conversa != "PROMOVER").ToList();
                if (prom.Count >= 1 && sub.Count >= 3)
                {
                    double d = prom.Average(p => p.Ganho) - sub.Average(p => p.Ganho), antes = PromoverNota;
                    rel.Add($"  treinar com os mais velhos: ganho {d:+0.0;-0.0}/mês vs o resto do Sub-20 (observação)");
                }
                // focos: que foco está a render mais? peso aprendido (média móvel, 0.8–1.25)
                    AprenderFocos(pares.Select(p => (p.P.Foco, p.Ganho)).ToList(), ganhoGeral);
                double condM = agora.Count > 0 ? agora.Where(f => f.Cond >= 0).Select(f => (double)f.Cond).DefaultIfEmpty(100).Average() : 100;
                rel.AddRange(Experimentador.Ciclo(agora[0].Dia, ganhoGeral, condM, cfg));
                if (PesoFoco.Count > 0)
                    rel.Add("  focos que mais rendem: " + string.Join(", ", PesoFoco.OrderByDescending(k => k.Value).Take(4).Select(k => $"{k.Key} ×{k.Value:0.00}")));
            }
            Salvar(cfg);
            try { rel.AddRange(Mensal(todas, agora)); } catch (Exception e2) { rel.Add("  relatório mensal: erro " + e2.Message); }
            bool novo = !File.Exists(ArqFotos);
            using var w2 = new StreamWriter(ArqFotos, true, new UTF8Encoding(false));
            if (novo) w2.WriteLine("dia;id;nome;equipe;principal;idade;soma;nota;cond;intensidade;foco;conversa");
            foreach (var f in agora)
                w2.WriteLine(string.Join(";", f.Dia, f.Id, f.Nome.Replace(";", ","), f.Equipe.Replace(";", ","), f.Principal ? "1" : "0", f.Idade, f.Soma, f.Nota.ToString("0.00", C), f.Cond, f.Intens, f.Foco, f.Conversa));
        }
        catch (Exception e) { rel.Add("  erro na aprendizagem: " + e.Message); }
        return rel;
    }
}

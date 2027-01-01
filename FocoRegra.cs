using System;
using System.Collections.Generic;
using System.Linq;

namespace TreinoVaz;

/// v1.37.0: que focos renderam mais em jogadores da mesma idade, nas OUTRAS carreiras guardadas (a atual já é aprendida pelo Afinador).
/// Os números são ruidosos, por isso puxam pouco: poucos casos quase não contam e o peso fica entre 0,85 e 1,15.
internal static class FocoRegra
{
    public static Dictionary<(int Faixa, string Foco), double> Pesos = new();
    public static int Faixa(int idade) => idade <= 18 ? 0 : idade <= 21 ? 1 : idade <= 25 ? 2 : 3;
    public static double Peso(int idade, string foco) => Pesos.TryGetValue((Faixa(idade), foco ?? ""), out var p) ? p : 1;

    /// linhas de evolucao.csv: dia;id;nome;equipe;principal;idade;soma;nota;cond;intensidade;foco;conversa
    public static Dictionary<(int, string), double> Aprender(IEnumerable<IEnumerable<string>> carreiras)
    {
        var g = new List<(int Faixa, string Foco, double Ganho)>();
        foreach (var carreira in carreiras)
            foreach (var j in carreira.Select(l => l.Split(';')).Where(c => c.Length >= 11 && int.TryParse(c[0], out _) && int.TryParse(c[5], out _) && int.TryParse(c[6], out _)).GroupBy(c => c[1]))
            {
                var l = j.OrderBy(c => int.Parse(c[0])).ToList();
                for (int i = 1; i < l.Count; i++)
                {
                    int dias = int.Parse(l[i][0]) - int.Parse(l[i - 1][0]), d = int.Parse(l[i][6]) - int.Parse(l[i - 1][6]);
                    if (dias is >= 5 and <= 40 && Math.Abs(d) <= 10 + dias / 3) g.Add((Faixa(int.Parse(l[i - 1][5])), l[i - 1][10], d * 30.0 / dias));
                }
            }
        var media = g.GroupBy(x => x.Faixa).ToDictionary(x => x.Key, x => x.Average(y => y.Ganho));
        return g.GroupBy(x => (x.Faixa, x.Foco)).Where(x => x.Count() >= 20)
                .ToDictionary(x => x.Key, x => Math.Clamp(1 + 0.2 * (x.Average(y => y.Ganho) - media[x.Key.Faixa]) * x.Count() / (x.Count() + 60.0), 0.85, 1.15));
    }
}

using System.Collections.Generic;
using System.Linq;

namespace TreinoVaz;

/// v1.28.0: a página Eficácia táctica mede quem está no onze nesse momento. Com reservas os números caem de um dia para o outro sem a equipa ter
/// desaprendido nada (Entendimento 86 → 72 de 09 para 10/01/2028) e a semana de treino ia atrás deles. Só contas, para se poder testar fora do jogo.
internal static class EficaciaRegra
{
    public const string Marca = "_habituais";            // linha do histórico: quantos habituais estavam no onze
    public const string Entendimento = "TacticalUnderstanding";
    const int Minimo = 7, Dias = 28, Quantas = 3, Queda = 8;

    /// Depende do onze? A parte do próximo adversário não.
    static bool DoOnze(string cam) => !cam.StartsWith("NextMatchInformation");

    /// Dias em que se sabe que o onze era de reservas.
    public static HashSet<int> DiasDeReservas(IEnumerable<(int Dia, string Cam, int V)> hist) => hist.Where(h => h.Cam == Marca && h.V < Minimo).Select(h => h.Dia).ToHashSet();

    /// Valores a usar em vez dos de hoje, ou null se os de hoje servem. `habituais` = quantos estão no onze (null = não se sabe).
    /// Uma queda brusca só se aceita à terceira leitura: se for a sério, mantém-se.
    public static (Dictionary<string, int> Usar, string Porque) Ver(int hoje, Dictionary<string, int> agora, IEnumerable<(int Dia, string Cam, int V)> historico, int? habituais)
    {
        var hist = historico.ToList(); var reservas = DiasDeReservas(hist);
        var dias = hist.Where(h => h.Cam == Entendimento && h.V >= 0 && h.Dia < hoje && h.Dia >= hoje - Dias && !reservas.Contains(h.Dia)).Select(h => h.Dia).Distinct().OrderByDescending(d => d).Take(Quantas).ToHashSet();
        if (dias.Count == 0 || !agora.TryGetValue(Entendimento, out int atual)) return (null, null);
        int? Normal(string cam)
        {
            var v = hist.Where(h => h.Cam == cam && h.V >= 0 && dias.Contains(h.Dia)).GroupBy(h => h.Dia).Select(g => g.First().V).OrderBy(x => x).ToList();
            return v.Count == 0 ? null : v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
        }
        if (Normal(Entendimento) is not int normal) return (null, null);
        string porque = habituais < Minimo ? $"só {habituais} habituais no onze"
                      : dias.Count >= 2 && atual <= normal - Queda ? "queda brusca, espero por mais leituras" : null;
        if (porque == null) return (null, null);
        var r = agora.ToDictionary(a => a.Key, a => DoOnze(a.Key) && Normal(a.Key) is int n ? n : a.Value);
        return (r, $"leitura de hoje posta de lado ({porque}): entendimento táctico {atual}, uso o habitual {normal}");
    }
}

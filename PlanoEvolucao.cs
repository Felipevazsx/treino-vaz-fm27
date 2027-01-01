using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TreinoVaz;

/// v1.29.0: quem ainda tem para onde crescer, segundo o último save (evolucao-prioridade.txt, escrito por escalacao\evolucao.py).
/// Serve para a mentoria e a promoção escolherem primeiro quem tem mais a ganhar. Sem ficheiro, tudo fica como antes.
internal static class PlanoEvolucao
{
    static readonly Dictionary<long, int> falta = new(), prof = new();
    static readonly HashSet<long> prontos = new();
    static bool deste;       // o ficheiro é deste elenco? (pode ter ficado de outra carreira)
    public static bool Conhecido => deste && falta.Count > 0;

    /// No início de cada ciclo.
    public static void Ler(string ficheiro)
    {
        falta.Clear(); prontos.Clear(); prof.Clear(); deste = false;
        // sem plano conhecido, a promoção decide-se só pela nota de treino: se foi por falha, tem de se saber
        bool lido = Falhas.LerMemoria("plano de evolução", ficheiro, t =>
        {
            foreach (var l in t)
            {
                var c = l.Split('\t');
                if (c.Length >= 3 && long.TryParse(c[0], out var id) && int.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var f))
                {
                    falta[id] = f;
                    if (c.Length >= 4 && c[3].Trim() == "1") prontos.Add(id);
                }
            }
        });
        if (!lido) { falta.Clear(); prontos.Clear(); }
        // v1.37.0: profissionalismo do save, para a mentoria; sem ele vale a regra antiga
        string p = Path.Combine(Path.GetDirectoryName(ficheiro) ?? "", "personalidade.txt");
        if (!Falhas.LerMemoria("profissionalismo dos jogadores", p, t => { foreach (var l in t) { var c = l.Split('\t'); if (c.Length >= 2 && long.TryParse(c[0], out var id) && int.TryParse(c[1], out var n)) prof[id] = n; } })) prof.Clear();
    }

    /// Profissionalismo (1 a 20) ou null se o save não o deu.
    public static int? Profissionalismo(long id) => deste && prof.TryGetValue(id, out var n) ? n : null;

    /// Já pode ter minutos no principal (pelo menos contra adversários fáceis)?
    public static bool Pronto(long id) => deste && prontos.Contains(id);

    /// v1.37.0: quem já pode jogar no principal sobe primeiro e não espera pela nota de treino; há um lugar a mais só para esses.
    public static bool Sobe(long id, double nota, double minima, int jaSubiram) => Pronto(id) ? jaSubiram < 3 : jaSubiram < 2 && Merece(id) && nota >= minima;

    /// Chamado com os jogadores de cada equipa lida: três caras conhecidas chegam para saber que o plano é desta carreira.
    public static void Elenco(IEnumerable<long> ids) { if (!deste) deste = ids.Count(falta.ContainsKey) >= 3; }

    /// Quantos pontos de habilidade ainda pode ganhar (0 = fora do plano ou plano desconhecido).
    public static int Falta(long id) => deste && falta.TryGetValue(id, out var f) ? f : 0;

    /// Merece um dos poucos lugares de promoção? Sem plano conhecido, sim: decide só a nota de treino, como antes.
    public static bool Merece(long id) => !Conhecido || Falta(id) > 0;
}

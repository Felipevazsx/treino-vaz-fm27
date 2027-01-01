using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TreinoVaz;

/// v1.29.0: quem ainda tem para onde crescer, segundo o último save (evolucao-prioridade.txt, escrito por escalacao\evolucao.py).
/// Serve para a mentoria e a promoção escolherem primeiro quem tem mais a ganhar. Sem ficheiro, tudo fica como antes.
internal static class PlanoEvolucao
{
    static readonly Dictionary<long, int> falta = new();
    static bool deste;       // o ficheiro é deste elenco? (pode ter ficado de outra carreira)
    public static bool Conhecido => deste && falta.Count > 0;

    /// No início de cada ciclo.
    public static void Ler(string ficheiro)
    {
        falta.Clear(); deste = false;
        // sem plano conhecido, a promoção decide-se só pela nota de treino: se foi por falha, tem de se saber
        bool lido = Falhas.LerMemoria("plano de evolução", ficheiro, t =>
        {
            foreach (var l in t)
            {
                var c = l.Split('\t');
                if (c.Length >= 3 && long.TryParse(c[0], out var id) && int.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var f)) falta[id] = f;
            }
        });
        if (!lido) falta.Clear();
    }

    /// Chamado com os jogadores de cada equipa lida: três caras conhecidas chegam para saber que o plano é desta carreira.
    public static void Elenco(IEnumerable<long> ids) { if (!deste) deste = ids.Count(falta.ContainsKey) >= 3; }

    /// Quantos pontos de habilidade ainda pode ganhar (0 = fora do plano ou plano desconhecido).
    public static int Falta(long id) => deste && falta.TryGetValue(id, out var f) ? f : 0;

    /// Merece um dos poucos lugares de promoção? Sem plano conhecido, sim: decide só a nota de treino, como antes.
    public static bool Merece(long id) => !Conhecido || Falta(id) > 0;
}

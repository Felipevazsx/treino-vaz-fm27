using System;
using System.Collections.Generic;
using System.Linq;

namespace TreinoVaz;

/// v1.34.0: quem tirar e quem pôr durante a partida. Só contas, para se poder testar fora do jogo. O plugin só avisa: quem troca é o treinador.
internal static class SubstituicaoRegra
{
    public sealed record Titular(int Lugar, long Id, string Nome, int Condicao, double Nota, bool Amarelo, bool Lesao, int Entrou);
    public sealed record Suplente(long Id, string Nome, int Condicao);
    public sealed record Troca(Titular Sai, Suplente Entra, string Porque, double Ganho);

    /// Momentos em que vale a pena olhar para o banco. O intervalo não gasta paragem.
    public enum Janela { Nenhuma, Intervalo, Cedo, Tarde, Fim }

    public const int MinutoCedo = 55, MinutoTarde = 68, MinutoFim = 80;
    public const double NivelMaximoPerdido = 22;      // um suplente muito pior do que o titular só entra por lesão
    public const int CondicaoDoBanco = 70;

    public static Janela Qual(string periodo, int minuto)
        => periodo == "HalfTime" ? Janela.Intervalo
           : periodo != "SecondHalf" ? Janela.Nenhuma
           : minuto >= MinutoFim ? Janela.Fim : minuto >= MinutoTarde ? Janela.Tarde : minuto >= MinutoCedo ? Janela.Cedo : Janela.Nenhuma;

    /// "38:22" ou "90:00 +2:10" → minuto. -1 se o jogo não disser.
    public static int Minuto(string relogio)
        => int.TryParse((relogio ?? "").Trim().Split(':')[0], out int m) && m is >= 0 and < 200 ? m : -1;

    /// Quantas trocas propor nesta janela. Guarda uma para uma lesão até aos 80 minutos.
    public static int Quantas(Janela j, int restam)
    {
        int livres = j == Janela.Fim ? restam : restam - 1;
        return Math.Max(0, Math.Min(livres, j switch { Janela.Intervalo => 2, Janela.Cedo => 2, Janela.Tarde => 2, Janela.Fim => 2, _ => 0 }));
    }

    /// Condição prevista no fim do jogo, ao ritmo a que ele se cansou até agora.
    public static double NoFim(int inicial, int agora, int entrou, int minuto)
    {
        int jogados = minuto - Math.Max(0, entrou);
        if (jogados < 15 || minuto >= 90) return agora;
        return agora - Math.Max(0, inicial - agora) / (double)jogados * (90 - minuto);
    }

    /// (pontos, motivos) de quanto ele pede para sair. Zero = fica.
    static (double, List<string>) Precisa(Titular t, int minuto, int vantagem, Func<long, int?> inicial, int limite)
    {
        double p = 0; var m = new List<string>();
        if (t.Lesao) { p += 100; m.Add("lesionado"); }
        int c0 = Math.Max(inicial(t.Id) ?? t.Condicao, t.Condicao);
        double fim = NoFim(c0, t.Condicao, t.Entrou, minuto);
        if (fim < limite) { p += limite - fim; m.Add(t.Condicao < limite ? $"cansado ({t.Condicao}%)" : $"vai cansar ({t.Condicao}%, {fim:0}% no fim)"); }
        if (t.Amarelo && t.Lugar is >= 1 and <= 7) { p += 6; m.Add("amarelo"); }      // defesas e médios fazem mais faltas
        if (t.Nota > 0 && t.Nota < 6.5 && minuto >= 45) { p += (6.5 - t.Nota) * 20; m.Add($"nota {t.Nota.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}"); }
        // quem está a decidir o jogo fica, a não ser que o resultado já esteja feito
        if (!t.Lesao && t.Nota >= 7.5 && vantagem < 3) p -= 8;
        return (p, m);
    }

    /// valor(id, lugar) = nível do jogador naquele lugar da tática (escrito pelo escalar.py); null = não se sabe.
    public static List<Troca> Sugerir(Janela janela, int minuto, int vantagem, int restam, IReadOnlyList<Titular> onze, IReadOnlyList<Suplente> banco,
        Func<long, int, double?> valor, Func<long, int?> inicial, int limite)
    {
        var r = new List<Troca>(); var usados = new HashSet<long>();
        if (restam <= 0) return r;
        int maximo = Quantas(janela, restam);
        var fila = onze.Select(t => (T: t, P: Precisa(t, minuto, vantagem, inicial, limite)))
            .Where(x => x.P.Item1 > 0 && (x.T.Lesao || janela != Janela.Nenhuma && x.T.Lugar != 0 && x.T.Entrou <= 0))      // guarda-redes e quem entrou agora: só por lesão
            .OrderByDescending(x => x.P.Item1).ToList();
        foreach (var (t, (p, motivos)) in fila)
        {
            if (r.Count >= restam || !t.Lesao && r.Count >= maximo) continue;
            double seu = valor(t.Id, t.Lugar) ?? 0; bool sei = valor(t.Id, t.Lugar).HasValue;
            var c = banco.Where(b => !usados.Contains(b.Id) && valor(b.Id, t.Lugar).HasValue && (t.Lesao || b.Condicao >= CondicaoDoBanco))
                .Select(b => (B: b, V: valor(b.Id, t.Lugar).Value)).OrderByDescending(x => x.V).ToList();
            if (c.Count == 0) continue;
            var (b0, v) = c[0]; double perde = sei ? Math.Max(0, seu - v) : 0;
            // perder nível custa: com o jogo ganho custa menos, a perder custa mais
            double ganho = p - perde * (vantagem >= 3 ? .3 : vantagem >= 1 ? .5 : .7);
            if (!t.Lesao && (perde > NivelMaximoPerdido || ganho <= 0)) continue;
            usados.Add(b0.Id); r.Add(new Troca(t, b0, string.Join(", ", motivos), ganho));
        }
        return r;
    }

    public enum Papel { Fora, Campo, Banco }

    /// v1.35.1: o jogo dá lugar -1 a quem saiu E a todo o banco que ainda não entrou (28/01/2026: 11 em campo, 0 no banco, nenhuma troca possível).
    public static Papel Onde(int lugar, bool suplente, int entrou, int saiu, bool vermelho)
        => vermelho || saiu > 0 ? Papel.Fora : lugar is >= 0 and < 11 ? Papel.Campo : suplente && entrou <= 0 ? Papel.Banco : Papel.Fora;

    /// v1.35.0: o que o plugin troca sozinho. Exige dados completos (11 em campo, o jogo a dizer quantas trocas restam) e deixa ao treinador o que é discutível:
    /// guarda-redes, quem marcou ou está a decidir com o jogo por resolver, e quem entraria sem nível conhecido para o lugar.
    public static (List<Troca> Fazer, List<Troca> SoAvisar) Separar(IReadOnlyList<Troca> l, int emCampo, long? restamJogo, long? paragensJogo, Janela janela, int vantagem, Func<long, int, double?> valor)
    {
        var fazer = new List<Troca>(); var avisar = new List<Troca>();
        bool dados = emCampo == 11 && restamJogo is > 0 && (janela == Janela.Intervalo || paragensJogo is > 0);
        foreach (var t in l)
        {
            bool seguro = dados && fazer.Count < restamJogo && valor(t.Sai.Id, t.Sai.Lugar).HasValue && valor(t.Entra.Id, t.Sai.Lugar) is > 60
                && (t.Sai.Lesao || t.Sai.Lugar != 0 && (t.Sai.Nota < 7.5 || vantagem >= 3));
            (seguro ? fazer : avisar).Add(t);
        }
        return (fazer, avisar);
    }

    /// O onze que tem de ficar depois das trocas; null se quem sai não estiver onde eu o vi.
    public static Dictionary<int, long> Esperado(IReadOnlyDictionary<int, long> antes, IReadOnlyList<Troca> l)
    {
        var quer = antes.ToDictionary(x => x.Key, x => x.Value);
        foreach (var t in l) { if (!quer.TryGetValue(t.Sai.Lugar, out long q) || q != t.Sai.Id) return null; quer[t.Sai.Lugar] = t.Entra.Id; }
        return quer.Count == 11 ? quer : null;
    }

    /// Só se confirma se os lugares lidos forem os que quero. O jogo não diz quem está num lugar onde houve troca, nem antes nem depois de a confirmar
    /// (FLA, 01/02/2026: 9 lugares lidos com 2 trocas pedidas, 8 com 3 já feitas). Só esses podem vir vazios; se lá ainda estivesse quem sai, ele aparecia.
    public static bool Serve(IReadOnlyDictionary<int, long> quer, IReadOnlyDictionary<int, long> lido, ICollection<int> podemFaltar)
        => quer != null && quer.Count == 11 && lido.Keys.All(quer.ContainsKey) && quer.All(x => lido.TryGetValue(x.Key, out long d) ? d == x.Value : podemFaltar.Contains(x.Key));

    public static string Texto(IEnumerable<Troca> l) => string.Join("  |  ", l.Select(t => $"sai {Curto(t.Sai.Nome)} ({t.Porque}), entra {Curto(t.Entra.Nome)}"));
    static string Curto(string n) { var p = (n ?? "?").Split(' ', StringSplitOptions.RemoveEmptyEntries); return p.Length <= 2 ? n ?? "?" : p[0] + " " + p[^1]; }

    /// Trocas já feitas, para quando o jogo não disser quantas restam: quem entrou, e os minutos diferentes fora do intervalo.
    public static (int Trocas, int Paragens) Feitas(IEnumerable<int> minutosDeEntrada)
    {
        var m = minutosDeEntrada.Where(x => x > 0).ToList();
        return (m.Count, m.Where(x => x is not (45 or 46)).Distinct().Count());
    }

    /// Uma linha de substituicoes.txt: ficha, nome e o nível nos lugares 0 a 10.
    public static bool Ler(string linha, out long id, out string nome, out double[] niveis)
    {
        id = 0; nome = ""; niveis = null; var p = (linha ?? "").Split('\t');
        if (p.Length != 13 || !long.TryParse(p[0], out id)) return false;
        nome = p[1]; niveis = new double[11];
        for (int i = 0; i < 11; i++) if (!double.TryParse(p[i + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out niveis[i])) return false;
        return true;
    }
}

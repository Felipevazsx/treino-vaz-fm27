using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace TreinoVaz;

/// v1.30.0: quem está por inscrever, até quando dá e quem pode ceder o lugar. Só contas, para se poder testar fora do jogo.
internal static class InscricaoRegra
{
    /// Uma linha de inscricao-valor.txt (escrito pelo escalar.py): o nível é o do melhor posto dele na tática.
    public sealed record Valor(long Id, string Nome, bool Goleiro, double Nivel, int Minutos);
    public sealed record Folha(string Prova, bool Aberta, DateOnly? Prazo, DateOnly? Reabre, int Maximo, List<long> Inscritos, List<(string Nome, string Conta)> Limites);

    const double Folga = 3;       // só sugiro a troca se quem entra for claramente melhor (escolha minha, não medida)

    public static Dictionary<long, Valor> LerValores(IEnumerable<string> linhas)
    {
        var r = new Dictionary<long, Valor>();
        foreach (var l in linhas)
        {
            var c = l.Split('\t');
            if (c.Length >= 5 && long.TryParse(c[0], out var id) && double.TryParse(c[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && int.TryParse(c[4], out var m)) r[id] = new Valor(id, c[1], c[2] == "1", n, m);
        }
        return r;
    }

    /// O jogo continua a dizer "aberta" depois do último dia (visto a 03/02/2028, prazo 02/02): vale também a data.
    public static bool DaTempo(Folha f, DateOnly hoje) => f.Aberta && (f.Prazo == null || f.Prazo >= hoje);

    /// "25/25 Máx." = cheio. O tamanho do plantel não entra: esse já se vê pelos inscritos.
    public static bool Cheio(string conta)
    {
        var m = Regex.Match(conta ?? "", @"^(\d+)/(\d+) Máx");
        return m.Success && int.Parse(m.Groups[1].Value) >= int.Parse(m.Groups[2].Value);
    }

    /// Quem pode dar o lugar: guarda-redes por guarda-redes, jogador de campo por jogador de campo, o de menor nível. Cada um só sai uma vez.
    public static Dictionary<long, Valor> Trocas(IEnumerable<long> entram, Folha f, Dictionary<long, Valor> valores)
    {
        var r = new Dictionary<long, Valor>(); var usados = new HashSet<long>(); int livres = f.Maximo > 0 ? f.Maximo - f.Inscritos.Count : 0;
        foreach (var e in entram.Where(valores.ContainsKey).Select(x => valores[x]).OrderByDescending(x => x.Nivel))
        {
            if (livres > 0) { livres--; continue; }
            var s = f.Inscritos.Where(x => valores.ContainsKey(x) && !usados.Contains(x)).Select(x => valores[x]).Where(x => x.Goleiro == e.Goleiro).OrderBy(x => x.Nivel).ThenBy(x => x.Minutos).FirstOrDefault();
            if (s == null || e.Nivel - s.Nivel < Folga) continue;
            usados.Add(s.Id); r[e.Id] = s;
        }
        return r;
    }

    /// v1.33.0: quem fica com os lugares livres (os de maior nível). Antes o aviso dizia só "há 1 lugar" e o melhor passava despercebido.
    public static List<Valor> NosLivres(IEnumerable<long> entram, Folha f, Dictionary<long, Valor> valores)
        => entram.Where(valores.ContainsKey).Select(x => valores[x]).OrderByDescending(x => x.Nivel).Take(f.Maximo > 0 ? Math.Max(0, f.Maximo - f.Inscritos.Count) : 0).ToList();

    /// O texto do aviso para uma prova; vazio se ninguém falta nela.
    public static string Texto(Folha f, IReadOnlyList<(long Id, string Nome)> faltam, Dictionary<long, Valor> valores, DateOnly hoje)
    {
        var q = faltam.Where(x => !f.Inscritos.Contains(x.Id)).OrderByDescending(x => valores.TryGetValue(x.Id, out var v) ? v.Nivel : 0).ToList(); if (q.Count == 0) return "";
        string nomes = string.Join(", ", q.Select(x => x.Nome));
        if (!DaTempo(f, hoje)) return $"{f.Prova}: {nomes} sem inscrição e o prazo já fechou" + (f.Reabre > hoje ? $"; reabre a {f.Reabre:dd/MM/yyyy}." : ".");
        int dias = f.Prazo == null ? -1 : f.Prazo.Value.DayNumber - hoje.DayNumber, livres = f.Maximo - f.Inscritos.Count;
        string s = $"{f.Prova}: inscreve {nomes}" + (dias < 0 ? "" : dias == 0 ? ", ACABA HOJE" : dias == 1 ? ", acaba amanhã" : $" até {f.Prazo:dd/MM} (faltam {dias} dias)") + ".";
        if (f.Maximo > 0) s += livres > 0 ? $" Há {livres} lugar{(livres > 1 ? "es" : "")}." : $" Lista cheia ({f.Inscritos.Count}/{f.Maximo}).";
        var livre = NosLivres(q.Select(x => x.Id), f, valores); if (livre.Count > 0) s += $" Primeiro: {string.Join(", ", livre.Select(x => $"{x.Nome} (nível {x.Nivel:0})"))}.";
        foreach (var (id, sai) in Trocas(q.Select(x => x.Id), f, valores)) s += $" {valores[id].Nome} pode entrar por {sai.Nome} ({sai.Minutos} min).";
        var c = f.Limites.Where(x => Cheio(x.Conta)).Select(x => x.Nome).ToList();
        if (c.Count > 0) s += " Também no limite: " + string.Join(", ", c) + ".";
        return s;
    }

    /// Avisa quando muda quem falta, todos os dias nos últimos três e de 7 em 7 dias no resto. Com o prazo fechado só avisa uma vez.
    public static bool Avisar(string chave, string chaveAntes, DateOnly hoje, DateOnly? ultimo, DateOnly? prazo)
    {
        if (chave.Length == 0) return false;
        if (chave != chaveAntes || ultimo == null || hoje < ultimo) return true;
        if (prazo == null || prazo < hoje) return false;
        int passaram = hoje.DayNumber - ultimo.Value.DayNumber;
        return passaram >= 7 || passaram >= 1 && prazo.Value.DayNumber - hoje.DayNumber <= 3;
    }
}

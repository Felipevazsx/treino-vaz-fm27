using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TreinoVaz;

/// v1.28.0: a tática com lugares vazios. Só contas, para se poder testar fora do jogo.
internal static class LugaresRegra
{
    public const int Minimo = 7;       // com menos lugares lidos, o mais provável é a leitura ter falhado

    public static List<(int Indice, long Com, long Sem)> Das(IEnumerable<string> linhas)
    {
        var r = new List<(int, long, long)>();
        foreach (var c in linhas.Select(l => l.Split('\t'))) if (c.Length == 3 && int.TryParse(c[0], out var i) && long.TryParse(c[1], out var a) && long.TryParse(c[2], out var b)) r.Add((i, a, b));
        return r;
    }

    public static List<(int Indice, long Com, long Sem)> DoFicheiro(string f) => File.Exists(f) ? Das(File.ReadAllLines(f)) : new();

    /// Faltam lugares, mas todos os que se leram são iguais aos da última leitura completa.
    public static bool MesmaTatica(IEnumerable<string> antes, List<(int Indice, long Com, long Sem)> agora)
    {
        if (agora.Count is < Minimo or >= 11) return false;
        var a = Das(antes);
        return a.Select(x => x.Indice).Distinct().Count() == 11 && agora.All(a.Contains);
    }

    /// Põe 0 nos lugares do onze que o jogo não devolveu.
    public static void Cheio(Dictionary<int, long> onze) { for (int i = 0; i < 11; i++) onze.TryAdd(i, 0); }

    /// v1.33.0: a leitura do banco serve se devolver o onze que já sei. Banco vazio só se aceita pelo caminho que já deu bancos certos no jogo:
    /// por outro, "ninguém" pode ser só uma leitura que não funciona.
    public static bool BancoServe(bool onzeCerto, bool temSuplentes, bool caminhoProvado) => onzeCerto && (temSuplentes || caminhoProvado);

    /// Os lugares do banco onde pôr quem falta: primeiro os de quem sobra, depois os vazios (banco inteiro em 05/01/2026, ou o lugar de quem foi vendido, em 18/01/2026).
    public static List<int> Destinos(Dictionary<int, long> tem, IEnumerable<long> querem, int quantos)
    {
        var q = querem.ToHashSet();
        return tem.Where(x => x.Key > 10 && !q.Contains(x.Value)).Select(x => x.Key).OrderBy(x => x).Concat(Enumerable.Range(11, quantos).Where(k => !tem.ContainsKey(k))).ToList();
    }

    /// A posição com bola do lugar (sem o lado) bate com o rótulo da sugestão? Se a tática mudou depois do save, não se mexe em nada.
    /// v1.32.1: "Ala" é o rótulo de duas linhas, a dos médios-ala (256/512) e a dos alas recuados (32/64). Só a primeira contava, e toda a tática com alas recuados era recusada.
    public static bool MesmoLugar(string rotulo, long p)
    {
        long grupo = rotulo.StartsWith("Goleiro") ? 1L : rotulo.StartsWith("Zagueiro") ? 16L : rotulo.StartsWith("Volante") ? 128L
            : rotulo.StartsWith("Atacante") ? 16384L : rotulo.StartsWith("Meia ofensivo") ? 8192L : rotulo.StartsWith("Meia") ? 1024L
            : rotulo.StartsWith("Ala") ? 32L | 64L | 256L | 512L : rotulo.StartsWith("Lateral") ? 4L | 8L | 32L | 64L : 2048L | 4096L | 32768L | 65536L;
        return (p & grupo) != 0;
    }
}

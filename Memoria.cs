using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// Memória entre ciclos (BepInEx\TreinoVaz\memoria-focos.txt): para cada jogador guarda o foco atual,
/// a data do jogo em que começou e a soma dos atributos que ele treina nesse momento.
/// Se o foco já dura >= DiasParaAvaliar e essa soma não subiu, o foco fica bloqueado para esse jogador
/// durante DiasBloqueio e o plugin escolhe o próximo melhor. Assim aprende com o que o jogo devolve.
internal static class Memoria
{
    sealed class Reg { public string Foco = ""; public int Inicio; public int Soma; public Dictionary<string, int> Bloqueios = new(); }

    static readonly Dictionary<long, Reg> regs = new();
    static bool carregado;
    public static int Hoje;                // DayNumber da data do jogo (0 = desconhecida)
    public static int DiasParaAvaliar = 42, DiasBloqueio = 56;
    static string Arq => Carreira.Arq("memoria-focos.txt");

    static void Carregar()
    {
        if (carregado) return; carregado = true;
        try
        {
            if (!File.Exists(Arq)) return;
            foreach (var l in File.ReadAllLines(Arq, Encoding.UTF8))
            {
                var c = l.Split(';'); if (c.Length < 4 || !long.TryParse(c[0], out var id)) continue;
                var r = new Reg { Foco = c[1], Inicio = int.Parse(c[2]), Soma = int.Parse(c[3]) };
                for (int i = 4; i + 1 < c.Length; i += 2) r.Bloqueios[c[i]] = int.Parse(c[i + 1]);
                regs[id] = r;
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] memória: " + e.Message); }
    }

    public static void Salvar()
    {
        if (!carregado) return;
        try
        {
            File.WriteAllLines(Arq, regs.Select(kv => string.Join(";", new[] { kv.Key.ToString(), kv.Value.Foco, kv.Value.Inicio.ToString(), kv.Value.Soma.ToString() }
                .Concat(kv.Value.Bloqueios.SelectMany(b => new[] { b.Key, b.Value.ToString() })))), new UTF8Encoding(false));
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] memória: " + e.Message); }
    }

    public static void Esquecer() { regs.Clear(); carregado = false; }

    static int Soma(Jogador j, string foco)
    {
        var f = j.Focos.FirstOrDefault(x => string.Equals(x.Nome, foco, StringComparison.OrdinalIgnoreCase));
        if (f == null) return 0;
        return f.Atributos.Sum(n => j.Atributos.FirstOrDefault(a => string.Equals(a.Nome, n, StringComparison.OrdinalIgnoreCase))?.Valor ?? 0);
    }

    /// Chamado antes de decidir: avalia o foco atual. Devolve um texto se acabou de bloquear.
    public static string Avaliar(Jogador j)
    {
        Carregar();
        if (Hoje == 0 || j.PessoaId == 0 || string.IsNullOrWhiteSpace(j.FocoAtual)) return null;
        int soma = Soma(j, j.FocoAtual);
        if (!regs.TryGetValue(j.PessoaId, out var r) || !string.Equals(r.Foco, j.FocoAtual, StringComparison.OrdinalIgnoreCase) || Hoje < r.Inicio)
        {
            var bl = r?.Bloqueios ?? new Dictionary<string, int>();
            regs[j.PessoaId] = new Reg { Foco = j.FocoAtual, Inicio = Hoje, Soma = soma, Bloqueios = bl };
            return null;
        }
        foreach (var k in r.Bloqueios.Where(b => b.Value <= Hoje).Select(b => b.Key).ToList()) r.Bloqueios.Remove(k);
        if (Hoje - r.Inicio < DiasParaAvaliar) return null;
        if (soma > r.Soma) { r.Inicio = Hoje; r.Soma = soma; return null; }   // rendeu: reavalia daqui a N dias
        r.Bloqueios[r.Foco] = Hoje + DiasBloqueio;
        return $"foco {r.Foco} há {Hoje - r.Inicio} dias sem subir atributos ({r.Soma} → {soma}): troca";
    }

    /// v1.7.0: há quantos dias de jogo o foco atual está a ser treinado (int.MaxValue = desconhecido).
    public static int DiasNoFoco(Jogador j)
    {
        Carregar();
        if (Hoje == 0 || !regs.TryGetValue(j.PessoaId, out var r) || !string.Equals(r.Foco, j.FocoAtual, StringComparison.OrdinalIgnoreCase) || Hoje < r.Inicio) return int.MaxValue;
        return Hoje - r.Inicio;
    }

    public static bool Bloqueado(Jogador j, string foco)
    {
        Carregar();
        return regs.TryGetValue(j.PessoaId, out var r) && r.Bloqueios.TryGetValue(foco, out var ate) && ate > Hoje;
    }

    /// Depois de aplicar um foco novo.
    public static void Trocou(Jogador j, string foco)
    {
        Carregar();
        if (Hoje == 0 || j.PessoaId == 0) return;
        var bl = regs.TryGetValue(j.PessoaId, out var r) ? r.Bloqueios : new Dictionary<string, int>();
        regs[j.PessoaId] = new Reg { Foco = foco, Inicio = Hoje, Soma = Soma(j, foco), Bloqueios = bl };
    }
}

/// v1.7.0: datas por jogador (BepInEx\TreinoVaz\memoria-dias.txt), para dar tempo ao jogador de responder:
///   "intens"    = último dia em que o plugin mudou a intensidade dele;
///   "fisioMeia" = último dia em que o fisioterapeuta pediu Meia Intensidade;
///   "conversa"  = último dia em que houve conversa de treino (elogio/crítica/promoção).
internal static class MemoriaDias
{
    static readonly Dictionary<string, int> dias = new();
    static bool carregado;
    static string Arq => Carreira.Arq("memoria-dias.txt");

    static void Carregar()
    {
        if (carregado) return; carregado = true;
        try
        {
            if (!File.Exists(Arq)) return;
            foreach (var l in File.ReadAllLines(Arq, Encoding.UTF8))
            {
                var c = l.Split(';'); if (c.Length != 3 || !int.TryParse(c[2], out var d)) continue;
                dias[c[0] + ";" + c[1]] = d;
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] memória de dias: " + e.Message); }
    }

    public static void Salvar()
    {
        if (!carregado) return;
        try { File.WriteAllLines(Arq, dias.Select(kv => kv.Key + ";" + kv.Value), new UTF8Encoding(false)); }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] memória de dias: " + e.Message); }
    }

    public static void Esquecer() { dias.Clear(); carregado = false; }

    public static void Marcar(Jogador j, string chave)
    {
        Carregar();
        if (Memoria.Hoje == 0 || j.PessoaId == 0) return;
        dias[j.PessoaId + ";" + chave] = Memoria.Hoje;
    }

    /// Dias de jogo desde a última marca (int.MaxValue = nunca, ou save mais antigo que a marca).
    public static int Desde(Jogador j, string chave)
    {
        Carregar();
        if (Memoria.Hoje == 0 || j.PessoaId == 0 || !dias.TryGetValue(j.PessoaId + ";" + chave, out var d) || d > Memoria.Hoje) return int.MaxValue;
        return Memoria.Hoje - d;
    }
}

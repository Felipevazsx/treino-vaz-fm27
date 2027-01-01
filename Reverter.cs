using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TreinoVaz;

/// Reposições pontuais: BepInEx\TreinoVaz\reverter.txt com linhas "id;intensidade". Aplicadas no próximo ciclo e apagadas.
internal static class Reverter
{
    static Dictionary<long, string> mapa;
    static string Arq => Path.Combine(Plugin.Pasta, "reverter.txt");
    static void Carregar()
    {
        if (mapa != null) return;
        mapa = new();
        try { if (File.Exists(Arq)) foreach (var l in File.ReadAllLines(Arq, Encoding.UTF8)) { var c = l.Split(';'); if (c.Length >= 2 && long.TryParse(c[0], out var id)) mapa[id] = c[1].Trim(); } }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] reverter: " + e.Message); }
    }
    public static string Alvo(Jogador j) { Carregar(); return mapa.TryGetValue(j.PessoaId, out var v) ? v : null; }
    public static void Concluido() { if (mapa != null && mapa.Count > 0) { Falhas.Tentar("arrumar reverter.txt (senão repõe outra vez)", () => File.Move(Arq, Arq + ".feito", true)); mapa = new(); } }
}

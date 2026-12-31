using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// v1.16.0: relatório semanal do diretor e da equipa técnica (escrito por diretor\semanal.py). Só mostra; não mexe no jogo.
internal static class Diretor
{
    public static string Script = @"C:\FM27\FM27-Treino-Vaz\diretor\semanal.py";
    public static string Data, Aviso = "";
    public static readonly List<string> Linhas = new();
    const int Largura = 150;        // letras que cabem numa linha do painel

    public static void Esquecer() { Linhas.Clear(); Data = null; Aviso = ""; }

    public static void Ler()
    {
        try
        {
            string f = Path.Combine(Plugin.Pasta, "diretor-painel.txt");
            if (!File.Exists(f)) { Data = ""; return; }
            var l = File.ReadAllLines(f, Encoding.UTF8);
            Linhas.Clear(); Data = l.Length > 0 ? l[0].Trim() : "";
            foreach (var x in l.Skip(1))
            {
                if (x.StartsWith("#")) { if (Linhas.Count > 0) Linhas.Add(""); Linhas.Add("=== " + x.Substring(1) + " ==="); }
                else Partir(x, Linhas);
            }
            if (Linhas.Count > 0) Linhas.Insert(0, "DIRETOR, save de " + Data);
            string a = Path.Combine(Plugin.Pasta, "diretor-aviso.txt");
            Aviso = File.Exists(a) ? File.ReadAllText(a, Encoding.UTF8).Trim() : "";
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] diretor: " + e.Message); }
    }

    /// v1.29.0: plano de evolução, escrito a cada onze calculado.
    public static List<string> PlanoDeEvolucao()
    {
        var r = new List<string>(); string f = Path.Combine(Plugin.Pasta, "evolucao-painel.txt");
        try
        {
            if (!File.Exists(f)) { r.Add("Ainda sem plano: grava o jogo, que ele fica pronto em menos de um minuto."); return r; }
            var l = File.ReadAllLines(f, Encoding.UTF8);
            foreach (var x in l.Skip(1))
                if (x.StartsWith("#")) { if (r.Count > 0) r.Add(""); r.Add("=== " + x.Substring(1) + " ==="); } else Partir(x, r);
            r.Insert(0, "EVOLUCAO, dia " + l[0].Trim());
        }
        catch (Exception e) { r.Add("Plano: " + e.Message); }
        return r;
    }

    static void Partir(string s, List<string> saida)
    {
        string recuo = s.StartsWith(" ") ? "      " : "    ";
        while (s.Length > Largura)
        {
            int c = s.LastIndexOf(' ', Largura);
            if (c <= recuo.Length) c = Largura;
            saida.Add(s.Substring(0, c)); s = recuo + s.Substring(c).TrimStart();
        }
        saida.Add(s);
    }

    /// Passou o intervalo desde o último relatório? (também se voltaste a um save mais antigo ou ainda não há relatório)
    public static bool Vence(string dataSave, int dias)
    {
        static DateTime? D(string s) => DateTime.TryParseExact(s ?? "", "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var agora = D(dataSave); var ultimo = D(Data);
        if (agora == null) return false;
        return ultimo == null || agora < ultimo || (agora.Value - ultimo.Value).TotalDays >= dias;
    }
}

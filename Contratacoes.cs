using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace TreinoVaz;

/// v1.9.0: chama o leitor de saves (fora do jogo, prioridade baixa) e devolve a lista de contratações.
/// Só lê o .fm gravado; não mexe no jogo nem no save.
internal static class Contratacoes
{
    const string Raiz = @"C:\FM27\";
    public static string Python = Raiz + @"FM27-Tactics-Lab-PT-3\app\python\python.exe";
    public static string Script = Raiz + @"FM27-Treino-Vaz\contratacoes\contratar.py";
    public static bool ARodar { get; private set; }

    public static void Rodar(Action<List<string>, string> pronto)
    {
        string saida = Path.Combine(Plugin.Pasta, "contratacoes.txt");
        string saves = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sports Interactive", "Football Manager 27", "games");
        Process p;
        try
        {
            if (!File.Exists(Python) || !File.Exists(Script)) { pronto(new List<string>(), "Contratações: não achei o leitor de saves (ver [Contratacoes] na configuração)."); return; }
            var i = new ProcessStartInfo(Python) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "-X", "utf8", Script, saves, saida }) i.ArgumentList.Add(a);
            // o BepInEx liga o jogo ao dotnet dele por variáveis de ambiente; o Python não as pode herdar
            foreach (var k in i.Environment.Keys.Where(k => k.StartsWith("DOORSTOP", StringComparison.OrdinalIgnoreCase) || k.StartsWith("PYTHON", StringComparison.OrdinalIgnoreCase)).ToList()) i.Environment.Remove(k);
            p = Process.Start(i);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        }
        catch (Exception e) { pronto(new List<string>(), "Contratações: " + e.Message); return; }
        ARodar = true;
        float limite = UnityEngine.Time.unscaledTime + 180f;
        Dados.Depois(1f, Ver);

        void Ver()
        {
            bool acabou = p.HasExited;
            if (!acabou && UnityEngine.Time.unscaledTime < limite) { Dados.Depois(0.5f, Ver); return; }
            ARodar = false;
            if (!acabou) { try { p.Kill(); } catch { } pronto(new List<string>(), "Contratações: o leitor passou de 3 minutos e foi parado."); return; }
            var linhas = new List<string>();
            try { linhas = File.ReadAllLines(saida, Encoding.UTF8).ToList(); } catch { }
            string erro = p.ExitCode == 0 ? null : linhas.FirstOrDefault(l => l.StartsWith("ERRO")) ?? $"Contratações: o leitor falhou (código {p.ExitCode}).";
            p.Dispose();
            pronto(linhas, erro);
        }
    }
}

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
    public static bool DiretorARodar { get; private set; }      // o relatório do diretor corre à parte, para não prender o ESCALAR ONZE

    public sealed record Sugestao(string Secao, string Nome, string Idade, string Clube, string Posicao, string Ca, string Pa, string Oferta, string Nota, long Id);
    public static readonly List<Sugestao> Topo = new();
    public static string TopoData = "", TopoVerba = "";

    public static void Esquecer() { Topo.Clear(); TopoData = TopoVerba = ""; }

    public static void LerTopo()
    {
        try
        {
            string f = Path.Combine(Plugin.Pasta, "sugestoes-topo.txt");
            if (!File.Exists(f)) return;
            var l = File.ReadAllLines(f, Encoding.UTF8);
            var cab = l[0].Split('\t'); TopoData = cab[0]; TopoVerba = cab.Length > 1 ? cab[1] : "?";
            Topo.Clear();
            foreach (var c in l.Skip(1).Select(x => x.Split('\t')).Where(c => c.Length >= 9))
                Topo.Add(new Sugestao(c[0], c[1], c[2], c[3], c[4], c[5], c[6], c[7], c[8], c.Length > 9 && long.TryParse(c[9], out var id) ? id : 0));
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] sugestões: " + e.Message); }
    }

    public const string Aquecer = "escalacao-aquecer.txt";
    public static void Rodar(Action<List<string>, string> pronto) => Executar(Script, "contratacoes.txt", pronto);

    public static void Executar(string script, string ficheiro, Action<List<string>, string> pronto, bool diretor = false)
    {
        if (diretor ? DiretorARodar : ARodar) return;
        void Marca(bool v) { if (diretor) DiretorARodar = v; else ARodar = v; }
        string saida = Path.Combine(Plugin.Pasta, ficheiro);
        string saves = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sports Interactive", "Football Manager 27", "games");
        Process p;
        try
        {
            if (!File.Exists(Python) || !File.Exists(script)) { pronto(new List<string>(), "Contratações: não achei o leitor de saves (ver [Contratacoes] na configuração)."); return; }
            var i = new ProcessStartInfo(Python) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "-X", "utf8", script, saves, saida }) i.ArgumentList.Add(a);
            // o BepInEx liga o jogo ao dotnet dele por variáveis de ambiente; o Python não as pode herdar
            foreach (var k in i.Environment.Keys.Where(k => k.StartsWith("DOORSTOP", StringComparison.OrdinalIgnoreCase) || k.StartsWith("PYTHON", StringComparison.OrdinalIgnoreCase)).ToList()) i.Environment.Remove(k);
            p = Process.Start(i);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }      // sem aviso: só deixa de correr em prioridade baixa
        }
        catch (Exception e) { pronto(new List<string>(), "Contratações: " + e.Message); return; }
        Marca(true);
        float limite = UnityEngine.Time.unscaledTime + 180f;
        Dados.Depois(0.3f, Ver);

        void Ver()
        {
            bool acabou = p.HasExited;
            if (!acabou && UnityEngine.Time.unscaledTime < limite) { Dados.Depois(0.15f, Ver); return; }
            Marca(false);
            if (!acabou)
            {
                try { p.Kill(); } catch { }      // sem aviso: acabou sozinho entretanto
                const string tarde = "o leitor passou de 3 minutos e foi parado";
                Falhas.DoScript(ficheiro, Array.Empty<string>(), tarde); pronto(new List<string>(), "Contratações: " + tarde + "."); return;
            }
            var linhas = new List<string>();
            // escalacao-aquecer.txt nunca chega a existir: esse pedido só deixa o save lido (na 1.35.5 dava um alarme falso a cada arranque)
            bool semRelatorio = ficheiro == Aquecer;
            bool lido = semRelatorio || Falhas.Tentar("ler " + ficheiro, () => linhas = File.ReadAllLines(saida, Encoding.UTF8).ToList());
            string erro = p.ExitCode == 0 ? (lido ? null : $"Contratações: o leitor acabou, mas não consegui ler {ficheiro}.") : linhas.FirstOrDefault(l => l.StartsWith("ERRO")) ?? $"Contratações: o leitor falhou (código {p.ExitCode}).";
            Falhas.DoScript(ficheiro, linhas, erro);
            p.Dispose();
            pronto(linhas, erro);
        }
    }
}

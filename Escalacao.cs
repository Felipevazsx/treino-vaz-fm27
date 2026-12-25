using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FM.UI;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.12.0: sugestão de onze e banco para o próximo jogo (escalacao\escalar.py lê o save) e o ensaio de UMA troca na tática.
internal static class Escalacao
{
    public static string Script = @"C:\FM27\FM27-Treino-Vaz\escalacao\escalar.py";

    public sealed record Linha(string Tipo, string Lugar, string Nome, string Idade, string Ca, string Condicao, string Minutos, string Nota, long Id);
    public static readonly List<Linha> Lista = new();
    public static string Jogo = "", Data = "", Jovens = "";

    public static void Ler()
    {
        string f = Path.Combine(Plugin.Pasta, "escalacao-painel.txt");
        if (!File.Exists(f)) return;
        var l = File.ReadAllLines(f, Encoding.UTF8);
        var cab = l[0].Split('\t'); Jogo = cab[0]; Data = cab.Length > 1 ? cab[1] : "?"; Jovens = cab.Length > 2 ? cab[2] : "?";
        Lista.Clear();
        foreach (var c in l.Skip(1).Select(x => x.Split('\t')).Where(c => c.Length >= 10))
            Lista.Add(new Linha(c[0], c[2], c[3], c[4], c[5], c[6], c[7], c[8], long.TryParse(c[9], out var id) ? id : 0));
    }

    /// Ensaio (comando.txt "trocar 4 8"): pede ao jogo que troque dois lugares do onze (0 a 10) e lê a tática antes e depois.
    /// Repetir o mesmo comando desfaz a troca. Só corre por comando; o botão de aplicar o onze só existe quando isto estiver provado.
    public static void Trocar(int a, int b, Action<string> fim)
    {
        if (a == b || a < 0 || b < 0 || a > 10 || b > 10) { fim("trocar: usa dois lugares diferentes de 0 a 10"); return; }
        Leitor.Equipes(l =>
        {
            var eq = l.FirstOrDefault(x => x.Principal);
            if (eq == null) { fim("trocar: sem equipa principal"); return; }
            Tatica.Lugares(eq, (antes, _) =>
            {
                if (antes.Count != 11) { fim($"trocar: li {antes.Count} de 11 lugares, não mexi em nada"); return; }
                string q = NovoEscopo();
                Segurar(q + ".team", eq.Ref);
                LerTodos(new[] { q + ".team.Tactic" }, v =>
                {
                    try
                    {
                        var tatica = Pegar(v, q + ".team.Tactic")?.Get()?.TryCast<TacticReference>();
                        if (tatica == null) { fim("trocar: a tática não veio no formato esperado"); return; }
                        var ev = EventBase<SwapPlayersEvent>.GetPooled();
                        ev.Player1 = a; ev.Player2 = b; ev.IsInPossession = true; ev.EditSessionReference = tatica;
                        ev.SwapPosition = (uint)antes.First(x => x.Indice == b).Posicao;
                        GameSubsystems.Get<EventSubsystem>().SendEvent(ev);
                    }
                    catch (Exception e) { Plugin.Log.LogError("[Treino] trocar: " + e); fim("trocar: o jogo recusou o pedido"); return; }
                    Depois(1.5f, () => Tatica.Lugares(eq, (dep, _) =>
                    {
                        string Quem(List<Lugar> x, int i) => (x.FirstOrDefault(z => z.Indice == i)?.PessoaId ?? 0).ToString();
                        bool feita = dep.Count == 11 && Quem(antes, a) == Quem(dep, b) && Quem(antes, b) == Quem(dep, a);
                        bool resto = dep.Count == 11 && Enumerable.Range(0, 11).Where(i => i != a && i != b).All(i => Quem(antes, i) == Quem(dep, i));
                        Plugin.Log.LogInfo($"[Treino] trocar: antes [{string.Join(",", antes.Select(z => z.Indice + "=" + z.PessoaId))}] depois [{string.Join(",", dep.Select(z => z.Indice + "=" + z.PessoaId))}]");
                        fim(feita && resto ? $"trocar {a} e {b}: FEITO, os outros 9 ficaram iguais" : feita ? $"trocar {a} e {b}: feito, mas mexeu noutros lugares" : $"trocar {a} e {b}: o jogo não trocou");
                    }));
                });
            });
        });
    }
}

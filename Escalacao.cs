using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FM.GamePlugin;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.12.0: sugestão de onze e banco para o próximo jogo (escalacao\escalar.py lê o save) e, desde a v1.13.0, a escalação posta na tática.
internal static class Escalacao
{
    public static string Script = @"C:\FM27\FM27-Treino-Vaz\escalacao\escalar.py";

    public sealed record Linha(string Tipo, string Lugar, string Nome, string Idade, string Ca, string Condicao, string Minutos, string Nota, long Id);
    public static readonly List<Linha> Lista = new();
    public static string Jogo = "", Data = "", Jovens = "";

    /// Grava as posições com e sem bola de cada lugar, lidas do jogo: o save não diz bem quem defende onde (visto em 25/12/2026).
    public static void GravarLugares(Action fim) => Leitor.Equipes(l =>
    {
        var eq = l.FirstOrDefault(x => x.Principal);
        if (eq == null) { fim(); return; }
        Tatica.Lugares(eq, (x, _) =>
        {
            try
            {
                if (x.Count == 11) File.WriteAllLines(Path.Combine(Plugin.Pasta, "escalacao-lugares.txt"), x.OrderBy(z => z.Indice).Select(z => $"{z.Indice}\t{z.Posicao}\t{z.PosicaoSemBola}"));
                Plugin.Log.LogInfo("[Treino] onze, lugares: " + string.Join(", ", x.Select(z => $"{z.Indice}={Tatica.SoLugar(z.Posicao)}/{Tatica.SoLugar(z.PosicaoSemBola)}")));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Treino] onze, lugares: " + e.Message); }
            fim();
        });
    });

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

    // Formato visto no jogo em 25/12/2026 (EspiaoTatica), ao escolher um jogador na setinha ao lado do nome.
    const uint EventoEscolher = 826434931u, EventoAnular = 118u;
    const uint COpcao = 1886680684u, CEscolha = 1903577654u, CPessoa = 1886157170u, CIndiceAtual = 1635149634u, CNumero = 1883858041u, CLugar = 1414752632u;
    const uint CampoIdPessoa = 1685218662u;
    const int PorJogador = 2;

    static int enviadas, pedidos;   // confirmadas no lugar certo; todas as que saíram (para o DESFAZER)
    static Dictionary<int, long> original;
    public static bool PodeDesfazer => pedidos > 0;

    static void Enviar(TypedValue tatica, uint evento, TypedValue dado)
        => GameSubsystems.Get<GameInteropSubsystem>().SendEvent(evento, tatica.Get().TryCast<InteropReference>(), dado);

    static void Por(TypedValue tatica, int lugar, TypedValue pessoa, long id, int indiceAtual)
    {
        var quem = new Record();
        quem[CPessoa] = pessoa;
        quem[CIndiceAtual] = TypedValue.Create(indiceAtual);
        quem[CNumero] = TypedValue.Create((int)(id & 0xFFFFFF));
        quem[CLugar] = TypedValue.Create(lugar);   // dentro da escolha: fora dela o jogo assume o lugar 0 (erro da v1.13.0)
        var r = new Record();
        r[COpcao] = TypedValue.Create(PorJogador);
        r[CEscolha] = TypedValue.Create<Record>(quem);
        Enviar(tatica, EventoEscolher, TypedValue.Create<Record>(r));
    }

    /// A posição com bola do lugar bate com o rótulo da sugestão? (se a tática mudou depois do save, não mexo em nada)
    static bool MesmoLugar(string rotulo, long posicao)
    {
        long p = Tatica.SoLugar(posicao);
        long grupo = rotulo.StartsWith("Goleiro") ? 1L : rotulo.StartsWith("Zagueiro") ? 16L : rotulo.StartsWith("Volante") ? 128L
            : rotulo.StartsWith("Atacante") ? 16384L : rotulo.StartsWith("Meia ofensivo") ? 8192L : rotulo.StartsWith("Meia") ? 1024L
            : rotulo.StartsWith("Ala") ? 256L | 512L : rotulo.StartsWith("Lateral") ? 4L | 8L | 32L | 64L : 2048L | 4096L | 32768L | 65536L;
        return (p & grupo) != 0;
    }

    static string Nome(long id) => Lista.FirstOrDefault(x => x.Id == id)?.Nome ?? id.ToString();

    /// Põe na tática o onze sugerido, um lugar de cada vez, e confirma cada um lendo a tática outra vez. Para no primeiro que falhar.
    public static void Aplicar(Action<string> passo, Action<string> fim)
    {
        var onze = Lista.Where(x => x.Tipo == "ONZE").ToList();
        if (onze.Count != 11 || onze.Any(x => x.Id == 0) || onze.Select(x => x.Id).Distinct().Count() != 11) { fim("Onze: a sugestão está incompleta, não mexi na equipa."); return; }
        Semana.LerHoje(d =>
        {
            if (d == null || d.Value.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) != Data)
            { fim($"Onze: o save é de {Data} e o jogo vai em {d:dd/MM/yyyy}. Grava o jogo e clica outra vez. Não mexi na equipa."); return; }
            Leitor.Equipes(l =>
            {
                var eq = l.FirstOrDefault(x => x.Principal);
                if (eq == null) { fim("Onze: sem equipa principal."); return; }
                string e = NovoEscopo();
                for (int i = 0; i < l.Count; i++) Segurar($"{e}.T{i}.team", l[i].Ref);
                var cam = l.Select((_, i) => $"{e}.T{i}.team.PlayersAvailableForTraining").ToList();
                LerTodos(cam, v =>
                {
                    var pessoas = new Dictionary<long, TypedValue>();
                    foreach (var p in cam.SelectMany(c => Linhas(Pegar(v, c)))) if (RefCampo(p, CampoIdPessoa) is long n) pessoas[n] = p;
                    Tatica.Selecao(eq, 23, (tatica, sel) =>
                    {
                        foreach (var x in sel) pessoas[x.Id] = x.Pessoa;
                        var agora = sel.ToDictionary(x => x.Indice, x => x.Id);
                        Plugin.Log.LogInfo("[Treino] onze antes: " + string.Join(", ", sel.Select(x => $"{x.Indice}={x.Id}@{x.Posicao}")));
                        if (tatica == null || Enumerable.Range(0, 11).Any(i => !agora.ContainsKey(i))) { fim("Onze: não consegui ler os 11 lugares da tática, não mexi na equipa. Abre o ecrã da tática e confirma que ninguém falta."); return; }
                        var errado = Enumerable.Range(0, 11).Where(i => !MesmoLugar(onze[i].Lugar, sel.First(x => x.Indice == i).Posicao)).ToList();
                        if (errado.Count > 0) { fim("Onze: a tática do jogo não é a do save (" + string.Join(", ", errado.Select(i => onze[i].Lugar)) + "). Grava e clica outra vez. Não mexi na equipa."); return; }
                        var falta = onze.Where(x => !pessoas.ContainsKey(x.Id)).ToList();
                        if (falta.Count > 0) { fim("Onze: não encontrei no jogo " + string.Join(", ", falta.Select(x => x.Nome)) + ". Não mexi na equipa."); return; }
                        original = Enumerable.Range(0, 11).ToDictionary(i => i, i => agora[i]); enviadas = pedidos = 0;
                        Lugar_(0);

                        void Lugar_(int k)
                        {
                            while (k < 11 && agora[k] == onze[k].Id) k++;
                            if (k == 11) { fim(enviadas == 0 ? "Onze: a equipa já era a sugerida, não mudei nada." : $"ONZE NA TÁTICA: {enviadas} mudanças, os 11 lugares confirmados. Confere o banco."); return; }
                            passo($"Onze: a pôr {onze[k].Nome} ({k + 1} de 11)...");
                            int onde = agora.Where(x => x.Value == onze[k].Id).Select(x => x.Key).DefaultIfEmpty(-1).First();
                            try { pedidos++; Por(tatica, k, pessoas[onze[k].Id], onze[k].Id, onde); }
                            catch (Exception ex) { Plugin.Log.LogError("[Treino] onze: " + ex); fim("Onze: o jogo recusou o pedido. " + Feitas()); return; }
                            Confirmar(k, 0);
                        }
                        void Confirmar(int k, int vez) => Depois(0.4f, () => Tatica.Selecao(eq, 23, (_, s2) =>
                        {
                            var novo = s2.ToDictionary(x => x.Indice, x => x.Id);
                            if (novo.TryGetValue(k, out var q) && q == onze[k].Id) { enviadas++; agora = novo; if (Enumerable.Range(0, 11).All(novo.ContainsKey)) { Lugar_(k + 1); return; } }
                            else if (vez < 2) { Confirmar(k, vez + 1); return; }
                            Plugin.Log.LogWarning("[Treino] onze parou: " + string.Join(", ", s2.Select(x => $"{x.Indice}={x.Id}")));
                            fim($"Onze: o jogo não pôs {onze[k].Nome} em {onze[k].Lugar}. " + Feitas());
                        }));
                        string Feitas() => "Carrega em DESFAZER ONZE para voltar à equipa de antes.";
                    });
                });
            });
        });
    }

    /// Usa o Anular do próprio jogo, uma vez por mudança feita, e confirma que o onze voltou ao que era.
    public static void Desfazer(Action<string> fim)
    {
        if (pedidos == 0) { fim("Não há mudanças minhas para desfazer."); return; }
        Leitor.Equipes(l =>
        {
            var eq = l.FirstOrDefault(x => x.Principal);
            if (eq == null) { fim("Onze: sem equipa principal."); return; }
            Tatica.Referencia(eq, t =>
            {
                if (t == null) { fim("Onze: o jogo não entregou a tática."); return; }
                int faltam = pedidos; pedidos = 0;
                Ver();
                // lê antes de cada Anular: para assim que o onze for o de antes
                void Ver() => Tatica.Selecao(eq, 11, (_, s) =>
                {
                    if (original != null && original.All(o => s.Any(x => x.Indice == o.Key && x.Id == o.Value))) { fim("Desfeito: o onze voltou ao que era."); return; }
                    if (faltam-- == 0) { fim("Desfiz as minhas mudanças, mas o onze não ficou igual ao de antes. Confere no ecrã da tática."); return; }
                    try { Enviar(t, EventoAnular, TypedValue.Create(true)); } catch (Exception e) { Plugin.Log.LogError("[Treino] desfazer: " + e); }
                    Depois(0.4f, Ver);
                });
            });
        });
    }
}

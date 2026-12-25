using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.15.0: instruções ao adversário. O escalar.py dá as notas por jogador (escalacao-adversario.txt); aqui leio o onze previsto na tela
/// "Adversário", escolho e escrevo. O jogo não usa eventos nesta tela: cada caixa escreve direto em Tactic.OppositionPlayer*,
/// com o lugar (teamselectionindex) e a posição (positionmask) da linha no contexto.
internal static class Adversario
{
    const uint CampoIdPessoa = 1685218662u;
    const int MaxPressao = 4, MaxMarcacao = 2;
    static readonly string[] Campos = { "OppositionPlayerMarking", "OppositionPlayerPressingTrigger", "OppositionPlayerTackling", "OppositionPlayerShowOnToFoot" };
    static readonly string[] Titulos = { "marcação", "pressão", "desarme", "pé" };
    // ordem das opções vista no jogo em 25/12/2026: -, Nunca, Sempre | -, Nunca, Sempre | -, Normal, Suave, Duro | -, Esquerdo, Direito, Mais Fraco
    const int Marcar = 0, Pressionar = 1, Desarmar = 2, Pe = 3, Sempre = 2, Suave = 2, MaisFraco = 3;
    static readonly int[] Tamanho = { 3, 3, 4, 4 };

    sealed record Rival(string Nome, bool Pe, double Pressao, double Marca, bool Suave);
    sealed class LinhaRival
    {
        public string Escopo; public long Id, Posicao; public string Nome;
        public readonly TypedValue[] Valor = new TypedValue[4];
        public readonly List<(long Numero, string Texto)>[] Opcoes = new List<(long, string)>[4];
    }

    static readonly List<(long Id, int Campo, TypedValue Antes)> feitas = new();
    public static bool PodeDesfazer => feitas.Count > 0;

    static (string Jogo, Dictionary<long, Rival> Quem) Regras()
    {
        string f = Path.Combine(Plugin.Pasta, "escalacao-adversario.txt");
        var q = new Dictionary<long, Rival>();
        if (!File.Exists(f)) return (null, q);
        var l = File.ReadAllLines(f, Encoding.UTF8);
        double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 0;
        foreach (var c in l.Skip(1).Select(x => x.Split('\t')).Where(c => c.Length >= 6))
            if (long.TryParse(c[0], out var id)) q[id] = new Rival(c[1], c[2] == "1", N(c[3]), N(c[4]), c[5] == "1");
        return (l.Length > 0 ? l[0].Split('\t')[0] : null, q);
    }

    /// Todos os números e textos dentro de um valor, sem depender do formato exato da lista de opções.
    static void Juntar(TypedValue v, List<long> numeros, List<string> textos, int prof = 0)
    {
        if (v == null || v.IsNull || prof > 4) return;
        var rec = ComoRegistro(v);
        if (rec != null) { var e = rec.GetEnumerator(); while (e.MoveNext()) Juntar(e.Current.Value, numeros, textos, prof + 1); return; }
        if (ComoLista(v) != null) { foreach (var x in Linhas(v)) Juntar(x, numeros, textos, prof + 1); return; }
        string t = Texto(v);
        if (t == null || t is "True" or "False") return;
        if (Numero(v) is long n) numeros.Add(n); else if (t.Trim().Length > 0) textos.Add(LimparNome(t));
    }

    /// Lê as linhas do onze previsto, sempre num contexto novo.
    static void LerLinhas(TypedValue tatica, Action<List<LinhaRival>, string> pronto)
    {
        string e = NovoEscopo();
        Segurar(e + ".T", tatica); Segurar(e + ".tactic", tatica); Segurar(e + ".tableselection", TypedValue.Create(0));
        LerTodos(new[] { e + ".T.NextOppositionInstructions" }, a =>
        {
            var instr = Pegar(a, e + ".T.NextOppositionInstructions");
            if (instr == null) { pronto(null, "o jogo não entregou as instruções ao adversário"); return; }
            Segurar(e + ".O", instr);
            LerTodos(new[] { e + ".O.OppositionPredictedLineupInstructions" }, b =>
            {
                var linhas = Linhas(Pegar(b, e + ".O.OppositionPredictedLineupInstructions"));
                Plugin.Log.LogInfo($"[Treino] adversário: {linhas.Count} linhas; primeira = {(linhas.Count > 0 ? Descrever(linhas[0]) : "∅")}");
                if (linhas.Count == 0) { pronto(null, "sem onze previsto"); return; }
                var cam = new List<string>();
                for (int i = 0; i < linhas.Count; i++)
                {
                    Segurar($"{e}.L{i}.linha", linhas[i]);
                    foreach (var c in new[] { "Index", "Position", "player", "name" }) cam.Add($"{e}.L{i}.linha.{c}");
                }
                LerTodos(cam, v =>
                {
                    var r = new List<LinhaRival>(); var ler = new List<string>();
                    for (int i = 0; i < linhas.Count; i++)
                    {
                        string s = $"{e}.L{i}";
                        TypedValue C(string n) => Pegar(v, $"{s}.linha.{n}") ?? CampoN(linhas[i], n);
                        long? indice = Numero(C("Index")), pos = Numero(C("Position")), id = RefCampo(C("player"), CampoIdPessoa) ?? RefCampo(linhas[i], CampoIdPessoa);
                        if (i == 0) Plugin.Log.LogInfo($"[Treino] adversário, 1ª linha: índice={Descrever(C("Index"))} posição={Descrever(C("Position"))} jogador={id}");
                        if (indice is not long k || pos is not long p || id is not long q) continue;
                        foreach (var n in new[] { "teamselectionindex", "TeamSelectionIndex" }) Segurar($"{s}.{n}", C("Index"), 60f);
                        foreach (var n in new[] { "positionmask", "PositionMask" }) Segurar($"{s}.{n}", C("Position"), 60f);
                        Segurar(s + ".tableselection", TypedValue.Create(0), 60f);
                        Segurar(s + ".T", tatica, 60f);
                        r.Add(new LinhaRival { Escopo = s, Id = q, Posicao = p, Nome = LimparNome(Texto(C("name"))) });
                        foreach (var c in Campos) { ler.Add($"{s}.T.{c}"); ler.Add($"{s}.T.{c}Options"); }
                    }
                    if (r.Count == 0) { pronto(null, "não percebi as linhas do onze previsto"); return; }
                    LerTodos(ler, w =>
                    {
                        foreach (var x in r)
                            for (int c = 0; c < 4; c++)
                            {
                                x.Valor[c] = Pegar(w, $"{x.Escopo}.T.{Campos[c]}");
                                x.Opcoes[c] = Linhas(Pegar(w, $"{x.Escopo}.T.{Campos[c]}Options")).Select(o =>
                                {
                                    var n = new List<long>(); var t = new List<string>(); Juntar(o, n, t);
                                    return (n.Count > 0 ? n[0] : -1L, t.FirstOrDefault() ?? "");
                                }).ToList();
                            }
                        pronto(r, null);
                    });
                });
            });
        });
    }

    static void Relatar(List<LinhaRival> l, Dictionary<long, Rival> q)
    {
        var s = new StringBuilder();
        foreach (var x in l)
            s.AppendLine($"{x.Id} {(q.TryGetValue(x.Id, out var r) ? r.Nome : x.Nome)} pos {x.Posicao}: " + string.Join("; ", Enumerable.Range(0, 4).Select(c =>
                $"{Titulos[c]}={Descrever(x.Valor[c])} [{string.Join(", ", x.Opcoes[c].Select(o => $"{o.Numero}:{o.Texto}"))}]")));
        File.WriteAllText(Path.Combine(Plugin.Pasta, "adversario-lido.txt"), s.ToString(), Encoding.UTF8);
    }

    /// Só lê e grava adversario-lido.txt (comando "adversario ler").
    public static void SoLer(TypedValue tatica, Action<string> fim) => LerLinhas(tatica, (l, erro) =>
    {
        if (l == null) { fim("Adversário: " + erro); return; }
        Relatar(l, Regras().Quem); fim($"Adversário: li {l.Count} jogadores do onze previsto.");
    });

    /// Preenche só as caixas que estão em "-": o que já tiveres posto à mão fica. Escreve uma primeiro e só segue se o jogo a aceitar.
    public static void Aplicar(TypedValue tatica, Action<string> passo, Action<string> fim)
    {
        var (jogo, quem) = Regras();
        if (quem.Count == 0 || jogo != Escalacao.Jogo) { fim("ADVERSÁRIO: sem dados deste adversário no save, não dei instruções."); return; }
        passo("Adversário: a ler o onze previsto...");
        LerLinhas(tatica, (l, erro) =>
        {
            if (l == null) { fim($"ADVERSÁRIO: {erro}, não dei instruções."); return; }
            Relatar(l, quem);
            var vistos = l.Where(x => quem.ContainsKey(x.Id)).ToList();
            if (vistos.Count < 9) { fim($"ADVERSÁRIO: só reconheci {vistos.Count} de {l.Count} jogadores do onze previsto, não dei instruções."); return; }
            var fila = new List<(LinhaRival X, int C, int O)>();
            long Lugar(LinhaRival x) => Tatica.SoLugar(x.Posicao);
            foreach (var x in vistos.Where(x => (Lugar(x) & (1L | 16L | 128L)) != 0 && quem[x.Id].Pressao > 0).OrderByDescending(x => quem[x.Id].Pressao).Take(MaxPressao)) fila.Add((x, Pressionar, Sempre));
            foreach (var x in vistos.Where(x => Lugar(x) >= 1024L && quem[x.Id].Marca > 0).OrderByDescending(x => quem[x.Id].Marca).Take(MaxMarcacao)) fila.Add((x, Marcar, Sempre));
            foreach (var x in vistos) { if (quem[x.Id].Pe) fila.Add((x, Pe, MaisFraco)); if (quem[x.Id].Suave) fila.Add((x, Desarmar, Suave)); }

            var opcoesMas = fila.Where(f => f.X.Opcoes[f.C].Count != Tamanho[f.C] || Numero(f.X.Valor[f.C]) == null).ToList();
            if (opcoesMas.Count > 0)
            {
                var m = opcoesMas[0]; Plugin.Log.LogWarning($"[Treino] adversário: formato inesperado em {Titulos[m.C]}: valor {Descrever(m.X.Valor[m.C])}, {m.X.Opcoes[m.C].Count} opções");
                fim("ADVERSÁRIO: não reconheci as opções do jogo, não dei instruções."); return;
            }
            long Codigo(LinhaRival x, int c, int o)
            {
                var n = x.Opcoes[c].Select(y => y.Numero).ToList();
                return n.All(y => y >= 0) && n.Distinct().Count() == n.Count ? n[o] : o;   // sem número próprio, vale a ordem da lista
            }
            int minhas = fila.Count;
            fila = fila.Where(f => Numero(f.X.Valor[f.C]) == Codigo(f.X, f.C, 0)).ToList();
            int ja = minhas - fila.Count;
            if (fila.Count == 0) { fim($"ADVERSÁRIO: as {ja} instruções já estavam dadas."); return; }
            feitas.Clear();

            bool Escrever((LinhaRival X, int C, int O) f)
            {
                try
                {
                    Segurar($"{f.X.Escopo}.T.{Campos[f.C]}", TypedValue.Create((int)Codigo(f.X, f.C, f.O)), 60f);
                    feitas.Add((f.X.Id, f.C, f.X.Valor[f.C])); return true;
                }
                catch (Exception e) { Plugin.Log.LogError("[Treino] adversário: " + e); return false; }
            }
            // a releitura abre um contexto novo, para ler o que o jogo guardou e não o que eu acabei de escrever no meu
            void Conferir(List<(LinhaRival X, int C, int O)> q, int vez, Action<List<(LinhaRival X, int C, int O)>> depois) => Depois(0.4f, () => LerLinhas(tatica, (n, _) =>
            {
                var mal = q.Where(f => n == null || Numero(n.FirstOrDefault(y => y.Id == f.X.Id)?.Valor[f.C]) != Codigo(f.X, f.C, f.O)).ToList();
                if (mal.Count > 0 && vez < 2) { Conferir(q, vez + 1, depois); return; }
                if (n != null) Relatar(n, quem);
                depois(mal);
            }));

            passo("Adversário: a experimentar a primeira instrução...");
            if (!Escrever(fila[0])) { fim("ADVERSÁRIO: o jogo recusou a instrução."); return; }
            Conferir(fila.Take(1).ToList(), 0, mal =>
            {
                if (mal.Count > 0) { feitas.Clear(); fim("ADVERSÁRIO: o jogo não guardou a instrução, não dei mais nenhuma. Fica registado para eu corrigir."); return; }
                passo($"Adversário: a pôr {fila.Count} instruções...");
                foreach (var f in fila.Skip(1)) if (!Escrever(f)) break;
                Conferir(fila, 0, mal2 =>
                {
                    foreach (var m in mal2) Plugin.Log.LogWarning($"[Treino] adversário: não ficou {Titulos[m.C]} em {quem[m.X.Id].Nome}");
                    string Nomes(int c) => string.Join(", ", fila.Except(mal2).Where(f => f.C == c).Select(f => quem[f.X.Id].Nome));
                    int pes = fila.Except(mal2).Count(f => f.C == Pe);
                    var p = new List<string>();
                    if (Nomes(Pressionar) != "") p.Add("pressão em " + Nomes(Pressionar));
                    if (Nomes(Marcar) != "") p.Add("marcação em " + Nomes(Marcar));
                    if (pes > 0) p.Add($"pé mais fraco em {pes}");
                    if (Nomes(Desarmar) != "") p.Add("desarme suave em " + Nomes(Desarmar));
                    fim($"ADVERSÁRIO: {fila.Count - mal2.Count} instruções confirmadas ({string.Join("; ", p)})" + (mal2.Count > 0 ? $", {mal2.Count} não ficaram" : "") + (ja > 0 ? $"; {ja} já tinham valor" : "") + ".");
                });
            });
        });
    }

    /// Devolve cada caixa que eu preenchi ao valor que tinha e confirma.
    public static void Desfazer(TypedValue tatica, Action<string> fim) => LerLinhas(tatica, (l, erro) =>
    {
        if (l == null) { fim("Instruções ao adversário: " + erro + ", usa Limpar Instruções no jogo."); return; }
        var q = feitas.Where(f => l.Any(x => x.Id == f.Id)).ToList(); feitas.Clear();
        foreach (var (id, c, antes) in q)
            try { Segurar($"{l.First(x => x.Id == id).Escopo}.T.{Campos[c]}", antes, 60f); }
            catch (Exception e) { Plugin.Log.LogWarning("[Treino] adversário, desfazer: " + e.Message); }
        Depois(0.8f, () => LerLinhas(tatica, (n, _) =>
        {
            int mal = q.Count(f => n == null || Numero(n.FirstOrDefault(x => x.Id == f.Id)?.Valor[f.Campo]) != Numero(f.Antes));
            fim(mal == 0 ? "Instruções ao adversário retiradas." : $"{mal} instruções ao adversário não saíram: usa Limpar Instruções no jogo.");
        }));
    });
}

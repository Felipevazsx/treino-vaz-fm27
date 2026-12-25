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
        public string Escopo; public TypedValue Bruta; public long Id, Posicao; public string Nome;
        public readonly TypedValue[] Valor = new TypedValue[4];
        public readonly List<(long Numero, string Texto, TypedValue Opcao)>[] Opcoes = new List<(long, string, TypedValue)>[4];
    }

    static readonly List<(long Id, int Campo)> feitas = new();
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
    static void Juntar(TypedValue v, List<TypedValue> numeros, List<string> textos, int prof = 0)
    {
        if (v == null || v.IsNull || prof > 4) return;
        var rec = ComoRegistro(v);
        if (rec != null) { var e = rec.GetEnumerator(); while (e.MoveNext()) Juntar(e.Current.Value, numeros, textos, prof + 1); return; }
        if (ComoLista(v) != null) { foreach (var x in Linhas(v)) Juntar(x, numeros, textos, prof + 1); return; }
        string t = Texto(v);
        if (t == null || t is "True" or "False") return;
        if (Numero(v) is long) numeros.Add(TypedValue.CreateCopyFrom(v)); else if (t.Trim().Length > 0) textos.Add(LimparNome(t));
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
                    foreach (var c in Campos.Concat(new[] { "Index", "Position", "player", "name" })) cam.Add($"{e}.L{i}.linha.{c}");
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
                        Segurar(s + ".T", tatica, 60f); Segurar(s + ".tactic", tatica, 60f); Segurar(s + ".binding", linhas[i], 60f);
                        var nova = new LinhaRival { Escopo = s, Bruta = linhas[i], Id = q, Posicao = p, Nome = LimparNome(Texto(C("name"))) };
                        // o valor atual está na própria linha; em Tactic.* o jogo só aceita escrever (lido, vem vazio: visto na v1.15.0)
                        for (int c = 0; c < 4; c++) { nova.Valor[c] = C(Campos[c]); ler.Add($"{s}.T.{Campos[c]}Options"); }
                        r.Add(nova);
                    }
                    if (r.Count == 0) { pronto(null, "não percebi as linhas do onze previsto"); return; }
                    LerTodos(ler, w =>
                    {
                        foreach (var x in r)
                            for (int c = 0; c < 4; c++)
                            {
                                x.Opcoes[c] = Linhas(Pegar(w, $"{x.Escopo}.T.{Campos[c]}Options")).Select(o =>
                                {
                                    var n = new List<TypedValue>(); var t = new List<string>(); Juntar(o, n, t);
                                    return (n.Count > 0 ? Numero(n[0]) ?? -1L : -1L, t.FirstOrDefault() ?? "", AcharOpcao(o));
                                }).ToList();
                            }
                        pronto(r, null);
                    });
                });
            });
        });
    }

    const uint COpcao = 1886680684u, CNomeOpcao = 1903577654u;
    const int Formas = 3;
    static int forma = -1;      // a que o jogo aceitou

    /// O registo {número, nome} dentro de uma linha da lista de opções: é ele, inteiro, que o jogo guarda ao clicar (visto em 25/12/2026).
    static TypedValue AcharOpcao(TypedValue v, int prof = 0)
    {
        var rec = ComoRegistro(v);
        if (rec == null || prof > 4) return null;
        if (Campo(v, COpcao) != null) return TypedValue.CreateCopyFrom(v);
        var e = rec.GetEnumerator();
        while (e.MoveNext()) if (AcharOpcao(e.Current.Value, prof + 1) is TypedValue r) return r;
        return null;
    }

    static TypedValue Montar(LinhaRival x, int c, int opcao)
    {
        var r = new Record();
        r[COpcao] = TypedValue.Create(opcao);
        r[CNomeOpcao] = TypedValue.Create(x.Opcoes[c][opcao].Texto);
        return TypedValue.Create<Record>(r);
    }

    /// Abre o canal da caixa e escreve nele. O jogo só recebe o valor com o canal aberto, por isso escuto antes e escrevo a seguir.
    /// Formas: 0 = a própria opção da lista; 1 = a opção montada por mim, pelo caminho "tactic" que a tela usa; 2 = igual, noutro contexto e com a linha como seleção.
    static void Escrever(LinhaRival x, int c, int opcao, int f)
    {
        string s = x.Escopo, cam = f == 1 ? $"{s}.tactic.{Campos[c].ToLowerInvariant()}" : $"{s}.T.{Campos[c]}";
        try
        {
            if (f == 2) Segurar(s + ".selectedobjectlist", x.Bruta, 60f);
            Escutar(cam, _ => { }, 12f);
            Depois(0.15f, () =>
            {
                try { Segurar(cam, f == 0 && x.Opcoes[c][opcao].Opcao != null ? x.Opcoes[c][opcao].Opcao : Montar(x, c, opcao), 60f); }
                catch (Exception e) { Plugin.Log.LogError("[Treino] adversário: " + e); }
            });
        }
        catch (Exception e) { Plugin.Log.LogError("[Treino] adversário: " + e); }
    }

    /// Uma de cada vez: se chegarem várias no mesmo instante, o jogo só aceita a primeira (visto em 25/12/2026).
    static void EscreverTodas(List<(LinhaRival X, int C, int O)> q, int f, float espaco, Action depois, int i = 0)
    {
        if (i >= q.Count) { depois(); return; }
        Escrever(q[i].X, q[i].C, q[i].O, f);
        Depois(espaco, () => EscreverTodas(q, f, espaco, depois, i + 1));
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

            var opcoesMas = fila.Where(f => f.X.Opcoes[f.C].Count != Tamanho[f.C] || f.X.Opcoes[f.C].Where((o, i) => o.Numero != i).Any() || Numero(f.X.Valor[f.C]) == null).ToList();
            if (opcoesMas.Count > 0)
            {
                var m = opcoesMas[0]; Plugin.Log.LogWarning($"[Treino] adversário: formato inesperado em {Titulos[m.C]}: valor {Descrever(m.X.Valor[m.C])}, {m.X.Opcoes[m.C].Count} opções");
                fim("ADVERSÁRIO: não reconheci as opções do jogo, não dei instruções."); return;
            }
            int minhas = fila.Count;
            fila = fila.Where(f => Numero(f.X.Valor[f.C]) == f.X.Opcoes[f.C][0].Numero).ToList();
            int ja = minhas - fila.Count;
            if (fila.Count == 0) { fim($"ADVERSÁRIO: as {ja} instruções já estavam dadas."); return; }
            List<LinhaRival> ultima = null;

            // a releitura abre um contexto novo, para ler o que o jogo guardou e não o que eu acabei de escrever no meu
            void Conferir(List<(LinhaRival X, int C, int O)> q, int vez, Action<List<(LinhaRival X, int C, int O)>> depois) => Depois(0.6f, () => LerLinhas(tatica, (n, _) =>
            {
                var mal = q.Where(f => n == null || Numero(n.FirstOrDefault(y => y.Id == f.X.Id)?.Valor[f.C]) != f.X.Opcoes[f.C][f.O].Numero).ToList();
                if (mal.Count > 0 && vez < 2) { Conferir(q, vez + 1, depois); return; }
                if (n != null) { ultima = n; Relatar(n, quem); }
                depois(mal);
            }));

            passo("Adversário: a experimentar a primeira instrução...");
            int primeira = forma >= 0 ? forma : 2, tentadas = 0;      // a 2 foi a que o jogo aceitou
            Experimentar(primeira);

            void Experimentar(int f) { Escrever(fila[0].X, fila[0].C, fila[0].O, f); Conferir(fila.Take(1).ToList(), 1, mal =>
            {
                Plugin.Log.LogInfo($"[Treino] adversário: forma de escrita {f} {(mal.Count == 0 ? "certa" : "não serve")}");
                // se mexeu noutra caixa que não a pedida, paro logo
                var fora = ultima == null ? null : ultima.SelectMany(y => Enumerable.Range(0, 4).Where(c => (y.Id != fila[0].X.Id || c != fila[0].C)
                    && l.FirstOrDefault(z => z.Id == y.Id) is LinhaRival z0 && Numero(z0.Valor[c]) != Numero(y.Valor[c])).Select(c => $"{Titulos[c]} de {quem.GetValueOrDefault(y.Id)?.Nome}")).FirstOrDefault();
                if (fora != null) { forma = -1; fim($"ADVERSÁRIO: o jogo mudou {fora} em vez do que pedi. Parei: usa Limpar Instruções no jogo."); return; }
                if (mal.Count > 0 && ++tentadas < Formas) { Experimentar((f + 1) % Formas); return; }
                if (mal.Count > 0) { forma = -1; fim("ADVERSÁRIO: o jogo não guardou a instrução, não dei mais nenhuma. Fica registado para eu corrigir."); return; }
                passo($"Adversário: a pôr {fila.Count} instruções...");
                forma = f; feitas.AddRange(fila.Select(z => (z.X.Id, z.C)).Where(z => !feitas.Contains(z)));
                Ronda(fila.Skip(1).ToList(), 0);

                // o que não ficou volta a ser escrito, mais devagar, num contexto novo
                void Ronda(List<(LinhaRival X, int C, int O)> q, int n) => EscreverTodas(q, f, n == 0 ? .35f : 1f, () => Conferir(fila, 1, mal2 =>
                {
                    if (mal2.Count > 0 && n < 2 && ultima != null)
                    {
                        passo($"Adversário: a repetir {mal2.Count} instruções...");
                        Ronda(mal2.Select(m => (ultima.FirstOrDefault(y => y.Id == m.X.Id) ?? m.X, m.C, m.O)).ToList(), n + 1); return;
                    }
                    foreach (var m in mal2) Plugin.Log.LogWarning($"[Treino] adversário: não ficou {Titulos[m.C]} em {quem[m.X.Id].Nome}");
                    string Nomes(int c) => string.Join(", ", fila.Except(mal2).Where(f => f.C == c).Select(f => quem[f.X.Id].Nome));
                    int pes = fila.Except(mal2).Count(f => f.C == Pe);
                    var p = new List<string>();
                    if (Nomes(Pressionar) != "") p.Add("pressão em " + Nomes(Pressionar));
                    if (Nomes(Marcar) != "") p.Add("marcação em " + Nomes(Marcar));
                    if (pes > 0) p.Add($"pé mais fraco em {pes}");
                    if (Nomes(Desarmar) != "") p.Add("desarme suave em " + Nomes(Desarmar));
                    fim($"ADVERSÁRIO: {fila.Count - mal2.Count} instruções confirmadas ({string.Join("; ", p)})" + (mal2.Count > 0 ? $", {mal2.Count} não ficaram" : "") + (ja > 0 ? $"; {ja} já tinham valor" : "") + ".");
                }));
            }); }
        });
    }

    /// Devolve cada caixa que eu preenchi ao valor que tinha e confirma.
    public static void Desfazer(TypedValue tatica, Action<string> fim) => LerLinhas(tatica, (l, erro) =>
    {
        if (l == null) { fim("Instruções ao adversário: " + erro + ", usa Limpar Instruções no jogo."); return; }
        var q = feitas.Where(f => l.Any(x => x.Id == f.Id)).ToList(); feitas.Clear();
        EscreverTodas(q.Select(z => (l.First(x => x.Id == z.Id), z.Campo, 0)).ToList(), forma >= 0 ? forma : 2, .35f, () => Depois(0.8f, () => LerLinhas(tatica, (n, _) =>
        {
            int mal = q.Count(f => n == null || Numero(n.FirstOrDefault(x => x.Id == f.Id)?.Valor[f.Campo]) != 0);
            fim(mal == 0 ? "Instruções ao adversário retiradas." : $"{mal} instruções ao adversário não saíram: usa Limpar Instruções no jogo.");
        })));
    });
}

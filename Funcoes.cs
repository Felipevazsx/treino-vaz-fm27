using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.5.0 — DIAGNÓSTICO de funções/posições de treino (só LEITURA, não grava nada no save).
/// Objetivo: descobrir como o jogo expõe, para QUALQUER função/posição possível de um jogador,
///  (a) os atributos Chave/Preferível dessa função e (b) a adequação à posição nova.
/// Comando: BepInEx\TreinoVaz\comando.txt com "funcoes". Saída: funcoes-diag.txt.
internal static class Funcoes
{
    const uint ListaDeFuncoes = 876950356u, IdDaFuncao = 1886680684u, LinhaDaOpcao = 1383036740u;
    static readonly string[] ListasAtributos = { "AttributesTechnical", "AttributesSetPieces", "AttributesMental", "AttributesPhysical", "AttributesGoalkeeping" };
    static readonly string[] Sondas =
    {
        "NewPositionSuitability", "NewPositionSuitabilityString", "PositionAptitudeList", "AptitudeList", "PositionAvailableRoles",
        "KeyAttributesForRole", "RoleSuitabilityScore", "PositionAbilityTooltip", "PossibleTrainingPositions",
        "PlayerTraining.TrainingPosition.NewPositionSuitability", "PlayerTraining.TrainingPosition.NewPositionSuitabilityString",
        "PlayerTraining.TrainingPosition.NewPosition", "PlayerTraining.TrainingPosition.NewPositionAndRole",
        "PlayerTraining.TrainingPosition.TargetRole", "PlayerTraining.PossibleTrainingPositions", "PositionCombinedString",
    };

    public static void Diagnosticar(Equipe eq, int maxJogadores, Action<string> fim)
    {
        var sb = new StringBuilder();
        Equipa = eq.Ref; Humano = Leitor.Humano;
        string q = NovoEscopo();
        Segurar(q + ".team", eq.Ref);
        LerTodos(new[] { q + ".team.AssistantManagerOrBestCoach" }, jj => { Juiz = Pegar(jj, q + ".team.AssistantManagerOrBestCoach"); Seguir(); });
        void Seguir() => Leitor.Jogadores(eq, jogs =>
        {
            Humano = Leitor.Humano;
            // um GR, um defesa, um médio e um avançado, se houver
            var escolhidos = new List<Jogador>();
            foreach (var g in new[] { Grupo.Gr, Grupo.Defesa, Grupo.Meio, Grupo.Ataque })
            {
                var j = jogs.FirstOrDefault(x => Catalogo.GrupoDe(x.MelhorPosicao, x.Posicao) == g && !escolhidos.Contains(x));
                if (j != null) escolhidos.Add(j);
            }
            foreach (var j in jogs) if (escolhidos.Count < maxJogadores && !escolhidos.Contains(j)) escolhidos.Add(j);
            Proximo(0);

            void Proximo(int n)
            {
                if (n >= escolhidos.Count)
                {
                    string arq = Path.Combine(Plugin.Pasta, "funcoes-diag.txt");
                    File.WriteAllText(arq, sb.ToString(), new UTF8Encoding(false));
                    fim("diagnóstico de funções gravado em " + arq);
                    return;
                }
                var j = escolhidos[n];
                sb.AppendLine($"=== {j.Nome} | {j.Idade} anos | posições: {j.Posicao} | máscara melhor posição {j.MelhorPosicao} | treino atual: {j.FuncaoTreino} | alvo: {j.FuncaoAlvo}");
                string s = NovoEscopo();
                Contexto(s, j);
                LerTodos(Sondas.Select(x => s + ".person." + x).ToList(), v =>
                {
                    foreach (var x in Sondas) sb.AppendLine($"  SONDA {x} = {Corta(Descrever(Pegar(v, s + ".person." + x)), 1500)}");
                    // candidatos = todas as linhas (posição, função) da lista de posições de treino
                    var cands = new List<(string Rotulo, TypedValue Item, TypedValue Valor)>();
                    foreach (var row in Linhas(j.ListaPosicoes))
                    {
                        string cab = Texto(Campo(Campo(row, LinhaDaOpcao), 1903577654u)) ?? "?";
                        var itens = Linhas(Campo(row, ListaDeFuncoes));
                        sb.AppendLine($"  POSIÇÃO '{cab}' cab={Corta(Descrever(Campo(row, LinhaDaOpcao)), 300)} itens={itens.Count}");
                        foreach (var it in itens)
                        {
                            var val = Campo(it, IdDaFuncao);
                            sb.AppendLine($"    item {Corta(Descrever(it), 400)} || valor {Corta(Descrever(val), 400)}");
                            cands.Add((cab + " / " + (Texto(Campo(val, 1903577654u)) ?? "?"), it, val));
                        }
                    }
                    // testa a categoria dos atributos com rolemask = cada candidato (máx. 12 por jogador)
                    Testar(0);
                    void Testar(int k)
                    {
                        if (k >= cands.Count || k >= 8) { Dados.Depois(0.1f, () => Proximo(n + 1)); return; }
                        var c = cands[k];
                        int tentativa = 0;
                        Variante();
                        void Variante()
                        {
                            var alvo = Pegar(v, s + ".person.PlayerTraining.TrainingPosition.TargetRole");
                            long? codigo = Numero(Campo(c.Valor, IdDaFuncao));
                            var mascara = tentativa == 0 ? ComFuncao(alvo, codigo, Texto(Campo(c.Valor, 1903577654u))) : (k == 0 ? alvo : null);
                            if (mascara == null) { Proxima(); return; }
                            string e = NovoEscopo();
                            Contexto(e, j);
                            Segurar(e + ".rolemask", mascara);
                            Categorias(e, cats =>
                            {
                                sb.AppendLine($"  TESTE {(tentativa == 0 ? "clone" : "ALVO ATUAL")} '{c.Rotulo}' código {codigo}: {cats}");
                                Proxima();
                            });
                        }
                        void Proxima() { if (++tentativa < 2) Variante(); else Testar(k + 1); }
                    }
                });
            }
        });
    }

    public static TypedValue Juiz, Equipa, Humano;

    /// Os mesmos "segurados" que o Leitor usa (sem eles o jogo não entrega TargetRole nem categorias).
    public static void Contexto(string s, Jogador j)
    {
        if (Equipa != null) Segurar(s + ".team", Equipa);
        Segurar(s + ".player", j.Pessoa);
        Segurar(s + ".person", j.Pessoa);
        if (Juiz != null) Segurar(s + ".judge", Juiz);
        if (Humano != null) Segurar(s + ".Human", Humano);
        Segurar(s + ".Records", j.Pessoa);
    }

    const uint CodigoFuncao = 909647904u, NomeFuncao = 909713440u;

    /// Cópia do registro TargetRole do jogo com outro código de função (bitmask da lista de posições de treino).
    public static TypedValue ComFuncao(TypedValue alvo, long? codigo, string nome)
    {
        var rec = ComoRegistro(alvo);
        if (rec == null || codigo == null) return null;
        var novo = new Record();
        var it = rec.GetEnumerator();
        while (it.MoveNext())
        {
            if (it.Current.Key == CodigoFuncao) novo[it.Current.Key] = TypedValue.Create<long>(codigo.Value);
            else if (it.Current.Key == NomeFuncao && nome != null) novo[it.Current.Key] = TypedValue.Create<string>(nome);
            else novo[it.Current.Key] = it.Current.Value;
        }
        return TypedValue.Create<Record>(novo);
    }

    /// Mesmo que Categorias, mas devolve as listas.
    public static void CategoriasBrutas(string e, Action<List<string>, List<string>> pronto)
    {
        LerTodos(ListasAtributos.Select(l => $"{e}.person.{l}").ToList(), v =>
        {
            var nos = new List<string>();
            foreach (var l in ListasAtributos)
            {
                var itens = Linhas(Pegar(v, $"{e}.person.{l}"));
                for (int i = 0; i < itens.Count; i++) { string no = $"{e}.{l}x{i}"; Segurar(no, itens[i]); nos.Add(no); }
            }
            if (nos.Count == 0) { pronto(new List<string>(), new List<string>()); return; }
            LerTodos(nos.SelectMany(no => new[] { no + ".AttributeTypeInfo.Name", no + ".AttributeTypeInfo.AttributeHighlightCategory" }).ToList(), a =>
            {
                var chave = new List<string>(); var pref = new List<string>();
                foreach (var no in nos)
                {
                    string nome = Texto(Pegar(a, no + ".AttributeTypeInfo.Name"))?.Trim();
                    string cat = Regras.Categoria(Pegar(a, no + ".AttributeTypeInfo.AttributeHighlightCategory"));
                    if (string.IsNullOrEmpty(nome)) continue;
                    if (cat == "chave" && !chave.Contains(nome)) chave.Add(nome); else if (cat == "preferivel" && !pref.Contains(nome)) pref.Add(nome);
                }
                pronto(chave, pref);
            });
        });
    }

    /// Lê os atributos da pessoa segurada em e+".person" e devolve "Chave: ... | Pref: ..." conforme o rolemask segurado.
    public static void Categorias(string e, Action<string> pronto)
    {
        LerTodos(ListasAtributos.Select(l => $"{e}.person.{l}").ToList(), v =>
        {
            var nos = new List<string>();
            foreach (var l in ListasAtributos)
            {
                var itens = Linhas(Pegar(v, $"{e}.person.{l}"));
                for (int i = 0; i < itens.Count; i++) { string no = $"{e}.{l}x{i}"; Segurar(no, itens[i]); nos.Add(no); }
            }
            if (nos.Count == 0) { pronto("(sem atributos)"); return; }
            LerTodos(nos.SelectMany(no => new[] { no + ".AttributeTypeInfo.Name", no + ".AttributeTypeInfo.AttributeHighlightCategory" }).ToList(), a =>
            {
                var chave = new List<string>(); var pref = new List<string>();
                foreach (var no in nos)
                {
                    string nome = Texto(Pegar(a, no + ".AttributeTypeInfo.Name"));
                    string cat = Regras.Categoria(Pegar(a, no + ".AttributeTypeInfo.AttributeHighlightCategory"));
                    if (cat == "chave") chave.Add(nome); else if (cat == "preferivel") pref.Add(nome);
                }
                pronto($"Chave[{string.Join(",", chave)}] Pref[{string.Join(",", pref)}]");
            });
        });
    }

    static string Corta(string s, int n) => s == null ? "" : s.Length <= n ? s : s.Substring(0, n) + "…";
}

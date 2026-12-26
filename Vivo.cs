using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FM.UI;
using SI.Bindable.Reference.Core;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.19.0: o estado de HOJE lido do jogo (condição, ritmo, lesão, suspensão), para escalar sem precisar de gravar.
/// O save só dá o que muda devagar (nível, posições, calendário). Não escreve nada no jogo.
internal static class Vivo
{
    const uint CampoIdPessoa = 1685218662u;
    static readonly string[] Fixos = { "Condition", "Sharpness" };
    static readonly string[] Lesao = { "IsInjured", "InjuryExpectedReturnsNextFixtureString", "InjurySeverity" };
    static readonly string[] Suspenso = { "CurrentSuspensionsCount", "IsSuspended", "CurrentSuspensions" };
    static readonly string[] Outros = { "PlayerStatusFlagsForTeam", "PlayerStatus", "Morale" };
    static List<string> uteis;      // os campos a que o jogo responde, vistos no primeiro jogador
    static string Ficheiro => Path.Combine(Plugin.Pasta, "escalacao-vivo.txt");

    static void Pessoas(Action<List<(TypedValue Equipa, TypedValue Pessoa, long Id)>> pronto) => Leitor.Equipes(l =>
    {
        string e = NovoEscopo();
        for (int i = 0; i < l.Count; i++) Segurar($"{e}.T{i}.team", l[i].Ref);
        var cam = l.Select((_, i) => $"{e}.T{i}.team.PlayersAvailableForTraining").ToList();
        LerTodos(cam, v =>
        {
            var r = new List<(TypedValue, TypedValue, long)>(); var vistos = new HashSet<long>();
            for (int i = 0; i < l.Count; i++)
                foreach (var p in Linhas(Pegar(v, cam[i]))) if (RefCampo(p, CampoIdPessoa) is long n && vistos.Add(n)) r.Add((l[i].Ref, p, n));
            pronto(r);
        });
    });

    static void Campos(List<(TypedValue Equipa, TypedValue Pessoa, long Id)> quem, IReadOnlyList<string> campos, Action<List<Dictionary<string, TypedValue>>> pronto)
    {
        string e = NovoEscopo(); var cam = new List<string>();
        for (int i = 0; i < quem.Count; i++)
        {
            Segurar($"{e}.S{i}.team", quem[i].Equipa); Segurar($"{e}.S{i}.player", quem[i].Pessoa); Segurar($"{e}.S{i}.person", quem[i].Pessoa);
            foreach (var c in campos) cam.Add($"{e}.S{i}.person.{c}");
        }
        LerTodos(cam, v => pronto(quem.Select((_, i) => campos.ToDictionary(c => c, c => Pegar(v, $"{e}.S{i}.person.{c}"))).ToList()));
    }

    static string Num(TypedValue v) => Numero(v)?.ToString(CultureInfo.InvariantCulture) ?? "?";
    static string Simnao(TypedValue v) => v == null || v.IsNull ? "?" : Texto(v) is "True" ? "1" : Texto(v) is "False" ? "0" : Numero(v) is long n ? (n > 0 ? "1" : "0") : "?";

    /// Grava escalacao-vivo.txt. fim(true) se deu para ler pelo menos 11 jogadores.
    public static void Gravar(Action<bool> fim)
    {
        try { if (File.Exists(Ficheiro)) File.Delete(Ficheiro); } catch { }      // nunca misturar com uma leitura antiga
        Semana.LerHoje(d =>
        {
            if (d == null || d.Value.Year < 2000) { fim(false); return; }
            Pessoas(q =>
            {
                if (q.Count < 11) { Plugin.Log.LogInfo($"[Treino] ao vivo: só {q.Count} jogadores"); fim(false); return; }
                if (uteis != null) { Blocos(); return; }
                var todos = Fixos.Concat(Lesao).Concat(Suspenso).Concat(Outros).ToList();
                Campos(q.Take(3).ToList(), todos, r =>
                {
                    var u = todos.Where(c => r.Any(x => x[c] != null && !x[c].IsNull)).ToList();
                    Plugin.Log.LogInfo("[Treino] ao vivo, campos: " + string.Join("; ", todos.Select(c => c + "=" + string.Join(",", r.Select(x => Curto(x[c]))))));
                    if (!Fixos.All(u.Contains)) { fim(false); return; }
                    uteis = u.Where(c => c is "Condition" or "Sharpness" or "IsInjured" or "CurrentSuspensionsCount" or "IsSuspended").ToList();
                    Blocos();
                });

                void Blocos()
                {
                    var linhas = new List<string>(); Um(0);
                    void Um(int i)
                    {
                        if (i >= q.Count)
                        {
                            int les = linhas.Count(x => x.Split('\t')[3] == "1"), sus = linhas.Count(x => x.Split('\t')[4] == "1"), sem = linhas.Count(x => x.Split('\t')[1] == "?");
                            Plugin.Log.LogInfo($"[Treino] ao vivo: {linhas.Count} jogadores em {d.Value:dd/MM/yyyy}, {les} lesionados, {sus} suspensos, {sem} sem condição lida");
                            if (sem > linhas.Count / 10) { fim(false); return; }
                            try
                            {
                                linhas.Insert(0, d.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                                File.WriteAllLines(Ficheiro, linhas, new UTF8Encoding(false)); fim(true);
                            }
                            catch (Exception ex) { Plugin.Log.LogWarning("[Treino] ao vivo: " + ex.Message); fim(false); }
                            return;
                        }
                        var parte = q.Skip(i).Take(12).ToList();
                        Campos(parte, uteis, r =>
                        {
                            for (int k = 0; k < parte.Count; k++)
                            {
                                TypedValue C(string n) => r[k].TryGetValue(n, out var x) ? x : null;
                                string s1 = Simnao(C("CurrentSuspensionsCount")), s2 = Simnao(C("IsSuspended"));
                                linhas.Add(string.Join("\t", parte[k].Id, Num(C("Condition")), Num(C("Sharpness")), Simnao(C("IsInjured")), s1 == "1" || s2 == "1" ? "1" : s1 == "?" ? s2 : s1));
                            }
                            Um(i + 12);
                        });
                    }
                }
            });
        });
    }

    static string Curto(TypedValue v) { string s = v == null || v.IsNull ? "∅" : Descrever(v); return s.Length > 160 ? s.Substring(0, 160) + "…" : s; }

    /// Comando "sonda": lista as propriedades que o jogo aceita e lê os caminhos de sonda.txt (P. = primeiro jogador, T. = equipa, sem prefixo = global). Só para diagnóstico.
    public static void Sonda(Action<string> fim)
    {
        var s = new StringBuilder();
        void Lista(string nome, Action<Il2CppSystem.Collections.Generic.List<PropertyID>> encher)
        {
            try
            {
                var l = new Il2CppSystem.Collections.Generic.List<PropertyID>(); encher(l);
                s.AppendLine($"== {nome}: {l.Count}"); for (int i = 0; i < l.Count; i++) s.AppendLine($"{l[i].ID}\t{l[i].ToString()}");
            }
            catch (Exception e) { s.AppendLine($"== {nome}: {e.Message}"); }
        }
        Lista("Person", l => PersonReference.GetPropertiesInternal(l)); Lista("Team", l => TeamReference.GetPropertiesInternal(l)); Lista("Fixture", l => FixtureReference.GetPropertiesInternal(l));
        string f = Path.Combine(Plugin.Pasta, "sonda.txt"), sai = Path.Combine(Plugin.Pasta, "sonda-lido.txt");
        var pedidos = File.Exists(f) ? File.ReadAllLines(f).Select(x => x.Trim()).Where(x => x.Length > 0).ToList() : new List<string>();
        Pessoas(q =>
        {
            if (q.Count == 0) { File.WriteAllText(sai, s.ToString()); fim("Sonda: sem jogadores"); return; }
            string e = NovoEscopo();
            Segurar(e + ".team", q[0].Equipa); Segurar(e + ".player", q[0].Pessoa); Segurar(e + ".person", q[0].Pessoa);
            string Cam(string p) => p.StartsWith("P.") ? $"{e}.person.{p.Substring(2)}" : p.StartsWith("T.") ? $"{e}.team.{p.Substring(2)}" : p;
            LerTodos(pedidos.Select(Cam).ToList(), v =>
            {
                s.AppendLine("== LIDO"); foreach (var p in pedidos) s.AppendLine($"{p}\t{Curto(Pegar(v, Cam(p)))}");
                File.WriteAllText(sai, s.ToString(), new UTF8Encoding(false)); fim($"Sonda: {pedidos.Count} caminhos lidos");
            }, 5f);
        });
    }
}

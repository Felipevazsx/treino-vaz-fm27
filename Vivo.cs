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
    const string Sinais = "PlayerStatusFlagsForTeam", Entrave = "TacticsUnavailabilityStatus", Risco = "OverallInjuryRisk";      // -1 = pode entrar na tática
    static readonly string[] Outros = { Sinais, Entrave, Risco, "Morale" };
    static List<string> uteis;      // os campos a que o jogo responde, vistos no primeiro jogador
    static string Ficheiro => Path.Combine(Plugin.Pasta, "escalacao-vivo.txt");

    static void Pessoas(Action<List<(TypedValue Equipa, TypedValue Pessoa, long Id)>> pronto) => Leitor.Equipes(l =>
    {
        string e = NovoEscopo();
        for (int i = 0; i < l.Count; i++) Segurar($"{e}.T{i}.team", l[i].Ref);
        var cam = l.Select((_, i) => $"{e}.T{i}.team.PlayersAvailableForTraining").ToList();
        LerTodos(cam, v =>
        {
            // v1.33.0: os sinais (não inscrito, inelegível...) dependem da equipa que pergunta: é sempre a principal, também para quem é do Sub-20
            var minha = l.FirstOrDefault(x => x.Principal)?.Ref;
            var r = new List<(TypedValue, TypedValue, long)>(); var vistos = new HashSet<long>();
            for (int i = 0; i < l.Count; i++)
                foreach (var p in Linhas(Pegar(v, cam[i]))) if (RefCampo(p, CampoIdPessoa) is long n && vistos.Add(n)) r.Add((minha ?? l[i].Ref, p, n));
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

    /// v1.35.4: o próximo jogo dito pelo próprio jogo: (dia, "\tdata\tprova\tadversário\tcasa"), com os números que o save usa.
    /// O calendário do save não tem os jogos sorteados depois de gravar: nos quartos contra o BRA a conta foi feita para o jogo seguinte.
    public static void Proximo(Action<DateOnly?, string> pronto)
    {
        const string raiz = "Human.Team.NextFixture"; string e = NovoEscopo();
        LerTodos(new[] { raiz, "Human.Team" }, v =>
        {
            var j = Pegar(v, raiz); long? eu = Pegar(v, "Human.Team") is TypedValue t ? RefCampo(t, CampoIdPessoa) : null;
            if (j == null || j.IsNull || eu == null) { pronto(null, ""); return; }
            Segurar(e + ".fixture", j);
            string C(string n) => $"{e}.fixture.{n}";
            LerTodos(new[] { C("FixtureDate"), C("Competition"), C("HomeTeam"), C("AwayTeam") }, w =>
            {
                long? Id(string n) => Pegar(w, C(n)) is TypedValue x && !x.IsNull ? RefCampo(x, CampoIdPessoa) : null;
                var dia = Semana.Data(Pegar(w, C("FixtureDate"))); long? casa = Id("HomeTeam"), fora = Id("AwayTeam"), prova = Id("Competition");
                if (dia == null || casa == null || fora == null || prova == null || (casa != eu && fora != eu)) { Plugin.Log.LogInfo($"[Treino] próximo jogo: não consegui ler ({dia}, {prova}, {casa}, {fora}), fica o do save"); pronto(dia, ""); return; }
                string s = string.Join("\t", "", dia.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), prova & 0xFFFFFF, (casa == eu ? fora : casa) & 0xFFFFFF, casa == eu ? "1" : "0");
                Plugin.Log.LogInfo("[Treino] próximo jogo:" + s.Replace('\t', ' ')); pronto(dia, s);
            });
        });
    }

    /// v1.30.0: jogadores da equipa principal que o jogo marca como "Não Inscrito". leu = false se não respondeu.
    public static void PorInscrever(Action<bool, List<(long Id, string Nome)>> pronto) => Leitor.Equipes(l =>
    {
        var nada = new List<(long, string)>(); var eq = l.FirstOrDefault(x => x.Principal);
        if (eq == null) { pronto(false, nada); return; }
        string e = NovoEscopo(), cam = e + ".team.PlayersAvailableForTraining"; Segurar(e + ".team", eq.Ref);
        LerTodos(new[] { cam }, v =>
        {
            var q = Linhas(Pegar(v, cam)).Select(p => (Equipa: eq.Ref, Pessoa: p, Id: RefCampo(p, CampoIdPessoa) ?? 0)).Where(x => x.Id > 0).ToList();
            if (q.Count < 11) { pronto(false, nada); return; }
            Campos(q, new[] { Sinais, "Name" }, r =>
            {
                // sem nenhum nome lido, o jogo está ocupado: não é o mesmo que "ninguém por inscrever"
                if (r.Count(x => !string.IsNullOrEmpty(Texto(x["Name"]))) < q.Count * 9 / 10) { pronto(false, nada); return; }
                pronto(true, q.Select((x, i) => (x.Id, Nome: LimparNome(Texto(r[i]["Name"]) ?? "?"), Falta: AusenciaRegra.PorInscrever(Linhas(r[i][Sinais]).Select(y => Numero(Campo(y, AusenciaRegra.Codigo))))))
                    .Where(x => x.Falta).Select(x => (x.Id, x.Nome)).ToList());
            });
        });
    });

    static string Num(TypedValue v) => Numero(v)?.ToString(CultureInfo.InvariantCulture) ?? "?";
    static string Simnao(TypedValue v) => v == null || v.IsNull ? "?" : Texto(v) is "True" ? "1" : Texto(v) is "False" ? "0" : Numero(v) is long n ? (n > 0 ? "1" : "0") : "?";

    /// Grava escalacao-vivo.txt. fim(true) se deu para ler pelo menos 11 jogadores.
    public static void Gravar(Action<bool> fim)
    {
        if (!Falhas.Tentar("apagar a leitura ao vivo antiga", () => File.Delete(Ficheiro), true)) { fim(false); return; }      // nunca misturar com uma leitura antiga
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
                    uteis = u.Where(c => c is "Condition" or "Sharpness" or "IsInjured" or "CurrentSuspensionsCount" or "IsSuspended" or Sinais or Entrave or Risco).ToList();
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
                            Proximo((_, jogo) =>
                            {
                                try
                                {
                                    linhas.Insert(0, d.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + jogo);
                                    File.WriteAllLines(Ficheiro, linhas, new UTF8Encoding(false)); fim(true);
                                }
                                catch (Exception ex) { Plugin.Log.LogWarning("[Treino] ao vivo: " + ex.Message); fim(false); }
                            });
                            return;
                        }
                        var parte = q.Skip(i).Take(40).ToList();
                        Campos(parte, uteis, r =>
                        {
                            for (int k = 0; k < parte.Count; k++)
                            {
                                TypedValue C(string n) => r[k].TryGetValue(n, out var x) ? x : null;
                                string s1 = Simnao(C("CurrentSuspensionsCount")), s2 = Simnao(C("IsSuspended"));
                                // o jogo não responde a esses dois: vale o sinal que ele mostra ao lado do nome. Sem sinal fica "?" e decide o save
                                string sinais = Linhas(C(Sinais)).Aggregate("", (a, x) => a + " | " + Descrever(x)), ent = Texto(C(Entrave));
                                if (System.Text.RegularExpressions.Regex.IsMatch(sinais, "suspens|castig", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) s1 = "1";
                                if (ent != null && ent != "-1") Plugin.Log.LogInfo($"[Treino] ao vivo: ficha {parte[k].Id} com entrave {ent}{(sinais.Length > 300 ? sinais.Substring(0, 300) : sinais)}");
                                string fora = AusenciaRegra.NaSelecao(ent, Linhas(C(Sinais)).Select(x => (Numero(Campo(x, AusenciaRegra.Codigo)), Texto(Campo(x, AusenciaRegra.Aviso)))));
                                linhas.Add(string.Join("\t", parte[k].Id, Num(C("Condition")), Num(C("Sharpness")), Simnao(C("IsInjured")), s1 == "1" || s2 == "1" ? "1" : s1 == "?" ? s2 : s1, fora,
                                    AusenciaRegra.Inscricao(Linhas(C(Sinais)).Select(x => Numero(Campo(x, AusenciaRegra.Codigo)))), Num(C(Risco)),
                                    AusenciaRegra.TesteFisico(Linhas(C(Sinais)).Select(x => Texto(Campo(x, AusenciaRegra.Sigla)))) ? "1" : "0",
                                    AusenciaRegra.Inelegivel(Linhas(C(Sinais)).Select(x => Numero(Campo(x, AusenciaRegra.Codigo)))) ? "1" : "0"));
                            }
                            Um(i + 40);
                        });
                    }
                }
            });
        });
    }

    /// v1.26.1: "@Nome=caminho" lê um valor e dá-o como contexto às leituras seguintes (a folha da proposta exige human, BuyingClub, SellingClub e TargetClub).
    /// v1.26.0: "#número.Propriedade" parte da ficha de qualquer jogador do mundo (ex.: a folha da proposta de compra).
    /// Comando "explorar": em cada caminho de explorar.txt segue as listas ("A.B[].C") e lê TODAS as propriedades da referência encontrada. Só leitura.
    public static void Explorar(Action<string> fim)
    {
        string f = Path.Combine(Plugin.Pasta, "explorar.txt"), sai = Path.Combine(Plugin.Pasta, "explorar-lido.txt");
        var pedidos = File.Exists(f) ? File.ReadAllLines(f).Select(x => x.Trim()).Where(x => x.Length > 0).ToList() : new List<string>();
        var s = new StringBuilder(); long? carreira = null; var ctx = new Dictionary<string, TypedValue>();
        string Escopo() { string e = NovoEscopo(); foreach (var (n, v) in ctx) Segurar(e + "." + n, v); return e; }
        const string raiz = "Human.Club.TransferActivity";
        LerTodos(new[] { raiz }, v => { carreira = RefCampo(Pegar(v, raiz), 1198877028u); Proximo(0); });
        string Ficha(string cam)
        {
            var m = System.Text.RegularExpressions.Regex.Match(cam, @"^#(\d+)(.*)$"); if (!m.Success || carreira == null) return cam;
            var ids = new Il2CppSystem.Collections.Generic.List<SI.Interop.InteropReference.Pair>();
            foreach (var (id, n) in new[] { (825307168u, 28L), (1198877028u, carreira.Value), (CampoIdPessoa, long.Parse(m.Groups[1].Value)) }) ids.Add(new SI.Interop.InteropReference.Pair(id, (int)n));
            string e = Escopo(); var p = TypedValue.Create<PersonReference>(new PersonReference(ids)); Segurar(e + ".person", p); Segurar(e + ".player", p);
            return e + ".person" + m.Groups[2].Value;
        }
        void Proximo(int i)
        {
            if (i >= pedidos.Count) { File.WriteAllText(sai, s.ToString(), new UTF8Encoding(false)); fim($"Explorar: {pedidos.Count} caminhos"); return; }
            var c = System.Text.RegularExpressions.Regex.Match(pedidos[i], @"^@(\w+)=(.+)$");
            if (c.Success)
            {
                string onde = Ficha(c.Groups[2].Value);
                LerTodos(new[] { onde }, v =>
                {
                    var x = Pegar(v, onde); bool ha = x != null && !x.IsNull; if (ha) ctx[c.Groups[1].Value] = x;
                    s.AppendLine($"== contexto {pedidos[i]}: {(ha ? Curto(x) + " ids[" + Ids(x.Get()?.TryCast<SI.Interop.InteropReference>()) + "]" : "∅")}"); Proximo(i + 1);
                }, 4f);
                return;
            }
            var partes = pedidos[i].Split(new[] { "[]" }, StringSplitOptions.None);
            Descer(Ficha(partes[0]), 1);
            void Descer(string cam, int n) => LerTodos(new[] { cam }, v =>
            {
                var x = Pegar(v, cam);
                if (n >= partes.Length) { Tudo(pedidos[i], new List<TypedValue> { x }, () => Proximo(i + 1)); return; }
                var l = Linhas(x); s.AppendLine($"== {cam}: {l.Count} itens");
                if (partes.Skip(n).All(string.IsNullOrEmpty)) { Tudo(pedidos[i], l.Take(4).ToList(), () => Proximo(i + 1)); return; }
                if (l.Count == 0) { Proximo(i + 1); return; }
                string e = Escopo() + ".item"; Segurar(e, l[0]); Descer(e + partes[n], n + 1);
            }, 4f);
        }
        void Tudo(string nome, List<TypedValue> refs, Action depois)
        {
            if (refs.Count == 0) { depois(); return; }
            var r = refs[0] == null || refs[0].IsNull ? null : refs[0].Get()?.TryCast<SI.Interop.InteropReference>();
            s.AppendLine($"== {nome}: {Curto(refs[0])} ids[{Ids(r)}]");
            if (r == null) { s.AppendLine(refs[0] == null ? "∅" : Descrever(refs[0])); Tudo(nome, refs.Skip(1).ToList(), depois); return; }
            var ps = new Il2CppSystem.Collections.Generic.List<PropertyID>(); try { r.GetProperties(ps); } catch (Exception ex) { s.AppendLine(ex.Message); }
            var nomes = new List<string>(); for (int i = 0; i < ps.Count; i++) { string t = ps[i].ToString(); nomes.Add(t.Split(':')[0]); }
            string e = Escopo() + ".item"; Segurar(e, refs[0]);
            LerTodos(nomes.Select(n => e + "." + n).ToList(), v =>
            {
                foreach (var n in nomes)
                {
                    var x = Pegar(v, e + "." + n); var ri = x == null || x.IsNull ? null : x.Get()?.TryCast<SI.Interop.InteropReference>();
                    string d = x == null || x.IsNull ? "∅" + Precisa(r, ps[nomes.IndexOf(n)].ID) : Descrever(x); if (d.Length > 1500) d = d.Substring(0, 1500) + "…";
                    s.AppendLine($"  {n}\t{d}{(ri == null ? "" : " ids[" + Ids(ri) + "]")}{string.Concat(Linhas(x).Take(3).Select(y => " item[" + Ids(y == null || y.IsNull ? null : y.Get()?.TryCast<SI.Interop.InteropReference>()) + "]"))}");
                }
                Tudo(nome, refs.Skip(1).ToList(), depois);
            }, 5f);
        }
    }

    /// Contextos de que a propriedade precisa (para saber porque veio vazia).
    static string Precisa(SI.Interop.InteropReference r, uint id)
    {
        try { var l = new Il2CppSystem.Collections.Generic.List<ContextID>(); r.GetContexts(id, l); var o = new List<string>(); for (int i = 0; i < l.Count; i++) o.Add(l[i].ToString()); return o.Count == 0 ? "" : " precisa de " + string.Join(", ", o); }
        catch { return ""; }      // sem aviso: é só diagnóstico
    }

    static string Ids(SI.Interop.InteropReference r)
    {
        var l = r?.m_id; var o = new List<string>();
        for (int i = 0; l != null && i < l.Count; i++) o.Add($"{l[i].ID}={l[i].Value}");
        return string.Join(", ", o);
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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using FM.GamePlugin;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// Grupos de mentoria da equipa principal: veteranos determinados e de boa personalidade com os jovens de maior potencial.
/// Só mexe em grupos com nome "Vaz ..." (os teus grupos ficam intactos e os jogadores deles não são usados).
/// Refaz no máximo a cada DiasEntreMudancas dias de jogo, porque a mentoria precisa de tempo para pegar.
internal static class Mentoria
{
    const uint ApagarGrupo = 62u, NovoGrupo = 63u, PorJogadores = 64u, PorNome = 74u, NumeroGrupo = 1835493732u;
    public static int DiasEntreMudancas = 56;
    const string Regra = "r3";     // muda quando a regra muda: os grupos são reavaliados logo
    static string ArqEstado => Carreira.Arq("mentoria-estado.txt");

    static readonly string[] Boas = { "model", "profission", "perfeccion", "resolut", "determinad", "líder", "lider", "ambicios", "dedicad", "exemplar", "espírito de luta", "equilibrad", "fiável", "fiavel", "carismátic" };
    static readonly string[] Mas = { "temperament", "desmotivad", "despreocupad", "desleal", "mercen", "fútil", "futil", "pouco profission", "pouco ambicios", "volúvel", "voluvel", "implicativ", "desinteressad", "inconstante", "irritad", "fraco", "baixo de", "nervos" };

    static bool Tem(string s, string[] l) { s = (s ?? "").ToLowerInvariant(); return l.Any(x => s.Contains(x)); }

    public sealed class Grupo { public string Nome; public List<Jogador> Membros = new(); public string Motivo; }

    /// Nível da personalidade: 3 = de elite (modelo, profissional, perfeccionista, resoluto), 2 = boa (determinado, ambicioso, íntegro, líder…),
    /// 1 = neutra (equilibrado e o resto), 0 = má.
    public static int Nivel(string p)
    {
        p = (p ?? "").ToLowerInvariant();
        if (p == "" || Tem(p, Mas)) return 0;
        bool meio = Tem(p, new[] { "razoavelmente", "bastante", "algo " });
        if (Tem(p, new[] { "modelo", "profission", "perfeccion", "resolut" })) return meio ? 2 : 3;
        if (Tem(p, new[] { "determinad", "motivad", "ambicios", "íntegr", "integr", "líder", "lider", "dedicad", "espírito de luta", "carismátic", "exemplar" })) return 2;
        return 1;
    }

    public static List<Grupo> Planear(List<Jogador> jogs, HashSet<long> ocupados, List<string> rel)
    {
        var livres = jogs.Where(j => j.PessoaId != 0 && !ocupados.Contains(j.PessoaId)).ToList();
        int? Prof(Jogador j) => PlanoEvolucao.Profissionalismo(j.PessoaId);
        int Pont(Jogador j) => (Prof(j) is int pr ? pr * 4 : Nivel(j.Personalidade) * 10) + j.Determinacao * 2 + j.Lideranca
            + (Tem(j.Hierarquia, new[] { "líder", "lider" }) ? 4 : Tem(j.Hierarquia, new[] { "muito influente" }) ? 3 : Tem(j.Hierarquia, new[] { "influente" }) ? 2 : 0);
        var mentores = livres.Where(j => MentoriaRegra.PodeMentor(j.Idade, j.Determinacao, Nivel(j.Personalidade), Prof(j)))
                             .OrderByDescending(Pont).Take(4).ToList();
        var jovens = livres.Where(j => j.Idade <= 21 && !mentores.Contains(j)).OrderByDescending(j => PlanoEvolucao.Falta(j.PessoaId)).ThenByDescending(j => j.Potencial).ThenBy(j => j.Idade).ToList();
        rel.Add($"  mentoria: {mentores.Count} mentores possíveis (24+ anos, profissionalismo ≥{MentoriaRegra.ProfMentor} e determinação ≥{MentoriaRegra.DetComProf}; sem esse dado, determinação ≥{MentoriaRegra.DetSemProf} e boa personalidade), {jovens.Count} jovens até 21 anos");
        var grupos = mentores.Select(m => new Grupo { Membros = { m } }).ToList();
        foreach (var j in jovens)
        {
            // nunca com um mentor de personalidade pior que a do jovem (a personalidade do jovem puxa para a do mentor)
            var g = grupos.Where(x => x.Membros.Count < 4 && MentoriaRegra.Serve(Prof(x.Membros[0]), x.Membros[0].Determinacao, Nivel(x.Membros[0].Personalidade), Prof(j), j.Determinacao, Nivel(j.Personalidade)))
                          .OrderBy(x => x.Membros.Count).FirstOrDefault();
            if (g != null) g.Membros.Add(j);
            else rel.Add($"  mentoria: {j.Nome} ({j.Idade}, {Vz(j.Personalidade)}, det {j.Determinacao}) sem mentor livre melhor do que ele — fica sem grupo");
        }
        grupos = grupos.Where(g => g.Membros.Count >= 3).ToList();      // o jogo pede pelo menos 3 por grupo
        foreach (var (gr, i) in grupos.Select((g, i) => (g, i)))
        {
            var m = gr.Membros[0];
            gr.Nome = $"Vaz {i + 1} - {m.Nome}";
            gr.Motivo = $"mentor {m.Nome} ({m.Idade}, prof {Prof(m)?.ToString() ?? "?"}, det {m.Determinacao}, lid {m.Lideranca}, {Vz(m.Personalidade)}, {Vz(m.Hierarquia)}) → " + string.Join(", ", gr.Membros.Skip(1).Select(j => $"{j.Nome} ({j.Idade}, {Vz(j.Personalidade)}, det {j.Determinacao})"));
        }
        if (grupos.Count == 0) rel.Add("  mentoria: nenhum grupo com mentor bom o suficiente — prefiro não ter grupo a ter um mentor mediano");
        return grupos;
    }

    static string Vz(string s) => string.IsNullOrWhiteSpace(s) ? "personalidade ?" : s;

    public static bool Devida(int hoje)
    {
        string t = "";
        if (!Falhas.LerMemoria("data da mentoria", ArqEstado, l => t = string.Concat(l).Trim())) return false;      // sem saber a data, não desfaz grupos
        return !(t.StartsWith(Regra + ":") && int.TryParse(t.Substring(Regra.Length + 1), out var ult) && hoje >= ult && hoje - ult < DiasEntreMudancas);
    }

    static void GravarEstado(int hoje) => Falhas.GravarMemoria("data da mentoria", ArqEstado, new[] { Regra + ":" + hoje });

    static InteropReference Ref(TypedValue v) => v == null || v.IsNull ? null : v.Get()?.TryCast<InteropReference>();
    static long Numero(InteropReference r) { var id = r?.m_id; for (int i = 0; id != null && i < id.Count; i++) if (id[i].ID == NumeroGrupo) return id[i].Value; return 0; }
    static GameInteropSubsystem Io => GameSubsystems.Get<GameInteropSubsystem>();
    static TypedValue Nada() => TypedValue.Create<NullReference>(NullReference.Instance);

    /// Lê os grupos atuais (nome, número, membros).
    static void Grupos(Equipe eq, Action<List<(TypedValue G, string Nome, long Num, List<long> Ids)>, TypedValue> pronto)
    {
        string e = NovoEscopo();
        Segurar(e + ".team", eq.Ref);
        LerTodos(new[] { e + ".team.MentoringGroups", e + ".team.TeamTraining" }, v =>
        {
            var lista = Linhas(Pegar(v, e + ".team.MentoringGroups"));
            var treino = Pegar(v, e + ".team.TeamTraining");
            var cam = new List<string>();
            for (int i = 0; i < lista.Count; i++) { Segurar($"{e}.G{i}", lista[i]); cam.Add($"{e}.G{i}.Name"); cam.Add($"{e}.G{i}.Players"); }
            LerTodos(cam, w =>
            {
                var r = new List<(TypedValue, string, long, List<long>)>();
                for (int i = 0; i < lista.Count; i++)
                    r.Add((lista[i], LimparNome(Texto(Pegar(w, $"{e}.G{i}.Name"))) ?? "", Numero(Ref(lista[i])),
                           Linhas(Pegar(w, $"{e}.G{i}.Players")).Select(x => RefCampo(x, 1685218662u) ?? 0).Where(x => x != 0).ToList()));
                pronto(r, treino);
            });
        });
    }

    public static void Executar(Equipe eq, List<Jogador> jogs, int hoje, List<string> rel, Action fim)
    {
        if (!Devida(hoje)) { rel.Add("== Mentoria: grupos mantidos (só mudo a cada " + DiasEntreMudancas + " dias de jogo, a mentoria precisa de tempo)"); fim(); return; }
        rel.Add("== Mentoria (equipa principal)");
        Grupos(eq, (atuais, treino) =>
        {
            try
            {
                var meus = atuais.Where(g => g.Nome.StartsWith("Vaz ")).ToList();
                var deles = atuais.Except(meus).ToList();
                var ocupados = new HashSet<long>(deles.SelectMany(g => g.Ids));
                if (deles.Count > 0) rel.Add($"  mentoria: {deles.Count} grupo(s) teus mantidos intactos ({string.Join(", ", deles.Select(g => g.Nome))})");
                var plano = Planear(jogs, ocupados, rel);
                var alvo = Ref(treino);
                if (alvo == null) { fim(); return; }
                if (plano.Count == 0)
                {
                    foreach (var g in meus.Where(g => g.Num > 0).OrderByDescending(g => g.Num))
                        Io.SendEvent(ApagarGrupo, alvo, TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>((int)g.Num)));
                    if (meus.Count == 0) { GravarEstado(hoje); fim(); return; }
                    Depois(0.8f, () => Grupos(eq, (fin, _) =>
                    {
                        int resta = fin.Count(g => g.Nome.StartsWith("Vaz "));
                        rel.Add(resta == 0 ? $"  mentoria: apaguei os {meus.Count} grupo(s) \"Vaz\" antigos (mentores abaixo da regra)"
                                           : $"  mentoria: tentei apagar {meus.Count} grupo(s) \"Vaz\", ainda restam {resta}");
                        if (resta > 0) Auditor.Alertas.Add($"[ATENÇÃO] mentoria: {resta} grupo(s) \"Vaz\" não foram apagados");
                        else GravarEstado(hoje);
                        fim();
                    }));
                    return;
                }
                foreach (var g in meus.Where(g => g.Num > 0).OrderByDescending(g => g.Num))
                    Io.SendEvent(ApagarGrupo, alvo, TypedValue.Create<DynamicNumber>(DynamicNumber.Create<int>((int)g.Num)));
                var antes = new HashSet<long>(deles.Select(g => g.Num));
                Depois(0.5f, () =>
                {
                    try { foreach (var _ in plano) Io.SendEvent(NovoGrupo, alvo, Nada()); }
                    catch (Exception ex) { rel.Add("  mentoria: erro a criar grupos: " + ex.Message); fim(); return; }
                    Depois(0.6f, () => Grupos(eq, (depois, _) =>
                    {
                        var novos = depois.Where(g => !antes.Contains(g.Num)).OrderBy(g => g.Num).ToList();
                        int k = 0;
                        Encher();
                        void Encher()
                        {
                            if (k >= plano.Count || k >= novos.Count) { Depois(0.8f, () => Conferir()); return; }
                            var gr = plano[k]; var alvoG = novos[k]; k++;
                            var pessoas = new Il2CppSystem.Collections.Generic.List<TypedValue>();
                            foreach (var j in gr.Membros) pessoas.Add(TypedValue.CreateCopyFrom(j.Pessoa));
                            var valor = TypedValue.Create<Il2CppSystem.Collections.Generic.List<TypedValue>>(pessoas);
                            string e2 = NovoEscopo();
                            Segurar(e2 + ".group", alvoG.G, 10f);
                            Escutar(e2 + ".group.SelectedPlayers", _ => { }, 4f);
                            Depois(0.4f, () =>
                            {
                                Falhas.Tentar("escolher os jogadores de um grupo de mentoria", () => Segurar(e2 + ".group.SelectedPlayers", valor, 0f));
                                Depois(0.5f, () =>
                                {
                                    try { Io.SendEvent(PorJogadores, Ref(alvoG.G), valor); Io.SendEvent(PorNome, Ref(alvoG.G), TypedValue.Create<string>(gr.Nome)); }
                                    catch (Exception ex) { rel.Add("  mentoria: erro a encher grupo: " + ex.Message); }
                                    Depois(0.3f, Encher);
                                });
                            });
                        }
                        void Conferir() => Grupos(eq, (fin, _) =>
                        {
                            int ok = 0;
                            foreach (var gr in plano)
                            {
                                var ids = gr.Membros.Select(m => m.PessoaId).OrderBy(x => x).ToList();
                                bool certo = fin.Any(g => g.Nome == gr.Nome && g.Ids.OrderBy(x => x).SequenceEqual(ids));
                                if (certo) ok++;
                                rel.Add($"  {(certo ? "OK" : "NÃO PEGOU")} {gr.Nome}: {gr.Motivo}");
                                if (!certo) Auditor.Alertas.Add($"[ATENÇÃO] mentoria: grupo \"{gr.Nome}\" não ficou como planeado no jogo");
                            }
                            rel.Add($"  mentoria: {ok} de {plano.Count} grupos confirmados no jogo");
                            if (ok > 0) GravarEstado(hoje);
                            fim();
                        });
                    }));
                });
            }
            catch (Exception ex) { rel.Add("  mentoria: erro " + ex.Message); fim(); }
        });
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using FM.GamePlugin;
using FM.UI;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using UnityEngine;
using UnityEngine.UIElements;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// Calendário semanal da equipa: lê jogos e eficácia tática, monta a semana pensando em
/// evolução dos jogadores (+1–2 sessões da área tática mais fraca) e grava no jogo.
internal sealed class SemanaPlano
{
    public Equipe Eq;
    public DateOnly Hoje, Segunda;
    public List<DateOnly> Jogos = new();
    public List<(string Area, int Sessao, int Geral, int Treino)> Areas = new();
    public string[][] Atual;                // nomes que o jogo mostra hoje (7 dias × 3)
    public int[][] Dias;                    // plano novo (ids de sessão)
    public TypedValue Calendario;           // alvo dos eventos de escrita
    public string Info = "";
    public TypedValue Agenda, Controle;     // agenda personalizada com o nome da semana
    public string NomeAgenda;
    // todos os fatores da página Eficácia táctica (além das 8 áreas): caminho → (nome pt, geral, contribuição do treino, variação ~2 semanas)
    public List<(string Caminho, string Nome, string Tipo, int Geral, int Treino, int? Delta)> Fatores = new();
    public Dictionary<int, int?> DeltaArea = new();
    public List<string> Ajustes = new();
    public int? Habituais;                  // quantos dos que costumam jogar estão no onze posto (só equipa principal)
    public string LeituraDeLado;            // v1.28.0: porque não uso a eficácia lida hoje
}

internal static class Semana
{
    // ---- sessões (ids do jogo) ----
    const int Desenvolvimento = 200, Ataque = 201, Defesa = 202, Posse = 203;
    const int Descanso = 300, Recuperacao = 301, CondicaoLeve = 302, Jogo = 500, Coesao = 400;
    // v1.4.0: o jogo só aceita 1 sessão de CADA preparação por semana (training_sessions.jsb) e tem Escanteios (106) e Livres (107)
    // para o principal. O rodízio agora continua de semana para semana (antes reiniciava → semana de 1 jogo usava sempre a mesma).
    static readonly int[] PreparacaoRodizio = { 101, 106, 104, 102, 107, 105, 100, 103 };
    static readonly int[] BolaSenior = { Posse, Ataque, Defesa };
    static readonly int[] BolaJovens = { 232, 230, 233, 231, 237, 220, 224 };

    static readonly string[] AreasCampo = { "PassingStyle", "BuildUpStrategy", "ChanceCreation", "InPossessionShape", "LineOfEngagement", "PressingIntensity", "PressingTrap", "OutOfPossessionShape" };
    static readonly string[] AreasPt = { "Estilo de passe", "Construção", "Criação de oportunidades", "Forma com bola", "Linha de pressão", "Intensidade da pressão", "Armadilha de pressão", "Forma sem bola" };

    public static string NomeSessao(int id) => id switch
    {
        0 => "Táctico: Estilo de passe", 1 => "Táctico: Construção", 2 => "Táctico: Criação de oportunidades", 3 => "Táctico: Forma com bola",
        4 => "Táctico: Linha de pressão", 5 => "Táctico: Intensidade da pressão", 6 => "Táctico: Armadilha de pressão", 7 => "Táctico: Forma sem bola",
        100 => "Prep.: Evitar pressão", 101 => "Prep.: Progressão", 102 => "Prep.: Último terço", 103 => "Prep.: Bloco defensivo",
        104 => "Prep.: Posicionamento defensivo", 105 => "Prep.: Pressão defensiva", 106 => "Prep.: Cantos", 107 => "Prep.: Livres", 108 => "Prep.: Penáltis",
        200 => "Desenvolvimento individual", 201 => "Trabalho de bola ofensivo", 202 => "Trabalho de bola defensivo", 203 => "Trabalho de bola de posse",
        220 => "Ataque equilibrado", 224 => "Defesa equilibrada", 230 => "Técnico: criação", 231 => "Técnico: finalização", 232 => "Técnico: retenção",
        233 => "Técnico: defesa rasteira", 237 => "Transição: progredir",
        400 => "Coesão de grupo", 300 => "Descanso", 301 => "Recuperação", 302 => "Condição física leve", 303 => "Condição física", 304 => "Condição física pesada", 500 => "JOGO",
        _ => "sessão " + id,
    };

    static DateOnly DeValor(long v) => new DateOnly((int)(v >> 17), 1, 1).AddDays((int)((v >> 8) & 0x1FF) - 1);
    static long Valor(DateOnly d) => ((long)d.Year << 17) | ((long)d.DayOfYear << 8);
    /// Data atual do jogo (null se não houver save aberto).
    /// v1.25.0: a data do jogo e a chave da carreira (clube + treinador), lidas ao mesmo tempo. Chave nula = o jogo não disse.
    public static void LerCarreira(Action<DateOnly?, string> pronto)
    {
        const string dia = "Game.CurrentGameDay", raiz = "Human.Club.TransferActivity";
        LerTodos(new[] { dia, raiz }, v =>
        {
            DateOnly? d = null; string chave = null;
            try
            {
                d = DeTexto(Texto(Pegar(v, dia)) ?? Pegar(v, dia)?.ToString());
                long? clube = RefCampo(Pegar(v, raiz), 1668052322u), eu = RefCampo(Pegar(v, raiz), 1348620377u);
                if (clube > 0 && eu > 0) chave = $"{clube}-{eu}";
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Treino] carreira: " + e.Message); }
            pronto(d, chave);
        });
    }

    public static void LerHoje(Action<DateOnly?> pronto)
    {
        LerTodos(new[] { "Game.CurrentGameDay" }, topo =>
        {
            DateOnly? d = null;
            Falhas.Tentar("ler a data do jogo", () => d = DeTexto(Texto(Pegar(topo, "Game.CurrentGameDay")) ?? Pegar(topo, "Game.CurrentGameDay")?.ToString()));
            // v1.35.6: um erro de quem pediu a data passava por "não há data". Continua a receber null para fechar o pedido, mas fica registado
            if (!Falhas.Tentar("passo a seguir à data do jogo", () => pronto(d)) && d != null) pronto(null);
        });
    }

    /// v1.30.0: uma data solta do jogo; null se vier vazia (o jogo usa 1900 para "nenhuma").
    internal static DateOnly? Data(TypedValue v)
    {
        try { return DeTexto(Texto(v) ?? v?.ToString()) is DateOnly d && d.Year > 1900 ? d : null; } catch { return null; }      // sem aviso: o campo não traz uma data, que é o que null quer dizer
    }

    static DateOnly SegundaDe(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    static DateOnly? DeTexto(string t)
    {
        foreach (var p in new string((t ?? "").Select(c => char.IsDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (long.TryParse(p, out var v) && v > 16777216) return DeValor(v);
        return null;
    }

    static TypedValue Navegar(TypedValue v, string caminho)
    {
        foreach (var parte in caminho.Split('.')) { v = CampoN(v, parte); if (v == null) return null; }
        return v;
    }

    // ---------------- leitura ----------------
    public static void Ler(Equipe eq, Action<List<SemanaPlano>> pronto2)
    {
        string e = NovoEscopo();
        var plano = new SemanaPlano { Eq = eq };
        void pronto(SemanaPlano p1)
        {
            var lista = new List<SemanaPlano> { p1 };
            if (p1.Dias != null)
            {
                var p2 = new SemanaPlano { Eq = eq, Hoje = p1.Hoje, Segunda = p1.Segunda.AddDays(7), Jogos = p1.Jogos, Areas = p1.Areas, Calendario = p1.Calendario, Fatores = p1.Fatores, DeltaArea = p1.DeltaArea, LeituraDeLado = p1.LeituraDeLado };
                Planear(p2);
                lista.Add(p2);
            }
            pronto2(lista);
        }
        LerTodos(new[] { "Game.CurrentGameDay", "Human", "Human.Team.IsFirstTeam" }, topo =>
        {
            var hoje = DeTexto(Texto(Pegar(topo, "Game.CurrentGameDay")) ?? Pegar(topo, "Game.CurrentGameDay")?.ToString());
            if (!hoje.HasValue) { plano.Info = "sem data do jogo"; pronto(plano); return; }
            plano.Hoje = hoje.Value;
            var seg = SegundaDe(hoje.Value);
            plano.Segunda = (seg.AddDays(6).DayNumber - hoje.Value.DayNumber < 3) ? seg.AddDays(7) : seg; // como o jogo: semana quase no fim → próxima
            Segurar(e + ".team", eq.Ref);
            Segurar(e + ".Human", Pegar(topo, "Human"));
            Segurar(e + ".Boolean", Pegar(topo, "Human.Team.IsFirstTeam"));
            Segurar(e + ".InPossession", Pegar(topo, "Human.Team.IsFirstTeam"));
            Segurar(e + ".previousamount", TypedValue.Create(-1));
            Segurar(e + ".futureamount", TypedValue.Create(0));
            Segurar(e + ".fixturepadding", TypedValue.Create(false));
            Segurar(e + ".yearindex", TypedValue.Create(0));
            LerTodos(new[] { e + ".team.FixtureList", e + ".team.Tactic", e + ".team.TeamTraining.CurrentWeekTraining", e + ".Human.TrainingCalendar" }, v =>
            {
                foreach (var f in Linhas(Pegar(v, e + ".team.FixtureList")))
                {
                    long? d = RefCampo(f, 1717859429u);
                    if (d.HasValue) plano.Jogos.Add(DeValor(d.Value));
                }
                plano.Calendario = Pegar(v, e + ".Human.TrainingCalendar");
                var semana = Linhas(Pegar(v, e + ".team.TeamTraining.CurrentWeekTraining"));
                // CurrentWeekTraining é sempre a semana de HOJE; só serve de comparação se for a que vamos planear
                if (semana.Count >= 28 && plano.Segunda == SegundaDe(plano.Hoje))
                    plano.Atual = Enumerable.Range(0, 7).Select(i => new[] { 1, 2, 3 }.Select(k => LimparNome(Texto(semana[i * 4 + k])) ?? "").ToArray()).ToArray();
                var tatica = Pegar(v, e + ".team.Tactic");
                if (tatica == null) { Planear(plano); pronto(plano); return; }
                Segurar(e + ".T", tatica);
                ContarHabituais(eq, n => LerTodos(new[] { e + ".T.TacticalEffectiveness" }, w =>
                {
                    plano.Habituais = n;
                    var ef = Pegar(w, e + ".T.TacticalEffectiveness");
                    for (int i = 0; i < 8; i++)
                    {
                        int geral = (int)(Numero(Navegar(ef, $"TacticalUnderstanding.{AreasCampo[i]}.OverallEffectiveness.MaxValue")) ?? -1);
                        int treino = (int)(Numero(Navegar(ef, $"TacticalUnderstanding.{AreasCampo[i]}.TrainingContribution.MaxValue")) ?? -1);
                        plano.Areas.Add((AreasPt[i], i, geral, treino));
                    }
                    try { LerFatores(plano, ef); } catch (Exception ex) { plano.Info += " (fatores: " + ex.Message + ")"; }
                    Planear(plano);
                    pronto(plano);
                }));
            });
        });
    }

    /// Quantos dos que costumam jogar (escalacao-habituais.txt, do último save) estão no onze posto agora. null = não se sabe.
    static void ContarHabituais(Equipe eq, Action<int?> pronto)
    {
        var quem = new HashSet<long>();
        if (eq.Principal) Falhas.LerMemoria("titulares habituais", System.IO.Path.Combine(Plugin.Pasta, "escalacao-habituais.txt"), t => { foreach (var l in t) if (long.TryParse(l, out var id)) quem.Add(id); });
        if (quem.Count == 0) { pronto(null); return; }
        Tatica.Selecao(eq, 11, (_, s) => pronto(s.Count < LugaresRegra.Minimo ? null : s.Count(x => quem.Contains(x.Id))));
    }

    // ---------------- página Eficácia táctica completa ----------------
    static readonly HashSet<string> despejado = new();
    static string ArqHist => Carreira.Arq("eficacia-historico.csv");

    // nomes internos confirmados no save (eficacia-campos-*.txt, 10/12/2026)
    static readonly Dictionary<string, (string Nome, string Tipo)> Mapa = new()
    {
        [""] = ("Eficácia global", "GRUPO"),
        ["TacticalUnderstanding"] = ("Cartão Entendimento táctico", "GRUPO"),
        ["TacticalUnderstanding.TacticalAbilityKeyFactor"] = ("Capacidade táctica do jogador", "CAPTAT"),
        ["TacticalUnderstanding.TacticalComplexity"] = ("Complexidade táctica (informativo)", "COMPLEX"),
        ["PlayerAbility"] = ("Cartão Capacidade do jogador", "GRUPO"),
        ["PlayerAbility.CapabilityKeyFactor"] = ("Capacidade do jogador", "CAP"),
        ["PlayerAbility.RoleSuitabilityKeyFactor"] = ("Aptidão para a função", "APT"),
        ["PlayerBuyIn"] = ("Cartão Adesão do jogador", "GRUPO"),
        ["PlayerBuyIn.ManagerSupportKeyFactor"] = ("Apoio ao treinador", "APOIO"),
        ["PlayerBuyIn.TeammateAndStaffRelationshipsKeyFactor"] = ("Relações com colegas e equipa técnica", "REL"),
        ["PlayerBuyIn.ManagerTendenciesKeyFactor"] = ("Tendências do treinador", "TEND"),
        ["NextMatchInformation"] = ("Cartão Informações sobre o próximo adversário", "GRUPO"),
        ["NextMatchInformation.QualityOfReportKeyFactor"] = ("Qualidade do relatório do adversário", "ADV"),
        ["NextMatchInformation.OppositionPlayerKnowledgeKeyFactor"] = ("Conhecimento dos jogadores adversários", "ADV"),
    };

    static (string Nome, string Tipo)? Traduzir(string caminho)
    {
        if (Mapa.TryGetValue(caminho, out var m)) return m;
        if (caminho.EndsWith(".AsKeyFactor")) return null;          // repetição das 8 áreas / da complexidade
        return (caminho + " (novo, sem regra)", "OUTRO");            // aparece no relatório para eu mapear
    }

    static void LerFatores(SemanaPlano p, TypedValue ef)
    {
        var achados = new List<(string Caminho, int Geral, int Treino)>();
        var despejo = new List<string>();
        void Andar(TypedValue v, string caminho, int prof)
        {
            var r = ComoRegistro(v);
            if (r == null || prof > 6) { if (prof > 0) despejo.Add($"{caminho} = {Texto(v) ?? v?.ToString()}"); return; }
            var en = r.GetEnumerator();
            var filhos = new List<(string, TypedValue)>();
            while (en.MoveNext()) filhos.Add((NomeCampo(en.Current.Key) ?? en.Current.Key.ToString(), en.Current.Value));
            var ov = filhos.FirstOrDefault(f => f.Item1 == "OverallEffectiveness").Item2;
            if (ov != null && caminho.Length > 0)
            {
                int g = (int)(Numero(CampoN(ov, "MaxValue")) ?? -1);
                int t = (int)(Numero(CampoN(filhos.FirstOrDefault(f => f.Item1 == "TrainingContribution").Item2, "MaxValue")) ?? -1);
                achados.Add((caminho, g, t));
            }
            foreach (var (n, fv) in filhos) Andar(fv, caminho.Length == 0 ? n : caminho + "." + n, prof + 1);
        }
        Andar(ef, "", 0);
        int global = (int)(Numero(Navegar(ef, "OverallEffectiveness.MaxValue")) ?? -1);
        if (global >= 0) achados.Insert(0, ("", global, -1));
        if (despejado.Add(p.Eq.Nome))
            try { System.IO.File.WriteAllLines(System.IO.Path.Combine(Plugin.Pasta, $"eficacia-campos-{(p.Eq.Principal ? "principal" : "sub20")}.txt"), despejo); } catch { }      // sem aviso: é só diagnóstico

        // histórico para a tendência (~2 semanas, como o "Comparar alterações desde" do jogo)
        var hist = new List<(int Dia, string Eq, string Cam, int V)>();
        bool histLido = Falhas.LerMemoria("histórico da eficácia", ArqHist, t =>
        {
            foreach (var l in t) { var c = l.Split(';'); if (c.Length == 4 && int.TryParse(c[0], out var d) && int.TryParse(c[3], out var v)) hist.Add((d, c[1], c[2], v)); }
        });
        int hoje = p.Hoje.DayNumber;
        var daEquipa = hist.Where(h => h.Eq == p.Eq.Nome).Select(h => (h.Dia, h.Cam, h.V)).ToList();
        var reservas = EficaciaRegra.DiasDeReservas(daEquipa);
        var (usar, porque) = EficaciaRegra.Ver(hoje, achados.GroupBy(a => a.Caminho).ToDictionary(g => g.Key, g => g.First().Geral), daEquipa, p.Habituais);
        p.LeituraDeLado = porque;
        int? Delta(string cam, int atual)
        {
            var ant = hist.Where(h => h.Eq == p.Eq.Nome && h.Cam == cam && h.Dia <= hoje - 10 && !reservas.Contains(h.Dia)).OrderByDescending(h => h.Dia).FirstOrDefault();
            return ant.Cam == null || atual < 0 ? null : atual - ant.V;
        }
        var novas = new List<string>();
        if (p.Habituais is int nh && !daEquipa.Any(h => h.Dia == hoje)) novas.Add($"{hoje};{p.Eq.Nome};{EficaciaRegra.Marca};{nh}");
        foreach (var (cam, lido, t) in achados)
        {
            int g = usar != null && usar.TryGetValue(cam, out var u) ? u : lido;
            if (!hist.Any(h => h.Dia == hoje && h.Eq == p.Eq.Nome && h.Cam == cam)) novas.Add($"{hoje};{p.Eq.Nome};{cam};{lido}");      // no histórico fica sempre o que o jogo mostrou
            int area = Array.FindIndex(AreasCampo, a => cam.EndsWith("." + a) && cam.Contains("TacticalUnderstanding"));
            if (area >= 0) { p.DeltaArea[area] = Delta(cam, g); int ia = p.Areas.FindIndex(a => a.Sessao == area); if (usar != null && ia >= 0) p.Areas[ia] = (p.Areas[ia].Area, area, g, p.Areas[ia].Treino); continue; }
            var tr = Traduzir(cam);
            if (tr == null) continue;
            p.Fatores.Add((cam, tr.Value.Nome, tr.Value.Tipo, g, t, Delta(cam, g)));
        }
        if (novas.Count > 0 && histLido) Falhas.Tentar("gravar o histórico da eficácia", () => System.IO.File.AppendAllLines(ArqHist, novas));      // sem o ler, repetia linhas
    }

    // ---------------- regras ----------------
    public static int MaxTaticas = 2;   // v1.8.0: já não limita (semana cheia); mantido só para ler afinacao.txt antiga
    public static int CondicaoMedia = 100;
    /// O NORTE: média dos 4 cartões da Eficácia táctica da equipa principal (entendimento, capacidade, adesão, adversário). NaN = não lido.
    public static double EficaciaPrincipal = double.NaN;
    public static string EficaciaDetalhe = "";   // condição média do plantel no momento do ciclo

    static readonly string[] Cartoes = { "TacticalUnderstanding", "PlayerAbility", "PlayerBuyIn", "NextMatchInformation" };

    static void Planear(SemanaPlano p)
    {
        if (p.Eq.Principal)
        {
            var c = Cartoes.Select(k => p.Fatores.FirstOrDefault(f => f.Caminho == k)).Where(f => f.Caminho != null && f.Geral >= 0).ToList();
            if (c.Count == 4)
            {
                EficaciaPrincipal = c.Average(f => f.Geral);
                EficaciaDetalhe = string.Join(", ", c.Select(f => $"{f.Nome.Replace("Cartão ", "")} {f.Geral}"));
            }
        }
        bool jovens = !p.Eq.Principal;
        // v1.8.0 — semana CHEIA (pedido do usuário, 14/12/2026): os 3 turnos (S1/S2/S3) são usados todos os dias.
        // A eficácia táctica (Entendimento táctico pesa ~50% da eficácia global) vem das sessões táticas DEDICADAS
        // (peso 1,0; qualquer outra conta 0,33 — contribuicao-do-treino.json). A v1.7 só punha 2–3 táticas e
        // Descanso no S3 de todos os dias → o entendimento estagnou em ~60 ("Bom"). Agora ~9–12 táticas/semana
        // (limite do jogo: 16 táticas, 8 por área), distribuídas com mais peso para as áreas mais fracas.
        // Descanso só quando o plantel está cansado (condição média); o cansaço individual vai para Meia Intensidade.
        int Peso((string Area, int Sessao, int Geral, int Treino) a) => a.Geral + 2 * Math.Min(0, p.DeltaArea.TryGetValue(a.Sessao, out var d) ? d ?? 0 : 0);
        var areas = p.Areas.Where(a => a.Geral >= 0).Select(a => (a.Sessao, Peso: Peso(a))).ToList();
        if (areas.Count == 0) areas = Enumerable.Range(0, 8).Select(i => (i, 50)).ToList();
        p.Ajustes.Clear();
        var validos = p.Fatores.Where(f => f.Geral >= 0 && f.Tipo != "GRUPO" && f.Tipo != "COMPLEX" && f.Tipo != "OUTRO").ToList();
        int minimo = validos.Count > 0 ? validos.Min(f => f.Geral) : 100;
        bool Fraco(string tipo) => validos.Any(f => f.Tipo == tipo && (f.Geral < 70 || f.Geral <= minimo + 2 || (f.Delta ?? 0) <= -5));
        bool coesao = Fraco("REL") || Fraco("APOIO");
        bool adversario = Fraco("ADV");
        int cond = CondicaoMedia;
        // nível de carga pelo cansaço do plantel: 2 = cheio, 1 = S3 vira Recuperação, 0 = S3 vira Descanso
        int carga = cond >= 85 ? 2 : cond >= 75 ? 1 : 0;
        p.Ajustes.Add(carga == 2 ? $"plantel em forma (condição média {cond}%) → 3 turnos de trabalho"
                    : carga == 1 ? $"plantel algo cansado (condição média {cond}%) → S3 dos dias livres vira Recuperação"
                    : $"plantel cansado (condição média {cond}%) → S3 vira Descanso até recuperar");
        if (p.LeituraDeLado != null) p.Ajustes.Add(p.LeituraDeLado);
        if (coesao) p.Ajustes.Add("relações/adesão fracas → Coesão de Grupo nos dias pós-jogo (máx. 2 por semana)");
        if (adversario) p.Ajustes.Add("conhecimento do adversário fraco → preparação também 2 dias antes do jogo");

        // escolha da área tática: a de menor (eficácia + 7 × vezes já usada na semana); máx. 8 por área, 16 no total
        var usos = new Dictionary<int, int>();
        int totalTat = 0;
        int? Tatica()
        {
            if (totalTat >= Catalogo.MaxTaticoSemana) return null;
            var c = areas.Where(a => usos.GetValueOrDefault(a.Sessao) < 8).OrderBy(a => a.Peso + 7 * usos.GetValueOrDefault(a.Sessao)).Select(a => (int?)a.Sessao).FirstOrDefault();
            if (c.HasValue) { usos[c.Value] = usos.GetValueOrDefault(c.Value) + 1; totalTat++; }
            return c;
        }
        int Tat(int alternativa) => Tatica() ?? alternativa;

        int coesoes = 0, recups = 0, bola = 0, desenv = 0, fisicos = 0;
        var prepsUsadas = new HashSet<int>();
        int prep = (int)((p.Segunda.DayNumber / 7) % PreparacaoRodizio.Length);   // continua o rodízio entre semanas
        int Prep()
        {
            for (int k = 0; k < PreparacaoRodizio.Length; k++)
            {
                int id = PreparacaoRodizio[prep++ % PreparacaoRodizio.Length];
                if (prepsUsadas.Add(id)) return id;      // o jogo só aceita 1 de cada preparação por semana
            }
            return Tat(Desenvolvimento);
        }
        int Recup(int alternativa) { if (recups >= 7) return alternativa; recups++; return Recuperacao; }
        var (bolaLista, motivoBola) = Necessidade.Ordenar(jovens ? BolaJovens : BolaSenior);
        p.Ajustes.Add("sessões de bola pela necessidade do elenco (tabela oficial do jogo): " + motivoBola);
        int Bola() => bolaLista[bola++ % bolaLista.Length];
        int Dev() { desenv++; return Desenvolvimento; }
        // S3 dos dias livres conforme o cansaço
        int TerceiroTurno(int trabalho) => carga == 2 ? trabalho : carga == 1 ? Recup(Descanso) : Descanso;

        p.Dias = new int[7][];
        int livres = 0, vesperas = 0;
        // v1.36.0: as sessões táticas não treinam atributos. Com todas as áreas em 60 ou mais, parte delas passa a desenvolvimento e bola
        bool crescer = p.Areas.Count(a => a.Geral >= 0) == 8 && p.Areas.Min(a => a.Geral) >= SemanaRegra.TaticaChega;
        p.Ajustes.Add(jovens ? "Sub-20: semana para crescer, só uma sessão tática" : crescer ? $"todas as áreas táticas em {SemanaRegra.TaticaChega} ou mais → mais sessões de evolução" : $"há área tática abaixo de {SemanaRegra.TaticaChega} → semana com mais tática");
        for (int d = 0; d < 7; d++)
        {
            var dia = p.Segunda.AddDays(d);
            if (p.Jogos.Contains(dia)) { p.Dias[d] = new[] { Jogo, Jogo, Jogo }; continue; }
            int? ate = p.Jogos.Where(j => j > dia).Select(j => j.DayNumber - dia.DayNumber).Cast<int?>().Min();
            int? desde = p.Jogos.Where(j => j < dia).Select(j => dia.DayNumber - j.DayNumber).Cast<int?>().Min();
            bool livre = desde != 1 && ate is not (1 or 2);
            if (livre) livres++;
            bool fisico = livre && fisicos == 0 && carga == 2 && cond >= 92 && (ate == null || ate >= 4);      // 1 físico leve por semana
            var molde = SemanaRegra.Dia(jovens, crescer, desde, ate, livres, coesao && coesoes < (jovens ? 1 : 2), adversario, vesperas == 0, fisico, carga);
            if (desde != 1 && ate == 1) vesperas++;
            p.Dias[d] = new int[3];
            for (int k = 0; k < 3; k++)
            {
                int id = molde[k] switch
                {
                    SemanaRegra.Turno.Recuperar => Recup(Descanso), SemanaRegra.Turno.Descansar => Descanso, SemanaRegra.Turno.Preparar => Prep(),
                    SemanaRegra.Turno.Coesao => Coesao, SemanaRegra.Turno.Fisico => CondicaoLeve, SemanaRegra.Turno.Individual => Dev(),
                    SemanaRegra.Turno.Bola => Bola(), _ => Tat(Desenvolvimento),
                };
                if (id == Coesao) coesoes++;
                if (id == CondicaoLeve) fisicos++;
                // 3.º turno dos dias sem jogo à volta: com o plantel cansado passa a recuperação ou descanso
                if (k == 2 && desde != 1 && ate != 1 && id != CondicaoLeve && carga < 2) id = TerceiroTurno(id);
                p.Dias[d][k] = id;
            }
        }
        // sem jogo na semana (pausa): nada muda — todos os dias livres
        p.Ajustes.Add($"semana: {totalTat} sessões táticas (" + string.Join(", ", usos.OrderByDescending(u => u.Value).Select(u => $"{AreasPt[u.Key]} {u.Value}")) + $"), {desenv} de desenvolvimento individual, {recups} recuperação, {coesoes} coesão");
    }

    public static IEnumerable<string> Relatorio(SemanaPlano p)
    {
        yield return $"== Semana de {p.Eq.Nome} a partir de {p.Segunda:dd/MM/yyyy} (hoje {p.Hoje:dd/MM}) {p.Info}"
                     + (p.Segunda > p.Hoje ? $" — nome no calendário: \"{NomeDaSemana(p)}\"" : " — semana já começada: o jogo não deixa renomear, só muda as sessões");
        if (p.Areas.Count > 0)
            yield return "  Eficácia tática (mais fraca primeiro): " + string.Join(", ", p.Areas.Where(a => a.Geral >= 0).OrderBy(a => a.Geral).Select(a => $"{a.Area} {a.Geral}"));
        else yield return "  Eficácia tática: não lida (sem tática) — sessões táticas padrão";
        if (p.DeltaArea.Values.Any(v => v.HasValue))
            yield return "  Tendência ~2 semanas: " + string.Join(", ", p.Areas.Select(a => $"{a.Area} {(p.DeltaArea.TryGetValue(a.Sessao, out var d) && d.HasValue ? (d > 0 ? "↑" : d < 0 ? "↓" : "=") + d : "?")}"));
        if (p.Fatores.Count > 0)
            yield return "  Outros fatores da página: " + string.Join(" | ", p.Fatores.Select(f => $"{f.Nome} {f.Geral}{(f.Delta.HasValue ? $" ({f.Delta:+0;-0;=})" : "")}"));
        else yield return "  Outros fatores da página: NÃO LIDOS (ver eficacia-campos-*.txt)";
        foreach (var a in p.Ajustes) yield return "  Ajuste: " + a;
        if (p.Dias != null)
        {
            int c = 0, f = 0, m = 0, l = 0, r = 0;
            for (int d = 0; d < 7; d++) { var x = Catalogo.Dia(p.Dias[d]); c += x.Cond; f += x.Fad; m += x.Moral; l += x.Les; r += x.Ritmo; }
            yield return $"  Carga da semana (escala do jogo, 0 = neutro): condição {c:+0;-0;0}, fadiga {f:+0;-0;0}, moral {m:+0;-0;0}, lesões {l:+0;-0;0}, ritmo {r:+0;-0;0}";
        }
        string[] nomesDia = { "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom" };
        for (int d = 0; d < 7; d++)
        {
            var dia = p.Segunda.AddDays(d);
            string agora = p.Atual == null ? "?" : string.Join(" / ", p.Atual[d].Where(x => !string.IsNullOrEmpty(x)));
            string novo = p.Dias[d][0] == Jogo ? "JOGO" : string.Join(" / ", p.Dias[d].Select(NomeSessao));
            string trava = dia <= p.Hoje ? "  (já passou, não muda)" : "";
            yield return $"  {nomesDia[d]} {dia:dd/MM}: {novo}{trava}" + (p.Atual != null ? $"   [hoje no jogo: {agora}]" : "");
        }
    }

    // ---------------- escrita ----------------
    const uint ComecarEdicao = 1222759635u, EscolherSessao = 1483633258u, ConfirmarSessao = 3824478846u, GravarSemana = 4108082463u, CancelarSemana = 4108082471u;
    const uint CampoData = 1131498817u, CampoSlot = 1382758229u, CampoTipo = 1330735726u;

    static TypedValue Dado(DateOnly? d, int? slot, int tipo)
    {
        var r = new Record();
        if (d.HasValue) r[CampoData] = TypedValue.Create<GameDate>(DataJogo(d.Value));
        if (slot.HasValue) r[CampoSlot] = TypedValue.Create(slot.Value);
        r[CampoTipo] = TypedValue.Create(tipo);
        return TypedValue.Create<Record>(r);
    }
    static unsafe GameDate DataJogo(DateOnly d) { uint v = (uint)Valor(d); return *(GameDate*)&v; }
    static TypedValue Nada() => TypedValue.Create<NullReference>(NullReference.Instance);

    /// O jogo só aceita a escrita depois de o cartão de edição do calendário DESSA equipa ter sido
    /// aberto uma vez: vai ao calendário da equipa, clica numa sessão, espera o cartão e cancela.
    public static void Preparar(Equipe eq, Action<bool> pronto)
    {
        IrPara(eq, chegou =>
        {
            if (!chegou) { pronto(false); return; }
            var celula = SessaoVisivel();
            if (celula == null) { pronto(false); return; }
            celula.SimulateButtonClick(false);
            EsperarAte(() => BotaoCancelar() != null, 6f, ok =>
            {
                if (!ok) { pronto(false); return; }
                Depois(0.6f, () => { Falhas.Tentar("fechar o calendário", () => BotaoCancelar()?.SimulateButtonClick(false)); Depois(0.2f, () => pronto(true)); });
            });
        });
    }

    public static void VoltarAoTreino() { try { BotaoLateral("Treino"); } catch { } }      // sem aviso: só não volta ao ecrã do treino

    /// Principal: menu lateral "Treino". Sub-20: "Camadas Jovens" (ou "Plantel") e escolher a equipa e o separador de treino.
    static void IrPara(Equipe eq, Action<bool> pronto)
    {
        if (eq.Principal)
        {
            BotaoLateral("Treino");
            EsperarAte(() => SessaoVisivel() != null, 10f, pronto, 0.8f);
            return;
        }
        if (!BotaoLateral("Camadas Jovens") && !BotaoLateral("Plantel")) { pronto(false); return; }
        IntPtr pedido = IntPtr.Zero;
        EsperarAte(() =>
        {
            var menu = MenuDaEquipa(eq.Nome);
            if (menu == null) return false;
            var ch = menu.m_choices;
            if (ch == null || ch.Count <= 2)
            {
                if (pedido != menu.Pointer) { pedido = menu.Pointer; menu.LoadChoices(); }
                return false;
            }
            menu.TriggerSelectionEvent(2);   // 3º item do menu da equipa = Treino
            return true;
        }, 10f, ok =>
        {
            if (!ok) { pronto(false); return; }
            EsperarAte(() => SessaoVisivel() != null, 10f, pronto, 0.8f);
        }, 0.8f);
    }

    static SIDropdown MenuDaEquipa(string nome)
    {
        SIDropdown achado = null;
        foreach (var e in Consulta("SecondaryTabDropdownButton", null).Where(Visivel))
            if (Descendentes(e).Any(x => string.Equals(LimparNome(x.TryCast<TextElement>()?.text)?.Trim(), nome, StringComparison.OrdinalIgnoreCase)))
                achado = e.TryCast<SIDropdown>() ?? achado;
        return achado;
    }

    public static int Gravar(SemanaPlano p)
    {
        var alvo = p.Calendario?.Get()?.TryCast<InteropReference>();
        if (alvo == null) return 0;
        var lista = new List<(DateOnly D, int S, int T)>();
        for (int d = 0; d < 7; d++)
        {
            var dia = p.Segunda.AddDays(d);
            if (dia <= p.Hoje || p.Dias[d].Contains(Jogo)) continue;
            for (int s = 0; s < 3; s++) lista.Add((dia, s, p.Dias[d][s]));
        }
        if (lista.Count == 0) return 0;
        var io = GameSubsystems.Get<GameInteropSubsystem>();
        try
        {
            if (p.Agenda != null && p.Controle != null && p.Segunda > p.Hoje)
            {
                var r = new Record();
                r[1702257780u] = p.Agenda;
                r[CampoData] = TypedValue.Create<GameDate>(DataJogo(p.Segunda));
                r[1832409396u] = p.Controle;
                io.SendEvent(1632595570u, alvo, TypedValue.Create<Record>(r));   // aplica a agenda com o nome
            }
            io.SendEvent(ComecarEdicao, alvo, Dado(lista[0].D, lista[0].S, lista[0].T));
            foreach (var (d, s, t) in lista)
            {
                io.SendEvent(EscolherSessao, alvo, Dado(d, s, t));
                io.SendEvent(ConfirmarSessao, alvo, Dado(null, null, t));
            }
            io.SendEvent(GravarSemana, alvo, Nada());
            return lista.Count;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[Treino] gravar semana: " + ex.Message);
            try { io.SendEvent(CancelarSemana, alvo, Nada()); } catch { }      // sem aviso: a falha que interessa já ficou registada acima
            return 0;
        }
    }

    public static string NomeDaSemana(SemanaPlano p) => $"Treino Vaz {p.Segunda:dd-MM}";

    /// Garante que existe uma agenda personalizada com o nome da semana (cria se faltar).
    public static void Nomear(SemanaPlano p, Action pronto)
    {
        if (p.Segunda <= p.Hoje) { pronto(); return; }
        string nome = NomeDaSemana(p);
        p.NomeAgenda = nome;
        Agendas(p, (lista, controle) =>
        {
            if (lista.TryGetValue(nome, out var ag)) { p.Agenda = ag; p.Controle = controle; pronto(); return; }
            string e = NovoEscopo();
            LerTodos(new[] { "Human" }, topo =>
            {
                Segurar(e + ".team", p.Eq.Ref);
                Segurar(e + ".Human", Pegar(topo, "Human"));
                LerTodos(new[] { e + ".Human.CustomTrainingSchedule" }, v =>
                {
                    var rascunho = Pegar(v, e + ".Human.CustomTrainingSchedule")?.Get()?.TryCast<InteropReference>();
                    if (rascunho == null) { Plugin.Log.LogWarning("[Treino] sem rascunho de agenda"); pronto(); return; }
                    var io = GameSubsystems.Get<GameInteropSubsystem>();
                    try { io.SendEvent(1132029239u, rascunho, Nada()); } catch (Exception ex) { Plugin.Log.LogWarning("[Treino] nova agenda: " + ex.Message); pronto(); return; }
                    string campo = e + ".Human.CustomTrainingSchedule.Name";
                    Escutar(campo, _ => { }, 3f);
                    Depois(0.4f, () =>
                    {
                        try { Segurar(campo, TypedValue.Create<string>(nome), 0f); } catch (Exception ex) { Plugin.Log.LogWarning("[Treino] nome da agenda: " + ex.Message); }
                        Depois(0.3f, () =>
                        {
                            try { io.SendEvent(827224151u, rascunho, TypedValue.Create<string>(nome)); } catch (Exception ex) { Plugin.Log.LogWarning("[Treino] criar agenda: " + ex.Message); }
                            Depois(0.6f, () => Agendas(p, (depois, c2) =>
                            {
                                if (depois.TryGetValue(nome, out var nova)) { p.Agenda = nova; p.Controle = c2; }
                                else Plugin.Log.LogWarning("[Treino] agenda \"" + nome + "\" não apareceu na lista: " + string.Join(", ", depois.Keys));
                                pronto();
                            }));
                        });
                    });
                });
            });
        });
    }

    static void Agendas(SemanaPlano p, Action<Dictionary<string, TypedValue>, TypedValue> pronto)
    {
        var achadas = new Dictionary<string, TypedValue>();
        string e = NovoEscopo();
        var data = TypedValue.Create<GameDate>(DataJogo(p.Segunda));
        LerTodos(new[] { "Human" }, topo =>
        {
            var humano = Pegar(topo, "Human");
            Segurar(e + ".team", p.Eq.Ref); Segurar(e + ".Human", humano); Segurar(e + ".date", data);
            string cal = e + ".Human.TrainingCalendar";
            LerTodos(new[] { cal + ".TrainingScheduleCategoryDropdown", cal + ".GeneralTrainingHumanControlled" }, v =>
            {
                var cats = Linhas(Pegar(v, cal + ".TrainingScheduleCategoryDropdown"));
                var controle = Pegar(v, cal + ".GeneralTrainingHumanControlled");
                if (cats.Count == 0 || controle == null) { pronto(achadas, null); return; }
                int falta = cats.Count;
                for (int i = 0; i < cats.Count; i++)
                {
                    string c = $"{e}C{i}";
                    Segurar(c + ".team", p.Eq.Ref); Segurar(c + ".Human", humano); Segurar(c + ".date", data);
                    Segurar(c + ".trainingschedulecategory", cats[i]);
                    LerTodos(new[] { c + ".Human.TrainingCalendar.TrainingSchedules" }, w =>
                    {
                        var linhas = Linhas(Pegar(w, c + ".Human.TrainingCalendar.TrainingSchedules"));
                        var cam = new List<string>();
                        for (int k = 0; k < linhas.Count; k++) { Segurar($"{c}.Row{k}", linhas[k]); cam.Add($"{c}.Row{k}.Name"); cam.Add($"{c}.Row{k}.EventData"); }
                        LerTodos(cam, x =>
                        {
                            for (int k = 0; k < linhas.Count; k++)
                            {
                                var ev = Pegar(x, $"{c}.Row{k}.EventData");
                                string nm = LimparNome(Texto(Pegar(x, $"{c}.Row{k}.Name")));
                                if (ev != null && !string.IsNullOrEmpty(nm)) achadas.TryAdd(nm, ev);
                            }
                            if (--falta == 0) pronto(achadas, controle);
                        });
                    });
                }
            });
        });
    }

    // ---------------- UI do jogo ----------------
    static void EsperarAte(Func<bool> cond, float limite, Action<bool> entao, float primeiro = 0f)
    {
        float ate = Time.unscaledTime + primeiro + limite;
        void Passo() { bool ok = false; string erro = null; try { ok = cond(); } catch (Exception e) { erro = e.Message; } if (ok) entao(true); else if (Time.unscaledTime > ate) { if (erro != null) Plugin.Log.LogWarning("[Treino] à espera de um ecrã do jogo: " + erro); entao(false); } else Depois(0.1f, Passo); }
        Depois(primeiro, Passo);
    }

    static IEnumerable<VisualElement> Raizes()
    {
        foreach (var o in UnityEngine.Object.FindObjectsByType(Il2CppInterop.Runtime.Il2CppType.Of<UIDocument>(), FindObjectsSortMode.None))
        {
            var r = o.TryCast<UIDocument>()?.rootVisualElement;
            if (r != null) yield return r;
        }
    }
    static List<VisualElement> Consulta(string nome, string classe)
    {
        var l = new List<VisualElement>();
        foreach (var r in Raizes()) { var q = UQueryExtensions.Query(r, nome, classe).ToList(); for (int i = 0; i < q.Count; i++) l.Add(q[i]); }
        return l;
    }
    static IEnumerable<VisualElement> Filhos(VisualElement e) { var h = e.hierarchy; for (int i = 0; i < h.childCount; i++) yield return h.ElementAt(i); }
    static IEnumerable<VisualElement> Descendentes(VisualElement e) { var st = new Stack<VisualElement>(); st.Push(e); while (st.Count > 0) { var x = st.Pop(); yield return x; foreach (var c in Filhos(x)) st.Push(c); } }

    static bool Visivel(VisualElement e)
    {
        if (e?.panel == null) return false;
        for (var x = e; x != null; x = x.hierarchy.parent)
        {
            var s = x.resolvedStyle;
            if (s.display == DisplayStyle.None || s.visibility == Visibility.Hidden || s.opacity < 0.05f) return false;
        }
        var b = e.worldBound;
        return b.width >= 1f && b.height >= 1f;
    }
    static bool NoTopo(VisualElement e)
    {
        var p = e?.panel?.Pick(e.worldBound.center);
        for (var x = p; x != null; x = x.hierarchy.parent) if (x.Pointer == e.Pointer) return true;
        return false;
    }

    static SIButton SessaoVisivel()
    {
        SIButton ultima = null;
        foreach (var cel in Consulta(null, "calendar-training-session-gradient-element"))
            foreach (var f in Filhos(cel))
                foreach (var x in new[] { f }.Concat(Filhos(f)))
                {
                    var b = x.TryCast<SIButton>();
                    if (b != null && b.enabledInHierarchy && Visivel(b) && NoTopo(b)) ultima = b;
                }
        return ultima;
    }

    static SIButton BotaoCancelar()
    {
        foreach (var conf in Consulta("confirm", null).Where(Visivel))
        {
            var pai = conf.hierarchy.parent;
            for (int n = 0; n < 4 && pai != null; n++, pai = pai.hierarchy.parent)
                foreach (var d in Descendentes(pai))
                    if (d.name == "cancel") { var b = d.TryCast<SIButton>(); if (b != null) return b; }
        }
        return null;
    }

    static bool BotaoLateral(string texto)
    {
        foreach (var e in Consulta("buttons-button-navigation-default", null).Where(Visivel))
            if (Descendentes(e).Any(x => string.Equals(LimparNome(x.TryCast<TextElement>()?.text)?.Trim(), texto, StringComparison.OrdinalIgnoreCase)))
            {
                var b = e.TryCast<SIButton>();
                if (b != null) { b.SimulateButtonClick(false); return true; }
            }
        return false;
    }
}

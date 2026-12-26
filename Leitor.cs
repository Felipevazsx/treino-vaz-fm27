using System;
using System.Collections.Generic;
using System.Linq;
using SI.Core;
using static TreinoVaz.Dados;

namespace TreinoVaz;

internal sealed class Equipe
{
    public string Nome;
    public long Id;
    public bool Principal, SemNome;      // SemNome: o jogo não disse o nome e "Equipe N" é só um lugar na lista
    public TypedValue Ref;
}

internal sealed class Atributo
{
    public string Nome;
    public int Valor;
    public string Categoria; // "chave", "preferivel" ou ""
    public string CategoriaBruta;
}

internal sealed class OpcaoFoco
{
    public string Nome;
    public string[] Atributos;
    public TypedValue Linha;
}

internal sealed class Jogador
{
    public string Nome, FuncaoAlvo, Posicao, Risco, FocoAtual, IntensidadeAtual, FuncaoTreino, FuncaoSemBola, Felicidade;
    public int Idade, Condicao, Ritmo;
    public long? RiscoNivel, RecomendacaoIntensidade;
    public double? Nota;
    public bool PodeFoco, PodeIntensidade, PodeFuncao;
    public TypedValue Pessoa, Treino, EstadoFoco;
    public long PessoaId, MelhorPosicao;
    public TypedValue EstadoPosicao, ListaPosicoes, EstadoSemBola, ListaSemBola;
    public List<string> Subiram = new(), Desceram = new();
    public string Personalidade = "", Hierarquia = "";
    public int Determinacao, Lideranca, Potencial;
    public bool RelatorioLido;
    public TypedValue ConversaElogio, ConversaCritica;          // primeira oferecida (só para saber se há)
    public List<TypedValue> ConversasElogio = new(), ConversasCritica = new();   // todas as oferecidas
    public List<Atributo> Atributos = new();
    public Dictionary<long, int> Familiaridade = new();   // máscara da posição → 1..20 (PositionAptitudeList)
    public TypedValue AlvoFuncao;                         // TargetRole do jogo (base para ler outras funções)
    public List<OpcaoFoco> Focos = new();
    public List<(string Nome, TypedValue Linha)> Intensidades = new();
    public Dictionary<string, string> Bruto = new();
}

internal static class Leitor
{
    static int ValorAtributo(TypedValue v)
    {
        if (v == null) return 0;
        long? n = Numero(Campo(v, 829967672u));
        if (n is null or <= 0) n = Numero(Campo(v, 1147566661u));
        if (n is null or <= 0) n = Numero(v);
        return (int)(n ?? 0);
    }

    public static int ProgN, ProgT;   // progresso da leitura da equipa atual (para o aviso no ecrã)

    public static TypedValue Humano, Jogo;
    // Identificadores de campos dentro dos registros do jogo.
    public const uint LinhaDaOpcao = 1383036740u;
    public const uint NomeDaLinha = 1903577654u;
    public const uint AtributosDoFoco = 1751740020u;

    static readonly string[] CamposJogador =
    {
        "Name", "Age", "PositionCombinedString", "Condition", "Sharpness", "InjuryRiskLevel",
        "HappinessTraining.Description", "PlayerTraining.Workload", "PlayerTraining.TrainingRating",
        "PlayerTraining.AdditionalFocus.IndividualTrainingType.Name", "PlayerTraining.AdditionalFocus.CanEdit",
        "PlayerTraining.TrainingPosition.NewPositionAndRoleRow.DisplayValue", "PlayerTraining.TrainingPosition.CanEdit",
        "PlayerTraining.OOPTraining.IndividualOOPTrainingRole.Name",
        "PlayerTraining.TrainingIntensityOrRest.IndividualTrainingIntensityRow.DisplayValue",
        "PlayerTraining.TrainingIntensityOrRest.IntensityRecommendation", "PlayerTraining.TrainingIntensityOrRest.CanEdit",
        "PlayerTraining", "PlayerTraining.AdditionalFocus", "PlayerTraining.IndividualTrainingAdditionalFocusList",
        "PlayerTraining.IndividualTrainingIntensityList", "PlayerTraining.TrainingPosition",
        "PlayerTraining.IndividualTrainingPositionList", "PlayerTraining.OOPTraining",
        "PlayerTraining.OOPTraining.PossibleIndividualOOPTrainingRoles", "UniqueId", "coachbestposition", "coachbestrole",
        "PlayerTraining.TrainingPosition.TargetRole", "PlayerTraining.ProgressReport.IncreasedAttributes",
        "Personality", "AttributeDetermination", "AttributeLeadership", "PerceivedPotentialAbility", "HierarchyInfluenceCategory", "HierarchyInfluenceCategoryString",
        "PlayerTraining.ProgressReport.DecreasedAttributes", "PositionAptitudeList",
    };

    static readonly string[] ListasAtributos = { "AttributesTechnical", "AttributesSetPieces", "AttributesMental", "AttributesPhysical", "AttributesGoalkeeping" };
    static readonly string[] CamposAtributo = { "AttributeTypeInfo.Name", "AttributeValues.PropertyValue", "AttributeTypeInfo.AttributeHighlightCategory" };

    // v1.25.2: em 01/01/2028 a lista de equipas veio vazia, ficou só a principal e o Sub-19 e o B não tiveram ciclo
    static int maisEquipas; static bool listaVazia;
    public static void Esquecer() => maisEquipas = 0;           // outra carreira pode ter menos equipas
    /// Faltam equipas (já vi mais nesta carreira) ou nomes.
    public static bool Incompletas(List<Equipe> l) => l.Count == 0 || l.Any(q => q.SemNome) || listaVazia && maisEquipas > 1;

    static readonly Dictionary<long, string> nomes = new();     // v1.25.2: nomes já lidos nesta sessão, por número da equipa

    /// v1.25.2: com o jogo ocupado o nome vem vazio. O treino precisa dele (menu do calendário, histórico por equipa): tenta 5 vezes,
    /// de 2 em 2 segundos. Quem só precisa da equipa (o onze, as vendas) usa Equipes e não espera.
    public static void EquipesComNome(Action<List<Equipe>> pronto, int tentativas = 5) => Equipes(l =>
    {
        if (tentativas > 1 && (listaVazia || Incompletas(l))) Depois(2f, () => EquipesComNome(pronto, tentativas - 1));
        else pronto(l);
    });

    public static void Equipes(Action<List<Equipe>> pronto)
    {
        string e = NovoEscopo();
        LerTodos(new[] { "Human.Club.TrainingTeams", "Human.Team", "Human.Team.UniqueId" }, topo =>
        {
            var refs = Linhas(Pegar(topo, "Human.Club.TrainingTeams"));
            listaVazia = refs.Count == 0; maisEquipas = Math.Max(maisEquipas, refs.Count);
            if (refs.Count == 0 && Pegar(topo, "Human.Team") is TypedValue t) refs.Add(t);
            long? principal = Numero(Pegar(topo, "Human.Team.UniqueId"));
            var caminhos = new List<string>();
            for (int i = 0; i < refs.Count; i++)
            {
                Segurar($"{e}.T{i}.team", refs[i]);
                caminhos.Add($"{e}.T{i}.team.Name");
                caminhos.Add($"{e}.T{i}.team.UniqueId");
                caminhos.Add($"{e}.T{i}.team.IsFirstTeam");
            }
            LerTodos(caminhos, v =>
            {
                var lista = refs.Select((r, i) =>
                {
                    long id = Numero(Pegar(v, $"{e}.T{i}.team.UniqueId")) ?? 0;
                    string nome = Dados.LimparNome(Texto(Pegar(v, $"{e}.T{i}.team.Name")));
                    if (string.IsNullOrWhiteSpace(nome)) nomes.TryGetValue(id, out nome); else if (id != 0) nomes[id] = nome;
                    bool sem = string.IsNullOrWhiteSpace(nome);
                    return new Equipe
                    {
                        Ref = r,
                        Id = id,
                        Nome = sem ? $"Equipe {i + 1}" : nome, SemNome = sem,
                        Principal = principal.HasValue ? id == principal : Verdade(Pegar(v, $"{e}.T{i}.team.IsFirstTeam")),
                    };
                }).OrderByDescending(q => q.Principal).ToList();
                pronto(lista);
            });
        });
    }

    /// v1.9.0: há jogadores para treinar? (sem clube / clube a carregar → não vale a pena começar um ciclo)
    public static void TemJogadores(Action<bool> pronto)
    {
        // mesmo caminho que a leitura normal usa (equipa segurada no escopo), para nunca dar "sem jogadores" por engano
        EquipesComNome(l =>
        {
            if (Incompletas(l)) { pronto(false); return; }
            string e = NovoEscopo();
            for (int i = 0; i < l.Count; i++) Segurar($"{e}.T{i}.team", l[i].Ref);
            var cam = l.Select((_, i) => $"{e}.T{i}.team.PlayersAvailableForTraining").ToList();
            LerTodos(cam, v => pronto(cam.Any(c => Linhas(Pegar(v, c)).Count > 0)));
        });
    }

    public static int Paralelo = 6;       // v1.9.0: jogadores lidos ao mesmo tempo (antes: um por vez)
    public static bool SemConversas;      // v1.9.0: na verificação e na repetição só da semana não preciso da oferta de conversa

    /// so = ler apenas estes jogadores (null = todos). antecipada = leitura feita enquanto outra coisa corre: não mexe na barra de progresso.
    public static void Jogadores(Equipe eq, Action<List<Jogador>> pronto, HashSet<long> so = null, bool antecipada = false)
    {
        string e = NovoEscopo();
        Segurar(e + ".team", eq.Ref);
        LerTodos(new[] { e + ".team.PlayersAvailableForTraining", e + ".team.AssistantManagerOrBestCoach", "Human", "Game" }, achado =>
        {
            Humano = Pegar(achado, "Human") ?? Humano;
            Jogo = Pegar(achado, "Game") ?? Jogo;
            var pessoas = Linhas(Pegar(achado, e + ".team.PlayersAvailableForTraining"));
            if (so != null) pessoas = pessoas.Where(x => so.Contains(RefCampo(x, 1685218662u) ?? 0)).ToList();
            var juiz = Pegar(achado, e + ".team.AssistantManagerOrBestCoach");
            var saida = new Jogador[pessoas.Count];   // mantém a ordem do jogo mesmo lendo vários ao mesmo tempo
            int seguinte = 0, lidos = 0;
            Plugin.Log.LogInfo($"[Treino] {eq.Nome}: {pessoas.Count} jogadores para ler");
            if (!antecipada) { ProgN = 0; ProgT = pessoas.Count; }
            if (pessoas.Count == 0) { pronto(new List<Jogador>()); return; }
            for (int k = 0; k < Math.Clamp(Paralelo, 1, 12); k++) Proximo();

            void Proximo()
            {
                if (seguinte >= pessoas.Count) return;
                int n = seguinte++;
                string s = $"{e}.S{n}";
                var p = pessoas[n];
                Segurar(s + ".team", eq.Ref);
                Segurar(s + ".player", p);
                Segurar(s + ".person", p);
                if (juiz != null) Segurar(s + ".judge", juiz);
                Segurar(s + ".Human", Humano);
                Segurar(s + ".Records", p);
                Segurar(s + ".Praise.ID", TypedValue.Create(Conversa.AcaoElogiar));
                Segurar(s + ".Praise.G", Jogo);
                Segurar(s + ".Criticism.ID", TypedValue.Create(Conversa.AcaoCriticar));
                Segurar(s + ".Criticism.G", Jogo);
                var caminhos = CamposJogador.Select(c => $"{s}.person.{c}").ToList();
                LerTodos(caminhos, v =>
                {
                    TypedValue Of(string c) => Pegar(v, $"{s}.person.{c}");
                    var j = new Jogador
                    {
                        Pessoa = p,
                        Nome = Dados.LimparNome(Texto(Of("Name"))) ?? "?",
                        Idade = (int)(Numero(Of("Age")) ?? 0),
                        Posicao = Texto(Of("PositionCombinedString")) ?? "",
                        Condicao = (int)(Numero(Of("Condition")) ?? -1),
                        Ritmo = (int)(Numero(Of("Sharpness")) ?? -1),
                        Risco = Texto(Of("InjuryRiskLevel")) ?? "",
                        RiscoNivel = Numero(Of("InjuryRiskLevel")),
                        Felicidade = Texto(Of("HappinessTraining.Description")) ?? "",
                        Nota = Decimal(Of("PlayerTraining.TrainingRating")),
                        FocoAtual = Texto(Of("PlayerTraining.AdditionalFocus.IndividualTrainingType.Name")) ?? "",
                        PodeFoco = Verdade(Of("PlayerTraining.AdditionalFocus.CanEdit")),
                        FuncaoTreino = Texto(Of("PlayerTraining.TrainingPosition.NewPositionAndRoleRow.DisplayValue")) ?? "",
                        PodeFuncao = Verdade(Of("PlayerTraining.TrainingPosition.CanEdit")),
                        FuncaoSemBola = Texto(Of("PlayerTraining.OOPTraining.IndividualOOPTrainingRole.Name")) ?? "",
                        IntensidadeAtual = Texto(Of("PlayerTraining.TrainingIntensityOrRest.IndividualTrainingIntensityRow.DisplayValue")) ?? "",
                        RecomendacaoIntensidade = Numero(Of("PlayerTraining.TrainingIntensityOrRest.IntensityRecommendation")),
                        PodeIntensidade = Verdade(Of("PlayerTraining.TrainingIntensityOrRest.CanEdit")),
                        Treino = Of("PlayerTraining"),
                        EstadoFoco = Of("PlayerTraining.AdditionalFocus"),
                        PessoaId = RefCampo(p, 1685218662u) ?? 0,
                        Personalidade = Texto(Of("Personality")) ?? "",
                        Hierarquia = Texto(Of("HierarchyInfluenceCategoryString")) ?? "",
                        Determinacao = ValorAtributo(Of("AttributeDetermination")),
                        Lideranca = ValorAtributo(Of("AttributeLeadership")),
                        Potencial = (int)(Numero(Of("PerceivedPotentialAbility")) ?? 0),
                        MelhorPosicao = Numero(Of("coachbestposition")) ?? 0,
                        EstadoPosicao = Of("PlayerTraining.TrainingPosition"),
                        ListaPosicoes = Of("PlayerTraining.IndividualTrainingPositionList"),
                        EstadoSemBola = Of("PlayerTraining.OOPTraining"),
                        ListaSemBola = Of("PlayerTraining.OOPTraining.PossibleIndividualOOPTrainingRoles"),
                        FuncaoAlvo = Texto(Campo(Of("PlayerTraining.TrainingPosition.TargetRole"), 909713440u)) ?? "",
                    };
                    foreach (var c in CamposJogador) j.Bruto[c] = Descrever(Of(c));
                    j.AlvoFuncao = Of("PlayerTraining.TrainingPosition.TargetRole");
                    foreach (var ap in Linhas(Of("PositionAptitudeList")))
                    {
                        long? m = Numero(Campo(ap, 1349481321u)), f = Numero(Campo(ap, 1886680684u));
                        if (m.HasValue && f.HasValue) j.Familiaridade[m.Value] = (int)f.Value;
                    }
                    foreach (var row in Linhas(Of("PlayerTraining.IndividualTrainingAdditionalFocusList")))
                    {
                        var linha = Campo(row, LinhaDaOpcao);
                        string nome = Texto(Campo(linha, NomeDaLinha));
                        string attrs = Texto(Campo(row, AtributosDoFoco)) ?? "";
                        if (string.IsNullOrWhiteSpace(nome) || linha == null) continue;
                        j.Focos.Add(new OpcaoFoco
                        {
                            Nome = nome.Trim(),
                            Linha = linha,
                            Atributos = attrs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                        });
                    }
                    foreach (var row in Linhas(Of("PlayerTraining.IndividualTrainingIntensityList")))
                    {
                        var linha = Campo(row, LinhaDaOpcao);
                        string nome = Texto(Campo(linha, NomeDaLinha));
                        if (!string.IsNullOrWhiteSpace(nome) && linha != null) j.Intensidades.Add((nome.Trim(), linha));
                    }
                    LerAtributos(s, Of("PlayerTraining.TrainingPosition.TargetRole"), j, () =>
                    {
                        saida[n] = j; lidos++; if (!antecipada) ProgN = lidos;
                        if (lidos == pessoas.Count) pronto(saida.ToList());
                        else Dados.Depois(0f, Proximo);
                    });
                });
            }
        });
    }

    // Os atributos (e se são Chave/Preferível) dependem da função: segura "rolemask" antes de ler.
    static void LerAtributos(string s, TypedValue funcaoAlvo, Jogador j, Action fim)
    {
        if (funcaoAlvo != null) Segurar(s + ".rolemask", funcaoAlvo);
        var extra = new[] { s + ".person.PlayerTraining.ProgressReport.IncreasedAttributes", s + ".person.PlayerTraining.ProgressReport.DecreasedAttributes",
                            s + ".Praise.G.Action.Items", s + ".Criticism.G.Action.Items" };
        LerTodos(ListasAtributos.Select(l => $"{s}.person.{l}").Concat(extra).ToList(), v =>
        {
            var sobe = Pegar(v, extra[0]); var desce = Pegar(v, extra[1]);
            j.RelatorioLido = sobe != null && desce != null;
            j.Subiram = Registros(sobe).Select(r => LimparNome(Texto(CampoN(r, "Name")))).Where(x => !string.IsNullOrEmpty(x)).ToList();
            j.Desceram = Registros(desce).Select(r => LimparNome(Texto(CampoN(r, "Name")))).Where(x => !string.IsNullOrEmpty(x)).ToList();
            j.ConversasElogio = Conversa.Oferecidas(Pegar(v, extra[2]));
            j.ConversasCritica = Conversa.Oferecidas(Pegar(v, extra[3]));
            j.ConversaElogio = j.ConversasElogio.FirstOrDefault();
            j.ConversaCritica = j.ConversasCritica.FirstOrDefault();
            if (SemConversas || (j.ConversaElogio != null && j.ConversaCritica != null)) { LerAtributos2(s, v, j, fim); return; }
            // a oferta de conversa às vezes chega atrasada: tenta de novo antes de desistir
            Depois(0.5f, () => LerTodos(new[] { extra[2], extra[3] }, w =>
            {
                if (j.ConversaElogio == null) { j.ConversasElogio = Conversa.Oferecidas(Pegar(w, extra[2])); j.ConversaElogio = j.ConversasElogio.FirstOrDefault(); }
                if (j.ConversaCritica == null) { j.ConversasCritica = Conversa.Oferecidas(Pegar(w, extra[3])); j.ConversaCritica = j.ConversasCritica.FirstOrDefault(); }
                LerAtributos2(s, v, j, fim);
            }, 3f));
        });
    }

    static void LerAtributos2(string s, Dictionary<string, TypedValue> v, Jogador j, Action fim)
    {
        var nos = new List<string>();
        foreach (var l in ListasAtributos)
        {
            var itens = Linhas(Pegar(v, $"{s}.person.{l}"));
            for (int i = 0; i < itens.Count; i++)
            {
                string no = $"{s}.{l}x{i}";
                Segurar(no, itens[i]);
                nos.Add(no);
            }
        }
        if (nos.Count == 0) { fim(); return; }
        LerTodos(nos.SelectMany(no => CamposAtributo.Select(c => no + "." + c)).ToList(), a =>
        {
            foreach (var no in nos)
            {
                string nome = Texto(Pegar(a, no + ".AttributeTypeInfo.Name"));
                if (string.IsNullOrWhiteSpace(nome)) continue;
                var cat = Pegar(a, no + ".AttributeTypeInfo.AttributeHighlightCategory");
                j.Atributos.Add(new Atributo
                {
                    Nome = nome.Trim(),
                    Valor = (int)(Numero(Pegar(a, no + ".AttributeValues.PropertyValue")) ?? 0),
                    CategoriaBruta = Descrever(cat),
                    Categoria = Regras.Categoria(cat),
                });
            }
            fim();
        });
    }
}

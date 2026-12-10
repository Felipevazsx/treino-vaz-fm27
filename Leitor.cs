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
    public bool Principal;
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
    public string Nome, Posicao, Risco, FocoAtual, IntensidadeAtual, FuncaoTreino, FuncaoSemBola, Felicidade;
    public int Idade, Condicao, Ritmo;
    public long? RiscoNivel, RecomendacaoIntensidade;
    public double? Nota;
    public bool PodeFoco, PodeIntensidade, PodeFuncao;
    public TypedValue Pessoa, Treino, EstadoFoco;
    public List<Atributo> Atributos = new();
    public List<OpcaoFoco> Focos = new();
    public List<(string Nome, TypedValue Linha)> Intensidades = new();
    public Dictionary<string, string> Bruto = new();
}

internal static class Leitor
{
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
        "PlayerTraining.ProgressReport.DecreasedAttributes",
    };

    static readonly string[] ListasAtributos = { "AttributesTechnical", "AttributesSetPieces", "AttributesMental", "AttributesPhysical", "AttributesGoalkeeping" };
    static readonly string[] CamposAtributo = { "AttributeTypeInfo.Name", "AttributeValues.PropertyValue", "AttributeTypeInfo.AttributeHighlightCategory" };

    public static void Equipes(Action<List<Equipe>> pronto)
    {
        string e = NovoEscopo();
        LerTodos(new[] { "Human.Club.TrainingTeams", "Human.Team", "Human.Team.UniqueId" }, topo =>
        {
            var refs = Linhas(Pegar(topo, "Human.Club.TrainingTeams"));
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
                    return new Equipe
                    {
                        Ref = r,
                        Id = id,
                        Nome = Texto(Pegar(v, $"{e}.T{i}.team.Name")) ?? $"Equipe {i + 1}",
                        Principal = principal.HasValue ? id == principal : Verdade(Pegar(v, $"{e}.T{i}.team.IsFirstTeam")),
                    };
                }).OrderByDescending(q => q.Principal).ToList();
                pronto(lista);
            });
        });
    }

    public static void Jogadores(Equipe eq, Action<List<Jogador>> pronto)
    {
        string e = NovoEscopo();
        Segurar(e + ".team", eq.Ref);
        LerTodos(new[] { e + ".team.PlayersAvailableForTraining", e + ".team.AssistantManagerOrBestCoach" }, achado =>
        {
            var pessoas = Linhas(Pegar(achado, e + ".team.PlayersAvailableForTraining"));
            var juiz = Pegar(achado, e + ".team.AssistantManagerOrBestCoach");
            var saida = new List<Jogador>();
            Plugin.Log.LogInfo($"[Treino] {eq.Nome}: {pessoas.Count} jogadores para ler");
            Proximo(0);

            void Proximo(int n)
            {
                if (n >= pessoas.Count) { pronto(saida); return; }
                string s = $"{e}.S{n}";
                var p = pessoas[n];
                Segurar(s + ".team", eq.Ref);
                Segurar(s + ".player", p);
                Segurar(s + ".person", p);
                if (juiz != null) Segurar(s + ".judge", juiz);
                var caminhos = CamposJogador.Select(c => $"{s}.person.{c}").Concat(ListasAtributos.Select(l => $"{s}.person.{l}")).ToList();
                LerTodos(caminhos, v =>
                {
                    TypedValue Of(string c) => Pegar(v, $"{s}.person.{c}");
                    var j = new Jogador
                    {
                        Pessoa = p,
                        Nome = Texto(Of("Name")) ?? "?",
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
                    };
                    foreach (var c in CamposJogador) j.Bruto[c] = Descrever(Of(c));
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
                    LerAtributos(s, v, j, () => { saida.Add(j); Dados.Depois(0.02f, () => Proximo(n + 1)); });
                });
            }
        });
    }

    static void LerAtributos(string s, Dictionary<string, TypedValue> v, Jogador j, Action fim)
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

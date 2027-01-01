namespace TreinoVaz;

/// v1.37.0: quem pode ser mentor de quem. Só contas. O profissionalismo vem do save: entre dois saves, 5 pontos a mais valeram +0,22 de habilidade por mês
/// nos jovens, e a mentoria puxa a personalidade do jovem para a do mentor. Sem esse número fica a regra antiga (determinação e texto da personalidade).
internal static class MentoriaRegra
{
    public const int ProfMentor = 14, DetComProf = 12, DetSemProf = 15, Vantagem = 2;

    public static bool PodeMentor(int idade, int det, int nivel, int? prof)
        => idade >= 24 && (prof is int p ? p >= ProfMentor && det >= DetComProf && nivel >= 1 : det >= DetSemProf && nivel >= 2);

    public static bool Serve(int? profMentor, int detMentor, int nivelMentor, int? profJovem, int detJovem, int nivelJovem)
        => profMentor is int a && profJovem is int b ? a >= b + Vantagem && detMentor >= detJovem - Vantagem : nivelMentor >= nivelJovem && detMentor >= detJovem;
}

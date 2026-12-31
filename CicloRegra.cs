namespace TreinoVaz;

/// v1.33.0: quando corre o ciclo de treino. Só contas, para se poder testar fora do jogo.
/// Antes contava 7 dias desde o último: se um ciclo caísse a uma quarta, todos os seguintes caíam a meio da semana.
internal static class CicloRegra
{
    public const int MinimoEntreCiclos = 4;      // para acertar o passo com a segunda-feira sem fazer dois ciclos colados

    /// Número da semana, de segunda a domingo (o dia 1 do calendário do .NET é uma segunda-feira, com DayNumber 0).
    static int Semana(int dia) => dia / 7;

    public static bool Vence(int ultimo, int hoje, int intervalo)
        => ultimo == 0 || hoje < ultimo || hoje - ultimo >= intervalo
           || intervalo == 7 && Semana(hoje) > Semana(ultimo) && hoje - ultimo >= MinimoEntreCiclos;

    /// Dias até ao próximo ciclo, pela mesma regra.
    public static int Faltam(int ultimo, int hoje, int intervalo)
    {
        int n = 0;
        while (n < 366 && !Vence(ultimo, hoje + n, intervalo)) n++;
        return n;
    }

    /// Com o ciclo preso à segunda-feira o intervalo real pode ser de 5 ou 6 dias; sem esta folga a conversa ficava uma semana à espera.
    public static bool ConversaCedo(int desde, int minimo) => desde < (minimo == 7 ? 5 : minimo);
}

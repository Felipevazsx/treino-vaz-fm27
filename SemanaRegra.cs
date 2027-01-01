namespace TreinoVaz;

/// v1.36.0: o molde de cada dia de treino. Só contas, sem jogo, para se poder testar fora dele.
/// Na tabela oficial do jogo (training_sessions.jsb) as sessões táticas e as de preparação não treinam nenhum atributo.
/// O Sub-20 tinha a mesma semana do principal: com dois jogos, uma só sessão que o fizesse crescer em 15.
internal static class SemanaRegra
{
    public enum Turno { Recuperar, Descansar, Coesao, Tatica, Preparar, Individual, Bola, Fisico }

    /// Abaixo disto na área mais fraca, a equipa principal volta à semana com mais tática.
    public const int TaticaChega = 60;

    /// desde/ate = dias desde o último jogo e até ao próximo (null = não há). primeiro = primeira véspera da semana. cheio = plantel em forma.
    public static Turno[] Dia(bool jovens, bool crescer, int? desde, int? ate, int livres, bool coesao, bool adversario, bool primeiro, bool fisico, int carga)
    {
        Turno s3Pos = carga == 0 ? Turno.Descansar : Turno.Recuperar;
        if (jovens)
        {
            if (desde == 1) return new[] { Turno.Recuperar, coesao && ate != 1 ? Turno.Coesao : Turno.Individual, s3Pos };
            if (ate == 1) return new[] { primeiro ? Turno.Tatica : Turno.Bola, Turno.Individual, Turno.Recuperar };      // uma tática por semana, para quem subir ao principal
            return new[] { Turno.Bola, Turno.Individual, fisico ? Turno.Fisico : Turno.Bola };
        }
        if (desde == 1 && ate == 1) return new[] { Turno.Recuperar, Turno.Preparar, Turno.Recuperar };
        if (desde == 1) return new[] { Turno.Recuperar, coesao ? Turno.Coesao : Turno.Tatica, s3Pos };
        if (ate == 1) return new[] { Turno.Preparar, Turno.Tatica, Turno.Recuperar };
        if (ate == 2) return new[] { adversario ? Turno.Preparar : Turno.Tatica, crescer ? Turno.Bola : Turno.Tatica, Turno.Individual };
        if (crescer) return new[] { Turno.Tatica, Turno.Individual, fisico ? Turno.Fisico : Turno.Bola };
        return new[] { Turno.Tatica, livres % 2 == 1 ? Turno.Individual : Turno.Bola, fisico ? Turno.Fisico : Turno.Tatica };
    }
}

namespace TreinoVaz;

/// v1.25.1: o fisioterapeuta só dá opinião sobre a intensidade que o jogador tem agora. Quando o plugin sobe um jogador, a recusa
/// aparece segundos depois, na releitura; antes ficava à espera do ciclo seguinte, com o jogador uma semana na intensidade errada.
internal static class Fisio
{
    public const int PedeMeia = 10000, PedeNormal = 10001;
    public const int MaximoPorJogador = 2;       // Dupla → Normal → Meia; mais do que isto seria um vai-e-vem

    /// v1.33.1: o risco de lesão que o jogo dá é um número. Comparado com o ecrã "Análise de Risco" no mesmo dia, o plantel todo (18/01/2026):
    /// 83 a 87 = "Fraco", 165 a 194 = "Elevado", 275 = "Alto". O "Muito Alto" não tinha ninguém nesse dia; o corte dele sai do máximo visto noutro save (385).
    /// Quase todos os titulares ficam em 275 no dia a seguir a um jogo, por isso "Alto" só tira a Dupla. Meia Intensidade é só para "Muito Alto".
    public const int RiscoAlto = 220, RiscoMuitoAlto = 330;

    /// A intensidade mais alta que o risco deixa: 1 = Meia, 2 = Normal, 3 = Dupla.
    public static int TetoRisco(long? risco) => risco >= RiscoMuitoAlto ? 1 : risco >= RiscoAlto ? 2 : 3;

    /// Índices da lista do jogo: 1 = Meia, 2 = Normal, 3 = Dupla. Só desce, só a pedido do fisio e só o que o plugin pôs neste ciclo.
    public static bool Corrige(bool postoAgora, int atual, int alvo, long? pedido, int jaFeitas)
        => postoAgora && jaFeitas < MaximoPorJogador && atual <= 3
           && alvo >= 1 && alvo < atual && (pedido == PedeMeia && alvo == 1 || pedido == PedeNormal && alvo == 2);
}

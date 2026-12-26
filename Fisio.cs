namespace TreinoVaz;

/// v1.25.1: o fisioterapeuta só dá opinião sobre a intensidade que o jogador tem agora. Quando o plugin sobe um jogador, a recusa
/// aparece segundos depois, na releitura; antes ficava à espera do ciclo seguinte, com o jogador uma semana na intensidade errada.
internal static class Fisio
{
    public const int PedeMeia = 10000, PedeNormal = 10001;
    public const int MaximoPorJogador = 2;       // Dupla → Normal → Meia; mais do que isto seria um vai-e-vem

    /// Índices da lista do jogo: 1 = Meia, 2 = Normal, 3 = Dupla. Só desce, só a pedido do fisio e só o que o plugin pôs neste ciclo.
    public static bool Corrige(bool postoAgora, int atual, int alvo, long? pedido, int jaFeitas)
        => postoAgora && jaFeitas < MaximoPorJogador && atual <= 3
           && alvo >= 1 && alvo < atual && (pedido == PedeMeia && alvo == 1 || pedido == PedeNormal && alvo == 2);
}

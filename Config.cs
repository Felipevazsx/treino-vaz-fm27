namespace TreinoVaz;

internal sealed class Config
{
    public int IdadeMaxDupla = 23;
    public int CondicaoMinimaDupla = 90;
    public int CondicaoMinimaNormal = 85;
    public bool MexerIntensidade = false;
    public bool MexerFuncoes = false;
    public bool FuncoesEvolucao = true;
    public bool Conversas = true, CriticarEvolucao = false, Semana = true;
    public bool Automatico = true; public int IntervaloDias = 7;
    public bool Promover = true, Afinar = true, Mentoria = true;
    public double ElogiarAPartir = 7.5, CriticarAte = 6.5;
    public int SubidasParaElogio = 3, QuedasParaCritica = 3;
    // v1.7.0: tempo para o jogador responder
    public int DiasMinimosFoco = 14, DiasMinimosIntensidade = 7, DiasFisioMemoria = 14, DiasEntreConversas = 7;

    /// v1.25.0: os valores com que o plugin arrancou; cada carreira parte daqui e aplica a sua afinação.
    public (double, double, int, int, int) Afinaveis
    {
        get => (ElogiarAPartir, CriticarAte, CondicaoMinimaDupla, IdadeMaxDupla, DiasMinimosFoco);
        set => (ElogiarAPartir, CriticarAte, CondicaoMinimaDupla, IdadeMaxDupla, DiasMinimosFoco) = value;
    }
}

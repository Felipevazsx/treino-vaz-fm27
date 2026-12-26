using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TreinoVaz;

/// v1.27.0: quanto custa mesmo um jogador e se cabe na verba. Só contas, sem jogo, para se poder testar fora dele.
/// Valores na moeda interna do jogo. Na falta de um dado a resposta nunca é "cabe".
internal static class CompraRegra
{
    public enum Veredito { Cabe, SoEmPrestacoes, NaoCabe, NaoDa, SemDados }

    public sealed class Dados
    {
        public bool PodePropor;                         // o jogo deixa abrir esta proposta
        public bool Contrato;                           // sem taxa: jogador livre ou em fim de contrato
        public bool? AceitaNegociar;                    // só no contrato
        public long? Verba, FolgaSemanal;               // para transferências; salários por semana (negativa = já passámos do limite)
        public long? Total, Agora;                      // compra: total garantido e o que sai já desta verba
        public long? ValorMin;                          // compra: o mínimo da avaliação do jogo
        public bool AcabaContrato;                      // pode sair sem taxa: o preço pode mesmo ser baixo
        public long? Salario, Premio, Agente;           // contrato: por semana, prémio de assinatura, comissão
        public List<string> Direcao = new();            // o que a direção não autoriza
        public string Inicio = "";
    }

    /// 1 da moeda interna = 6,95 no ecrã (R$), medido em 26/12/2026: 19 062 126 = R$132,5M.
    const double Cambio = 6.95;

    public static string Reais(long v)
    {
        var br = new CultureInfo("pt-BR"); double r = System.Math.Abs(v * Cambio); string s = v < 0 ? "-R$" : "R$";
        return r >= 1e6 ? s + (r / 1e6).ToString("0.#", br) + "M" : s + (r / 1e3).ToString("0", br) + " mil";
    }

    public static (Veredito V, string Texto) Ver(Dados d)
    {
        if (!d.PodePropor) return (Veredito.NaoDa, "o jogo não deixa fazer esta proposta");
        if (d.Contrato && d.AceitaNegociar == false) return (Veredito.NaoDa, "não aceita negociar connosco");
        var falta = new List<string>();
        if (d.Verba == null) falta.Add("verba"); if (d.FolgaSemanal == null) falta.Add("folga de salários");
        if (d.Contrato) { if (d.Salario == null) falta.Add("salário"); if (d.Premio == null) falta.Add("prémio"); if (d.Agente == null) falta.Add("agente"); }
        else { if (d.Total is null or <= 0) falta.Add("valor"); if (d.Agora == null) falta.Add("valor a pagar já"); if (!d.AcabaContrato && d.ValorMin is null or <= 0) falta.Add("avaliação do jogador"); }
        if (falta.Count > 0) return (Veredito.SemDados, "não consegui ler: " + string.Join(", ", falta));

        long total = d.Contrato ? d.Premio.Value + d.Agente.Value : d.Total.Value, agora = d.Contrato ? total : d.Agora.Value;
        string conta = d.Contrato ? $"sem taxa, mas {Reais(total)} de prémio e agente + {Reais(d.Salario.Value)}/semana" + (d.Inicio.Length > 0 ? $", {d.Inicio}" : "")
                                  : Reais(total) + (agora < total ? $" ({Reais(agora)} já, o resto em prestações)" : "") + ", fora salário, prémio e agente";
        // o jogo abre a folha com um valor simbólico em alguns jogadores (R$1,7M por quem vale R$120M): conta o mínimo da avaliação
        if (!d.Contrato && !d.AcabaContrato && total < d.ValorMin / 2) { conta = $"pelo menos {Reais(d.ValorMin.Value)} (a folha abre em {Reais(total)}, que é só simbólico), fora salário, prémio e agente"; total = agora = d.ValorMin.Value; }
        var motivos = new List<string>();
        long verba = System.Math.Max(0, d.Verba.Value);
        if (agora > verba) motivos.Add($"faltam {Reais(agora - verba)} de verba");
        // na compra o salário só se sabe a negociar: chega não haver folga nenhuma para não caber
        if (d.Contrato ? d.Salario > d.FolgaSemanal : d.FolgaSemanal <= 0) motivos.Add(d.FolgaSemanal <= 0 ? $"salários já {Reais(-d.FolgaSemanal.Value)}/semana acima do limite" : $"faltam {Reais(d.Salario.Value - d.FolgaSemanal.Value)}/semana de salários");
        if (d.Direcao.Count > 0) motivos.Add("a direção não autoriza " + string.Join(", ", d.Direcao));
        if (motivos.Count > 0) return (Veredito.NaoCabe, conta + "; " + string.Join("; ", motivos));
        return total > verba ? (Veredito.SoEmPrestacoes, conta + $"; faltam {Reais(total - verba)} para as prestações") : (Veredito.Cabe, conta);
    }

    public static string Rotulo(Veredito v) => v switch { Veredito.Cabe => "CABE", Veredito.SoEmPrestacoes => "SÓ EM PRESTAÇÕES", Veredito.NaoCabe => "NÃO CABE", Veredito.NaoDa => "NÃO DÁ", _ => "SEM DADOS" };
}

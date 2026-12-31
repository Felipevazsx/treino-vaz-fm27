using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace TreinoVaz;

/// v1.28.1: quem está ao serviço da seleção. O jogo deixa pô-lo na tática, mas ele não joga. Só contas, para se poder testar fora do jogo.
internal static class AusenciaRegra
{
    public const uint Codigo = 1264677706u, Aviso = 909657683u, Sigla = 1850366520u;       // campos de cada sinal ao lado do nome
    const long Selecao = 5; const string EntraveSelecao = "2";       // vistos no jogo em 15/01/2028 (o entrave 4 é só a idade nas equipas jovens)

    /// v1.29.2: "Não Inscrito": o jogo deixa pô-lo na tática mas não o deixa jogar (Araki, 0 minutos em dois jogos, janeiro de 2028).
    public static bool PorInscrever(IEnumerable<long?> codigos) => codigos.Any(c => c is NaoInscrito or PrazoFechado);
    const long NaoInscrito = 19, PrazoFechado = 10;
    /// v1.35.4: 10 = "Não pode ser inscrito para o próximo jogo", o prazo já fechou (Léo Maná contra o BRA, 22/02/2026). Só se conhecia o 19 e ele foi titular.
    public static string Inscricao(IEnumerable<long?> codigos) { var l = codigos.ToList(); return l.Contains(PrazoFechado) ? "2" : PorInscrever(l) ? "1" : "0"; }

    /// v1.35.2: inelegível para este jogo. Visto: 91 = emprestado que não pode defrontar o clube de origem numa taça (Allan contra o FLA, 01/02/2026). O 32 (idade nas equipas jovens) não conta.
    public static bool Inelegivel(IEnumerable<long?> codigos) => codigos.Contains(EmprestadoImpedido);
    const long EmprestadoImpedido = 91;

    /// v1.33.0: a sigla "TF" que o jogo mostra ao lado do nome: joga em dúvida até ao teste físico (Bidu, 14/01/2026).
    public static bool TesteFisico(IEnumerable<string> siglas) => siglas.Contains("TF");

    /// "0" = não está; a data de regresso (dd/MM/yyyy), se o jogo a disser; "1" = está, sem data.
    public static string NaSelecao(string entrave, IEnumerable<(long? Codigo, string Aviso)> sinais)
    {
        var s = sinais.Where(x => x.Codigo == Selecao).ToList();
        if (s.Count == 0 && entrave != EntraveSelecao) return "0";
        foreach (var x in s)
        {
            var m = Regex.Match(x.Aviso ?? "", @"(\d{1,2})/(\d{1,2})/(\d{4})");
            if (m.Success && DateTime.TryParseExact(m.Value, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
        return "1";
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace TreinoVaz;

/// v1.21.0: a decisão sobre uma proposta por um jogador nosso. Só contas, sem jogo, para se poder testar fora dele.
/// Na dúvida devolve Perguntar: nunca aceita nem recusa com um dado em falta.
internal static class PropostaRegra
{
    public enum Decisao { Aceitar, Rejeitar, Perguntar }

    public sealed class Dados
    {
        public string Jogador = "", Situacao = "", Tipo = "", Taxa = "", Salario = "";
        public long ValorBruto, TotalBruto;                 // moeda interna do jogo: valor do jogador e total da proposta
        public bool PodeAceitar, PodeRejeitar;
        public List<(string Nome, string Valor)> Extras = new(), Clausulas = new();
    }

    /// "R$1,4M" = 1 400 000; "R$77,5m" = 77 500 (m = mil); "R$475.000" = 475 000.
    public static double? Dinheiro(string s)
    {
        var m = Regex.Match(s ?? "", @"(\d[\d.]*)(?:,(\d+))?\s*(mM|MM|M|m)?(?![A-Za-z])");
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups[1].Value.Replace(".", "") + "." + (m.Groups[2].Success ? m.Groups[2].Value : "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
        return m.Groups[3].Value switch { "" => n, "m" => n * 1e3, "M" => n * 1e6, _ => null };
    }

    /// A partir deste valor (na moeda do ecrã) o jogador conta como valioso: só sai sozinho por 90%, como no relatório do diretor.
    const double Valioso = 10e6, MinimoValioso = 90;

    public static (Decisao D, string Porque) Decidir(Dados p, int minimo, IEnumerable<string> protegidos)
    {
        (Decisao, string) Perguntar(string x) => (Decisao.Perguntar, x);
        if (protegidos.Any(n => n.Length > 0 && p.Jogador.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)) return Perguntar("só sai com o teu OK");
        if (p.Situacao != "Listado") return Perguntar("não está na lista de transferências");
        if (p.Tipo != "Transferência") return Perguntar("não é uma transferência (" + p.Tipo + ")");
        string taxa = Regex.Replace(p.Taxa ?? "", "<[^>]*>", "");
        var par = Regex.Match(taxa, @"^([^()]*)(?:\(([^()]*)\))?\s*$");
        double? agora = par.Success ? Dinheiro(par.Groups[1].Value) : null, total = par.Success && par.Groups[2].Success ? Dinheiro(par.Groups[2].Value) : agora;
        if (agora == null || total == null || total <= 0 || agora > total || p.TotalBruto <= 0 || p.ValorBruto <= 0) return Perguntar("não consegui ler o valor da proposta (" + taxa + ")");
        double certo = agora.Value;
        foreach (var x in p.Extras) if (x.Nome.StartsWith("Prestações")) { if (Dinheiro(x.Valor) is double v) certo += v; else return Perguntar("não consegui ler as prestações"); }
        if (certo > total * 1.02) return Perguntar("as contas da proposta não batem certo");
        double valor = p.ValorBruto * total.Value / p.TotalBruto;       // o valor do jogador na moeda que aparece no ecrã
        double pct = 100 * certo / valor;
        string conta = $"{Curto(certo)} garantidos de {Curto(valor)} ({pct:0}%)";
        foreach (var c in p.Clausulas) if (!c.Nome.StartsWith("Contribuição")) return Perguntar("traz uma cláusula que não conheço: " + c.Nome + "; " + conta);
        if (pct < minimo) return p.PodeRejeitar ? (Decisao.Rejeitar, conta + $", abaixo do mínimo de {minimo}%") : Perguntar("não dá para rejeitar aqui; " + conta);
        if (valor >= Valioso && pct < MinimoValioso) return Perguntar($"vale muito, por menos de {MinimoValioso:0}% decides tu; " + conta);
        foreach (var c in p.Clausulas)
        {
            var paga = Dinheiro(c.Valor); var ganha = Dinheiro(p.Salario);
            if (paga == null || ganha == null || ganha <= 0) return Perguntar("não consegui ler quanto pagamos do salário; " + conta);
            if (paga > ganha * 0.3) return Perguntar($"querem que paguemos {100 * paga / ganha:0}% do salário; " + conta);
        }
        return p.PodeAceitar ? (Decisao.Aceitar, conta) : Perguntar("não dá para aceitar aqui; " + conta);
    }

    static string Curto(double v) => v >= 1e6 ? "R$" + (v / 1e6).ToString("0.##", new CultureInfo("pt-BR")) + "M" : "R$" + (v / 1e3).ToString("0.#", new CultureInfo("pt-BR")) + " mil";
}

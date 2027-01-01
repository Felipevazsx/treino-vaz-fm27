using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace TreinoVaz;

/// v1.21.0: a decisão sobre uma proposta por um jogador nosso. Só contas, sem jogo, para se poder testar fora dele.
/// v1.22.0: decide tudo. Sem um dado legível, rejeita: o jogador fica, que é o que se pode emendar. SemBotao = o jogo não deixa responder.
internal static class PropostaRegra
{
    public enum Decisao { Aceitar, Rejeitar, SemBotao, Esperar }

    public sealed class Dados
    {
        public string Jogador = "", Tipo = "", Taxa = "", Salario = "";
        public long ValorBruto, TotalBruto;                 // moeda interna do jogo: valor do jogador e total da proposta
        public bool PodeAceitar, PodeRejeitar, PodeEmprestar, ComOpcaoDeCompra;
        public bool? JogaLa;                                // v1.36.0: false = no clube que o pede há melhores na posição dele; null = não se sabe
        public int Minimo = SemConta;                       // % do valor a partir da qual sai (propostas-minimos.txt, feito pelo diretor)
        public List<(string Nome, string Valor)> Extras = new(), Clausulas = new();
    }

    /// Jogador que o diretor ainda não avaliou: só por uma proposta fora do normal.
    public const int SemConta = 200;

    /// emprestimos-clubes.txt (semanal.py): "CLUBE, o nosso número" e depois ficha, clubes onde joga. Se o nosso número não bater com o do jogo, a lista não serve e não se usa.
    public static Dictionary<long, HashSet<long>> ClubesOndeJoga(IEnumerable<string> linhas, long nosso)
    {
        var r = new Dictionary<long, HashSet<long>>(); bool certo = false;
        foreach (var l in linhas)
        {
            var c = l.Split('\t');
            if (c.Length == 2 && c[0] == "CLUBE") certo = c[1] == nosso.ToString();
            else if (c.Length == 2 && long.TryParse(c[0], out var id)) r[id] = new HashSet<long>(c[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse));
        }
        return certo ? r : null;
    }

    public static bool? JogaNo(Dictionary<long, HashSet<long>> onde, long jogador, long? clube)
        => onde != null && clube is long c && onde.TryGetValue(jogador, out var l) ? l.Contains(c) : null;

    /// "R$1,4M" = 1 400 000; "R$77,5m" = 77 500 (m = mil); "R$475.000" = 475 000.
    public static double? Dinheiro(string s)
    {
        var m = Regex.Match(s ?? "", @"(\d[\d.]*)(?:,(\d+))?\s*(mM|MM|M|m)?(?![A-Za-z])");
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups[1].Value.Replace(".", "") + "." + (m.Groups[2].Success ? m.Groups[2].Value : "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
        return m.Groups[3].Value switch { "" => n, "m" => n * 1e3, "M" => n * 1e6, _ => null };
    }

    public static (Decisao D, string Porque) Decidir(Dados p)
    {
        (Decisao, string) Nao(string x) => p.PodeRejeitar ? (Decisao.Rejeitar, x) : (Decisao.SemBotao, "não dá para rejeitar aqui; " + x);
        (Decisao, string) Sim(string x) => p.PodeAceitar ? (Decisao.Aceitar, x) : (Decisao.SemBotao, "não dá para aceitar aqui; " + x);
        if (p.Tipo.StartsWith("Empréstimo"))
            return !p.PodeEmprestar ? Nao("não é para emprestar") : p.ComOpcaoDeCompra ? Nao("empréstimo com opção de compra") : p.JogaLa == false ? Nao("nesse clube não ia jogar") : Sim("empréstimo, precisa de jogar");
        // v1.26.0: "Informações" é um clube a sondar, sem valor em cima da mesa. Quem está para sair não se recusa: afastava um comprador.
        if (p.Tipo == "Informações") return p.Minimo > 100 ? Nao($"só pediram informações e não está à venda (mínimo {p.Minimo}%)") : (Decisao.Esperar, $"pediram informações e está para sair (mínimo {p.Minimo}%); não recusei");
        if (p.Tipo != "Transferência") return Nao("tipo de proposta que não conheço (" + p.Tipo + ")");
        string taxa = Regex.Replace(p.Taxa ?? "", "<[^>]*>", "");
        var par = Regex.Match(taxa, @"^([^()]*)(?:\(([^()]*)\))?\s*$");
        double? agora = par.Success ? Dinheiro(par.Groups[1].Value) : null, total = par.Success && par.Groups[2].Success ? Dinheiro(par.Groups[2].Value) : agora;
        if (agora == null || total == null || total <= 0 || agora > total || p.TotalBruto <= 0 || p.ValorBruto <= 0) return Nao("não consegui ler o valor da proposta (" + taxa + ")");
        double certo = agora.Value;
        foreach (var x in p.Extras) if (x.Nome.StartsWith("Prestações")) { if (Dinheiro(x.Valor) is double v) certo += v; }
        if (certo > total * 1.02) return Nao("as contas da proposta não batem certo");
        double valor = p.ValorBruto * total.Value / p.TotalBruto;       // o valor do jogador na moeda que aparece no ecrã
        double pct = 100 * certo / valor;
        string conta = $"{Curto(certo)} garantidos de {Curto(valor)} ({pct:0}%, mínimo {p.Minimo}%)";
        if (pct < p.Minimo) return Nao(conta);
        foreach (var c in p.Clausulas) if (c.Nome.StartsWith("Contribuição"))
        {
            var paga = Dinheiro(c.Valor); var ganha = Dinheiro(p.Salario);
            if (paga == null || ganha == null || ganha <= 0) return Nao("não consegui ler quanto pagamos do salário; " + conta);
            if (paga > ganha * 0.5) return Nao($"querem que paguemos {100 * paga / ganha:0}% do salário; " + conta);
        }
        return Sim(conta);
    }

    static string Curto(double v) => v >= 1e6 ? "R$" + (v / 1e6).ToString("0.##", new CultureInfo("pt-BR")) + "M" : "R$" + (v / 1e3).ToString("0.#", new CultureInfo("pt-BR")) + " mil";
}

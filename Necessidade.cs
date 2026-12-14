using System;
using System.Collections.Generic;
using System.Linq;

namespace TreinoVaz;

/// v1.4.0 — escolhe as sessões de BOLA pela necessidade real do elenco, usando a tabela oficial do jogo (Catalogo):
/// cada sessão treina listas diferentes de atributos para ataque / defesa / meio / GR.
/// Nota de uma sessão = soma, por jogador, da média de peso(categoria) × (20 − valor) nos atributos que ELA treina
/// PARA O GRUPO DELE. Peso: Chave 2, Preferível 1, resto 0,25 (o jogo também sobe os outros, só não importa tanto).
/// Jovens (≤ 23) contam 1,5× — é onde a evolução rende mais.
internal static class Necessidade
{
    public static List<Jogador> Elenco = new();

    public static double Nota(Sessao s, IEnumerable<Jogador> jogs)
    {
        double total = 0;
        foreach (var j in jogs)
        {
            if (j.Atributos.Count == 0) continue;
            var lista = s.Para(Catalogo.GrupoDe(j.MelhorPosicao, j.Posicao)).Where(a => a != "(função)").ToArray();
            if (lista.Length == 0) continue;
            double soma = 0;
            foreach (var nome in lista)
            {
                var a = j.Atributos.FirstOrDefault(x => Regras.Igual(x.Nome, nome));
                if (a == null) continue;
                double peso = a.Categoria == "chave" ? 2 : a.Categoria == "preferivel" ? 1 : 0.25;
                soma += peso * Math.Max(0, 20 - a.Valor);
            }
            total += soma / lista.Length * (j.Idade > 0 && j.Idade <= 23 ? 1.5 : 1.0);
        }
        return total;
    }

    /// Ordem de uso das sessões de bola na semana: a mais necessária entra mais vezes (1ª, 2ª, 1ª, 3ª, ...).
    public static (int[] Ordem, string Motivo) Ordenar(int[] candidatas)
    {
        if (Elenco == null || Elenco.Count == 0) return (candidatas, "elenco não lido → rodízio fixo");
        var notas = candidatas.Select(id => (id, s: Catalogo.De(id))).Where(x => x.s != null)
                              .Select(x => (x.id, n: Nota(x.s, Elenco))).OrderByDescending(x => x.n).ToList();
        if (notas.Count == 0) return (candidatas, "sessões fora do catálogo → rodízio fixo");
        var ordem = new List<int>();
        for (int k = 1; k < notas.Count; k++) { ordem.Add(notas[0].id); ordem.Add(notas[k].id); }
        if (notas.Count == 1) ordem.Add(notas[0].id);
        string motivo = string.Join(", ", notas.Select(x => $"{Semana.NomeSessao(x.id)} {x.n:0}"));
        return (ordem.ToArray(), motivo);
    }
}

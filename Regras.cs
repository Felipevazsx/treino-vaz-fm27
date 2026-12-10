using System;
using System.Collections.Generic;
using System.Linq;
using SI.Core;

namespace TreinoVaz;

internal sealed class Plano
{
    public Jogador J;
    public OpcaoFoco Foco;            // null = não mexer
    public string MotivoFoco = "";
    public (string Nome, TypedValue Linha)? Intensidade;
    public string MotivoIntensidade = "";
}

/// O "cérebro": decide foco e intensidade de cada jogador.
internal static class Regras
{
    public static string Categoria(TypedValue v)
    {
        string t = (Dados.Texto(v) ?? "").ToLowerInvariant();
        if (t.Contains("key") || t.Contains("chave")) return "chave";
        if (t.Contains("prefer")) return "preferivel";
        if (long.TryParse(t, out long n)) return n == 1 ? "chave" : n == 2 ? "preferivel" : "";
        return "";
    }

    static bool Contem(string s, params string[] chaves) => chaves.Any(c => s.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);

    /// Nível de risco de lesão 0..4 (0 baixo ... 4 muito alto), venha número ou texto.
    public static int NivelRisco(Jogador j)
    {
        if (j.RiscoNivel.HasValue) return (int)Math.Clamp(j.RiscoNivel.Value, 0, 4);
        string r = j.Risco ?? "";
        if (Contem(r, "muito alto", "very high")) return 4;
        if (Contem(r, "alto", "high")) return 3;
        if (Contem(r, "elevado", "raised", "elevated")) return 2;
        if (Contem(r, "médio", "medio", "medium")) return 1;
        return 0;
    }

    /// Condição física em 0..100.
    public static int Condicao(Jogador j) => j.Condicao < 0 ? -1 : j.Condicao > 100 ? j.Condicao / 100 : j.Condicao;

    public static Plano Decidir(Jogador j, Config cfg)
    {
        var p = new Plano { J = j };

        // ---- Intensidade ----
        int risco = NivelRisco(j), cond = Condicao(j);
        string alvo, motivo;
        if (risco >= 3) { alvo = "meia"; motivo = $"risco de lesão {j.Risco}"; }
        else if (cond >= 0 && cond < cfg.CondicaoMinimaNormal) { alvo = "meia"; motivo = $"condição {cond}%"; }
        else if (risco == 2) { alvo = "normal"; motivo = "risco elevado"; }
        else if (j.Idade <= cfg.IdadeMaxDupla && (cond < 0 || cond >= cfg.CondicaoMinimaDupla)) { alvo = "dupla"; motivo = $"{j.Idade} anos, risco baixo: acelera evolução"; }
        else { alvo = "normal"; motivo = "padrão"; }
        var linha = AcharIntensidade(j, alvo);
        if (linha.HasValue && j.PodeIntensidade && !Igual(linha.Value.Nome, j.IntensidadeAtual))
        { p.Intensidade = linha; p.MotivoIntensidade = motivo; }

        // ---- Foco individual: atributo-chave mais fraco da função ----
        if (j.PodeFoco && j.Focos.Count > 0)
        {
            var chave = j.Atributos.Where(a => a.Categoria == "chave").ToList();
            var base_ = chave.Count > 0 ? chave : j.Atributos.Where(a => a.Categoria == "preferivel").ToList();
            OpcaoFoco melhor = null; Atributo fraco = null;
            foreach (var a in base_.OrderBy(a => a.Valor))
            {
                // foco que treina esse atributo; prefere o mais específico (menos atributos)
                var f = j.Focos.Where(o => o.Atributos.Any(x => Igual(x, a.Nome)))
                               .OrderBy(o => o.Atributos.Length).FirstOrDefault();
                if (f != null) { melhor = f; fraco = a; break; }
            }
            if (melhor != null && !Igual(melhor.Nome, j.FocoAtual))
            {
                p.Foco = melhor;
                p.MotivoFoco = $"{fraco.Nome} {fraco.Valor} é o atributo-chave mais fraco";
            }
        }
        return p;
    }

    static (string, TypedValue)? AcharIntensidade(Jogador j, string alvo)
    {
        string[] chaves = alvo switch
        {
            "meia" => new[] { "meia", "half" },
            "dupla" => new[] { "dupla", "double" },
            _ => new[] { "normal" },
        };
        foreach (var i in j.Intensidades)
            if (Contem(i.Nome, chaves)) return i;
        return null;
    }

    public static bool Igual(string a, string b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
}

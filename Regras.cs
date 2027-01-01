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
    public string Segurei;            // v1.7.0: mudança que eu quis fazer mas segurei para o jogador ter tempo de responder
    public TypedValue LinhaComBola, LinhaSemBola;   // null = não mexer
    public string FuncaoComBola, FuncaoSemBola, MotivoFuncao = "";
    public Evolucao.Papel PapelNovo;   // v1.6.0: função nova escolhida para evoluir (o foco passa a usar as categorias dela)
}

/// O "cérebro": decide foco e intensidade de cada jogador.
internal static class Regras
{
    const uint NomeLinha = 1903577654u;

    public static string Categoria(TypedValue v)
    {
        string t = (Dados.Texto(v) ?? "").ToLowerInvariant();
        if (t.Contains("key") || t.Contains("chave")) return "chave";
        if (t.Contains("prefer")) return "preferivel";
        if (long.TryParse(t, out long n)) return n == 2 ? "chave" : n == 1 ? "preferivel" : "";
        return "";
    }

    static bool Contem(string s, params string[] chaves) => chaves.Any(c => s.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);

    /// Nível de risco de lesão 0..4 (0 baixo ... 4 muito alto), venha número ou texto.
    public static int NivelRisco(Jogador j)
    {
        if (j.RiscoNivel.HasValue) return j.RiscoNivel >= Fisio.RiscoMuitoAlto ? 4 : j.RiscoNivel >= Fisio.RiscoAlto ? 3 : j.RiscoNivel >= 150 ? 2 : j.RiscoNivel >= 100 ? 1 : 0;
        string r = j.Risco ?? "";
        if (Contem(r, "muito alto", "very high")) return 4;
        if (Contem(r, "alto", "high")) return 3;
        if (Contem(r, "elevado", "raised", "elevated")) return 2;
        if (Contem(r, "médio", "medio", "medium")) return 1;
        return 0;
    }

    /// Condição física em 0..100.
    public static int Condicao(Jogador j) => j.Condicao < 0 ? -1 : j.Condicao > 100 ? j.Condicao / 100 : j.Condicao;

    const uint ListaDeFuncoes = 876950356u;
    const uint IdDaFuncao = 1886680684u;
    const uint PosicaoDaLinha = 1349481321u;
    const uint AtualComBola = 1484020313u;
    const uint AtualSemBola = 1177831020u;

    public static Plano Decidir(Jogador j, Config cfg, List<Lugar> lugares)
    {
        var p = new Plano { J = j };

        // ---- Funções com e sem bola: as da tática ativa ----
        if (cfg.MexerFuncoes && lugares != null && lugares.Count > 0)
        {
            var (lugarCom, lugarSem, titular) = Tatica.LugarDe(j, lugares);
            {
                string quem = titular ? "titular" : "reserva da posição";
                if (lugarCom != null && j.PodeFuncao && !string.IsNullOrEmpty(lugarCom.FuncaoComBola))
                {
                    long pos = Tatica.SoLugar(lugarCom.Posicao);
                    var atual = Dados.Campo(j.EstadoPosicao, AtualComBola);
                    bool jaEsta = Dados.Numero(Dados.Campo(atual, PosicaoDaLinha)) == pos
                                  && (Igual(Dados.Texto(Dados.Campo(atual, NomeLinha)), lugarCom.FuncaoComBola)
                                      || (j.FuncaoTreino ?? "").EndsWith(lugarCom.FuncaoComBola, StringComparison.OrdinalIgnoreCase));
                    if (!jaEsta)
                    {
                        foreach (var row in Dados.Linhas(j.ListaPosicoes))
                            foreach (var item in Dados.Linhas(Dados.Campo(row, ListaDeFuncoes)))
                            {
                                var v = Dados.Campo(item, IdDaFuncao);
                                if (p.LinhaComBola == null && Dados.Numero(Dados.Campo(v, PosicaoDaLinha)) == pos
                                    && Igual(Dados.Texto(Dados.Campo(v, NomeLinha)), lugarCom.FuncaoComBola))
                                    p.LinhaComBola = item;
                            }
                        if (p.LinhaComBola != null) p.FuncaoComBola = lugarCom.FuncaoComBola;
                    }
                }
                if (lugarSem != null && !string.IsNullOrEmpty(lugarSem.FuncaoSemBola))
                {
                    string atualSem = Dados.Texto(Dados.Campo(Dados.Campo(j.EstadoSemBola, AtualSemBola), NomeLinha)) ?? j.FuncaoSemBola;
                    if (!Igual(atualSem, lugarSem.FuncaoSemBola) && !Igual(j.FuncaoSemBola, lugarSem.FuncaoSemBola))
                    {
                        foreach (var row in Dados.Linhas(j.ListaSemBola))
                            foreach (var item in Dados.Linhas(Dados.Campo(row, ListaDeFuncoes)))
                                if (p.LinhaSemBola == null && Igual(Dados.Texto(Dados.Campo(item, NomeLinha)), lugarSem.FuncaoSemBola))
                                    p.LinhaSemBola = item;
                        if (p.LinhaSemBola != null) p.FuncaoSemBola = lugarSem.FuncaoSemBola;
                    }
                }
                p.MotivoFuncao = quem;
            }
        }

        // ---- v1.6.0: função/posição de treino para evoluir mais rápido (catálogo lido do jogo) ----
        if (cfg.FuncoesEvolucao && !cfg.MexerFuncoes) Evolucao.Decidir(j, p, lugares);

        // ---- Intensidade ----
        // Desligada por padrão: o "Risco de lesão" que o jogo expõe aqui não é o nível mostrado na tela,
        // e a tabela de Intensidade da Equipe (por condição física) já faz esse papel.
        // Ligada, segue só a recomendação do fisioterapeuta (10000 = Meia, 10001 = Normal, ...).
        // Ligada: fisioterapeuta manda primeiro; depois jovens em forma → Dupla; cansados → Meia; veteranos → Normal.
        // Os limites (idade, condição) são afinados sozinhos pelo Afinador conforme o que rende.
        // Nunca mexe em quem está em "Sem trabalho de campo ou ginásio" (repouso médico) nem em nada fora das 4 primeiras opções.
        int idxAtual = j.Intensidades.FindIndex(x => Igual(x.Nome, j.IntensidadeAtual));
        // v1.7.0: o fisio muda de ideia conforme a intensidade atual (pede Meia quando sobe, cala-se quando desce).
        // Guardo o pedido: quem teve Meia pedida pelo fisio não volta a subir antes de DiasFisioMemoria.
        if (j.RecomendacaoIntensidade == 10000) MemoriaDias.Marcar(j, "fisioMeia");
        if (j.RecomendacaoIntensidade == 10001) MemoriaDias.Marcar(j, "fisioNormal");   // v1.7.1: fisio pede Normal = teto Normal
        if (Reverter.Alvo(j) is string volta)
        {
            int k = j.Intensidades.FindIndex(x => Igual(x.Nome, volta));
            if (k >= 0 && k != idxAtual) { p.Intensidade = j.Intensidades[k]; p.MotivoIntensidade = "reposição: o ciclo anterior tirou-o do repouso médico por erro"; }
        }
        else if (cfg.MexerIntensidade && j.PodeIntensidade && j.Intensidades.Count >= 4 && idxAtual >= 1 && idxAtual <= 3 && !Auditor.Travado(j, "intensidade"))
        {
            int cond = Condicao(j);
            int alvo = -1; string motivo = "";
            if (j.RecomendacaoIntensidade == 10000) { alvo = 1; motivo = "fisioterapeuta pede Meia"; }
            else if (cond >= 0 && cond < cfg.CondicaoMinimaNormal) { alvo = 1; motivo = $"condição {cond}%"; }
            else if (j.RecomendacaoIntensidade == 10001) { alvo = 2; motivo = "fisioterapeuta pede Normal"; }
            else if (j.Idade <= cfg.IdadeMaxDupla && cond >= cfg.CondicaoMinimaDupla && j.RecomendacaoIntensidade != 10000) { alvo = 3; motivo = $"jovem ({j.Idade}) em forma ({cond}%)"; }
            else if (j.Idade >= 31 || (cond >= 0 && cond < cfg.CondicaoMinimaDupla && Igual(j.IntensidadeAtual, j.Intensidades[3].Nome))) { alvo = 2; motivo = j.Idade >= 31 ? $"veterano ({j.Idade})" : $"condição {cond}% abaixo do mínimo da dupla"; }
            int teto = Fisio.TetoRisco(j.RiscoNivel);
            if ((alvo > 0 ? alvo : idxAtual) > teto) { alvo = teto; motivo = $"risco de lesão {(teto == 1 ? "muito alto" : "alto")} ({j.RiscoNivel})"; }
            if (alvo > 0 && !Igual(j.Intensidades[alvo].Nome, j.IntensidadeAtual))
            {
                // descer (fisio / cansaço) é sempre permitido; SUBIR só se o corpo já teve tempo de responder
                int dTroca = MemoriaDias.Desde(j, "intens"), dFisio = MemoriaDias.Desde(j, "fisioMeia"), dFisioN = MemoriaDias.Desde(j, "fisioNormal");
                bool sobe = alvo > idxAtual;
                if (sobe && dFisio < cfg.DiasFisioMemoria)
                    p.Segurei = $"intensidade: queria {j.Intensidades[alvo].Nome} ({motivo}), mas o fisio pediu Meia há {dFisio} dia(s) — espero {cfg.DiasFisioMemoria}";
                else if (sobe && alvo == 3 && dFisioN < cfg.DiasFisioMemoria)
                    p.Segurei = $"intensidade: queria {j.Intensidades[alvo].Nome} ({motivo}), mas o fisio pediu Normal há {dFisioN} dia(s) — espero {cfg.DiasFisioMemoria}";
                else if (sobe && dTroca < cfg.DiasMinimosIntensidade)
                    p.Segurei = $"intensidade: queria {j.Intensidades[alvo].Nome} ({motivo}), mas mudei há {dTroca} dia(s) — espero {cfg.DiasMinimosIntensidade}";
                else { p.Intensidade = j.Intensidades[alvo]; p.MotivoIntensidade = motivo; }
            }
        }

        // ---- Foco individual ----
        // Nota de cada foco = média, nos atributos que ele treina, de peso(categoria) × espaço para crescer (20 − valor).
        // Peso: Chave 2, Preferível 1, resto 0. Média (não soma): foco amplo dilui o treino.
        // Só troca se o novo foco for >15% melhor que o atual, para não ficar mudando toda semana.
        if (j.PodeFoco && j.Focos.Count > 0 && j.Atributos.Count > 0)
        {
            string avaliacao = Memoria.Avaliar(j);
            double Nota(OpcaoFoco f)
            {
                if (f.Atributos.Length == 0 || Memoria.Bloqueado(j, f.Nome)) return 0;
                double soma = 0;
                foreach (var nome in f.Atributos)
                {
                    var a = j.Atributos.FirstOrDefault(x => Igual(x.Nome, nome));
                    if (a == null) continue;
                    string cat = p.PapelNovo == null ? a.Categoria
                               : p.PapelNovo.Chave.Contains(a.Nome) ? "chave" : p.PapelNovo.Pref.Contains(a.Nome) ? "preferivel" : "";
                    int peso = cat == "chave" ? 2 : cat == "preferivel" ? 1 : 0;
                    soma += peso * Math.Max(0, 20 - a.Valor);
                }
                double aprendido = Afinador.PesoFoco.TryGetValue(f.Nome, out var w) ? w : 1.0;   // focos que rendem mais neste save
                return soma / f.Atributos.Length * aprendido * FocoRegra.Peso(j.Idade, f.Nome);      // e os que renderam mais na idade dele
            }
            var melhor = j.Focos.Select(f => (f, n: Nota(f))).OrderByDescending(x => x.n).First();
            var atual = j.Focos.FirstOrDefault(f => Igual(f.Nome, j.FocoAtual));
            double notaAtual = atual == null ? 0 : Nota(atual);   // bloqueado → 0 → troca
            int diasFoco = Memoria.DiasNoFoco(j);
            bool focoNovo = diasFoco < cfg.DiasMinimosFoco && avaliacao == null && notaAtual > 0;   // v1.7.0: foco recente tem tempo de responder
            if (melhor.n > 0 && !Igual(melhor.f.Nome, j.FocoAtual) && melhor.n > notaAtual * 1.15 && focoNovo)
                p.Segurei = (p.Segurei == null ? "" : p.Segurei + "; ") + $"foco: {j.FocoAtual} há só {diasFoco} dia(s) (mínimo {cfg.DiasMinimosFoco}) — {melhor.f.Nome} fica para depois";
            else if (melhor.n > 0 && !Igual(melhor.f.Nome, j.FocoAtual) && melhor.n > notaAtual * 1.15)
            {
                p.Foco = melhor.f;
                var det = melhor.f.Atributos
                    .Select(n => j.Atributos.FirstOrDefault(x => Igual(x.Nome, n)))
                    .Select(x => (x, c: x == null ? "" : p.PapelNovo == null ? x.Categoria : p.PapelNovo.Chave.Contains(x.Nome) ? "chave" : p.PapelNovo.Pref.Contains(x.Nome) ? "preferivel" : ""))
                    .Where(t => t.x != null && t.c != "")
                    .Select(t => $"{t.x.Nome} {t.x.Valor}{(t.c == "chave" ? "*" : "")}");
                p.MotivoFoco = $"{string.Join(", ", det)} (nota {melhor.n:0.0} vs {notaAtual:0.0})" + (avaliacao != null ? " — " + avaliacao : "");
            }
        }
        return p;
    }

    static (string Nome, TypedValue Linha)? AcharIntensidade(Jogador j, string alvo)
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

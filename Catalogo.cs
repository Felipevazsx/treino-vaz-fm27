using System;
using System.Collections.Generic;
using System.Linq;

namespace TreinoVaz;

/// Tabela OFICIAL das sessões de treino do FM27, gerada a partir de data\game_simulation\training.fmf
/// (training_sessions.jsb, 59 sessões). Não editar à mão: regenerar com scratchpad\gera_catalogo.py.
/// Impactos em escala do jogo: 0 = neutro, +3 melhor, −3 pior (Condição, Fadiga, Moral, Lesões, Ritmo).
/// Atributos: o jogo treina listas DIFERENTES conforme o grupo de posição do jogador (ataque, defesa, meio, GR).
/// Id = id de sessão usado no calendário (−1 = id ainda não confirmado no jogo, só referência).
internal sealed record Sessao(int Id, string Nome, string Categoria, int Condicao, int Fadiga, int Moral, int Lesoes, int Ritmo, int MaxSemana,
    string[] Ataque, string[] Defesa, string[] Meio, string[] Gr)
{
    public string[] Para(Grupo g) => g switch { Grupo.Ataque => Ataque, Grupo.Defesa => Defesa, Grupo.Meio => Meio, _ => Gr };
}

internal enum Grupo { Ataque, Defesa, Meio, Gr }

internal static class Catalogo
{
    public static readonly Sessao[] Todas =
    {
        new Sessao(0, "Passing Style", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(1, "Build Up", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(2, "Chance Creation", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(3, "In Possession Shape", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(4, "Line of Engagement", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(5, "Pressing Intensity", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(6, "Pressing Trap", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(7, "Out Of Possession Shape", "Tactical Understanding", -1, 0, 0, -1, 1, 8, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(100, "Press Avoidance", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(101, "Ball Progression", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(102, "Final Third", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(103, "Defensive Block", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(104, "Defensive Positioning", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(105, "Defensive Engagement", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(106, "Corners", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(107, "Free Kicks", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(108, "Penalties", "Match Preparation", -1, 0, 0, -1, 2, 1, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(200, "Individual Development", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(201, "Attacking Ball Work", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Finta","Finalização","Cabeceamento","Remates de Longe","Técnica","Agressividade","Antecipação","Compostura","Decisões","Imprevisibilidade","Sem Bola","Trabalho de Equipa"}, new string[]{"Finalização","Remates de Longe","Antecipação","Imprevisibilidade","Sem Bola"}, new string[]{"Finalização","Remates de Longe","Antecipação","Imprevisibilidade","Sem Bola","Finta","Compostura"}, new string[]{"Técnica","Decisões","Imprevisibilidade","Visão de Jogo"}),
        new Sessao(202, "Defensive Ball Work", "Footballing Development", -1, -1, 1, -1, 1, 7, new string[]{"Marcação","Desarme","Bravura","Concentração","Posicionamento"}, new string[]{"Cabeceamento","Marcação","Desarme","Técnica","Agressividade","Bravura","Concentração","Decisões","Posicionamento","Trabalho de Equipa"}, new string[]{"Marcação","Desarme","Agressividade","Bravura","Concentração","Posicionamento"}, new string[]{"Antecipação","Bravura","Compostura","Concentração","Posicionamento"}),
        new Sessao(203, "Possession Ball Work", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Primeiro Toque","Cruzamentos","Passe","Visão de Jogo"}, new string[]{"Primeiro Toque","Cruzamentos","Passe","Visão de Jogo","Finta"}, new string[]{"Cruzamentos","Finta","Primeiro Toque","Cabeceamento","Passe","Técnica","Compostura","Decisões","Visão de Jogo","Trabalho de Equipa"}, new string[]{"Primeiro Toque","Passe","Visão de Jogo","Trabalho de Equipa"}),
        new Sessao(220, "Attacking - Balanced", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Cruzamentos","Finta","Finalização","Primeiro Toque","Cabeceamento","Remates de Longe","Passe","Técnica","Compostura","Imprevisibilidade","Sem Bola","Visão de Jogo"}, new string[]{"Cruzamentos","Finta","Primeiro Toque","Cabeceamento","Remates de Longe","Passe","Sem Bola","Visão de Jogo"}, new string[]{"Cruzamentos","Finta","Primeiro Toque","Cabeceamento","Remates de Longe","Passe","Técnica","Compostura","Sem Bola","Visão de Jogo"}, new string[]{"(função)"}),
        new Sessao(221, "Attacking - Patient", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Finalização","Primeiro Toque","Passe","Técnica","Compostura","Decisões","Imprevisibilidade","Sem Bola","Visão de Jogo","Trabalho de Equipa"}, new string[]{"Primeiro Toque","Passe","Técnica","Compostura","Decisões","Sem Bola","Visão de Jogo","Trabalho de Equipa"}, new string[]{"Finalização","Primeiro Toque","Passe","Técnica","Compostura","Decisões","Sem Bola","Visão de Jogo","Trabalho de Equipa"}, new string[]{"(função)"}),
        new Sessao(222, "Attacking - Direct", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Finta","Finalização","Primeiro Toque","Cabeceamento","Remates de Longe","Passe","Técnica","Antecipação","Imprevisibilidade","Sem Bola","Visão de Jogo"}, new string[]{"Finta","Primeiro Toque","Remates de Longe","Passe","Técnica","Antecipação","Sem Bola","Visão de Jogo"}, new string[]{"Finta","Finalização","Primeiro Toque","Remates de Longe","Passe","Técnica","Antecipação","Sem Bola","Visão de Jogo"}, new string[]{"(função)"}),
        new Sessao(223, "Attacking - Wings", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Cruzamentos","Finta","Finalização","Cabeceamento","Técnica","Antecipação","Imprevisibilidade","Sem Bola"}, new string[]{"Cruzamentos","Finta","Técnica","Antecipação","Sem Bola"}, new string[]{"Cruzamentos","Finta","Cabeceamento","Técnica","Antecipação","Imprevisibilidade","Sem Bola"}, new string[]{"(função)"}),
        new Sessao(224, "Defending - Balanced", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Cabeceamento","Marcação","Desarme","Agressividade","Concentração","Posicionamento"}, new string[]{"Cabeceamento","Marcação","Desarme","Técnica","Agressividade","Antecipação","Concentração","Decisões","Posicionamento"}, new string[]{"Cabeceamento","Marcação","Desarme","Agressividade","Concentração","Decisões","Posicionamento"}, new string[]{"(função)"}),
        new Sessao(225, "Defending - Engaged", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Desarme","Agressividade","Bravura"}, new string[]{"Desarme","Agressividade","Bravura","Decisões","Posicionamento"}, new string[]{"Desarme","Agressividade","Bravura","Decisões"}, new string[]{"(função)"}),
        new Sessao(226, "Defending - Disengaged", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Marcação","Posicionamento","Trabalho de Equipa"}, new string[]{"Marcação","Antecipação","Concentração","Posicionamento","Trabalho de Equipa"}, new string[]{"Marcação","Antecipação","Posicionamento","Trabalho de Equipa"}, new string[]{"(função)"}),
        new Sessao(227, "Defending - Wide", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Marcação","Decisões","Posicionamento"}, new string[]{"Cabeceamento","Marcação","Antecipação","Decisões","Posicionamento"}, new string[]{"Marcação","Antecipação","Decisões","Posicionamento"}, new string[]{"(função)"}),
        new Sessao(228, "Theory - Attacking Shadow Play", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Antecipação","Compostura","Decisões","Sem Bola","Trabalho de Equipa"}, new string[]{"Antecipação","Compostura","Decisões","Sem Bola","Trabalho de Equipa"}, new string[]{"Antecipação","Compostura","Decisões","Sem Bola","Trabalho de Equipa"}, new string[]{"(função)"}),
        new Sessao(229, "Theory - Defensive Shadow Play", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Antecipação","Compostura","Decisões","Posicionamento","Trabalho de Equipa"}, new string[]{"Antecipação","Compostura","Decisões","Posicionamento","Trabalho de Equipa"}, new string[]{"Antecipação","Compostura","Decisões","Posicionamento","Trabalho de Equipa"}, new string[]{"(função)"}),
        new Sessao(230, "Technical - Chance Creation", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Cruzamentos","Passe","Técnica","Decisões","Imprevisibilidade","Sem Bola","Visão de Jogo"}, new string[]{"Cruzamentos","Passe","Técnica","Decisões","Imprevisibilidade","Sem Bola","Visão de Jogo"}, new string[]{"Cruzamentos","Passe","Técnica","Decisões","Imprevisibilidade","Sem Bola","Visão de Jogo"}, new string[]{"(função)"}),
        new Sessao(231, "Technical - Chance Conversion", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Finalização","Cabeceamento","Remates de Longe","Técnica","Antecipação","Compostura"}, new string[]{"Finalização","Cabeceamento","Remates de Longe","Técnica","Antecipação","Compostura"}, new string[]{"Finalização","Cabeceamento","Remates de Longe","Técnica","Antecipação","Compostura"}, new string[]{"(função)"}),
        new Sessao(232, "Technical - Ball Retention", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Primeiro Toque","Passe","Antecipação","Compostura","Decisões","Trabalho de Equipa"}, new string[]{"Primeiro Toque","Passe","Antecipação","Compostura","Decisões","Trabalho de Equipa"}, new string[]{"Primeiro Toque","Passe","Antecipação","Compostura","Decisões","Trabalho de Equipa"}, new string[]{"(função)"}),
        new Sessao(233, "Technical - Ground Defence", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Marcação","Desarme","Técnica","Concentração","Posicionamento"}, new string[]{"Marcação","Desarme","Técnica","Concentração","Posicionamento"}, new string[]{"Marcação","Desarme","Técnica","Concentração","Posicionamento"}, new string[]{"(função)"}),
        new Sessao(234, "Technical - Aerial Defence", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Cabeceamento","Marcação","Técnica","Bravura","Posicionamento"}, new string[]{"Cabeceamento","Marcação","Técnica","Bravura","Posicionamento"}, new string[]{"Cabeceamento","Marcação","Técnica","Bravura","Posicionamento"}, new string[]{"(função)"}),
        new Sessao(235, "Transition - Restrict", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Marcação","Concentração","Posicionamento","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"Marcação","Concentração","Posicionamento","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"Marcação","Concentração","Posicionamento","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"(função)"}),
        new Sessao(236, "Transition - Press", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Desarme","Agressividade","Antecipação","Posicionamento","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"Desarme","Agressividade","Antecipação","Posicionamento","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"Desarme","Agressividade","Antecipação","Posicionamento","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"(função)"}),
        new Sessao(237, "Transition - Progress", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Primeiro Toque","Finta","Passe","Decisões","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"Primeiro Toque","Finta","Passe","Decisões","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"Primeiro Toque","Finta","Passe","Decisões","Trabalho de Equipa","Índice de Trabalho"}, new string[]{"(função)"}),
        new Sessao(-1, "GK - Balanced", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"Alcance Aéreo","Jogo de Mãos","Um Para Um","Reflexos","(Tendência) para Saídas da Baliza","Antecipação","Concentração","Decisões","Posicionamento","Agilidade","Equilíbrio"}),
        new Sessao(-1, "GK - Shot Stopping", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"Reflexos","Antecipação","Posicionamento","Agilidade"}),
        new Sessao(-1, "GK - Handling", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"Alcance Aéreo","Jogo de Mãos","Concentração","Equilíbrio"}),
        new Sessao(-1, "GK - One On Ones", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"Um Para Um","(Tendência) para Saídas da Baliza","Antecipação","Decisões","Aceleração"}),
        new Sessao(-1, "GK - Distribution", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"(função)"}, new string[]{"Primeiro Toque","Pontapé","Passe","Lançamentos","Compostura","Visão de Jogo"}),
        new Sessao(-1, "Set Pieces - Delivery", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Cruzamentos","Livres","Cantos","Lançamentos Longos","Técnica"}, new string[]{"Cruzamentos","Livres","Cantos","Lançamentos Longos","Técnica"}, new string[]{"Cruzamentos","Livres","Cantos","Lançamentos Longos","Técnica"}, new string[]{"Comando de Área","Jogo de Mãos","Antecipação","Concentração","Decisões","Posicionamento"}),
        new Sessao(-1, "Set Pieces - Penalties", "Footballing Development", -1, -1, 1, -1, 0, 7, new string[]{"Marcação de Penáltis","Compostura"}, new string[]{"Marcação de Penáltis","Compostura"}, new string[]{"Marcação de Penáltis","Compostura"}, new string[]{"Marcação de Penáltis","Reflexos","Compostura"}),
        new Sessao(300, "Rest", "Physical & Recovery", 3, 1, 2, 0, -3, 21, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(301, "Recovery", "Physical & Recovery", 1, 2, 1, 1, -2, 7, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(302, "Light Conditioning", "Physical & Recovery", -1, -1, -1, -2, -1, 7, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(303, "Conditioning", "Physical & Recovery", -3, -2, -2, -2, -1, 7, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho"}, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho"}, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho"}, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho","Alcance Aéreo"}),
        new Sessao(304, "Heavy Conditioning", "Physical & Recovery", -3, -3, -3, -2, -1, 7, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho"}, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho"}, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho"}, new string[]{"Aceleração","Agilidade","Equilíbrio","Impulsão","Velocidade","Resistência","Força","Índice de Trabalho","Alcance Aéreo"}),
        new Sessao(-1, "Rest (IM)", "Physical & Recovery", 0, 0, 0, 0, 0, 21, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(-1, "Recovery (IM)", "Physical & Recovery", 0, 0, 0, 0, 0, 7, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(-1, "Light Conditioning (IM)", "Physical & Recovery", 0, 0, 0, 0, 0, 7, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(400, "Team Bonding", "Extra-Curricular", 1, 0, 3, 0, -3, 2, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(-1, "Community Outreach", "Extra-Curricular", 1, 0, 3, 0, -3, 2, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(-1, "Travel", "Extra-Curricular", 1, 0, 0, 0, -3, 21, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(500, "Match", "Match", 0, 0, 0, 0, 0, 7, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
        new Sessao(-1, "Not Available", "Physical & Recovery", 0, 0, 0, 0, 0, 21, new string[]{}, new string[]{}, new string[]{}, new string[]{}),
    };

    static readonly Dictionary<int, Sessao> porId = Todas.Where(s => s.Id >= 0).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
    public static Sessao De(int id) => porId.TryGetValue(id, out var s) ? s : null;

    /// Limites por categoria por semana (training_session_categories.jsb).
    public const int MaxPreparacaoSemana = 9, MaxTaticoSemana = 16, MaxDesenvolvimentoSemana = 21, MaxFisicoSemana = 21, MaxExtraSemana = 2, MaxJogoSemana = 7;

    /// Grupo de posição a partir da máscara de melhor posição (bits do jogo) ou do texto da posição (PT-PT).
    public static Grupo GrupoDe(long mascara, string posicao)
    {
        long m = mascara & -3145729L;
        if (m == 1) return Grupo.Gr;
        if (m is 4 or 8 or 16 or 32 or 64) return Grupo.Defesa;
        if (m is 128 or 256 or 512 or 1024) return Grupo.Meio;
        if (m >= 2048) return Grupo.Ataque;
        string p = (posicao ?? "").Trim().ToUpperInvariant();
        if (p.StartsWith("GR")) return Grupo.Gr;
        if (p.StartsWith("PL") || p.StartsWith("MO") || p.StartsWith("AV")) return Grupo.Ataque;
        if (p.StartsWith("M")) return Grupo.Meio;
        if (p.StartsWith("D")) return Grupo.Defesa;
        return Grupo.Meio;
    }

    /// Soma de impacto de um dia (para o relatório de carga semanal).
    public static (int Cond, int Fad, int Moral, int Les, int Ritmo) Dia(IEnumerable<int> ids)
    {
        int c = 0, f = 0, m = 0, l = 0, r = 0;
        foreach (var id in ids) { var s = De(id); if (s == null || id == 500) continue; c += s.Condicao; f += s.Fadiga; m += s.Moral; l += s.Lesoes; r += s.Ritmo; }
        return (c, f, m, l, r);
    }
}

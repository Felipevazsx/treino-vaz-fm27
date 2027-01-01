using System;
using FM.UI;
using SI.Bindable;
using SI.Core;
using UnityEngine;

namespace TreinoVaz;

/// v1.17.0: há uma partida a decorrer ou o jogo está a processar? Na dúvida diz que sim, para nunca trocar jogadores a meio de um jogo.
internal static class Partida
{
    static string ultimo = "";

    /// null = pode mexer; senão, o motivo para não mexer.
    public static string Impede()
    {
        try
        {
            var c = Achar<ContinueManagerModule>();
            if (c == null) return "não achei o estado do jogo";
            var i = Achar<IdleTimeoutModule>();
            bool processa = c.IsProcessing, carrega = c.IsLoading, normal = c.IsCurrentMatchStateDefault();
            bool? emJogo = i == null ? null : i.m_isInMatch;
            string s = $"processa={processa} carrega={carrega} estadoNormal={normal} emJogo={(emJogo.HasValue ? emJogo.ToString() : "?")}";
            if (s != ultimo) { ultimo = s; Plugin.Log.LogInfo("[Treino] estado do jogo: " + s); }
            if (emJogo == true || (emJogo == null && !normal)) return "há uma partida a decorrer";
            return processa || carrega ? "o jogo está a processar" : null;
        }
        catch (Exception e) { return "não consegui ler o estado do jogo: " + e.Message; }
    }

    /// v1.34.0: há uma partida aberta (só para leituras; na dúvida, não).
    public static bool EmJogo() { bool r = false; Falhas.Tentar("ver se há partida (sem isto não há trocas)", () => r = Achar<IdleTimeoutModule>()?.m_isInMatch == true); return r; }

    /// v1.35.0: o treinador tem a tática da partida aberta, ou mudanças por confirmar? Na dúvida diz que sim, para o plugin não lhe mexer por cima.
    public static bool TaticaAberta()
    {
        try { var u = Achar<FM.Match.FMMatchUIComponent>(); if (u == null) { Plugin.Log.LogInfo("[Treino] partida: não achei o ecrã da partida"); return true; }
            bool ecra = u.IsInTacticalChanges(), tat = u.m_hasPendingTacticChanges, aj = u.m_hasPendingTweaks;
            if (ecra || tat || aj) Plugin.Log.LogInfo($"[Treino] partida: tática ocupada (aberta {ecra}, por confirmar {tat}, ajustes {aj})");
            return ecra || tat || aj; }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] tática da partida: " + e.Message); return true; }
    }

    /// v1.35.3: o painel está aberto e ninguém mexeu em nada. É assim que o jogo o deixa quando alguém se lesiona (Matheuzinho, 08/02/2026).
    public static bool AbertaSemMexer()
    {
        bool r = false;
        Falhas.Tentar("ver o painel da lesão", () => { var u = Achar<FM.Match.FMMatchUIComponent>(); r = u != null && u.IsInTacticalChanges() && !u.m_hasPendingTacticChanges && !u.m_hasPendingTweaks; });
        return r;
    }

    /// v1.35.2: carrega em "Confirmar Alterações" ou em "Cancelar" por nós. É o ecrã que fecha o painel e avisa o motor, como na troca à mão (25/01/2026).
    public static void FecharTatica(bool confirmar)
    {
        var ev = EventBase<FM.Match.MatchCloseTacticalPanelEvent>.GetPooled();
        ev.ConfirmTacticalChanges = confirmar; ev.HasPendingTacticalChanges = confirmar;
        GameSubsystems.Get<EventSubsystem>().SendEvent(ev);
    }

    public static bool EcraDaTatica() { bool r = true; Falhas.Tentar("ver se a tática da partida fechou", () => r = Achar<FM.Match.FMMatchUIComponent>()?.IsInTacticalChanges() != false); return r; }

    static T Achar<T>() where T : UnityEngine.Object
    {
        foreach (var o in UnityEngine.Object.FindObjectsByType(Il2CppInterop.Runtime.Il2CppType.Of<T>(), FindObjectsSortMode.None)) if (o.TryCast<T>() is T t) return t;
        return null;
    }
}

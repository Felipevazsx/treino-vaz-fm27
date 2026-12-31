using System;
using FM.UI;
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
    public static bool EmJogo() { try { return Achar<IdleTimeoutModule>()?.m_isInMatch == true; } catch { return false; } }

    /// v1.35.0: o treinador tem a tática da partida aberta, ou mudanças por confirmar? Na dúvida diz que sim, para o plugin não lhe mexer por cima.
    public static bool TaticaAberta()
    {
        try { var u = Achar<FM.Match.FMMatchUIComponent>(); if (u == null) { Plugin.Log.LogInfo("[Treino] partida: não achei o ecrã da partida"); return true; }
            bool ecra = u.IsInTacticalChanges(), tat = u.m_hasPendingTacticChanges, aj = u.m_hasPendingTweaks;
            if (ecra || tat || aj) Plugin.Log.LogInfo($"[Treino] partida: tática ocupada (aberta {ecra}, por confirmar {tat}, ajustes {aj})");
            return ecra || tat || aj; }
        catch (Exception e) { Plugin.Log.LogWarning("[Treino] tática da partida: " + e.Message); return true; }
    }

    public static bool EcraDaTatica() { try { return Achar<FM.Match.FMMatchUIComponent>()?.IsInTacticalChanges() != false; } catch { return true; } }

    static T Achar<T>() where T : UnityEngine.Object
    {
        foreach (var o in UnityEngine.Object.FindObjectsByType(Il2CppInterop.Runtime.Il2CppType.Of<T>(), FindObjectsSortMode.None)) if (o.TryCast<T>() is T t) return t;
        return null;
    }
}

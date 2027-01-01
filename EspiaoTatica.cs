using System;
using System.Collections.Generic;
using System.IO;
using FM.GamePlugin;
using FM.UI;
using HarmonyLib;
using SI.Core;
using SI.Interop;
using UnityEngine;

namespace TreinoVaz;

/// v1.12.1: só liga com comando.txt "espiar tatica" e só escuta 2 minutos. Anota o que o jogo envia quando o USUÁRIO
/// troca jogadores à mão, para eu aprender o formato. Não envia nem altera nada.
internal static class EspiaoTatica
{
    static bool ligado;
    static float ate;
    static int linhas;

    public static void Ligar()
    {
        ate = Time.unscaledTime + 120f; linhas = 0;
        if (ligado) { Plugin.Log.LogInfo("[Treino] espião da tática: mais 2 minutos"); return; }
        ligado = true;
        var h = new Harmony("vaz.fm27.treino.espiaotatica");
        Um(h, AccessTools.Method(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.SendEvent), new[] { typeof(uint), typeof(InteropReference), typeof(TypedValue) }), nameof(Baixo));
        Um(h, AccessTools.Method(typeof(EventSubsystem), nameof(EventSubsystem.SendEvent), new[] { typeof(EventBase) }), nameof(Alto));
        // v1.15.1: valores escritos diretamente num canal (instruções ao adversário e outras caixas)
        Um(h, AccessTools.Method(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.UpdateChannelData)), nameof(Canal));
        Plugin.Log.LogInfo("[Treino] espião da tática ligado por 2 minutos");
    }

    static void Um(Harmony h, System.Reflection.MethodInfo m, string meu)
    {
        try { h.Patch(m, prefix: new HarmonyMethod(typeof(EspiaoTatica), meu)); }
        catch (Exception e) { Plugin.Log.LogError($"[Treino] espião da tática ({meu}): {e.Message}"); }
    }

    static bool Escuta() => linhas < 400 && Time.unscaledTime < ate;
    static void Anotar(string t) { linhas++; File.AppendAllText(Path.Combine(Plugin.Pasta, "tatica-espiao.txt"), $"{System.DateTime.Now:HH:mm:ss.fff} {t}\n"); }

    static string Ids(InteropReference r)
    {
        var ids = new List<string>(); var l = r?.m_id;
        for (int i = 0; l != null && i < l.Count; i++) ids.Add($"{l[i].ID}={l[i].Value}");
        return string.Join(", ", ids);
    }

    static void Baixo(uint __0, InteropReference __1, TypedValue __2)
    {
        try { if (Escuta()) Anotar($"BAIXO {__0} alvo[{Ids(__1)}] dado {Dados.Descrever(__2)}"); } catch { }      // sem aviso: corre dentro dos eventos do jogo, nunca os pode estorvar
    }

    static void Canal(TypedValue __1)
    {
        try { if (Escuta()) Anotar($"CANAL {__1?.Get()?.GetIl2CppType()?.FullName} dado {Dados.Descrever(__1)}"); } catch { }      // sem aviso: corre dentro dos eventos do jogo, nunca os pode estorvar
    }

    static void Alto(EventBase __0)
    {
        try
        {
            if (__0 == null || !Escuta()) return;
            string nome = __0.GetIl2CppType()?.Name ?? "?", extra = "";
            var s = __0.TryCast<SwapPlayersEvent>();
            if (s != null) extra = $" p1={s._Player1_k__BackingField} p2={s._Player2_k__BackingField} pos={s._SwapPosition_k__BackingField} comBola={s._IsInPossession_k__BackingField} tatica[{Ids(s._EditSessionReference_k__BackingField)}]";
            var d = __0.TryCast<TacticTeamSelectionDropdownEvent>();
            if (d != null) extra = $" alvo[{Ids(d.Target)}] dado {Dados.Descrever(d.Data)} pos {Dados.Descrever(d.Position)} comBola {Dados.Descrever(d.IsInPossession)} indice {Dados.Descrever(d.TeamSelectionIndex)}";
            Anotar("ALTO " + nome + extra);
        }
        catch { }      // sem aviso: corre dentro dos eventos do jogo, nunca os pode estorvar
    }
}

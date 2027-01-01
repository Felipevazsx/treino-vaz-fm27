using System;
using System.Collections.Generic;
using System.IO;
using FM.GamePlugin;
using HarmonyLib;
using SI.Core;
using SI.Interop;

namespace TreinoVaz;

/// v1.10.0: só liga com comando.txt "espiar". Anota o que o jogo envia quando o USUÁRIO adiciona um alvo ao
/// Diretor Desportivo, para eu aprender o formato. Não envia nada nem altera o evento.
internal static class EspiaoDiretor
{
    static readonly Dictionary<uint, string> Eventos = new()
    {
        [859393332u] = "AddDofTarget", [1819895655u] = "DofTargetSetPriority", [1867807092u] = "DofTargetSetExpiryDate",
        [2033346409u] = "UpdateDofTarget", [1733060665u] = "RemoveDofTransferTarget", [1899262795u] = "SetDofTargetGroup",
    };
    static bool ligado;

    public static void Ligar()
    {
        if (ligado) return;
        try
        {
            var m = AccessTools.Method(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.SendEvent), new[] { typeof(uint), typeof(InteropReference), typeof(TypedValue) });
            new Harmony("vaz.fm27.treino.espiao").Patch(m, prefix: new HarmonyMethod(typeof(EspiaoDiretor), nameof(Antes)));
            ligado = true; Plugin.Log.LogInfo("[Treino] espião do Diretor ligado");
        }
        catch (Exception e) { Plugin.Log.LogError("[Treino] espião: " + e.Message); }
    }

    static void Antes(uint __0, InteropReference __1, TypedValue __2)
    {
        try
        {
            if (!Eventos.TryGetValue(__0, out var nome)) return;
            var ids = new List<string>(); var l = __1?.m_id;
            for (int i = 0; l != null && i < l.Count; i++) ids.Add($"{l[i].ID}={l[i].Value}");
            File.AppendAllText(Path.Combine(Plugin.Pasta, "diretor-espiao.txt"), $"{System.DateTime.Now:HH:mm:ss} {nome} alvo[{string.Join(", ", ids)}] dado {Dados.Descrever(__2)}\n");
        }
        catch { }      // sem aviso: corre dentro dos eventos do jogo, nunca os pode estorvar
    }
}

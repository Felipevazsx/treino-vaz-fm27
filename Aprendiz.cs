using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FM.GamePlugin;
using HarmonyLib;
using SI.Core;
using SI.Interop;

namespace TreinoVaz;

/// v1.37.0: os números destes comandos estão no próprio jogo (InteropEventIDs e ActionID), mas o que vai junto com cada um só se vê quando alguém o usa.
/// Fica sempre à escuta e anota em aprender.txt só estes comandos, quando o UTILIZADOR os faz à mão. Não envia nem altera nada.
internal static class Aprendiz
{
    static readonly Dictionary<uint, string> Comandos = new()
    {
        [44] = "ACAO", [41] = "CONFIRMAR-TERMOS", [140] = "IR-PARA-CONTRATO", [146] = "ORCAMENTO", [843926603] = "ADJUNTO-DISTRIBUI-TREINADORES", [1131895105] = "POR-TREINADOR",
        [1817538425] = "TIRAR-TREINADOR", [1885876307] = "LIMPAR-TREINADORES", [1113151354] = "DECISAO-CONTRATO", [1635351129] = "DIRETOR-NEGOCEIA", [1714513255] = "FALAR", [846359152] = "FALAR-LISTA",
        [1936536162] = "CLAUSULA", [1668685894] = "BONUS", [1415082856] = "PROMESSA", [1668240212] = "TRANSFERENCIA-IMEDIATA",
    };
    static int linhas;
    static string Arq => Path.Combine(Plugin.Pasta, "aprender.txt");

    public static void Ligar() => Falhas.Tentar("ligar a escuta dos comandos por aprender", () =>
    {
        var m = AccessTools.Method(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.SendEvent), new[] { typeof(uint), typeof(InteropReference), typeof(TypedValue) });
        new Harmony("vaz.fm27.treino.aprendiz").Patch(m, prefix: new HarmonyMethod(typeof(Aprendiz), nameof(Antes)));
        if (File.Exists(Arq) && new FileInfo(Arq).Length > 1_000_000) File.Move(Arq, Arq + ".antigo", true);
    });

    static void Antes(uint __0, InteropReference __1, TypedValue __2)
    {
        try
        {
            if (linhas >= 300 || !Comandos.TryGetValue(__0, out var nome)) return;
            var ids = new List<string>(); var l = __1?.m_id;
            for (int i = 0; l != null && i < l.Count; i++) ids.Add($"{l[i].ID}={l[i].Value}");
            linhas++;
            File.AppendAllText(Arq, $"{System.DateTime.Now:dd/MM HH:mm:ss} {nome} {__0} {__1?.GetIl2CppType()?.FullName} alvo[{string.Join(", ", ids)}] dado {__2?.Get()?.GetIl2CppType()?.FullName} {Dados.Descrever(__2)}\n", new UTF8Encoding(false));
        }
        catch { }      // sem aviso: corre dentro dos eventos do jogo, nunca os pode estorvar
    }
}

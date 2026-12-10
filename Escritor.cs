using System;
using FM.GamePlugin;
using SI.Core;
using SI.Interop;

namespace TreinoVaz;

/// Envia as mudanças ao jogo pelos mesmos eventos que os menus da tela Treino usam.
internal static class Escritor
{
    const uint EventoFoco = 1280659764u;
    const uint EventoIntensidade = 1735948081u;
    const uint CampoLinhaFoco = 1916366157u;

    public static int Aplicar(Plano p)
    {
        var alvo = p.J.Treino == null || p.J.Treino.IsNull ? null : p.J.Treino.Get()?.TryCast<InteropReference>();
        if (alvo == null) { Plugin.Log.LogWarning($"[Treino] {p.J.Nome}: sem PlayerTraining"); return 0; }
        var interop = GameSubsystems.Get<GameInteropSubsystem>();
        int n = 0;
        if (p.Intensidade.HasValue && Enviar(interop, EventoIntensidade, alvo, p.Intensidade.Value.Linha, p.J.Nome + " intensidade")) n++;
        if (p.Foco != null)
        {
            var dado = TrocarCampo(p.J.EstadoFoco, CampoLinhaFoco, p.Foco.Linha);
            if (dado != null && Enviar(interop, EventoFoco, alvo, dado, p.J.Nome + " foco")) n++;
        }
        return n;
    }

    static bool Enviar(GameInteropSubsystem gi, uint id, InteropReference alvo, TypedValue dado, string oque)
    {
        try { gi.SendEvent(id, alvo, dado); return true; }
        catch (Exception e) { Plugin.Log.LogError($"[Treino] {oque}: {e.Message}"); return false; }
    }

    static TypedValue TrocarCampo(TypedValue estado, uint campo, TypedValue linha)
    {
        var rec = Dados.ComoRegistro(estado);
        if (rec == null || linha == null) return null;
        var novo = new Record();
        bool achou = false;
        var e = rec.GetEnumerator();
        while (e.MoveNext())
        {
            bool este = e.Current.Key == campo;
            novo[e.Current.Key] = este ? linha : e.Current.Value;
            achou |= este;
        }
        return achou ? TypedValue.Create<Record>(novo) : null;
    }
}
